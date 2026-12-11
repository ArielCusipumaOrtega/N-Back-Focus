using System.Collections.Concurrent;
using NBack.Audio.Abstractions;
using NBack.Audio.Synthesis;
using NBack.Core.Models;
using Plugin.Maui.Audio;

namespace NBack.App.Services;

/// <summary>
/// Servicio de audio offline de baja latencia usando Plugin.Maui.Audio:
/// - Precarga buffers WAV en memoria para reproducción instantánea (&lt;15 ms).
/// - Usa síntesis PCM procedural para tonos musicales y SFX.
/// - Permite reproducción polifónica segura sin cortar clips simultáneos.
/// - Fallback automático a TextToSpeech.Default si faltase un recurso de voz.
/// </summary>
public sealed class MauiAudioService(IAudioManager audioManager) : IAudioFeedbackService
{
    private readonly ConcurrentDictionary<string, byte[]> _wavCache = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<SfxKind, byte[]> _sfxCache = new();
    private readonly ConcurrentDictionary<IAudioPlayer, byte> _activePlayers = new();

    public async Task PreloadPackAsync(AudioPackKind pack, CancellationToken ct = default)
    {
        // Precargar todos los SFX en memoria
        foreach (SfxKind kind in Enum.GetValues<SfxKind>())
        {
            _sfxCache.GetOrAdd(kind, PcmWavGenerator.GenerateSfxWav);
        }

        // Precargar los 8 símbolos del pack
        for (int i = 0; i < 8; i++)
        {
            ct.ThrowIfCancellationRequested();
            await GetOrLoadStimulusBytesAsync(pack, i);
        }
    }

    public async Task PlayStimulusAsync(AudioPackKind pack, int symbolIndex, double volume = 0.85)
    {
        byte[]? bytes = await GetOrLoadStimulusBytesAsync(pack, symbolIndex);
        if (bytes is { Length: > 44 })
        {
            PlayWavBytes(bytes, volume);
            return;
        }

        // Fallback seguro a TTS del sistema si el clip no existe
        try
        {
            string label = AudioStimulusCatalog.GetDisplayLabel(pack, symbolIndex);
            await TextToSpeech.Default.SpeakAsync(label, new SpeechOptions
            {
                Volume = (float)Math.Clamp(volume, 0.0, 1.0)
            });
        }
        catch
        {
            // Evitar interrumpir la partida por un fallo transitorio de audio del SO
        }
    }

    public Task PlaySfxAsync(SfxKind kind, double volume = 0.70)
    {
        byte[] bytes = _sfxCache.GetOrAdd(kind, PcmWavGenerator.GenerateSfxWav);
        PlayWavBytes(bytes, volume);
        return Task.CompletedTask;
    }

    private async Task<byte[]?> GetOrLoadStimulusBytesAsync(AudioPackKind pack, int symbolIndex)
    {
        int idx = Math.Clamp(symbolIndex, 0, 7);
        string key = $"{pack}:{idx}";

        if (_wavCache.TryGetValue(key, out var cached))
            return cached;

        if (pack == AudioPackKind.MusicalTones)
        {
            byte[] tone = PcmWavGenerator.GenerateMusicalStimulusWav(idx);
            _wavCache[key] = tone;
            return tone;
        }

        string relativePath = AudioStimulusCatalog.GetRelativeAssetPath(pack, idx);
        try
        {
            await using var stream = await FileSystem.OpenAppPackageFileAsync(relativePath);
            using var ms = new MemoryStream();
            await stream.CopyToAsync(ms);
            byte[] data = PcmWavGenerator.NormalizeWavLoudness(ms.ToArray());
            _wavCache[key] = data;
            return data;
        }
        catch
        {
            return null;
        }
    }

    private void PlayWavBytes(byte[] wavBytes, double volume)
    {
        try
        {
            var ms = new MemoryStream(wavBytes, writable: false);
            var player = audioManager.CreatePlayer(ms);
            player.Volume = Math.Clamp(volume, 0.0, 1.0);
            _activePlayers[player] = 0;

            player.PlaybackEnded += (_, _) =>
            {
                _activePlayers.TryRemove(player, out _);
                try
                {
                    player.Dispose();
                    ms.Dispose();
                }
                catch
                {
                    // Ignorar en cierre
                }
            };

            player.Play();
        }
        catch
        {
            // No bloquear la partida si el dispositivo de audio no está disponible
        }
    }
}
