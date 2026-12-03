# Klewi CLI

Klewi CLI is the command-line entry point for the Klewi Desktop project. Gemini interprets requests and can currently open an allowlist of Windows applications or HTTP/HTTPS websites.

## Requirements

- Windows 10 or Windows 11
- .NET 10 SDK (for development and building)
- A Gemini API key

## Run from source

From the repository root:

    dotnet run --project src/Klewi.Cli/Klewi.Cli.csproj -- help
    dotnet run --project src/Klewi.Cli/Klewi.Cli.csproj -- config
    dotnet run --project src/Klewi.Cli/Klewi.Cli.csproj

## Install the global klewi command

Build the .NET tool package:

    dotnet pack src/Klewi.Cli/Klewi.Cli.csproj -c Release -o .\artifacts
    dotnet tool install --global --add-source .\artifacts Klewi.Cli

Then configure and launch:

    klewi config
    klewi
    klewi status
    klewi help

Update after installing a newer package:

    dotnet tool update --global --add-source .\artifacts Klewi.Cli

## API key storage

The key is entered without echo and encrypted using Windows DPAPI with the current-user scope. It is stored at:

    %LOCALAPPDATA%\Klewi\CLI\gemini.key

The encrypted key is usable only by the same Windows user profile. Never commit API keys to Git.

## Current action allowlist

- Open Notepad
- Open Calculator
- Open File Explorer
- Open Paint
- Open Task Manager
- Open HTTP/HTTPS URLs in the default browser

Klewi asks for confirmation before each action. It does not execute model-generated shell commands, scripts, administrator operations, or arbitrary executable paths.

## Current limitations

This is the first CLI milestone. It does not yet provide arbitrary mouse/keyboard automation, screen capture, unattended control, file editing, or autonomous background operation. Those features need separate permission-scoped implementations and explicit approval.
