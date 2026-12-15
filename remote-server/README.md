# Klewi Remote — standalone CMD server

This is a separate Windows console program, not a Klewi Desktop module.

## Install and run

1. Install the .NET 10 SDK.
2. Run `install.cmd`.
3. Add `%LOCALAPPDATA%\KlewiRemote\bin` to your user PATH.
4. Open CMD and run `klewi-remote`.

The console creates a fresh six-digit PIN each run, prints the PC's LAN addresses and TLS certificate SHA-256 fingerprint, then stays open for the session. A phone must submit the PIN and the PC user must approve the pairing in the console. Closing the console ends the host.

## Current prototype limitations

The Android client and this host use the initial WebSocket pairing protocol. This prototype does **not** yet provide live screen capture, mouse/keyboard control, file transfer, or a remote command shell. Those require additional implementation and security review. Do not expose the port to the public internet. Use only on a trusted private network for protocol testing.

The host uses a locally generated self-signed TLS certificate. The Android client must implement certificate fingerprint verification before connecting; do not disable TLS validation or accept arbitrary certificates.
