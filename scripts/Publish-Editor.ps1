# SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
# SPDX-License-Identifier: MIT
#
# Publishes the editor as a clean, game-like layout: Borealise.Engine.Editor.exe at the top with every library tucked into
# Dependencies/Managed and Dependencies/Native, instead of the flat pile a `dotnet build` produces. The editor resolves
# them through DependencyLayout, as an exported game does through HostLayout. On Windows it carries the .NET runtime it
# was built with in Dependencies/Runtime, so it starts without .NET installed (its apphost, and the browser host's and
# crash handler's, look there first); compiling game scripts still needs the .NET SDK.
#
#   scripts\Publish-Editor.ps1 [-Configuration Release] [-Output artifacts\editor] [-NoBuild] [-Runtime win-x64|linux-x64]
#
# -NoBuild publishes the existing build (e.g. after scripts\build.cmd Release), keeping its version stamp.
# -Runtime linux-x64 takes the Linux native libraries (lib*.so) and leaves out the browser host (CefSharp is Windows
# only). Run it on Linux (pwsh): the private runtime and the program that starts the editor are the ones of this machine.

param(
    [string]$Configuration = "Release",
    [string]$Output = "artifacts/editor",
    [switch]$NoBuild,
    [ValidateSet("win-x64", "linux-x64")]
    [string]$Runtime = "win-x64"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root "src/Editor/Borealise.Engine.Editor/Borealise.Engine.Editor.csproj"
$out = if ([IO.Path]::IsPathRooted($Output)) { $Output } else { Join-Path $root $Output }

if (Test-Path $out) { Remove-Item -Recurse -Force $out }
# Portable (no RID): a RID publish duplicates the transitively-referenced versioning tool's apphost. The native
# libraries then sit under runtimes/<rid>/native; the win-x64 ones move into Dependencies/Native below.
dotnet publish $project -c $Configuration -o $out $(if ($NoBuild) { "--no-build" })
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed." }

$managed = Join-Path $out "Dependencies/Managed"
New-Item -ItemType Directory -Force -Path $managed | Out-Null

# Only the managed pile (the mess) moves to Dependencies/Managed; the two executables' entry assemblies stay by their
# .exe. Native libraries at the root are left alone; the package ones come from runtimes/win-x64/native below.
$keepAtRoot = @("Borealise.Engine.Editor.dll", "BRLSCrashHandler.dll")

foreach ($dll in Get-ChildItem -Path $out -Filter *.dll -File) {
    if ($keepAtRoot -contains $dll.Name) { continue }

    $isManaged = $true
    try { [void][System.Reflection.AssemblyName]::GetAssemblyName($dll.FullName) } catch { $isManaged = $false }
    if (-not $isManaged) { continue } # a native library at the root: leave it there

    Move-Item -Force $dll.FullName (Join-Path $managed $dll.Name)
    foreach ($ext in ".pdb", ".xml") {
        $side = [IO.Path]::ChangeExtension($dll.FullName, $ext)
        if (Test-Path $side) { Move-Item -Force $side (Join-Path $managed ([IO.Path]::GetFileName($side))) }
    }
}

# The editor's native libraries for its system go to Dependencies/Native (DependencyLayout preloads them) and the other
# platforms' copies are dropped with the runtimes folder.
$native = Join-Path $out "Dependencies/Native"
$runtimes = Join-Path $out "runtimes"
New-Item -ItemType Directory -Force -Path $native | Out-Null
Get-ChildItem -Path (Join-Path $runtimes "$Runtime/native") -File | Move-Item -Destination $native -Force
Remove-Item -Recurse -Force $runtimes

# The same Windows libraries as in exported games: they need no C++ runtime. Assimp and CefSharp do, see below.
if ($Runtime -eq "win-x64") {
    Get-ChildItem (Join-Path $root "src/Engine/Borealise.Engine.GameHost/Native/win-x64") -Filter *.dll | Copy-Item -Destination $native -Force
}

# The private runtime: the shared framework and hostfxr of the SDK that built the editor, the version its runtime
# config was written for. Copied from the dotnet installation: the portable publish restores no runtime pack.
$dotnet = Get-Item (Get-Command dotnet).Source
$dotnetRoot = Split-Path -Parent $(if ($dotnet.LinkTarget) { $dotnet.ResolveLinkTarget($true).FullName } else { $dotnet.FullName }) # /usr/bin/dotnet is a link on Linux
$framework = (Get-Content (Join-Path $out "Borealise.Engine.Editor.runtimeconfig.json") -Raw | ConvertFrom-Json).runtimeOptions.framework
$runtimeVersion = (dotnet --list-runtimes | Where-Object { $_ -like "$($framework.name) *" } | ForEach-Object { ($_ -split " ")[1] } |
    Where-Object { $_ -like "$(([version]($framework.version -replace '-.*$', '')).ToString(2)).*" } |
    Sort-Object { [version]($_ -replace '-.*$', '') }, { $_ -notlike "*-*" } | Select-Object -Last 1)
if (-not $runtimeVersion) { throw "No $($framework.name) $($framework.version) runtime installed to ship with the editor." }
$privateRuntime = Join-Path $out "Dependencies/Runtime"
Copy-Item -Recurse (Join-Path $dotnetRoot "shared/$($framework.name)/$runtimeVersion") (New-Item -ItemType Directory -Force -Path (Join-Path $privateRuntime "shared/$($framework.name)")).FullName
Copy-Item -Recurse (Join-Path $dotnetRoot "host/fxr/$runtimeVersion") (New-Item -ItemType Directory -Force -Path (Join-Path $privateRuntime "host/fxr")).FullName

if ($Runtime -ne "win-x64") {
    if ($IsWindows -or $PSVersionTable.PSEdition -eq "Desktop") { throw "Publish the Linux editor on Linux: its runtime and the program that starts it are this machine's." }
    # No browser host on Linux: the rest of this script packages CEF.
    Get-ChildItem -Path $out -Filter *.deps.json -File | Remove-Item -Force
    Get-ChildItem -Path $out, $managed -Filter "Borealise.Engine.Versioning.*" -File -ErrorAction SilentlyContinue | Where-Object { $_.Name -ne "Borealise.Engine.Versioning.dll" } | Remove-Item -Force # the library stays: making a project and exporting use it
    Remove-Item -Force (Join-Path $out "discord_partner_sdk.dll") -ErrorAction SilentlyContinue
    Write-Host "Clean editor published to $out"
    Write-Host "  Run: $(Join-Path $out "Borealise.Engine.Editor") <project>"
    return
}

# The browser host (BRLSBrowserHost.exe, CEF) in an exported game's layout (GamePackager.PublishBrowserHostAsync):
# the exe next to the editor's, CefSharp in Dependencies/Managed, CEF in Dependencies/Native/Chromium (a folder of its
# own: DependencyLayout preloads only the top of Dependencies/Native). BrowserService finds it next to the editor.

# A C++/CLI (mixed-mode) assembly: its CLR header lacks the ILOnly flag, as GamePackager.IsMixedMode checks. Read by
# hand: Windows PowerShell has no System.Reflection.Metadata.
function Test-MixedMode([string]$path) {
    $b = [IO.File]::ReadAllBytes($path)
    $pe = [BitConverter]::ToInt32($b, 0x3C)
    $optional = $pe + 24
    $directories = $optional + $(if ([BitConverter]::ToUInt16($b, $optional) -eq 0x20B) { 112 } else { 96 })
    $clr = [BitConverter]::ToUInt32($b, $directories + 14 * 8) # data directory 14: the CLR header
    $sections = $optional + [BitConverter]::ToUInt16($b, $pe + 20)
    for ($i = 0; $i -lt [BitConverter]::ToUInt16($b, $pe + 6); $i++) {
        $s = $sections + 40 * $i
        $va = [BitConverter]::ToUInt32($b, $s + 12)
        if ($clr -ge $va -and $clr -lt $va + [BitConverter]::ToUInt32($b, $s + 8)) {
            $flags = [BitConverter]::ToUInt32($b, $clr - $va + [BitConverter]::ToUInt32($b, $s + 20) + 16)
            return ($flags -band 1) -eq 0 # COMIMAGE_FLAGS_ILONLY
        }
    }
    return $false
}

$browserHost = Join-Path ([IO.Path]::GetTempPath()) "brls-editor-browser-host"
if (Test-Path $browserHost) { Remove-Item -Recurse -Force $browserHost }
dotnet publish (Join-Path $root "src/Engine/Borealise.Engine.Browser.Host/Borealise.Engine.Browser.Host.csproj") -c $Configuration -o $browserHost $(if ($NoBuild) { "--no-build" })
if ($LASTEXITCODE -ne 0) { throw "dotnet publish of the browser host failed." }

# CEF's Vulkan loader and SwiftShader stay out (a vulkan-1.dll there could stand in for the system's), as in games.
$browserExcluded = @("vulkan-1.dll", "vk_swiftshader.dll", "vk_swiftshader_icd.json", "CefSharp.BrowserSubprocess.exe", "CefSharp.BrowserSubprocess.dll", "CefSharp.BrowserSubprocess.runtimeconfig.json")
$chromium = Join-Path $native "Chromium"
foreach ($file in Get-ChildItem -Path $browserHost -File -Recurse) {
    $relative = $file.FullName.Substring($browserHost.TrimEnd('\', '/').Length + 1)
    $name = $file.Name
    if ($browserExcluded -contains $name -or $name -like "*.deps.json" -or $name -like "*.pdb" -or $name -like "*.xml") { continue }

    $isManaged = $true
    try { [void][System.Reflection.AssemblyName]::GetAssemblyName($file.FullName) } catch { $isManaged = $false }
    if ($name -like "BRLSBrowserHost.*" -and $relative -notmatch '[\\/]') {
        $target = Join-Path $out $name
    }
    # CEF's files and CefSharp's C++/CLI assemblies, which need Ijwhost.dll beside them.
    elseif ($relative -match '[\\/]' -or $name -notlike "*.dll" -or -not $isManaged -or (Test-MixedMode $file.FullName)) {
        $target = Join-Path $chromium $relative
    }
    else {
        $target = Join-Path $managed $name
        if (Test-Path $target) { continue } # the editor ships it already (Newtonsoft.Json, the protocol)
    }

    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $target) | Out-Null
    Copy-Item -Force $file.FullName $target
}
Remove-Item -Recurse -Force $browserHost

& (Join-Path $PSScriptRoot "Copy-VisualCppRuntime.ps1") -Folder $native, $chromium

# Without a deps.json the host resolves the app's managed assemblies through DependencyLayout (and the crash handler
# through its own resolver).
Get-ChildItem -Path $out -Filter *.deps.json -File | Remove-Item -Force

# The versioning build tool is dragged in transitively but is not a runtime dependency; drop it from the clean output.
Get-ChildItem -Path $out, $managed -Filter "Borealise.Engine.Versioning.*" -File -ErrorAction SilentlyContinue | Where-Object { $_.Name -ne "Borealise.Engine.Versioning.dll" } | Remove-Item -Force # the library stays: making a project and exporting use it

$exe = Join-Path $out "Borealise.Engine.Editor.exe"
Write-Host "Clean editor published to $out"
Write-Host "  Run: `"$exe`" <project>"
