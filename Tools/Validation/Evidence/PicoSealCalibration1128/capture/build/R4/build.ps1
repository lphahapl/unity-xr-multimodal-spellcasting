param([switch]$ResumeVerifiedExport)
$ErrorActionPreference='Stop'
$captureDir='D:/UnityProjects/NarutoVR-PICO/Tools/Validation/Evidence/PicoSealCalibration1128/capture'
$testProject='D:/UnityProjects/NarutoVR-PICO/Library/SealCalibration1128/CaptureProject'
$editorKit='D:/unity_hub/6000.3.10f1/Editor'
$android="$editorKit/Data/PlaybackEngines/AndroidPlayer"
$env:ADB_SERVER_SOCKET='tcp:127.0.0.1:38483'
$env:ANDROID_ADB_SERVER_PORT='38483'
$env:ANDROID_ADB_SERVER_ADDRESS='127.0.0.1'
$env:ANDROID_SERIAL='no-physical-device'
$env:R4_PACKED_ASSET_PATHS="D:/UnityProjects/NarutoVR-PICO/Library/SealCalibration1128/R4/packed-image-paths.txt"
$env:ALLUSERSPROFILE=$env:ProgramData
$env:GRADLE_USER_HOME="D:/UnityProjects/NarutoVR-PICO/Library/SealCalibration1128/gradle"
$env:SEAL_CAPTURE_EXPORT="D:/UnityProjects/NarutoVR-PICO/Library/SealCalibration1128/x"
$env:XR_RUNTIME_JSON="D:/UnityProjects/NarutoVR-PICO/Library/SealCalibration1128/no-runtime.json"
$env:GIT_CONFIG_GLOBAL='D:/UnityProjects/NarutoVR-PICO/Library/SealCalibration1128/empty-git.config'
$env:JAVA_HOME="$android/OpenJDK"
$privateRoot='D:/UnityProjects/NarutoVR-PICO/Library/SealCalibration1128'
$env:TEMP="$privateRoot/tmp"
$env:TMP="$privateRoot/tmp"
$env:TMPDIR=$env:TMP
$env:BEE_CACHE_DIRECTORY="$privateRoot/bee"
$env:ANDROID_USER_HOME="$privateRoot/android"
Remove-Item Env:ANDROID_PREFS_ROOT -ErrorAction SilentlyContinue
$env:UPM_LOG_PATH="$privateRoot/upm.log"
$env:UPM_CACHE_ROOT="$privateRoot/upm"
$env:DOTNET_CLI_HOME="$privateRoot/dotnet"
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:GIT_OPTIONAL_LOCKS='0'
$env:PYTHONDONTWRITEBYTECODE='1'
$stub=Start-Process python -ArgumentList @("$captureDir/build/empty-device-endpoint.py",38483) -WindowStyle Hidden -RedirectStandardOutput "D:/UnityProjects/NarutoVR-PICO/Library/SealCalibration1128/R4/logs/empty-endpoint.log" -PassThru
try {
  Start-Sleep -Milliseconds 550
  if($stub.HasExited){throw 'private empty device endpoint could not start'}
  if (!$ResumeVerifiedExport) {
  $proc=Start-Process "$editorKit/Unity.exe" -ArgumentList @('-batchmode','-nographics','-projectPath',$testProject,'-buildTarget','Android','-job-worker-count','5','-assetImportWorkerCount','2','-executeMethod','ExportSealCapture.Run','-logFile',"D:/UnityProjects/NarutoVR-PICO/Library/SealCalibration1128/R4/logs/unity.log") -WindowStyle Hidden -PassThru
  $proc.WaitForExit()
  "Unity=$($proc.ExitCode)" | Set-Content "D:/UnityProjects/NarutoVR-PICO/Library/SealCalibration1128/R4/logs/build-exit.txt"
  if($proc.ExitCode -ne 0){throw "Unity failed with $($proc.ExitCode)"}
  }
  if(!(Select-String -LiteralPath "D:/UnityProjects/NarutoVR-PICO/Library/SealCalibration1128/R4/logs/unity.log" -Pattern 'SEAL_CAPTURE_EXPORT_PASS' -Quiet)){throw 'Unity export failed'}
  # Wait for frozen writer while Unity's IL2CPP export is retained.
  $deadline=[DateTime]::UtcNow.AddMinutes(5)
  while(!(Test-Path "$captureDir/evidence/R4/build/writer-release.json") -and [DateTime]::UtcNow -lt $deadline){Start-Sleep -Seconds 2}
  python -B "$captureDir/build/R4/freeze-check.py"
  if($LASTEXITCODE -ne 0){throw 'Frozen source check failed before Gradle'}
  $nativeRoot=(Resolve-Path "$env:SEAL_CAPTURE_EXPORT/unityLibrary").Path
  foreach($dep in (Get-ChildItem -LiteralPath $nativeRoot -Filter '.ninja_deps' -Recurse -Force -File)){
    $abs=(Resolve-Path -LiteralPath $dep.FullName).Path
    if(!$abs.StartsWith($nativeRoot+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase) -or $abs -notmatch '[\\/]\.cxx[\\/]'){throw 'Unexpected Ninja cache outside private CMake tree'}
    Rename-Item -LiteralPath $abs -NewName ('.ninja_deps.r4-'+[guid]::NewGuid().ToString('N'))
  }
  & "$android/OpenJDK/bin/java.exe" -classpath "$android/Tools/gradle/lib/gradle-launcher-8.13.jar" org.gradle.launcher.GradleMain -p $env:SEAL_CAPTURE_EXPORT -g $env:GRADLE_USER_HOME --offline --no-daemon --max-workers 6 --stacktrace --console plain :launcher:assembleDebug *> "D:/UnityProjects/NarutoVR-PICO/Library/SealCalibration1128/R4/logs/gradle.log"
  "Gradle=$LASTEXITCODE" | Add-Content "D:/UnityProjects/NarutoVR-PICO/Library/SealCalibration1128/R4/logs/build-exit.txt"
  if($LASTEXITCODE -ne 0){throw 'Gradle failed'}
  if(Test-Path -LiteralPath "D:/UnityProjects/NarutoVR-PICO/Builds/Pico/PicoSealCalibration1128-R4.apk"){throw 'R4 already published'}
  Copy-Item "$env:SEAL_CAPTURE_EXPORT/launcher/build/outputs/apk/debug/launcher-debug.apk" "D:/UnityProjects/NarutoVR-PICO/Builds/Pico/PicoSealCalibration1128-R4.apk"
} finally { if(!$stub.HasExited){$stub.Kill()} }








