using System.Collections.Concurrent;
using NBack.Audio.Abstractions;
using NBack.Audio.Synthesis;
using NBack.Core.Models;
using Plugin.Maui.Audio;

namespace NBack.App.Services;

/// <summary>
/// Servicio de audio offline de baja latencia:
/// - En Windows usa WindowsAudioMixer (NAudio WaveOutEvent + MixingSampleProvider con ReadFully=true)
///   para reproducción instantánea (&lt;10 ms), polifónica, sin recortes ni deadlocks de Media Foundation.
/// - En Android/iOS/MacCatalyst usa un pool reutilizable de Plugin.Maui.Audio.
/// - Fallback automático a TextToSpeech.Default si faltase un recurso de voz.
/// </summary>
public sealed class MauiAudioService : IAudioFeedbackService, IDisposable
{
#if WINDOWS
    private readonly WindowsAudioMixer _windowsMixer = new();

    public MauiAudioService(IAudioManager audioManager)
    {
        _ = audioManager;
    }
#else
    private readonly IAudioManager _audioManager;

    public MauiAudioService(IAudioManager audioManager)
    {
        _audioManager = audioManager;
    }
    private sealed class ReusablePlayerSlot(IAudioPlayer player, MemoryStream backingStream) : IDisposable
    {
        public IAudioPlayer Player { get; } = player;
        public MemoryStream BackingStream { get; } = backingStream;
        public object Sync { get; } = new();

        public void PlayAt(double volume)
        {
            lock (Sync)
            {
                Player.Volume = Math.Clamp(volume, 0.0, 1.0);
                if (Player.IsPlaying)
                    Player.Stop();
                Player.Seek(0);
                Player.Play();
            }
        }

        public void Dispose()
        {
            lock (Sync)
            {
                try { Player.Stop(); } catch { }
                try { Player.Dispose(); } catch { }
                try { BackingStream.Dispose(); } catch { }
            }
        }
    }

    private readonly ConcurrentDictionary<string, ReusablePlayerSlot> _playerPool = new(StringComparer.Ordinal);
#endif

    private readonly ConcurrentDictionary<string, byte[]> _wavCache = new(StringComparer.Ordinal);
    private bool _disposed;

    public async Task PreloadPackAsync(AudioPackKind pack, CancellationToken ct = default)
    {
        await Task.Run(async () =>
        {
#if WINDOWS
            _windowsMixer.EnsureInitialized();
#endif
            foreach (SfxKind kind in Enum.GetValues<SfxKind>())
            {
                ct.ThrowIfCancellationRequested();
                string key = $"sfx:{kind}";
                byte[] wav = _wavCache.GetOrAdd(key, _ => PcmWavGenerator.GenerateSfxWav(kind));
                PreloadDecoded(key, wav);
            }

            for (int i = 0; i < 8; i++)
            {
                ct.ThrowIfCancellationRequested();
                string key = $"stim:{pack}:{i}";
                byte[]? wav = await GetOrLoadStimulusBytesAsync(pack, i).ConfigureAwait(false);
                if (wav is { Length: > 44 })
                {
                    PreloadDecoded(key, wav);
                }
            }
        }, ct).ConfigureAwait(false);
    }

    public Task PlayStimulusAsync(AudioPackKind pack, int symbolIndex, double volume = 0.85)
    {
        if (_disposed)
            return Task.CompletedTask;

        int idx = Math.Clamp(symbolIndex, 0, 7);
        string key = $"stim:{pack}:{idx}";

        return Task.Run(async () =>
        {
            try
            {
                byte[]? bytes = await GetOrLoadStimulusBytesAsync(pack, idx).ConfigureAwait(false);
                if (bytes is { Length: > 44 })
                {
                    PlayKey(key, bytes, volume);
                    return;
                }

                string label = AudioStimulusCatalog.GetDisplayLabel(pack, idx);
                await TextToSpeech.Default.SpeakAsync(label, new SpeechOptions
                {
                    Volume = (float)Math.Clamp(volume, 0.0, 1.0)
                }).ConfigureAwait(false);
            }
            catch
            {
                // Nunca interrumpir la partida por un error transitorio de audio del SO
            }
        });
    }

    public Task PlaySfxAsync(SfxKind kind, double volume = 0.70)
    {
        if (_disposed)
            return Task.CompletedTask;

        string key = $"sfx:{kind}";
        return Task.Run(() =>
        {
            try
            {
                byte[] bytes = _wavCache.GetOrAdd(key, _ => PcmWavGenerator.GenerateSfxWav(kind));
                PlayKey(key, bytes, volume);
            }
            catch
            {
                // Nunca bloquear el loop de juego por un error del dispositivo de audio
            }
        });
    }

    private void PreloadDecoded(string key, byte[] wavBytes)
    {
#if WINDOWS
        _windowsMixer.PreloadClip(key, wavBytes);
#else
        EnsurePlayerSlot(key, wavBytes);
#endif
    }

    private void PlayKey(string key, byte[] wavBytes, double volume)
    {
#if WINDOWS
        _windowsMixer.PlayClip(key, wavBytes, volume);
#else
        var slot = EnsurePlayerSlot(key, wavBytes);
        slot?.PlayAt(volume);
#endif
    }

#if !WINDOWS
    private ReusablePlayerSlot? EnsurePlayerSlot(string key, byte[] wavBytes)
    {
        if (_disposed)
            return null;

        if (_playerPool.TryGetValue(key, out var existing))
            return existing;

        try
        {
            var ms = new MemoryStream(wavBytes, writable: false);
            var player = _audioManager.CreatePlayer(ms);
            var created = new ReusablePlayerSlot(player, ms);
            if (_playerPool.TryAdd(key, created))
                return created;

            created.Dispose();
            return _playerPool.TryGetValue(key, out var winner) ? winner : null;
        }
        catch
        {
            return null;
        }
    }
#endif

    private async Task<byte[]?> GetOrLoadStimulusBytesAsync(AudioPackKind pack, int symbolIndex)
    {
        int idx = Math.Clamp(symbolIndex, 0, 7);
        string key = $"stim:{pack}:{idx}";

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
            await using var stream = await FileSystem.OpenAppPackageFileAsync(relativePath).ConfigureAwait(false);
            using var ms = new MemoryStream();
            await stream.CopyToAsync(ms).ConfigureAwait(false);
            byte[] data = ms.ToArray();
            _wavCache[key] = data;
            return data;
        }
        catch
        {
            return null;
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

#if WINDOWS
        _windowsMixer.Dispose();
#else
        foreach (var kv in _playerPool)
        {
            kv.Value.Dispose();
        }
        _playerPool.Clear();
#endif
    }
}
