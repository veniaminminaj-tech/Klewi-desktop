package tech.veniaminminaj.klewiremote

import android.graphics.BitmapFactory
import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.detectDragGestures
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.gestures.detectDragGestures
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.geometry.Offset
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Computer
import androidx.compose.material.icons.filled.Link
import androidx.compose.material.icons.filled.Lock
import androidx.compose.material.icons.filled.Mouse
import androidx.compose.material.icons.filled.ScreenShare
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.input.PasswordVisualTransformation
import androidx.compose.ui.unit.dp
import org.json.JSONObject
import android.util.Base64

class MainActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        setContent { KlewiRemoteApp() }
    }
}

@Composable
private fun KlewiRemoteApp() {
    var server by remember { mutableStateOf("") }
    var pin by remember { mutableStateOf("") }
    var fingerprint by remember { mutableStateOf("") }
    var status by remember { mutableStateOf("Not connected") }
    var connected by remember { mutableStateOf(false) }
    var streaming by remember { mutableStateOf(false) }
    var frame by remember { mutableStateOf<android.graphics.Bitmap?>(null) }
    val remote = remember {
        RemoteConnection(
            onStatus = { status = it },
            onMessage = { raw ->
                runCatching {
                    val message = JSONObject(raw)
                    when (message.optString("type")) {
                        "paired" -> connected = true
                        "screen_started" -> streaming = true
                        "screen_stopped" -> { streaming = false; frame = null }
                        "screen_frame" -> {
                            val bytes = Base64.decode(message.getString("data"), Base64.DEFAULT)
                            frame = BitmapFactory.decodeByteArray(bytes, 0, bytes.size)
                        }
                    }
                }
            }
        )
    }
    val blue = Color(0xFF75AFFF)
    MaterialTheme(colorScheme = darkColorScheme(primary = Color(0xFF4D91FF), background = Color(0xFF080D18), surface = Color(0xFF121B2B))) {
        Surface(Modifier.fillMaxSize(), color = Color(0xFF080D18)) {
            Column(Modifier.fillMaxSize().padding(18.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Text("KLEWI", color = blue, style = MaterialTheme.typography.labelLarge)
                    Spacer(Modifier.width(8.dp))
                    Text("REMOTE", color = Color.White, style = MaterialTheme.typography.headlineMedium)
                }
                Text("Your PC. Your permission. Temporary session.", color = Color(0xFF9EACC2))
                Card(colors = CardDefaults.cardColors(containerColor = Color(0xFF121B2B)), shape = RoundedCornerShape(20.dp)) {
                    Column(Modifier.padding(14.dp), verticalArrangement = Arrangement.spacedBy(9.dp)) {
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            Icon(Icons.Default.Computer, null, tint = blue)
                            Spacer(Modifier.width(8.dp))
                            Text("Connect to Windows PC", color = Color.White)
                        }
                        OutlinedTextField(server, { server = it }, Modifier.fillMaxWidth(),
                            label = { Text("Secure address (wss://IP:47821/remote)") }, singleLine = true)
                        OutlinedTextField(pin, { pin = it }, Modifier.fillMaxWidth(),
                            label = { Text("Six-digit PIN") }, singleLine = true,
                            visualTransformation = PasswordVisualTransformation(),
                            keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.NumberPassword))
                        OutlinedTextField(fingerprint, { fingerprint = it }, Modifier.fillMaxWidth(),
                            label = { Text("PC TLS SHA-256 fingerprint") }, singleLine = true)
                        Button(onClick = {
                            connected = false
                            streaming = false
                            frame = null
                            remote.connect(server, pin, fingerprint, android.os.Build.MODEL ?: "Android device")
                        }, modifier = Modifier.fillMaxWidth()) {
                            Icon(Icons.Default.Link, null)
                            Spacer(Modifier.width(8.dp))
                            Text("Pair device")
                        }
                        Text(status, color = if (connected) Color(0xFF69D99A) else Color(0xFFFFC36B))
                        Text("Enter the exact fingerprint shown in CMD. Approve pairing on the PC.",
                            color = Color(0xFF9EACC2), style = MaterialTheme.typography.bodySmall)
                    }
                }
                Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                    Text("PC SCREEN", color = blue, style = MaterialTheme.typography.labelLarge, modifier = Modifier.weight(1f))
                    Button(enabled = connected, onClick = {
                        if (streaming) remote.send("screen_stop") else remote.send("screen_start")
                    }) { Text(if (streaming) "Stop" else "View screen") }
                }
                Card(Modifier.fillMaxWidth().weight(1f), colors = CardDefaults.cardColors(containerColor = Color(0xFF121B2B))) {
                    Box(Modifier.fillMaxSize(), contentAlignment = Alignment.Center) {
                        val current = frame
                        if (current != null) {
                            Image(current.asImageBitmap(), contentDescription = "Live Windows desktop",
                                modifier = Modifier.fillMaxWidth(), contentScale = androidx.compose.ui.layout.ContentScale.Fit)
                        } else {
                            Text(if (connected) "Tap View screen to start sharing" else "Pair with your PC to begin",
                                color = Color(0xFF9EACC2))
                        }
                    }
                }
                Text("POINTER CONTROL", color = blue, style = MaterialTheme.typography.labelLarge)
                Card(Modifier.fillMaxWidth().height(112.dp), colors = CardDefaults.cardColors(containerColor = Color(0xFF172943))) {
                    Box(Modifier.fillMaxSize().pointerInput(connected) {
                        detectDragGestures { change, drag ->
                            change.consume()
                            if (connected) remote.sendPointer("move", drag.x.toInt(), drag.y.toInt())
                        }
                    }, contentAlignment = Alignment.Center) {
                        Text("Touch and drag here to move the PC pointer", color = Color.White)
                    }
                }
                Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                    OutlinedButton(enabled = connected, onClick = { remote.sendPointer("left_click") }, modifier = Modifier.weight(1f)) { Text("Left click") }
                    OutlinedButton(enabled = connected, onClick = { remote.sendPointer("right_click") }, modifier = Modifier.weight(1f)) { Text("Right click") }
                    OutlinedButton(enabled = connected, onClick = { remote.sendPointer("scroll", dy = 1) }, modifier = Modifier.weight(1f)) { Text("Scroll") }
                }
                OutlinedButton(onClick = {
                    if (streaming) remote.send("screen_stop")
                    remote.disconnect()
                    connected = false
                    streaming = false
                    frame = null
                    status = "Disconnected"
                }, modifier = Modifier.fillMaxWidth()) { Text("Disconnect") }
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Icon(Icons.Default.Lock, null, tint = Color(0xFF69D99A))
                    Spacer(Modifier.width(8.dp))
                    Text("TLS fingerprint pinning • PC approval • screen sharing on demand",
                        color = Color(0xFF9EACC2), style = MaterialTheme.typography.bodySmall)
                }
            }
        }
    }
}
