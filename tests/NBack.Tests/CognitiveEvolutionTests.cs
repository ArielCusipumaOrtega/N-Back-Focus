using NBack.Core.Engine;
using NBack.Core.Models;
using NBack.Core.Session;
using NBack.Data.Database;
using NBack.Data.Export;
using NBack.Data.Repositories;

namespace NBack.Tests;

public sealed class CognitiveEvolutionTests
{
    [Fact]
    public void AdaptiveEngine_AutoSpeed_TightensOnMasteryAndRelaxesOnLowAccuracy()
    {
        var engine = new AdaptiveDifficultyEngine();
        var config = new SessionConfig(
            Mode: GameModePreset.Dual,
            ActiveModalities: StimulusModality.Position | StimulusModality.Audio,
            NLevel: 2,
            InterStimulusMs: 2000,
            AdaptiveEnabled: false,
            AdaptiveSpeedEnabled: true,
            MinInterStimulusMs: 1200,
            MaxInterStimulusMs: 3000,
            SpeedStepMs: 250);

        var highScores = new List<ModalityScore>
        {
            new(StimulusModality.Position, 6, 0, 0, 14, 0.90, 0.95, 1, 0, 2.5, 0, 420, 410, 490),
            new(StimulusModality.Audio, 6, 0, 0, 14, 0.88, 0.95, 1, 0, 2.4, 0, 450, 440, 520)
        };
        var fastDecision = engine.Evaluate(config, highScores, 0.89);
        Assert.Equal(2, fastDecision.NextN); // N fijo
        Assert.Equal(1750, fastDecision.NextIsiMs);
        Assert.Equal(-250, fastDecision.IsiDeltaMs);

        var lowScores = new List<ModalityScore>
        {
            new(StimulusModality.Position, 2, 4, 2, 12, 0.35, 0.70, 0.33, 0.14, 0.5, 0, 620, 620, 700),
            new(StimulusModality.Audio, 2, 4, 1, 13, 0.40, 0.75, 0.33, 0.07, 0.7, 0, 650, 650, 720)
        };
        var slowDecision = engine.Evaluate(config, lowScores, 0.375);
        Assert.Equal(2250, slowDecision.NextIsiMs);
        Assert.Equal(250, slowDecision.IsiDeltaMs);
    }

    [Fact]
    public void ArithmeticMode_GeneratesValidEquivalentDifferentExpressionsOnMatches()
    {
        var generator = new SequenceGenerator();
        var config = SessionConfig.CreateDefault(GameModePreset.DualArithmetic, nLevel: 2, seed: 31415);
        var sequence = generator.Generate(config);

        int arithmeticMatches = 0;
        for (int t = 0; t < sequence.Trials.Count; t++)
        {
            var trial = sequence.Trials[t];
            Assert.NotNull(trial.ArithmeticValue);
            Assert.False(string.IsNullOrWhiteSpace(trial.ArithmeticExpression));
            Assert.Equal(trial.ArithmeticValue!.Value, ArithmeticExpressionGenerator.EvaluateExpectedResult(trial.ArithmeticExpression!));

            if (t >= config.NLevel && trial.IsMatch(StimulusModality.Arithmetic))
            {
                arithmeticMatches++;
                var nBackTrial = sequence.Trials[t - config.NLevel];
                Assert.Equal(nBackTrial.ArithmeticValue, trial.ArithmeticValue);
                Assert.NotEqual(nBackTrial.ArithmeticExpression, trial.ArithmeticExpression);
            }
        }

        Assert.True(arithmeticMatches >= 4, "Debe haber objetivos aritméticos con expresiones distintas equivalentes.");
    }

    [Fact]
    public async Task DualArithmetic_PersistsInSqliteV2AndExportsToCsvAndUnlocksAchievement()
    {
        await using var db = SqliteDatabase.CreateInMemory();
        await db.InitializeAsync();
        var repo = new SqliteNBackRepository(db);
        var export = new DataExportService(repo);
        var profile = await repo.EnsureDefaultProfileAsync();

        var config = new SessionConfig(
            Mode: GameModePreset.DualArithmetic,
            ActiveModalities: GameModePreset.DualArithmetic.ToModalities(),
            NLevel: 1,
            BaseTrials: 8,
            StimulusDurationMs: 500,
            InterStimulusMs: 1800,
            CountdownSeconds: 0,
            Seed: 2027,
            AdaptiveSpeedEnabled: true);

        var controller = new SessionController(config);
        controller.Start();
        for (int t = 0; t < config.TotalTrials; t++)
        {
            var trial = controller.CurrentTrial!;
            controller.Tick(TimeSpan.FromMilliseconds(300));
            if (t >= config.NLevel)
            {
                foreach (var mod in config.ActiveModalities.EnumerateActive())
                {
                    if (trial.IsMatch(mod))
                        controller.SubmitResponse(mod);
                }
            }
            controller.Tick(TimeSpan.FromMilliseconds(200));
            controller.Tick(TimeSpan.FromMilliseconds(1800));
        }

        var result = controller.FinalResult!;
        var saved = await repo.SaveCompletedSessionAsync(profile.Id, result);
        Assert.Contains("arithmetic_master", saved.NewlyUnlockedAchievementKeys);
        Assert.Contains("speed_demon", saved.NewlyUnlockedAchievementKeys);

        var detail = await repo.GetSessionDetailAsync(result.SessionId);
        Assert.NotNull(detail);
        Assert.All(detail!.Trials, tr => Assert.NotNull(tr.ArithmeticValue));
        Assert.Contains(detail.Trials, tr => tr.ArithmeticReactionMs.HasValue);

        string trialsCsv = await export.ExportTrialsCsvAsync(profile.Id);
        Assert.Contains("Arithmetic,ExpectedMatches", trialsCsv);
        Assert.Contains("ArithmeticRtMs", trialsCsv);
    }

    [Fact]
    public void GuidedWorkoutState_TracksProgressAndConsolidatesGlobalSummary()
    {
        var workout = new GuidedWorkoutState(totalBlocks: 3, restSeconds: 15);
        Assert.Equal(1, workout.CurrentBlockNumber);
        Assert.True(workout.HasMoreBlocks);
        Assert.False(workout.IsCompleted);

        for (int b = 1; b <= 3; b++)
        {
            var cfg = SessionConfig.CreateDefault(GameModePreset.Dual, nLevel: b + 1, seed: b);
            var res = new SessionResult(
                Guid.NewGuid(),
                DateTimeOffset.UtcNow.AddSeconds(-60),
                DateTimeOffset.UtcNow,
                cfg,
                b,
                [],
                [],
                CombinedAccuracy: 0.70 + b * 0.08,
                CombinedDPrime: 1.5 + b * 0.4,
                AvgReactionTimeMs: 500 - b * 20,
                new AdaptiveDecision(cfg.NLevel, cfg.NLevel + 1, AdaptiveOutcome.LevelUp, "Up"));
            workout.RecordBlockResult(res);
        }

        Assert.True(workout.IsCompleted);
        Assert.False(workout.HasMoreBlocks);

        var summary = workout.BuildSummary();
        Assert.Equal(3, summary.CompletedBlocks);
        Assert.Equal(4, summary.PeakNLevel);
        Assert.Equal(0.86, summary.AverageAccuracy, precision: 3);
        Assert.True(summary.TotalDurationSeconds >= 170);
    }
}
