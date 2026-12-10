using NBack.Core.Models;
using NBack.Core.Session;
using NBack.Data.Database;
using NBack.Data.Export;
using NBack.Data.Repositories;

namespace NBack.Tests;

public sealed class SqliteRepositoryAndExportTests
{
    [Fact]
    public async Task SaveCompletedSession_PersistsFullGraphUpdatesModeStateAndUnlocksAchievements()
    {
        await using var db = SqliteDatabase.CreateInMemory();
        await db.InitializeAsync();

        var repo = new SqliteNBackRepository(db);
        var profile = await repo.EnsureDefaultProfileAsync();
        Assert.Equal("Jugador Principal", profile.DisplayName);

        var sessionResult = RunSyntheticPerfectSession(GameModePreset.Dual, nLevel: 2, seed: 55);
        var saved = await repo.SaveCompletedSessionAsync(profile.Id, sessionResult);

        Assert.Equal(sessionResult.SessionId, saved.SessionId);
        Assert.Equal(3, saved.UpdatedModeState.CurrentNLevel);
        Assert.Equal(3, saved.UpdatedModeState.BestNLevel);
        Assert.Contains("first_session", saved.NewlyUnlockedAchievementKeys);
        Assert.Contains("precision_90", saved.NewlyUnlockedAchievementKeys);
        Assert.Contains("precision_100", saved.NewlyUnlockedAchievementKeys);
        Assert.Equal(1, saved.UpdatedStreak.CurrentStreakDays);

        var detail = await repo.GetSessionDetailAsync(sessionResult.SessionId);
        Assert.NotNull(detail);
        Assert.Equal(sessionResult.Config.TotalTrials, detail.Trials.Count);
        Assert.Equal(2, detail.ModalityScores.Count);
        Assert.Equal(1.0, detail.Summary.CombinedAccuracy, precision: 4);

        var dashboard = await repo.GetDashboardStatsAsync(profile.Id, GameModePreset.Dual);
        Assert.Equal(1, dashboard.TotalSessions);
        Assert.Equal(2, dashboard.PeakNLevel);
        Assert.Equal(90, dashboard.Heatmap90Days.Count);
        Assert.True(dashboard.UnlockedAchievements.Count >= 3);
    }

    [Fact]
    public async Task ExportCsvAndJsonBackup_RoundTripsCleanlyAndIsIdempotent()
    {
        await using var sourceDb = SqliteDatabase.CreateInMemory();
        await sourceDb.InitializeAsync();
        var sourceRepo = new SqliteNBackRepository(sourceDb);
        var sourceExport = new DataExportService(sourceRepo);

        var profile = await sourceRepo.CreateProfileAsync("Ana", "#818CF8", dailyGoalBlocks: 6);
        var result1 = RunSyntheticPerfectSession(GameModePreset.Dual, nLevel: 2, seed: 101);
        var result2 = RunSyntheticPerfectSession(GameModePreset.Triple, nLevel: 1, seed: 202);
        await sourceRepo.SaveCompletedSessionAsync(profile.Id, result1);
        await sourceRepo.SaveCompletedSessionAsync(profile.Id, result2);

        // Verificar CSV
        string sessionsCsv = await sourceExport.ExportSessionsCsvAsync(profile.Id);
        var sessionLines = sessionsCsv.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(3, sessionLines.Length); // header + 2 sesiones

        string trialsCsv = await sourceExport.ExportTrialsCsvAsync(profile.Id);
        var trialLines = trialsCsv.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(1 + result1.Trials.Count + result2.Trials.Count, trialLines.Length);

        // Verificar JSON Backup -> Restauración en BD nueva
        string json = await sourceExport.ExportProfileBackupJsonAsync(profile.Id);

        await using var targetDb = SqliteDatabase.CreateInMemory();
        await targetDb.InitializeAsync();
        var targetRepo = new SqliteNBackRepository(targetDb);
        var targetExport = new DataExportService(targetRepo);

        var firstImport = await targetExport.ImportProfileBackupJsonAsync(json);
        Assert.True(firstImport.ProfileCreated);
        Assert.Equal(2, firstImport.SessionsImported);
        Assert.Equal(0, firstImport.SessionsSkippedAsDuplicates);

        // Segunda importación idempotente (sin duplicar sesiones)
        var secondImport = await targetExport.ImportProfileBackupJsonAsync(json);
        Assert.False(secondImport.ProfileCreated);
        Assert.Equal(0, secondImport.SessionsImported);
        Assert.Equal(2, secondImport.SessionsSkippedAsDuplicates);

        var restoredProfile = await targetRepo.GetProfileByIdAsync(profile.Id);
        Assert.NotNull(restoredProfile);
        Assert.Equal("Ana", restoredProfile.DisplayName);
        Assert.Equal(6, restoredProfile.DailyGoalBlocks);
    }

    [Fact]
    public async Task DashboardStats_AggregatesOverallLureResistanceFromPersistedTrials()
    {
        await using var db = SqliteDatabase.CreateInMemory();
        await db.InitializeAsync();
        var repo = new SqliteNBackRepository(db);
        var profile = await repo.EnsureDefaultProfileAsync();

        var config = new SessionConfig(
            Mode: GameModePreset.Dual,
            ActiveModalities: StimulusModality.Position | StimulusModality.Audio,
            NLevel: 2,
            BaseTrials: 25,
            StimulusDurationMs: 500,
            InterStimulusMs: 1500,
            LureRate: 0.35,
            CountdownSeconds: 0,
            Seed: 777);

        var controller = new SessionController(config);
        controller.Start();
        for (int t = 0; t < config.TotalTrials; t++)
        {
            var trial = controller.CurrentTrial!;
            controller.Tick(TimeSpan.FromMilliseconds(250));
            if (t >= config.NLevel)
            {
                // Responder perfectamente a los objetivos e ignorar todos los lures
                foreach (var mod in config.ActiveModalities.EnumerateActive())
                {
                    if (trial.IsMatch(mod))
                        controller.SubmitResponse(mod);
                }
            }
            controller.Tick(TimeSpan.FromMilliseconds(250));
            controller.Tick(TimeSpan.FromMilliseconds(1500));
        }

        var result = controller.FinalResult!;
        Assert.NotNull(result.LureResistance);
        Assert.True(result.LureResistance!.HasLures);
        Assert.Equal(1.0, result.LureResistance.ResistanceRate!.Value, precision: 4);

        await repo.SaveCompletedSessionAsync(profile.Id, result);
        var stats = await repo.GetDashboardStatsAsync(profile.Id, GameModePreset.Dual);

        Assert.NotNull(stats.OverallLureResistance);
        Assert.Equal(result.LureResistance.TotalLuresPresented, stats.OverallLureResistance!.TotalLuresPresented);
        Assert.Equal(result.LureResistance.LuresResisted, stats.OverallLureResistance.LuresResisted);
        Assert.Equal(1.0, stats.OverallLureResistance.ResistanceRate!.Value, precision: 4);
    }

    private static SessionResult RunSyntheticPerfectSession(GameModePreset mode, int nLevel, int seed)
    {
        var config = new SessionConfig(
            Mode: mode,
            ActiveModalities: mode.ToModalities(),
            NLevel: nLevel,
            BaseTrials: 8,
            StimulusDurationMs: 500,
            InterStimulusMs: 1500,
            CountdownSeconds: 0,
            Seed: seed);

        var controller = new SessionController(config);
        controller.Start();

        for (int t = 0; t < config.TotalTrials; t++)
        {
            var trial = controller.CurrentTrial!;
            controller.Tick(TimeSpan.FromMilliseconds(250));

            if (t >= nLevel)
            {
                foreach (var mod in config.ActiveModalities.EnumerateActive())
                {
                    if (trial.IsMatch(mod))
                        controller.SubmitResponse(mod);
                }
            }

            controller.Tick(TimeSpan.FromMilliseconds(250));
            controller.Tick(TimeSpan.FromMilliseconds(1500));
        }

        return controller.FinalResult!;
    }
}
