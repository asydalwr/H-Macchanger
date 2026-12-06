using System.Windows;
using System.Windows.Threading;
using LocalMacStudio.App.Services;
using LocalMacStudio.App.ViewModels;
using LocalMacStudio.Core.Services;
using LocalMacStudio.Infrastructure.Logging;
using LocalMacStudio.Infrastructure.Persistence;
using LocalMacStudio.Infrastructure.PowerShell;
using LocalMacStudio.Infrastructure.Windows;

namespace LocalMacStudio.App;

public partial class App : Application
{
    private FileAppLogger? _logger;
    private MacChangeOrchestrator? _orchestrator;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _logger = new FileAppLogger();
        DispatcherUnhandledException += OnDispatcherUnhandledException;

        var settingsService = new JsonSettingsService();
        var settings = settingsService.Load();

        var psRunner = new ProcessPowerShellRunner(_logger);
        var privilegeService = new WindowsPrivilegeService(psRunner);
        var adapterProvider = new WindowsNetworkAdapterProvider(
            psRunner,
            _logger,
            TimeSpan.FromSeconds(settings.PowerShellTimeoutSeconds));
        var executionBackend = new WindowsMacExecutionBackend(
            psRunner,
            _logger,
            TimeSpan.FromSeconds(settings.PowerShellTimeoutSeconds));

        var dbInit = new SqliteDatabaseInitializer();
        var historyRepo = new SqliteHistoryRepository(dbInit);
        var snapshotRepo = new SqliteSnapshotRepository(dbInit);

        _orchestrator = new MacChangeOrchestrator(
            adapterProvider,
            executionBackend,
            privilegeService,
            historyRepo,
            snapshotRepo,
            _logger);

        var dialogService = new WpfConfirmationDialogService();
        var mainVm = new MainViewModel(
            adapterProvider,
            _orchestrator,
            privilegeService,
            historyRepo,
            snapshotRepo,
            settingsService,
            dialogService,
            _logger,
            dbInit.DatabasePath);

        var window = new MainWindow(mainVm);
        MainWindow = window;
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _orchestrator?.Dispose();
        _logger?.Info("H-Macchanger exited cleanly.");
        base.OnExit(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _logger?.Error("Unhandled UI exception.", e.Exception);
        MessageBox.Show(
            $"An unexpected error occurred:\n{e.Exception.Message}",
            "H-Macchanger",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }
}
