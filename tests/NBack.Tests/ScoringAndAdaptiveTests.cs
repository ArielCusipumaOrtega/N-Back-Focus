using NBack.Core.Analytics;
using NBack.Core.Engine;
using NBack.Core.Models;

namespace NBack.Tests;

public sealed class ScoringAndAdaptiveTests
{
    private readonly ScoringEngine _scoring = new();
    private readonly AdaptiveDifficultyEngine _adaptive = new();

    [Theory]
    [InlineData(0.5, 0.0)]
    [InlineData(0.841344746, 1.0)]
    [InlineData(0.158655254, -1.0)]
    [InlineData(0.977249868, 2.0)]
    public void NormalDistribution_InverseCdf_MatchesReferenceValues(double p, double expectedZ)
    {
        double z = NormalDistribution.InverseNormalCdf(p);
        Assert.InRange(Math.Abs(z - expectedZ), 0, 1e-5);
    }

    [Fact]
    public void ScoringEngine_ZeroPresses_YieldsZeroJaeggiAccuracyNotInflatedStandard()
    {
        var trials = BuildSyntheticTrials(nLevel: 2, hits: 0, misses: 6, falseAlarms: 0, correctRejections: 14);
        var score = _scoring.ComputeModalityScore(StimulusModality.Position, trials, nLevel: 2);

        Assert.Equal(0.0, score.JaeggiAccuracy, precision: 4);
        Assert.Equal(0.70, score.StandardAccuracy, precision: 4);
        Assert.Equal(0, score.Hits);
        Assert.Equal(6, score.Misses);
        Assert.Null(score.AvgReactionTimeMs);
    }

    [Fact]
    public void ScoringEngine_PerfectBlock_ComputesPositiveFiniteDPrimeAndReactionStats()
    {
        var trials = BuildSyntheticTrials(nLevel: 2, hits: 6, misses: 0, falseAlarms: 0, correctRejections: 14, baseRtMs: 400);
        var score = _scoring.ComputeModalityScore(StimulusModality.Position, trials, nLevel: 2);

        Assert.Equal(1.0, score.JaeggiAccuracy, precision: 4);
        Assert.Equal(1.0, score.StandardAccuracy, precision: 4);
        Assert.True(double.IsFinite(score.DPrime) && score.DPrime > 2.5);
        Assert.NotNull(score.AvgReactionTimeMs);
        Assert.NotNull(score.MedianReactionTimeMs);
        Assert.NotNull(score.P90ReactionTimeMs);
        Assert.True(score.P90ReactionTimeMs >= score.MedianReactionTimeMs);
    }

    [Theory]
    [InlineData(2, 0.85, 0.85, 3, AdaptiveOutcome.LevelUp)]
    [InlineData(2, 0.85, 0.75, 3, AdaptiveOutcome.LevelUp)]
    [InlineData(2, 0.80, 0.75, 2, AdaptiveOutcome.Maintain)]
    [InlineData(2, 0.72, 0.70, 2, AdaptiveOutcome.Maintain)]
    [InlineData(2, 0.45, 0.45, 1, AdaptiveOutcome.LevelDown)]
    [InlineData(1, 0.30, 0.30, 1, AdaptiveOutcome.Maintain)] // Nunca baja de N=1
    public void AdaptiveEngine_AppliesJaeggiThresholdsCorrectly(
        int currentN,
        double posAcc,
        double audioAcc,
        int expectedNextN,
        AdaptiveOutcome expectedOutcome)
    {
        var config = SessionConfig.CreateDefault(GameModePreset.Dual, currentN);
        var scores = new List<ModalityScore>
        {
            MakeScore(StimulusModality.Position, posAcc),
            MakeScore(StimulusModality.Audio, audioAcc)
        };

        var decision = _adaptive.Evaluate(config, scores, (posAcc + audioAcc) / 2.0);

        Assert.Equal(expectedNextN, decision.NextN);
        Assert.Equal(expectedOutcome, decision.Outcome);
    }

    [Fact]
    public void ScoringEngine_ComputeLureResistance_TracksResistedAndFalseAlarmLuresAccurately()
    {
        var trialMasks = new List<(int TrialIndex, StimulusModality LureModalities, StimulusModality UserResponses)>
        {
            (0, StimulusModality.Position, StimulusModality.Position), // Warm-up (< N), ignorado
            (2, StimulusModality.Position, StimulusModality.None),     // Resistido
            (3, StimulusModality.Position | StimulusModality.Audio, StimulusModality.Audio), // Pos resistido, Audio FA
            (4, StimulusModality.Audio, StimulusModality.None),        // Resistido
            (5, StimulusModality.None, StimulusModality.Position)      // No era lure
        };

        var summary = ScoringEngine.ComputeLureResistance(
            trialMasks,
            StimulusModality.Position | StimulusModality.Audio,
            nLevel: 2);

        Assert.True(summary.HasLures);
        Assert.Equal(4, summary.TotalLuresPresented);
        Assert.Equal(3, summary.LuresResisted);
        Assert.Equal(1, summary.LureFalseAlarms);
        Assert.NotNull(summary.ResistanceRate);
        Assert.Equal(0.75, summary.ResistanceRate!.Value, precision: 4);
    }

    private static ModalityScore MakeScore(StimulusModality m, double jaeggiAcc) =>
        new(m, 5, 1, 0, 14, jaeggiAcc, 0.9, 0.8, 0.0, 2.0, 0.0, 500, 490, 620);

    private static List<TrialOutcome> BuildSyntheticTrials(
        int nLevel, int hits, int misses, int falseAlarms, int correctRejections, int baseRtMs = 500)
    {
        var list = new List<TrialOutcome>();
        int idx = 0;

        for (int i = 0; i < nLevel; i++)
        {
            list.Add(MakeOutcome(idx++, ResponseJudgment.CorrectRejection, null));
        }

        for (int i = 0; i < hits; i++)
            list.Add(MakeOutcome(idx++, ResponseJudgment.Hit, baseRtMs + i * 25));
        for (int i = 0; i < misses; i++)
            list.Add(MakeOutcome(idx++, ResponseJudgment.Miss, null));
        for (int i = 0; i < falseAlarms; i++)
            list.Add(MakeOutcome(idx++, ResponseJudgment.FalseAlarm, baseRtMs));
        for (int i = 0; i < correctRejections; i++)
            list.Add(MakeOutcome(idx++, ResponseJudgment.CorrectRejection, null));

        return list;
    }

    private static TrialOutcome MakeOutcome(int idx, ResponseJudgment judgment, int? rtMs)
    {
        var stimulus = new TrialStimulus(idx, 0, null, null, null,
            judgment is ResponseJudgment.Hit or ResponseJudgment.Miss ? StimulusModality.Position : StimulusModality.None,
            StimulusModality.None);

        var rts = new Dictionary<StimulusModality, int>();
        if (rtMs.HasValue)
            rts[StimulusModality.Position] = rtMs.Value;

        return new TrialOutcome(
            idx,
            stimulus,
            judgment is ResponseJudgment.Hit or ResponseJudgment.FalseAlarm ? StimulusModality.Position : StimulusModality.None,
            rts,
            new Dictionary<StimulusModality, ResponseJudgment> { [StimulusModality.Position] = judgment });
    }
}
