using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using Microsoft.Win32;

namespace ResetExplode;

public sealed record CleanupOptions(IReadOnlyList<UserProfile> Users, bool Browsers, bool RecycleBin, bool OtherBins, bool WindowsOld, bool Dumps);

/// <summary>Limpeza de TI: caches, temporários e restos do Windows. Registra cada etapa em %ProgramData%\LimpezaTI.</summary>
public sealed class Cleanup(CleanupOptions options, Action<string> output)
{
    private static readonly string Windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    private static readonly string ProgramData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
    private static readonly string SystemDrive = Path.GetPathRoot(Windows)!;

    private StreamWriter? _log;
    public string? LogFile { get; private set; }

    /// <summary>Demora de segundos a minutos: chamar fora da thread da janela.</summary>
    public void Run()
    {
        OpenLog();
        try
        {
            Log($"LIMPEZA DE TI · {Environment.MachineName} · {DateTime.Now:dd/MM/yyyy HH:mm}");
            long before = FreeSpace();
            var users = options.Users.Select(p => p.Folder).ToList();
            Log(users.Count == 0 ? "Usuários: nenhum (só itens do sistema)" : "Usuários: " + string.Join(", ", options.Users.Select(p => p.Name)));

            Step("[1/8] Navegadores", options.Browsers, CleanBrowsers);
            Step("[2/8] Temp do sistema", true, () => CleanFolder(Path.Combine(Windows, "Temp"), temp: true));
            Step("[3/8] Temp dos usuários", true, () =>
            {
                foreach (var u in users) CleanFolder(Path.Combine(u, @"AppData\Local\Temp"), temp: true);
            });
            Step("[4/8] Cache do Windows Update e Otimização de Entrega", true, CleanWindowsUpdate);
            Step("[5/8] Relatórios de erro e miniaturas", true, () => CleanReports(users));
            Step("      Dumps de tela azul", options.Dumps, CleanDumps, "mantidos para diagnóstico");
            Step("[6/8] Windows.old", options.WindowsOld, RemoveWindowsOld);
            Step("[7/8] Lixeira", options.RecycleBin, EmptyRecycleBin);
            Step("      Lixeira dos outros usuários", options.OtherBins, EmptyOtherBins);
            Step("[8/8] Cache DNS", true, () =>
                Log(Run("ipconfig.exe", "/flushdns") == 0 ? "  [OK] Cache DNS limpo." : "  [AVISO] Não foi possível limpar o cache DNS."));

            long freed = Math.Max(0, FreeSpace() - before);
            Log(freed >= 1L << 30 ? $"CONCLUÍDO · Espaço liberado: {freed / (double)(1L << 30):N2} GB"
                                  : $"CONCLUÍDO · Espaço liberado: {freed / (double)(1L << 20):N0} MB");
            long days = Environment.TickCount64 / 86_400_000;
            Log($"Tempo sem reiniciar: {days} dia(s)");
            if (days >= 7) Log("[DICA] Use Reiniciar. Desligar pode não zerar o tempo ligado.");
        }
        finally { _log?.Dispose(); }
    }

    private void Step(string title, bool enabled, Action action, string skipped = "desativado nas opções")
    {
        Log(title);
        if (!enabled) { Log($"  [PULADO] {skipped}."); return; }
        try { action(); }
        catch (Exception ex) { Log($"  [ERRO] {ex.Message}"); } // uma etapa com problema não impede as outras
    }

    // ---------------- Etapas ----------------

    private void CleanBrowsers()
    {
        string[] names = ["chrome", "msedge", "firefox"];
        // Só nas sessões dos usuários escolhidos: quem ficou de fora não perde o navegador aberto.
        var running = (from s in options.Users.SelectMany(p => p.Sessions).Distinct() from n in names select (Name: n, Session: s)).ToList();
        // Pede para fechar normalmente e só depois força, para o navegador conseguir salvar as abas.
        foreach (var r in running.Where(IsRunning)) Run("taskkill.exe", $"/FI \"SESSION eq {r.Session}\" /IM {r.Name}.exe");
        for (int i = 0; i < 12 && running.Any(IsRunning); i++) Thread.Sleep(500);
        foreach (var r in running.Where(IsRunning)) Run("taskkill.exe", $"/F /T /FI \"SESSION eq {r.Session}\" /IM {r.Name}.exe");
        for (int i = 0; i < 6 && running.Any(IsRunning); i++) Thread.Sleep(500);

        int left = 0;
        foreach (var u in options.Users.Select(p => p.Folder))
        {
            left += CleanProfiles(Path.Combine(u, @"AppData\Local\Google\Chrome\User Data"), "Cache", "Code Cache", "GPUCache");
            left += CleanProfiles(Path.Combine(u, @"AppData\Local\Microsoft\Edge\User Data"), "Cache", "Code Cache", "GPUCache");
            left += CleanProfiles(Path.Combine(u, @"AppData\Local\Mozilla\Firefox\Profiles"), "cache2", "startupCache");
        }
        Log("  [OK] Cache limpo" + Left(left) + ". Senhas, favoritos, histórico e logins mantidos.");
    }

    private static int CleanProfiles(string root, params string[] caches)
        => Folders(root).Sum(profile => caches.Sum(c => SafeDelete.Contents(Path.Combine(profile, c))));

    private void CleanWindowsUpdate()
    {
        using (var pending = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired"))
            if (pending != null) { Log("  [PULADO] Há atualização aguardando reinício. Reinicie e rode de novo."); return; }

        var stopped = new List<string>();
        try
        {
            foreach (var name in new[] { "wuauserv", "bits" })
                if (!StopService(name, stopped)) { Log($"  [AVISO] O serviço {name} não parou; cache do Windows Update mantido."); return; }
            CleanFolder(Path.Combine(Windows, @"SoftwareDistribution\Download"));
        }
        finally { foreach (var name in Enumerable.Reverse(stopped)) StartService(name); }

        Run("powershell.exe", "-NoProfile -NonInteractive -Command \"Delete-DeliveryOptimizationCache -Force -ErrorAction SilentlyContinue\"");
        Log("  [OK] Otimização de Entrega.");
    }

    private void CleanReports(List<string> users)
    {
        CleanFolder(Path.Combine(ProgramData, @"Microsoft\Windows\WER\ReportArchive"));
        CleanFolder(Path.Combine(ProgramData, @"Microsoft\Windows\WER\ReportQueue"));
        foreach (var u in users)
        {
            CleanFolder(Path.Combine(u, @"AppData\Local\Microsoft\Windows\WER\ReportArchive"));
            CleanFolder(Path.Combine(u, @"AppData\Local\Microsoft\Windows\WER\ReportQueue"));
            try
            {
                foreach (var f in Directory.GetFiles(Path.Combine(u, @"AppData\Local\Microsoft\Windows\Explorer"), "thumbcache_*.db"))
                    try { File.Delete(f); } catch { } // em uso pelo Explorer
            }
            catch { }
        }
    }

    private void CleanDumps()
    {
        CleanFolder(Path.Combine(Windows, "Minidump"));
        string full = Path.Combine(Windows, "MEMORY.DMP");
        if (File.Exists(full)) { File.Delete(full); Log($"  [OK] {full}"); }
    }

    private void RemoveWindowsOld()
    {
        string old = Path.Combine(SystemDrive, "Windows.old");
        if (!Directory.Exists(old)) { Log("  [OK] Pasta não encontrada."); return; }

        // A Limpeza de Disco do Windows cuida das permissões dessa pasta.
        const string key = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\VolumeCaches\Previous Installations", flag = "StateFlags0912";
        using (var k = Registry.LocalMachine.CreateSubKey(key)) k.SetValue(flag, 2, RegistryValueKind.DWord);
        try { Run("cleanmgr.exe", "/sagerun:912", hidden: false); }
        finally { using var k = Registry.LocalMachine.OpenSubKey(key, true); k?.DeleteValue(flag, false); }
        Log(Directory.Exists(old) ? "  [AVISO] A pasta ainda existe. Remova em Configurações, Armazenamento, Arquivos temporários."
                                  : "  [OK] Pasta removida.");
    }

    private void EmptyRecycleBin()
    {
        SHEmptyRecycleBin(IntPtr.Zero, null, 0x7); // sem confirmação, sem progresso, sem som; devolve erro se já estava vazia
        Log($"  [OK] Lixeira da conta {Environment.UserName} esvaziada.");
    }

    private void EmptyOtherBins()
    {
        foreach (var user in options.Users.Where(p => !p.IsCurrent))
        {
            int left = 0;
            foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
                left += EmptyBin(Path.Combine(drive.Name, "$Recycle.Bin"), user.Sid);
            Log(user.Sid == null ? $"  [PULADO] {user.Name}: sem conta associada." : $"  [OK] {user.Name}{Left(left)}");
        }
    }

    /// <summary>Esvazia só a pasta do usuário. Sem SID não faz nada: a raiz guarda a Lixeira de todos.</summary>
    internal static int EmptyBin(string bins, string? sid)
    {
        if (string.IsNullOrWhiteSpace(sid)) return 0;
        string folder = Path.Combine(bins, sid);
        return SafeDelete.Contents(folder, [Path.Combine(folder, "desktop.ini")]);
    }

    // ---------------- Apoio ----------------

    private void CleanFolder(string folder, bool temp = false)
    {
        if (!Directory.Exists(folder)) return;
        Log($"  [OK] {folder}{Left(SafeDelete.Contents(folder, temp ? OwnFiles(folder) : null))}");
    }

    /// <summary>O RMTech extrai parte de si em Temp\.net e pode estar aberto de dentro da Temp: apagar isso o quebraria.</summary>
    internal static List<string> OwnFiles(string temp)
    {
        var keep = new List<string> { Path.Combine(temp, ".net", "RMTech") };
        if (Path.GetDirectoryName(Environment.ProcessPath) is { } own) keep.Add(own);
        return keep;
    }

    private static string Left(int count) => count == 0 ? "" : $" · {count} item(ns) em uso mantido(s)";

    /// <summary>Subpastas, sem os links e as ocultas do Windows (All Users, Default).</summary>
    internal static List<string> Folders(string root)
    {
        try
        {
            return new DirectoryInfo(root).GetDirectories()
                .Where(d => (d.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Hidden)) == 0)
                .Select(d => d.FullName).ToList();
        }
        catch { return []; }
    }

    private static bool IsRunning((string Name, int Session) browser)
    {
        bool found = false;
        foreach (var p in Process.GetProcessesByName(browser.Name))
            using (p) try { found |= p.SessionId == browser.Session; } catch { } // terminou agora
        return found;
    }

    /// <summary>Para o serviço e os que dependem dele, anotando em <paramref name="stopped"/> os que estavam ativos para religar depois.</summary>
    private static bool StopService(string name, List<string> stopped)
    {
        try
        {
            using var s = new ServiceController(name);
            if (s.Status == ServiceControllerStatus.Stopped) return true;
            foreach (var d in s.DependentServices)
                using (d) if (d.Status != ServiceControllerStatus.Stopped && !StopService(d.ServiceName, stopped)) return false;
            stopped.Add(name);
            if (s.Status != ServiceControllerStatus.StopPending) s.Stop();
            s.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(30));
            return true;
        }
        catch { return false; }
    }

    private static void StartService(string name)
    {
        try
        {
            using var s = new ServiceController(name);
            if (s.Status == ServiceControllerStatus.Stopped) s.Start();
        }
        catch { } // o Windows inicia esses serviços sozinho quando precisa
    }

    private static int Run(string exe, string args, bool hidden = true)
    {
        string path = exe == "powershell.exe" ? Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0", exe)
                                              : Path.Combine(Environment.SystemDirectory, exe);
        using var p = Process.Start(new ProcessStartInfo(path, args) { UseShellExecute = false, CreateNoWindow = hidden })!;
        p.WaitForExit();
        return p.ExitCode;
    }

    private static long FreeSpace() => new DriveInfo(SystemDrive).AvailableFreeSpace;

    private void OpenLog()
    {
        try
        {
            string dir = Path.Combine(ProgramData, "LimpezaTI");
            Directory.CreateDirectory(dir);
            LogFile = Path.Combine(dir, $"limpeza_{Environment.MachineName}_{DateTime.Now:yyyyMMdd_HHmmss}.log");
            _log = new StreamWriter(LogFile) { AutoFlush = true };
        }
        catch { LogFile = null; } // sem log em arquivo, o andamento continua na tela
    }

    private void Log(string text)
    {
        _log?.WriteLine(text);
        output(text);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHEmptyRecycleBin(IntPtr hwnd, string? root, uint flags);
}
