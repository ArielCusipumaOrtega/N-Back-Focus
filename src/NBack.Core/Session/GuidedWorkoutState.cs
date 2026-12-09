using NBack.Core.Engine;
using NBack.Core.Models;

namespace NBack.Core.Session;

public sealed record GuidedWorkoutSummary(
    int CompletedBlocks,
    int TotalPlannedBlocks,
    double AverageAccuracy,
    double AverageDPrime,
    int PeakNLevel,
    int TotalDurationSeconds,
    double? AverageReactionTimeMs,
    LureResistanceSummary OverallLureResistance);

/// <summary>
/// Administra una Sesión Diaria Guiada de múltiples bloques encadenados (ej. 5 bloques)
/// con pausas de recuperación configurables entre bloques y métricas globales consolidadas.
/// </summary>
public sealed class GuidedWorkoutState
{
    private readonly List<SessionResult> _completedResults = [];

    public GuidedWorkoutState(int totalBlocks, int restSeconds = 15)
    {
        TotalBlocks = Math.Clamp(totalBlocks, 2, 20);
        RestSeconds = Math.Clamp(restSeconds, 5, 60);
    }

    public int TotalBlocks { get; }
    public int RestSeconds { get; }
    public int CompletedBlocks => _completedResults.Count;
    public int CurrentBlockNumber => Math.Min(TotalBlocks, _completedResults.Count + 1);
    public bool IsCompleted => _completedResults.Count >= TotalBlocks;
    public bool HasMoreBlocks => _completedResults.Count < TotalBlocks;
    public IReadOnlyList<SessionResult> CompletedResults => _completedResults;

    public void RecordBlockResult(SessionResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (!IsCompleted)
        {
            _completedResults.Add(result);
        }
    }

    public GuidedWorkoutSummary BuildSummary()
    {
        if (_completedResults.Count == 0)
        {
            return new GuidedWorkoutSummary(0, TotalBlocks, 0, 0, 0, 0, null, LureResistanceSummary.Empty);
        }

        double avgAcc = _completedResults.Average(r => r.CombinedAccuracy);
        double avgD = _completedResults.Average(r => r.CombinedDPrime);
        int peakN = _completedResults.Max(r => r.Config.NLevel);
        int totalSec = _completedResults.Sum(r => r.DurationSeconds);

        var rts = _completedResults
            .Where(r => r.AvgReactionTimeMs.HasValue)
            .Select(r => r.AvgReactionTimeMs!.Value)
            .ToList();
        double? avgRt = rts.Count > 0 ? rts.Average() : null;

        int luresPresented = 0;
        int luresResisted = 0;
        int lureFa = 0;
        foreach (var r in _completedResults)
        {
            var lr = r.LureResistance ?? ScoringEngine.ComputeLureResistance(
                r.Trials.Select(t => (t.TrialIndex, t.Stimulus.LureModalities, t.UserResponses)),
                r.Config.ActiveModalities,
                r.Config.NLevel);
            luresPresented += lr.TotalLuresPresented;
            luresResisted += lr.LuresResisted;
            lureFa += lr.LureFalseAlarms;
        }

        var lureSummary = luresPresented > 0
            ? new LureResistanceSummary(luresPresented, luresResisted, lureFa)
            : LureResistanceSummary.Empty;

        return new GuidedWorkoutSummary(
            CompletedBlocks: _completedResults.Count,
            TotalPlannedBlocks: TotalBlocks,
            AverageAccuracy: avgAcc,
            AverageDPrime: avgD,
            PeakNLevel: peakN,
            TotalDurationSeconds: totalSec,
            AverageReactionTimeMs: avgRt,
            OverallLureResistance: lureSummary);
    }
}
