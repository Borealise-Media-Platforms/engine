# SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
# SPDX-License-Identifier: MIT
#
# Puts Microsoft's C++ runtime next to the editor's and brls' own native libraries that need it (Assimp, CefSharp), so that
# they work on a Windows without the Visual C++ Redistributable. The files come from this machine's Visual Studio, whose
# licence lets its users hand them out with their program. For our programs only: never into Engine/, from which games of
# people without that licence are made (docs/build-system/building.md, "Platform requirements").
#
#   scripts\Copy-VisualCppRuntime.ps1 -Folder <folder with native libraries> [-Folder ...]

param([Parameter(Mandatory)] [string[]]$Folder)

$ErrorActionPreference = "Stop"
$vswhere = Join-Path ${env:ProgramFiles(x86)} "Microsoft Visual Studio\Installer\vswhere.exe"
$library = if (Test-Path $vswhere) { & $vswhere -latest -products * -find "VC\Redist\MSVC\*\x64\Microsoft.VC*.CRT\msvcp140.dll" | Sort-Object | Select-Object -Last 1 }
if (-not $library) {
    Write-Warning "No Visual Studio with the C++ runtime's files here: model import and the embedded browser will need the Visual C++ Redistributable."
    return
}

foreach ($target in $Folder) {
    foreach ($name in "msvcp140.dll", "vcruntime140.dll", "vcruntime140_1.dll") {
        Copy-Item -Force (Join-Path (Split-Path -Parent $library) $name) $target
    }
}
