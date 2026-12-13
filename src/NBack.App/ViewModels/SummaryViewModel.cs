using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NBack.Core.Analytics;
using NBack.Core.Engine;
using NBack.Core.Localization;
using NBack.Core.Models;
using NBack.Data.Models;
using NBack.Presentation.Services;

namespace NBack.App.ViewModels;

public sealed record ModalityScoreDisplay(
    string ModalityName,
    string AccuracyText,
    string DPrimeText,
    string MatrixText,
    string ReactionTimeText,
    double AccuracyRatio);

public sealed record TrialTimelineItem(
    int TrialNumber,
    string Label,
    Color BadgeColor,
    string TooltipSummary);

public partial class SummaryViewModel : ObservableObject
{
    private readonly AppStateService _appState;
    private readonly KeyboardInputService _keyboard;
    private SessionConfig? _nextPlayConfig;
    private bool _isHistoricalView;
    private bool _keyboardAttached;
    private IDispatcherTimer? _restTimer;
    private int _restSecondsRemaining;
    private bool _isRestPaused;

    public SummaryViewModel(AppStateService appState, KeyboardInputService keyboard)
    {
        _appState = appState;
        _keyboard = keyboard;

        OutcomeHeadline = L.Get("SummaryDefaultHeadline");
        OutcomeReason = string.Empty;
        OutcomeAccentColor = Color.FromArgb("#38BDF8");
        ModeSubtitle = string.Empty;
        CombinedAccuracyText = "0%";
        CombinedDPrimeText = "0.00";
        AvgReactionText = "—";
        NextNButtonText = L.Format("SummaryNextBlockFormat", 2);
        BackButtonText = L.Get("SummaryHomeButton");
        NewAchievementsText = string.Empty;
        LureResistanceRateText = "—";
        LureResistanceDetailText = string.Empty;
        KeyboardHintText = L.Get("SummaryKeyboardHint");
        GuidedBannerTitle = string.Empty;
        GuidedBannerDetail = string.Empty;
        GuidedPauseButtonText = L.Get("SummaryPauseRest");
        GuidedFinalStatsText = string.Empty;
    }

    [ObservableProperty] public partial string OutcomeHeadline { get; set; }
    [ObservableProperty] public partial string OutcomeReason { get; set; }
    [ObservableProperty] public partial Color OutcomeAccentColor { get; set; }
    [ObservableProperty] public partial string ModeSubtitle { get; set; }

    [ObservableProperty] public partial string CombinedAccuracyText { get; set; }
    [ObservableProperty] public partial string CombinedDPrimeText { get; set; }
    [ObservableProperty] public partial string AvgReactionText { get; set; }
    [ObservableProperty] public partial string NextNButtonText { get; set; }
    [ObservableProperty] public partial string BackButtonText { get; set; }

    [ObservableProperty] public partial bool HasNewAchievements { get; set; }
    [ObservableProperty] public partial string NewAchievementsText { get; set; }

    [ObservableProperty] public partial bool HasLureMetrics { get; set; }
    [ObservableProperty] public partial string LureResistanceRateText { get; set; }
    [ObservableProperty] public partial string LureResistanceDetailText { get; set; }
    [ObservableProperty] public partial string KeyboardHintText { get; set; }

    // Sesión Diaria Guiada (descanso entre bloques o resumen final consolidado)
    [ObservableProperty] public partial bool IsGuidedRestActive { get; set; }
    [ObservableProperty] public partial bool IsGuidedWorkoutCompleted { get; set; }
    [ObservableProperty] public partial string GuidedBannerTitle { get; set; }
    [ObservableProperty] public partial string GuidedBannerDetail { get; set; }
    [ObservableProperty] public partial string GuidedPauseButtonText { get; set; }
    [ObservableProperty] public partial double GuidedRestProgress { get; set; }
    [ObservableProperty] public partial string GuidedFinalStatsText { get; set; }

    public ObservableCollection<ModalityScoreDisplay> ModalityBreakdown { get; } = [];
    public ObservableCollection<TrialTimelineItem> TrialTimeline { get; } = [];
    public LocalizedStrings L => LocalizedStrings.Current;

    public void ActivateKeyboard()
    {
        if (_keyboardAttached)
            return;
        _keyboard.KeyPressed += OnHardwareKeyPressed;
        _keyboardAttached = true;
    }

    public void DeactivateKeyboard()
    {
        StopRestTimer();
        if (!_keyboardAttached)
            return;
        _keyboard.KeyPressed -= OnHardwareKeyPressed;
        _keyboardAttached = false;
    }

    public void StartGuidedRestTimerIfNeeded(IDispatcher dispatcher)
    {
        StopRestTimer();
        var workout = _appState.ActiveGuidedWorkout;
        if (_isHistoricalView || workout is null || !workout.HasMoreBlocks)
            return;

        _restSecondsRemaining = workout.RestSeconds;
        _isRestPaused = false;
        GuidedPauseButtonText = L.Get("SummaryPauseRest");
        UpdateGuidedRestLabels(workout);

        _restTimer = dispatcher.CreateTimer();
        _restTimer.Interval = TimeSpan.FromSeconds(1);
        _restTimer.Tick += OnRestTimerTick;
        _restTimer.Start();
    }

    private void StopRestTimer()
    {
        if (_restTimer is not null)
        {
            _restTimer.Stop();
            _restTimer.Tick -= OnRestTimerTick;
            _restTimer = null;
        }
    }

    private async void OnRestTimerTick(object? sender, EventArgs e)
    {
        if (_isRestPaused || _appState.ActiveGuidedWorkout is not { HasMoreBlocks: true } workout)
            return;

        _restSecondsRemaining--;
        if (_restSecondsRemaining <= 0)
        {
            StopRestTimer();
            await PlayNextBlockAsync();
            return;
        }

        UpdateGuidedRestLabels(workout);
    }

    private void UpdateGuidedRestLabels(Core.Session.GuidedWorkoutState workout)
    {
        GuidedBannerTitle = L.Format("SummaryGuidedBlockDoneFormat", workout.CompletedBlocks, workout.TotalBlocks);
        GuidedBannerDetail = _isRestPaused
            ? L.Format("SummaryGuidedRestPausedFormat", _restSecondsRemaining)
            : L.Format("SummaryGuidedRestRunningFormat", _restSecondsRemaining);
        GuidedRestProgress = Math.Clamp(1.0 - (double)_restSecondsRemaining / workout.RestSeconds, 0.0, 1.0);
    }

    private void OnHardwareKeyPressed(string key)
    {
        MainThread.BeginInvokeOnMainThread(async () =>
        {
            if (!_keyboardAttached)
                return;

            if (string.Equals(key, "Enter", StringComparison.OrdinalIgnoreCase))
            {
                await PlayNextBlockAsync();
            }
            else if (string.Equals(key, "Escape", StringComparison.OrdinalIgnoreCase))
            {
                await ReturnHomeAsync();
            }
        });
    }

    public void LoadFromLastSession()
    {
        if (_appState.SelectedHistoryDetail is { } history)
        {
            LoadFromHistoryDetail(history);
            return;
        }

        var result = _appState.LastSessionResult;
        if (result is null)
            return;

        _isHistoricalView = false;
        BackButtonText = L.Get("SummaryHomeButton");
        KeyboardHintText = L.Get("SummaryKeyboardHint");

        ModeSubtitle = _appState.IsTutorialSession
            ? L.Get("SummaryTutorialSubtitle")
            : $"{result.Config.Mode.ToDisplayName()} · {result.Config.NLevel}-Back · {result.DurationSeconds}s";

        ApplyOutcomeBanner(result.AdaptiveDecision.Outcome, result.AdaptiveDecision.PreviousN, result.AdaptiveDecision.NextN, result.AdaptiveDecision.Reason);

        CombinedAccuracyText = result.CombinedAccuracy.ToString("P0");
        CombinedDPrimeText = result.CombinedDPrime.ToString("F2");
        AvgReactionText = result.AvgReactionTimeMs.HasValue
            ? $"{Math.Round(result.AvgReactionTimeMs.Value)} ms"
            : "—";

        NextNButtonText = _appState.IsTutorialSession
            ? L.Get("SummaryGoToDual2")
            : L.Format("SummaryNextBlockFormat", result.AdaptiveDecision.NextN);

        _nextPlayConfig = _appState.IsTutorialSession
            ? SessionConfig.CreateDefault(GameModePreset.Dual, nLevel: 2)
            : result.Config with
            {
                NLevel = result.AdaptiveDecision.NextN,
                InterStimulusMs = result.AdaptiveDecision.NextIsiMs,
                Seed = null
            };

        // Configurar estado de Sesión Diaria Guiada (si aplica)
        var workout = _appState.ActiveGuidedWorkout;
        if (!_appState.IsTutorialSession && workout is not null)
        {
            if (workout.HasMoreBlocks)
            {
                IsGuidedRestActive = true;
                IsGuidedWorkoutCompleted = false;
                _restSecondsRemaining = workout.RestSeconds;
                UpdateGuidedRestLabels(workout);
                NextNButtonText = L.Format("SummaryStartGuidedBlockFormat", workout.CurrentBlockNumber, workout.TotalBlocks, result.AdaptiveDecision.NextN);
                BackButtonText = L.Get("SummaryEndGuided");
            }
            else
            {
                IsGuidedRestActive = false;
                IsGuidedWorkoutCompleted = true;
                var summary = workout.BuildSummary();
                var dur = TimeSpan.FromSeconds(summary.TotalDurationSeconds);
                GuidedBannerTitle = L.Format("SummaryGuidedCompletedFormat", summary.CompletedBlocks, summary.TotalPlannedBlocks);
                GuidedFinalStatsText = L.Format(
                    "SummaryGuidedFinalStatsFormat",
                    summary.AverageAccuracy,
                    summary.AverageDPrime,
                    summary.PeakNLevel,
                    dur.ToString(@"mm\:ss"));
                NextNButtonText = L.Get("SummaryExtraBlock");
                BackButtonText = L.Get("SummaryFinish");
                _appState.ActiveGuidedWorkout = null;
            }
        }
        else
        {
            IsGuidedRestActive = false;
            IsGuidedWorkoutCompleted = false;
        }

        PopulateModalityScores(result.ModalityScores);

        var lureSummary = result.LureResistance ?? ScoringEngine.ComputeLureResistance(
            result.Trials.Select(t => (t.TrialIndex, t.Stimulus.LureModalities, t.UserResponses)),
            result.Config.ActiveModalities,
            result.Config.NLevel);
        ApplyLureMetrics(lureSummary);

        TrialTimeline.Clear();
        foreach (var t in result.Trials)
        {
            if (t.TrialIndex < result.Config.NLevel)
            {
                TrialTimeline.Add(new TrialTimelineItem(t.TrialIndex + 1, "W", Color.FromArgb("#475569"), L.Get("SummaryWarmupTooltip")));
                continue;
            }

            bool anyError = t.Judgments.Values.Any(j => j is ResponseJudgment.Miss or ResponseJudgment.FalseAlarm);
            bool anyHit = t.Judgments.Values.Any(j => j == ResponseJudgment.Hit);
            bool isLure = t.Stimulus.LureModalities != StimulusModality.None;

            Color badge = anyError
                ? Color.FromArgb("#F43F5E")
                : anyHit
                    ? Color.FromArgb("#10B981")
                    : isLure
                        ? Color.FromArgb("#F59E0B")
                        : Color.FromArgb("#334155");

            string label = anyError ? "✗" : anyHit ? "✓" : isLure ? "L" : "·";
            TrialTimeline.Add(new TrialTimelineItem(t.TrialIndex + 1, label, badge, L.Format("SummaryTrialTooltipFormat", t.TrialIndex + 1)));
        }

        var unlockedKeys = _appState.LastSavedOutcome?.NewlyUnlockedAchievementKeys ?? [];
        HasNewAchievements = unlockedKeys.Count > 0;
        if (HasNewAchievements)
        {
            var catalog = AchievementEvaluator.GetLocalizedCatalog();
            var names = unlockedKeys
                .Select(k => catalog.FirstOrDefault(a => a.Key == k))
                .Where(a => a is not null)
                .Select(a => $"{a!.IconGlyph} {a.Title}");
            NewAchievementsText = L.Get("SummaryNewAchievementsPrefix") + string.Join(" · ", names);
        }
        else
        {
            NewAchievementsText = string.Empty;
        }
    }

    private void LoadFromHistoryDetail(SessionDetailRecord detail)
    {
        _isHistoricalView = true;
        var s = detail.Summary;
        BackButtonText = L.Get("SummaryBackToStats");
        NextNButtonText = L.Format("SummaryRetrainFormat", s.Mode.ToDisplayName(), s.NLevel);
        KeyboardHintText = L.Get("SummaryHistoryKeyboardHint");

        var localDate = s.StartedAtUtc.ToLocalTime();
        ModeSubtitle = $"{L.Get("SummaryHistoryPrefix")} · {localDate.ToString("dd MMM yyyy HH:mm", L.CurrentCulture)} · {s.Mode.ToDisplayName()} · {s.NLevel}-Back · {s.DurationSeconds}s";

        ApplyOutcomeBanner(s.AdaptiveOutcome, s.NLevel, s.NextNLevel, s.AdaptiveReason);

        CombinedAccuracyText = s.CombinedAccuracy.ToString("P0");
        CombinedDPrimeText = s.CombinedDPrime.ToString("F2");
        AvgReactionText = s.AvgReactionTimeMs.HasValue
            ? $"{Math.Round(s.AvgReactionTimeMs.Value)} ms"
            : "—";

        int baseTrials = Math.Clamp(s.TrialCount - s.NLevel, 5, 100);
        _nextPlayConfig = new SessionConfig(
            Mode: s.Mode,
            ActiveModalities: s.ActiveModalities,
            NLevel: s.NLevel,
            BaseTrials: baseTrials,
            StimulusDurationMs: s.StimulusMs,
            InterStimulusMs: s.IsiMs,
            TargetMatchRate: s.TargetMatchRate,
            LureRate: s.LureRate,
            Grid4x4: s.Grid4x4,
            AdaptiveEnabled: _appState.ActiveProfile?.Preferences.AdaptiveEnabled ?? true,
            RealtimeFeedback: _appState.ActiveProfile?.Preferences.RealtimeFeedback ?? true);

        PopulateModalityScores(detail.ModalityScores);

        var lureSummary = ScoringEngine.ComputeLureResistance(
            detail.Trials.Select(t => (t.TrialIndex, t.LureModalities, t.UserResponses)),
            s.ActiveModalities,
            s.NLevel);
        ApplyLureMetrics(lureSummary);

        TrialTimeline.Clear();
        foreach (var t in detail.Trials)
        {
            if (t.TrialIndex < s.NLevel)
            {
                TrialTimeline.Add(new TrialTimelineItem(t.TrialIndex + 1, "W", Color.FromArgb("#475569"), L.Get("SummaryWarmupTooltip")));
                continue;
            }

            bool anyError = false;
            bool anyHit = false;
            foreach (var mod in s.ActiveModalities.EnumerateActive())
            {
                bool expected = (t.ExpectedMatches & mod) == mod;
                bool pressed = (t.UserResponses & mod) == mod;
                if (expected && pressed) anyHit = true;
                else if (expected != pressed) anyError = true;
            }

            bool isLure = t.LureModalities != StimulusModality.None;
            Color badge = anyError
                ? Color.FromArgb("#F43F5E")
                : anyHit
                    ? Color.FromArgb("#10B981")
                    : isLure
                        ? Color.FromArgb("#F59E0B")
                        : Color.FromArgb("#334155");

            string label = anyError ? "✗" : anyHit ? "✓" : isLure ? "L" : "·";
            TrialTimeline.Add(new TrialTimelineItem(t.TrialIndex + 1, label, badge, L.Format("SummaryTrialTooltipFormat", t.TrialIndex + 1)));
        }

        HasNewAchievements = false;
        NewAchievementsText = string.Empty;
        IsGuidedRestActive = false;
        IsGuidedWorkoutCompleted = false;
    }

    private void ApplyOutcomeBanner(AdaptiveOutcome outcome, int prevN, int nextN, string reason)
    {
        switch (outcome)
        {
            case AdaptiveOutcome.LevelUp:
                OutcomeHeadline = L.Format("SummaryLevelUpFormat", prevN, nextN);
                OutcomeAccentColor = Color.FromArgb("#10B981");
                break;
            case AdaptiveOutcome.LevelDown:
                OutcomeHeadline = L.Format("SummaryLevelDownFormat", prevN, nextN);
                OutcomeAccentColor = Color.FromArgb("#F59E0B");
                break;
            default:
                OutcomeHeadline = L.Format("SummaryMaintainFormat", nextN);
                OutcomeAccentColor = Color.FromArgb("#38BDF8");
                break;
        }
        OutcomeReason = reason;
    }

    private void PopulateModalityScores(IReadOnlyList<ModalityScore> scores)
    {
        ModalityBreakdown.Clear();
        foreach (var m in scores)
        {
            ModalityBreakdown.Add(new ModalityScoreDisplay(
                ModalityName: m.Modality.ToShortName(),
                AccuracyText: m.JaeggiAccuracy.ToString("P0"),
                DPrimeText: $"d' {m.DPrime:F2}",
                MatrixText: L.Format("SummaryMatrixFormat", m.Hits, m.Misses, m.FalseAlarms),
                ReactionTimeText: m.AvgReactionTimeMs.HasValue ? $"{Math.Round(m.AvgReactionTimeMs.Value)} ms" : "—",
                AccuracyRatio: m.JaeggiAccuracy));
        }
    }

    private void ApplyLureMetrics(LureResistanceSummary summary)
    {
        HasLureMetrics = summary.HasLures;
        if (summary.HasLures && summary.ResistanceRate.HasValue)
        {
            LureResistanceRateText = summary.ResistanceRate.Value.ToString("P0");
            LureResistanceDetailText = L.Format("SummaryLureDetailFormat", summary.LuresResisted, summary.TotalLuresPresented, summary.LureFalseAlarms);
        }
        else
        {
            LureResistanceRateText = "—";
            LureResistanceDetailText = string.Empty;
        }
    }

    [RelayCommand]
    private void ToggleRestPause()
    {
        if (_appState.ActiveGuidedWorkout is not { HasMoreBlocks: true } workout)
            return;

        _isRestPaused = !_isRestPaused;
        GuidedPauseButtonText = _isRestPaused ? L.Get("SummaryResumeRest") : L.Get("SummaryPauseRest");
        UpdateGuidedRestLabels(workout);
    }

    [RelayCommand]
    private async Task PlayNextBlockAsync()
    {
        StopRestTimer();
        if (_nextPlayConfig is null)
        {
            await ReturnHomeAsync();
            return;
        }

        _appState.SelectedHistoryDetail = null;
        _appState.IsTutorialSession = false;
        _appState.PendingSessionConfig = _nextPlayConfig;

        DeactivateKeyboard();
        await Shell.Current.GoToAsync("../game");
    }

    [RelayCommand]
    private async Task ReturnHomeAsync()
    {
        StopRestTimer();
        if (_isHistoricalView)
            _appState.SelectedHistoryDetail = null;
        else
            _appState.ActiveGuidedWorkout = null;

        DeactivateKeyboard();
        await Shell.Current.GoToAsync("..");
    }
}
