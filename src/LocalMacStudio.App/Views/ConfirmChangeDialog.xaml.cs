using System.Windows;
using LocalMacStudio.App.Services;

namespace LocalMacStudio.App.Views;

public partial class ConfirmChangeDialog : Window
{
    public ConfirmChangeDialog(ConfirmationContext context, FlowDirection flowDirection)
    {
        InitializeComponent();
        FlowDirection = flowDirection;

        TxtAdapterName.Text = context.AdapterName;
        TxtAdapterGuid.Text = context.AdapterGuid;
        TxtOperation.Text = context.OperationTitle;
        TxtCurrentMac.Text = context.CurrentMac;
        TxtTargetMac.Text = context.TargetMac;

        if (context.SafetyReport.ActiveRdpSessionDetected)
        {
            RdpAlertBorder.Visibility = Visibility.Visible;
            TxtRdpAlert.Text = context.SafetyReport.RdpDetails
                ?? "Active Remote Desktop (RDP) session detected on this adapter!";
        }

        TxtWarnings.Text = context.SafetyReport.Warnings.Count > 0
            ? string.Join(Environment.NewLine + "• ", context.SafetyReport.Warnings.Prepend(string.Empty)).TrimStart()
            : "Changing the MAC address may temporarily interrupt network connectivity.";
    }

    private void OnConfirmClick(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
