using System.Text;
using NBack.Audio.Abstractions;

namespace NBack.Audio.Synthesis;

/// <summary>
/// Sintetizador puro en C# de audio WAV (16-bit PCM mono, 44.1 kHz) con envolvente ADSR
/// para estímulos musicales y efectos minimalistas sin dependencias nativas ni latencia de disco.
/// </summary>
public static class PcmWavGenerator
{
    public const int SampleRate = 44100;
    public const short BitsPerSample = 16;
    public const short Channels = 1;

    public static byte[] GenerateMusicalStimulusWav(int symbolIndex)
    {
        int idx = Math.Clamp(symbolIndex, 0, AudioStimulusCatalog.MusicalNoteFrequenciesHz.Length - 1);
        double freq = AudioStimulusCatalog.MusicalNoteFrequenciesHz[idx];
        return GenerateHarmonicToneWav(freq, durationMs: 380, amplitude: 0.72);
    }

    public static byte[] GenerateSfxWav(SfxKind kind) => kind switch
    {
        SfxKind.CountdownTick => GenerateHarmonicToneWav(587.33, durationMs: 85, amplitude: 0.45, attackMs: 5, releaseMs: 45),
        SfxKind.GoChime => GenerateHarmonicToneWav(880.00, durationMs: 170, amplitude: 0.52, attackMs: 8, releaseMs: 90),
        SfxKind.Hit => GenerateChordWav([523.25, 659.25], durationMs: 130, amplitude: 0.42),
        SfxKind.FalseAlarm => GenerateHarmonicToneWav(196.00, durationMs: 150, amplitude: 0.48, attackMs: 6, releaseMs: 80),
        SfxKind.LevelUp => GenerateArpeggioWav([523.25, 659.25, 783.99, 1046.50], noteDurationMs: 105, amplitude: 0.55),
        SfxKind.SessionComplete => GenerateChordWav([392.00, 493.88, 587.33], durationMs: 300, amplitude: 0.50),
        _ => GenerateHarmonicToneWav(440.0, durationMs: 120, amplitude: 0.45)
    };

    public static byte[] GenerateHarmonicToneWav(
        double frequencyHz,
        int durationMs,
        double amplitude = 0.70,
        int attackMs = 15,
        int releaseMs = 70)
    {
        int sampleCount = Math.Max(1, (int)(SampleRate * (durationMs / 1000.0)));
        var samples = new short[sampleCount];

        double clampedAmp = Math.Clamp(amplitude, 0.05, 0.85);
        int attackSamples = Math.Max(1, (int)(SampleRate * (attackMs / 1000.0)));
        int releaseSamples = Math.Max(1, (int)(SampleRate * (releaseMs / 1000.0)));

        // Normalización de mezcla armónica: 1.0 + 0.25 + 0.08 = 1.33
        const double harmonicNorm = 1.0 / 1.33;

        for (int i = 0; i < sampleCount; i++)
        {
            double t = (double)i / SampleRate;
            double env = ComputeEnvelope(i, sampleCount, attackSamples, releaseSamples);

            double wave =
                Math.Sin(2.0 * Math.PI * frequencyHz * t) +
                0.25 * Math.Sin(2.0 * Math.PI * frequencyHz * 2.0 * t) +
                0.08 * Math.Sin(2.0 * Math.PI * frequencyHz * 3.0 * t);

            double value = wave * harmonicNorm * env * clampedAmp;
            samples[i] = FloatToPcm16(value);
        }

        return EncodeWav(samples);
    }

    public static byte[] GenerateChordWav(double[] frequenciesHz, int durationMs, double amplitude = 0.60)
    {
        if (frequenciesHz.Length == 0)
            throw new ArgumentException("Debe especificar al menos una frecuencia.", nameof(frequenciesHz));

        int sampleCount = Math.Max(1, (int)(SampleRate * (durationMs / 1000.0)));
        var samples = new short[sampleCount];
        double clampedAmp = Math.Clamp(amplitude, 0.05, 0.85);
        int attackSamples = Math.Max(1, (int)(SampleRate * 0.012));
        int releaseSamples = Math.Max(1, (int)(SampleRate * 0.090));
        double norm = 1.0 / frequenciesHz.Length;

        for (int i = 0; i < sampleCount; i++)
        {
            double t = (double)i / SampleRate;
            double env = ComputeEnvelope(i, sampleCount, attackSamples, releaseSamples);

            double sum = 0.0;
            foreach (double freq in frequenciesHz)
            {
                sum += Math.Sin(2.0 * Math.PI * freq * t);
            }

            samples[i] = FloatToPcm16(sum * norm * env * clampedAmp);
        }

        return EncodeWav(samples);
    }

    public static byte[] GenerateArpeggioWav(double[] frequenciesHz, int noteDurationMs, double amplitude = 0.55)
    {
        int samplesPerNote = Math.Max(1, (int)(SampleRate * (noteDurationMs / 1000.0)));
        int totalSamples = samplesPerNote * frequenciesHz.Length;
        var samples = new short[totalSamples];
        double clampedAmp = Math.Clamp(amplitude, 0.05, 0.85);
        int attackSamples = Math.Max(1, (int)(SampleRate * 0.008));
        int releaseSamples = Math.Max(1, (int)(SampleRate * 0.035));

        for (int n = 0; n < frequenciesHz.Length; n++)
        {
            double freq = frequenciesHz[n];
            int offset = n * samplesPerNote;

            for (int i = 0; i < samplesPerNote; i++)
            {
                double t = (double)i / SampleRate;
                double env = ComputeEnvelope(i, samplesPerNote, attackSamples, releaseSamples);
                double wave = Math.Sin(2.0 * Math.PI * freq * t) + 0.2 * Math.Sin(2.0 * Math.PI * freq * 2.0 * t);
                samples[offset + i] = FloatToPcm16((wave / 1.2) * env * clampedAmp);
            }
        }

        return EncodeWav(samples);
    }

    private static double ComputeEnvelope(int sampleIndex, int totalSamples, int attackSamples, int releaseSamples)
    {
        double env = 1.0;
        if (sampleIndex < attackSamples)
        {
            env = (double)sampleIndex / attackSamples;
        }
        else if (sampleIndex >= totalSamples - releaseSamples)
        {
            int fromEnd = totalSamples - sampleIndex;
            env = Math.Max(0.0, (double)fromEnd / releaseSamples);
        }
        return env;
    }

    private static short FloatToPcm16(double sample)
    {
        double clamped = Math.Clamp(sample, -0.98, 0.98);
        return (short)Math.Round(clamped * short.MaxValue);
    }

    /// <summary>
    /// Normaliza un buffer WAV PCM 16-bit a un nivel RMS uniforme (por defecto -16 dBFS)
    /// con limitador de pico y fundidos suaves de 5 ms para evitar chasquidos.
    /// </summary>
    public static byte[] NormalizeWavLoudness(byte[] wavBytes, double targetRmsDbfs = -16.0, double peakCeiling = 0.92)
    {
        if (wavBytes.Length <= 44)
            return wavBytes;

        int pos = 12;
        int dataOffset = -1;
        int dataSize = 0;
        int sampleRate = SampleRate;

        while (pos + 8 <= wavBytes.Length)
        {
            string chunkId = Encoding.ASCII.GetString(wavBytes, pos, 4);
            int chunkSize = BitConverter.ToInt32(wavBytes, pos + 4);
            if (chunkId == "fmt " && pos + 16 <= wavBytes.Length)
            {
                sampleRate = BitConverter.ToInt32(wavBytes, pos + 12);
            }
            else if (chunkId == "data")
            {
                dataOffset = pos + 8;
                dataSize = Math.Min(chunkSize, wavBytes.Length - dataOffset);
                break;
            }
            pos += 8 + chunkSize;
        }

        if (dataOffset < 0 || dataSize < 4)
            return wavBytes;

        int sampleCount = dataSize / 2;
        double sumSquares = 0.0;
        double maxAbs = 0.0;

        for (int i = 0; i < sampleCount; i++)
        {
            double s = BitConverter.ToInt16(wavBytes, dataOffset + i * 2) / (double)short.MaxValue;
            sumSquares += s * s;
            double abs = Math.Abs(s);
            if (abs > maxAbs)
                maxAbs = abs;
        }

        if (maxAbs < 1e-6)
            return wavBytes;

        double currentRms = Math.Sqrt(sumSquares / sampleCount);
        double targetRms = Math.Pow(10.0, targetRmsDbfs / 20.0);
        double gain = targetRms / Math.Max(1e-6, currentRms);

        // Respetar techo de pico para evitar clipping
        double maxSafeGain = Math.Clamp(peakCeiling, 0.2, 0.98) / maxAbs;
        gain = Math.Min(gain, maxSafeGain);

        var output = (byte[])wavBytes.Clone();
        int fadeSamples = Math.Min(sampleCount / 4, Math.Max(1, (int)(sampleRate * 0.005)));

        for (int i = 0; i < sampleCount; i++)
        {
            double s = (BitConverter.ToInt16(wavBytes, dataOffset + i * 2) / (double)short.MaxValue) * gain;
            if (i < fadeSamples)
                s *= (double)i / fadeSamples;
            else if (i >= sampleCount - fadeSamples)
                s *= (double)(sampleCount - 1 - i) / fadeSamples;

            short pcm = FloatToPcm16(s);
            output[dataOffset + i * 2] = (byte)(pcm & 0xFF);
            output[dataOffset + i * 2 + 1] = (byte)((pcm >> 8) & 0xFF);
        }

        return output;
    }

    private static byte[] EncodeWav(short[] samples)
    {
        int dataSize = samples.Length * sizeof(short);
        int byteRate = SampleRate * Channels * (BitsPerSample / 8);
        short blockAlign = (short)(Channels * (BitsPerSample / 8));

        using var ms = new MemoryStream(44 + dataSize);
        using var writer = new BinaryWriter(ms, Encoding.ASCII, leaveOpen: true);

        // RIFF header
        writer.Write(Encoding.ASCII.GetBytes("RIFF"));
        writer.Write(36 + dataSize);
        writer.Write(Encoding.ASCII.GetBytes("WAVE"));

        // fmt subchunk
        writer.Write(Encoding.ASCII.GetBytes("fmt "));
        writer.Write(16); // PCM chunk size
        writer.Write((short)1); // AudioFormat = PCM
        writer.Write(Channels);
        writer.Write(SampleRate);
        writer.Write(byteRate);
        writer.Write(blockAlign);
        writer.Write(BitsPerSample);

        // data subchunk
        writer.Write(Encoding.ASCII.GetBytes("data"));
        writer.Write(dataSize);

        for (int i = 0; i < samples.Length; i++)
        {
            writer.Write(samples[i]);
        }

        writer.Flush();
        return ms.ToArray();
    }
}
