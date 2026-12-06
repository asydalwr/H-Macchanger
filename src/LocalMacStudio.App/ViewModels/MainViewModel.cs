using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LocalMacStudio.App.Services;
using LocalMacStudio.Core.Interfaces;
using LocalMacStudio.Core.Models;
using LocalMacStudio.Core.Services;

namespace LocalMacStudio.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    private readonly INetworkAdapterProvider _adapterProvider;
    private readonly IPrivilegeService _privilegeService;
    private readonly IHistoryRepository _historyRepository;
    private readonly ISnapshotRepository _snapshotRepository;
    private readonly ISettingsService _settingsService;
    private readonly IAppLogger _logger;
    private readonly List<AdapterItemViewModel> _allAdapterItems = [];

    [ObservableProperty] private int _selectedTabIndex;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _isAdministrator;
    [ObservableProperty] private string _powerShellPolicy = "Checking...";
    [ObservableProperty] private FlowDirection _currentFlowDirection = FlowDirection.RightToLeft;
    [ObservableProperty] private AppThemeMode _currentTheme = AppThemeMode.Dark;
    [ObservableProperty] private AppLanguage _currentLanguage = AppLanguage.Arabic;
    [ObservableProperty] private string _statusBannerMessage = string.Empty;

    // Dashboard KPIs
    [ObservableProperty] private int _totalAdaptersCount;
    [ObservableProperty] private int _changeableAdaptersCount;
    [ObservableProperty] private int _unsupportedAdaptersCount;
    [ObservableProperty] private string _lastOperationDisplay = "—";
    [ObservableProperty] private string _lastChangeDateDisplay = "—";
    [ObservableProperty] private bool _showIneligibleAdapters = true;
    [ObservableProperty] private AdapterItemViewModel? _selectedDashboardAdapter;

    public MainViewModel(
        INetworkAdapterProvider adapterProvider,
        MacChangeOrchestrator orchestrator,
        IPrivilegeService privilegeService,
        IHistoryRepository historyRepository,
        ISnapshotRepository snapshotRepository,
        ISettingsService settingsService,
        IConfirmationDialogService dialogService,
        IAppLogger logger,
        string databasePath)
    {
        _adapterProvider = adapterProvider;
        _privilegeService = privilegeService;
        _historyRepository = historyRepository;
        _snapshotRepository = snapshotRepository;
        _settingsService = settingsService;
        _logger = logger;

        AppSettings initialSettings = _settingsService.Load();
        _showIneligibleAdapters = initialSettings.ShowIneligibleAdapters;
        _currentTheme = initialSettings.Theme;
        _currentLanguage = initialSettings.Language;
        CurrentFlowDirection = AppearanceService.Apply(initialSettings.Language, initialSettings.Theme);

        ChangeMac = new ChangeMacViewModel(
            adapterProvider,
            orchestrator,
            settingsService,
            dialogService,
            RefreshAllAsync);

        RestoreMac = new RestoreMacViewModel(
            adapterProvider,
            orchestrator,
            snapshotRepository,
            settingsService,
            dialogService,
            RefreshAllAsync);

        History = new HistoryViewModel(historyRepository, dialogService, logger);
        Settings = new SettingsViewModel(settingsService, logger, databasePath, OnAppearanceOrSettingsChanged);
    }

    public ObservableCollection<AdapterItemViewModel> VisibleAdapters { get; } = [];
    public ObservableCollection<AdapterItemViewModel> EligibleAdapters { get; } = [];

    public ChangeMacViewModel ChangeMac { get; }
    public RestoreMacViewModel RestoreMac { get; }
    public HistoryViewModel History { get; }
    public SettingsViewModel Settings { get; }

    public string AdminStatusText => IsAdministrator
        ? AppearanceService.GetString("AdminActive", "Administrator: Active")
        : AppearanceService.GetString("AdminMissing", "Standard User");

    public string ThemeToggleButtonText => CurrentTheme == AppThemeMode.Dark
        ? AppearanceService.GetString("BtnToggleThemeToLight", "Light Mode")
        : AppearanceService.GetString("BtnToggleThemeToDark", "Dark Mode");

    public string LanguageToggleButtonText => AppearanceService.GetString("BtnToggleLanguage", "English");

    partial void OnShowIneligibleAdaptersChanged(bool value)
    {
        ApplyDashboardFilter();
    }

    [RelayCommand]
    public async Task InitializeAsync()
    {
        try
        {
            await _historyRepository.InitializeAsync();
            await _snapshotRepository.InitializeAsync();
            await RefreshAllAsync();
        }
        catch (Exception ex)
        {
            _logger.Error("Initialization failed.", ex);
            StatusBannerMessage = ex.Message;
        }
    }

    [RelayCommand]
    public async Task RefreshAllAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            AppSettings settings = _settingsService.Load();
            IsAdministrator = _privilegeService.IsAdministrator();
            OnPropertyChanged(nameof(AdminStatusText));
            PowerShellPolicy = await _privilegeService.GetPowerShellExecutionPolicyAsync();

            IReadOnlyList<NetworkAdapterInfo> rawAdapters = await _adapterProvider.GetAdaptersAsync(settings.QueryAllDriverProperties);
            string? previousGuid = SelectedDashboardAdapter?.InterfaceGuid;

            _allAdapterItems.Clear();
            EligibleAdapters.Clear();

            foreach (NetworkAdapterInfo adapter in rawAdapters)
            {
                AdapterSnapshot? snapshot = await _snapshotRepository.GetLatestSnapshotAsync(adapter.InterfaceGuid);
                var vm = new AdapterItemViewModel(adapter, snapshot);
                _allAdapterItems.Add(vm);
                if (vm.IsEligible)
                {
                    EligibleAdapters.Add(vm);
                }
            }

            TotalAdaptersCount = _allAdapterItems.Count;
            ChangeableAdaptersCount = _allAdapterItems.Count(a =>
                a.IsEligible &&
                (a.CapabilityStatus == MacSupportStatus.Supported || a.CapabilityStatus == MacSupportStatus.PossiblySupported));
            UnsupportedAdaptersCount = _allAdapterItems.Count - ChangeableAdaptersCount;

            ApplyDashboardFilter(previousGuid);

            ChangeMac.UpdateAvailableAdapters(EligibleAdapters);
            RestoreMac.UpdateAvailableAdapters(EligibleAdapters);

            MacHistoryEntry? latest = await _historyRepository.GetLatestAsync();
            if (latest is not null)
            {
                LastOperationDisplay = $"{latest.OperationType} — {latest.ResultStatus} ({latest.AdapterName})";
                LastChangeDateDisplay = latest.TimestampUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
            }
            else
            {
                LastOperationDisplay = "—";
                LastChangeDateDisplay = "—";
            }

            History.UpdateAdapterFilterList(_allAdapterItems);
            await History.LoadHistoryAsync();
        }
        catch (Exception ex)
        {
            _logger.Error("Failed to refresh network adapters.", ex);
            StatusBannerMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void Navigate(string indexStr)
    {
        if (int.TryParse(indexStr, out int idx))
        {
            SelectedTabIndex = idx;
        }
    }

    [RelayCommand]
    private void RestartAsAdministrator()
    {
        try
        {
            string? exePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exePath))
            {
                return;
            }

            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                UseShellExecute = true,
                Verb = "runas"
            };
            Process.Start(psi);
            Application.Current.Shutdown();
        }
        catch (Exception ex)
        {
            _logger.Warn($"Elevation cancelled or failed: {ex.Message}");
            StatusBannerMessage = ex.Message;
        }
    }

    private void ApplyDashboardFilter(string? preferredGuid = null)
    {
        string? targetGuid = preferredGuid ?? SelectedDashboardAdapter?.InterfaceGuid;
        VisibleAdapters.Clear();

        foreach (AdapterItemViewModel item in _allAdapterItems)
        {
            if (ShowIneligibleAdapters || item.IsEligible)
            {
                VisibleAdapters.Add(item);
            }
        }

        SelectedDashboardAdapter = VisibleAdapters.FirstOrDefault(a =>
            string.Equals(a.InterfaceGuid, targetGuid, StringComparison.OrdinalIgnoreCase))
            ?? VisibleAdapters.FirstOrDefault();
    }

    [RelayCommand]
    private void ToggleTheme()
    {
        AppSettings current = _settingsService.Load();
        AppThemeMode nextTheme = CurrentTheme == AppThemeMode.Dark ? AppThemeMode.Light : AppThemeMode.Dark;
        AppSettings updated = current with { Theme = nextTheme };
        _settingsService.Save(updated);

        CurrentTheme = nextTheme;
        CurrentFlowDirection = AppearanceService.Apply(updated.Language, updated.Theme);
        Settings.LoadFromService();
        NotifyAppearanceLabels();
        _logger.Info($"Theme switched to {nextTheme}.");
    }

    [RelayCommand]
    private void ToggleLanguage()
    {
        AppSettings current = _settingsService.Load();
        AppLanguage nextLang = CurrentLanguage == AppLanguage.Arabic ? AppLanguage.English : AppLanguage.Arabic;
        AppSettings updated = current with { Language = nextLang };
        _settingsService.Save(updated);

        CurrentLanguage = nextLang;
        CurrentFlowDirection = AppearanceService.Apply(updated.Language, updated.Theme);
        Settings.LoadFromService();
        NotifyAppearanceLabels();
        _logger.Info($"Language switched to {nextLang}.");
    }

    private void NotifyAppearanceLabels()
    {
        OnPropertyChanged(nameof(AdminStatusText));
        OnPropertyChanged(nameof(ThemeToggleButtonText));
        OnPropertyChanged(nameof(LanguageToggleButtonText));
    }

    private async Task OnAppearanceOrSettingsChanged(AppSettings updated)
    {
        CurrentTheme = updated.Theme;
        CurrentLanguage = updated.Language;
        CurrentFlowDirection = AppearanceService.Apply(updated.Language, updated.Theme);
        ShowIneligibleAdapters = updated.ShowIneligibleAdapters;
        NotifyAppearanceLabels();
        await RefreshAllAsync();
    }
}
