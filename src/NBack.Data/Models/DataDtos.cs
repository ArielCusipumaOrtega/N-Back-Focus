using NBack.Core.Analytics;
using NBack.Core.Models;

namespace NBack.Data.Models;

public sealed record SessionSummaryRow(
    Guid Id,
    Guid ProfileId,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset CompletedAtUtc,
    int DurationSeconds,
    GameModePreset Mode,
    StimulusModality ActiveModalities,
    int NLevel,
    int NextNLevel,
    AdaptiveOutcome AdaptiveOutcome,
    string AdaptiveReason,
    int TrialCount,
    int StimulusMs,
    int IsiMs,
    double TargetMatchRate,
    double LureRate,
    bool Grid4x4,
    int Seed,
    double CombinedAccuracy,
    double CombinedDPrime,
    double? AvgReactionTimeMs);

public sealed record TrialRecordRow(
    int TrialIndex,
    int? PositionValue,
    int? AudioValue,
    int? ColorValue,
    int? ShapeValue,
    StimulusModality ExpectedMatches,
    StimulusModality LureModalities,
    StimulusModality UserResponses,
    int? PosReactionMs,
    int? AudioReactionMs,
    int? ColorReactionMs,
    int? ShapeReactionMs,
    int? ArithmeticValue = null,
    int? ArithmeticReactionMs = null);

public sealed record SessionDetailRecord(
    SessionSummaryRow Summary,
    IReadOnlyList<ModalityScore> ModalityScores,
    IReadOnlyList<TrialRecordRow> Trials);

public sealed record SavedSessionOutcome(
    Guid SessionId,
    IReadOnlyList<string> NewlyUnlockedAchievementKeys,
    StreakSummary UpdatedStreak,
    ProfileModeState UpdatedModeState);

public sealed record ProfileDashboardStats(
    int TotalSessions,
    int PeakNLevel,
    double AvgDPrimeLast7Days,
    double AvgAccuracyLast7Days,
    double? AvgReactionTimeMsLast7Days,
    StreakSummary Streak,
    IReadOnlyList<DailyActivityPoint> Heatmap90Days,
    IReadOnlyList<UnlockedAchievement> UnlockedAchievements,
    IReadOnlyList<SessionSummaryRow> RecentSessions,
    LureResistanceSummary? OverallLureResistance = null);

public sealed record ProfileBackupDocument(
    int SchemaVersion,
    DateTimeOffset ExportedAtUtc,
    UserProfile Profile,
    IReadOnlyList<ProfileModeState> ModeStates,
    IReadOnlyList<UnlockedAchievement> Achievements,
    IReadOnlyList<SessionDetailRecord> Sessions);

public sealed record ImportBackupSummary(
    Guid ProfileId,
    bool ProfileCreated,
    int SessionsImported,
    int SessionsSkippedAsDuplicates,
    int AchievementsImported);
