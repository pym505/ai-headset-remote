param([string]$Directory=(Join-Path $PSScriptRoot 'bin'))
$dir=(Resolve-Path -LiteralPath $Directory -ErrorAction Stop).Path
foreach($file in 'Y3Voice.exe','headsets.xml'){
    if(!(Test-Path -LiteralPath (Join-Path $dir $file) -PathType Leaf)){throw "Missing $file"}
}
$ErrorActionPreference='Stop'
$name='Y3Voice-On-Codex'
$channel='Microsoft-Windows-AppModel-Runtime/Admin'
$filter="*[System[EventID=201] and EventData[Data[@Name='ApplicationName']='OpenAI.Codex_2p2nqsd0c76g0!App' and Data[@Name='ImageName']='ChatGPT.exe']]"
$svc=New-Object -ComObject Schedule.Service
$svc.Connect()
$root=$svc.GetFolder('\')
if(@($root.GetTasks(1)|Where-Object {$_.Name -eq $name}).Count -ne 0){throw "task exists"}
$def=$svc.NewTask(0)
$def.RegistrationInfo.Description='Codex 실행 시 현재 사용자 세션에서 Y3Voice 시작'
$account=[Security.Principal.WindowsIdentity]::GetCurrent().Name
$def.Principal.UserId=$account
$def.Principal.LogonType=3
$def.Principal.RunLevel=0
$def.Settings.DisallowStartIfOnBatteries=$false
$def.Settings.StopIfGoingOnBatteries=$false
$def.Settings.ExecutionTimeLimit='PT0S'
$def.Settings.MultipleInstances=2
$tr=$def.Triggers.Create(0)
$tr.Subscription="<QueryList><Query Id='0' Path='$channel'><Select Path='$channel'>$filter</Select></Query></QueryList>"
$action=$def.Actions.Create(0)
$action.Path="$dir\Y3Voice.exe"
$action.WorkingDirectory=$dir
$task=$root.RegisterTaskDefinition($name,$def,2,$account,$null,3)
$task|Select-Object Name,State,Enabled
