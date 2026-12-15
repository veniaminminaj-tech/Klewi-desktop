package tech.veniaminminaj.klewiremote

import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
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
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.input.PasswordVisualTransformation
import androidx.compose.ui.unit.dp
import org.json.JSONObject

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
    val remote = remember {
        RemoteConnection(
            onStatus = { status = it },
            onMessage = { raw ->
                if (runCatching { JSONObject(raw).optString("type") }.getOrDefault("") == "paired") connected = true
            }
        )
    }
    val blue = Color(0xFF75AFFF)
    MaterialTheme(colorScheme = darkColorScheme(primary = Color(0xFF4D91FF), background = Color(0xFF080D18), surface = Color(0xFF121B2B))) {
        Surface(Modifier.fillMaxSize(), color = Color(0xFF080D18)) {
            Column(Modifier.fillMaxSize().padding(20.dp), verticalArrangement = Arrangement.spacedBy(16.dp)) {
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Text("KLEWI", color = blue, style = MaterialTheme.typography.labelLarge)
                    Spacer(Modifier.width(8.dp))
                    Text("REMOTE", color = Color.White, style = MaterialTheme.typography.headlineMedium)
                }
                Text("Control your PC with permission.", color = Color(0xFF9EACC2))
                Card(colors = CardDefaults.cardColors(containerColor = Color(0xFF121B2B)), shape = RoundedCornerShape(20.dp)) {
                    Column(Modifier.padding(16.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            Icon(Icons.Default.Computer, null, tint = blue)
                            Spacer(Modifier.width(8.dp))
                            Text("Connect to your Windows PC", color = Color.White)
                        }
                        OutlinedTextField(server, { server = it }, Modifier.fillMaxWidth(),
                            label = { Text("Secure server address (wss://)") }, singleLine = true)
                        OutlinedTextField(pin, { pin = it }, Modifier.fillMaxWidth(),
                            label = { Text("One-time pairing PIN") }, singleLine = true,
                            visualTransformation = PasswordVisualTransformation(),
                            keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.NumberPassword))
                        OutlinedTextField(fingerprint, { fingerprint = it }, Modifier.fillMaxWidth(),
                            label = { Text("PC TLS SHA-256 fingerprint") }, singleLine = true)
                        Button(onClick = {
                            connected = false
                            remote.connect(server, pin, fingerprint, android.os.Build.MODEL ?: "Android device")
                        }, modifier = Modifier.fillMaxWidth()) {
                            Icon(Icons.Default.Link, null)
                            Spacer(Modifier.width(8.dp))
                            Text("Pair device")
                        }
                        Text(status, color = if (connected) Color(0xFF69D99A) else Color(0xFFFFC36B))
                        Text("Copy the SHA-256 fingerprint from the PC exactly. Approve this phone on the PC; never share the PIN.",
                            color = Color(0xFF9EACC2), style = MaterialTheme.typography.bodySmall)
                    }
                }
                Text("REMOTE CONTROLS", color = blue, style = MaterialTheme.typography.labelLarge)
                Row(horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                    RemoteTile("Screen", Icons.Default.ScreenShare, connected, Modifier.weight(1f)) { remote.send("screen_request") }
                    RemoteTile("Input", Icons.Default.Mouse, connected, Modifier.weight(1f)) { remote.send("input_mode_request") }
                }
                OutlinedButton(onClick = {
                    remote.disconnect()
                    connected = false
                    status = "Disconnected"
                }, modifier = Modifier.fillMaxWidth()) { Text("Disconnect") }
                Spacer(Modifier.weight(1f))
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Icon(Icons.Default.Lock, null, tint = Color(0xFF69D99A))
                    Spacer(Modifier.width(8.dp))
                    Text("TLS encrypted • PC approval • User-controlled session",
                        color = Color(0xFF9EACC2), style = MaterialTheme.typography.bodySmall)
                }
            }
        }
    }
}

@Composable
private fun RemoteTile(
    title: String,
    icon: androidx.compose.ui.graphics.vector.ImageVector,
    enabled: Boolean,
    modifier: Modifier = Modifier,
    onClick: () -> Unit
) {
    Card(modifier.height(112.dp).clickable(enabled = enabled, onClick = onClick),
        colors = CardDefaults.cardColors(containerColor = if (enabled) Color(0xFF172943) else Color(0xFF121B2B))) {
        Column(Modifier.fillMaxSize().padding(14.dp), horizontalAlignment = Alignment.CenterHorizontally,
            verticalArrangement = Arrangement.Center) {
            Icon(icon, null, tint = if (enabled) Color(0xFF75AFFF) else Color.Gray)
            Spacer(Modifier.height(8.dp))
            Text(title, color = if (enabled) Color.White else Color.Gray)
        }
    }
}
