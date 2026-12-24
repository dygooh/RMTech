using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ResetExplode;

public sealed record UpdateInfo(Version Version, string Url, string Sha256, long Size);

/// <summary>Atualização pelas releases do GitHub: procura versão nova, baixa o .exe, confere o SHA-256 e troca o arquivo em uso.</summary>
public static class Updater
{
    public const string UpdatedArg = "--updated";
    private const string LatestUrl = "https://api.github.com/repos/dygooh/RMTech/releases/latest";
    private const string AssetName = "RMTech.exe";
    private const string OldSuffix = ".antigo";
    private const string NewSuffix = ".novo";

    public static Version Current { get; } = Normalize(typeof(Updater).Assembly.GetName().Version ?? new Version(0, 0, 0));

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(30) }; // só até os cabeçalhos; o download tem limite próprio
        c.DefaultRequestHeaders.UserAgent.ParseAdd("RMTech");
        return c;
    }

    /// <summary>Compilação de desenvolvimento (com .dll ao lado) não se atualiza: trocar só o .exe a deixaria quebrada.</summary>
    public static bool IsSupported => !File.Exists(Path.Combine(AppContext.BaseDirectory, "RMTech.dll"));

    /// <summary>Devolve a versão nova, ou null se já está em dia.</summary>
    public static async Task<UpdateInfo?> CheckAsync(CancellationToken ct = default)
        => Parse(await Http.GetStringAsync(LatestUrl, ct), Current);

    /// <summary>Lê a resposta do GitHub. Release sem o .exe ou sem SHA-256 é ignorada: nada é instalado sem conferência.</summary>
    internal static UpdateInfo? Parse(string json, Version current)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (!Version.TryParse(root.GetProperty("tag_name").GetString()?.TrimStart('v', 'V'), out var parsed)) return null;
        var version = Normalize(parsed);
        if (version <= current) return null;

        foreach (var a in root.GetProperty("assets").EnumerateArray())
        {
            if (!string.Equals(a.GetProperty("name").GetString(), AssetName, StringComparison.OrdinalIgnoreCase)) continue;
            string url = a.GetProperty("browser_download_url").GetString() ?? "";
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || uri.Host != "github.com") return null;

            // O GitHub calcula o "digest" no envio do arquivo; as notas servem para releases em que ele não aparece.
            string? digest = a.TryGetProperty("digest", out var d) ? d.GetString() : null;
            string? notes = root.TryGetProperty("body", out var b) ? b.GetString() : null;
            var m = Regex.Match(digest ?? "", "^sha256:([0-9a-fA-F]{64})$");
            if (!m.Success) m = Regex.Match(notes ?? "", @"SHA-256:\s*`?([0-9a-fA-F]{64})\b");
            return m.Success ? new(version, url, m.Groups[1].Value, a.GetProperty("size").GetInt64()) : null;
        }
        return null;
    }

    private static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));

    /// <summary>Baixa, confere e troca o executável em uso; depois abre a versão nova, que espera este processo terminar.</summary>
    public static async Task InstallAsync(UpdateInfo update, IProgress<double>? progress, CancellationToken ct = default)
    {
        string exe = Environment.ProcessPath ?? throw new InvalidOperationException("não foi possível localizar o executável atual.");
        string fresh = exe + NewSuffix;
        try
        {
            await DownloadAsync(Http, update, fresh, progress, ct);
            Swap(exe, fresh);
        }
        finally { TryDelete(fresh); }

        try
        {
            var start = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)! };
            start.ArgumentList.Add(UpdatedArg);
            start.ArgumentList.Add(Environment.ProcessId.ToString());
            using var p = Process.Start(start) ?? throw new InvalidOperationException("a versão nova não abriu.");
        }
        catch
        {
            File.Move(exe + OldSuffix, exe, true); // volta para a versão que estava funcionando
            throw;
        }
    }

    internal static async Task DownloadAsync(HttpClient http, UpdateInfo update, string file, IProgress<double>? progress, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromMinutes(20));
        using var response = await http.GetAsync(update.Url, HttpCompletionOption.ResponseHeadersRead, limit.Token);
        response.EnsureSuccessStatusCode();

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using (var src = await response.Content.ReadAsStreamAsync(limit.Token))
        await using (var dst = new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            var buffer = new byte[1 << 17];
            long total = 0;
            int read;
            while ((read = await src.ReadAsync(buffer, limit.Token)) > 0)
            {
                hash.AppendData(buffer, 0, read);
                await dst.WriteAsync(buffer.AsMemory(0, read), limit.Token);
                total += read;
                if (update.Size > 0) progress?.Report(Math.Min(1, (double)total / update.Size));
            }
        }

        if (!Convert.ToHexString(hash.GetHashAndReset()).Equals(update.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            TryDelete(file);
            throw new InvalidDataException("o arquivo baixado não confere com o SHA-256 da release.");
        }
    }

    /// <summary>O Windows não deixa sobrescrever um .exe aberto, mas deixa renomeá-lo.</summary>
    internal static void Swap(string exe, string fresh)
    {
        string old = exe + OldSuffix;
        File.Move(exe, old, true);
        try { File.Move(fresh, exe); }
        catch { File.Move(old, exe); throw; }
    }

    /// <summary>Chamado na abertura com "--updated pid": espera a versão anterior fechar.</summary>
    public static void WaitForPrevious(string[] args)
    {
        int i = Array.IndexOf(args, UpdatedArg);
        if (i < 0 || i + 1 >= args.Length || !int.TryParse(args[i + 1], out int pid)) return;
        try
        {
            using var p = Process.GetProcessById(pid);
            p.WaitForExit(30000);
        }
        catch { } // já fechou
    }

    /// <summary>Conclui a troca: atualiza a cópia usada pelo serviço, se houver, e apaga o .exe anterior.</summary>
    public static void FinishUpdate()
    {
        try { ServiceSetup.RefreshAfterUpdate(); } catch { }
        if (Environment.ProcessPath is { } exe) TryDelete(exe + OldSuffix);
    }

    private static void TryDelete(string file)
    {
        try { File.Delete(file); } catch { }
    }
}
