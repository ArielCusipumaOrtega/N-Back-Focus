using NBack.Core.Models;

namespace NBack.Audio.Abstractions;

public enum SfxKind
{
    CountdownTick = 0,
    GoChime = 1,
    Hit = 2,
    FalseAlarm = 3,
    LevelUp = 4,
    SessionComplete = 5
}

public interface IAudioFeedbackService
{
    Task PreloadPackAsync(AudioPackKind pack, CancellationToken ct = default);
    Task PlayStimulusAsync(AudioPackKind pack, int symbolIndex, double volume = 0.85);
    Task PlaySfxAsync(SfxKind kind, double volume = 0.70);
}

public static class AudioStimulusCatalog
{
    /// <summary>
    /// Conjunto estándar de Jaeggi et al. (2008): 8 consonantes fonéticamente distintas.
    /// </summary>
    public static readonly string[] Letters = ["C", "H", "K", "L", "Q", "R", "S", "T"];
    public static readonly string[] Numbers = ["1", "2", "3", "4", "5", "6", "7", "8"];
    public static readonly string[] MusicalNoteLabels = ["Do4", "Re4", "Mi4", "Fa4", "Sol4", "La4", "Si4", "Do5"];

    public static readonly double[] MusicalNoteFrequenciesHz =
    [
        261.63, // C4
        293.66, // D4
        329.63, // E4
        349.23, // F4
        392.00, // G4
        440.00, // A4
        493.88, // B4
        523.25  // C5
    ];

    public static string GetDisplayLabel(AudioPackKind pack, int symbolIndex)
    {
        int idx = Math.Clamp(symbolIndex, 0, 7);
        return pack switch
        {
            AudioPackKind.LettersEs => Letters[idx],
            AudioPackKind.LettersEn => Letters[idx],
            AudioPackKind.Numbers => Numbers[idx],
            AudioPackKind.MusicalTones => MusicalNoteLabels[idx],
            _ => Letters[idx]
        };
    }

    public static string GetRelativeAssetPath(AudioPackKind pack, int symbolIndex)
    {
        int idx = Math.Clamp(symbolIndex, 0, 7);
        string folder = pack switch
        {
            AudioPackKind.LettersEs => "letters_es",
            AudioPackKind.LettersEn => "letters_en",
            AudioPackKind.Numbers => "numbers",
            _ => "tones"
        };
        return $"Audio/{folder}/{idx}.wav";
    }
}
