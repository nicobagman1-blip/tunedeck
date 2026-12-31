<#
.SYNOPSIS
  Installs, starts, updates and uninstalls TuneDeck Player on a Windows build machine.
.DESCRIPTION
  For CI only: it uninstalls the player and writes to its data folder.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Setup)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if (-not $env:CI) { throw 'This test uninstalls TuneDeck Player, so it runs only in CI.' }

function Assert([bool]$Condition, [string]$What) {
    if (-not $Condition) { throw "Failed: $What" }
    Write-Output "ok: $What"
}

function Install {
    $run = Start-Process $Setup -ArgumentList '/S' -Wait -PassThru
    Assert ($run.ExitCode -eq 0) 'setup finishes'
}

$app = Join-Path $env:LOCALAPPDATA 'Programs\TuneDeckPlayer'
$data = Join-Path $env:LOCALAPPDATA 'TuneDeckPlayer'
$menu = Join-Path ([Environment]::GetFolderPath('Programs')) 'TuneDeck Player.lnk'
$desktop = Join-Path ([Environment]::GetFolderPath('Desktop')) 'TuneDeck Player.lnk'
$key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\TuneDeckPlayer'

Install
foreach ($name in 'index.html', 'player.css', 'library.js', 'app.js', 'player.ico') {
    Assert (Test-Path (Join-Path $app $name)) "$name is installed"
}
Assert ((Test-Path $menu) -and (Test-Path $desktop)) 'both shortcuts exist'
Assert ((Get-ItemProperty $key).DisplayName -eq 'TuneDeck Player') 'it is listed under installed apps'

# Start it exactly as the shortcut does, plus a port to look inside the window.
$link = (New-Object -ComObject WScript.Shell).CreateShortcut($desktop)
Write-Output "$($link.TargetPath) $($link.Arguments)"
Start-Process $link.TargetPath -ArgumentList "$($link.Arguments) --remote-debugging-port=9333"
$page = $null
foreach ($try in 1..30) {
    Start-Sleep -Seconds 1
    try { $page = Invoke-RestMethod 'http://127.0.0.1:9333/json' | Where-Object { $_.url -like '*TuneDeckPlayer/index.html' } } catch { continue }
    if ($page -and $page.title -eq 'TuneDeck Player') { break }
}
Assert ($null -ne $page -and $page.title -eq 'TuneDeck Player') 'the shortcut opens the player'
Assert (Test-Path $data) 'the player keeps its own browser data'
Get-CimInstance Win32_Process -Filter "Name = 'msedge.exe'" |
    Where-Object { $_.CommandLine -like '*TuneDeckPlayer*' } |
    ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }

$mark = Join-Path $data 'mark.txt'
$other = Join-Path $app 'not-ours.txt'
Set-Content $mark 'x'
Set-Content $other 'x'
Install
Assert (Test-Path $mark) 'an update keeps the songs'

Start-Process (Join-Path $app 'uninstall.exe') -ArgumentList '/S' -Wait
foreach ($try in 1..20) { if (-not (Test-Path $key)) { break }; Start-Sleep -Seconds 1 }
Assert (-not (Test-Path $key)) 'it is gone from installed apps'
Assert (-not ((Test-Path $menu) -or (Test-Path $desktop))) 'the shortcuts are gone'
Assert (-not (Test-Path (Join-Path $app 'index.html'))) 'the program files are gone'
Assert (Test-Path $other) 'a file that is not the player''s stays'
Assert (Test-Path $mark) 'a silent uninstall keeps the songs'
