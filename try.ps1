# Everything to make games with: the .NET 10 SDK, Borealise.Engine with its editor and brls, and the Borealise World Kit.
#
#   irm https://borealise.app/install.ps1 | iex
#   & ([scriptblock]::Create((irm https://borealise.app/install.ps1))) -Kit       only the world kit (no .NET needed)
#   & ([scriptblock]::Create((irm https://borealise.app/install.ps1))) -Engine    only the engine and .NET
#   & ([scriptblock]::Create((irm https://borealise.app/install.ps1))) -Remove    takes both away again, never your projects
#
# It installs for you alone, in %LOCALAPPDATA%\Programs\Borealise Tools. Only Microsoft's .NET installer, when the SDK is
# missing, asks for administrator rights. Run it again to update.
param([switch] $Kit, [switch] $Engine, [switch] $Remove)

& {
    param($onlyKit, $onlyEngine, $remove)
    $ErrorActionPreference = 'Stop'
    $ProgressPreference = 'SilentlyContinue' # Windows PowerShell downloads many times slower with its progress bar
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
    if (-not [Environment]::Is64BitOperatingSystem) { throw 'There are builds for 64-bit Windows only.' }
    if (-not $env:LOCALAPPDATA) { throw 'LOCALAPPDATA is not set: this script is for Windows.' }

    $parts = @(
        @{ Name = 'world-kit'; Version = '0.1.2'; Url = 'https://build.borealise.app/downloads/world-kit/0.1.2/borealise-world-kit-windows.zip'; Sha = 'c74d0d42b86e2e614aaed7d75c5acd2b4fadcff80d6ebafa39930b7c90c20819'; Title = 'Borealise World Kit'; Program = 'borealise.exe'; Command = '' }
        @{ Name = 'engine'; Version = '1.2412.702.233'; Url = 'https://github.com/Borealise-Media-Platforms/engine/releases/download/v1.2412.702.233/Borealise.Engine-1.2412.702.233-win-x64.zip'; Sha = 'c8d1add29686989febce5fe0579488c584fbe7dce81616ddc3d25914548cdf0d'; Title = 'Borealise.Engine'; Program = 'Editor\Borealise.Engine.Editor.exe'; Command = '\CLI' }
    )
    if ($onlyKit -and -not $onlyEngine) { $parts = @($parts[0]) }
    if ($onlyEngine -and -not $onlyKit) { $parts = @($parts[1]) }
    $tools = "$env:LOCALAPPDATA\Programs\Borealise Tools"
    $menu = "$([Environment]::GetFolderPath('Programs'))\Borealise Tools"

    # Read and written as they are: %VARIABLES% in the user's PATH have to stay variables.
    function Set-InPath([string] $entry, [bool] $wanted) {
        $key = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey('Environment')
        try {
            $before = [string] $key.GetValue('Path', '', 'DoNotExpandEnvironmentNames')
            $entries = @($before -split ';' | Where-Object { $_ -and $_ -ne $entry })
            if ($wanted) { $entries += $entry }
            $after = $entries -join ';'
            if ($after -ne $before.TrimEnd(';')) {
                $key.SetValue('Path', $after, 'ExpandString')
                # Setting any variable this way tells running programs that the environment changed.
                [Environment]::SetEnvironmentVariable('BOREALISE_INSTALL', '1', 'User')
                [Environment]::SetEnvironmentVariable('BOREALISE_INSTALL', $null, 'User')
            }
        }
        finally { $key.Dispose() }
        if ($wanted -and ($env:Path -split ';') -notcontains $entry) { $env:Path += ";$entry" }
    }

    if ($remove) {
        foreach ($part in $parts) {
            if (-not (Test-Path "$tools\$($part.Name)\.installed")) { Write-Host "$($part.Title) is not installed."; continue }
            Remove-Item "$env:LOCALAPPDATA\Programs\Borealise Tools\$($part.Name)" -Recurse -Force
            if (Test-Path "$menu\$($part.Title).lnk") { Remove-Item "$menu\$($part.Title).lnk" }
            Set-InPath "$tools\$($part.Name)$($part.Command)" $false
            Write-Host "$($part.Title) is gone."
        }
        Write-Host 'Your projects are where they were. .NET stays; remove it in Settings, Apps.'
        return
    }

    New-Item $tools -ItemType Directory -Force | Out-Null
    if ($parts.Name -contains 'engine') {
        $dotnet = "$env:ProgramFiles\dotnet\dotnet.exe" # where Microsoft's installer puts it and programs look for it
        # The engine's programs run on .NET 10 itself, building games needs its SDK or a later one.
        function Get-Sdk {
            if ((Test-Path $dotnet) -and (& $dotnet --list-runtimes | Where-Object { $_ -match '^Microsoft\.NETCore\.App 10\.' })) { & $dotnet --list-sdks | Where-Object { $_ -match '^1\d\.' } }
        }
        $found = Get-Sdk
        if ($found) { Write-Host ".NET SDK: $(@($found)[-1])" }
        else {
            Write-Host "`n==> .NET 10 SDK, from Microsoft. Windows asks whether it may install it."
            $setup = Join-Path ([IO.Path]::GetTempPath()) 'dotnet-sdk-10-win-x64.exe'
            Invoke-WebRequest 'https://aka.ms/dotnet/10.0/dotnet-sdk-win-x64.exe' -OutFile $setup -UseBasicParsing
            $signature = Get-AuthenticodeSignature $setup
            if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch 'O=Microsoft Corporation') { throw "$setup is not signed by Microsoft; not started." }
            # Repair comes second: it brings back files that went missing while Windows still counts .NET as installed.
            foreach ($how in '/install', '/repair') {
                $run = Start-Process $setup -ArgumentList $how, '/passive', '/norestart' -Verb RunAs -Wait -PassThru
                $found = Get-Sdk
                if ($found) { break }
            }
            if (-not $found) { throw "The .NET SDK did not install (code $($run.ExitCode)). Get it from https://dotnet.microsoft.com/download and run this again." }
            if (($env:Path -split ';') -notcontains "$env:ProgramFiles\dotnet") { $env:Path += ";$env:ProgramFiles\dotnet" }
        }
    }

    foreach ($part in $parts) {
        $target = "$tools\$($part.Name)"
        Write-Host "`n==> $($part.Title) $($part.Version)"
        if ((Test-Path "$target\.installed") -and (Get-Content "$target\.installed" -Raw).Trim() -eq "$($part.Version) $($part.Sha)") { Write-Host 'It is here already.' }
        else {
            if ((Test-Path $target) -and -not (Test-Path "$target\.installed")) { throw "$target is not from this script. Move it away first." }
            $work = "$tools\.download"
            if (Test-Path $work) { Remove-Item "$env:LOCALAPPDATA\Programs\Borealise Tools\.download" -Recurse -Force }
            New-Item $work -ItemType Directory | Out-Null
            try {
                Invoke-WebRequest $part.Url -OutFile "$work\package.zip" -UseBasicParsing
                if ((Get-FileHash "$work\package.zip" -Algorithm SHA256).Hash -ne $part.Sha) { throw "$($part.Title): the download is damaged (its checksum is wrong). Try again." }
                Add-Type -AssemblyName System.IO.Compression.FileSystem
                [IO.Compression.ZipFile]::ExtractToDirectory("$work\package.zip", "$work\new")
                $inside = @(Get-ChildItem "$work\new" -Force)
                $from = if ($inside.Count -eq 1 -and $inside[0].PSIsContainer) { $inside[0].FullName } else { "$work\new" }
                Set-Content "$from\.installed" "$($part.Version) $($part.Sha)"
                if (Test-Path $target) {
                    try { Move-Item $target "$work\old" } catch { throw "Close $($part.Title) first: its files are in use." }
                }
                try { Move-Item $from $target }
                catch {
                    if (Test-Path "$work\old") { Move-Item "$work\old" $target }
                    throw
                }
            }
            finally { Remove-Item "$env:LOCALAPPDATA\Programs\Borealise Tools\.download" -Recurse -Force -ErrorAction SilentlyContinue }
        }

        New-Item $menu -ItemType Directory -Force | Out-Null
        $link = (New-Object -ComObject WScript.Shell).CreateShortcut("$menu\$($part.Title).lnk")
        $link.TargetPath = "$target\$($part.Program)"
        $link.WorkingDirectory = [Environment]::GetFolderPath('MyDocuments')
        $link.Save()
        Set-InPath "$target$($part.Command)" $true
    }

    Write-Host "`n==> Done"
    if ($parts.Name -contains 'world-kit') { Write-Host 'Make a world:  Borealise World Kit in your Start menu, or: borealise' }
    if ($parts.Name -contains 'engine') { Write-Host 'Make a game:   Borealise.Engine in your Start menu, or: brls new MyGame' }
    Write-Host 'Guides: https://borealise.app/world-kit/ and https://github.com/Borealise-Media-Platforms/engine/tree/main/docs'
} $Kit $Engine $Remove
