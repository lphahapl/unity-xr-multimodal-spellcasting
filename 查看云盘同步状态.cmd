@echo off
chcp 65001 >nul
setlocal
set "ROOT=%~dp0"
if "%ROOT:~-1%"=="\" set "ROOT=%ROOT:~0,-1%"
set "CLOUD=G:\我的云端硬盘\NarutoVR-PICO"
set "ENGINE=%ROOT%\Tools\pico_gdrive_sync.py"

python "%ENGINE%" status --local "%ROOT%" --cloud "%CLOUD%"
echo.
powershell.exe -NoProfile -ExecutionPolicy Bypass -Command "$p = Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -ne $PID -and $_.CommandLine -match '-File.*Sync-PicoToGoogleDrive\.ps1' }; if ($p) { Write-Output ('后台监听运行中 PID=' + ($p.ProcessId -join ',')) } else { Write-Output '后台监听未运行（仅开工后开启）' }"
echo.
pause
