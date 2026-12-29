param([switch]$Test,[switch]$Devices,[switch]$Package)
$ErrorActionPreference='Stop'
if($Devices) {
    $base='HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio'
    foreach($flow in 'Capture','Render') {
        foreach($d in Get-ChildItem "$base\$flow") {
            if($d.GetValue('DeviceState') -ne 1){continue}
            $p=Get-Item "$($d.PSPath)\Properties"
            [pscustomobject]@{Flow=$flow;Name=$p.GetValue('{b3f8fa53-0004-438e-9003-51a46e139bfc},6');Id=$d.PSChildName}
        }
    }
    return
}
$fx="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$lib="${env:ProgramFiles(x86)}\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8\Facades"
$runtime=(Get-ChildItem "$env:windir\Microsoft.NET\assembly\GAC_MSIL\System.Runtime\*\System.Runtime.dll" | Select-Object -First 1).FullName
$kit=Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\UnionMetadata\*\Windows.winmd" |
    Where-Object { $_.Directory.Name -match '^\d+\.\d+\.\d+\.\d+$' } |
    Sort-Object {[version]$_.Directory.Name} -Descending | Select-Object -First 1
if(!$kit){throw 'Windows 10 or 11 SDK is required.'}
$refs=@("/r:$fx\WPF\UIAutomationClient.dll","/r:$fx\WPF\UIAutomationTypes.dll","/r:$fx\WPF\WindowsBase.dll",
    "/r:$runtime","/r:$lib\System.Runtime.InteropServices.WindowsRuntime.dll","/r:$fx\System.Runtime.WindowsRuntime.dll",
    "/r:$($kit.FullName)","/r:$lib\System.Threading.Tasks.dll","/r:$lib\System.Collections.dll")
$out=Join-Path $PSScriptRoot bin
[void][IO.Directory]::CreateDirectory($out)
$flags=@('/nologo','/utf8output','/codepage:65001','/platform:x64')
$files=@("$PSScriptRoot\HeadsetProfile.cs","$PSScriptRoot\HeadsetControl.cs","$PSScriptRoot\SetupForm.cs","$PSScriptRoot\Setup.cs")
& "$fx\csc.exe" @flags /target:winexe @refs "/out:$out\CodexHeadsetControl.exe" @files
if($LASTEXITCODE){throw 'Build failed'}
Copy-Item -LiteralPath "$PSScriptRoot\headsets.xml" -Destination $out -Force
if($Test -or $Package){
    & "$fx\csc.exe" @flags @refs /main:Tests "/out:$out\Tests.exe" @files "$PSScriptRoot\Tests.cs"
    if($LASTEXITCODE){throw 'Test build failed'}
    & "$out\Tests.exe" "$out\headsets.xml"
    if($LASTEXITCODE){throw 'Tests failed'}
}
Write-Output "$out\CodexHeadsetControl.exe"

if($Package){
    # Never archive the working directory, bin directory, or local profiles.
    $dest=Join-Path $PSScriptRoot 'dist'
    [void][IO.Directory]::CreateDirectory($dest)
    $name='Codex-Headset-Control-v0.1.0-win-x64.zip'
    $archive=Join-Path $dest $name
    Add-Type -AssemblyName System.IO.Compression,System.IO.Compression.FileSystem
    $tmp=Join-Path $dest ([IO.Path]::GetRandomFileName())
    try {
        $zip=[IO.Compression.ZipFile]::Open($tmp,'Create')
        try {
            foreach($entry in 'CodexHeadsetControl.exe','headsets.xml','LICENSE','README.md','README.ko.md','README.ja.md','SECURITY.md','CONTRIBUTING.md','docs/demo.gif',
                'docs/setup-device.png','docs/setup-buttons.png','docs/setup-options.png'){
                $from=if($entry -in 'CodexHeadsetControl.exe','headsets.xml'){$out}else{$PSScriptRoot}
                [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,(Join-Path $from $entry),$entry)
            }
        } finally { $zip.Dispose() }
        Copy-Item -LiteralPath $tmp -Destination $archive -Force
    } finally { if(Test-Path -LiteralPath $tmp){Remove-Item -LiteralPath $tmp} }
    ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()+'  '+$name) |
        Set-Content -LiteralPath "$archive.sha256" -Encoding ascii
    Write-Output $archive
}
