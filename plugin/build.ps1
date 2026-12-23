<#
.SYNOPSIS
    Baut das Jellyfin-Plugin "SpecialsOrderGuard".

.DESCRIPTION
    Ergebnis in .\dist\:
      SpecialsOrderGuard\                 -> Drop-in-Ordner (DLL + meta.json)
      SpecialsOrderGuard_<Version>.zip    -> ZIP fuer die Installation

    Standardmaessig wird ein Docker-Multi-Stage-Build verwendet, damit kein lokales .NET SDK
    benoetigt wird. Mit -Native wird stattdessen das lokale dotnet SDK genutzt.

.PARAMETER SkipTests
    Ueberspringt die xUnit-Testsuite.

.PARAMETER Native
    Baut mit dem lokal installierten dotnet SDK statt mit Docker.

.PARAMETER JellyfinVersion
    Ziel-Serverversion fuer Jellyfin.Controller/Model. Standard: 12.4.0

.PARAMETER DotnetSdkTag
    Docker-Tag des SDK-Images. Standard: 10.0

.PARAMETER PluginVersion
    Versionsnummer fuer meta.json und ZIP-Dateiname. Standard: 1.0.0

.EXAMPLE
    .\build.ps1
    .\build.ps1 -SkipTests
    .\build.ps1 -Native -JellyfinVersion 12.0.0
#>
[CmdletBinding()]
param(
    [switch]$SkipTests,
    [switch]$Native,
    [string]$JellyfinVersion = '12.4.0',
    [string]$DotnetSdkTag = '10.0',
    [string]$PluginVersion = '1.0.0'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $root

$dist = Join-Path $root 'dist'
$zipName = "SpecialsOrderGuard_$PluginVersion.zip"
$zipPath = Join-Path $dist $zipName

if (Test-Path $dist) {
    Remove-Item -Recurse -Force $dist
}

New-Item -ItemType Directory -Path $dist | Out-Null

function Assert-Command {
    param([string]$Name)
    if (-not (Get-Command $Name -ErrorAction SilentlyContinue)) {
        throw "'$Name' wurde nicht gefunden. Bitte installieren oder die andere Build-Variante verwenden."
    }
}

if ($Native) {
    Assert-Command 'dotnet'

    Write-Host "==> Nativer Build (JellyfinVersion=$JellyfinVersion)" -ForegroundColor Cyan

    if (-not $SkipTests) {
        dotnet test 'SpecialsOrderGuard.sln' -c Release "-p:JellyfinVersion=$JellyfinVersion"
        if ($LASTEXITCODE -ne 0) { throw 'Tests fehlgeschlagen.' }
    }

    $publishDir = Join-Path $dist '_publish'
    dotnet publish 'Jellyfin.Plugin.SpecialsOrderGuard/Jellyfin.Plugin.SpecialsOrderGuard.csproj' `
        -c Release -o $publishDir "-p:JellyfinVersion=$JellyfinVersion"
    if ($LASTEXITCODE -ne 0) { throw 'Publish fehlgeschlagen.' }

    $target = Join-Path $dist 'SpecialsOrderGuard'
    New-Item -ItemType Directory -Path $target -Force | Out-Null
    Copy-Item (Join-Path $publishDir 'Jellyfin.Plugin.SpecialsOrderGuard.dll') $target
    Remove-Item -Recurse -Force $publishDir

    $meta = [ordered]@{
        guid        = '9f3b1e7a-6c24-4d5b-b0a1-2e8d4c7f5a19'
        name        = 'SpecialsOrderGuard'
        version     = "$PluginVersion.0"
        targetAbi   = "$JellyfinVersion.0"
        framework   = 'net10.0'
        description = 'Specials pruefen und automatisch korrekt einsortieren'
        category    = 'General'
        owner       = 'specialsorderguard'
        artifacts   = @('Jellyfin.Plugin.SpecialsOrderGuard.dll')
    }
    # WriteAllText schreibt UTF-8 ohne BOM - Jellyfins Manifest-Parser erwartet reines JSON.
    [System.IO.File]::WriteAllText(
        (Join-Path $target 'meta.json'),
        ($meta | ConvertTo-Json -Depth 3)
    )

    # Compress-Archive nimmt den Ordner selbst als oberste Ebene auf, sodass ein
    # Entpacken nach <config>\plugins\ direkt <config>\plugins\SpecialsOrderGuard\ ergibt.
    Compress-Archive -Path $target -DestinationPath $zipPath -CompressionLevel Optimal -Force
}
else {
    Assert-Command 'docker'

    if (-not $SkipTests) {
        Write-Host "==> Tests im Container (JellyfinVersion=$JellyfinVersion)" -ForegroundColor Cyan
        $env:DOCKER_BUILDKIT = '1'
        docker build --target test `
            --build-arg "JELLYFIN_VERSION=$JellyfinVersion" `
            --build-arg "DOTNET_SDK_TAG=$DotnetSdkTag" .
        if ($LASTEXITCODE -ne 0) { throw 'Tests fehlgeschlagen.' }
    }
    else {
        Write-Host '==> Tests uebersprungen' -ForegroundColor Yellow
    }

    Write-Host '==> Release-Artefakt + ZIP bauen' -ForegroundColor Cyan
    $env:DOCKER_BUILDKIT = '1'
    docker build --target zip `
        --output "type=local,dest=$dist" `
        --build-arg "JELLYFIN_VERSION=$JellyfinVersion" `
        --build-arg "DOTNET_SDK_TAG=$DotnetSdkTag" `
        --build-arg "PLUGIN_VERSION=$PluginVersion" .
    if ($LASTEXITCODE -ne 0) { throw 'Build fehlgeschlagen.' }
}

Write-Host ''
Write-Host 'Fertig. Artefakte:' -ForegroundColor Green
Get-ChildItem -Recurse -File $dist | ForEach-Object { Write-Host ("  " + $_.FullName) }
Write-Host ''
Write-Host "Installation mit ZIP:  Expand-Archive -Path '$zipPath' -DestinationPath '<Jellyfin-Konfigurationsordner>\plugins' -Force"
Write-Host 'Installation ohne ZIP: Ordner dist\SpecialsOrderGuard\ nach <Jellyfin-Konfigurationsordner>\plugins\ kopieren'
Write-Host 'Danach Server neu starten und Dashboard > Plugins > SpecialsOrderGuard oeffnen.'
