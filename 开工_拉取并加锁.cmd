@echo off
chcp 65001 >nul
setlocal
set "ROOT=%~dp0"
if "%ROOT:~-1%"=="\" set "ROOT=%ROOT:~0,-1%"
set "CLOUD=G:\我的云端硬盘\NarutoVR-PICO"
set "ENGINE=%ROOT%\Tools\pico_gdrive_sync.py"
set "WATCHER=%ROOT%\Tools\Sync-PicoToGoogleDrive.ps1"

echo ==================================================
echo   NarutoVR-PICO  开工：拉取云端更新并加锁
echo ==================================================
python "%ENGINE%" start --local "%ROOT%" --cloud "%CLOUD%"
set "RC=%ERRORLEVEL%"

if "%RC%"=="10" (
    echo.
    set /p "ANS=另一台电脑正持有锁。是否强制接管锁并继续？[y/N]: "
    if /I "%ANS%"=="Y" (
        python "%ENGINE%" start --local "%ROOT%" --cloud "%CLOUD%" --force
        set "RC=%ERRORLEVEL%"
    ) else (
        echo 已取消开工，未改动本地和云端任何文件。
        pause
        exit /b 10
    )
)

if not "%RC%"=="0" (
    echo.
    echo [失败] 开工同步返回错误码 %RC%。
    pause
    exit /b %RC%
)

powershell.exe -NoProfile -ExecutionPolicy Bypass -Command "Start-Process powershell.exe -WindowStyle Hidden -ArgumentList '-NoProfile','-WindowStyle','Hidden','-ExecutionPolicy','Bypass','-File','%WATCHER%','-Source','%ROOT%','-Destination','%CLOUD%'"
timeout /t 2 /nobreak >nul
echo.
echo [就绪] 已拉取最新工程并加锁，后台实时增量同步已启动，可以打开 Unity 开发。
echo 提示：结束工作时请双击「收工_推送并解锁.cmd」。
pause
