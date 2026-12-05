param([switch]$GradleOnly)
$ErrorActionPreference='Stop'
$projRoot='D:/UnityProjects/NarutoVR-PICO'
$env:AB_WORK="$projRoot/.utmp/SealAB"
$env:AB_EVIDENCE="$projRoot/Tools/Validation/Evidence/PicoRuleABC1129"
$env:AB_CONTROLS="$projRoot/Library/SealCalibration1128/RuleV2Development/artificial"
$kit='D:/unity_hub/6000.3.10f1/Editor'
$android="$kit/Data/PlaybackEngines/AndroidPlayer"
$env:ALLUSERSPROFILE=$env:ProgramData
$env:JAVA_TOOL_OPTIONS='-Dhttps.proxyHost=127.0.0.1 -Dhttps.proxyPort=1 -Dhttp.proxyHost=127.0.0.1 -Dhttp.proxyPort=1 -Dsun.net.client.defaultConnectTimeout=1500 -Dsun.net.client.defaultReadTimeout=3000'
$env:ADB_SERVER_SOCKET='tcp:127.0.0.1:38501'
$env:ANDROID_ADB_SERVER_PORT='38501'
$env:ANDROID_SERIAL='no-physical-device'
$env:ANDROID_ADB_SERVER_ADDRESS='127.0.0.1'
$env:JAVA_HOME="$android/OpenJDK"
$env:GRADLE_USER_HOME="$projRoot/.build-cache/gradle"
$env:ANDROID_USER_HOME="$env:AB_WORK/android"
$env:UPM_LOG_PATH="$env:AB_WORK/upm.log"
$env:BEE_CACHE_DIRECTORY="$projRoot/Library/SealCalibration1128/bee"
$env:TEMP="$env:AB_WORK/tmp"
$env:TMP=$env:TEMP
$env:TMPDIR=$env:TEMP
$env:DOTNET_CLI_HOME="$env:AB_WORK/dotnet"
$env:XR_RUNTIME_JSON="$env:AB_WORK/no-active-runtime.json"
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
New-Item -Type Directory -Force $env:TEMP,$env:ANDROID_USER_HOME|Out-Null
$stub=Start-Process python -ArgumentList @("$projRoot/Tools/Validation/Evidence/PicoSealCalibration1128/capture/build/empty-device-endpoint.py",38501) -WindowStyle Hidden -PassThru
try {
  if(!$GradleOnly){
    $proc=Start-Process "$kit/Unity.exe" -ArgumentList @('-batchmode','-nographics','-projectPath',"$env:AB_WORK/P",'-buildTarget','Android','-job-worker-count','5','-assetImportWorkerCount','2','-executeMethod','RuleABCGameBuild.Run','-logFile',"$env:AB_WORK/unity-abc.log") -WindowStyle Hidden -PassThru
    $proc.WaitForExit()
    if($proc.ExitCode -ne 0 -or !(Select-String -LiteralPath "$env:AB_WORK/unity-abc.log" -Quiet -SimpleMatch 'AB_GAME_EXPORT_OK')){throw "Unity failed: $($proc.ExitCode)"}
  }
  & "$android/OpenJDK/bin/java.exe" -classpath "$android/Tools/gradle/lib/gradle-launcher-8.13.jar" org.gradle.launcher.GradleMain -p "$env:AB_WORK/x" -g $env:GRADLE_USER_HOME --offline --no-daemon --max-workers 6 --console plain :launcher:assembleDebug *> "$env:AB_WORK/gradle-abc.log"
  if($LASTEXITCODE -ne 0){throw "Gradle failed $LASTEXITCODE"}
  $dest="$projRoot/Builds/Pico/NarutoVR-PICO-Game-RuleABC-421b63e.apk"
  Copy-Item -LiteralPath "$env:AB_WORK/x/launcher/build/outputs/apk/debug/launcher-debug.apk" -Destination $dest
  Get-FileHash $dest
} finally { if(!$stub.HasExited) { $stub.Kill() } }
