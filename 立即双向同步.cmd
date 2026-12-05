@echo off
chcp 65001 >nul
setlocal
set "ROOT=%~dp0"
if "%ROOT:~-1%"=="\" set "ROOT=%ROOT:~0,-1%"
set "CLOUD=G:\我的云端硬盘\NarutoVR-PICO"
set "ENGINE=%ROOT%\Tools\pico_gdrive_sync.py"

echo ==================================================
echo   NarutoVR-PICO  立即双向同步（含网页/手机端修改）
echo ==================================================
python "%ENGINE%" sync --local "%ROOT%" --cloud "%CLOUD%"
set "RC=%ERRORLEVEL%"

if not "%RC%"=="0" (
    echo.
    echo [提示] 同步返回错误码 %RC%。
    pause
    exit /b %RC%
)

echo.
echo [完成] 本地与云盘已完成三向比对同步。
pause
