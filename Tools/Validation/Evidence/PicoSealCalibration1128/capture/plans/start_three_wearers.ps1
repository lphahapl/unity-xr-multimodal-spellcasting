$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../../../../../..')).Path
$runner = Join-Path $PSScriptRoot 'three_wearer_runner.py'
$runtime = Join-Path $root 'Library/SealCalibration1128/ThreeWearers/Supervisor'
$adb = 'D:/unity_hub/6000.3.10f1/Editor/Data/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb.exe'
$serial = 'PA9410MGK9080075G'
$boot = (Get-CimInstance Win32_OperatingSystem).LastBootUpTime.ToUniversalTime().ToString('o')
New-Item -Path $runtime -ItemType Directory -Force | Out-Null
$launcher = (Get-Command python.exe).Source
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
$archiveScript = Join-Path $PSScriptRoot 'archive_handoffs.py'
$archivePid = Join-Path $runtime 'archiver.pid'
$archive = $null
if (Test-Path -LiteralPath $archivePid) {
    $archive = Get-CimInstance Win32_Process -Filter ("ProcessId=" + [int](Get-Content -LiteralPath $archivePid -Raw))
}
if (-not ($archive -and $archive.CommandLine.Contains($archiveScript))) {
    $argsArchive = @('-B','-u',"`"$archiveScript`"",'--adb',"`"$adb`"",'--serial',$serial)
    $archive = Start-Process $launcher -ArgumentList $argsArchive -WorkingDirectory $root -WindowStyle Hidden -RedirectStandardOutput "$runtime/archive-$stamp.out" -RedirectStandardError "$runtime/archive-$stamp.err" -PassThru
    [IO.File]::WriteAllText($archivePid, [string]$archive.Id)
}
$pidFile = Join-Path $runtime 'supervisor.pid'
if (Test-Path -LiteralPath $pidFile) {
    $lastProcess = Get-CimInstance Win32_Process -Filter ("ProcessId=" + [int](Get-Content -LiteralPath $pidFile -Raw))
    if ($lastProcess -and $lastProcess.CommandLine.Contains($runner)) {
        Write-Output "Supervisor active PID $($lastProcess.ProcessId), state $runtime/state.json"
        exit 0
    }
}
if ((Test-Path "$runtime/state.json") -and ((Get-Content "$runtime/state.json" -Raw | ConvertFrom-Json).status -eq 'finished')) {
    Write-Output "P03 finished, supervisor remains stopped."
    exit 0
}
$worker = Start-Process $launcher -ArgumentList @('-B','-u',"`"$runner`"",'--adb',"`"$adb`"",'--serial',$serial,'--boot',$boot) -WorkingDirectory $root -WindowStyle Hidden -RedirectStandardOutput "$runtime/host-$stamp.out" -RedirectStandardError "$runtime/host-$stamp.err" -PassThru
Start-Sleep -Milliseconds 500
if ($worker.HasExited) { throw "Supervisor exited. Read $runtime/host-$stamp.err" }
[IO.File]::WriteAllText($pidFile, [string]$worker.Id)
Write-Output "Supervisor PID $($worker.Id), log $runtime/events.jsonl"
