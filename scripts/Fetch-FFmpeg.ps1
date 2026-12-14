#!/usr/bin/env pwsh
# Downloads FFmpeg's LGPL shared build (BtbN's, FFmpeg 8.1) for the desktops and keeps only what video decoding needs:
# avformat, avcodec, avutil and swscale. Not committed: about 130 MB per platform.
param(
    [Parameter(Mandatory = $true)][string]$Target,
    [ValidateSet('win-x64', 'linux-x64', 'all')][string]$Platform = 'all'
)

$ErrorActionPreference = 'Stop'
$version = '8.1'
$builds = @{
    'win-x64'   = "ffmpeg-n$version-latest-win64-lgpl-shared-$version.zip"
    'linux-x64' = "ffmpeg-n$version-latest-linux64-lgpl-shared-$version.zip"
}
$keep = @('avformat', 'avcodec', 'avutil', 'swscale', 'swresample', 'LICENSE')  # the loader binds every library: a missing one fails every call

foreach ($name in ($(if ($Platform -eq 'all') { $builds.Keys } else { @($Platform) }))) {
    $asset = $builds[$name]
    $work = Join-Path ([IO.Path]::GetTempPath()) "brls-ffmpeg-$name"
    $zip = Join-Path $work $asset
    if (Test-Path $work) { Remove-Item -Recurse -Force $work }
    New-Item -ItemType Directory -Path $work | Out-Null

    Write-Host "Downloading $asset..."
    Invoke-WebRequest -Uri "https://github.com/BtbN/FFmpeg-Builds/releases/download/latest/$asset" -OutFile $zip
    Expand-Archive -Path $zip -DestinationPath $work -Force

    $out = Join-Path $Target $name
    New-Item -ItemType Directory -Path $out -Force | Out-Null
    $bin = Get-ChildItem -Path $work -Recurse -Directory -Filter bin | Select-Object -First 1
    Get-ChildItem -Path $bin.FullName -File | Where-Object { $stem = $_.Name -replace '^(lib)?([a-z]+)[-.].*$', '$2'; $keep -contains $stem } |
        Copy-Item -Destination $out
    Get-ChildItem -Path $work -Recurse -File -Filter 'LICENSE*' | Select-Object -First 1 | Copy-Item -Destination (Join-Path $out 'LICENSE.txt')

    Remove-Item -Recurse -Force $work
    Write-Host "  -> $out"
}

Write-Host "Done. Point the game's Dependencies/Native/FFmpeg at $Target (or set BOREALISE_FFMPEG) and ship LICENSE.txt with it."
