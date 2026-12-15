@echo off
setlocal
set "TARGET=%LOCALAPPDATA%\KlewiRemote"
set "BIN=%TARGET%\bin"
if not exist "%TARGET%" mkdir "%TARGET%"
if not exist "%BIN%" mkdir "%BIN%"

rem Install the self-contained Windows build when it is present.
if exist "%~dp0publish\KlewiRemote.Server.exe" (
  copy /Y "%~dp0publish\KlewiRemote.Server.exe" "%TARGET%\KlewiRemote.Server.exe" >nul
) else if exist "%~dp0KlewiRemote.Server.exe" (
  copy /Y "%~dp0KlewiRemote.Server.exe" "%TARGET%\KlewiRemote.Server.exe" >nul
)

copy /Y "%~dp0klewi-remote.cmd" "%BIN%\klewi-remote.cmd" >nul
if not exist "%BIN%\klewi-remote.cmd" (
  >"%BIN%\klewi-remote.cmd" echo @echo off
  >>"%BIN%\klewi-remote.cmd" echo if exist "%%LOCALAPPDATA%%\KlewiRemote\KlewiRemote.Server.exe" ^(
  >>"%BIN%\klewi-remote.cmd" echo   "%%LOCALAPPDATA%%\KlewiRemote\KlewiRemote.Server.exe" %%*
  >>"%BIN%\klewi-remote.cmd" echo ^) else ^(
  >>"%BIN%\klewi-remote.cmd" echo   echo Self-contained server EXE is missing. Download the Windows build package first.
  >>"%BIN%\klewi-remote.cmd" echo   exit /b 1
  >>"%BIN%\klewi-remote.cmd" echo ^)
)

powershell -NoProfile -ExecutionPolicy Bypass -Command "$bin = [IO.Path]::GetFullPath($env:LOCALAPPDATA + '\KlewiRemote\bin'); $old = [Environment]::GetEnvironmentVariable('Path','User'); $parts = @($old -split ';' | Where-Object { $_ }); if ($parts -notcontains $bin) { [Environment]::SetEnvironmentVariable('Path', (($parts + $bin) -join ';'), 'User') }"
if errorlevel 1 (
  echo Could not update user PATH automatically.
  echo Add this folder manually: %BIN%
  exit /b 1
)
echo.
echo Klewi Remote installed.
echo Open a NEW CMD window, then run: klewi-remote
echo The CMD window running Klewi Remote must stay open for the session.
