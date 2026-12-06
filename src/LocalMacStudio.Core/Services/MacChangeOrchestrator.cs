using LocalMacStudio.Core.Interfaces;
using LocalMacStudio.Core.Models;

namespace LocalMacStudio.Core.Services;

public sealed class MacChangeOrchestrator : IDisposable
{
    private readonly INetworkAdapterProvider _adapterProvider;
    private readonly IMacExecutionBackend _executionBackend;
    private readonly IPrivilegeService _privilegeService;
    private readonly IHistoryRepository _historyRepository;
    private readonly ISnapshotRepository _snapshotRepository;
    private readonly IAppLogger _logger;
    private readonly TimeSpan _pollInterval;
    private readonly SemaphoreSlim _operationLock = new(1, 1);

    public MacChangeOrchestrator(
        INetworkAdapterProvider adapterProvider,
        IMacExecutionBackend executionBackend,
        IPrivilegeService privilegeService,
        IHistoryRepository historyRepository,
        ISnapshotRepository snapshotRepository,
        IAppLogger logger,
        TimeSpan? pollInterval = null)
    {
        _adapterProvider = adapterProvider;
        _executionBackend = executionBackend;
        _privilegeService = privilegeService;
        _historyRepository = historyRepository;
        _snapshotRepository = snapshotRepository;
        _logger = logger;
        _pollInterval = pollInterval ?? TimeSpan.FromMilliseconds(750);
    }

    public bool IsOperationInProgress => _operationLock.CurrentCount == 0;

    public async Task<MacOperationResult> ExecuteAsync(
        MacOperationRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.AdapterGuid))
        {
            return new MacOperationResult
            {
                Status = MacOperationResultStatus.Failed,
                Mode = request.Mode,
                Message = "No network adapter was selected."
            };
        }

        if (!await _operationLock.WaitAsync(0, cancellationToken).ConfigureAwait(false))
        {
            return new MacOperationResult
            {
                Status = MacOperationResultStatus.Failed,
                AdapterGuid = request.AdapterGuid,
                Mode = request.Mode,
                Message = "Another MAC address operation is already in progress. Concurrent changes are blocked."
            };
        }

        try
        {
            NetworkAdapterInfo? adapter = await _adapterProvider
                .GetAdapterByGuidAsync(request.AdapterGuid, includeAllProperties: true, cancellationToken)
                .ConfigureAwait(false);

            if (adapter is null)
            {
                return new MacOperationResult
                {
                    Status = MacOperationResultStatus.Failed,
                    AdapterGuid = request.AdapterGuid,
                    Mode = request.Mode,
                    Message = "Selected adapter was not found or has been disconnected."
                };
            }

            if (request.Mode == MacChangeMode.ViewInfo)
            {
                return new MacOperationResult
                {
                    Status = MacOperationResultStatus.Success,
                    AdapterGuid = adapter.InterfaceGuid,
                    AdapterName = adapter.CleanName,
                    Mode = request.Mode,
                    PreviousMac = adapter.CurrentMac?.ToDashString(),
                    VerifiedMac = adapter.CurrentMac?.ToDashString(),
                    ExecutionMethod = "ReadOnly",
                    NetworkStateAfter = FormatNetworkState(adapter),
                    Message = "Adapter MAC information retrieved in read-only mode."
                };
            }

            if (!adapter.IsEligibleForMacChange)
            {
                return await RecordAndReturnFailureAsync(
                    adapter,
                    request.Mode,
                    previousMac: adapter.CurrentMac?.ToDashString(),
                    requestedMac: request.RequestedMacInput,
                    verifiedMac: adapter.CurrentMac?.ToDashString(),
                    method: "Precheck",
                    status: MacOperationResultStatus.UnsupportedAdapter,
                    message: adapter.IneligibilityReason ?? "Selected adapter is not eligible for MAC modification.",
                    errorDetails: adapter.IneligibilityReason,
                    cancellationToken).ConfigureAwait(false);
            }

            if (adapter.Capability.Status == MacSupportStatus.Unsupported ||
                (adapter.Capability.Status == MacSupportStatus.PossiblySupported && !request.AllowPossiblySupported))
            {
                return await RecordAndReturnFailureAsync(
                    adapter,
                    request.Mode,
                    previousMac: adapter.CurrentMac?.ToDashString(),
                    requestedMac: request.RequestedMacInput,
                    verifiedMac: adapter.CurrentMac?.ToDashString(),
                    method: "CapabilityCheck",
                    status: MacOperationResultStatus.UnsupportedAdapter,
                    message: adapter.Capability.Summary,
                    errorDetails: string.Join("; ", adapter.Capability.Evidence),
                    cancellationToken).ConfigureAwait(false);
            }

            if (!request.UserConfirmed)
            {
                return new MacOperationResult
                {
                    Status = MacOperationResultStatus.Cancelled,
                    AdapterGuid = adapter.InterfaceGuid,
                    AdapterName = adapter.CleanName,
                    Mode = request.Mode,
                    PreviousMac = adapter.CurrentMac?.ToDashString(),
                    Message = "Operation cancelled before execution because user confirmation was not granted.",
                    NetworkStateAfter = FormatNetworkState(adapter)
                };
            }

            if (!_privilegeService.IsAdministrator())
            {
                return await RecordAndReturnFailureAsync(
                    adapter,
                    request.Mode,
                    previousMac: adapter.CurrentMac?.ToDashString(),
                    requestedMac: request.RequestedMacInput,
                    verifiedMac: adapter.CurrentMac?.ToDashString(),
                    method: "PrivilegeCheck",
                    status: MacOperationResultStatus.PrivilegeRequired,
                    message: "Administrator privileges are required to modify network adapter MAC settings.",
                    errorDetails: "Process token is not elevated.",
                    cancellationToken).ConfigureAwait(false);
            }

            return request.Mode switch
            {
                MacChangeMode.GenerateRandom => await ExecuteChangeAsync(adapter, request, isRandom: true, cancellationToken).ConfigureAwait(false),
                MacChangeMode.Custom => await ExecuteChangeAsync(adapter, request, isRandom: false, cancellationToken).ConfigureAwait(false),
                MacChangeMode.RestorePrevious => await ExecuteRestorePreviousAsync(adapter, request, cancellationToken).ConfigureAwait(false),
                MacChangeMode.RestoreFactory => await ExecuteRestoreFactoryAsync(adapter, request, cancellationToken).ConfigureAwait(false),
                _ => throw new ArgumentOutOfRangeException(nameof(request.Mode))
            };
        }
        finally
        {
            _operationLock.Release();
        }
    }

    private async Task<MacOperationResult> ExecuteChangeAsync(
        NetworkAdapterInfo adapter,
        MacOperationRequest request,
        bool isRandom,
        CancellationToken cancellationToken)
    {
        MacAddressValue targetMac;
        if (isRandom)
        {
            if (!string.IsNullOrWhiteSpace(request.RequestedMacInput))
            {
                MacValidationResult previewValidation = MacAddressValidator.ValidateForCustomChange(
                    request.RequestedMacInput,
                    adapter.CurrentMac,
                    rejectSameAsCurrent: false);
                if (!previewValidation.IsValid || !previewValidation.ParsedMac.HasValue)
                {
                    return new MacOperationResult
                    {
                        Status = MacOperationResultStatus.Failed,
                        AdapterGuid = adapter.InterfaceGuid,
                        AdapterName = adapter.CleanName,
                        Mode = request.Mode,
                        PreviousMac = adapter.CurrentMac?.ToDashString(),
                        RequestedMac = request.RequestedMacInput,
                        VerifiedMac = adapter.CurrentMac?.ToDashString(),
                        ExecutionMethod = "Validation",
                        Message = previewValidation.ErrorMessage,
                        ErrorDetails = previewValidation.ErrorCode,
                        NetworkStateAfter = FormatNetworkState(adapter)
                    };
                }

                targetMac = previewValidation.ParsedMac.Value;
            }
            else
            {
                targetMac = RandomMacGenerator.Generate(adapter.CurrentMac, adapter.PermanentMac);
            }
        }
        else
        {
            MacValidationResult validation = MacAddressValidator.ValidateForCustomChange(
                request.RequestedMacInput,
                adapter.CurrentMac,
                rejectSameAsCurrent: false);

            if (!validation.IsValid || !validation.ParsedMac.HasValue)
            {
                return new MacOperationResult
                {
                    Status = MacOperationResultStatus.Failed,
                    AdapterGuid = adapter.InterfaceGuid,
                    AdapterName = adapter.CleanName,
                    Mode = request.Mode,
                    PreviousMac = adapter.CurrentMac?.ToDashString(),
                    RequestedMac = request.RequestedMacInput,
                    VerifiedMac = adapter.CurrentMac?.ToDashString(),
                    ExecutionMethod = "Validation",
                    Message = validation.ErrorMessage,
                    ErrorDetails = validation.ErrorCode,
                    NetworkStateAfter = FormatNetworkState(adapter)
                };
            }

            targetMac = validation.ParsedMac.Value;
        }

        string previousMacStr = adapter.CurrentMac?.ToDashString() ?? string.Empty;
        await SavePreChangeSnapshotAsync(adapter, cancellationToken).ConfigureAwait(false);

        _logger.Info($"Applying MAC {targetMac.ToDashString()} to adapter '{adapter.CleanName}' ({adapter.InterfaceGuid}), previous={previousMacStr}");

        BackendExecutionOutcome outcome = await _executionBackend
            .ApplyMacAddressAsync(adapter, targetMac, cancellationToken)
            .ConfigureAwait(false);

        if (!outcome.Succeeded)
        {
            NetworkAdapterInfo refreshedAfterErr = await WaitForAdapterSettledAsync(
                adapter.InterfaceGuid,
                TimeSpan.FromSeconds(Math.Min(5, request.RestartWaitTimeoutSeconds)),
                expectUp: adapter.IsConnected,
                cancellationToken).ConfigureAwait(false) ?? adapter;

            MacOperationResultStatus errStatus = outcome.TimedOut
                ? MacOperationResultStatus.TimedOut
                : MacOperationResultStatus.Failed;

            return await RecordAndReturnFailureAsync(
                refreshedAfterErr,
                request.Mode,
                previousMacStr,
                targetMac.ToDashString(),
                refreshedAfterErr.CurrentMac?.ToDashString(),
                outcome.MethodUsed,
                errStatus,
                outcome.TimedOut ? "PowerShell operation timed out while modifying the adapter." : "Driver or Windows API rejected the MAC change.",
                outcome.ErrorMessage,
                cancellationToken).ConfigureAwait(false);
        }

        NetworkAdapterInfo verifiedAdapter = await WaitForAdapterSettledAsync(
            adapter.InterfaceGuid,
            TimeSpan.FromSeconds(request.RestartWaitTimeoutSeconds),
            expectUp: adapter.IsConnected,
            cancellationToken).ConfigureAwait(false) ?? adapter;

        if (verifiedAdapter.CurrentMac.HasValue && verifiedAdapter.CurrentMac.Value == targetMac)
        {
            return await RecordAndReturnSuccessAsync(
                verifiedAdapter,
                request.Mode,
                previousMacStr,
                targetMac.ToDashString(),
                verifiedAdapter.CurrentMac.Value.ToDashString(),
                outcome.MethodUsed,
                $"MAC address successfully changed and verified as {verifiedAdapter.CurrentMac.Value.ToDashString()}.",
                cancellationToken).ConfigureAwait(false);
        }

        // Verification mismatch: driver reported exit 0 but actual MAC did not become targetMac.
        bool rollbackAttempted = false;
        bool rollbackSucceeded = false;
        NetworkAdapterInfo finalAdapter = verifiedAdapter;

        if (request.AttemptRollbackOnFailure && adapter.CurrentMac.HasValue)
        {
            rollbackAttempted = true;
            _logger.Warn($"Verification mismatch on '{adapter.CleanName}': expected {targetMac.ToDashString()}, observed {verifiedAdapter.CurrentMac?.ToDashString() ?? "<none>"}. Attempting rollback.");
            BackendExecutionOutcome rbOutcome = await _executionBackend
                .ApplyMacAddressAsync(verifiedAdapter, adapter.CurrentMac.Value, cancellationToken)
                .ConfigureAwait(false);

            if (rbOutcome.Succeeded)
            {
                finalAdapter = await WaitForAdapterSettledAsync(
                    adapter.InterfaceGuid,
                    TimeSpan.FromSeconds(request.RestartWaitTimeoutSeconds),
                    expectUp: adapter.IsConnected,
                    cancellationToken).ConfigureAwait(false) ?? verifiedAdapter;
                rollbackSucceeded = finalAdapter.CurrentMac.HasValue && finalAdapter.CurrentMac.Value == adapter.CurrentMac.Value;
            }
        }

        MacOperationResultStatus finalStatus = rollbackSucceeded
            ? MacOperationResultStatus.RolledBackAfterFailure
            : MacOperationResultStatus.VerificationMismatch;

        string mismatchDetails =
            $"Expected '{targetMac.ToDashString()}', but OS reported '{finalAdapter.CurrentMac?.ToDashString() ?? "<unavailable>"}'. RollbackAttempted={rollbackAttempted}, RollbackSucceeded={rollbackSucceeded}.";

        return await RecordAndReturnFailureAsync(
            finalAdapter,
            request.Mode,
            previousMacStr,
            targetMac.ToDashString(),
            finalAdapter.CurrentMac?.ToDashString(),
            outcome.MethodUsed,
            finalStatus,
            rollbackSucceeded
                ? "MAC verification failed after driver command; rolled back to previous MAC address."
                : "Driver command completed, but verified MAC does not match the requested address.",
            mismatchDetails,
            cancellationToken,
            rollbackAttempted,
            rollbackSucceeded).ConfigureAwait(false);
    }

    private async Task<MacOperationResult> ExecuteRestorePreviousAsync(
        NetworkAdapterInfo adapter,
        MacOperationRequest request,
        CancellationToken cancellationToken)
    {
        AdapterSnapshot? snapshot = await _snapshotRepository
            .GetLatestSnapshotAsync(adapter.InterfaceGuid, cancellationToken)
            .ConfigureAwait(false);

        if (snapshot is null || !MacAddressValidator.TryParseAny(snapshot.PreviousMac, out MacAddressValue previousTarget))
        {
            return await RecordAndReturnFailureAsync(
                adapter,
                request.Mode,
                adapter.CurrentMac?.ToDashString(),
                null,
                adapter.CurrentMac?.ToDashString(),
                "SnapshotLookup",
                MacOperationResultStatus.Failed,
                "No previous MAC snapshot recorded by H-Macchanger exists for this adapter.",
                "Snapshot missing or invalid.",
                cancellationToken).ConfigureAwait(false);
        }

        string currentBeforeRestore = adapter.CurrentMac?.ToDashString() ?? string.Empty;
        BackendExecutionOutcome outcome;

        // If the previous state had no custom property value and matched the Permanent/Factory MAC with a verified reset path, prefer resetting to driver default.
        bool canUseFactoryResetForPrevious =
            adapter.PermanentMac.HasValue &&
            previousTarget == adapter.PermanentMac.Value &&
            string.IsNullOrWhiteSpace(snapshot.AdvancedPropertyValue) &&
            adapter.Capability.FactoryRestoreStatus == FactoryRestoreSupportStatus.VerifiedDriverReset;

        if (canUseFactoryResetForPrevious)
        {
            outcome = await _executionBackend.RestoreFactoryMacAsync(adapter, cancellationToken).ConfigureAwait(false);
            if (!outcome.Succeeded && !outcome.TimedOut)
            {
                outcome = await _executionBackend.ApplyMacAddressAsync(adapter, previousTarget, cancellationToken).ConfigureAwait(false);
            }
        }
        else
        {
            outcome = await _executionBackend.ApplyMacAddressAsync(adapter, previousTarget, cancellationToken).ConfigureAwait(false);
        }

        if (!outcome.Succeeded)
        {
            NetworkAdapterInfo afterErr = await WaitForAdapterSettledAsync(
                adapter.InterfaceGuid,
                TimeSpan.FromSeconds(Math.Min(5, request.RestartWaitTimeoutSeconds)),
                expectUp: adapter.IsConnected,
                cancellationToken).ConfigureAwait(false) ?? adapter;

            return await RecordAndReturnFailureAsync(
                afterErr,
                request.Mode,
                currentBeforeRestore,
                previousTarget.ToDashString(),
                afterErr.CurrentMac?.ToDashString(),
                outcome.MethodUsed,
                outcome.TimedOut ? MacOperationResultStatus.TimedOut : MacOperationResultStatus.Failed,
                "Failed to restore the previous MAC address.",
                outcome.ErrorMessage,
                cancellationToken).ConfigureAwait(false);
        }

        NetworkAdapterInfo verifiedAdapter = await WaitForAdapterSettledAsync(
            adapter.InterfaceGuid,
            TimeSpan.FromSeconds(request.RestartWaitTimeoutSeconds),
            expectUp: adapter.IsConnected,
            cancellationToken).ConfigureAwait(false) ?? adapter;

        if (verifiedAdapter.CurrentMac.HasValue && verifiedAdapter.CurrentMac.Value == previousTarget)
        {
            await _snapshotRepository.DeleteSnapshotAsync(adapter.InterfaceGuid, cancellationToken).ConfigureAwait(false);
            return await RecordAndReturnSuccessAsync(
                verifiedAdapter,
                request.Mode,
                currentBeforeRestore,
                previousTarget.ToDashString(),
                verifiedAdapter.CurrentMac.Value.ToDashString(),
                outcome.MethodUsed,
                $"Previous MAC address ({previousTarget.ToDashString()}) restored and verified.",
                cancellationToken).ConfigureAwait(false);
        }

        return await RecordAndReturnFailureAsync(
            verifiedAdapter,
            request.Mode,
            currentBeforeRestore,
            previousTarget.ToDashString(),
            verifiedAdapter.CurrentMac?.ToDashString(),
            outcome.MethodUsed,
            MacOperationResultStatus.VerificationMismatch,
            "Restore command completed, but the OS did not report the expected previous MAC address.",
            $"Expected '{previousTarget.ToDashString()}', observed '{verifiedAdapter.CurrentMac?.ToDashString() ?? "<unavailable>"}'.",
            cancellationToken).ConfigureAwait(false);
    }

    private async Task<MacOperationResult> ExecuteRestoreFactoryAsync(
        NetworkAdapterInfo adapter,
        MacOperationRequest request,
        CancellationToken cancellationToken)
    {
        if (adapter.Capability.FactoryRestoreStatus == FactoryRestoreSupportStatus.AlreadyAtFactory)
        {
            return new MacOperationResult
            {
                Status = MacOperationResultStatus.Success,
                AdapterGuid = adapter.InterfaceGuid,
                AdapterName = adapter.CleanName,
                Mode = request.Mode,
                PreviousMac = adapter.CurrentMac?.ToDashString(),
                RequestedMac = adapter.PermanentMac?.ToDashString(),
                VerifiedMac = adapter.CurrentMac?.ToDashString(),
                ExecutionMethod = "NoOp",
                NetworkStateAfter = FormatNetworkState(adapter),
                Message = "Adapter is already operating with its Permanent (Factory) MAC address."
            };
        }

        if (adapter.Capability.FactoryRestoreStatus != FactoryRestoreSupportStatus.VerifiedDriverReset || !adapter.PermanentMac.HasValue)
        {
            return await RecordAndReturnFailureAsync(
                adapter,
                request.Mode,
                adapter.CurrentMac?.ToDashString(),
                adapter.PermanentMac?.ToDashString(),
                adapter.CurrentMac?.ToDashString(),
                "FactoryCapabilityCheck",
                MacOperationResultStatus.UnsupportedAdapter,
                adapter.Capability.FactoryRestoreReason,
                "Factory MAC restoration is not reliably supported or proven by this driver.",
                cancellationToken).ConfigureAwait(false);
        }

        string currentBeforeRestore = adapter.CurrentMac?.ToDashString() ?? string.Empty;
        MacAddressValue permanentTarget = adapter.PermanentMac.Value;
        await SavePreChangeSnapshotAsync(adapter, cancellationToken).ConfigureAwait(false);

        BackendExecutionOutcome outcome = await _executionBackend
            .RestoreFactoryMacAsync(adapter, cancellationToken)
            .ConfigureAwait(false);

        if (!outcome.Succeeded)
        {
            NetworkAdapterInfo afterErr = await WaitForAdapterSettledAsync(
                adapter.InterfaceGuid,
                TimeSpan.FromSeconds(Math.Min(5, request.RestartWaitTimeoutSeconds)),
                expectUp: adapter.IsConnected,
                cancellationToken).ConfigureAwait(false) ?? adapter;

            return await RecordAndReturnFailureAsync(
                afterErr,
                request.Mode,
                currentBeforeRestore,
                permanentTarget.ToDashString(),
                afterErr.CurrentMac?.ToDashString(),
                outcome.MethodUsed,
                outcome.TimedOut ? MacOperationResultStatus.TimedOut : MacOperationResultStatus.Failed,
                "Driver rejected factory MAC restoration.",
                outcome.ErrorMessage,
                cancellationToken).ConfigureAwait(false);
        }

        NetworkAdapterInfo verifiedAdapter = await WaitForAdapterSettledAsync(
            adapter.InterfaceGuid,
            TimeSpan.FromSeconds(request.RestartWaitTimeoutSeconds),
            expectUp: adapter.IsConnected,
            cancellationToken).ConfigureAwait(false) ?? adapter;

        if (verifiedAdapter.CurrentMac.HasValue && verifiedAdapter.CurrentMac.Value == permanentTarget)
        {
            return await RecordAndReturnSuccessAsync(
                verifiedAdapter,
                request.Mode,
                currentBeforeRestore,
                permanentTarget.ToDashString(),
                verifiedAdapter.CurrentMac.Value.ToDashString(),
                outcome.MethodUsed,
                $"Factory MAC address ({permanentTarget.ToDashString()}) restored and verified.",
                cancellationToken).ConfigureAwait(false);
        }

        return await RecordAndReturnFailureAsync(
            verifiedAdapter,
            request.Mode,
            currentBeforeRestore,
            permanentTarget.ToDashString(),
            verifiedAdapter.CurrentMac?.ToDashString(),
            outcome.MethodUsed,
            MacOperationResultStatus.VerificationMismatch,
            "Factory reset completed, but verified MAC does not match PermanentAddress.",
            $"Expected '{permanentTarget.ToDashString()}', observed '{verifiedAdapter.CurrentMac?.ToDashString() ?? "<unavailable>"}'.",
            cancellationToken).ConfigureAwait(false);
    }

    private async Task SavePreChangeSnapshotAsync(NetworkAdapterInfo adapter, CancellationToken cancellationToken)
    {
        AdapterAdvancedProperty? matchedProp = null;
        if (!string.IsNullOrWhiteSpace(adapter.Capability.MatchedPropertyKeyword))
        {
            matchedProp = adapter.AdvancedProperties.FirstOrDefault(p =>
                string.Equals(p.RegistryKeyword, adapter.Capability.MatchedPropertyKeyword, StringComparison.OrdinalIgnoreCase));
        }

        var snapshot = new AdapterSnapshot
        {
            AdapterGuid = adapter.InterfaceGuid,
            CapturedAtUtc = DateTimeOffset.UtcNow,
            AdapterName = adapter.CleanName,
            AdapterDescription = adapter.InterfaceDescription,
            PreviousMac = adapter.CurrentMac?.ToDashString() ?? string.Empty,
            PermanentMac = adapter.PermanentMac?.ToDashString(),
            AdvancedPropertyKeyword = matchedProp?.RegistryKeyword ?? adapter.Capability.MatchedPropertyKeyword,
            AdvancedPropertyDisplayName = matchedProp?.DisplayName ?? adapter.Capability.MatchedPropertyDisplayName,
            AdvancedPropertyValue = matchedProp?.RegistryValues.FirstOrDefault(),
            AdvancedPropertyDisplayValue = matchedProp?.DisplayValue,
            HadCustomMacBeforeTool = adapter.IsCurrentlyCustomized
        };

        await _snapshotRepository.SaveSnapshotAsync(snapshot, cancellationToken).ConfigureAwait(false);
    }

    private async Task<NetworkAdapterInfo?> WaitForAdapterSettledAsync(
        string adapterGuid,
        TimeSpan maxWait,
        bool expectUp,
        CancellationToken cancellationToken)
    {
        DateTimeOffset deadline = DateTimeOffset.UtcNow + maxWait;
        NetworkAdapterInfo? latest = null;

        while (DateTimeOffset.UtcNow <= deadline)
        {
            cancellationToken.ThrowIfCancellationRequested();

            latest = await _adapterProvider
                .GetAdapterByGuidAsync(adapterGuid, includeAllProperties: true, cancellationToken)
                .ConfigureAwait(false);

            if (latest is not null && latest.CurrentMac.HasValue)
            {
                if (!expectUp || latest.IsConnected)
                {
                    return latest;
                }
            }

            if (DateTimeOffset.UtcNow + _pollInterval > deadline)
            {
                break;
            }

            await Task.Delay(_pollInterval, cancellationToken).ConfigureAwait(false);
        }

        return latest;
    }

    private async Task<MacOperationResult> RecordAndReturnSuccessAsync(
        NetworkAdapterInfo adapter,
        MacChangeMode mode,
        string? previousMac,
        string? requestedMac,
        string? verifiedMac,
        string method,
        string message,
        CancellationToken cancellationToken)
    {
        string networkState = FormatNetworkState(adapter);
        var entry = new MacHistoryEntry
        {
            TimestampUtc = DateTimeOffset.UtcNow,
            AdapterName = adapter.CleanName,
            AdapterGuid = adapter.InterfaceGuid,
            AdapterDescription = adapter.InterfaceDescription,
            PreviousMac = previousMac,
            RequestedMac = requestedMac,
            VerifiedMac = verifiedMac,
            OperationType = mode,
            ExecutionMethod = method,
            ResultStatus = MacOperationResultStatus.Success,
            ErrorDetails = null,
            NetworkStateAfter = networkState
        };

        await _historyRepository.AddAsync(entry, cancellationToken).ConfigureAwait(false);
        _logger.Info($"Operation {mode} succeeded on '{adapter.CleanName}': verified={verifiedMac}, network={networkState}");

        return new MacOperationResult
        {
            Status = MacOperationResultStatus.Success,
            AdapterGuid = adapter.InterfaceGuid,
            AdapterName = adapter.CleanName,
            Mode = mode,
            PreviousMac = previousMac,
            RequestedMac = requestedMac,
            VerifiedMac = verifiedMac,
            ExecutionMethod = method,
            Message = message,
            NetworkStateAfter = networkState
        };
    }

    private async Task<MacOperationResult> RecordAndReturnFailureAsync(
        NetworkAdapterInfo adapter,
        MacChangeMode mode,
        string? previousMac,
        string? requestedMac,
        string? verifiedMac,
        string method,
        MacOperationResultStatus status,
        string message,
        string? errorDetails,
        CancellationToken cancellationToken,
        bool rollbackAttempted = false,
        bool rollbackSucceeded = false)
    {
        string networkState = FormatNetworkState(adapter);
        var entry = new MacHistoryEntry
        {
            TimestampUtc = DateTimeOffset.UtcNow,
            AdapterName = adapter.CleanName,
            AdapterGuid = adapter.InterfaceGuid,
            AdapterDescription = adapter.InterfaceDescription,
            PreviousMac = previousMac,
            RequestedMac = requestedMac,
            VerifiedMac = verifiedMac,
            OperationType = mode,
            ExecutionMethod = method,
            ResultStatus = status,
            ErrorDetails = errorDetails,
            NetworkStateAfter = networkState
        };

        await _historyRepository.AddAsync(entry, cancellationToken).ConfigureAwait(false);
        _logger.Warn($"Operation {mode} ended with {status} on '{adapter.CleanName}': {errorDetails ?? message}");

        return new MacOperationResult
        {
            Status = status,
            AdapterGuid = adapter.InterfaceGuid,
            AdapterName = adapter.CleanName,
            Mode = mode,
            PreviousMac = previousMac,
            RequestedMac = requestedMac,
            VerifiedMac = verifiedMac,
            ExecutionMethod = method,
            Message = message,
            ErrorDetails = errorDetails,
            NetworkStateAfter = networkState,
            RollbackAttempted = rollbackAttempted,
            RollbackSucceeded = rollbackSucceeded
        };
    }

    private static string FormatNetworkState(NetworkAdapterInfo adapter)
    {
        string ips = adapter.IPv4Addresses.Count > 0 ? $"IPv4: {string.Join(", ", adapter.IPv4Addresses)}" : "No IPv4";
        return $"{adapter.Status} ({ips})";
    }

    public void Dispose() => _operationLock.Dispose();
}
