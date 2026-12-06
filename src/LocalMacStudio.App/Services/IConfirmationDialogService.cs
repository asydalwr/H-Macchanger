using LocalMacStudio.Core.Models;

namespace LocalMacStudio.App.Services;

public sealed record ConfirmationContext(
    string AdapterName,
    string AdapterGuid,
    string OperationTitle,
    string CurrentMac,
    string TargetMac,
    ConnectivitySafetyReport SafetyReport);

public interface IConfirmationDialogService
{
    bool ConfirmMacOperation(ConfirmationContext context);
    string? PromptSaveFile(string filter, string defaultFileName);
}
