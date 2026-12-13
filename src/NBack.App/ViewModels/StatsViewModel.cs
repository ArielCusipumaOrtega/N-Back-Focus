using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NBack.App.Controls;
using NBack.Core.Analytics;
using NBack.Core.Localization;
using NBack.Core.Models;
using NBack.Data.Export;
using NBack.Data.Repositories;
using NBack.Presentation.Services;

namespace NBack.App.ViewModels;

public sealed record AchievementDisplayItem(
    string Icon,
    string Title,
    string Description,
    bool IsUnlocked,
    Color BorderColor,
    double CardOpacity);

public sealed record HistoryRowDisplay(
    Guid SessionId,
    string ModeAndLevel,
    string DateLabel,
    string MetricsLabel,
    string OutcomeGlyph,
    Color OutcomeColor);

public partial class StatsViewModel : ObservableObject
{
    private readonly AppStateService _appState;
    private readonly INBackRepository _repository;
    private readonly DataExportService _exportService;
    private string? _lastExportedFilePath;

    public StatsViewModel(AppStateService appState, INBackRepository repository, DataExportService exportService)
    {
        _appState = appState;
        _repository = repository;
        _exportService = exportService;

        ProgressDrawable = new ProgressChartDrawable();
        HeatmapDrawable = new ActivityHeatmapDrawable();

        PeakNText = "—";
        AvgDPrimeText = "—";
        AvgAccuracyText = "—";
        LongestStreakText = "0 d";
        TotalSessionsText = "0";
        ExportStatusText = string.Empty;
        OverallLureRateText = "—";
        OverallLureDetailText = string.Empty;

        _appState.DataUpdated += () => MainThread.BeginInvokeOnMainThread(async () => await LoadAsync());
        _appState.ProfileChanged += () => MainThread.BeginInvokeOnMainThread(async () => await LoadAsync());
        LocalizedStrings.Current.PropertyChanged += (_, _) => MainThread.BeginInvokeOnMainThread(async () => await LoadAsync());
    }

    public ProgressChartDrawable ProgressDrawable { get; }
    public ActivityHeatmapDrawable HeatmapDrawable { get; }
    public LocalizedStrings L => LocalizedStrings.Current;
    public event Action? RequestChartsInvalidate;

    [ObservableProperty] public partial int SelectedFilterIndex { get; set; } // 0=Todos, 1=Dual, 2=Triple, 3=Quad, 4=Single
    [ObservableProperty] public partial string PeakNText { get; set; }
    [ObservableProperty] public partial string AvgDPrimeText { get; set; }
    [ObservableProperty] public partial string AvgAccuracyText { get; set; }
    [ObservableProperty] public partial string LongestStreakText { get; set; }
    [ObservableProperty] public partial string TotalSessionsText { get; set; }
    [ObservableProperty] public partial string ExportStatusText { get; set; }
    [ObservableProperty] public partial bool HasLastExportFile { get; set; }
    [ObservableProperty] public partial bool HasOverallLureMetrics { get; set; }
    [ObservableProperty] public partial string OverallLureRateText { get; set; }
    [ObservableProperty] public partial string OverallLureDetailText { get; set; }

    public ObservableCollection<AchievementDisplayItem> Achievements { get; } = [];
    public ObservableCollection<HistoryRowDisplay> RecentHistory { get; } = [];

    public async Task LoadAsync()
    {
        await _appState.EnsureInitializedAsync();
        var profile = _appState.ActiveProfile!;

        GameModePreset? filter = SelectedFilterIndex switch
        {
            1 => GameModePreset.Dual,
            2 => GameModePreset.Triple,
            3 => GameModePreset.Quad,
            4 => GameModePreset.SinglePosition,
            5 => GameModePreset.DualArithmetic,
            _ => null
        };

        var stats = await _repository.GetDashboardStatsAsync(profile.Id, filter);
        bool isDark = Application.Current?.RequestedTheme != AppTheme.Light;

        PeakNText = stats.PeakNLevel > 0 ? $"{stats.PeakNLevel}-Back" : "—";
        AvgDPrimeText = stats.TotalSessions > 0 ? stats.AvgDPrimeLast7Days.ToString("F2") : "—";
        AvgAccuracyText = stats.TotalSessions > 0 ? stats.AvgAccuracyLast7Days.ToString("P0") : "—";
        LongestStreakText = $"{stats.Streak.LongestStreakDays} d";
        TotalSessionsText = L.Format("StatsTotalsFormat", stats.TotalSessions);

        var lures = stats.OverallLureResistance;
        HasOverallLureMetrics = lures is { HasLures: true };
        if (lures is { HasLures: true, ResistanceRate: { } rate })
        {
            OverallLureRateText = rate.ToString("P0");
            OverallLureDetailText = L.Format("StatsGlobalLureDetailFormat", lures.LuresResisted, lures.TotalLuresPresented, lures.LureFalseAlarms);
        }
        else
        {
            OverallLureRateText = "—";
            OverallLureDetailText = string.Empty;
        }

        ProgressDrawable.IsDarkTheme = isDark;
        ProgressDrawable.Sessions = stats.RecentSessions;
        HeatmapDrawable.IsDarkTheme = isDark;
        HeatmapDrawable.Points = stats.Heatmap90Days;
        RequestChartsInvalidate?.Invoke();

        var unlockedSet = stats.UnlockedAchievements.Select(a => a.Key).ToHashSet(StringComparer.Ordinal);
        Achievements.Clear();
        foreach (var def in AchievementEvaluator.GetLocalizedCatalog())
        {
            bool unlocked = unlockedSet.Contains(def.Key);
            Achievements.Add(new AchievementDisplayItem(
                Icon: def.IconGlyph,
                Title: def.Title,
                Description: def.Description,
                IsUnlocked: unlocked,
                BorderColor: unlocked ? Color.FromArgb("#F59E0B") : Color.FromArgb("#24324A"),
                CardOpacity: unlocked ? 1.0 : 0.48));
        }

        RecentHistory.Clear();
        foreach (var s in stats.RecentSessions.Take(25))
        {
            var local = s.StartedAtUtc.ToLocalTime();
            (string glyph, Color color) = s.AdaptiveOutcome switch
            {
                AdaptiveOutcome.LevelUp => ("▲", Color.FromArgb("#10B981")),
                AdaptiveOutcome.LevelDown => ("▼", Color.FromArgb("#F59E0B")),
                _ => ("●", Color.FromArgb("#38BDF8"))
            };

            string rt = s.AvgReactionTimeMs.HasValue ? $" · {Math.Round(s.AvgReactionTimeMs.Value)}ms" : string.Empty;
            string lureTag = s.LureRate > 0 ? " · ⚡Lures" : string.Empty;
            RecentHistory.Add(new HistoryRowDisplay(
                SessionId: s.Id,
                ModeAndLevel: $"{s.Mode.ToDisplayName()} · {s.NLevel}-Back{lureTag}",
                DateLabel: local.ToString("dd MMM HH:mm", L.CurrentCulture),
                MetricsLabel: $"{s.CombinedAccuracy:P0} · d' {s.CombinedDPrime:F2}{rt}",
                OutcomeGlyph: glyph,
                OutcomeColor: color));
        }
    }

    [RelayCommand]
    private async Task SelectFilterAsync(string idxStr)
    {
        if (int.TryParse(idxStr, out int idx))
        {
            SelectedFilterIndex = idx;
            await LoadAsync();
        }
    }

    [RelayCommand]
    private async Task OpenSessionDetailAsync(Guid sessionId)
    {
        var detail = await _repository.GetSessionDetailAsync(sessionId);
        if (detail is null)
            return;

        _appState.SelectedHistoryDetail = detail;
        await Shell.Current.GoToAsync("summary");
    }

    [RelayCommand]
    private async Task ExportCsvAsync()
    {
        await _appState.EnsureInitializedAsync();
        var profile = _appState.ActiveProfile!;
        string exportDir = Path.Combine(FileSystem.AppDataDirectory, "exports");
        Directory.CreateDirectory(exportDir);

        string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        string sessionsPath = Path.Combine(exportDir, $"nback_sessions_{stamp}.csv");
        string trialsPath = Path.Combine(exportDir, $"nback_trials_{stamp}.csv");

        string sessionsCsv = await _exportService.ExportSessionsCsvAsync(profile.Id);
        string trialsCsv = await _exportService.ExportTrialsCsvAsync(profile.Id);

        await File.WriteAllTextAsync(sessionsPath, sessionsCsv);
        await File.WriteAllTextAsync(trialsPath, trialsCsv);

        _lastExportedFilePath = sessionsPath;
        HasLastExportFile = true;
        ExportStatusText = L.Format("StatsCsvExportedFormat", Path.GetFileName(sessionsPath), Path.GetFileName(trialsPath));
    }

    [RelayCommand]
    private async Task ExportJsonAsync()
    {
        await _appState.EnsureInitializedAsync();
        var profile = _appState.ActiveProfile!;
        string exportDir = Path.Combine(FileSystem.AppDataDirectory, "exports");
        Directory.CreateDirectory(exportDir);

        string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        string jsonPath = Path.Combine(exportDir, $"nback_backup_{stamp}.json");
        string json = await _exportService.ExportProfileBackupJsonAsync(profile.Id);
        await File.WriteAllTextAsync(jsonPath, json);

        _lastExportedFilePath = jsonPath;
        HasLastExportFile = true;
        ExportStatusText = L.Format("StatsJsonExportedFormat", Path.GetFileName(jsonPath));
    }

    [RelayCommand]
    private async Task ShareLastExportAsync()
    {
        if (string.IsNullOrWhiteSpace(_lastExportedFilePath) || !File.Exists(_lastExportedFilePath))
        {
            ExportStatusText = L.Get("StatsShareNoFile");
            return;
        }

        try
        {
            await Share.Default.RequestAsync(new ShareFileRequest
            {
                Title = L.Get("StatsShareTitle"),
                File = new ShareFile(_lastExportedFilePath)
            });
        }
        catch (Exception ex)
        {
            ExportStatusText = $"{ex.Message} ({_lastExportedFilePath})";
        }
    }

    [RelayCommand]
    private async Task ImportJsonAsync()
    {
        try
        {
            var jsonType = new FilePickerFileType(new Dictionary<DevicePlatform, IEnumerable<string>>
            {
                { DevicePlatform.WinUI, [".json"] },
                { DevicePlatform.Android, ["application/json", "text/plain"] },
                { DevicePlatform.iOS, ["public.json"] },
                { DevicePlatform.MacCatalyst, ["public.json"] }
            });

            var picked = await FilePicker.Default.PickAsync(new PickOptions
            {
                PickerTitle = L.Get("StatsImportPickerTitle"),
                FileTypes = jsonType
            });

            if (picked is null)
                return;

            using var stream = await picked.OpenReadAsync();
            using var reader = new StreamReader(stream);
            string json = await reader.ReadToEndAsync();

            var summary = await _exportService.ImportProfileBackupJsonAsync(json);
            await _appState.SetActiveProfileAsync(summary.ProfileId);
            await LoadAsync();

            ExportStatusText = L.Format("StatsImportCompletedFormat", summary.SessionsImported, summary.SessionsSkippedAsDuplicates, summary.AchievementsImported);
        }
        catch (Exception ex)
        {
            ExportStatusText = L.Format("StatsImportErrorFormat", ex.Message);
        }
    }
}
