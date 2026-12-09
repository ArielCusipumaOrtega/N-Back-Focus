using NBack.Core.Engine;
using NBack.Core.Models;

namespace NBack.Tests;

public sealed class SequenceGeneratorTests
{
    private readonly SequenceGenerator _generator = new();

    [Theory]
    [InlineData(GameModePreset.SinglePosition, 2)]
    [InlineData(GameModePreset.SingleAudio, 3)]
    [InlineData(GameModePreset.Dual, 2)]
    [InlineData(GameModePreset.Triple, 2)]
    [InlineData(GameModePreset.Quad, 3)]
    public void Generate_ProducesExactTrialCountAndTargetProportion(GameModePreset mode, int nLevel)
    {
        var config = SessionConfig.CreateDefault(mode, nLevel, seed: 42);
        var generated = _generator.Generate(config);

        Assert.Equal(config.TotalTrials, generated.Trials.Count);
        Assert.Equal(42, generated.SeedUsed);

        int expectedTargets = (int)Math.Round(config.BaseTrials * config.TargetMatchRate);

        foreach (var modality in config.ActiveModalities.EnumerateActive())
        {
            int actualMatches = 0;
            for (int t = 0; t < generated.Trials.Count; t++)
            {
                var trial = generated.Trials[t];
                Assert.NotNull(trial.GetValue(modality));

                if (t < nLevel)
                {
                    Assert.False(trial.IsMatch(modality));
                }
                else
                {
                    bool equalsNBack = trial.GetValue(modality) == generated.Trials[t - nLevel].GetValue(modality);
                    Assert.Equal(equalsNBack, trial.IsMatch(modality));
                    if (equalsNBack)
                        actualMatches++;
                }
            }

            Assert.Equal(expectedTargets, actualMatches);
        }
    }

    [Fact]
    public void Generate_WithSameSeed_IsCompletelyDeterministic()
    {
        var config = SessionConfig.CreateInterference(GameModePreset.Quad, nLevel: 3, seed: 123456);

        var run1 = _generator.Generate(config);
        var run2 = _generator.Generate(config);

        Assert.Equal(run1.Trials.Count, run2.Trials.Count);
        for (int i = 0; i < run1.Trials.Count; i++)
        {
            Assert.Equal(run1.Trials[i], run2.Trials[i]);
        }
    }

    [Fact]
    public void Generate_DualMode_IncludesAtLeastOneSimultaneousMatch()
    {
        var config = SessionConfig.CreateDefault(GameModePreset.Dual, nLevel: 2, seed: 99);
        var generated = _generator.Generate(config);

        int simultaneous = generated.Trials.Count(t =>
            t.IsMatch(StimulusModality.Position) && t.IsMatch(StimulusModality.Audio));

        Assert.True(simultaneous >= 1, "Debe haber al menos una coincidencia simultánea en modo Dual.");
    }

    [Fact]
    public void Generate_WithLures_InjectsNearMatchesDistinctFromNBack()
    {
        var config = new SessionConfig(
            Mode: GameModePreset.Dual,
            ActiveModalities: StimulusModality.Position | StimulusModality.Audio,
            NLevel: 2,
            BaseTrials: 40,
            LureRate: 0.35,
            Seed: 777);

        var generated = _generator.Generate(config);
        int totalLures = 0;

        for (int t = config.NLevel; t < generated.Trials.Count; t++)
        {
            var trial = generated.Trials[t];
            foreach (var modality in config.ActiveModalities.EnumerateActive())
            {
                if (!trial.IsLure(modality))
                    continue;

                totalLures++;
                Assert.False(trial.IsMatch(modality), "Un lure nunca debe ser también un objetivo real.");

                int val = trial.GetValue(modality)!.Value;
                bool matchesMinus = t - (config.NLevel - 1) >= 0 && generated.Trials[t - (config.NLevel - 1)].GetValue(modality) == val;
                bool matchesPlus = t - (config.NLevel + 1) >= 0 && generated.Trials[t - (config.NLevel + 1)].GetValue(modality) == val;
                Assert.True(matchesMinus || matchesPlus, "El lure debe coincidir con N-1 o N+1.");
            }
        }

        Assert.True(totalLures >= 3, $"Se esperaban lures inyectados, encontrados: {totalLures}");
    }

    [Fact]
    public void Generate_Grid4x4_UsesExpandedPositionAlphabet()
    {
        var config = new SessionConfig(
            Mode: GameModePreset.SinglePosition,
            ActiveModalities: StimulusModality.Position,
            NLevel: 2,
            BaseTrials: 40,
            Grid4x4: true,
            Seed: 2026);

        var generated = _generator.Generate(config);
        Assert.Contains(generated.Trials, t => t.Position >= 8 && t.Position <= 15);
        Assert.All(generated.Trials, t => Assert.InRange(t.Position!.Value, 0, 15));
    }
}
