using System.Diagnostics;
using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LocalMacStudio.Core.Interfaces;
using LocalMacStudio.Core.Models;

namespace LocalMacStudio.App.ViewModels;

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly ISettingsService _settingsService;
    private readonly IAppLogger _logger;
    private readonly Func<AppSettings, Task> _onSavedAsync;

    [ObservableProperty] private bool _isArabic;
    [ObservableProperty] private bool _isEnglish;
    [ObservableProperty] private bool _isDarkTheme;
    [ObservableProperty] private bool _isLightTheme;
    [ObservableProperty] private bool _requireConfirmationBeforeChange;
    [ObservableProperty] private bool _autoRollbackOnVerificationFailure;
    [ObservableProperty] private bool _showIneligibleAdapters;
    [ObservableProperty] private bool _queryAllDriverProperties;
    [ObservableProperty] private int _powerShellTimeoutSeconds;
    [ObservableProperty] private int _adapterRestartWaitSeconds;
    [ObservableProperty] private string _saveStatusMessage = string.Empty;

    public SettingsViewModel(
        ISettingsService settingsService,
        IAppLogger logger,
        string databasePath,
        Func<AppSettings, Task> onSavedAsync)
    {
        _settingsService = settingsService;
        _logger = logger;
        DatabasePath = databasePath;
        LogDirectory = logger.LogDirectory;
        _onSavedAsync = onSavedAsync;

        Version? ver = Assembly.GetExecutingAssembly().GetName().Version;
        AppVersion = $"H-Macchanger v{ver?.Major ?? 1}.{ver?.Minor ?? 0}.{ver?.Build ?? 0}";

        LoadFromService();
    }

    public string DatabasePath { get; }
    public string LogDirectory { get; }
    public string AppVersion { get; }
    public string DeveloperGitHubUrl => "https://github.com/asydalwr";
    public string DeveloperPhone => "+967776797221";
    public string DeveloperInstagramHandle => "riv.m4";
    public string DeveloperInstagramUrl => "https://instagram.com/riv.m4";
    public string DeveloperFacebookHandle => "riv.m4";
    public string DeveloperFacebookUrl => "https://facebook.com/riv.m4";
    public string DeveloperTelegramHandle => "@riv_m4";
    public string DeveloperTelegramUrl => "https://t.me/riv_m4";

    public void LoadFromService()
    {
        AppSettings s = _settingsService.Load();
        IsArabic = s.Language == AppLanguage.Arabic;
        IsEnglish = s.Language == AppLanguage.English;
        IsDarkTheme = s.Theme == AppThemeMode.Dark;
        IsLightTheme = s.Theme == AppThemeMode.Light;
        RequireConfirmationBeforeChange = s.RequireConfirmationBeforeChange;
        AutoRollbackOnVerificationFailure = s.AutoRollbackOnVerificationFailure;
        ShowIneligibleAdapters = s.ShowIneligibleAdapters;
        QueryAllDriverProperties = s.QueryAllDriverProperties;
        PowerShellTimeoutSeconds = s.PowerShellTimeoutSeconds;
        AdapterRestartWaitSeconds = s.AdapterRestartWaitSeconds;
    }

    partial void OnIsArabicChanged(bool value)
    {
        if (value)
        {
            IsEnglish = false;
        }
    }

    partial void OnIsEnglishChanged(bool value)
    {
        if (value)
        {
            IsArabic = false;
        }
    }

    partial void OnIsDarkThemeChanged(bool value)
    {
        if (value)
        {
            IsLightTheme = false;
        }
    }

    partial void OnIsLightThemeChanged(bool value)
    {
        if (value)
        {
            IsDarkTheme = false;
        }
    }

    [RelayCommand]
    private async Task SaveSettingsAsync()
    {
        var updated = new AppSettings
        {
            Language = IsArabic ? AppLanguage.Arabic : AppLanguage.English,
            Theme = IsDarkTheme ? AppThemeMode.Dark : AppThemeMode.Light,
            RequireConfirmationBeforeChange = RequireConfirmationBeforeChange,
            AutoRollbackOnVerificationFailure = AutoRollbackOnVerificationFailure,
            ShowIneligibleAdapters = ShowIneligibleAdapters,
            QueryAllDriverProperties = QueryAllDriverProperties,
            PowerShellTimeoutSeconds = Math.Clamp(PowerShellTimeoutSeconds, 5, 120),
            AdapterRestartWaitSeconds = Math.Clamp(AdapterRestartWaitSeconds, 3, 60)
        };

        _settingsService.Save(updated);
        _logger.Info($"Settings updated: Lang={updated.Language}, Theme={updated.Theme}, AllProps={updated.QueryAllDriverProperties}");
        await _onSavedAsync(updated);
        SaveStatusMessage = updated.Language == AppLanguage.Arabic
            ? "تم حفظ الإعدادات وتطبيقها."
            : "Settings saved and applied.";
    }

    [RelayCommand]
    private void OpenUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            _logger.Warn($"Unable to open URL '{url}': {ex.Message}");
        }
    }
}
