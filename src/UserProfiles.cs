using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32;

namespace ResetExplode;

/// <summary>Um usuário com perfil neste PC. Sid é null quando só restou a pasta; Account é null quando o nome não pôde ser obtido.</summary>
public sealed record UserProfile(string? Sid, string? Account, string Folder, DateTime? LastUse, IReadOnlyList<int> Sessions, bool IsCurrent)
{
    public string Name => Account ?? Path.GetFileName(Folder);
    public bool Connected => Sessions.Count > 0;
}

/// <summary>Perfis do Windows neste PC: contas locais, do AD e do Entra, mesmo desconectadas.</summary>
public static class UserProfiles
{
    /// <summary>Pode esperar pela rede ao traduzir contas do AD: chamar fora da thread da janela.</summary>
    public static List<UserProfile> Read()
    {
        using var list = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList")
            ?? throw new InvalidOperationException("Lista de perfis do Windows não encontrada.");
        string users = Path.Combine(Path.GetPathRoot(Environment.SystemDirectory)!, "Users");
        using var me = WindowsIdentity.GetCurrent();
        return Read(list, users, SessionsBySid(), me.User!.Value);
    }

    internal static List<UserProfile> Read(RegistryKey list, string usersRoot, IReadOnlyDictionary<string, List<int>> sessions, string currentSid)
    {
        var found = new List<UserProfile>();
        // As chaves ".bak" (perfil com defeito) vêm depois da normal e só entram se a pasta ainda não apareceu.
        foreach (var name in list.GetSubKeyNames().OrderBy(n => n.EndsWith(".bak", StringComparison.OrdinalIgnoreCase)))
        {
            string sid = name.EndsWith(".bak", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
            if (!sid.StartsWith("S-1-5-21-") && !sid.StartsWith("S-1-12-1-")) continue; // contas de serviço do Windows
            using var key = list.OpenSubKey(name);
            if (key?.GetValue("ProfileImagePath") is not string path || !Directory.Exists(path) || Has(found, path)) continue;
            found.Add(new UserProfile(sid, AccountName(sid), path, LastUse(key), sessions.GetValueOrDefault(sid) ?? [], sid == currentSid));
        }
        // Pastas que sobraram de perfis já removidos do Windows.
        foreach (var folder in Cleanup.Folders(usersRoot))
            if (!Has(found, folder) && Directory.Exists(Path.Combine(folder, @"AppData\Local")))
                found.Add(new UserProfile(null, null, folder, null, [], false));

        return found.OrderByDescending(f => f.IsCurrent).ThenByDescending(f => f.Connected)
                    .ThenBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static bool Has(List<UserProfile> found, string folder)
        => found.Any(f => f.Folder.Equals(folder, StringComparison.OrdinalIgnoreCase));

    private static string? AccountName(string sid)
    {
        try { return new SecurityIdentifier(sid).Translate(typeof(NTAccount)).Value; }
        catch { return null; } // conta excluída ou domínio fora de alcance
    }

    private static DateTime? LastUse(RegistryKey key)
    {
        if (key.GetValue("LocalProfileUnloadTimeHigh") is not int high || key.GetValue("LocalProfileUnloadTimeLow") is not int low) return null;
        long time = ((long)(uint)high << 32) | (uint)low;
        try { return time == 0 ? null : DateTime.FromFileTime(time); }
        catch (ArgumentOutOfRangeException) { return null; }
    }

    /// <summary>Sessões abertas de cada usuário, inclusive as de quem trocou de usuário sem sair.</summary>
    private static Dictionary<string, List<int>> SessionsBySid()
    {
        var ids = new HashSet<int>();
        foreach (var p in Process.GetProcesses()) using (p) try { ids.Add(p.SessionId); } catch { }
        var map = new Dictionary<string, List<int>>();
        foreach (int id in ids)
        {
            string user = Query(id, 5), domain = Query(id, 7); // WTSUserName, WTSDomainName
            if (user == "") continue;
            try
            {
                string sid = new NTAccount(domain, user).Translate(typeof(SecurityIdentifier)).Value;
                if (!map.TryGetValue(sid, out var list)) map[sid] = list = [];
                list.Add(id);
            }
            catch { }
        }
        return map;
    }

    private static string Query(int session, int info)
    {
        if (!WTSQuerySessionInformation(IntPtr.Zero, session, info, out var buffer, out _)) return "";
        try { return Marshal.PtrToStringUni(buffer) ?? ""; }
        finally { WTSFreeMemory(buffer); }
    }

    [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode, EntryPoint = "WTSQuerySessionInformationW")]
    private static extern bool WTSQuerySessionInformation(IntPtr server, int session, int info, out IntPtr buffer, out int bytes);

    [DllImport("wtsapi32.dll")]
    private static extern void WTSFreeMemory(IntPtr memory);
}
