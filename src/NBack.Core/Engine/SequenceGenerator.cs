using NBack.Core.Models;

namespace NBack.Core.Engine;

public sealed record GeneratedSequence(
    int SeedUsed,
    IReadOnlyList<TrialStimulus> Trials);

/// <summary>
/// Generador científico de secuencias N-Back con:
/// - Control exacto de proporción de objetivos (~30% por modalidad, estilo Jaeggi et al. 2008).
/// - Coincidencias simultáneas garantizadas en modos multi-modal (Dual/Triple/Quad).
/// - Inyección opcional de trampas (lures N-1 / N+1) en ensayos no-objetivo.
/// - Cero coincidencias accidentales en ensayos no-objetivo.
/// </summary>
public sealed class SequenceGenerator
{
    private const int MaxConsecutiveTargets = 3;

    public GeneratedSequence Generate(SessionConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.Validate();

        int seed = config.Seed ?? Random.Shared.Next(1, int.MaxValue);
        var rng = new Random(seed);

        int n = config.NLevel;
        int totalTrials = config.TotalTrials;
        int eligibleCount = config.BaseTrials; // índices [n .. totalTrials - 1]
        var activeModalities = config.ActiveModalities.EnumerateActive().ToArray();

        int targetCountPerModality = Math.Clamp(
            (int)Math.Round(eligibleCount * config.TargetMatchRate),
            1,
            Math.Max(1, eligibleCount - 1));

        // 1. Planificar posiciones objetivo por modalidad
        var targetPlans = new Dictionary<StimulusModality, bool[]>(activeModalities.Length);
        foreach (var modality in activeModalities)
        {
            targetPlans[modality] = PickTargetMask(totalTrials, n, targetCountPerModality, rng);
        }

        // 2. Garantizar al menos 1-2 coincidencias simultáneas en modos multi-modal
        if (activeModalities.Length >= 2 && eligibleCount >= 6)
        {
            EnsureSimultaneousTargets(targetPlans, activeModalities, n, totalTrials, rng);
        }

        // 3. Generar valores concretos por modalidad respetando objetivos, lures y exclusión de t-N
        var valuesByModality = new Dictionary<StimulusModality, int[]>(activeModalities.Length);
        var luresByModality = new Dictionary<StimulusModality, bool[]>(activeModalities.Length);

        foreach (var modality in activeModalities)
        {
            int alphabetSize = config.GetAlphabetSize(modality);
            var targetMask = targetPlans[modality];
            var values = new int[totalTrials];
            var lures = new bool[totalTrials];

            // Primeros N ensayos (warm-up)
            for (int t = 0; t < n; t++)
            {
                values[t] = rng.Next(alphabetSize);
            }

            // Ensayos evaluables [n .. totalTrials - 1]
            for (int t = n; t < totalTrials; t++)
            {
                int nBackValue = values[t - n];

                if (targetMask[t])
                {
                    values[t] = nBackValue;
                }
                else
                {
                    // Intentar inyectar lure (N-1 o N+1) en no-objetivos si LureRate > 0
                    bool injectedLure = false;
                    if (config.LureRate > 0.0 && rng.NextDouble() < config.LureRate)
                    {
                        var lureCandidates = new List<int>(2);
                        if (n > 1 && t - (n - 1) >= 0)
                        {
                            int nearMinus = values[t - (n - 1)];
                            if (nearMinus != nBackValue)
                                lureCandidates.Add(nearMinus);
                        }
                        if (t - (n + 1) >= 0)
                        {
                            int nearPlus = values[t - (n + 1)];
                            if (nearPlus != nBackValue && !lureCandidates.Contains(nearPlus))
                                lureCandidates.Add(nearPlus);
                        }

                        if (lureCandidates.Count > 0)
                        {
                            values[t] = lureCandidates[rng.Next(lureCandidates.Count)];
                            lures[t] = true;
                            injectedLure = true;
                        }
                    }

                    if (!injectedLure)
                    {
                        values[t] = PickDifferentValue(alphabetSize, nBackValue, rng);
                    }
                }
            }

            valuesByModality[modality] = values;
            luresByModality[modality] = lures;
        }

        // 4. Ensamblar lista de ensayos (incluyendo expresiones equivalentes distintas si Aritmética está activa)
        string?[]? arithmeticExpressions = null;
        if (valuesByModality.TryGetValue(StimulusModality.Arithmetic, out var arithVals))
        {
            arithmeticExpressions = new string[totalTrials];
            for (int t = 0; t < totalTrials; t++)
            {
                string? avoid = t >= n && arithVals[t] == arithVals[t - n]
                    ? arithmeticExpressions[t - n]
                    : null;
                arithmeticExpressions[t] = ArithmeticExpressionGenerator.GenerateExpression(arithVals[t], rng, avoid);
            }
        }

        var trials = new List<TrialStimulus>(totalTrials);
        for (int t = 0; t < totalTrials; t++)
        {
            var expectedMask = StimulusModality.None;
            var lureMask = StimulusModality.None;

            foreach (var modality in activeModalities)
            {
                if (t >= n && valuesByModality[modality][t] == valuesByModality[modality][t - n])
                {
                    expectedMask |= modality;
                }
                if (luresByModality[modality][t])
                {
                    lureMask |= modality;
                }
            }

            trials.Add(new TrialStimulus(
                TrialIndex: t,
                Position: valuesByModality.TryGetValue(StimulusModality.Position, out var pos) ? pos[t] : null,
                Audio: valuesByModality.TryGetValue(StimulusModality.Audio, out var aud) ? aud[t] : null,
                Color: valuesByModality.TryGetValue(StimulusModality.Color, out var col) ? col[t] : null,
                Shape: valuesByModality.TryGetValue(StimulusModality.Shape, out var shp) ? shp[t] : null,
                ExpectedMatches: expectedMask,
                LureModalities: lureMask,
                ArithmeticValue: valuesByModality.TryGetValue(StimulusModality.Arithmetic, out var ar) ? ar[t] : null,
                ArithmeticExpression: arithmeticExpressions?[t]));
        }

        return new GeneratedSequence(seed, trials);
    }

    private static bool[] PickTargetMask(int totalTrials, int n, int desiredCount, Random rng)
    {
        var eligible = Enumerable.Range(n, totalTrials - n).ToArray();

        for (int attempt = 0; attempt < 25; attempt++)
        {
            Shuffle(eligible, rng);
            var mask = new bool[totalTrials];
            int placed = 0;

            foreach (int idx in eligible)
            {
                if (placed >= desiredCount)
                    break;

                mask[idx] = true;
                if (ExceedsMaxRun(mask, n, totalTrials, MaxConsecutiveTargets))
                {
                    mask[idx] = false;
                }
                else
                {
                    placed++;
                }
            }

            if (placed == desiredCount)
                return mask;
        }

        // Fallback garantizando conteo exacto
        Shuffle(eligible, rng);
        var fallback = new bool[totalTrials];
        for (int i = 0; i < desiredCount; i++)
        {
            fallback[eligible[i]] = true;
        }
        return fallback;
    }

    private static void EnsureSimultaneousTargets(
        Dictionary<StimulusModality, bool[]> plans,
        StimulusModality[] activeModalities,
        int n,
        int totalTrials,
        Random rng)
    {
        var primary = plans[activeModalities[0]];
        var secondary = plans[activeModalities[1]];

        int desiredSimultaneous = Math.Min(2, Math.Max(1, (totalTrials - n) / 10));
        int currentSimultaneous = 0;
        for (int t = n; t < totalTrials; t++)
        {
            if (primary[t] && secondary[t])
                currentSimultaneous++;
        }

        while (currentSimultaneous < desiredSimultaneous)
        {
            // Elegir un objetivo de primary donde secondary no sea objetivo
            var primaryOnly = Enumerable.Range(n, totalTrials - n)
                .Where(t => primary[t] && !secondary[t])
                .ToList();
            // Elegir un objetivo de secondary donde primary no sea objetivo (para conservar el conteo exacto)
            var secondaryOnly = Enumerable.Range(n, totalTrials - n)
                .Where(t => secondary[t] && !primary[t])
                .ToList();

            if (primaryOnly.Count == 0 || secondaryOnly.Count == 0)
                break;

            int addAt = primaryOnly[rng.Next(primaryOnly.Count)];
            int removeAt = secondaryOnly[rng.Next(secondaryOnly.Count)];

            secondary[addAt] = true;
            secondary[removeAt] = false;
            currentSimultaneous++;
        }
    }

    private static bool ExceedsMaxRun(bool[] mask, int start, int end, int maxRun)
    {
        int run = 0;
        for (int i = start; i < end; i++)
        {
            if (mask[i])
            {
                run++;
                if (run > maxRun)
                    return true;
            }
            else
            {
                run = 0;
            }
        }
        return false;
    }

    private static int PickDifferentValue(int alphabetSize, int excluded, Random rng)
    {
        int value = rng.Next(alphabetSize - 1);
        return value >= excluded ? value + 1 : value;
    }

    private static void Shuffle(int[] array, Random rng)
    {
        for (int i = array.Length - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (array[i], array[j]) = (array[j], array[i]);
        }
    }
}
