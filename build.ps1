param([switch]$Test,[switch]$Devices)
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
$files=@("$PSScriptRoot\HeadsetProfile.cs","$PSScriptRoot\HeadsetControl.cs")
& "$fx\csc.exe" @flags /target:winexe @refs "/out:$out\Y3Voice.exe" @files
if($LASTEXITCODE){throw 'Build failed'}
Copy-Item -LiteralPath "$PSScriptRoot\headsets.xml" -Destination $out -Force
if($Test){
    & "$fx\csc.exe" @flags @refs /main:Tests "/out:$out\Tests.exe" @files "$PSScriptRoot\Tests.cs"
    if($LASTEXITCODE){throw 'Test build failed'}
    & "$out\Tests.exe" "$out\headsets.xml"
    if($LASTEXITCODE){throw 'Tests failed'}
}
Write-Output "$out\Y3Voice.exe"
