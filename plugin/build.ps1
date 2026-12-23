<#
.SYNOPSIS
    Baut das Jellyfin-Plugin "SpecialsOrderGuard" und legt das Artefakt unter .\dist\SpecialsOrderGuard\ ab.

.DESCRIPTION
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
    [string]$DotnetSdkTag = '10.0'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $root

$dist = Join-Path $root 'dist'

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

    Write-Host '==> Release-Artefakt bauen' -ForegroundColor Cyan
    $env:DOCKER_BUILDKIT = '1'
    docker build --target artifacts `
        --output "type=local,dest=$dist" `
        --build-arg "JELLYFIN_VERSION=$JellyfinVersion" `
        --build-arg "DOTNET_SDK_TAG=$DotnetSdkTag" .
    if ($LASTEXITCODE -ne 0) { throw 'Build fehlgeschlagen.' }
}

Write-Host ''
Write-Host 'Fertig. Artefakt:' -ForegroundColor Green
Get-ChildItem -Recurse -File $dist | ForEach-Object { Write-Host ("  " + $_.FullName) }
Write-Host ''
Write-Host 'Installation: Inhalt von dist\SpecialsOrderGuard\ nach <Jellyfin-Konfigurationsordner>\plugins\SpecialsOrderGuard\ kopieren und Server neu starten.'
