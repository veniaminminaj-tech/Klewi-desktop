package tech.veniaminminaj.klewiremote

import okhttp3.*
import org.json.JSONObject
import java.security.MessageDigest
import java.security.SecureRandom
import java.security.cert.X509Certificate
import javax.net.ssl.HostnameVerifier
import javax.net.ssl.SSLContext
import javax.net.ssl.X509TrustManager
import java.util.concurrent.TimeUnit

class RemoteConnection(
    private val onStatus: (String) -> Unit,
    private val onMessage: (String) -> Unit
) {
    private var client: OkHttpClient? = null
    private var socket: WebSocket? = null
    @Volatile var paired = false
        private set

    fun connect(serverUrl: String, pin: String, fingerprint: String, deviceName: String) {
        val url = serverUrl.trim()
        val expected = fingerprint.filter { it.isLetterOrDigit() }.uppercase()
        if (!url.startsWith("wss://")) {
            onStatus("Use a secure wss:// address")
            return
        }
        if (!pin.matches(Regex("\\d{6}"))) {
            onStatus("PIN must contain exactly 6 digits")
            return
        }
        if (!expected.matches(Regex("[A-F0-9]{64}"))) {
            onStatus("Enter the 64-character SHA-256 certificate fingerprint shown on the PC")
            return
        }

        paired = false
        val pinnedTrustManager = object : X509TrustManager {
            override fun getAcceptedIssuers(): Array<X509Certificate> = emptyArray()
            override fun checkClientTrusted(chain: Array<X509Certificate>, authType: String) {
                throw java.security.cert.CertificateException("Client certificates are not accepted")
            }
            override fun checkServerTrusted(chain: Array<X509Certificate>, authType: String) {
                if (chain.isEmpty()) throw java.security.cert.CertificateException("No server certificate")
                val actual = MessageDigest.getInstance("SHA-256")
                    .digest(chain[0].encoded)
                    .joinToString("") { "%02X".format(it) }
                if (!MessageDigest.isEqual(actual.toByteArray(), expected.toByteArray())) {
                    throw java.security.cert.CertificateException("Server certificate fingerprint does not match")
                }
            }
        }
        try {
            val ssl = SSLContext.getInstance("TLS")
            ssl.init(null, arrayOf(pinnedTrustManager), SecureRandom())
            val newClient = OkHttpClient.Builder()
                .sslSocketFactory(ssl.socketFactory, pinnedTrustManager)
                // The certificate is authenticated by its exact SHA-256 pin above.
                .hostnameVerifier(HostnameVerifier { _, _ -> true })
                .connectTimeout(10, TimeUnit.SECONDS)
                .readTimeout(0, TimeUnit.MILLISECONDS)
                .build()
            client?.dispatcher?.cancelAll()
            client = newClient
            socket = newClient.newWebSocket(Request.Builder().url(url).build(), object : WebSocketListener() {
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
        } catch (e: Exception) {
            onStatus("Secure connection setup failed: ${e.message ?: "unknown error"}")
        }
    }

    fun send(type: String): Boolean {
        if (!paired) return false
        return socket?.send(JSONObject().put("type", type).toString()) ?: false
    }
    fun sendPointer(action: String, dx: Int = 0, dy: Int = 0): Boolean {
        if (!paired) return false
        return socket?.send(JSONObject().put("type", "pointer").put("action", action)
            .put("dx", dx.coerceIn(-180, 180)).put("dy", dy.coerceIn(-180, 180)).toString()) ?: false
    }
    fun disconnect() {
        paired = false
        socket?.close(1000, "User disconnected")
        socket = null
        client?.dispatcher?.executorService?.shutdown()
        client = null
    }
}
