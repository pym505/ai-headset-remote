# Compatibility entry point. Registration now requires the user's explicit choice in Settings.
param([string]$Directory=(Join-Path $PSScriptRoot 'bin'))
$ErrorActionPreference='Stop'
$exe=Join-Path $Directory 'CodexHeadsetControl.exe'
if(!(Test-Path -LiteralPath $exe -PathType Leaf)){throw 'Build or extract CodexHeadsetControl.exe first.'}
Write-Output 'Under Options, select Start with Codex and save. Existing tasks from other installations are preserved.'
& $exe --settings
