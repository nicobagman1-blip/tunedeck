<#
.SYNOPSIS
  Builds TuneDeck and installs it for the current user (no admin rights).
.DESCRIPTION
  Publishes a self-contained single-file exe to %LOCALAPPDATA%\Programs\TuneDeck and adds a
  Start menu shortcut. To roll back, check out an earlier tag and run this script again.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

if (Get-Process -Name 'TuneDeck' -ErrorAction SilentlyContinue) {
    throw 'TuneDeck is running. Quit it, then run this script again.'
}

$target = Join-Path $env:LOCALAPPDATA 'Programs\TuneDeck'
$project = Join-Path $PSScriptRoot 'src\TuneDeck.App\TuneDeck.App.csproj'

dotnet publish $project --configuration Release --runtime win-x64 --self-contained true `
    -p:PublishSingleFile=true --output $target --nologo --verbosity quiet
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE." }

$exe = Join-Path $target 'TuneDeck.exe'
if (-not (Test-Path $exe)) { throw "Publish finished but $exe is missing." }

$shortcutPath = Join-Path ([Environment]::GetFolderPath('Programs')) 'TuneDeck.lnk'
$shell = New-Object -ComObject WScript.Shell
$shortcut = $shell.CreateShortcut($shortcutPath)
$shortcut.TargetPath = $exe
$shortcut.WorkingDirectory = $target
$shortcut.Save()

Write-Output "Installed TuneDeck to $target"
