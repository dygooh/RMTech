using System.Diagnostics;
using System.IO;
using System.ServiceProcess;

namespace ResetExplode;

public static class ServiceSetup
{
    public static string InstallDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "RMTech");

    public static string InstalledExe => Path.Combine(InstallDir, "RMTech.exe");

    public static bool IsInstalled() => ServiceExists(FirewallWindowsService.Name);

    private static bool ServiceExists(string name)
    {
        try
        {
            using var service = new ServiceController(name);
            _ = service.Status;
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static bool IsRunning()
    {
        try
        {
            using var service = new ServiceController(FirewallWindowsService.Name);
            return service.Status is ServiceControllerStatus.Running or ServiceControllerStatus.StartPending;
        }
        catch
        {
            return false;
        }
    }

    public static string StatusText()
    {
        if (!IsInstalled())
            return "Modo portátil (sem serviço em segundo plano)";

        return IsRunning()
            ? "Serviço ativo (inicia com o Windows)"
            : "Serviço instalado (parado)";
    }

    public static void Install()
    {
        var current = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(current) || !File.Exists(current))
            throw new InvalidOperationException("Não foi possível localizar o executável atual.");

        Directory.CreateDirectory(InstallDir);

        var sameFile = current.Equals(InstalledExe, StringComparison.OrdinalIgnoreCase);
        if (!sameFile)
        {
            TryStop();
            TerminateInstalledProcesses();
            File.Copy(current, InstalledExe, overwrite: true);
        }

        if (!IsInstalled())
        {
            RunSc($"create {FirewallWindowsService.Name} binPath= \"\\\"{InstalledExe}\\\" --service\" start= auto DisplayName= \"{FirewallWindowsService.Display}\" depend= BFE");
            RunSc($"description {FirewallWindowsService.Name} \"{FirewallWindowsService.Description}\"");
            RunSc($"failure {FirewallWindowsService.Name} reset= 86400 actions= restart/5000/restart/5000/restart/5000");
        }
        else
        {
            RunSc($"config {FirewallWindowsService.Name} binPath= \"\\\"{InstalledExe}\\\" --service\" start= auto depend= BFE");
        }

        TryStart();
        EnsureTrayStartup();
    }

    public static void EnsureInstalled() => Install();

    /// <summary>Depois de uma atualização, copia a versão nova para o serviço e o reinicia. Sem serviço instalado, não faz nada.</summary>
    public static void RefreshAfterUpdate()
    {
        if (!IsInstalled()) return;
        TryStop();
        Install();
    }

    // Nome do serviço, da tarefa agendada e da pasta até a v0.18.0.
    private const string LegacyName = "RodrigoTech";
    private static string LegacyDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), LegacyName);
    private static string LegacyExe => Path.Combine(LegacyDir, LegacyName + ".exe");

    /// <summary>
    /// Troca o serviço instalado com o nome antigo pelo atual. O antigo só sai depois que o novo está rodando; se algo falhar,
    /// ele continua lá e a próxima abertura tenta de novo. Devolve true se trocou.
    /// </summary>
    public static bool MigrateLegacy()
    {
        bool hadService = ServiceExists(LegacyName);
        if (!hadService && !File.Exists(LegacyExe)) return false;

        if (hadService)
        {
            Install();
            StopService(LegacyName);
            RunSc($"delete {LegacyName}");
        }

        try { Run("schtasks.exe", $"/Delete /TN \"{LegacyName}Tray\" /F"); } catch { }
        try
        {
            KillProcesses(LegacyName, LegacyExe);
            if (File.Exists(LegacyExe)) File.Delete(LegacyExe);
            if (Directory.Exists(LegacyDir) && !Directory.EnumerateFileSystemEntries(LegacyDir).Any())
                Directory.Delete(LegacyDir);
        }
        catch { }
        return hadService;
    }

    /// <summary>Encerra só os processos abertos a partir de <paramref name="exe"/>; uma cópia portátil não é afetada.</summary>
    private static void KillProcesses(string name, string exe)
    {
        foreach (var proc in Process.GetProcessesByName(name))
            using (proc)
            {
                try
                {
                    if (!string.Equals(proc.MainModule?.FileName, exe, StringComparison.OrdinalIgnoreCase)) continue;
                    proc.Kill();
                    proc.WaitForExit(3000);
                }
                catch { }
            }
    }

    public static void Uninstall()
    {
        if (IsInstalled())
        {
            TryStop();
            try { RunSc($"delete {FirewallWindowsService.Name}"); } catch { }
        }

        try
        {
            Run("schtasks.exe", "/Delete /TN \"RMTechTray\" /F");
        }
        catch { }

        try
        {
            var current = Environment.ProcessPath;
            if (!string.Equals(current, InstalledExe, StringComparison.OrdinalIgnoreCase))
            {
                TerminateInstalledProcesses();
                if (File.Exists(InstalledExe)) File.Delete(InstalledExe);
                if (Directory.Exists(InstallDir) && !Directory.EnumerateFileSystemEntries(InstallDir).Any())
                {
                    Directory.Delete(InstallDir);
                }
            }
        }
        catch { }
    }

    public static void EnsureTrayStartup()
    {
        var command = $"\\\"{InstalledExe}\\\" --tray";
        Run("schtasks.exe", $"/Create /TN \"RMTechTray\" /TR \"{command}\" /SC ONLOGON /RL HIGHEST /F");
    }

    private static void TerminateInstalledProcesses()
    {
        try
        {
            var currentId = Environment.ProcessId;
            foreach (var proc in Process.GetProcessesByName("RMTech"))
            {
                if (proc.Id != currentId)
                {
                    try
                    {
                        proc.Kill();
                        proc.WaitForExit(3000);
                    }
                    catch { }
                }
            }
        }
        catch { }
    }

    private static void TryStop() => StopService(FirewallWindowsService.Name);

    private static void StopService(string name)
    {
        try
        {
            using var service = new ServiceController(name);
            if (service.Status is ServiceControllerStatus.Stopped or ServiceControllerStatus.StopPending)
                return;
            service.Stop();
            service.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(15));
        }
        catch
        {
            // ainda não instalado ou já parado
        }
    }

    private static void TryStart()
    {
        using var service = new ServiceController(FirewallWindowsService.Name);
        if (service.Status is ServiceControllerStatus.Running or ServiceControllerStatus.StartPending)
            return;
        service.Start();
        service.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(20));
    }

    private static void RunSc(string arguments) => Run("sc.exe", arguments);

    private static void Run(string fileName, string arguments)
    {
        var path = Path.IsPathRooted(fileName)
            ? fileName
            : Path.Combine(Environment.SystemDirectory, fileName);
        using var process = Process.Start(new ProcessStartInfo
        {
            FileName = path,
            Arguments = arguments,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        });
        if (process is null)
            throw new InvalidOperationException($"Falha ao executar {fileName}.");
        process.WaitForExit(20000);
    }
}
