using System.Diagnostics;
using System.Windows;

namespace ResetExplode;

// Abas FERRAMENTAS · Limpeza e FERRAMENTAS · Google Drive.
public partial class MainWindow
{
    private bool _maintenance; // limpeza ou reinício do Drive em andamento
    private string? _cleanLog;

    private void InitMaintenance()
        => Closing += (_, e) =>
        {
            // Fechar no meio poderia deixar o Windows Update parado ou o Drive sem reabrir.
            if (!_maintenance) return;
            e.Cancel = true;
            MessageBox.Show("Há uma limpeza em andamento. Espere terminar para fechar o RMTech.", "RMTech",
                            MessageBoxButton.OK, MessageBoxImage.Information);
        };

    private bool CanStartMaintenance()
    {
        if (_maintenance || !RequireAdmin()) return false;
        if (!TestRunning && !AnyBenchRunning && !_ocRunning && !_installingPawnIO && !_updating) return true;
        MessageBox.Show("Há um teste ou uma instalação em andamento. Espere terminar e tente de novo.", "RMTech",
                        MessageBoxButton.OK, MessageBoxImage.Information);
        return false;
    }

    private async void BtnClean_Click(object sender, RoutedEventArgs e)
    {
        if (!CanStartMaintenance()) return;
        var options = new CleanupOptions(CleanBrowsers.IsChecked == true, CleanBin.IsChecked == true,
                                         CleanWinOld.IsChecked == true, CleanDumps.IsChecked == true);
        string warn = "";
        if (options.Browsers) warn += "\n• Chrome, Edge e Firefox serão fechados. Salve o que estiver aberto.";
        if (options.RecycleBin) warn += "\n• A Lixeira será esvaziada. Não dá para desfazer.";
        if (options.WindowsOld) warn += "\n• A pasta Windows.old será removida: não será mais possível voltar à versão anterior do Windows.";
        if (options.Dumps) warn += "\n• Os registros de tela azul serão apagados.";
        if (MessageBox.Show("Limpar arquivos temporários e caches deste PC, de todos os usuários?" + (warn == "" ? "" : "\n" + warn),
                            "Limpeza", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;

        CleanOutput.Clear();
        CleanOutputCard.Visibility = Visibility.Visible;
        BtnCleanLog.Visibility = Visibility.Collapsed;
        BtnClean.Content = "LIMPANDO…";
        SetMaintenance(true);
        var cleanup = new Cleanup(options, line => Dispatcher.BeginInvoke(() => Append(CleanOutput, line)));
        try { await Task.Run(cleanup.Run); }
        catch (Exception ex) { Append(CleanOutput, $"[ERRO] {ex.Message}"); }
        finally
        {
            SetMaintenance(false);
            BtnClean.Content = "LIMPAR AGORA";
        }
        _cleanLog = cleanup.LogFile;
        if (_cleanLog != null) BtnCleanLog.Visibility = Visibility.Visible;
    }

    private void BtnCleanLog_Click(object sender, RoutedEventArgs e)
    {
        if (_cleanLog != null) using (Process.Start("notepad.exe", $"\"{_cleanLog}\"")) { }
    }

    private async void InitGoogleDrive()
    {
        if (_maintenance) return;
        try
        {
            var s = await Task.Run(GoogleDriveReset.Read);
            DriveStatus.Text = s.Exe == null ? "Google Drive não encontrado neste PC."
                : $"Versão {s.Version} · {(s.Running ? "em execução" : "fechado")} · {(s.CacheExists ? "com cache local" : "sem cache local")}";
            DrivePath.Text = s.CacheFolder;
            BtnDriveReset.IsEnabled = s.Exe != null && !_maintenance;
        }
        catch (Exception ex) { DriveStatus.Text = $"Não foi possível ler o estado do Drive: {ex.Message}"; }
    }

    private async void BtnDriveReset_Click(object sender, RoutedEventArgs e)
    {
        if (!CanStartMaintenance()) return;
        if (MessageBox.Show("Reiniciar o Google Drive e apagar o cache local?\n\n" +
                            "• Arquivos que ainda não terminaram de enviar para a nuvem serão PERDIDOS. " +
                            "Antes de continuar, abra o ícone do Drive ao lado do relógio e confira se está tudo sincronizado.\n" +
                            "• Feche os arquivos abertos a partir do Drive.\n" +
                            "• Será preciso entrar de novo com a conta Google.",
                            "Google Drive", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;

        DriveOutput.Clear();
        DriveOutputCard.Visibility = Visibility.Visible;
        SetMaintenance(true);
        string? error;
        try { error = await Task.Run(() => GoogleDriveReset.Run(line => Dispatcher.BeginInvoke(() => Append(DriveOutput, line)))); }
        catch (Exception ex) { error = ex.Message; }
        finally { SetMaintenance(false); }
        Append(DriveOutput, error ?? "Concluído. Faça login com a conta Google quando o Drive abrir.");
        InitGoogleDrive();
    }

    private void SetMaintenance(bool on)
    {
        _maintenance = on;
        BtnClean.IsEnabled = CleanOptions.IsEnabled = BtnDriveReset.IsEnabled = !on;
    }

    private static void Append(System.Windows.Controls.TextBox box, string line)
    {
        box.AppendText((box.Text.Length > 0 ? "\n" : "") + line);
        box.ScrollToEnd();
    }
}
