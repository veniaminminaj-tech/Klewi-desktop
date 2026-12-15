# Klewi Remote

A consent-based Windows screen-sharing host with an Android viewer.

## Windows host
1. Download the `klewi-remote-windows-x64` artifact from the GitHub Actions run.
2. Extract all files to one folder.
3. Run `install.cmd`.
4. Open a new CMD window and run `klewi-remote`.
5. Keep the host CMD window open. Copy the displayed LAN address, one-time PIN, and SHA-256 TLS fingerprint into Android.
6. Approve the pairing request in the CMD window.
7. In Android, tap **View screen** to begin sharing. Tap **Stop** to stop it.

The published executable is self-contained and does not require the .NET SDK on the Windows PC.

## Security and limitations
- A new six-digit PIN is generated per host launch.
- Android verifies the exact SHA-256 fingerprint of the host TLS certificate.
- The PC user must approve pairing in the visible CMD window.
- Screen capture is off until explicitly started from Android.
- Closing the host process ends the session.
- Only the primary Windows display is captured, scaled to at most 1280 pixels wide, as JPEG frames.
- Remote mouse/keyboard control, file transfer, and remote shell are not implemented.
- Use only with devices and computers you own or are explicitly authorized to access.
