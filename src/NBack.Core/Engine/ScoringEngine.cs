using NBack.Core.Analytics;
using NBack.Core.Models;

namespace NBack.Core.Engine;

/// <summary>
/// Motor de evaluación basado en Teoría de Detección de Señales (SDT) y precisión Jaeggi.
/// </summary>
public sealed class ScoringEngine
{
    public ResponseJudgment EvaluateSingleResponse(bool isTarget, bool userResponded) => (isTarget, userResponded) switch
    {
        (true, true) => ResponseJudgment.Hit,
        (true, false) => ResponseJudgment.Miss,
        (false, true) => ResponseJudgment.FalseAlarm,
        (false, false) => ResponseJudgment.CorrectRejection
    };

    public ModalityScore ComputeModalityScore(
        StimulusModality modality,
        IReadOnlyList<TrialOutcome> trials,
        int nLevel)
    {
        int hits = 0;
        int misses = 0;
        int falseAlarms = 0;
        int correctRejections = 0;
        var hitReactionTimes = new List<int>();

        foreach (var trial in trials)
        {
            // Solo se evalúan ensayos desde índice >= N (los primeros N no pueden tener coincidencia)
            if (trial.TrialIndex < nLevel)
                continue;

            if (!trial.Judgments.TryGetValue(modality, out var judgment))
                continue;

            switch (judgment)
            {
                case ResponseJudgment.Hit:
                    hits++;
                    if (trial.ReactionTimesMs.TryGetValue(modality, out var rt))
                        hitReactionTimes.Add(rt);
                    break;
                case ResponseJudgment.Miss:
                    misses++;
                    break;
                case ResponseJudgment.FalseAlarm:
                    falseAlarms++;
                    break;
                case ResponseJudgment.CorrectRejection:
                    correctRejections++;
                    break;
            }
        }

        int totalTargets = hits + misses;
        int totalNonTargets = falseAlarms + correctRejections;
        int totalEvaluated = totalTargets + totalNonTargets;

        // Precisión Jaeggi: TP / (TP + FN + FP)
        int jaeggiDenom = hits + misses + falseAlarms;
        double jaeggiAccuracy = jaeggiDenom > 0 ? (double)hits / jaeggiDenom : 1.0;

        double standardAccuracy = totalEvaluated > 0
            ? (double)(hits + correctRejections) / totalEvaluated
            : 1.0;

        double rawHitRate = totalTargets > 0 ? (double)hits / totalTargets : 0.0;
        double rawFaRate = totalNonTargets > 0 ? (double)falseAlarms / totalNonTargets : 0.0;

        // Corrección log-lineal de Hautus (1995) para evitar d' infinito en tasas 0 o 1
        double adjustedHitRate = (hits + 0.5) / (totalTargets + 1.0);
        double adjustedFaRate = (falseAlarms + 0.5) / (totalNonTargets + 1.0);

        double zHit = NormalDistribution.InverseNormalCdf(adjustedHitRate);
        double zFa = NormalDistribution.InverseNormalCdf(adjustedFaRate);
        double dPrime = zHit - zFa;
        double biasC = -0.5 * (zHit + zFa);

        double? avgRt = null;
        double? medianRt = null;
        double? p90Rt = null;

        if (hitReactionTimes.Count > 0)
        {
            hitReactionTimes.Sort();
            avgRt = hitReactionTimes.Average();
            medianRt = Percentile(hitReactionTimes, 0.50);
            p90Rt = Percentile(hitReactionTimes, 0.90);
        }

        return new ModalityScore(
            Modality: modality,
            Hits: hits,
            Misses: misses,
            FalseAlarms: falseAlarms,
            CorrectRejections: correctRejections,
            JaeggiAccuracy: jaeggiAccuracy,
            StandardAccuracy: standardAccuracy,
            HitRate: rawHitRate,
            FalseAlarmRate: rawFaRate,
            DPrime: dPrime,
            ResponseBiasC: biasC,
            AvgReactionTimeMs: avgRt,
            MedianReactionTimeMs: medianRt,
            P90ReactionTimeMs: p90Rt);
    }

    public SessionResult BuildSessionResult(
        Guid sessionId,
        DateTimeOffset startedAtUtc,
        DateTimeOffset completedAtUtc,
        SessionConfig config,
        int seedUsed,
        IReadOnlyList<TrialOutcome> trials,
        AdaptiveDifficultyEngine adaptiveEngine)
    {
        var modalityScores = config.ActiveModalities
            .EnumerateActive()
            .Select(m => ComputeModalityScore(m, trials, config.NLevel))
            .ToList();

        double combinedAccuracy = modalityScores.Count > 0
            ? modalityScores.Average(s => s.JaeggiAccuracy)
            : 0.0;

        double combinedDPrime = modalityScores.Count > 0
            ? modalityScores.Average(s => s.DPrime)
            : 0.0;

        var allHitRts = trials
            .Where(t => t.TrialIndex >= config.NLevel)
            .SelectMany(t => t.Judgments
                .Where(kv => kv.Value == ResponseJudgment.Hit && t.ReactionTimesMs.ContainsKey(kv.Key))
                .Select(kv => t.ReactionTimesMs[kv.Key]))
            .ToList();

        double? avgRt = allHitRts.Count > 0 ? allHitRts.Average() : null;
        var lureResistance = ComputeLureResistance(
            trials.Select(t => (t.TrialIndex, t.Stimulus.LureModalities, t.UserResponses)),
            config.ActiveModalities,
            config.NLevel);

        var adaptiveDecision = adaptiveEngine.Evaluate(config, modalityScores, combinedAccuracy);

        return new SessionResult(
            SessionId: sessionId,
            StartedAtUtc: startedAtUtc,
            CompletedAtUtc: completedAtUtc,
            Config: config,
            SeedUsed: seedUsed,
            ModalityScores: modalityScores,
            Trials: trials,
            CombinedAccuracy: combinedAccuracy,
            CombinedDPrime: combinedDPrime,
            AvgReactionTimeMs: avgRt,
            AdaptiveDecision: adaptiveDecision,
            LureResistance: lureResistance);
    }

    /// <summary>
    /// Calcula cuántos estímulos trampa (lures N-1 / N+1) fueron resistidos correctamente
    /// frente a los que provocaron una falsa alarma.
    /// </summary>
    public static LureResistanceSummary ComputeLureResistance(
        IEnumerable<(int TrialIndex, StimulusModality LureModalities, StimulusModality UserResponses)> trialMasks,
        StimulusModality activeModalities,
        int nLevel)
    {
        int presented = 0;
        int resisted = 0;
        int falseAlarms = 0;

        foreach (var (trialIndex, lureMask, userRespMask) in trialMasks)
        {
            if (trialIndex < nLevel || lureMask == StimulusModality.None)
                continue;

            foreach (var modality in activeModalities.EnumerateActive())
            {
                if ((lureMask & modality) != modality)
                    continue;

                presented++;
                if ((userRespMask & modality) == modality)
                    falseAlarms++;
                else
                    resisted++;
            }
        }

        return presented == 0
            ? LureResistanceSummary.Empty
            : new LureResistanceSummary(presented, resisted, falseAlarms);
    }

    private static double Percentile(List<int> sortedValues, double p)
    {
        if (sortedValues.Count == 1)
            return sortedValues[0];

        double index = p * (sortedValues.Count - 1);
        int lower = (int)Math.Floor(index);
        int upper = (int)Math.Ceiling(index);
        if (lower == upper)
            return sortedValues[lower];

        double weight = index - lower;
        return sortedValues[lower] * (1.0 - weight) + sortedValues[upper] * weight;
    }
}
