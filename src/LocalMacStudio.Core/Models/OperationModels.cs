namespace LocalMacStudio.Core.Models;

public sealed record ConnectivitySafetyReport
{
    public bool IsConnected { get; init; }
    public bool HasDefaultGateway { get; init; }
    public bool IsPrimaryRoute { get; init; }
    public bool ActiveRdpSessionDetected { get; init; }
    public string? RdpDetails { get; init; }
    public IReadOnlyList<string> Warnings { get; init; } = [];
}

public sealed record AdapterSnapshot
{
    public string AdapterGuid { get; init; } = string.Empty;
    public DateTimeOffset CapturedAtUtc { get; init; }
    public string AdapterName { get; init; } = string.Empty;
    public string AdapterDescription { get; init; } = string.Empty;
    public string PreviousMac { get; init; } = string.Empty;
    public string? PermanentMac { get; init; }
    public string? AdvancedPropertyKeyword { get; init; }
    public string? AdvancedPropertyDisplayName { get; init; }
    public string? AdvancedPropertyValue { get; init; }
    public string? AdvancedPropertyDisplayValue { get; init; }
    public bool HadCustomMacBeforeTool { get; init; }
}

public sealed record MacOperationRequest
{
    public string AdapterGuid { get; init; } = string.Empty;
    public MacChangeMode Mode { get; init; }
    public string? RequestedMacInput { get; init; }
    public bool UserConfirmed { get; init; }
    public bool AllowPossiblySupported { get; init; } = true;
    public bool AttemptRollbackOnFailure { get; init; } = true;
    public int RestartWaitTimeoutSeconds { get; init; } = 15;
}

public sealed record MacOperationResult
{
    public MacOperationResultStatus Status { get; init; }
    public string AdapterGuid { get; init; } = string.Empty;
    public string AdapterName { get; init; } = string.Empty;
    public MacChangeMode Mode { get; init; }
    public string? PreviousMac { get; init; }
    public string? RequestedMac { get; init; }
    public string? VerifiedMac { get; init; }
    public string ExecutionMethod { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
    public string? ErrorDetails { get; init; }
    public string NetworkStateAfter { get; init; } = string.Empty;
    public bool RollbackAttempted { get; init; }
    public bool RollbackSucceeded { get; init; }
    public DateTimeOffset CompletedAtUtc { get; init; } = DateTimeOffset.UtcNow;
}

public sealed record MacHistoryEntry
{
    public long Id { get; init; }
    public DateTimeOffset TimestampUtc { get; init; }
    public string AdapterName { get; init; } = string.Empty;
    public string AdapterGuid { get; init; } = string.Empty;
    public string AdapterDescription { get; init; } = string.Empty;
    public string? PreviousMac { get; init; }
    public string? RequestedMac { get; init; }
    public string? VerifiedMac { get; init; }
    public MacChangeMode OperationType { get; init; }
    public string ExecutionMethod { get; init; } = string.Empty;
    public MacOperationResultStatus ResultStatus { get; init; }
    public string? ErrorDetails { get; init; }
    public string NetworkStateAfter { get; init; } = string.Empty;
}

public sealed record AppSettings
{
    public AppLanguage Language { get; init; } = AppLanguage.Arabic;
    public AppThemeMode Theme { get; init; } = AppThemeMode.Dark;
    public bool RequireConfirmationBeforeChange { get; init; } = true;
    public bool ShowIneligibleAdapters { get; init; } = true;
    public bool QueryAllDriverProperties { get; init; } = true;
    public bool AutoRollbackOnVerificationFailure { get; init; } = true;
    public int PowerShellTimeoutSeconds { get; init; } = 20;
    public int AdapterRestartWaitSeconds { get; init; } = 15;
    public int HistoryRetentionDays { get; init; } = 180;
}

public sealed record DashboardSummary
{
    public int TotalAdapters { get; init; }
    public int EligibleAdapters { get; init; }
    public int SupportedAdapters { get; init; }
    public int PossiblySupportedAdapters { get; init; }
    public int UnsupportedAdapters { get; init; }
    public bool IsAdministrator { get; init; }
    public MacHistoryEntry? LastOperation { get; init; }
}
