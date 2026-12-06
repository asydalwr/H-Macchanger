using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LocalMacStudio.App.Services;
using LocalMacStudio.Core.Interfaces;
using LocalMacStudio.Core.Models;
using LocalMacStudio.Core.Services;

namespace LocalMacStudio.App.ViewModels;

public sealed partial class RestoreMacViewModel : ObservableObject
{
    private readonly INetworkAdapterProvider _adapterProvider;
    private readonly MacChangeOrchestrator _orchestrator;
    private readonly ISnapshotRepository _snapshotRepository;
    private readonly ISettingsService _settingsService;
    private readonly IConfirmationDialogService _dialogService;
    private readonly Func<Task> _refreshParentAsync;

    [ObservableProperty] private AdapterItemViewModel? _selectedAdapter;
    [ObservableProperty] private AdapterSnapshot? _currentSnapshot;
    [ObservableProperty] private bool _isExecuting;
    [ObservableProperty] private MacOperationResult? _lastResult;

    public RestoreMacViewModel(
        INetworkAdapterProvider adapterProvider,
        MacChangeOrchestrator orchestrator,
        ISnapshotRepository snapshotRepository,
        ISettingsService settingsService,
        IConfirmationDialogService dialogService,
        Func<Task> refreshParentAsync)
    {
        _adapterProvider = adapterProvider;
        _orchestrator = orchestrator;
        _snapshotRepository = snapshotRepository;
        _settingsService = settingsService;
        _dialogService = dialogService;
        _refreshParentAsync = refreshParentAsync;
    }

    public ObservableCollection<AdapterItemViewModel> AvailableAdapters { get; } = [];

    public bool CanRestorePrevious => !IsExecuting && SelectedAdapter is not null && CurrentSnapshot is not null;

    public bool CanRestoreFactory =>
        !IsExecuting &&
        SelectedAdapter is not null &&
        SelectedAdapter.Adapter.Capability.FactoryRestoreStatus == FactoryRestoreSupportStatus.VerifiedDriverReset;

    public string PreviousSnapshotSummary => CurrentSnapshot is not null
        ? $"Saved MAC: {CurrentSnapshot.PreviousMac} (Captured: {CurrentSnapshot.CapturedAtUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss})"
        : "No previous state snapshot recorded by H-Macchanger for this adapter.";

    public string FactoryStatusTitle => SelectedAdapter?.Adapter.Capability.FactoryRestoreStatus switch
    {
        FactoryRestoreSupportStatus.AlreadyAtFactory => "Already at Factory MAC",
        FactoryRestoreSupportStatus.VerifiedDriverReset => "Verified Driver Default Reset Available",
        FactoryRestoreSupportStatus.UnprovenPreexistingCustom => "Pre-existing Custom MAC (Factory Restore Unproven)",
        _ => "Factory Restore Unavailable"
    };

    public string FactoryStatusDetails => SelectedAdapter?.Adapter.Capability.FactoryRestoreReason ?? "Select an adapter to inspect.";

    public void UpdateAvailableAdapters(IEnumerable<AdapterItemViewModel> eligible)
    {
        string? prevGuid = SelectedAdapter?.InterfaceGuid;
        AvailableAdapters.Clear();
        foreach (AdapterItemViewModel item in eligible)
        {
            AvailableAdapters.Add(item);
        }

        SelectedAdapter = AvailableAdapters.FirstOrDefault(a =>
            string.Equals(a.InterfaceGuid, prevGuid, StringComparison.OrdinalIgnoreCase))
            ?? AvailableAdapters.FirstOrDefault();
    }

    partial void OnSelectedAdapterChanged(AdapterItemViewModel? value)
    {
        _ = LoadSnapshotAndRefreshStateAsync(value);
    }

    partial void OnIsExecutingChanged(bool value)
    {
        NotifyButtonStates();
    }

    private async Task LoadSnapshotAndRefreshStateAsync(AdapterItemViewModel? item)
    {
        CurrentSnapshot = item is not null
            ? await _snapshotRepository.GetLatestSnapshotAsync(item.InterfaceGuid)
            : null;
        NotifyButtonStates();
    }

    private void NotifyButtonStates()
    {
        OnPropertyChanged(nameof(CanRestorePrevious));
        OnPropertyChanged(nameof(CanRestoreFactory));
        OnPropertyChanged(nameof(PreviousSnapshotSummary));
        OnPropertyChanged(nameof(FactoryStatusTitle));
        OnPropertyChanged(nameof(FactoryStatusDetails));
        RestorePreviousCommand.NotifyCanExecuteChanged();
        RestoreFactoryCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanRestorePrevious))]
    private async Task RestorePreviousAsync()
    {
        if (SelectedAdapter is null || CurrentSnapshot is null || IsExecuting)
        {
            return;
        }

        ConnectivitySafetyReport safety = await _adapterProvider.AssessConnectivitySafetyAsync(SelectedAdapter.Adapter);
        AppSettings settings = _settingsService.Load();

        bool confirmed = !settings.RequireConfirmationBeforeChange || _dialogService.ConfirmMacOperation(
            new ConfirmationContext(
                SelectedAdapter.CleanName,
                SelectedAdapter.InterfaceGuid,
                "Restore Previous MAC",
                SelectedAdapter.CurrentMacDisplay,
                CurrentSnapshot.PreviousMac,
                safety));

        if (!confirmed)
        {
            return;
        }

        IsExecuting = true;
        try
        {
            LastResult = await _orchestrator.ExecuteAsync(new MacOperationRequest
            {
                AdapterGuid = SelectedAdapter.InterfaceGuid,
                Mode = MacChangeMode.RestorePrevious,
                UserConfirmed = true,
                RestartWaitTimeoutSeconds = settings.AdapterRestartWaitSeconds
            });
            await _refreshParentAsync();
            await LoadSnapshotAndRefreshStateAsync(SelectedAdapter);
        }
        finally
        {
            IsExecuting = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanRestoreFactory))]
    private async Task RestoreFactoryAsync()
    {
        if (SelectedAdapter is null || IsExecuting)
        {
            return;
        }

        ConnectivitySafetyReport safety = await _adapterProvider.AssessConnectivitySafetyAsync(SelectedAdapter.Adapter);
        AppSettings settings = _settingsService.Load();

        bool confirmed = !settings.RequireConfirmationBeforeChange || _dialogService.ConfirmMacOperation(
            new ConfirmationContext(
                SelectedAdapter.CleanName,
                SelectedAdapter.InterfaceGuid,
                "Restore Factory MAC",
                SelectedAdapter.CurrentMacDisplay,
                SelectedAdapter.PermanentMacDisplay,
                safety));

        if (!confirmed)
        {
            return;
        }

        IsExecuting = true;
        try
        {
            LastResult = await _orchestrator.ExecuteAsync(new MacOperationRequest
            {
                AdapterGuid = SelectedAdapter.InterfaceGuid,
                Mode = MacChangeMode.RestoreFactory,
                UserConfirmed = true,
                RestartWaitTimeoutSeconds = settings.AdapterRestartWaitSeconds
            });
            await _refreshParentAsync();
            await LoadSnapshotAndRefreshStateAsync(SelectedAdapter);
        }
        finally
        {
            IsExecuting = false;
        }
    }
}
