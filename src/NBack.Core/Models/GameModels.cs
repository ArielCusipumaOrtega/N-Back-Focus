using NBack.Core.Localization;

namespace NBack.Core.Models;

[Flags]
public enum StimulusModality
{
    None = 0,
    Position = 1 << 0,
    Audio = 1 << 1,
    Color = 1 << 2,
    Shape = 1 << 3,
    Arithmetic = 1 << 4
}

public enum GameModePreset
{
    SinglePosition = 0,
    SingleAudio = 1,
    Dual = 2,
    Triple = 3,
    Quad = 4,
    DualArithmetic = 5
}

public enum AudioPackKind
{
    LettersEs = 0,
    LettersEn = 1,
    Numbers = 2,
    MusicalTones = 3
}

public enum ResponseJudgment
{
    Hit = 0,
    Miss = 1,
    FalseAlarm = 2,
    CorrectRejection = 3
}

public enum AdaptiveOutcome
{
    LevelDown = -1,
    Maintain = 0,
    LevelUp = 1
}

public enum SessionState
{
    Idle = 0,
    Countdown = 1,
    StimulusOn = 2,
    InterStimulusWait = 3,
    Paused = 4,
    Completed = 5,
    Aborted = 6
}

public static class ModalityExtensions
{
    public static readonly StimulusModality[] AllModalities =
    [
        StimulusModality.Position,
        StimulusModality.Audio,
        StimulusModality.Color,
        StimulusModality.Shape,
        StimulusModality.Arithmetic
    ];

    public static IEnumerable<StimulusModality> EnumerateActive(this StimulusModality mask)
    {
        foreach (var modality in AllModalities)
        {
            if ((mask & modality) == modality)
            {
                yield return modality;
            }
        }
    }

    public static int CountActive(this StimulusModality mask)
    {
        int count = 0;
        foreach (var modality in AllModalities)
        {
            if ((mask & modality) == modality)
            {
                count++;
            }
        }
        return count;
    }

    public static StimulusModality ToModalities(this GameModePreset preset) => preset switch
    {
        GameModePreset.SinglePosition => StimulusModality.Position,
        GameModePreset.SingleAudio => StimulusModality.Audio,
        GameModePreset.Dual => StimulusModality.Position | StimulusModality.Audio,
        GameModePreset.Triple => StimulusModality.Position | StimulusModality.Audio | StimulusModality.Color,
        GameModePreset.Quad => StimulusModality.Position | StimulusModality.Audio | StimulusModality.Color | StimulusModality.Shape,
        GameModePreset.DualArithmetic => StimulusModality.Position | StimulusModality.Audio | StimulusModality.Arithmetic,
        _ => StimulusModality.Position | StimulusModality.Audio
    };

    public static string ToDisplayName(this GameModePreset preset) => preset switch
    {
        GameModePreset.SinglePosition => LocalizedStrings.Current.Get("ModeSinglePosition"),
        GameModePreset.SingleAudio => LocalizedStrings.Current.Get("ModeSingleAudio"),
        GameModePreset.Dual => LocalizedStrings.Current.Get("ModeDual"),
        GameModePreset.Triple => LocalizedStrings.Current.Get("ModeTriple"),
        GameModePreset.Quad => LocalizedStrings.Current.Get("ModeQuad"),
        GameModePreset.DualArithmetic => LocalizedStrings.Current.Get("ModeDualArithmetic"),
        _ => LocalizedStrings.Current.Get("ModeDual")
    };

    public static string ToShortName(this StimulusModality modality) => modality switch
    {
        StimulusModality.Position => LocalizedStrings.Current.Get("ModalityPosition"),
        StimulusModality.Audio => LocalizedStrings.Current.Get("ModalityAudio"),
        StimulusModality.Color => LocalizedStrings.Current.Get("ModalityColor"),
        StimulusModality.Shape => LocalizedStrings.Current.Get("ModalityShape"),
        StimulusModality.Arithmetic => LocalizedStrings.Current.Get("ModalityArithmetic"),
        _ => LocalizedStrings.Current.Get("ModalityNone")
    };
}

public sealed record SessionConfig(
    GameModePreset Mode,
    StimulusModality ActiveModalities,
    int NLevel,
    int BaseTrials = 20,
    int StimulusDurationMs = 500,
    int InterStimulusMs = 2500,
    double TargetMatchRate = 0.30,
    double LureRate = 0.0,
    bool Grid4x4 = false,
    bool AdaptiveEnabled = true,
    bool RealtimeFeedback = true,
    double LevelUpThreshold = 0.80,
    double LevelDownThreshold = 0.50,
    int CountdownSeconds = 3,
    int? Seed = null,
    bool AdaptiveSpeedEnabled = false,
    int MinInterStimulusMs = 1200,
    int MaxInterStimulusMs = 3500,
    int SpeedStepMs = 200)
{
    public int TotalTrials => BaseTrials + NLevel;
    public int TrialWindowMs => StimulusDurationMs + InterStimulusMs;
    public int PositionAlphabetSize => Grid4x4 ? 16 : 8;

    public int GetAlphabetSize(StimulusModality modality) => modality switch
    {
        StimulusModality.Position => PositionAlphabetSize,
        StimulusModality.Audio => 8,
        StimulusModality.Color => 8,
        StimulusModality.Shape => 8,
        StimulusModality.Arithmetic => 8,
        _ => 8
    };

    public void Validate()
    {
        if (ActiveModalities == StimulusModality.None)
            throw new ArgumentException("Debe haber al menos una modalidad activa.", nameof(ActiveModalities));
        if (NLevel < 1 || NLevel > 20)
            throw new ArgumentOutOfRangeException(nameof(NLevel), "NLevel debe estar entre 1 y 20.");
        if (BaseTrials < 5 || BaseTrials > 100)
            throw new ArgumentOutOfRangeException(nameof(BaseTrials), "BaseTrials debe estar entre 5 y 100.");
        if (StimulusDurationMs < 150 || StimulusDurationMs > 3000)
            throw new ArgumentOutOfRangeException(nameof(StimulusDurationMs), "StimulusDurationMs fuera de rango.");
        if (InterStimulusMs < 500 || InterStimulusMs > 6000)
            throw new ArgumentOutOfRangeException(nameof(InterStimulusMs), "InterStimulusMs fuera de rango.");
        if (TargetMatchRate < 0.10 || TargetMatchRate > 0.60)
            throw new ArgumentOutOfRangeException(nameof(TargetMatchRate), "TargetMatchRate debe estar entre 0.10 y 0.60.");
        if (LureRate < 0.0 || LureRate > 0.40)
            throw new ArgumentOutOfRangeException(nameof(LureRate), "LureRate debe estar entre 0.0 y 0.40.");
        if (CountdownSeconds < 0 || CountdownSeconds > 5)
            throw new ArgumentOutOfRangeException(nameof(CountdownSeconds), "CountdownSeconds debe estar entre 0 y 5.");
    }

    public static SessionConfig CreateDefault(GameModePreset mode, int nLevel = 2, int? seed = null) =>
        new(mode, mode.ToModalities(), Math.Clamp(nLevel, 1, 20), Seed: seed);

    public static SessionConfig CreateInterference(GameModePreset mode, int nLevel = 2, int? seed = null) =>
        new(mode, mode.ToModalities(), Math.Clamp(nLevel, 1, 20), LureRate: 0.15, Seed: seed);

    public static SessionConfig CreateSpeed(GameModePreset mode, int nLevel = 2, int? seed = null) =>
        new(mode, mode.ToModalities(), Math.Clamp(nLevel, 1, 20), StimulusDurationMs: 420, InterStimulusMs: 1800, Seed: seed, AdaptiveSpeedEnabled: true);

    public static SessionConfig CreateTutorial(int? seed = null) =>
        new(
            Mode: GameModePreset.Dual,
            ActiveModalities: StimulusModality.Position | StimulusModality.Audio,
            NLevel: 1,
            BaseTrials: 10,
            StimulusDurationMs: 650,
            InterStimulusMs: 2600,
            TargetMatchRate: 0.35,
            LureRate: 0.0,
            AdaptiveEnabled: false,
            RealtimeFeedback: true,
            CountdownSeconds: 3,
            Seed: seed);
}

public sealed record TrialStimulus(
    int TrialIndex,
    int? Position,
    int? Audio,
    int? Color,
    int? Shape,
    StimulusModality ExpectedMatches,
    StimulusModality LureModalities,
    int? ArithmeticValue = null,
    string? ArithmeticExpression = null)
{
    public int? GetValue(StimulusModality modality) => modality switch
    {
        StimulusModality.Position => Position,
        StimulusModality.Audio => Audio,
        StimulusModality.Color => Color,
        StimulusModality.Shape => Shape,
        StimulusModality.Arithmetic => ArithmeticValue,
        _ => null
    };

    public bool IsMatch(StimulusModality modality) => (ExpectedMatches & modality) == modality;
    public bool IsLure(StimulusModality modality) => (LureModalities & modality) == modality;
}

public sealed record TrialOutcome(
    int TrialIndex,
    TrialStimulus Stimulus,
    StimulusModality UserResponses,
    IReadOnlyDictionary<StimulusModality, int> ReactionTimesMs,
    IReadOnlyDictionary<StimulusModality, ResponseJudgment> Judgments)
{
    public int? GetReactionTimeMs(StimulusModality modality) =>
        ReactionTimesMs.TryGetValue(modality, out var rt) ? rt : null;
}

public sealed record ModalityScore(
    StimulusModality Modality,
    int Hits,
    int Misses,
    int FalseAlarms,
    int CorrectRejections,
    double JaeggiAccuracy,
    double StandardAccuracy,
    double HitRate,
    double FalseAlarmRate,
    double DPrime,
    double ResponseBiasC,
    double? AvgReactionTimeMs,
    double? MedianReactionTimeMs,
    double? P90ReactionTimeMs)
{
    public int TotalTargets => Hits + Misses;
    public int TotalNonTargets => FalseAlarms + CorrectRejections;
    public int TotalEvaluated => Hits + Misses + FalseAlarms + CorrectRejections;
}

public sealed record AdaptiveDecision(
    int PreviousN,
    int NextN,
    AdaptiveOutcome Outcome,
    string Reason,
    int PreviousIsiMs = 2500,
    int NextIsiMs = 2500)
{
    public int Delta => NextN - PreviousN;
    public int IsiDeltaMs => NextIsiMs - PreviousIsiMs;
}

public sealed record LureResistanceSummary(
    int TotalLuresPresented,
    int LuresResisted,
    int LureFalseAlarms)
{
    public bool HasLures => TotalLuresPresented > 0;
    public double? ResistanceRate => TotalLuresPresented > 0
        ? (double)LuresResisted / TotalLuresPresented
        : null;

    public static readonly LureResistanceSummary Empty = new(0, 0, 0);
}

public sealed record SessionResult(
    Guid SessionId,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset CompletedAtUtc,
    SessionConfig Config,
    int SeedUsed,
    IReadOnlyList<ModalityScore> ModalityScores,
    IReadOnlyList<TrialOutcome> Trials,
    double CombinedAccuracy,
    double CombinedDPrime,
    double? AvgReactionTimeMs,
    AdaptiveDecision AdaptiveDecision,
    LureResistanceSummary? LureResistance = null)
{
    public int DurationSeconds => Math.Max(1, (int)Math.Round((CompletedAtUtc - StartedAtUtc).TotalSeconds));
}

public sealed record UserPreferences
{
    public AudioPackKind AudioPack { get; init; } = AudioPackKind.LettersEs;
    public double AudioVolume { get; init; } = 0.85;
    public bool SoundEffectsEnabled { get; init; } = true;
    public bool VisualAudioOverlay { get; init; } = false;
    public bool MuteAudioStimuli { get; init; } = false;
    public bool HapticsEnabled { get; init; } = true;
    public string ThemeMode { get; init; } = "Dark"; // Dark, Light, System
    public string Language { get; init; } = "es"; // es, en, system
    public int BaseTrials { get; init; } = 20;
    public int StimulusDurationMs { get; init; } = 500;
    public int InterStimulusMs { get; init; } = 2500;
    public double TargetMatchRate { get; init; } = 0.30;
    public double LureRate { get; init; } = 0.0;
    public bool Grid4x4 { get; init; } = false;
    public bool AdaptiveEnabled { get; init; } = true;
    public bool AdaptiveSpeedEnabled { get; init; } = false;
    public bool RealtimeFeedback { get; init; } = true;
    public double LevelUpThreshold { get; init; } = 0.80;
    public double LevelDownThreshold { get; init; } = 0.50;
    public string PositionKey { get; init; } = "A";
    public string ColorKey { get; init; } = "S";
    public string ShapeKey { get; init; } = "K";
    public string AudioKey { get; init; } = "L";
    public string ArithmeticKey { get; init; } = "M";
}

public sealed record UserProfile(
    Guid Id,
    string DisplayName,
    string AvatarColor,
    int DailyGoalBlocks,
    UserPreferences Preferences,
    DateTimeOffset CreatedAtUtc);

public sealed record ProfileModeState(
    Guid ProfileId,
    GameModePreset Mode,
    int CurrentNLevel,
    int BestNLevel,
    DateTimeOffset UpdatedAtUtc);

public sealed record AchievementDefinition(
    string Key,
    string Title,
    string Description,
    string IconGlyph);

public sealed record UnlockedAchievement(
    string Key,
    DateTimeOffset UnlockedAtUtc);
