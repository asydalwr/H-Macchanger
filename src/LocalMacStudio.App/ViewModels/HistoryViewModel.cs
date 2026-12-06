using System.Collections.ObjectModel;
using System.IO;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LocalMacStudio.App.Services;
using LocalMacStudio.Core.Interfaces;
using LocalMacStudio.Core.Models;
using LocalMacStudio.Core.Services;

namespace LocalMacStudio.App.ViewModels;

public sealed record AdapterFilterOption(string Guid, string DisplayName)
{
    public override string ToString() => DisplayName;
}

public sealed partial class HistoryViewModel : ObservableObject
{
    private readonly IHistoryRepository _historyRepository;
    private readonly IConfirmationDialogService _dialogService;
    private readonly IAppLogger _logger;

    [ObservableProperty] private string _searchText = string.Empty;
    [ObservableProperty] private AdapterFilterOption? _selectedAdapterFilter;
    [ObservableProperty] private MacHistoryEntry? _selectedEntry;
    [ObservableProperty] private string _exportStatusMessage = string.Empty;

    public HistoryViewModel(
        IHistoryRepository historyRepository,
        IConfirmationDialogService dialogService,
        IAppLogger logger)
    {
        _historyRepository = historyRepository;
        _dialogService = dialogService;
        _logger = logger;
        AdapterFilterOptions.Add(new AdapterFilterOption(string.Empty, "All Adapters"));
        SelectedAdapterFilter = AdapterFilterOptions[0];
    }

    public ObservableCollection<MacHistoryEntry> Entries { get; } = [];
    public ObservableCollection<AdapterFilterOption> AdapterFilterOptions { get; } = [];

    public void UpdateAdapterFilterList(IEnumerable<AdapterItemViewModel> adapters)
    {
        string prevGuid = SelectedAdapterFilter?.Guid ?? string.Empty;
        AdapterFilterOptions.Clear();
        AdapterFilterOptions.Add(new AdapterFilterOption(string.Empty, AppearanceService.GetString("HistoryAllAdapters", "All Adapters")));

        foreach (AdapterItemViewModel a in adapters)
        {
            AdapterFilterOptions.Add(new AdapterFilterOption(a.InterfaceGuid, a.CleanName));
        }

        SelectedAdapterFilter = AdapterFilterOptions.FirstOrDefault(o =>
            string.Equals(o.Guid, prevGuid, StringComparison.OrdinalIgnoreCase))
            ?? AdapterFilterOptions[0];
    }

    partial void OnSearchTextChanged(string value) => _ = LoadHistoryAsync();

    partial void OnSelectedAdapterFilterChanged(AdapterFilterOption? value) => _ = LoadHistoryAsync();

    [RelayCommand]
    public async Task LoadHistoryAsync()
    {
        string? guid = string.IsNullOrWhiteSpace(SelectedAdapterFilter?.Guid) ? null : SelectedAdapterFilter.Guid;
        IReadOnlyList<MacHistoryEntry> items = await _historyRepository.QueryAsync(SearchText, guid);

        Entries.Clear();
        foreach (MacHistoryEntry item in items)
        {
            Entries.Add(item);
        }
    }

    [RelayCommand]
    private void ExportCsv()
    {
        string? path = _dialogService.PromptSaveFile("CSV Files (*.csv)|*.csv", "localmac-history.csv");
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        string csv = HistoryExportService.ExportToCsv(Entries);
        File.WriteAllText(path, csv, Encoding.UTF8);
        ExportStatusMessage = $"Exported {Entries.Count} entries to {path}";
        _logger.Info(ExportStatusMessage);
    }

    [RelayCommand]
    private void ExportJson()
    {
        string? path = _dialogService.PromptSaveFile("JSON Files (*.json)|*.json", "localmac-history.json");
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        string json = HistoryExportService.ExportToJson(Entries);
        File.WriteAllText(path, json, Encoding.UTF8);
        ExportStatusMessage = $"Exported {Entries.Count} entries to {path}";
        _logger.Info(ExportStatusMessage);
    }

    [RelayCommand]
    private async Task DeleteSelectedAsync()
    {
        if (SelectedEntry is null)
        {
            return;
        }

        await _historyRepository.DeleteByIdAsync(SelectedEntry.Id);
        await LoadHistoryAsync();
    }

    [RelayCommand]
    private async Task ClearAllAsync()
    {
        await _historyRepository.ClearAllAsync();
        await LoadHistoryAsync();
    }
}
