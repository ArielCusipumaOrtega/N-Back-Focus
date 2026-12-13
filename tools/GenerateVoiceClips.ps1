<#
.SYNOPSIS
    Genera clips WAV offline normalizados para los packs de voz de N-BackApp
    usando Windows System.Speech (SAPI) y recortando silencios iniciales/finales.
#>
param(
    [string]$OutputRoot = (Join-Path $PSScriptRoot "..\src\NBack.App\Resources\Raw\Audio")
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

Add-Type -AssemblyName System.Speech

function Trim-WavSilence {
    param([string]$FilePath, [int]$Threshold = 150)

    $bytes = [System.IO.File]::ReadAllBytes($FilePath)
    if ($bytes.Length -le 44) { return }

    $sampleRate = [BitConverter]::ToInt32($bytes, 24)
    if ($sampleRate -le 0) { $sampleRate = 22050 }

    # Buscar chunk "data"
    $pos = 12
    $dataOffset = -1
    $dataSize = 0
    while ($pos + 8 -le $bytes.Length) {
        $id = [System.Text.Encoding]::ASCII.GetString($bytes, $pos, 4)
        $size = [BitConverter]::ToInt32($bytes, $pos + 4)
        if ($id -eq "data") {
            $dataOffset = $pos + 8
            $dataSize = $size
            break
        }
        $pos += 8 + $size
    }
    if ($dataOffset -lt 0 -or $dataSize -lt 4) { return }

    $sampleCount = [int]($dataSize / 2)
    $leadPad = [int]($sampleRate * 0.040)  # 40 ms antes de la primera consonante
    $tailPad = [int]($sampleRate * 0.080)  # 80 ms después del final

    $first = 0
    for ($i = 0; $i -lt $sampleCount; $i++) {
        $sample = [Math]::Abs([int][BitConverter]::ToInt16($bytes, $dataOffset + $i * 2))
        if ($sample -gt $Threshold) { $first = [Math]::Max(0, $i - $leadPad); break }
    }

    $last = $sampleCount - 1
    for ($i = $sampleCount - 1; $i -ge $first; $i--) {
        $sample = [Math]::Abs([int][BitConverter]::ToInt16($bytes, $dataOffset + $i * 2))
        if ($sample -gt $Threshold) { $last = [Math]::Min($sampleCount - 1, $i + $tailPad); break }
    }

    $trimmedCount = $last - $first + 1
    if ($trimmedCount -le 0 -or $trimmedCount -ge $sampleCount) { return }

    $newDataSize = $trimmedCount * 2
    $out = New-Object byte[] ($dataOffset + $newDataSize)
    [Array]::Copy($bytes, 0, $out, 0, $dataOffset)
    [Array]::Copy($bytes, $dataOffset + ($first * 2), $out, $dataOffset, $newDataSize)

    # Actualizar tamaños RIFF y data
    $riffSize = $out.Length - 8
    [Array]::Copy([BitConverter]::GetBytes($riffSize), 0, $out, 4, 4)
    [Array]::Copy([BitConverter]::GetBytes($newDataSize), 0, $out, $dataOffset - 4, 4)

    # Normalización RMS (-16 dBFS) + limitador de pico (-0.8 dBFS) + fundidos 5 ms
    $sumSq = 0.0
    $maxAbs = 0.0
    for ($i = 0; $i -lt $trimmedCount; $i++) {
        $s = [double][BitConverter]::ToInt16($out, $dataOffset + $i * 2) / 32767.0
        $sumSq += ($s * $s)
        $abs = [Math]::Abs($s)
        if ($abs -gt $maxAbs) { $maxAbs = $abs }
    }

    if ($maxAbs -gt 0.001) {
        $rms = [Math]::Sqrt($sumSq / $trimmedCount)
        $targetRms = [Math]::Pow(10.0, -16.0 / 20.0)
        $gain = [Math]::Min($targetRms / [Math]::Max(0.0001, $rms), 0.91 / $maxAbs)
        $fade = [Math]::Min([int]($trimmedCount / 4), 110)

        for ($i = 0; $i -lt $trimmedCount; $i++) {
            $s = ([double][BitConverter]::ToInt16($out, $dataOffset + $i * 2) / 32767.0) * $gain
            if ($i -lt $fade) { $s *= ($i / [double]$fade) }
            elseif ($i -ge ($trimmedCount - $fade)) { $s *= (($trimmedCount - 1 - $i) / [double]$fade) }
            $clamped = [Math]::Max(-0.95, [Math]::Min(0.95, $s))
            $pcm = [int16][Math]::Round($clamped * 32767.0)
            $b = [BitConverter]::GetBytes($pcm)
            $out[$dataOffset + $i * 2] = $b[0]
            $out[$dataOffset + $i * 2 + 1] = $b[1]
        }
    }

    [System.IO.File]::WriteAllBytes($FilePath, $out)
}

function Select-VoiceByCulture {
    param([System.Speech.Synthesis.SpeechSynthesizer]$Synth, [string]$CulturePrefix)

    $voices = $Synth.GetInstalledVoices() | Where-Object { $_.Enabled }
    $match = $voices | Where-Object { $_.VoiceInfo.Culture.Name -like "$CulturePrefix*" } | Select-Object -First 1
    if ($null -ne $match) {
        $Synth.SelectVoice($match.VoiceInfo.Name)
        return $match.VoiceInfo.Name
    }
    return $Synth.Voice.Name
}

function Generate-Pack {
    param(
        [string]$FolderName,
        [string]$CulturePrefix,
        [string[]]$Prompts
    )

    $targetDir = Join-Path $OutputRoot $FolderName
    New-Item -ItemType Directory -Force -Path $targetDir | Out-Null

    $synth = New-Object System.Speech.Synthesis.SpeechSynthesizer
    try {
        $voiceName = Select-VoiceByCulture -Synth $synth -CulturePrefix $CulturePrefix
        $synth.Rate = 0
        $synth.Volume = 100
        Write-Host "Generando pack '$FolderName' con voz: $voiceName"

        for ($i = 0; $i -lt $Prompts.Length; $i++) {
            $outPath = Join-Path $targetDir "$i.wav"
            $synth.SetOutputToWaveFile($outPath)
            $synth.Speak($Prompts[$i])
            $synth.SetOutputToNull()
            Trim-WavSilence -FilePath $outPath
        }
    }
    finally {
        $synth.Dispose()
    }
}

# 8 consonantes estándar Jaeggi (con tilde/punto en español para evitar abreviaturas SAPI como "Cu" -> "siu")
Generate-Pack -FolderName "letters_es" -CulturePrefix "es" -Prompts @("Cé.", "Hache.", "Ká.", "Ele.", "Cú.", "Erre.", "Ese.", "Té.")
Generate-Pack -FolderName "letters_en" -CulturePrefix "en" -Prompts @("C", "H", "K", "L", "Q", "R", "S", "T")
Generate-Pack -FolderName "numbers"    -CulturePrefix "es" -Prompts @("Uno.", "Dos.", "Tres.", "Cuatro.", "Cinco.", "Seis.", "Siete.", "Ocho.")

Write-Host "Clips de voz generados correctamente en $OutputRoot"
