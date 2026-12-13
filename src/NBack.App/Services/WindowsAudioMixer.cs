#if WINDOWS
using System.Collections.Concurrent;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace NBack.App.Services;

/// <summary>
/// Mezclador PCM persistente de baja latencia para Windows (WaveOutEvent + MixingSampleProvider).
/// Mantiene el dispositivo de audio activo con silencio continuo para eliminar el recorte de los
/// primeros ~100 ms de Media Foundation y permite polifonía limpia con volumen por muestra.
/// </summary>
internal sealed class WindowsAudioMixer : IDisposable
{
    private const int OutputSampleRate = 44100;
    private static readonly WaveFormat MixerFormat = WaveFormat.CreateIeeeFloatWaveFormat(OutputSampleRate, 1);

    private readonly object _initLock = new();
    private readonly ConcurrentDictionary<string, float[]> _decodedClips = new(StringComparer.Ordinal);
    private WaveOutEvent? _outputDevice;
    private MixingSampleProvider? _mixer;
    private bool _disposed;

    public void EnsureInitialized()
    {
        if (_disposed || _outputDevice is not null)
            return;

        lock (_initLock)
        {
            if (_disposed || _outputDevice is not null)
                return;

            var mixer = new MixingSampleProvider(MixerFormat)
            {
                ReadFully = true
            };

            var device = new WaveOutEvent
            {
                DesiredLatency = 60,
                NumberOfBuffers = 3
            };
            device.Init(mixer);
            device.Play();

            _mixer = mixer;
            _outputDevice = device;
        }
    }

    public void PreloadClip(string key, byte[] wavBytes)
    {
        if (_disposed || wavBytes.Length <= 44)
            return;

        _decodedClips.GetOrAdd(key, _ => DecodeToMonoFloat44100(wavBytes));
    }

    public void PlayClip(string key, byte[] wavBytes, double volume)
    {
        if (_disposed || wavBytes.Length <= 44)
            return;

        EnsureInitialized();
        if (_mixer is null)
            return;

        float[] samples = _decodedClips.GetOrAdd(key, _ => DecodeToMonoFloat44100(wavBytes));
        if (samples.Length == 0)
            return;

        float gain = (float)Math.Clamp(volume, 0.0, 1.0);
        _mixer.AddMixerInput(new CachedFloatSampleProvider(samples, gain));
    }

    private static float[] DecodeToMonoFloat44100(byte[] wavBytes)
    {
        using var ms = new MemoryStream(wavBytes, writable: false);
        using var reader = new WaveFileReader(ms);

        ISampleProvider provider = reader.ToSampleProvider();

        // Convertir estéreo a mono si aplica
        if (provider.WaveFormat.Channels == 2)
        {
            provider = new StereoToMonoSampleProvider(provider);
        }

        // Remuestrear limpiamente a 44.1 kHz (ej. clips SAPI de 22.05 kHz -> 44.1 kHz)
        if (provider.WaveFormat.SampleRate != OutputSampleRate)
        {
            provider = new WdlResamplingSampleProvider(provider, OutputSampleRate);
        }

        var output = new List<float>(OutputSampleRate);
        var chunk = new float[4096];
        int read;
        while ((read = provider.Read(chunk, 0, chunk.Length)) > 0)
        {
            for (int i = 0; i < read; i++)
            {
                output.Add(chunk[i]);
            }
        }

        return output.ToArray();
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        lock (_initLock)
        {
            try { _outputDevice?.Stop(); } catch { }
            try { _outputDevice?.Dispose(); } catch { }
            _outputDevice = null;
            _mixer = null;
        }
    }

    private sealed class CachedFloatSampleProvider(float[] samples, float gain) : ISampleProvider
    {
        private int _position;

        public WaveFormat WaveFormat => MixerFormat;

        public int Read(float[] buffer, int offset, int count)
        {
            int available = samples.Length - _position;
            if (available <= 0)
                return 0;

            int toCopy = Math.Min(available, count);
            for (int i = 0; i < toCopy; i++)
            {
                // Limitador suave para evitar saturación cuando se mezclan voz + SFX simultáneos
                float v = samples[_position + i] * gain;
                buffer[offset + i] = Math.Clamp(v, -0.95f, 0.95f);
            }

            _position += toCopy;
            return toCopy;
        }
    }
}
#endif
