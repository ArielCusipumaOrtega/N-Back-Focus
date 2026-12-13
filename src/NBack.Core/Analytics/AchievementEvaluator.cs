using NBack.Core.Localization;
using NBack.Core.Models;

namespace NBack.Core.Analytics;

public sealed record AchievementContext(
    int TotalSessions,
    int CurrentStreakDays,
    int LongestStreakDays,
    SessionResult LatestSession);

public static class AchievementEvaluator
{
    public static readonly IReadOnlyList<AchievementDefinition> Catalog =
    [
        new("first_session", "Primer Paso", "Completa tu primer bloque de entrenamiento N-Back.", "★"),
        new("precision_90", "Enfoque Láser", "Alcanza al menos 90% de precisión combinada en un bloque.", "◎"),
        new("precision_100", "Bloque Perfecto", "Logra 100% de precisión en un bloque (N ≥ 2).", "✦"),
        new("dual_n3", "Dual 3-Back", "Supera un bloque Dual 3-Back con ≥ 80% de precisión.", "③"),
        new("dual_n4", "Dual 4-Back", "Supera un bloque Dual 4-Back con ≥ 80% de precisión.", "④"),
        new("dual_n5", "Maestro Dual 5-Back", "Supera un bloque Dual 5-Back con ≥ 80% de precisión.", "⑤"),
        new("triple_explorer", "Mente Triple", "Completa un bloque de Triple N-Back (Posición + Audio + Color).", "▲"),
        new("quad_master", "Desafío Quad", "Completa un bloque de Quad N-Back (4 modalidades simultáneas).", "◆"),
        new("lure_slayer", "Inmune a Trampas", "Supera un bloque con interferencia (Lures) y ≥ 75% de precisión.", "⚡"),
        new("streak_3", "Constancia (3 días)", "Mantén una racha de entrenamiento de 3 días seguidos.", "🔥"),
        new("streak_7", "Semana Imparable", "Mantén una racha de entrenamiento de 7 días seguidos.", "🏆"),
        new("blocks_25", "Atleta Cognitivo", "Completa 25 bloques de entrenamiento en total.", "◈"),
        new("arithmetic_master", "Cálculo en Vuelo", "Supera un bloque de Dual + Aritmética con ≥ 75% de precisión.", "∑"),
        new("speed_demon", "Reflejo Relámpago", "Domina Auto-Velocidad por debajo de 1.8 s de pausa con ≥ 85%.", "⚡")
    ];

    public static IReadOnlyList<AchievementDefinition> GetLocalizedCatalog()
    {
        var loc = LocalizedStrings.Current;
        return Catalog.Select(a => a with
        {
            Title = loc.Get($"Ach_{a.Key}_Title"),
            Description = loc.Get($"Ach_{a.Key}_Desc")
        }).ToList();
    }

    public static IReadOnlyList<string> EvaluateNewlyUnlocked(
        AchievementContext ctx,
        IReadOnlySet<string> alreadyUnlockedKeys)
    {
        var newlyUnlocked = new List<string>();
        var s = ctx.LatestSession;

        void TryUnlock(string key, bool condition)
        {
            if (condition && !alreadyUnlockedKeys.Contains(key))
            {
                newlyUnlocked.Add(key);
            }
        }

        TryUnlock("first_session", ctx.TotalSessions >= 1);
        TryUnlock("precision_90", s.CombinedAccuracy >= 0.90);
        TryUnlock("precision_100", s.Config.NLevel >= 2 && s.CombinedAccuracy >= 0.9999);
        TryUnlock("dual_n3", s.Config.Mode == GameModePreset.Dual && s.Config.NLevel >= 3 && s.CombinedAccuracy >= 0.80);
        TryUnlock("dual_n4", s.Config.Mode == GameModePreset.Dual && s.Config.NLevel >= 4 && s.CombinedAccuracy >= 0.80);
        TryUnlock("dual_n5", s.Config.Mode == GameModePreset.Dual && s.Config.NLevel >= 5 && s.CombinedAccuracy >= 0.80);
        TryUnlock("triple_explorer", s.Config.Mode == GameModePreset.Triple);
        TryUnlock("quad_master", s.Config.Mode == GameModePreset.Quad);
        TryUnlock("lure_slayer", s.Config.LureRate > 0.0 && s.CombinedAccuracy >= 0.75);
        TryUnlock("streak_3", ctx.CurrentStreakDays >= 3 || ctx.LongestStreakDays >= 3);
        TryUnlock("streak_7", ctx.CurrentStreakDays >= 7 || ctx.LongestStreakDays >= 7);
        TryUnlock("blocks_25", ctx.TotalSessions >= 25);
        TryUnlock("arithmetic_master", s.Config.Mode == GameModePreset.DualArithmetic && s.CombinedAccuracy >= 0.75);
        TryUnlock("speed_demon", s.Config.AdaptiveSpeedEnabled && s.AdaptiveDecision.NextIsiMs <= 1800 && s.CombinedAccuracy >= 0.85);

        return newlyUnlocked;
    }
}
