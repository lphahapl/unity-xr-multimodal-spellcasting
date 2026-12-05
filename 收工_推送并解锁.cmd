@echo off
chcp 65001 >nul
setlocal
set "ROOT=%~dp0"
if "%ROOT:~-1%"=="\" set "ROOT=%ROOT:~0,-1%"
set "CLOUD=G:\我的云端硬盘\NarutoVR-PICO"
set "ENGINE=%ROOT%\Tools\pico_gdrive_sync.py"
set "PIDFILE=%LOCALAPPDATA%\NarutoVR-PICO-Sync\watcher.pid"

echo ==================================================
echo   NarutoVR-PICO  收工：停止监听、补推变更并解锁
echo ==================================================

powershell.exe -NoProfile -ExecutionPolicy Bypass -Command "$pidFile = '%PIDFILE%'; if (Test-Path $pidFile) { $p = (Get-Content $pidFile -ErrorAction SilentlyContinue | Select-Object -First 1); if ($p -match '^\d+$') { Stop-Process -Id ([int]$p) -Force -ErrorAction SilentlyContinue }; Remove-Item $pidFile -Force -ErrorAction SilentlyContinue }; Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -ne $PID -and $_.CommandLine -match '-File.*Sync-PicoToGoogleDrive\.ps1' } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }"

python "%ENGINE%" stop --local "%ROOT%" --cloud "%CLOUD%"
set "RC=%ERRORLEVEL%"

if not "%RC%"=="0" (
    echo.
    echo [警告] 收工推送未成功完成（错误码 %RC%），请检查上方报错。
    pause
    exit /b %RC%
)

echo.
echo [完成] 云端锁已释放。请等待右下角 Google 云盘托盘图标显示“所有文件均为最新”后再关机。
pause
