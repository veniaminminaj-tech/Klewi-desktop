@echo off
setlocal
where dotnet >nul 2>nul
if errorlevel 1 (
  echo .NET 10 SDK is required.
  echo Download: https://dotnet.microsoft.com/download/dotnet/10.0
  exit /b 1
)
set "TARGET=%LOCALAPPDATA%\KlewiRemote"
if not exist "%TARGET%" mkdir "%TARGET%"
xcopy "%~dp0*" "%TARGET%\" /E /I /Y
set "BIN=%LOCALAPPDATA%\KlewiRemote\bin"
if not exist "%BIN%" mkdir "%BIN%"
copy /Y "%TARGET%\run.cmd" "%BIN%\klewi-remote.cmd" >nul
echo.
echo Installed launcher: %BIN%\klewi-remote.cmd
echo Add this folder to your user PATH to run 'klewi-remote' from any CMD window:
echo %BIN%
