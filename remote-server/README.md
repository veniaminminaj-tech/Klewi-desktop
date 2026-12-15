# Klewi Remote — Windows CMD host

This is a consent-based, temporary remote-session host prototype.

## Install
1. Download and extract the GitHub Actions artifact named `klewi-remote-windows-x64`.
2. Keep `KlewiRemote.Server.exe`, `install.cmd`, and `klewi-remote.cmd` together.
3. Run `install.cmd`.
4. Open a new CMD window and run `klewi-remote`.

The published Windows x64 executable is self-contained; the .NET SDK is not required on the target PC.

## Session
- A fresh six-digit PIN is generated every time the host starts.
- The host prints LAN addresses and the SHA-256 fingerprint of its TLS certificate.
- The Android client must be configured with the exact certificate fingerprint.
- Every pairing request requires explicit approval in the host CMD window.
- The session ends when the host process exits or its CMD window is closed.

## Current limitations
The current protocol supports secure PIN-based pairing only. Screen streaming, mouse/keyboard forwarding, file transfer, and remote shell access are not implemented. The Android app is a client scaffold, not a finished remote-desktop application.

Only connect devices and computers you own or are explicitly authorized to access. Never share the PIN or certificate fingerprint publicly.
