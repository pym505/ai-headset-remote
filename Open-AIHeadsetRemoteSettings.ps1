# Open settings for a source build. Startup is opt-in.
param([string]$Directory=(Join-Path $PSScriptRoot 'bin'))
$ErrorActionPreference='Stop'
$exe=Join-Path $Directory 'AIHeadsetRemote.exe'
if(!(Test-Path -LiteralPath $exe -PathType Leaf)){throw 'Build or extract AIHeadsetRemote.exe first.'}
Write-Output 'Under Options, select Start with Codex and save. Existing tasks from other installations are preserved.'
& $exe --settings
