# Klewi Remote for Android

Native Android companion for the Klewi Desktop Windows agent.

## Prototype status: 0.1.0

Implemented:
- Kotlin and Jetpack Compose application shell
- Dark blue Klewi interface
- Secure WebSocket transport; only wss:// endpoints are accepted
- One-time PIN pairing request
- PC-side approval expectation
- Screen and input-mode request messages after pairing
- User-controlled disconnect

Not implemented yet:
- Windows agent WebSocket server and pairing approval UI
- Screen streaming and rendering
- Pointer and keyboard event transport
- File transfer
- Gemini-powered remote assistant
- Persistent device identity and token rotation

## Build

Requires JDK 17 and Android SDK 36.

Run gradle assembleDebug from this directory. The debug APK is written to app/build/outputs/apk/debug/app-debug.apk.

## Pairing protocol v1

The client connects to a trusted TLS WebSocket endpoint and sends a JSON message with type=pair_request, protocol=1, a one-time PIN, and the device name.

The desktop agent must validate the PIN, require local approval, rate-limit failed attempts, and respond with type=paired or type=pair_rejected.

After pairing, the client can send screen_request and input_mode_request. The agent must enforce an explicit action allow-list and must never expose an unrestricted shell or execute arbitrary commands from the network.

Do not disable TLS certificate validation. Use a trusted certificate for the wss:// endpoint.
