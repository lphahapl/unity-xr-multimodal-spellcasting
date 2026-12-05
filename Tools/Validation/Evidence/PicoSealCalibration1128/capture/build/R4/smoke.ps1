param([switch]$CameraCheck)
$ErrorActionPreference='Stop'
$gameRoot='D:/UnityProjects/NarutoVR-PICO'
$captureDir="$gameRoot/Tools/Validation/Evidence/PicoSealCalibration1128/capture"
$workRoot="$gameRoot/Library/SealCalibration1128"
$project="$workRoot/CaptureProject"
$labRel='Assets/scripts/logic/SealLab/SealLab.cs'
$qaScript="$project/Assets/scripts/logic/Editor/Environment/CaptureDiskSmoke.cs"
$exportLog=if(Test-Path -LiteralPath "D:/UnityProjects/NarutoVR-PICO/Library/SealCalibration1128/R4/logs/unity.log"){"D:/UnityProjects/NarutoVR-PICO/Library/SealCalibration1128/R4/logs/unity.log"}else{"$workRoot/logs/unity.log"}
if(!(Select-String -LiteralPath $exportLog -Quiet -SimpleMatch -Pattern 'SEAL_CAPTURE_EXPORT_PASS')){throw 'Require completed Unity Android export before Editor-only fixture'}
if((Get-FileHash "$gameRoot/$labRel").Hash -ne (Get-FileHash "$project/$labRel").Hash){throw 'Unexpected lab baseline'}
$env:SEAL_CAPTURE_EDITOR_OUTPUT="D:/UnityProjects/NarutoVR-PICO/Library/SealCalibration1128/R4/synthetic-disk-smoke"
New-Item -ItemType Directory -Force $env:SEAL_CAPTURE_EDITOR_OUTPUT|Out-Null
$env:SEAL_CAPTURE_EDITOR_DATA="$workRoot/R4/probe-config"
$qaLog="$workRoot/R4/logs/disk-smoke.log"
$passMarker='CAPTURE_DISK_SMOKE_PASS'
$env:R4_SHORT_CHECK='0'
if($CameraCheck){
  $env:SEAL_CAPTURE_EDITOR_OUTPUT="$workRoot/R4/synthetic-short"
  $env:SEAL_CAPTURE_EDITOR_DATA="$workRoot/R4/short-config"
  $qaLog="$workRoot/R4/logs/short-smoke.log"
  $passMarker='CAPTURE_SHORT_SMOKE_PASS'
  $env:R4_SHORT_CHECK='1'
  New-Item -ItemType Directory -Force $env:SEAL_CAPTURE_EDITOR_DATA,$env:SEAL_CAPTURE_EDITOR_OUTPUT |Out-Null
  Set-Content "$env:SEAL_CAPTURE_EDITOR_DATA/seal-rgb-smoke.once" 'isolated editor fixture' -Encoding utf8
} else {
  New-Item -ItemType Directory -Force $env:SEAL_CAPTURE_EDITOR_DATA|Out-Null
  Copy-Item "$captureDir/plans/五印三人.json" "$env:SEAL_CAPTURE_EDITOR_DATA/seal-capture-plan.json" -Force
}
$env:ADB_SERVER_SOCKET='tcp:127.0.0.1:38484'
$env:ANDROID_ADB_SERVER_PORT='38484'
$env:ANDROID_ADB_SERVER_ADDRESS='127.0.0.1'
$env:ANDROID_SERIAL='no-physical-device'
$env:XR_RUNTIME_JSON="$workRoot/no-runtime.json"
$env:GRADLE_USER_HOME="$workRoot/gradle"
$env:TEMP="$workRoot/tmp"
$env:TMP=$env:TEMP
$env:TMPDIR=$env:TMP
$env:BEE_CACHE_DIRECTORY="$workRoot/bee"
$env:ANDROID_USER_HOME="$workRoot/android"
$env:ANDROID_PREFS_ROOT="$workRoot/android"
$env:UPM_CACHE_ROOT="$workRoot/upm"
$env:UPM_LOG_PATH="$workRoot/upm-qa.log"
$env:DOTNET_CLI_HOME="$workRoot/dotnet"
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:GIT_CONFIG_GLOBAL="$workRoot/empty-git.config"
$env:ALLUSERSPROFILE=$env:ProgramData
$lab=Get-Content "$project/$labRel" -Encoding utf8 -Raw
$old='public string RecordingDirectory => Path.Combine(Application.persistentDataPath, "SealRecordings");'
if(!$lab.Contains($old)){throw 'Cannot redirect Editor output'}
$replacement='public string RecordingDirectory => System.Environment.GetEnvironmentVariable("SEAL_CAPTURE_EDITOR_OUTPUT");'
$stub=Start-Process python -ArgumentList @("$captureDir/build/empty-device-endpoint.py",'38484') -WindowStyle Hidden -RedirectStandardOutput "D:/UnityProjects/NarutoVR-PICO/Library/SealCalibration1128/R4/logs/qa-empty-endpoint.log" -PassThru
try {
  Start-Sleep -Milliseconds 550
  if($stub.HasExited){throw 'Empty endpoint unavailable'}
  $lab.Replace($old,$replacement) | Set-Content "$project/$labRel" -Encoding utf8
  $runtimeRel="Assets/scripts/logic/SealLab/SealCalibrationSession.cs"
  $guideSource="$captureDir/source/R4/SealCalibrationSession.cs"
  $source=Get-Content -Raw -Encoding utf8 "$project/$runtimeRel"
  $priorConfig='Application.persistentDataPath'
  if(!$source.Contains($priorConfig) -or (Get-FileHash "$project/$runtimeRel").Hash -ne (Get-FileHash $guideSource).Hash){throw 'Unexpected R3 in-test configuration'}
  $newConfig='System.Environment.GetEnvironmentVariable("SEAL_CAPTURE_EDITOR_DATA")'
  $env:SEAL_CAPTURE_EDITOR_PLAN="$workRoot/R4/probe-config/seal-capture-plan.json"
  [IO.File]::WriteAllText("$project/$runtimeRel",$source.Replace($priorConfig,$newConfig))
  Copy-Item "$captureDir/build/R4/CaptureDiskSmoke.cs" $qaScript -Force
  $proc=Start-Process 'D:/unity_hub/6000.3.10f1/Editor/Unity.exe' -ArgumentList @('-batchmode','-nographics','-projectPath',$project,'-buildTarget','Android','-executeMethod','CaptureDiskSmoke.Run','-logFile',$qaLog) -WindowStyle Hidden -PassThru
  if(!$proc.WaitForExit(540000)){ $proc.Kill($true);throw 'Disk smoke timed out'}
  if($proc.ExitCode -ne 0 -or !(Select-String -LiteralPath $qaLog -Pattern $passMarker -Quiet)){throw 'Disk smoke failed'}
} finally {
  if($guideSource -and $runtimeRel){Copy-Item $guideSource "$project/$runtimeRel" -Force}
  Copy-Item "$gameRoot/$labRel" "$project/$labRel" -Force
  if(!$stub.HasExited){$stub.Kill()}
}



