<#
.SYNOPSIS
    Empaqueta N-Back Focus localmente para distribución en Windows (MSIX) y/o Android (APK / AAB).
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools/PackageRelease.ps1 -Target WindowsMsix
    powershell -ExecutionPolicy Bypass -File tools/PackageRelease.ps1 -Target AndroidApk
#>
param(
    [ValidateSet("WindowsMsix", "AndroidApk", "AndroidAab", "All")]
    [string]$Target = "WindowsMsix",
    [string]$Configuration = "Release",
    [string]$CertificatePath = "",
    [string]$CertificatePassword = ""
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$appProj = Join-Path $repoRoot "src\NBack.App\NBack.App.csproj"
$artifactsRoot = Join-Path $repoRoot "artifacts"
New-Item -ItemType Directory -Force -Path $artifactsRoot | Out-Null

function Publish-WindowsMsix {
    $outDir = (Join-Path $artifactsRoot "windows-msix") + "\"
    New-Item -ItemType Directory -Force -Path $outDir | Out-Null

    $argsList = @(
        "publish", $appProj,
        "-f", "net10.0-windows10.0.19041.0",
        "-c", $Configuration,
        "-p:RuntimeIdentifierOverride=win-x64",
        "-p:WindowsPackageType=MSIX",
        "-p:GenerateAppxPackageOnBuild=true",
        "-p:AppxBundle=Never",
        "-p:UapAppxPackageBuildMode=SideloadOnly",
        "-p:AppxPackageDir=$outDir"
    )

    if (-not [string]::IsNullOrWhiteSpace($CertificatePath)) {
        $argsList += "-p:AppxPackageSigningEnabled=true"
        $argsList += "-p:PackageCertificateKeyFile=$CertificatePath"
        $argsList += "-p:PackageCertificatePassword=$CertificatePassword"
    } else {
        $argsList += "-p:AppxPackageSigningEnabled=false"
    }

    Write-Host "Empaquetando Windows MSIX en $outDir ..."
    & dotnet @argsList
    if ($LASTEXITCODE -ne 0) { throw "Falló el empaquetado MSIX." }
}

function Publish-Android([string]$format) {
    $outDir = Join-Path $artifactsRoot "android-$format"
    New-Item -ItemType Directory -Force -Path $outDir | Out-Null

    Write-Host "Empaquetando Android $format en $outDir ..."
    & dotnet publish $appProj `
        -f net10.0-android `
        -c $Configuration `
        -p:EnableMobileTargets=true `
        -p:AndroidPackageFormat=$format `
        -o $outDir
    if ($LASTEXITCODE -ne 0) { throw "Falló el empaquetado Android ($format)." }
}

switch ($Target) {
    "WindowsMsix" { Publish-WindowsMsix }
    "AndroidApk"  { Publish-Android "apk" }
    "AndroidAab"  { Publish-Android "aab" }
    "All"         { Publish-WindowsMsix; Publish-Android "apk"; Publish-Android "aab" }
}

Write-Host "Empaquetado finalizado correctamente en $artifactsRoot"
