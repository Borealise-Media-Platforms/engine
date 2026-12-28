# SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
# SPDX-License-Identifier: MIT
#
# Assembles an installed engine: a release without sources (docs/build-system/building.md, "Installed engine").
#
#   Editor/              the editor in its clean layout (scripts/Publish-Editor.ps1), with the browser host
#   CLI/                 brls
#   Engine/version.json  the version this engine was built as; marks the folder as an installed engine
#   Engine/Packages/     the engine's libraries and Borealise.Engine.Sdk as NuGet packages (game hosts and game scripts)
#   Engine/GameHost/     the game host's startup project, built per game from those packages (name, keys, modules)
#   Engine/GameHost.Android/  the Android host's startup project, the same way (builds need: brls tools android)
#   Engine/WebHost/      the browser host's startup project, the same way, with the bundled page and script in site/
#   Engine/CrashHandler/ BRLSCrashHandler, published: jit/ (framework-dependent) and aot/ (native)
#   Engine/BrowserHost/  BRLSBrowserHost with CEF, published with a private runtime (used by AOT games)
#   templates/           project templates (brls new, the Project Hub)
#
# Run after a pipeline build (scripts\build.cmd Release): everything is the build's output, stamped with its version.
#
#   scripts\Package-Release.ps1 [-Output artifacts\release] [-Zip]
#
# On Linux (pwsh, after scripts/build.sh Release) it makes the linux-x64 one: no browser host, the crash handler for JIT
# games only (an AOT one needs clang), a .tar.gz, and install.sh, which adds the editor to the desktop's menu.

param(
    [string]$Output = "artifacts/release",
    [switch]$Zip
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$out = if ([IO.Path]::IsPathRooted($Output)) { $Output } else { Join-Path $root $Output }
$configuration = "Release"

$session = Join-Path $root "artifacts/version/last-build"
if (-not (Test-Path (Join-Path $session "version.json"))) { throw "No pipeline build to package: run scripts\build.cmd Release first (artifacts/version/last-build)." }
$info = Get-Content (Join-Path $session "version.json") -Raw | ConvertFrom-Json
$version = if ($info.prerelease) { "$($info.fileVersion)-$($info.prerelease)" } else { $info.fileVersion } # EngineBuildInfo.PackageVersion
$linux = $IsLinux -eq $true # Windows PowerShell does not know the variable
$runtime = if ($linux) { "linux-x64" } else { "win-x64" }
$name = "Borealise.Engine-$($info.version)-$runtime"
$stage = Join-Path $out $name
if (Test-Path $stage) { Remove-Item -Recurse -Force $stage }
New-Item -ItemType Directory -Force -Path $stage | Out-Null
$work = Join-Path ([IO.Path]::GetTempPath()) "brls-release-$([Guid]::NewGuid().ToString('N'))"

function Invoke-Dotnet {
    & dotnet @args -nologo -v:q
    if ($LASTEXITCODE -ne 0) { throw "dotnet $($args[0]) $($args[1]) failed." }
}

# Editor and CLI: the tested build, not rebuilt.
& (Join-Path $PSScriptRoot "Publish-Editor.ps1") -Configuration $configuration -Output (Join-Path $stage "Editor") -NoBuild -Runtime $runtime
Invoke-Dotnet publish (Join-Path $root "src/Tooling/Borealise.Engine.CLI/Borealise.Engine.CLI.csproj") -c $configuration --no-build -o (Join-Path $stage "CLI")
# The packages bring native libraries for every system; brls runs on this one.
Get-ChildItem (Join-Path $stage "CLI/runtimes") -Directory | Where-Object { $_.Name -notin $runtime, "linux", "unix", "win", "any" } | Remove-Item -Recurse -Force

if (-not $linux) {
    $cliNative = Join-Path $stage "CLI/runtimes/win-x64/native"
    Get-ChildItem (Join-Path $root "src/Engine/Borealise.Engine.GameHost/Native/win-x64") -Filter *.dll | Copy-Item -Destination $cliNative -Force
    & (Join-Path $PSScriptRoot "Copy-VisualCppRuntime.ps1") -Folder $cliNative # Assimp, for importing models
}

$engine = Join-Path $stage "Engine"
$packages = Join-Path $engine "Packages"
New-Item -ItemType Directory -Force -Path $packages | Out-Null
Copy-Item (Join-Path $session "version.json") (Join-Path $engine "version.json")

# The engine's libraries as packages: their package dependencies bring the native libraries (GLFW, OpenAL, VMA, ...).
# The executables (game hosts, crash handler, browser host) are not libraries: they ship below.
$executables = @("Borealise.Engine.GameHost", "Borealise.Engine.GameHost.Android", "Borealise.Engine.CrashHandler", "Borealise.Engine.Browser.Host", "Borealise.Engine.WebHost")
$libraries = Get-ChildItem -Path (Join-Path $root "src/Engine") -Directory | Where-Object { $executables -notcontains $_.Name }
foreach ($library in $libraries) {
    Invoke-Dotnet pack (Join-Path $library.FullName "$($library.Name).csproj") -c $configuration --no-build -o $packages "-p:PackageVersion=$version" "-p:BrlsVersionSession=$session"
}
Invoke-Dotnet pack (Join-Path $root "src/Sdk/Borealise.Engine.Sdk/Borealise.Engine.Sdk.csproj") -c $configuration --no-build -o $packages "-p:PackageVersion=$version" "-p:BrlsVersionSession=$session"

# The game host's startup project, built per game from the packages (BrlsEnginePackages; see its csproj).
$gameHost = Join-Path $engine "GameHost"
New-Item -ItemType Directory -Force -Path $gameHost | Out-Null
Get-ChildItem -Path (Join-Path $root "src/Engine/Borealise.Engine.GameHost") -File | Where-Object { $_.Extension -in ".cs", ".csproj", ".props", ".manifest" } | Copy-Item -Destination $gameHost
# Windows libraries for the games, which need no C++ runtime (their README.md): on Linux too, it exports for Windows.
Copy-Item -Recurse (Join-Path $root "src/Engine/Borealise.Engine.GameHost/Native") (Join-Path $gameHost "Native")
# The browser host the same way. Its page and script are bundled already, so browser builds need no Node.js there.
$webHost = Join-Path $engine "WebHost"
New-Item -ItemType Directory -Force -Path (Join-Path $webHost "site") | Out-Null
Get-ChildItem -Path (Join-Path $root "src/Engine/Borealise.Engine.WebHost") -File | Where-Object { $_.Extension -in ".cs", ".csproj" } | Copy-Item -Destination $webHost
$page = @(Get-ChildItem -Path (Join-Path $root "web/dist") -File | Where-Object { $_.Name -eq "index.html" -or $_.Name -like "brls.*.js" })
if ($page.Count -ne 2) { throw "web/dist should hold index.html and one brls.<hash>.js, found $($page.Count) file(s): run the pipeline build first." }
$page | Copy-Item -Destination (Join-Path $webHost "site")
# The Android host the same way, with its own native libraries.
$androidHost = Join-Path $engine "GameHost.Android"
New-Item -ItemType Directory -Force -Path $androidHost | Out-Null
Get-ChildItem -Path (Join-Path $root "src/Engine/Borealise.Engine.GameHost.Android") -File | Where-Object { $_.Extension -in ".cs", ".csproj", ".xml" } | Copy-Item -Destination $androidHost
Copy-Item -Recurse (Join-Path $root "src/Engine/Borealise.Engine.GameHost.Android/Native") (Join-Path $androidHost "Native")
Set-Content -Encoding utf8 -Path (Join-Path $engine "Directory.Build.props") -Value @"
<Project>
  <!-- An installed Borealise.Engine $($info.version): the game host builds from the engine's packages in Packages/. -->
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <LangVersion>latest</LangVersion>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <BrlsEnginePackages>true</BrlsEnginePackages>
    <Version>$version</Version>
  </PropertyGroup>
  <!-- OpenAL Soft's Linux libraries resolve for Android's runtime ids too and cannot load there: GameHost.Android/Native has the right ones. -->
  <ItemGroup Condition="'`$(BrlsTarget)' == 'android'">
    <PackageReference Include="Silk.NET.OpenAL.Soft.Native" ExcludeAssets="all" />
  </ItemGroup>
</Project>
"@
$engineVersions = ($libraries | ForEach-Object { "    <PackageVersion Include=`"$($_.Name)`" Version=`"$version`" />" }) -join "`n"
$centralVersions = (Get-Content (Join-Path $root "Directory.Packages.props") -Raw) -replace '</Project>\s*$', "  <ItemGroup>`n    <!-- The installed engine's own packages (Packages/). -->`n$engineVersions`n  </ItemGroup>`n</Project>`n"
Set-Content -Encoding utf8 -Path (Join-Path $engine "Directory.Packages.props") -Value $centralVersions
Set-Content -Encoding utf8 -Path (Join-Path $engine "NuGet.config") -Value @"
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
    <add key="Borealise.Engine" value="Packages" />
  </packageSources>
</configuration>
"@

# Executables that games ship as they are (GamePackager copies them into each game).
$crashHandler = Join-Path $root "src/Engine/Borealise.Engine.CrashHandler/Borealise.Engine.CrashHandler.csproj"
$common = @("-c", $configuration, "-r", $runtime, "-p:DebugType=none", "-p:Deterministic=true", "-p:ContinuousIntegrationBuild=true", "-p:BrlsVersionSession=$session")
Invoke-Dotnet publish $crashHandler @common --self-contained false -o (Join-Path $engine "CrashHandler/jit") --artifacts-path (Join-Path $work "crash-jit")
if (-not $linux) {
    # .NET 10 does not trim (AOT) a framework-dependent app: NETSDK1102.
    Invoke-Dotnet publish $crashHandler @common --self-contained true -o (Join-Path $engine "CrashHandler/aot") --artifacts-path (Join-Path $work "crash-aot") "-p:PublishAot=true" "-p:TreatWarningsAsErrors=false"
    Invoke-Dotnet publish (Join-Path $root "src/Engine/Borealise.Engine.Browser.Host/Borealise.Engine.Browser.Host.csproj") @common --self-contained false -o (Join-Path $engine "BrowserHost") --artifacts-path (Join-Path $work "browser") "-p:BrlsPrivateRuntime=true"
}
Get-ChildItem -Path $engine -Recurse -Filter *.pdb | Remove-Item -Force

Copy-Item -Recurse (Join-Path $root "templates") (Join-Path $stage "templates")
Copy-Item (Join-Path $root "LICENSE") $stage
if ($linux) {
    foreach ($file in "install.sh", "borealise-engine.desktop") { Copy-Item (Join-Path $PSScriptRoot "linux/$file") $stage }
    Copy-Item (Join-Path $root "docs/images/brlsengine-icon.png") (Join-Path $stage "borealise-engine.png")
    Set-Content -Encoding utf8NoBOM -Path (Join-Path $stage "README.md") -Value @"
# Borealise.Engine $($info.version)

- ``Editor/Borealise.Engine.Editor``: the editor (Project Hub without a project).
- ``CLI/brls``: the command line (``brls new``, ``brls build``, ``brls run``).
- ``./install.sh``: puts the editor in your desktop's menu and ``brls`` in ~/.local/bin, for you alone; ``./install.sh --remove``
  takes both away. Leave this folder where it is afterwards.

You need a graphics driver with Vulkan 1.3 or OpenGL 3.3, and X11 or XWayland. The editor carries its .NET runtime; playing and exporting
need the .NET 10 SDK: game scripts and the game's program are compiled then. The embedded browser is for Windows only.

Developed by nikt_ani_nic. Original by norelock and mrmatek11. MIT License (LICENSE).
"@
}
else {
Set-Content -Encoding utf8 -Path (Join-Path $stage "README.md") -Value @"
# Borealise.Engine $($info.version)

- ``Editor\Borealise.Engine.Editor.exe``: the editor (Project Hub without a project).
- ``CLI\brls.exe``: the command line (``brls new``, ``brls build``, ``brls run``); add ``CLI`` to PATH to use it anywhere.

The editor starts without .NET installed (it carries its runtime), but playing and exporting need the .NET 10 SDK:
game scripts and the game executable are compiled then. The engine itself
ships prebuilt in ``Engine`` (no sources).

Developed by nikt_ani_nic. Original by norelock and mrmatek11. MIT License (LICENSE).
"@
}
if (Test-Path $work) { Remove-Item -Recurse -Force $work }

Write-Host "Installed engine assembled in $stage"
if ($Zip -and $linux) {
    $archive = Join-Path $out "$name.tar.gz"
    tar -czf $archive -C $out $name # keeps what is a program
    if ($LASTEXITCODE -ne 0) { throw "Packing $stage failed." }
    Write-Host "  Archive: $archive"
}
elseif ($Zip) {
    $archive = Join-Path $out "$name.zip"
    if (Test-Path $archive) { Remove-Item -Force $archive }
    & "$env:SystemRoot/System32/tar.exe" -a -c -f $archive -C $out $name # Windows bsdtar (zip support), not Git's GNU tar
    if ($LASTEXITCODE -ne 0) { throw "Zipping $stage failed." }
    Write-Host "  Zip: $archive"
}
