using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LocalMacStudio.App.Services;
using LocalMacStudio.Core.Interfaces;
using LocalMacStudio.Core.Models;
using LocalMacStudio.Core.Services;

namespace LocalMacStudio.App.ViewModels;

public sealed partial class ChangeMacViewModel : ObservableObject
{
    private readonly INetworkAdapterProvider _adapterProvider;
    private readonly MacChangeOrchestrator _orchestrator;
    private readonly ISettingsService _settingsService;
    private readonly IConfirmationDialogService _dialogService;
    private readonly Func<Task> _refreshParentAsync;
    private CancellationTokenSource? _activeCts;

    [ObservableProperty] private AdapterItemViewModel? _selectedAdapter;
    [ObservableProperty] private bool _isRandomMode = true;
    [ObservableProperty] private bool _isCustomMode;
    [ObservableProperty] private string _macInput = string.Empty;
    [ObservableProperty] private string _requestedMacPending = string.Empty;
    [ObservableProperty] private string _validationMessage = string.Empty;
    [ObservableProperty] private bool _isValidationValid;
    [ObservableProperty] private string _safetyWarningsText = string.Empty;
    [ObservableProperty] private bool _hasRdpWarning;
    [ObservableProperty] private bool _isExecuting;
    [ObservableProperty] private MacOperationResult? _lastResult;

    public ChangeMacViewModel(
        INetworkAdapterProvider adapterProvider,
        MacChangeOrchestrator orchestrator,
        ISettingsService settingsService,
        IConfirmationDialogService dialogService,
        Func<Task> refreshParentAsync)
    {
        _adapterProvider = adapterProvider;
        _orchestrator = orchestrator;
        _settingsService = settingsService;
        _dialogService = dialogService;
        _refreshParentAsync = refreshParentAsync;
    }

    public ObservableCollection<AdapterItemViewModel> AvailableAdapters { get; } = [];

    public bool CanApply => !IsExecuting && SelectedAdapter is not null &&
                            SelectedAdapter.CapabilityStatus != MacSupportStatus.Unsupported;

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

    partial void OnIsRandomModeChanged(bool value)
    {
        if (value)
        {
            IsCustomMode = false;
            if (string.IsNullOrWhiteSpace(MacInput))
            {
                GenerateRandom();
            }
        }
    }

    partial void OnIsCustomModeChanged(bool value)
    {
        if (value)
        {
            IsRandomMode = false;
        }
    }

    partial void OnSelectedAdapterChanged(AdapterItemViewModel? value)
    {
        OnPropertyChanged(nameof(CanApply));
        ApplyCommand.NotifyCanExecuteChanged();
        _ = UpdateSafetyWarningsAsync(value);
    }

    partial void OnIsExecutingChanged(bool value)
    {
        OnPropertyChanged(nameof(CanApply));
        ApplyCommand.NotifyCanExecuteChanged();
        CancelOperationCommand.NotifyCanExecuteChanged();
    }

    private async Task UpdateSafetyWarningsAsync(AdapterItemViewModel? item)
    {
        if (item is null)
        {
            SafetyWarningsText = string.Empty;
            HasRdpWarning = false;
            return;
        }

        ConnectivitySafetyReport report = await _adapterProvider.AssessConnectivitySafetyAsync(item.Adapter);
        HasRdpWarning = report.ActiveRdpSessionDetected;
        SafetyWarningsText = string.Join(Environment.NewLine, report.Warnings);
    }

    [RelayCommand]
    private void GenerateRandom()
    {
        MacAddressValue generated = RandomMacGenerator.Generate(
            SelectedAdapter?.Adapter.CurrentMac,
            SelectedAdapter?.Adapter.PermanentMac);
        MacInput = generated.ToDashString();
        IsRandomMode = true;
        ValidateInput();
    }

    [RelayCommand]
    private void ValidateInput()
    {
        MacValidationResult res = MacAddressValidator.ValidateForCustomChange(
            MacInput,
            SelectedAdapter?.Adapter.CurrentMac,
            rejectSameAsCurrent: false);

        IsValidationValid = res.IsValid;
        ValidationMessage = res.IsValid
            ? $"Valid Unicast Locally Administered MAC: {res.ParsedMac!.Value.ToDashString()}"
            : res.ErrorMessage;
    }

    [RelayCommand(CanExecute = nameof(CanApply))]
    private async Task ApplyAsync()
    {
        if (SelectedAdapter is null || IsExecuting)
        {
            return;
        }

        MacChangeMode mode = IsRandomMode ? MacChangeMode.GenerateRandom : MacChangeMode.Custom;
        if (mode == MacChangeMode.Custom || !string.IsNullOrWhiteSpace(MacInput))
        {
            ValidateInput();
            if (!IsValidationValid)
            {
                return;
            }
        }
        else if (mode == MacChangeMode.GenerateRandom)
        {
            GenerateRandom();
        }

        // If Random mode was chosen and user kept generated MAC, pass Custom or GenerateRandom:
        // Passing Custom with the previewed generated address ensures the exact previewed MAC is applied & verified!
        string targetDisplay = MacInput.Trim();
        ConnectivitySafetyReport safety = await _adapterProvider.AssessConnectivitySafetyAsync(SelectedAdapter.Adapter);
        AppSettings settings = _settingsService.Load();

        bool confirmed = !settings.RequireConfirmationBeforeChange || _dialogService.ConfirmMacOperation(
            new ConfirmationContext(
                SelectedAdapter.CleanName,
                SelectedAdapter.InterfaceGuid,
                mode == MacChangeMode.GenerateRandom ? "Generate Random MAC" : "Custom MAC",
                SelectedAdapter.CurrentMacDisplay,
                targetDisplay,
                safety));

        if (!confirmed)
        {
            LastResult = new MacOperationResult
            {
                Status = MacOperationResultStatus.Cancelled,
                AdapterGuid = SelectedAdapter.InterfaceGuid,
                AdapterName = SelectedAdapter.CleanName,
                Mode = mode,
                PreviousMac = SelectedAdapter.CurrentMacDisplay,
                RequestedMac = targetDisplay,
                Message = "Cancelled by user before execution."
            };
            return;
        }

        RequestedMacPending = targetDisplay;
        IsExecuting = true;
        _activeCts = new CancellationTokenSource();

        try
        {
            var request = new MacOperationRequest
            {
                AdapterGuid = SelectedAdapter.InterfaceGuid,
                Mode = mode,
                RequestedMacInput = targetDisplay,
                UserConfirmed = true,
                AllowPossiblySupported = true,
                AttemptRollbackOnFailure = settings.AutoRollbackOnVerificationFailure,
                RestartWaitTimeoutSeconds = settings.AdapterRestartWaitSeconds
            };

            MacOperationResult result = await _orchestrator.ExecuteAsync(request, _activeCts.Token);
            LastResult = result;

            // Never leave RequestedMacPending looking like Verified Current MAC on failure
            if (result.Status != MacOperationResultStatus.Success)
            {
                RequestedMacPending = $"{targetDisplay} (Not Applied / {result.Status})";
            }

            await _refreshParentAsync();
        }
        catch (OperationCanceledException)
        {
            LastResult = new MacOperationResult
            {
                Status = MacOperationResultStatus.Cancelled,
                AdapterGuid = SelectedAdapter.InterfaceGuid,
                AdapterName = SelectedAdapter.CleanName,
                Mode = mode,
                RequestedMac = targetDisplay,
                Message = "Operation was cancelled."
            };
        }
        finally
        {
            IsExecuting = false;
            _activeCts?.Dispose();
            _activeCts = null;
        }
    }

    [RelayCommand(CanExecute = nameof(IsExecuting))]
    private void CancelOperation()
    {
        _activeCts?.Cancel();
    }
}
