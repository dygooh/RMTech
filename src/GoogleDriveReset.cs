using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32;

namespace ResetExplode;

/// <summary>Reinicia o Google Drive para computador: encerra, apaga o cache local (DriveFS) e abre de novo para novo login.</summary>
public static class GoogleDriveReset
{
    public sealed record State(string? Exe, string? Version, bool Running, string CacheFolder, bool CacheExists);

    public static State Read()
    {
        string local = SessionUser().LocalAppData;
        string? exe = FindExe(ProgramRoots, local);
        string cache = Path.Combine(local, @"Google\DriveFS");
        return new(exe, exe == null ? null : FileVersionInfo.GetVersionInfo(exe).ProductVersion, Processes().Count > 0, cache, Directory.Exists(cache));
    }

    /// <summary>Devolve null se deu certo, ou o motivo da falha. Chamar fora da thread da janela.</summary>
    public static string? Run(Action<string> log)
    {
        var user = SessionUser();
        // Antes de apagar: sem o programa, o usuário ficaria sem cache e sem Drive.
        string? exe = FindExe(ProgramRoots, user.LocalAppData);
        if (exe == null) return "O Google Drive não foi encontrado neste PC. Nada foi apagado.";
        log($"Programa: {exe}");

        log("Encerrando o Google Drive…");
        foreach (var p in Processes())
            using (p) try { p.Kill(); p.WaitForExit(10000); } catch { }
        if (Processes().Count > 0) return "O Google Drive não encerrou. Nada foi apagado.";

        string cache = Path.Combine(user.LocalAppData, @"Google\DriveFS");
        log($"Apagando o cache local: {cache}");
        bool gone = false;
        for (int i = 0; i < 5 && !(gone = SafeDelete.Folder(cache)); i++) Thread.Sleep(1000); // arquivos demoram um pouco a ser liberados
        if (!gone) return "Parte do cache está em uso e não foi apagada. Feche os programas que usam o Drive e tente de novo.";

        if (!user.IsCurrent)
        {
            log("O RMTech está aberto com outra conta de administrador. Abra o Google Drive pelo menu Iniciar.");
            return null;
        }
        log("Abrindo o Google Drive…");
        using (Process.Start("explorer.exe", $"\"{exe}\"")) { } // pelo Explorer, abre sem privilégio de administrador
        return null;
    }

    private static string[] ProgramRoots =>
    [
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Google\Drive File Stream"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Google\Drive File Stream")
    ];

    /// <summary>O Drive fica em uma subpasta com o número da versão; versões antigas usavam a raiz ou a pasta do usuário.</summary>
    internal static string? FindExe(IEnumerable<string> roots, string localAppData)
    {
        foreach (var root in roots.Where(Directory.Exists))
        {
            var versions = Directory.GetDirectories(root)
                .Select(d => (Dir: d, Ok: Version.TryParse(Path.GetFileName(d), out var v), Version: v))
                .Where(x => x.Ok).OrderByDescending(x => x.Version).Select(x => x.Dir);
            var exe = versions.Append(root).Select(d => Path.Combine(d, "GoogleDriveFS.exe")).FirstOrDefault(File.Exists);
            if (exe != null) return exe;
        }
        string legacy = Path.Combine(localAppData, @"Google\Drive\googledrivesync.exe");
        return File.Exists(legacy) ? legacy : null;
    }

    /// <summary>Só os processos desta sessão: outro usuário conectado ao mesmo PC não é afetado.</summary>
    private static List<Process> Processes()
    {
        using var me = Process.GetCurrentProcess();
        return new[] { "GoogleDriveFS", "googledrivesync" }.SelectMany(Process.GetProcessesByName)
            .Where(p => p.SessionId == me.SessionId).ToList();
    }

    /// <summary>
    /// Dono da sessão do Windows. Em conta comum, o RMTech abre com a senha de um administrador, e a pasta AppData
    /// "atual" seria a do administrador, não a de quem usa o Drive.
    /// </summary>
    internal static (string LocalAppData, bool IsCurrent) SessionUser()
    {
        string own = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        try
        {
            string name = SessionInfo(5), domain = SessionInfo(7); // WTSUserName, WTSDomainName
            if (name == "") return (own, true);
            var sid = (SecurityIdentifier)new NTAccount(domain, name).Translate(typeof(SecurityIdentifier));
            using var me = WindowsIdentity.GetCurrent();
            if (sid == me.User) return (own, true);
            using var key = Registry.LocalMachine.OpenSubKey($@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\{sid}");
            if (key?.GetValue("ProfileImagePath") is string profile) return (Path.Combine(profile, @"AppData\Local"), false);
        }
        catch { }
        return (own, true);
    }

    private static string SessionInfo(int kind)
    {
        if (!WTSQuerySessionInformation(IntPtr.Zero, -1, kind, out var buffer, out _)) return "";
        try { return Marshal.PtrToStringUni(buffer) ?? ""; }
        finally { WTSFreeMemory(buffer); }
    }

    [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode, EntryPoint = "WTSQuerySessionInformationW")]
    private static extern bool WTSQuerySessionInformation(IntPtr server, int session, int kind, out IntPtr buffer, out int bytes);
    [DllImport("wtsapi32.dll")] private static extern void WTSFreeMemory(IntPtr memory);
}
