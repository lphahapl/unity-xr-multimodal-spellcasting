$ErrorActionPreference = 'Stop'
$root = 'D:/UnityProjects/NarutoVR-PICO'
$work = "$root/Library/SealCalibration1128"
$project = "$work/CaptureProject"
$visual = "$work/R3/VisualQA"
$evidence = "$root/Tools/Validation/Evidence/PicoSealCalibration1128/capture"
$env:SEAL_VISUAL_OUTPUT = "$evidence/evidence/R3/visual"
$env:SEAL_CAPTURE_EDITOR_OUTPUT = "$visual/SyntheticSession"
$env:SEAL_CAPTURE_EDITOR_APPFILES = "$visual/SyntheticApp"
$env:ADB_SERVER_SOCKET = 'tcp:127.0.0.1:38483'
$env:ANDROID_ADB_SERVER_PORT = '38483'
$env:ANDROID_ADB_SERVER_ADDRESS = '127.0.0.1'
$env:ANDROID_SERIAL = 'offline-visual-qa-no-device'
$env:XR_RUNTIME_JSON = "$visual/nonexistent-xr-runtime.json"
$env:GRADLE_USER_HOME = "$work/gradle"
$env:TEMP="$work/tmp"
$env:TMP=$env:TEMP
$env:TMPDIR=$env:TEMP
$env:BEE_CACHE_DIRECTORY="$work/bee"
$env:ANDROID_USER_HOME="$work/android"
$env:ANDROID_PREFS_ROOT="$work/android"
$env:UPM_CACHE_ROOT="$work/upm"
$env:UPM_LOG_PATH="$visual/upm.log"
$env:DOTNET_CLI_HOME="$work/dotnet"
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:GIT_CONFIG_GLOBAL="$work/empty-git.config"
$env:ALLUSERSPROFILE=$env:ProgramData
$src = "$project/Assets/scripts/logic/SealLab/SealLab.cs"
$session = "$project/Assets/scripts/logic/SealLab/SealCalibrationSession.cs"
$sessionBaseline = [IO.File]::ReadAllBytes($session)
$sessionInput = [IO.File]::ReadAllText($session)
$sessionHash = (Get-FileHash $session).Hash
if ($sessionHash -ne (Get-FileHash "$evidence/source/R3/SealCalibrationSession.cs").Hash) {throw 'Expected final shipped R3 source'}
if ([regex]::Matches($sessionInput,'Application\.persistentDataPath').Count -ne 2) {throw 'Recheck R3 editor config IO redirection'}
$qa = "$project/Assets/scripts/logic/Editor/Environment/CaptureVisualQA.cs"
$lock = "$project/Temp/UnityLockfile"
if (Test-Path -LiteralPath $lock) { throw "CaptureProject has active Unity lock; waiting for build handoff" }
$lab = [IO.File]::ReadAllText($src)
$original = [IO.File]::ReadAllBytes($src)
$baselineHash = (Get-FileHash $src).Hash
$expected = (Get-FileHash "$root/Assets/scripts/logic/SealLab/SealLab.cs").Hash
if ($baselineHash -ne $expected) { throw 'CaptureProject SealLab differs from original, coordinate before redirection' }
$old = 'public string RecordingDirectory => Path.Combine(Application.persistentDataPath, "SealRecordings");'
if (!$lab.Contains($old)) { throw 'Missing recording output declaration' }
if ((Test-Path -LiteralPath $qa) -or (Test-Path -LiteralPath "$qa.meta")) { throw "Visual fixture collision" }
$socket = Start-Process python -ArgumentList @("$evidence/build/empty-device-endpoint.py",'38483') -WindowStyle Hidden -RedirectStandardOutput "$visual/empty-adb.log" -PassThru
try {
    Start-Sleep -Milliseconds 400
    if ($socket.HasExited) {throw 'Device-free endpoint failed'}
    New-Item -ItemType Directory -Force -Path $env:SEAL_CAPTURE_EDITOR_OUTPUT,$env:SEAL_CAPTURE_EDITOR_APPFILES,$env:SEAL_VISUAL_OUTPUT | Out-Null
    Copy-Item -LiteralPath "$evidence/plans/五印三人.json" -Destination "$env:SEAL_CAPTURE_EDITOR_APPFILES/seal-capture-plan.json" -Force
    [IO.File]::WriteAllText($session,$sessionInput.Replace('Application.persistentDataPath','System.Environment.GetEnvironmentVariable("SEAL_CAPTURE_EDITOR_APPFILES")'),[Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText($src,$lab.Replace($old,'public string RecordingDirectory => System.Environment.GetEnvironmentVariable("SEAL_CAPTURE_EDITOR_OUTPUT");'),[Text.UTF8Encoding]::new($false))
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'CaptureVisualQA.cs') -Destination $qa
    $proc = Start-Process 'D:/unity_hub/6000.3.10f1/Editor/Unity.exe' -ArgumentList @('-batchmode','-force-d3d11','-projectPath',$project,'-buildTarget','Android','-executeMethod','CaptureVisualQA.Run','-logFile',"$visual/unity.log") -WindowStyle Hidden -PassThru
    if (!$proc.WaitForExit(300000)) { $proc.Kill($true); throw 'Visual QA timed out' }
    if ($proc.ExitCode -ne 0 -or !(Select-String -LiteralPath "$visual/unity.log" -SimpleMatch 'CAPTURE_R3_VISUAL_PASS' -Quiet)) { throw "Incomplete Visual QA; see $visual/unity.log" }
} finally {
    [IO.File]::WriteAllBytes($src,$original)
    [IO.File]::WriteAllBytes($session,$sessionBaseline)
    if (Test-Path -LiteralPath $qa) { Remove-Item -LiteralPath $qa }
    if (Test-Path -LiteralPath "$qa.meta") { Remove-Item -LiteralPath "$qa.meta" }
    if (!$socket.HasExited) { $socket.Kill() }
    if ((Get-FileHash $src).Hash -ne $baselineHash) { throw 'Failed restoring exact SealLab source' }
    if ((Get-FileHash $session).Hash -ne $sessionHash) { throw 'Failed restoring exact R3 session source' }
}

