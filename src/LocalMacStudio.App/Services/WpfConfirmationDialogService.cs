using System.Windows;
using LocalMacStudio.App.Views;
using Microsoft.Win32;

namespace LocalMacStudio.App.Services;

public sealed class WpfConfirmationDialogService : IConfirmationDialogService
{
    public bool ConfirmMacOperation(ConfirmationContext context)
    {
        Window? owner = Application.Current?.MainWindow;
        FlowDirection flow = owner?.FlowDirection ?? FlowDirection.LeftToRight;
        var dialog = new ConfirmChangeDialog(context, flow);
        if (owner is not null)
        {
            dialog.Owner = owner;
        }
        return dialog.ShowDialog() == true;
    }

    public string? PromptSaveFile(string filter, string defaultFileName)
    {
        var dialog = new SaveFileDialog
        {
            Filter = filter,
            FileName = defaultFileName,
            AddExtension = true
        };
        return dialog.ShowDialog(Application.Current?.MainWindow) == true ? dialog.FileName : null;
    }
}
