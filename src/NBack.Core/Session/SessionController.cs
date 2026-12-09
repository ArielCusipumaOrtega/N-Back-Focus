using NBack.Core.Engine;
using NBack.Core.Models;

namespace NBack.Core.Session;

public sealed record ResponseFeedbackEventArgs(
    int TrialIndex,
    StimulusModality Modality,
    ResponseJudgment Judgment,
    int ReactionTimeMs,
    bool IsLure);

/// <summary>
/// Máquina de estados determinista de una partida N-Back.
/// Avanza mediante Tick(TimeSpan) para garantizar cero deriva temporal en pausa/reanudación
/// y pruebas unitarias instantáneas sin dependencia de temporizadores del SO.
/// </summary>
public sealed class SessionController
{
    private readonly SequenceGenerator _sequenceGenerator;
    private readonly ScoringEngine _scoringEngine;
    private readonly AdaptiveDifficultyEngine _adaptiveEngine;
    private readonly IGameClock _clock;

    private GeneratedSequence? _sequence;
    private Guid _sessionId;
    private DateTimeOffset _startedAtUtc;
    private SessionState _state = SessionState.Idle;
    private SessionState _stateBeforePause = SessionState.Idle;

    private int _currentTrialIndex = -1;
    private double _phaseElapsedMs;
    private double _trialElapsedMs;
    private int _countdownSecondsRemaining;

    private StimulusModality _currentResponses;
    private readonly Dictionary<StimulusModality, int> _currentReactionTimes = [];
    private readonly List<TrialOutcome> _completedTrials = [];
    private SessionResult? _finalResult;

    public SessionController(
        SessionConfig config,
        IGameClock? clock = null,
        SequenceGenerator? sequenceGenerator = null,
        ScoringEngine? scoringEngine = null,
        AdaptiveDifficultyEngine? adaptiveEngine = null)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.Validate();

        Config = config;
        _clock = clock ?? new SystemGameClock();
        _sequenceGenerator = sequenceGenerator ?? new SequenceGenerator();
        _scoringEngine = scoringEngine ?? new ScoringEngine();
        _adaptiveEngine = adaptiveEngine ?? new AdaptiveDifficultyEngine();
    }

    public SessionConfig Config { get; }
    public SessionState State => _state;
    public int CurrentTrialIndex => _currentTrialIndex;
    public int TotalTrials => Config.TotalTrials;
    public int CountdownSecondsRemaining => _countdownSecondsRemaining;
    public bool IsStimulusVisible => _state == SessionState.StimulusOn;
    public bool IsAcceptingResponses =>
        (_state == SessionState.StimulusOn || _state == SessionState.InterStimulusWait)
        && _currentTrialIndex >= Config.NLevel;

    public TrialStimulus? CurrentTrial =>
        _sequence is not null && _currentTrialIndex >= 0 && _currentTrialIndex < _sequence.Trials.Count
            ? _sequence.Trials[_currentTrialIndex]
            : null;

    public StimulusModality CurrentTrialResponses => _currentResponses;
    public IReadOnlyList<TrialOutcome> CompletedTrials => _completedTrials;
    public SessionResult? FinalResult => _finalResult;

    /// <summary>Progreso normalizado [0..1] durante la exposición del estímulo para animaciones suaves.</summary>
    public double StimulusProgress => _state == SessionState.StimulusOn
        ? Math.Clamp(_phaseElapsedMs / Config.StimulusDurationMs, 0.0, 1.0)
        : 0.0;

    /// <summary>Progreso normalizado [0..1] dentro de la ventana completa del ensayo actual.</summary>
    public double TrialProgress => (_state == SessionState.StimulusOn || _state == SessionState.InterStimulusWait)
        ? Math.Clamp(_trialElapsedMs / Config.TrialWindowMs, 0.0, 1.0)
        : 0.0;

    public event Action<SessionState>? StateChanged;
    public event Action<int>? CountdownTick;
    public event Action<TrialStimulus>? TrialStarted;
    public event Action<int>? StimulusHidden;
    public event Action<ResponseFeedbackEventArgs>? ResponseSubmitted;
    public event Action<TrialOutcome>? TrialCompleted;
    public event Action<SessionResult>? SessionCompleted;

    public void Start()
    {
        if (_state != SessionState.Idle)
            throw new InvalidOperationException($"No se puede iniciar la sesión en estado {_state}.");

        _sequence = _sequenceGenerator.Generate(Config);
        _sessionId = Guid.NewGuid();
        _startedAtUtc = _clock.UtcNow;
        _completedTrials.Clear();
        _finalResult = null;
        _currentTrialIndex = -1;
        _phaseElapsedMs = 0;
        _trialElapsedMs = 0;

        if (Config.CountdownSeconds > 0)
        {
            _countdownSecondsRemaining = Config.CountdownSeconds;
            TransitionTo(SessionState.Countdown);
            CountdownTick?.Invoke(_countdownSecondsRemaining);
        }
        else
        {
            BeginNextTrial();
        }
    }

    public void Tick(TimeSpan delta)
    {
        if (delta <= TimeSpan.Zero)
            return;

        if (_state is SessionState.Idle or SessionState.Paused or SessionState.Completed or SessionState.Aborted)
            return;

        double remainingDeltaMs = delta.TotalMilliseconds;

        // Procesar múltiples transiciones si delta cubre más de una fase (útil en tests y lag spikes)
        while (remainingDeltaMs > 0.0001 &&
               _state is SessionState.Countdown or SessionState.StimulusOn or SessionState.InterStimulusWait)
        {
            switch (_state)
            {
                case SessionState.Countdown:
                {
                    double msToNextSecond = 1000.0 - _phaseElapsedMs;
                    if (remainingDeltaMs < msToNextSecond)
                    {
                        _phaseElapsedMs += remainingDeltaMs;
                        remainingDeltaMs = 0;
                    }
                    else
                    {
                        remainingDeltaMs -= msToNextSecond;
                        _phaseElapsedMs = 0;
                        _countdownSecondsRemaining--;

                        if (_countdownSecondsRemaining > 0)
                        {
                            CountdownTick?.Invoke(_countdownSecondsRemaining);
                        }
                        else
                        {
                            BeginNextTrial();
                        }
                    }
                    break;
                }

                case SessionState.StimulusOn:
                {
                    double msRemaining = Config.StimulusDurationMs - _phaseElapsedMs;
                    if (remainingDeltaMs < msRemaining)
                    {
                        _phaseElapsedMs += remainingDeltaMs;
                        _trialElapsedMs += remainingDeltaMs;
                        remainingDeltaMs = 0;
                    }
                    else
                    {
                        remainingDeltaMs -= msRemaining;
                        _trialElapsedMs += msRemaining;
                        _phaseElapsedMs = 0;
                        TransitionTo(SessionState.InterStimulusWait);
                        StimulusHidden?.Invoke(_currentTrialIndex);
                    }
                    break;
                }

                case SessionState.InterStimulusWait:
                {
                    double msRemaining = Config.InterStimulusMs - _phaseElapsedMs;
                    if (remainingDeltaMs < msRemaining)
                    {
                        _phaseElapsedMs += remainingDeltaMs;
                        _trialElapsedMs += remainingDeltaMs;
                        remainingDeltaMs = 0;
                    }
                    else
                    {
                        remainingDeltaMs -= msRemaining;
                        _trialElapsedMs += msRemaining;
                        _phaseElapsedMs = 0;
                        FinalizeCurrentTrial();

                        if (_currentTrialIndex + 1 < _sequence!.Trials.Count)
                        {
                            BeginNextTrial();
                        }
                        else
                        {
                            CompleteSession();
                        }
                    }
                    break;
                }
            }
        }
    }

    public ResponseFeedbackEventArgs? SubmitResponse(StimulusModality modality)
    {
        if (!IsAcceptingResponses)
            return null;

        if ((Config.ActiveModalities & modality) != modality || modality == StimulusModality.None)
            return null;

        // Evitar doble pulsación para la misma modalidad en el mismo ensayo
        if ((_currentResponses & modality) == modality)
            return null;

        var trial = CurrentTrial!;
        _currentResponses |= modality;
        int reactionMs = Math.Max(1, (int)Math.Round(_trialElapsedMs));
        _currentReactionTimes[modality] = reactionMs;

        bool isTarget = trial.IsMatch(modality);
        var judgment = _scoringEngine.EvaluateSingleResponse(isTarget, userResponded: true);
        var args = new ResponseFeedbackEventArgs(
            TrialIndex: trial.TrialIndex,
            Modality: modality,
            Judgment: judgment,
            ReactionTimeMs: reactionMs,
            IsLure: trial.IsLure(modality));

        ResponseSubmitted?.Invoke(args);
        return args;
    }

    public void Pause()
    {
        if (_state is SessionState.Countdown or SessionState.StimulusOn or SessionState.InterStimulusWait)
        {
            _stateBeforePause = _state;
            TransitionTo(SessionState.Paused);
        }
    }

    public void Resume()
    {
        if (_state == SessionState.Paused)
        {
            TransitionTo(_stateBeforePause);
        }
    }

    public void Abort()
    {
        if (_state is not SessionState.Completed and not SessionState.Aborted)
        {
            TransitionTo(SessionState.Aborted);
        }
    }

    private void BeginNextTrial()
    {
        _currentTrialIndex++;
        _phaseElapsedMs = 0;
        _trialElapsedMs = 0;
        _currentResponses = StimulusModality.None;
        _currentReactionTimes.Clear();

        TransitionTo(SessionState.StimulusOn);
        TrialStarted?.Invoke(_sequence!.Trials[_currentTrialIndex]);
    }

    private void FinalizeCurrentTrial()
    {
        var trial = _sequence!.Trials[_currentTrialIndex];
        var judgments = new Dictionary<StimulusModality, ResponseJudgment>();

        foreach (var modality in Config.ActiveModalities.EnumerateActive())
        {
            bool isTarget = trial.IsMatch(modality);
            bool userResponded = (_currentResponses & modality) == modality;
            judgments[modality] = _scoringEngine.EvaluateSingleResponse(isTarget, userResponded);
        }

        var outcome = new TrialOutcome(
            TrialIndex: trial.TrialIndex,
            Stimulus: trial,
            UserResponses: _currentResponses,
            ReactionTimesMs: new Dictionary<StimulusModality, int>(_currentReactionTimes),
            Judgments: judgments);

        _completedTrials.Add(outcome);
        TrialCompleted?.Invoke(outcome);
    }

    private void CompleteSession()
    {
        _finalResult = _scoringEngine.BuildSessionResult(
            sessionId: _sessionId,
            startedAtUtc: _startedAtUtc,
            completedAtUtc: _clock.UtcNow,
            config: Config,
            seedUsed: _sequence!.SeedUsed,
            trials: _completedTrials.AsReadOnly(),
            adaptiveEngine: _adaptiveEngine);

        TransitionTo(SessionState.Completed);
        SessionCompleted?.Invoke(_finalResult);
    }

    private void TransitionTo(SessionState next)
    {
        if (_state == next)
            return;

        _state = next;
        StateChanged?.Invoke(next);
    }
}
