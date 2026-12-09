using NBack.Core.Models;
using NBack.Core.Session;

namespace NBack.Tests;

public sealed class SessionControllerTests
{
    private sealed class FakeGameClock(DateTimeOffset start) : IGameClock
    {
        public DateTimeOffset UtcNow { get; set; } = start;
    }

    [Fact]
    public void SessionController_FullPerfectDualRun_CompletesAndLevelsUp()
    {
        var clock = new FakeGameClock(new DateTimeOffset(2026, 12, 12, 12, 0, 0, TimeSpan.Zero));
        var config = new SessionConfig(
            Mode: GameModePreset.Dual,
            ActiveModalities: StimulusModality.Position | StimulusModality.Audio,
            NLevel: 2,
            BaseTrials: 10,
            StimulusDurationMs: 500,
            InterStimulusMs: 2500,
            CountdownSeconds: 3,
            Seed: 42);

        var controller = new SessionController(config, clock);
        var countdownTicks = new List<int>();
        SessionResult? completedResult = null;

        controller.CountdownTick += s => countdownTicks.Add(s);
        controller.SessionCompleted += r => completedResult = r;

        controller.Start();
        Assert.Equal(SessionState.Countdown, controller.State);

        // Avanzar cuenta regresiva (3 segundos)
        controller.Tick(TimeSpan.FromSeconds(1));
        controller.Tick(TimeSpan.FromSeconds(1));
        controller.Tick(TimeSpan.FromSeconds(1));
        Assert.Equal([3, 2, 1], countdownTicks);
        Assert.Equal(SessionState.StimulusOn, controller.State);
        Assert.Equal(0, controller.CurrentTrialIndex);

        // Jugar perfectamente todos los ensayos
        for (int t = 0; t < config.TotalTrials; t++)
        {
            Assert.Equal(t, controller.CurrentTrialIndex);
            var trial = controller.CurrentTrial!;

            // Avanzar 300ms dentro del estímulo
            controller.Tick(TimeSpan.FromMilliseconds(300));
            clock.UtcNow = clock.UtcNow.AddMilliseconds(300);

            if (t >= config.NLevel)
            {
                if (trial.IsMatch(StimulusModality.Position))
                {
                    var fb = controller.SubmitResponse(StimulusModality.Position);
                    Assert.NotNull(fb);
                    Assert.Equal(ResponseJudgment.Hit, fb.Judgment);
                    Assert.Equal(300, fb.ReactionTimeMs);

                    // Segunda pulsación en el mismo ensayo debe ignorarse
                    Assert.Null(controller.SubmitResponse(StimulusModality.Position));
                }

                if (trial.IsMatch(StimulusModality.Audio))
                {
                    var fb = controller.SubmitResponse(StimulusModality.Audio);
                    Assert.NotNull(fb);
                    Assert.Equal(ResponseJudgment.Hit, fb.Judgment);
                }
            }
            else
            {
                // En ensayos de calentamiento (< N), respuestas se ignoran
                Assert.Null(controller.SubmitResponse(StimulusModality.Position));
            }

            // Completar estímulo (200ms) -> InterStimulusWait
            controller.Tick(TimeSpan.FromMilliseconds(200));
            Assert.Equal(SessionState.InterStimulusWait, controller.State);

            // Completar ISI (2500ms) -> siguiente ensayo o Completed
            controller.Tick(TimeSpan.FromMilliseconds(2500));
            clock.UtcNow = clock.UtcNow.AddMilliseconds(2700);
        }

        Assert.Equal(SessionState.Completed, controller.State);
        Assert.NotNull(completedResult);
        Assert.Equal(1.0, completedResult.CombinedAccuracy, precision: 4);
        Assert.Equal(3, completedResult.AdaptiveDecision.NextN);
        Assert.Equal(AdaptiveOutcome.LevelUp, completedResult.AdaptiveDecision.Outcome);
    }

    [Fact]
    public void SessionController_PauseAndResume_PreservesExactTimingWithZeroDrift()
    {
        var config = new SessionConfig(
            Mode: GameModePreset.SinglePosition,
            ActiveModalities: StimulusModality.Position,
            NLevel: 1,
            BaseTrials: 5,
            StimulusDurationMs: 500,
            InterStimulusMs: 1000,
            CountdownSeconds: 0,
            Seed: 10);

        var controller = new SessionController(config);
        controller.Start();
        Assert.Equal(SessionState.StimulusOn, controller.State);

        controller.Tick(TimeSpan.FromMilliseconds(200));
        controller.Pause();
        Assert.Equal(SessionState.Paused, controller.State);

        // Ticks durante pausa no avanzan el estado
        controller.Tick(TimeSpan.FromSeconds(30));
        Assert.Equal(SessionState.Paused, controller.State);
        Assert.Equal(0, controller.CurrentTrialIndex);

        controller.Resume();
        Assert.Equal(SessionState.StimulusOn, controller.State);

        // Quedaban exactamente 300ms de estímulo
        controller.Tick(TimeSpan.FromMilliseconds(250));
        Assert.Equal(SessionState.StimulusOn, controller.State);
        controller.Tick(TimeSpan.FromMilliseconds(50));
        Assert.Equal(SessionState.InterStimulusWait, controller.State);
    }
}
