using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NBack.Audio.Abstractions;
using NBack.Core.Localization;
using NBack.Core.Models;
using NBack.Core.Session;
using NBack.Data.Repositories;
using NBack.Presentation.Abstractions;
using NBack.Presentation.Services;

namespace NBack.Presentation.ViewModels;

public partial class GameViewModel : ObservableObject
{
    private readonly AppStateService _appState;
    private readonly INBackRepository _repository;
    private readonly IAudioFeedbackService _audio;
    private readonly KeyboardInputService _keyboard;
    private readonly INavigationService _navigation;
    private readonly IUiDispatcher _dispatcher;
    private readonly IDevicePlatformService _devicePlatform;

    private SessionController? _controller;
    private IFrameLoop? _frameLoop;
    private readonly Stopwatch _frameWatch = new();
    private bool _isActive;
    private bool _isCompleting;
    private bool _isTicking;

    private bool _showVisualAudioGlyph;
    private string? _activeAudioLabel;
    private double _audioPulseIntensity;
    private double _feedbackBorderIntensity;
    private string _feedbackBorderHex = "#00000000";

    public GameViewModel(
        AppStateService appState,
        INBackRepository repository,
        IAudioFeedbackService audio,
        KeyboardInputService keyboard,
        INavigationService navigation,
        IUiDispatcher dispatcher,
        IDevicePlatformService devicePlatform)
    {
        _appState = appState;
        _repository = repository;
        _audio = audio;
        _keyboard = keyboard;
        _navigation = navigation;
        _dispatcher = dispatcher;
        _devicePlatform = devicePlatform;

        ModeBadgeText = "DUAL 2-BACK";
        TrialCounterText = "00 / 22";
        PauseButtonText = L.PauseLabel;
        AudioCueText = string.Empty;
        StatusBannerText = string.Empty;
        ShowPositionButton = true;
        ShowAudioButton = true;
        PositionButtonText = "[A] Posición";
        AudioButtonText = "[L] Audio";
        ColorButtonText = "[S] Color";
        ShapeButtonText = "[K] Forma";
        ArithmeticButtonText = "[M] Aritmética";
        PositionBorderHex = "#38BDF8";
        AudioBorderHex = "#818CF8";
        ColorBorderHex = "#F59E0B";
        ShapeBorderHex = "#10B981";
        ArithmeticBorderHex = "#F59E0B";
    }

    public LocalizedStrings L => LocalizedStrings.Current;
    public BoardVisualSnapshot? CurrentBoardSnapshot { get; private set; }
    public SessionState CurrentSessionState => _controller?.State ?? SessionState.Idle;
    public TrialStimulus? ActiveTrial => _controller?.CurrentTrial;

    public event Action<BoardVisualSnapshot>? BoardSnapshotUpdated;
    public event Action<StimulusModality>? RequestButtonPulse;

    [ObservableProperty] public partial string ModeBadgeText { get; set; }
    [ObservableProperty] public partial string TrialCounterText { get; set; }
    [ObservableProperty] public partial double SessionProgress { get; set; }
    [ObservableProperty] public partial string PauseButtonText { get; set; }
    [ObservableProperty] public partial string AudioCueText { get; set; }
    [ObservableProperty] public partial string StatusBannerText { get; set; }
    [ObservableProperty] public partial bool IsPaused { get; set; }

    [ObservableProperty] public partial bool ShowPositionButton { get; set; }
    [ObservableProperty] public partial bool ShowAudioButton { get; set; }
    [ObservableProperty] public partial bool ShowColorButton { get; set; }
    [ObservableProperty] public partial bool ShowShapeButton { get; set; }
    [ObservableProperty] public partial bool ShowArithmeticButton { get; set; }

    [ObservableProperty] public partial string PositionButtonText { get; set; }
    [ObservableProperty] public partial string AudioButtonText { get; set; }
    [ObservableProperty] public partial string ColorButtonText { get; set; }
    [ObservableProperty] public partial string ShapeButtonText { get; set; }
    [ObservableProperty] public partial string ArithmeticButtonText { get; set; }

    [ObservableProperty] public partial string PositionBorderHex { get; set; }
    [ObservableProperty] public partial string AudioBorderHex { get; set; }
    [ObservableProperty] public partial string ColorBorderHex { get; set; }
    [ObservableProperty] public partial string ShapeBorderHex { get; set; }
    [ObservableProperty] public partial string ArithmeticBorderHex { get; set; }

    private UserPreferences ActivePrefs => _appState.ActiveProfile?.Preferences ?? new UserPreferences();

    public async Task InitializeAndStartAsync()
    {
        if (_isActive)
            return;

        await _appState.EnsureInitializedAsync();
        var config = _appState.PendingSessionConfig ?? SessionConfig.CreateDefault(GameModePreset.Dual, 2);
        var prefs = ActivePrefs;

        _isActive = true;
        _isCompleting = false;
        IsPaused = false;
        PauseButtonText = L.PauseLabel;

        ModeBadgeText = _appState.IsTutorialSession
            ? L.Get("GameTutorialBadge")
            : _appState.ActiveGuidedWorkout is { } workout
                ? L.Format("GameGuidedBadgeFormat", workout.CurrentBlockNumber, workout.TotalBlocks, config.Mode.ToDisplayName().ToUpperInvariant(), config.NLevel)
                : $"{config.Mode.ToDisplayName().ToUpperInvariant()} · {config.NLevel}-BACK";

        TrialCounterText = $"00 / {config.TotalTrials:D2}";
        SessionProgress = 0;
        AudioCueText = string.Empty;
        StatusBannerText = L.Format("GameMemorizeInitialFormat", config.NLevel);

        ShowPositionButton = (config.ActiveModalities & StimulusModality.Position) != 0;
        ShowAudioButton = (config.ActiveModalities & StimulusModality.Audio) != 0;
        ShowColorButton = (config.ActiveModalities & StimulusModality.Color) != 0;
        ShowShapeButton = (config.ActiveModalities & StimulusModality.Shape) != 0;
        ShowArithmeticButton = (config.ActiveModalities & StimulusModality.Arithmetic) != 0;

        PositionButtonText = $"[{prefs.PositionKey}] {StimulusModality.Position.ToShortName()}";
        AudioButtonText = $"[{prefs.AudioKey}] {StimulusModality.Audio.ToShortName()}";
        ColorButtonText = $"[{prefs.ColorKey}] {StimulusModality.Color.ToShortName()}";
        ShapeButtonText = $"[{prefs.ShapeKey}] {StimulusModality.Shape.ToShortName()}";
        ArithmeticButtonText = $"[{prefs.ArithmeticKey}] {StimulusModality.Arithmetic.ToShortName()}";
        ResetButtonBorders();

        _showVisualAudioGlyph = prefs.VisualAudioOverlay || prefs.MuteAudioStimuli || _appState.IsTutorialSession;
        _activeAudioLabel = null;
        _audioPulseIntensity = 0;
        _feedbackBorderIntensity = 0;
        _feedbackBorderHex = "#00000000";

        if (!prefs.MuteAudioStimuli || prefs.SoundEffectsEnabled)
        {
            await _audio.PreloadPackAsync(prefs.AudioPack);
        }

        _devicePlatform.SetKeepScreenOn(true);

        _controller = new SessionController(config);
        _controller.CountdownTick += OnCountdownTick;
        _controller.TrialStarted += OnTrialStarted;
        _controller.StimulusHidden += OnStimulusHidden;
        _controller.ResponseSubmitted += OnResponseSubmitted;
        _controller.SessionCompleted += OnSessionCompleted;

        _keyboard.KeyPressed += OnHardwareKeyPressed;

        _controller.Start();
        PublishBoardSnapshot();

        _frameWatch.Restart();
        _frameLoop = _dispatcher.CreateFrameLoop(TimeSpan.FromMilliseconds(16), OnFrameTick);
        _frameLoop.Start();
    }

    public void Cleanup()
    {
        _isActive = false;
        _keyboard.KeyPressed -= OnHardwareKeyPressed;

        if (_frameLoop is not null)
        {
            _frameLoop.Stop();
            _frameLoop.Dispose();
            _frameLoop = null;
        }

        if (_controller is not null)
        {
            _controller.CountdownTick -= OnCountdownTick;
            _controller.TrialStarted -= OnTrialStarted;
            _controller.StimulusHidden -= OnStimulusHidden;
            _controller.ResponseSubmitted -= OnResponseSubmitted;
            _controller.SessionCompleted -= OnSessionCompleted;
            if (_controller.State is not SessionState.Completed and not SessionState.Aborted)
            {
                _controller.Abort();
            }
            _controller = null;
        }

        _devicePlatform.SetKeepScreenOn(false);
    }

    /// <summary>
    /// Avanza la simulación un delta exacto (usado tanto por el loop de 60 FPS como por pruebas unitarias deterministas).
    /// </summary>
    public void AdvanceFrame(TimeSpan delta)
    {
        if (_controller is null || !_isActive)
            return;

        _controller.Tick(delta);

        double decay = delta.TotalSeconds * 3.4;
        if (_audioPulseIntensity > 0)
            _audioPulseIntensity = Math.Max(0, _audioPulseIntensity - decay);
        if (_feedbackBorderIntensity > 0)
            _feedbackBorderIntensity = Math.Max(0, _feedbackBorderIntensity - decay);

        PublishBoardSnapshot();
    }

    private void OnFrameTick()
    {
        if (_isTicking)
            return;

        _isTicking = true;
        try
        {
            var delta = _frameWatch.Elapsed;
            _frameWatch.Restart();
            if (delta > TimeSpan.FromMilliseconds(100))
                delta = TimeSpan.FromMilliseconds(100);

            AdvanceFrame(delta);
        }
        finally
        {
            _isTicking = false;
        }
    }

    private void PublishBoardSnapshot()
    {
        if (_controller is null)
            return;

        var trial = _controller.CurrentTrial;
        var snapshot = new BoardVisualSnapshot(
            IsDarkTheme: _devicePlatform.IsDarkTheme,
            Grid4x4: _controller.Config.Grid4x4,
            PositionModalityActive: ShowPositionButton,
            ShowVisualAudioGlyph: _showVisualAudioGlyph,
            State: _controller.State,
            CountdownSeconds: _controller.CountdownSecondsRemaining,
            IsStimulusVisible: _controller.IsStimulusVisible,
            StimulusProgress: _controller.StimulusProgress,
            ActivePosition: trial?.Position,
            ActiveColorIndex: trial?.Color,
            ActiveShapeIndex: trial?.Shape,
            ActiveAudioLabel: _activeAudioLabel,
            ActiveArithmeticExpression: trial?.ArithmeticExpression,
            AudioPulseIntensity: _audioPulseIntensity,
            FeedbackBorderIntensity: _feedbackBorderIntensity,
            FeedbackBorderHex: _feedbackBorderHex);

        CurrentBoardSnapshot = snapshot;
        BoardSnapshotUpdated?.Invoke(snapshot);
    }

    private void OnCountdownTick(int secondsLeft)
    {
        if (ActivePrefs.SoundEffectsEnabled)
        {
            _ = _audio.PlaySfxAsync(SfxKind.CountdownTick, ActivePrefs.AudioVolume * 0.65);
        }
    }

    private void OnTrialStarted(TrialStimulus trial)
    {
        if (_controller is null)
            return;

        int displayNum = trial.TrialIndex + 1;
        TrialCounterText = $"{displayNum:D2} / {_controller.TotalTrials:D2}";
        SessionProgress = (double)displayNum / _controller.TotalTrials;
        ResetButtonBorders();

        if (trial.TrialIndex < _controller.Config.NLevel)
        {
            int left = _controller.Config.NLevel - trial.TrialIndex;
            StatusBannerText = left == 1
                ? L.Get("GameLastWarmup")
                : L.Format("GameMemorizeStepFormat", displayNum, _controller.Config.NLevel);
        }
        else if (_appState.IsTutorialSession)
        {
            StatusBannerText = trial.ExpectedMatches != StimulusModality.None
                ? L.Get("GameTutorialMatchHint")
                : L.Get("GameTutorialCheckHint");
        }
        else
        {
            StatusBannerText = L.Format("GameCompareFormat", _controller.Config.NLevel);
        }

        if (trial.Audio.HasValue)
        {
            string label = AudioStimulusCatalog.GetDisplayLabel(ActivePrefs.AudioPack, trial.Audio.Value);
            _audioPulseIntensity = 1.0;
            _activeAudioLabel = label;

            bool showCue = ActivePrefs.VisualAudioOverlay || ActivePrefs.MuteAudioStimuli || _appState.IsTutorialSession;
            AudioCueText = ActivePrefs.MuteAudioStimuli
                ? $"👁 {label}"
                : showCue
                    ? $"🔊 {label}"
                    : "🔊";

            if (!ActivePrefs.MuteAudioStimuli)
            {
                _ = _audio.PlayStimulusAsync(ActivePrefs.AudioPack, trial.Audio.Value, ActivePrefs.AudioVolume);
            }
        }
        else
        {
            _activeAudioLabel = null;
            AudioCueText = string.Empty;
        }
    }

    private void OnStimulusHidden(int trialIndex)
    {
        if (!_appState.IsTutorialSession)
        {
            AudioCueText = string.Empty;
        }
    }

    private void OnResponseSubmitted(ResponseFeedbackEventArgs args)
    {
        if (_controller is null)
            return;

        _devicePlatform.PerformHapticClick(ActivePrefs.HapticsEnabled);

        if (!_controller.Config.RealtimeFeedback)
        {
            SetModalityBorderHex(args.Modality, "#94A3B8");
            return;
        }

        bool isHit = args.Judgment == ResponseJudgment.Hit;
        string feedbackHex = isHit ? "#10B981" : "#F43F5E";

        SetModalityBorderHex(args.Modality, feedbackHex);
        _feedbackBorderHex = feedbackHex;
        _feedbackBorderIntensity = 1.0;

        if (ActivePrefs.SoundEffectsEnabled)
        {
            _ = _audio.PlaySfxAsync(isHit ? SfxKind.Hit : SfxKind.FalseAlarm, ActivePrefs.AudioVolume * 0.55);
        }
    }

    private async void OnSessionCompleted(SessionResult result)
    {
        if (_isCompleting)
            return;
        _isCompleting = true;

        _frameLoop?.Stop();

        if (ActivePrefs.SoundEffectsEnabled)
        {
            var sfx = result.AdaptiveDecision.Outcome == AdaptiveOutcome.LevelUp
                ? SfxKind.LevelUp
                : SfxKind.SessionComplete;
            _ = _audio.PlaySfxAsync(sfx, ActivePrefs.AudioVolume * 0.75);
        }

        _appState.SelectedHistoryDetail = null;
        _appState.LastSessionResult = result;
        _appState.LastSavedOutcome = null;

        if (!_appState.IsTutorialSession && _appState.ActiveProfile is not null)
        {
            _appState.LastSavedOutcome = await _repository.SaveCompletedSessionAsync(_appState.ActiveProfile.Id, result);
            _appState.ActiveGuidedWorkout?.RecordBlockResult(result);
            _appState.NotifyDataUpdated();
        }

        Cleanup();
        await _dispatcher.InvokeOnMainThreadAsync(async () =>
        {
            await _navigation.GoToAsync("../summary");
        });
    }

    private void OnHardwareKeyPressed(string key)
    {
        _dispatcher.BeginInvokeOnMainThread(() =>
        {
            if (!_isActive || _controller is null)
                return;

            var prefs = ActivePrefs;
            if (string.Equals(key, "Space", StringComparison.OrdinalIgnoreCase))
            {
                TogglePause();
                return;
            }
            if (string.Equals(key, "Escape", StringComparison.OrdinalIgnoreCase))
            {
                _ = AbortAsync();
                return;
            }
            if (string.Equals(key, prefs.PositionKey, StringComparison.OrdinalIgnoreCase))
                SubmitModality(StimulusModality.Position);
            else if (string.Equals(key, prefs.AudioKey, StringComparison.OrdinalIgnoreCase))
                SubmitModality(StimulusModality.Audio);
            else if (string.Equals(key, prefs.ColorKey, StringComparison.OrdinalIgnoreCase))
                SubmitModality(StimulusModality.Color);
            else if (string.Equals(key, prefs.ShapeKey, StringComparison.OrdinalIgnoreCase))
                SubmitModality(StimulusModality.Shape);
            else if (string.Equals(key, prefs.ArithmeticKey, StringComparison.OrdinalIgnoreCase))
                SubmitModality(StimulusModality.Arithmetic);
        });
    }

    [RelayCommand] private void PressPosition() => SubmitModality(StimulusModality.Position);
    [RelayCommand] private void PressAudio() => SubmitModality(StimulusModality.Audio);
    [RelayCommand] private void PressColor() => SubmitModality(StimulusModality.Color);
    [RelayCommand] private void PressShape() => SubmitModality(StimulusModality.Shape);
    [RelayCommand] private void PressArithmetic() => SubmitModality(StimulusModality.Arithmetic);

    [RelayCommand]
    private void TogglePause()
    {
        if (_controller is null)
            return;

        if (_controller.State == SessionState.Paused)
        {
            _controller.Resume();
            _frameWatch.Restart();
            IsPaused = false;
            PauseButtonText = L.PauseLabel;
        }
        else if (_controller.State is SessionState.Countdown or SessionState.StimulusOn or SessionState.InterStimulusWait)
        {
            _controller.Pause();
            IsPaused = true;
            PauseButtonText = L.ResumeLabel;
        }

        PublishBoardSnapshot();
    }

    [RelayCommand]
    private async Task AbortAsync()
    {
        _appState.ActiveGuidedWorkout = null;
        Cleanup();
        await _navigation.GoToAsync("..");
    }

    private void SubmitModality(StimulusModality modality)
    {
        RequestButtonPulse?.Invoke(modality);
        _controller?.SubmitResponse(modality);
    }

    private void ResetButtonBorders()
    {
        PositionBorderHex = "#38BDF8";
        AudioBorderHex = "#818CF8";
        ColorBorderHex = "#F59E0B";
        ShapeBorderHex = "#10B981";
        ArithmeticBorderHex = "#F59E0B";
    }

    private void SetModalityBorderHex(StimulusModality modality, string hex)
    {
        switch (modality)
        {
            case StimulusModality.Position: PositionBorderHex = hex; break;
            case StimulusModality.Audio: AudioBorderHex = hex; break;
            case StimulusModality.Color: ColorBorderHex = hex; break;
            case StimulusModality.Shape: ShapeBorderHex = hex; break;
            case StimulusModality.Arithmetic: ArithmeticBorderHex = hex; break;
        }
    }
}
