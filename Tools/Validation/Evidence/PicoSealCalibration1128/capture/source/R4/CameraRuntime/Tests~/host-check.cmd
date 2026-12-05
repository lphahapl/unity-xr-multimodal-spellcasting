@echo off
setlocal
cd /d "%~dp0"
set "TEMP=%CD%"
set "TMP=%CD%"
call "%ProgramFiles%\Microsoft Visual Studio\2022\Community\VC\Auxiliary\Build\vcvars64.bat" >nul
if errorlevel 1 exit /b 1
cl /nologo /EHsc /std:c++17 /utf-8 /I"..\Native~\include" camera_mock.cpp /link /out:camera_mock.exe
if errorlevel 1 exit /b 1
camera_mock.exe
exit /b %errorlevel%

