using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using LocalMacStudio.Core.Models;

namespace LocalMacStudio.App.Converters;

public sealed class BoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        bool b = value is bool flag && flag;
        if (string.Equals(parameter?.ToString(), "Invert", StringComparison.OrdinalIgnoreCase))
        {
            b = !b;
        }
        return b ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is Visibility v && v == Visibility.Visible;
}

public sealed class NullToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        bool hasValue = value is string s ? !string.IsNullOrWhiteSpace(s) : value is not null;
        if (string.Equals(parameter?.ToString(), "Invert", StringComparison.OrdinalIgnoreCase))
        {
            hasValue = !hasValue;
        }
        return hasValue ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class SupportStatusToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        MacSupportStatus status = value is MacSupportStatus s ? s : MacSupportStatus.Unknown;
        string resourceKey = status switch
        {
            MacSupportStatus.Supported => "SuccessBrush",
            MacSupportStatus.PossiblySupported => "WarningBrush",
            MacSupportStatus.Unsupported => "DangerBrush",
            _ => "NeutralBadgeBrush"
        };

        return Application.Current?.TryFindResource(resourceKey) as Brush ?? Brushes.SlateGray;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class OperationStatusToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not MacOperationResultStatus status)
        {
            return Application.Current?.TryFindResource("NeutralBadgeBrush") as Brush ?? Brushes.SlateGray;
        }

        string key = status switch
        {
            MacOperationResultStatus.Success => "SuccessBrush",
            MacOperationResultStatus.RolledBackAfterFailure or MacOperationResultStatus.Cancelled => "WarningBrush",
            _ => "DangerBrush"
        };

        return Application.Current?.TryFindResource(key) as Brush ?? Brushes.SlateGray;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class InverseBoolConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is bool b ? !b : true;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is bool b ? !b : false;
}
