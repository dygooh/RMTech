using System.IO;
using System.Text.Json;

namespace ResetExplode;

public sealed record BenchRun(DateTime Date, double? Multi, double? Single, bool Sustained, string Cpu);

/// <summary>Resultado dos benchmarks de jogo (Test = "gpu", "sim" ou "mem"). Score é usado para a barra do histórico.</summary>
public sealed record BenchRecord(DateTime Date, string Test, double Score, string Summary);

/// <summary>Configurações em %AppData%\RMTech.</summary>
public sealed class AppSettings
{
    public static string Folder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RMTech");
    /// <summary>Pastas dos nomes anteriores do app, da mais recente para a mais antiga.</summary>
    private static string[] LegacyFolders { get; } =
    [
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RodrigoTech"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ResetExplode")
    ];
    private static string FilePath => Path.Combine(Folder, "settings.json");

    // BENCH: últimos resultados (mais recente primeiro)
    public List<BenchRun> BenchRuns { get; set; } = new();
    public List<BenchRecord> BenchRecords { get; set; } = new();

    // OTIMIZA: valores originais dos ajustes do Windows antes da primeira alteração ("<ausente>" = não existia)
    public Dictionary<string, string?> TweakBackup { get; set; } = new();
    /// <summary>ComDB original (reservas de números COM) antes da primeira "liberação".</summary>
    public byte[]? ComDbBackup { get; set; }
    /// <summary>Programas de inicialização removidos, para "Restaurar removidos".</summary>
    public List<StartupBackup> StartupRemoved { get; set; } = new();

    // Aparência
    public bool LightTheme { get; set; }

    // Overlay
    public string OverlayCorner { get; set; } = "TL";
    public double OverlayScale { get; set; } = 1.0;
    /// <summary>Itens escolhidos para o overlay (chaves de OverlayMetrics); null = padrão.</summary>
    public List<string>? OverlayItems { get; set; }

    /// <summary>Campos que esta versão não usa (como os perfis da antiga aba JOGOS): regravados como estavam.</summary>
    [System.Text.Json.Serialization.JsonExtensionData]
    public Dictionary<string, JsonElement>? Unknown { get; set; }

    public static AppSettings Load()
    {
        MigrateLegacyFolder(LegacyFolders, Folder);
        try
        {
            if (File.Exists(FilePath))
            {
                var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings();
                settings.RebaseBackups(LegacyFolders, Folder);
                return settings;
            }
        }
        catch { }
        return new AppSettings();
    }

    /// <summary>
    /// Copia as configurações do nome anterior do app na primeira abertura. A pasta antiga fica intacta. A cópia passa por
    /// uma pasta temporária: se for interrompida, a próxima abertura recomeça em vez de usar dados pela metade.
    /// </summary>
    internal static void MigrateLegacyFolder(string[] legacyFolders, string folder)
    {
        try
        {
            if (Directory.Exists(folder)) return;
            string? legacy = legacyFolders.FirstOrDefault(Directory.Exists);
            if (legacy == null) return;

            string temp = folder + ".migrando";
            if (Directory.Exists(temp)) Directory.Delete(temp, true);
            Directory.CreateDirectory(temp);
            foreach (var dir in Directory.EnumerateDirectories(legacy, "*", SearchOption.AllDirectories))
                Directory.CreateDirectory(Path.Combine(temp, Path.GetRelativePath(legacy, dir)));
            foreach (var file in Directory.EnumerateFiles(legacy, "*", SearchOption.AllDirectories))
                File.Copy(file, Path.Combine(temp, Path.GetRelativePath(legacy, file)));
            Directory.Move(temp, folder);
        }
        catch { }
    }

    /// <summary>Os atalhos em "Restaurar removidos" guardam o caminho completo: aponta para a cópia na pasta nova.</summary>
    internal void RebaseBackups(string[] legacyFolders, string folder)
    {
        foreach (var b in StartupRemoved)
            foreach (var legacy in legacyFolders)
            {
                if (b.Backup == null || !b.Backup.StartsWith(legacy + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
                string moved = Path.Combine(folder, Path.GetRelativePath(legacy, b.Backup));
                if (File.Exists(moved)) b.Backup = moved;
                break;
            }
    }

    public void Save()
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }
}
