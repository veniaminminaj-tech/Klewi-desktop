@echo off
if exist "%LOCALAPPDATA%\KlewiRemote\KlewiRemote.Server.exe" (
  "%LOCALAPPDATA%\KlewiRemote\KlewiRemote.Server.exe" %*
  exit /b %errorlevel%
)
echo Klewi Remote Windows executable is not installed.
echo Download and extract the self-contained Windows build, then run install.cmd.
exit /b 1
