using NBack.Core.Analytics;
using NBack.Core.Models;

namespace NBack.Tests;

public sealed class StreakAndAchievementTests
{
    [Fact]
    public void StreakCalculator_ComputesCurrentLongestTodayAndHeatmap()
    {
        var today = new DateOnly(2026, 12, 12);
        var timestamps = new[]
        {
            // Racha antigua de 4 días (Nov 1-4)
            new DateTimeOffset(2026, 11, 1, 15, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 11, 2, 15, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 11, 3, 15, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 11, 4, 15, 0, 0, TimeSpan.Zero),
            // Racha actual de 3 días (Dic 10, 11, 12 — con 2 bloques hoy)
            new DateTimeOffset(2026, 12, 10, 14, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 12, 11, 14, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 12, 12, 10, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 12, 12, 18, 0, 0, TimeSpan.Zero)
        };

        var summary = StreakCalculator.Calculate(timestamps, TimeZoneInfo.Utc, today);
        Assert.Equal(3, summary.CurrentStreakDays);
        Assert.Equal(4, summary.LongestStreakDays);
        Assert.Equal(2, summary.BlocksCompletedToday);
        Assert.Equal(7, summary.TotalActiveDays);

        var heatmap = StreakCalculator.BuildHeatmap(timestamps, days: 90, TimeZoneInfo.Utc, today);
        Assert.Equal(90, heatmap.Count);
        Assert.Equal(today, heatmap[^1].Date);
        Assert.Equal(2, heatmap[^1].SessionCount);
    }

    [Fact]
    public void AchievementEvaluator_UnlocksMatchingMilestonesOnce()
    {
        var config = SessionConfig.CreateInterference(GameModePreset.Dual, nLevel: 3, seed: 1);
        var result = new SessionResult(
            Guid.NewGuid(),
            DateTimeOffset.UtcNow.AddMinutes(-2),
            DateTimeOffset.UtcNow,
            config,
            1,
            [],
            [],
            CombinedAccuracy: 0.92,
            CombinedDPrime: 2.8,
            AvgReactionTimeMs: 480,
            new AdaptiveDecision(3, 4, AdaptiveOutcome.LevelUp, "Up"));

        var ctx = new AchievementContext(TotalSessions: 1, CurrentStreakDays: 3, LongestStreakDays: 3, LatestSession: result);
        var unlocked = AchievementEvaluator.EvaluateNewlyUnlocked(ctx, new HashSet<string>());

        Assert.Contains("first_session", unlocked);
        Assert.Contains("precision_90", unlocked);
        Assert.Contains("dual_n3", unlocked);
        Assert.Contains("lure_slayer", unlocked);
        Assert.Contains("streak_3", unlocked);

        // Si ya estaban desbloqueados, no deben repetirse
        var secondPass = AchievementEvaluator.EvaluateNewlyUnlocked(ctx, unlocked.ToHashSet());
        Assert.Empty(secondPass);
    }
}
