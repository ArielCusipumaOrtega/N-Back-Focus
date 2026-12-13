using NBack.Core.Localization;
using NBack.Core.Models;

namespace NBack.Core.Engine;

/// <summary>
/// Motor de dificultad adaptativa inspirado en el protocolo Jaeggi et al. (2008),
/// con soporte opcional de Auto-Velocidad (ISI adaptativo según dominio).
/// </summary>
public sealed class AdaptiveDifficultyEngine
{
    public const int MinNLevel = 1;
    public const int MaxNLevel = 20;
    private const double SpeedUpThreshold = 0.85;

    public AdaptiveDecision Evaluate(
        SessionConfig config,
        IReadOnlyList<ModalityScore> modalityScores,
        double combinedAccuracy)
    {
        var loc = LocalizedStrings.Current;
        int currentN = config.NLevel;
        int currentIsi = config.InterStimulusMs;

        if (modalityScores.Count == 0)
        {
            return new AdaptiveDecision(currentN, currentN, AdaptiveOutcome.Maintain, loc.Get("AdaptiveNoModalities"), currentIsi, currentIsi);
        }

        const double eps = 1e-9;
        double minModalityAcc = modalityScores.Min(m => m.JaeggiAccuracy);
        double floorForLevelUp = Math.Max(0.0, config.LevelUpThreshold - 0.05);

        int nextN = currentN;
        AdaptiveOutcome outcome = AdaptiveOutcome.Maintain;
        string reason;

        if (!config.AdaptiveEnabled)
        {
            reason = loc.Get("AdaptiveFixedN");
        }
        else if (combinedAccuracy + eps >= config.LevelUpThreshold && minModalityAcc + eps >= floorForLevelUp)
        {
            nextN = Math.Min(MaxNLevel, currentN + 1);
            if (nextN > currentN)
            {
                outcome = AdaptiveOutcome.LevelUp;
                reason = loc.Format("AdaptiveLevelUpFormat", combinedAccuracy, config.LevelUpThreshold, nextN);
            }
            else
            {
                reason = loc.Format("AdaptiveMaxLevelFormat", MaxNLevel, combinedAccuracy);
            }
        }
        else if (combinedAccuracy < config.LevelDownThreshold || minModalityAcc < config.LevelDownThreshold)
        {
            nextN = Math.Max(MinNLevel, currentN - 1);
            if (nextN < currentN)
            {
                outcome = AdaptiveOutcome.LevelDown;
                reason = loc.Format("AdaptiveLevelDownFormat", config.LevelDownThreshold, nextN);
            }
            else
            {
                reason = loc.Get("AdaptiveStayOneBack");
            }
        }
        else
        {
            reason = loc.Format("AdaptiveMaintainFormat", combinedAccuracy, currentN);
        }

        int nextIsi = currentIsi;
        if (config.AdaptiveSpeedEnabled)
        {
            if (combinedAccuracy + eps >= SpeedUpThreshold && minModalityAcc + eps >= config.LevelUpThreshold)
            {
                nextIsi = Math.Max(config.MinInterStimulusMs, currentIsi - config.SpeedStepMs);
                if (nextIsi < currentIsi)
                {
                    reason += loc.Format("AdaptiveSpeedUpFormat", currentIsi, nextIsi);
                }
            }
            else if (combinedAccuracy < config.LevelDownThreshold || minModalityAcc < config.LevelDownThreshold)
            {
                nextIsi = Math.Min(config.MaxInterStimulusMs, currentIsi + config.SpeedStepMs);
                if (nextIsi > currentIsi)
                {
                    reason += loc.Format("AdaptiveSpeedDownFormat", currentIsi, nextIsi);
                }
            }
        }

        return new AdaptiveDecision(
            PreviousN: currentN,
            NextN: nextN,
            Outcome: outcome,
            Reason: reason,
            PreviousIsiMs: currentIsi,
            NextIsiMs: nextIsi);
    }
}
