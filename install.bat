@echo off
rem HostGuard installer. The PowerShell script at the end of this file does the work; the next line runs it.
powershell -NoProfile -ExecutionPolicy Bypass -Command "$s = [IO.File]::ReadAllText('%~f0'); Invoke-Expression $s.Substring($s.IndexOf('#PS' + 'START') + 9)"
echo.
pause
exit /b

#PSSTART
$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

$Repo = 'aidmet/HostGuard'
$BepInExVersion = '6.0.0-be.793'
$BepInExUrl = 'https://builds.bepinex.dev/projects/bepinex_be/793/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.793%2Bdbc82f0.zip'
$Downloads = @(
    @{ Name = 'HostGuard.dll'; Url = "https://github.com/$Repo/releases/latest/download/HostGuard.dll" }
)

function Ask($question) {
    while ($true) {
        $answer = (Read-Host "$question (Y/N)").Trim().ToUpperInvariant()
        if ($answer -eq 'Y') { return $true }
        if ($answer -eq 'N') { return $false }
    }
}

function Test-GameFolder($path) {
    return $path -and (Test-Path (Join-Path $path 'Among Us.exe')) -and (Test-Path (Join-Path $path 'GameAssembly.dll'))
}

# Steam keeps a list of every library folder in libraryfolders.vdf.
function Find-AmongUs {
    $steam = (Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction SilentlyContinue).SteamPath
    if (-not $steam) { return $null }
    $libraries = @($steam)
    $vdf = Join-Path $steam 'steamapps\libraryfolders.vdf'
    if (Test-Path $vdf) {
        foreach ($match in [regex]::Matches((Get-Content $vdf -Raw), '"path"\s+"([^"]+)"')) {
            $libraries += $match.Groups[1].Value.Replace('\\', '\')
        }
    }
    foreach ($library in ($libraries | Select-Object -Unique)) {
        $candidate = Join-Path $library 'steamapps\common\Among Us'
        if (Test-GameFolder $candidate) { return $candidate }
    }
    return $null
}

Write-Host ''
Write-Host '=== HostGuard installer ===' -ForegroundColor Cyan
Write-Host 'Host-only lobby moderation for Among Us (BepInEx 6).'
Write-Host 'This mod is not affiliated with Among Us or Innersloth LLC.' -ForegroundColor DarkGray
Write-Host ''

# 1. Find the game.
$game = Find-AmongUs
if ($game) {
    Write-Host "Found Among Us (Steam): $game"
    if (-not (Ask 'Install into this folder?')) { $game = $null }
}
while (-not $game) {
    $entered = (Read-Host 'Paste the full path of your Among Us folder (the one with "Among Us.exe"), or leave blank to quit').Trim().Trim('"')
    if (-not $entered) { Write-Host 'Nothing was changed.'; return }
    if (Test-GameFolder $entered) { $game = $entered } else { Write-Host "Among Us.exe wasn't found in that folder." -ForegroundColor Yellow }
}

# 2. The game must be closed so its files can be replaced.
while (Get-Process 'Among Us' -ErrorAction SilentlyContinue) {
    Write-Host 'Among Us is running. Close it first.' -ForegroundColor Yellow
    if (-not (Ask 'Have you closed it?')) { Write-Host 'Nothing was changed.'; return }
}

# 3. Show exactly what will happen and ask once.
$plugins = Join-Path $game 'BepInEx\plugins'
$hasBepInEx = Test-Path (Join-Path $game 'BepInEx\core\BepInEx.Unity.IL2CPP.dll')

Write-Host ''
Write-Host 'This will:' -ForegroundColor Cyan
if ($hasBepInEx) {
    Write-Host "  - Keep your existing BepInEx install"
} else {
    Write-Host "  - Download BepInEx $BepInExVersion (about 33 MB) from builds.bepinex.dev and extract it into:"
    Write-Host "      $game"
}
Write-Host "  - Download HostGuard.dll from github.com/$Repo into:"
Write-Host "      $plugins"
$others = @(Get-ChildItem $plugins -Filter *.dll -ErrorAction SilentlyContinue | Where-Object { $_.Name -notin 'HostGuard.dll', 'Reactor.dll' })
if ($others.Count -gt 0) {
    Write-Host "  Note: other mods are in your plugins folder ($($others.Name -join ', ')). They may conflict with HostGuard." -ForegroundColor Yellow
}

# Older HostGuard versions installed Reactor. Reactor adds mod data to the join message, which gets you kicked
# or banned ("Hacking") when you join other people's lobbies, so offer to remove it.
$reactor = Join-Path $plugins 'Reactor.dll'
$removeReactor = $false
if (Test-Path $reactor) {
    Write-Host ''
    Write-Host '  Reactor.dll is in your plugins folder. HostGuard no longer needs it, and Reactor gets you' -ForegroundColor Yellow
    Write-Host '  kicked or banned when you join other people''s lobbies.' -ForegroundColor Yellow
    if ($others.Count -gt 0) {
        Write-Host '  Your other mods might need Reactor, so only remove it if you know they don''t.' -ForegroundColor Yellow
    }
    $removeReactor = Ask '  Remove Reactor.dll?'
}
Write-Host ''
if (-not (Ask 'Continue?')) { Write-Host 'Nothing was changed.'; return }

# 4. Do it.
$temp = Join-Path ([IO.Path]::GetTempPath()) ('HostGuardInstall_' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temp | Out-Null
try {
    if (-not $hasBepInEx) {
        Write-Host 'Downloading BepInEx...'
        $zip = Join-Path $temp 'BepInEx.zip'
        Invoke-WebRequest $BepInExUrl -OutFile $zip -UseBasicParsing
        Write-Host 'Extracting BepInEx...'
        Expand-Archive $zip -DestinationPath $game -Force
    }

    New-Item -ItemType Directory -Force -Path $plugins | Out-Null
    foreach ($file in $Downloads) {
        Write-Host "Downloading $($file.Name)..."
        $tempFile = Join-Path $temp $file.Name
        Invoke-WebRequest $file.Url -OutFile $tempFile -UseBasicParsing
        Copy-Item $tempFile (Join-Path $plugins $file.Name) -Force
    }

    if ($removeReactor) {
        Remove-Item $reactor -Force
        Write-Host 'Removed Reactor.dll.'
    }
}
catch {
    Write-Host ''
    Write-Host "Install failed: $($_.Exception.Message)" -ForegroundColor Red
    Write-Host 'Check your internet connection and try again.'
    return
}
finally {
    Remove-Item $temp -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Host ''
Write-Host 'HostGuard is installed!' -ForegroundColor Green
if (-not $hasBepInEx) {
    Write-Host 'The first launch takes a few minutes while BepInEx sets itself up. That only happens once.'
}
Write-Host 'Host a lobby and press F3 for the menu, or type /hg in chat for the commands.'
Write-Host 'To turn mods off later, rename or delete winhttp.dll in the Among Us folder.'
