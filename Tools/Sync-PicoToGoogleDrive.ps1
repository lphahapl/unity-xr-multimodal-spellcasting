param(
    [string]$Source = 'D:\UnityProjects\NarutoVR-PICO',
    [string]$Destination = 'G:\我的云端硬盘\NarutoVR-PICO',
    [string]$LogPath = 'D:\Tools\Logs\NarutoVR-PICO-GDriveSync.log',
    [int]$DebounceSeconds = 5,
    [int]$HeartbeatSeconds = 120,
    [int]$CloudPollSeconds = 300
)

$ErrorActionPreference = 'Stop'

$ScriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$EnginePath = Join-Path $ScriptDir 'pico_gdrive_sync.py'
if (-not (Test-Path -LiteralPath $EnginePath)) {
    throw "Missing sync engine: $EnginePath"
}

$LocalMetaDir = Join-Path $env:LOCALAPPDATA 'NarutoVR-PICO-Sync'
$PidFile = Join-Path $LocalMetaDir 'watcher.pid'
$null = New-Item -ItemType Directory -Force -Path $LocalMetaDir
$logDir = Split-Path -Parent $LogPath
if ($logDir) {
    $null = New-Item -ItemType Directory -Force -Path $logDir
}

function Write-WatcherLog {
    param([string]$Message)
    $stamp = Get-Date -Format 'yyyy-MM-ddTHH:mm:ssK'
    $line = "[$stamp] $Message"
    for ($i = 0; $i -lt 5; $i++) {
        try {
            Add-Content -Path $LogPath -Value $line -Encoding UTF8 -ErrorAction Stop
            return
        }
        catch {
            Start-Sleep -Milliseconds 100
        }
    }
}

function Test-ExcludedRelativePath {
    param(
        [string]$FullPath,
        [string]$RootPath
    )
    if ([string]::IsNullOrWhiteSpace($FullPath)) { return $true }
    $normRoot = $RootPath.TrimEnd('\') + '\'
    if (-not $FullPath.StartsWith($normRoot, [System.StringComparison]::OrdinalIgnoreCase)) {
        return $true
    }
    $rel = $FullPath.Substring($normRoot.Length)
    if ([string]::IsNullOrWhiteSpace($rel)) { return $false }

    $parts = $rel -split '\\'
    foreach ($seg in $parts) {
        if ($seg -in @('Library', 'Temp', '.utmp', 'obj', '.build-cache', 'Logs', 'ProfilerCaptures', '.git', '.vs', '.idea', '.sync_meta', '__pycache__')) {
            return $true
        }
        if ($seg -like '*_BurstDebugInformation_DoNotShip') {
            return $true
        }
    }

    $leaf = $parts[$parts.Length - 1]
    if ($leaf -eq '.git' -or $leaf -like '*.tmp' -or $leaf -like '*.lock' -or $leaf -like '*.pyc' -or $leaf -like '*.pyo' -or
        $leaf -like '*.gdoc' -or $leaf -like '*.gsheet' -or $leaf -like '*.gslides' -or $leaf -like '*.gdraw' -or
        $leaf -like '*.gform' -or $leaf -like '*.gsite' -or $leaf -like '*.gmap' -or $leaf -like '~*' -or
        $leaf -ieq 'desktop.ini' -or $leaf -ieq 'Thumbs.db' -or $leaf -like '*.conflict_*') {
        return $true
    }
    return $false
}

$createdNew = $false
$mutex = New-Object System.Threading.Mutex($true, 'Global\NarutoVR_PICO_GDriveSync', [ref]$createdNew)
if (-not $createdNew) {
    Write-WatcherLog 'watcher skipped: another NarutoVR_PICO_GDriveSync instance is already running.'
    $mutex.Dispose()
    exit 0
}

$watcher = $null
$subs = @()
try {
    Set-Content -Path $PidFile -Value ([string]$PID) -Encoding ASCII
    Write-WatcherLog ("bidir watcher started pid={0} source={1} dest={2} debounce={3}s heartbeat={4}s cloudPoll={5}s" -f $PID, $Source, $Destination, $DebounceSeconds, $HeartbeatSeconds, $CloudPollSeconds)
    $lastHeartbeatAt = Get-Date
    $lastCloudPollAt = Get-Date

    $state = [hashtable]::Synchronized(@{
        Dirty        = $false
        LastEventAt  = [datetime]::MinValue
        LastPath     = ''
        ChangedPaths = [System.Collections.ArrayList]::Synchronized([System.Collections.ArrayList]::new())
    })

    $watcher = New-Object System.IO.FileSystemWatcher($Source)
    $watcher.IncludeSubdirectories = $true
    $watcher.InternalBufferSize = 65536
    $watcher.NotifyFilter = [System.IO.NotifyFilters]'FileName, DirectoryName, LastWrite, Size'

    $action = {
        $msgData = $Event.MessageData
        $evtArgs = $Event.SourceEventArgs
        if ($evtArgs.ChangeType -eq [System.IO.WatcherChangeTypes]::Changed -and
            (Test-Path -LiteralPath $evtArgs.FullPath -PathType Container)) {
            return
        }
        $pathsToCheck = @($evtArgs.FullPath)
        if ($evtArgs -is [System.IO.RenamedEventArgs]) {
            $pathsToCheck += $evtArgs.OldFullPath
        }
        foreach ($p in $pathsToCheck) {
            if (-not (& $msgData.Filter $p $msgData.Source)) {
                $null = $msgData.State.ChangedPaths.Add($p)
                $msgData.State.Dirty = $true
                $msgData.State.LastEventAt = Get-Date
                $msgData.State.LastPath = $p
            }
        }
    }
    $msgData = @{
        State  = $state
        Source = $Source
        Filter = ${function:Test-ExcludedRelativePath}
    }

    foreach ($evtName in @('Created', 'Changed', 'Deleted', 'Renamed')) {
        $subs += Register-ObjectEvent -InputObject $watcher -EventName $evtName -Action $action -MessageData $msgData
    }
    $watcher.EnableRaisingEvents = $true

    while ($true) {
        Start-Sleep -Seconds 1
        $now = Get-Date
        if ($state.Dirty -and (($now - $state.LastEventAt).TotalSeconds -ge $DebounceSeconds)) {
            $batch = $state.ChangedPaths.ToArray()
            $state.ChangedPaths.Clear()
            $state.Dirty = $false

            $tmpFile = Join-Path $LocalMetaDir ("batch_{0}.txt" -f ([Guid]::NewGuid().ToString('N')))
            try {
                Set-Content -Path $tmpFile -Value $batch -Encoding UTF8
                & python $EnginePath push-paths --local $Source --cloud $Destination --log $LogPath --paths-file $tmpFile 2>&1 | Out-Null
                $rc = $LASTEXITCODE
                if ($rc -eq 11) {
                    Write-WatcherLog 'watcher stopping immediately: cloud lease lock lost (exit=11).'
                    break
                }
                elseif ($rc -ne 0) {
                    Write-WatcherLog ("watcher push-paths non-zero exit={0}" -f $rc)
                }
            }
            finally {
                Remove-Item -LiteralPath $tmpFile -Force -ErrorAction SilentlyContinue
            }
            $lastHeartbeatAt = Get-Date
        }
        elseif (($now - $lastCloudPollAt).TotalSeconds -ge $CloudPollSeconds) {
            & python $EnginePath sync --quiet --local $Source --cloud $Destination --log $LogPath 2>&1 | Out-Null
            $src = $LASTEXITCODE
            if ($src -eq 10 -or $src -eq 11) {
                Write-WatcherLog ("watcher stopping immediately: lock lost during cloud poll (exit={0})." -f $src)
                break
            }
            $lastCloudPollAt = Get-Date
            $lastHeartbeatAt = Get-Date
        }
        elseif (($now - $lastHeartbeatAt).TotalSeconds -ge $HeartbeatSeconds) {
            & python $EnginePath heartbeat --local $Source --cloud $Destination --log $LogPath 2>&1 | Out-Null
            $hrc = $LASTEXITCODE
            if ($hrc -eq 11) {
                Write-WatcherLog 'watcher stopping immediately: heartbeat reported lock lost (exit=11).'
                break
            }
            $lastHeartbeatAt = Get-Date
        }
    }
}
finally {
    if ($watcher) {
        $watcher.EnableRaisingEvents = $false
        $watcher.Dispose()
    }
    foreach ($sub in $subs) {
        Unregister-Event -SubscriptionId $sub.Id -ErrorAction SilentlyContinue
        Remove-Job -Id $sub.Id -Force -ErrorAction SilentlyContinue
    }
    Remove-Item -LiteralPath $PidFile -Force -ErrorAction SilentlyContinue
    Write-WatcherLog 'bidir watcher stopped.'
    $mutex.ReleaseMutex()
    $mutex.Dispose()
}
