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
        int currentN = config.NLevel;
        int currentIsi = config.InterStimulusMs;

        if (modalityScores.Count == 0)
        {
            return new AdaptiveDecision(currentN, currentN, AdaptiveOutcome.Maintain, "Sin modalidades evaluadas.", currentIsi, currentIsi);
        }

        const double eps = 1e-9;
        double minModalityAcc = modalityScores.Min(m => m.JaeggiAccuracy);
        double floorForLevelUp = Math.Max(0.0, config.LevelUpThreshold - 0.05);

        // 1. Evaluar ajuste adaptativo de N
        int nextN = currentN;
        AdaptiveOutcome outcome = AdaptiveOutcome.Maintain;
        string reason;

        if (!config.AdaptiveEnabled)
        {
            reason = "Nivel N fijo (adaptativo desactivado).";
        }
        else if (combinedAccuracy + eps >= config.LevelUpThreshold && minModalityAcc + eps >= floorForLevelUp)
        {
            nextN = Math.Min(MaxNLevel, currentN + 1);
            if (nextN > currentN)
            {
                outcome = AdaptiveOutcome.LevelUp;
                reason = $"Precisión combinada {combinedAccuracy:P0} (≥ {config.LevelUpThreshold:P0}). ¡Subes a {nextN}-Back!";
            }
            else
            {
                reason = $"Nivel máximo ({MaxNLevel}-Back) alcanzado con {combinedAccuracy:P0}.";
            }
        }
        else if (combinedAccuracy < config.LevelDownThreshold || minModalityAcc < config.LevelDownThreshold)
        {
            nextN = Math.Max(MinNLevel, currentN - 1);
            if (nextN < currentN)
            {
                outcome = AdaptiveOutcome.LevelDown;
                reason = $"Precisión bajo {config.LevelDownThreshold:P0}. Ajuste adaptativo a {nextN}-Back.";
            }
            else
            {
                reason = "Se mantiene en 1-Back para consolidar la base.";
            }
        }
        else
        {
            reason = $"Buen progreso ({combinedAccuracy:P0}). Consolida {currentN}-Back en el siguiente bloque.";
        }

        // 2. Evaluar ajuste adaptativo de velocidad (Auto-ISI)
        int nextIsi = currentIsi;
        if (config.AdaptiveSpeedEnabled)
        {
            if (combinedAccuracy + eps >= SpeedUpThreshold && minModalityAcc + eps >= config.LevelUpThreshold)
            {
                nextIsi = Math.Max(config.MinInterStimulusMs, currentIsi - config.SpeedStepMs);
                if (nextIsi < currentIsi)
                {
                    reason += $" ⚡ Auto-Velocidad: pausa reducida {currentIsi} → {nextIsi} ms.";
                }
            }
            else if (combinedAccuracy < config.LevelDownThreshold || minModalityAcc < config.LevelDownThreshold)
            {
                nextIsi = Math.Min(config.MaxInterStimulusMs, currentIsi + config.SpeedStepMs);
                if (nextIsi > currentIsi)
                {
                    reason += $" Ritmo suavizado {currentIsi} → {nextIsi} ms.";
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
