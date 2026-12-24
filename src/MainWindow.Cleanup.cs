using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;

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

    private IEnumerable<CheckBox> UserChecks => CleanUsers.Children.OfType<CheckBox>();

    private bool _readingUsers;

    /// <summary>Lista os usuários do PC a cada visita, mantendo o que já foi desmarcado.</summary>
    private async void InitCleanup()
    {
        if (_maintenance || _readingUsers) return;
        _readingUsers = true;
        BtnClean.IsEnabled = false;
        try
        {
            var users = await Task.Run(UserProfiles.Read);
            var off = UserChecks.Where(c => c.IsChecked != true).Select(c => ((UserProfile)c.Tag).Folder).ToHashSet(StringComparer.OrdinalIgnoreCase);
            CleanUsers.Children.Clear();
            foreach (var u in users) CleanUsers.Children.Add(UserCheck(u, !off.Contains(u.Folder)));
            CleanUsersStatus.Text = $"{users.Count} usuário(s) com perfil neste PC";
            BtnClean.IsEnabled = !_maintenance;
        }
        catch (Exception ex) { CleanUsersStatus.Text = $"Não foi possível listar os usuários: {ex.Message}"; }
        finally { _readingUsers = false; }
    }

    private static CheckBox UserCheck(UserProfile u, bool on)
    {
        string state = u.IsCurrent ? "você" : u.Connected ? "conectado agora"
            : u.LastUse is { } d ? $"último uso em {d:dd/MM/yyyy}" : "desconectado";
        if (u.Sid == null) state = "pasta sem perfil no Windows";
        else if (u.Account == null) state += " · conta excluída ou AD fora de alcance";
        var detail = new TextBlock { Text = $"{state} · {u.Folder}", FontSize = 11, TextWrapping = TextWrapping.Wrap };
        detail.SetResourceReference(TextBlock.ForegroundProperty, "Faint");
        var text = new StackPanel();
        text.Children.Add(new TextBlock { Text = u.Name });
        text.Children.Add(detail);
        var check = new CheckBox { Content = text, Tag = u, IsChecked = on, Margin = new Thickness(0, 0, 0, 10) };
        System.Windows.Automation.AutomationProperties.SetName(check, u.Name);
        return check;
    }

    private void BtnCleanAllUsers_Click(object sender, RoutedEventArgs e)
    {
        bool on = UserChecks.Any(c => c.IsChecked != true);
        foreach (var c in UserChecks) c.IsChecked = on;
    }

    private async void BtnClean_Click(object sender, RoutedEventArgs e)
    {
        if (!CanStartMaintenance()) return;
        var picked = UserChecks.Where(c => c.IsChecked == true).Select(c => ((UserProfile)c.Tag).Folder).ToHashSet(StringComparer.OrdinalIgnoreCase);
        List<UserProfile> users;
        BtnClean.IsEnabled = false;
        // Relê na hora: alguém pode ter entrado ou saído desde que a página abriu.
        try { users = (await Task.Run(UserProfiles.Read)).Where(u => picked.Contains(u.Folder)).ToList(); }
        catch (Exception ex)
        {
            MessageBox.Show($"Não foi possível listar os usuários: {ex.Message}", "Limpeza", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        finally { BtnClean.IsEnabled = true; }
        if (!CanStartMaintenance()) return; // algo pode ter começado durante a leitura
        var options = new CleanupOptions(users, CleanBrowsers.IsChecked == true, CleanBin.IsChecked == true, CleanOtherBins.IsChecked == true,
                                         CleanWinOld.IsChecked == true, CleanDumps.IsChecked == true);
        string warn = "";
        var others = users.Where(u => u.Connected && !u.IsCurrent).Select(u => u.Name).ToList();
        if (options.Browsers && users.Any(u => u.Connected)) warn += "\n• Chrome, Edge e Firefox dos usuários marcados serão fechados. Salve o que estiver aberto.";
        if (others.Count > 0) warn += $"\n• Também conectado(s) neste PC: {string.Join(", ", others)}. Avise antes de continuar.";
        if (options.RecycleBin) warn += "\n• A sua Lixeira será esvaziada. Não dá para desfazer.";
        if (options.OtherBins && users.Any(u => !u.IsCurrent)) warn += "\n• A Lixeira dos outros usuários marcados será esvaziada. Não dá para desfazer.";
        if (options.WindowsOld) warn += "\n• A pasta Windows.old será removida: não será mais possível voltar à versão anterior do Windows.";
        if (options.Dumps) warn += "\n• Os registros de tela azul serão apagados.";
        if (MessageBox.Show((users.Count == 0 ? "Limpar só os itens do sistema, sem nenhum usuário?"
                                : $"Limpar os itens do sistema e os arquivos temporários de {users.Count} usuário(s)?\n\n{string.Join("\n", users.Take(12).Select(u => u.Name))}" +
                                  (users.Count > 12 ? $"\ne mais {users.Count - 12}" : "")) + (warn == "" ? "" : "\n" + warn),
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
        BtnClean.IsEnabled = CleanOptions.IsEnabled = CleanUsersCard.IsEnabled = BtnDriveReset.IsEnabled = !on;
    }

    private static void Append(TextBox box, string line)
    {
        box.AppendText((box.Text.Length > 0 ? "\n" : "") + line);
        box.ScrollToEnd();
    }
}
