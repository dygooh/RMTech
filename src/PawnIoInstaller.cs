using System.Diagnostics;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;

namespace ResetExplode;

/// <summary>Instala o driver PawnIO a partir do instalador oficial embutido no .exe (Drivers\PawnIO), sem internet.</summary>
public static class PawnIoInstaller
{
    private const string ResourceName = "Drivers/PawnIO/PawnIO_setup.exe";

    public sealed record Result(bool Ok, bool NeedsReboot, string? Error);

    public static async Task<Result> InstallAsync()
    {
        string? dir = null;
        try
        {
            dir = CreateAdminOnlyFolder();
            string exe = Path.Combine(dir, "PawnIO_setup.exe");
            await ExtractAsync(exe);

            // Mesmos parâmetros que o winget usa.
            using var p = Process.Start(new ProcessStartInfo(exe, "-install -silent")
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = dir
            })!;
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
            try { await p.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException) { return new(false, false, "o instalador demorou demais para responder."); }

            bool reboot = p.ExitCode == 3010;
            if (p.ExitCode != 0 && !reboot) return new(false, false, $"o instalador retornou o código {p.ExitCode}.");
            if (!SensorMonitor.IsPawnIOInstalled) return new(false, false, "o instalador terminou, mas o driver não foi registrado no Windows.");
            return new(true, reboot, null);
        }
        catch (Exception ex) { return new(false, false, ex.Message); }
        finally
        {
            if (dir != null) try { Directory.Delete(dir, true); } catch { }
        }
    }

    /// <summary>
    /// O instalador roda como administrador, então não pode passar pelo %TEMP% do usuário: outro programa sem privilégio
    /// conseguiria trocar o arquivo antes da execução. A pasta fica no Temp do Windows, acessível só a administradores.
    /// </summary>
    private static string CreateAdminOnlyFolder()
    {
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        foreach (var sid in new[] { WellKnownSidType.BuiltinAdministratorsSid, WellKnownSidType.LocalSystemSid })
            security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(sid, null), FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));

        var dir = new DirectoryInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp",
                                                 $"RodrigoTech-{Guid.NewGuid():N}"));
        dir.Create(security);
        return dir.FullName;
    }

    private static async Task ExtractAsync(string file)
    {
        // RecursiveDir do MSBuild pode deixar "\" no nome do recurso.
        var asm = typeof(PawnIoInstaller).Assembly;
        string name = asm.GetManifestResourceNames().FirstOrDefault(n => n.Replace('\\', '/') == ResourceName)
                      ?? throw new FileNotFoundException("o PawnIO não está incluído nesta versão do RodrigoTech.");
        await using var src = asm.GetManifestResourceStream(name)!;
        await using var dst = File.Create(file);
        await src.CopyToAsync(dst);
    }
}
