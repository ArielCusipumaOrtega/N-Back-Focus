using System.Text;
using NBack.Audio.Abstractions;
using NBack.Audio.Synthesis;
using NBack.Core.Models;

namespace NBack.Tests;

public sealed class PcmWavGeneratorTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(7)]
    public void GenerateMusicalStimulusWav_ProducesValidPcmHeaderAndNonSilentNonClippingAudio(int symbolIndex)
    {
        byte[] wav = PcmWavGenerator.GenerateMusicalStimulusWav(symbolIndex);
        AssertValidWav(wav, minSamples: 10_000);
    }

    [Theory]
    [InlineData(SfxKind.CountdownTick)]
    [InlineData(SfxKind.GoChime)]
    [InlineData(SfxKind.Hit)]
    [InlineData(SfxKind.FalseAlarm)]
    [InlineData(SfxKind.LevelUp)]
    [InlineData(SfxKind.SessionComplete)]
    public void GenerateSfxWav_AllKindsProduceValidNonClippingWavs(SfxKind kind)
    {
        byte[] wav = PcmWavGenerator.GenerateSfxWav(kind);
        AssertValidWav(wav, minSamples: 2_000);
    }

    [Fact]
    public void AudioStimulusCatalog_ResolvesLabelsAndPathsForAllPacks()
    {
        Assert.Equal("C", AudioStimulusCatalog.GetDisplayLabel(AudioPackKind.LettersEs, 0));
        Assert.Equal("T", AudioStimulusCatalog.GetDisplayLabel(AudioPackKind.LettersEn, 7));
        Assert.Equal("5", AudioStimulusCatalog.GetDisplayLabel(AudioPackKind.Numbers, 4));
        Assert.Equal("Do5", AudioStimulusCatalog.GetDisplayLabel(AudioPackKind.MusicalTones, 7));
        Assert.Equal("Audio/letters_es/0.wav", AudioStimulusCatalog.GetRelativeAssetPath(AudioPackKind.LettersEs, 0));
    }

    [Fact]
    public void NormalizeWavLoudness_BoostsQuietAudioWithoutClipping()
    {
        byte[] quietWav = PcmWavGenerator.GenerateHarmonicToneWav(440.0, durationMs: 200, amplitude: 0.08);
        byte[] normalized = PcmWavGenerator.NormalizeWavLoudness(quietWav, targetRmsDbfs: -16.0, peakCeiling: 0.90);

        AssertValidWav(normalized, minSamples: 5_000);

        double quietRms = ComputeRms(quietWav);
        double normRms = ComputeRms(normalized);
        Assert.True(normRms > quietRms * 1.8, $"RMS normalizado ({normRms:F4}) debe superar significativamente el original ({quietRms:F4}).");
    }

    private static double ComputeRms(byte[] wav)
    {
        int sampleCount = (wav.Length - 44) / 2;
        double sum = 0;
        for (int i = 0; i < sampleCount; i++)
        {
            double s = BitConverter.ToInt16(wav, 44 + i * 2) / (double)short.MaxValue;
            sum += s * s;
        }
        return Math.Sqrt(sum / sampleCount);
    }

    private static void AssertValidWav(byte[] wav, int minSamples)
    {
        Assert.True(wav.Length > 44);
        Assert.Equal("RIFF", Encoding.ASCII.GetString(wav, 0, 4));
        Assert.Equal("WAVE", Encoding.ASCII.GetString(wav, 8, 4));
        Assert.Equal("fmt ", Encoding.ASCII.GetString(wav, 12, 4));
        Assert.Equal((short)1, BitConverter.ToInt16(wav, 20)); // PCM
        Assert.Equal((short)1, BitConverter.ToInt16(wav, 22)); // Mono
        Assert.Equal(44100, BitConverter.ToInt32(wav, 24));    // 44.1 kHz
        Assert.Equal((short)16, BitConverter.ToInt16(wav, 34));// 16-bit
        Assert.Equal("data", Encoding.ASCII.GetString(wav, 36, 4));

        int dataSize = BitConverter.ToInt32(wav, 40);
        Assert.Equal(wav.Length - 44, dataSize);

        int sampleCount = dataSize / 2;
        Assert.True(sampleCount >= minSamples);

        short maxAbs = 0;
        for (int i = 0; i < sampleCount; i++)
        {
            short sample = BitConverter.ToInt16(wav, 44 + i * 2);
            short abs = sample == short.MinValue ? short.MaxValue : Math.Abs(sample);
            if (abs > maxAbs)
                maxAbs = abs;
        }

        Assert.True(maxAbs > 1000, "El audio generado no debe ser silencio.");
        Assert.True(maxAbs < short.MaxValue, "El audio generado no debe presentar clipping.");
    }
}
