package tech.veniaminminaj.klewiremote

import okhttp3.*
import org.json.JSONObject
import java.util.concurrent.TimeUnit

class RemoteConnection(
    private val onStatus: (String) -> Unit,
    private val onMessage: (String) -> Unit
) {
    private val client = OkHttpClient.Builder()
        .connectTimeout(10, TimeUnit.SECONDS)
        .readTimeout(0, TimeUnit.MILLISECONDS)
        .build()
    private var socket: WebSocket? = null
    @Volatile var paired = false
        private set

    fun connect(serverUrl: String, pin: String, deviceName: String) {
        val url = serverUrl.trim()
        if (!url.startsWith("wss://")) {
            onStatus("Use a secure wss:// address")
            return
        }
        if (pin.length < 6) {
            onStatus("PIN must contain at least 6 characters")
            return
        }
        paired = false
        socket = client.newWebSocket(Request.Builder().url(url).build(), object : WebSocketListener() {
            override fun onOpen(webSocket: WebSocket, response: Response) {
                webSocket.send(JSONObject()
                    .put("type", "pair_request")
                    .put("protocol", 1)
                    .put("pin", pin)
                    .put("deviceName", deviceName).toString())
                onStatus("Pair request sent — approve it on the PC")
            }
            override fun onMessage(webSocket: WebSocket, text: String) {
                val type = runCatching { JSONObject(text).optString("type") }.getOrDefault("")
                if (type == "paired") { paired = true; onStatus("Connected") }
                if (type == "pair_rejected") { paired = false; onStatus("Pairing rejected") }
                onMessage(text)
            }
            override fun onFailure(webSocket: WebSocket, t: Throwable, response: Response?) {
                paired = false
                onStatus("Connection failed: ${t.message ?: "network error"}")
            }
            override fun onClosed(webSocket: WebSocket, code: Int, reason: String) {
                paired = false
                onStatus("Disconnected")
            }
        })
    }

    fun send(type: String): Boolean {
        if (!paired) return false
        return socket?.send(JSONObject().put("type", type).toString()) ?: false
    }
    fun disconnect() {
        paired = false
        socket?.close(1000, "User disconnected")
        socket = null
    }
}
