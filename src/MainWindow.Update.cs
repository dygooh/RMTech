using System.Windows;
using System.Windows.Threading;

namespace ResetExplode;

// Atualização automática pelas releases do GitHub (aviso no menu lateral).
public partial class MainWindow
{
    private UpdateInfo? _update;
    private bool _updating;
    private DispatcherTimer? _updateTimer;

    private void InitUpdater()
    {
        SideVersion.Text = $"v{Updater.Current}";
        if (!Updater.IsSupported)
        {
            BtnCheckUpdate.Visibility = Visibility.Collapsed;
            return;
        }
        _updateTimer = new DispatcherTimer { Interval = TimeSpan.FromHours(6) }; // o app pode ficar dias aberto na bandeja
        _updateTimer.Tick += async (_, _) => await CheckUpdateAsync();
        _updateTimer.Start();
        Closed += (_, _) => _updateTimer.Stop();
        _ = CheckUpdateAsync();
    }

    private enum UpdateCheck { Found, UpToDate, Failed }

    private async Task<UpdateCheck> CheckUpdateAsync()
    {
        UpdateInfo? found;
        try { found = await Updater.CheckAsync(); }
        catch { return UpdateCheck.Failed; } // sem internet ou GitHub fora do ar: tenta de novo depois
        if (found == null) return UpdateCheck.UpToDate;
        if (_updating) return UpdateCheck.Found; // não mexe no aviso durante o download
        _update = found;
        UpdateText.Text = $"A versão {found.Version} está disponível.";
        UpdateCard.Visibility = Visibility.Visible;
        return UpdateCheck.Found;
    }

    private async void BtnCheckUpdate_Click(object sender, RoutedEventArgs e)
    {
        object label = BtnCheckUpdate.Content;
        BtnCheckUpdate.IsEnabled = false;
        BtnCheckUpdate.Content = "Verificando…";
        BtnCheckUpdate.Content = await CheckUpdateAsync() switch
        {
            UpdateCheck.Found => "Nova versão disponível",
            UpdateCheck.UpToDate => "Você está em dia",
            _ => "GitHub não respondeu"
        };
        await Task.Delay(TimeSpan.FromSeconds(4)); // tempo de ler o resultado
        BtnCheckUpdate.Content = label;
        BtnCheckUpdate.IsEnabled = true;
    }

    private async void BtnUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (_update == null || _updating) return;
        if (TestRunning || AnyBenchRunning || _ocRunning || _installingPawnIO || _maintenance)
        {
            MessageBox.Show("Há um teste ou uma limpeza em andamento. Espere terminar (ou pare o teste) e clique em ATUALIZAR de novo.",
                            "RMTech", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        // Janela travada: a troca fecha o app, então nada novo pode começar durante o download.
        _updating = true;
        Root.IsEnabled = false;
        try
        {
            var progress = new Progress<double>(f => { if (_updating) UpdateText.Text = $"Baixando… {f:P0}"; });
            await Updater.InstallAsync(_update, progress);
            App.CurrentApp.ExitApp();
        }
        catch (Exception ex)
        {
            _updating = false;
            Root.IsEnabled = true;
            UpdateText.Text = $"A versão {_update.Version} está disponível.";
            MessageBox.Show($"Não foi possível atualizar: {ex.Message}\n\nA versão atual continua funcionando.",
                            "RMTech", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
