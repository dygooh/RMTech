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
        if (!Updater.IsSupported) return;
        _updateTimer = new DispatcherTimer { Interval = TimeSpan.FromHours(6) }; // o app pode ficar dias aberto na bandeja
        _updateTimer.Tick += async (_, _) => await CheckUpdateAsync();
        _updateTimer.Start();
        Closed += (_, _) => _updateTimer.Stop();
        _ = CheckUpdateAsync();
    }

    private async Task CheckUpdateAsync()
    {
        if (_updating) return;
        try
        {
            var found = await Updater.CheckAsync();
            if (_updating || found == null) return;
            _update = found;
        }
        catch { return; } // sem internet ou GitHub fora do ar: tenta de novo depois
        UpdateText.Text = $"A versão {_update.Version} está disponível.";
        UpdateCard.Visibility = Visibility.Visible;
    }

    private async void BtnUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (_update == null || _updating) return;
        if (TestRunning || AnyBenchRunning || _ocRunning || _installingPawnIO)
        {
            MessageBox.Show("Há um teste em andamento. Espere terminar (ou pare o teste) e clique em ATUALIZAR de novo.",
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
