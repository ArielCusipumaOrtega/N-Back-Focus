using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NBack.Core.Localization;
using NBack.Core.Models;
using NBack.Core.Session;
using NBack.Data.Repositories;
using NBack.Presentation.Abstractions;
using NBack.Presentation.Services;

namespace NBack.Presentation.ViewModels;

public partial class HomeViewModel : ObservableObject
{
    private readonly AppStateService _appState;
    private readonly INBackRepository _repository;
    private readonly KeyboardInputService _keyboard;
    private readonly INavigationService _navigation;
    private readonly IUiDispatcher _dispatcher;
    private readonly IDevicePlatformService _devicePlatform;
    private bool _keyboardAttached;
    private bool _isLaunching;

    public HomeViewModel(
        AppStateService appState,
        INBackRepository repository,
        KeyboardInputService keyboard,
        INavigationService navigation,
        IUiDispatcher dispatcher,
        IDevicePlatformService devicePlatform)
    {
        _appState = appState;
        _repository = repository;
        _keyboard = keyboard;
        _navigation = navigation;
        _dispatcher = dispatcher;
        _devicePlatform = devicePlatform;

        ProfileName = "Jugador Principal";
        SelectedMode = GameModePreset.Dual;
        CurrentNLevel = 2;
        BestNLevel = 2;
        DailyGoalBlocks = 5;
        RecentDPrimeText = "—";
        RecentAccuracyText = "—";
        IsDualSelected = true;

        _appState.DataUpdated += () => _dispatcher.BeginInvokeOnMainThread(async () => await LoadAsync());
        _appState.ProfileChanged += () => _dispatcher.BeginInvokeOnMainThread(async () => await LoadAsync());
        LocalizedStrings.Current.PropertyChanged += (_, _) => RaiseLocalizedComputedProperties();
    }

    public LocalizedStrings L => LocalizedStrings.Current;
    public event Action<int, int, bool>? GoalRingUpdated;

    [ObservableProperty] public partial string ProfileName { get; set; }
    [ObservableProperty] public partial GameModePreset SelectedMode { get; set; }
    [ObservableProperty] public partial int CurrentNLevel { get; set; }
    [ObservableProperty] public partial int BestNLevel { get; set; }
    [ObservableProperty] public partial int SelectedPresetIndex { get; set; } // 0=Estándar, 1=Lures, 2=Auto-Velocidad

    [ObservableProperty] public partial int BlocksToday { get; set; }
    [ObservableProperty] public partial int DailyGoalBlocks { get; set; }
    [ObservableProperty] public partial double DailyGoalProgress { get; set; }
    [ObservableProperty] public partial int CurrentStreakDays { get; set; }
    [ObservableProperty] public partial int TotalSessions { get; set; }
    [ObservableProperty] public partial string RecentDPrimeText { get; set; }
    [ObservableProperty] public partial string RecentAccuracyText { get; set; }

    [ObservableProperty] public partial bool IsSinglePosSelected { get; set; }
    [ObservableProperty] public partial bool IsSingleAudioSelected { get; set; }
    [ObservableProperty] public partial bool IsDualSelected { get; set; }
    [ObservableProperty] public partial bool IsTripleSelected { get; set; }
    [ObservableProperty] public partial bool IsQuadSelected { get; set; }
    [ObservableProperty] public partial bool IsDualArithmeticSelected { get; set; }

    public string GreetingText => L.Format("GreetingFormat", ProfileName);
    public string ModeTitle => SelectedMode.ToDisplayName();
    public string RecordBadgeText => L.Format("RecordFormat", BestNLevel);
    public string StartButtonText => L.Format("StartButtonFormat", SelectedMode.ToDisplayName(), CurrentNLevel);
    public string GuidedWorkoutButtonText => L.Format("GuidedWorkoutButtonFormat", DailyGoalBlocks);
    public string DailyGoalSummary => L.Format("DailyGoalSummaryFormat", BlocksToday, DailyGoalBlocks);
    public string StreakSummaryText => CurrentStreakDays == 1
        ? L.Get("StreakSingleDay")
        : L.Format("StreakMultiDayFormat", CurrentStreakDays);
    public string PresetDescription => SelectedPresetIndex switch
    {
        1 => L.Get("PresetLuresDesc"),
        2 => L.Get("PresetAutoSpeedDesc"),
        _ => L.Get("PresetStandardDesc")
    };

    partial void OnProfileNameChanged(string value) => OnPropertyChanged(nameof(GreetingText));
    partial void OnBestNLevelChanged(int value) => OnPropertyChanged(nameof(RecordBadgeText));

    partial void OnSelectedModeChanged(GameModePreset value)
    {
        IsSinglePosSelected = value == GameModePreset.SinglePosition;
        IsSingleAudioSelected = value == GameModePreset.SingleAudio;
        IsDualSelected = value == GameModePreset.Dual;
        IsTripleSelected = value == GameModePreset.Triple;
        IsQuadSelected = value == GameModePreset.Quad;
        IsDualArithmeticSelected = value == GameModePreset.DualArithmetic;
        OnPropertyChanged(nameof(ModeTitle));
        OnPropertyChanged(nameof(StartButtonText));
    }

    partial void OnCurrentNLevelChanged(int value) => OnPropertyChanged(nameof(StartButtonText));
    partial void OnBlocksTodayChanged(int value) => OnPropertyChanged(nameof(DailyGoalSummary));
    partial void OnDailyGoalBlocksChanged(int value)
    {
        OnPropertyChanged(nameof(DailyGoalSummary));
        OnPropertyChanged(nameof(GuidedWorkoutButtonText));
    }
    partial void OnCurrentStreakDaysChanged(int value) => OnPropertyChanged(nameof(StreakSummaryText));
    partial void OnSelectedPresetIndexChanged(int value) => OnPropertyChanged(nameof(PresetDescription));

    private void RaiseLocalizedComputedProperties()
    {
        OnPropertyChanged(nameof(GreetingText));
        OnPropertyChanged(nameof(ModeTitle));
        OnPropertyChanged(nameof(RecordBadgeText));
        OnPropertyChanged(nameof(StartButtonText));
        OnPropertyChanged(nameof(GuidedWorkoutButtonText));
        OnPropertyChanged(nameof(DailyGoalSummary));
        OnPropertyChanged(nameof(StreakSummaryText));
        OnPropertyChanged(nameof(PresetDescription));
        GoalRingUpdated?.Invoke(BlocksToday, DailyGoalBlocks, _devicePlatform.IsDarkTheme);
    }

    public async Task LoadAsync()
    {
        await _appState.EnsureInitializedAsync();
        var profile = _appState.ActiveProfile!;
        ProfileName = profile.DisplayName;
        DailyGoalBlocks = profile.DailyGoalBlocks;

        var modeState = await _repository.GetOrCreateModeStateAsync(profile.Id, SelectedMode);
        CurrentNLevel = modeState.CurrentNLevel;
        BestNLevel = modeState.BestNLevel;

        var stats = await _repository.GetDashboardStatsAsync(profile.Id, SelectedMode);
        BlocksToday = stats.Streak.BlocksCompletedToday;
        DailyGoalProgress = DailyGoalBlocks > 0 ? Math.Clamp((double)BlocksToday / DailyGoalBlocks, 0.0, 1.0) : 0.0;
        CurrentStreakDays = stats.Streak.CurrentStreakDays;
        TotalSessions = stats.TotalSessions;
        RecentDPrimeText = stats.TotalSessions > 0 ? stats.AvgDPrimeLast7Days.ToString("F2") : "—";
        RecentAccuracyText = stats.TotalSessions > 0 ? stats.AvgAccuracyLast7Days.ToString("P0") : "—";

        GoalRingUpdated?.Invoke(BlocksToday, DailyGoalBlocks, _devicePlatform.IsDarkTheme);
    }

    [RelayCommand]
    private async Task SelectModeAsync(string modeName)
    {
        if (Enum.TryParse<GameModePreset>(modeName, out var mode))
        {
            SelectedMode = mode;
            await LoadAsync();
        }
    }

    [RelayCommand]
    private void SelectPreset(string presetIdx)
    {
        if (int.TryParse(presetIdx, out int idx))
            SelectedPresetIndex = Math.Clamp(idx, 0, 2);
    }

    [RelayCommand]
    private async Task AdjustNLevelAsync(string deltaStr)
    {
        if (!int.TryParse(deltaStr, out int delta))
            return;

        int next = Math.Clamp(CurrentNLevel + delta, 1, 20);
        if (next == CurrentNLevel)
            return;

        CurrentNLevel = next;
        if (_appState.ActiveProfile is not null)
        {
            var existing = await _repository.GetOrCreateModeStateAsync(_appState.ActiveProfile.Id, SelectedMode);
            await _repository.UpsertModeStateAsync(existing with
            {
                CurrentNLevel = next,
                UpdatedAtUtc = DateTimeOffset.UtcNow
            });
        }
    }

    public void ActivateKeyboard()
    {
        _isLaunching = false;
        if (_keyboardAttached)
            return;
        _keyboard.KeyPressed += OnHardwareKeyPressed;
        _keyboardAttached = true;
    }

    public void DeactivateKeyboard()
    {
        if (!_keyboardAttached)
            return;
        _keyboard.KeyPressed -= OnHardwareKeyPressed;
        _keyboardAttached = false;
    }

    private void OnHardwareKeyPressed(string key)
    {
        if (!_keyboardAttached || !string.Equals(key, "Enter", StringComparison.OrdinalIgnoreCase))
            return;

        _dispatcher.BeginInvokeOnMainThread(async () =>
        {
            if (_keyboardAttached && !_isLaunching)
                await StartTrainingAsync();
        });
    }

    [RelayCommand]
    private async Task StartTrainingAsync()
    {
        await LaunchSessionAsync(guidedWorkout: false);
    }

    [RelayCommand]
    private async Task StartGuidedWorkoutAsync()
    {
        await LaunchSessionAsync(guidedWorkout: true);
    }

    private async Task LaunchSessionAsync(bool guidedWorkout)
    {
        if (_isLaunching)
            return;
        _isLaunching = true;

        try
        {
            await _appState.EnsureInitializedAsync();
            var prefs = _appState.ActiveProfile!.Preferences;

            double lureRate = SelectedPresetIndex == 1 ? Math.Max(0.15, prefs.LureRate) : prefs.LureRate;
            bool autoSpeed = SelectedPresetIndex == 2 || prefs.AdaptiveSpeedEnabled;
            int stimMs = SelectedPresetIndex == 2 ? Math.Min(450, prefs.StimulusDurationMs) : prefs.StimulusDurationMs;
            int isiMs = SelectedPresetIndex == 2 ? Math.Min(2000, prefs.InterStimulusMs) : prefs.InterStimulusMs;

            _appState.SelectedHistoryDetail = null;
            _appState.IsTutorialSession = false;
            _appState.ActiveGuidedWorkout = guidedWorkout
                ? new GuidedWorkoutState(Math.Clamp(DailyGoalBlocks, 2, 10), restSeconds: 15)
                : null;

            _appState.PendingSessionConfig = new SessionConfig(
                Mode: SelectedMode,
                ActiveModalities: SelectedMode.ToModalities(),
                NLevel: CurrentNLevel,
                BaseTrials: prefs.BaseTrials,
                StimulusDurationMs: stimMs,
                InterStimulusMs: isiMs,
                TargetMatchRate: prefs.TargetMatchRate,
                LureRate: lureRate,
                Grid4x4: prefs.Grid4x4,
                AdaptiveEnabled: prefs.AdaptiveEnabled,
                RealtimeFeedback: prefs.RealtimeFeedback,
                LevelUpThreshold: prefs.LevelUpThreshold,
                LevelDownThreshold: prefs.LevelDownThreshold,
                AdaptiveSpeedEnabled: autoSpeed);

            DeactivateKeyboard();
            await _navigation.GoToAsync("game");
        }
        finally
        {
            _isLaunching = false;
        }
    }

    [RelayCommand]
    private async Task OpenTutorialAsync()
    {
        await _navigation.GoToAsync("tutorial");
    }
}
