@echo off
setlocal
rem Compatibility entry point. Register only the current user's normal logon task.
set "EXE=%~dp0..\LuminaDesk.exe"
if not exist "%EXE%" (
  echo LuminaDesk.exe not found in the package root. Extract the complete ZIP first. 1>&2
  exit /b 2
)
start "" /wait "%EXE%" --enable-startup
set "RC=%ERRORLEVEL%"
if not "%RC%"=="0" echo Startup registration failed. Open Settings to check its status. 1>&2
exit /b %RC%
