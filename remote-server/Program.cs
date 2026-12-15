using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;
using System.Net.WebSockets;

const int port = 47821;
const int maxFrameWidth = 1280;
const long jpegQuality = 48;

var pin = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
var dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KlewiRemote");
Directory.CreateDirectory(dataDir);
var certPath = Path.Combine(dataDir, "remote.pfx");
var passwordPath = Path.Combine(dataDir, "remote.password");

X509Certificate2 certificate;
if (File.Exists(certPath))
{
    var password = Environment.GetEnvironmentVariable("KLEWI_REMOTE_CERT_PASSWORD")
        ?? (File.Exists(passwordPath) ? File.ReadAllText(passwordPath).Trim() : "");
    certificate = new X509Certificate2(certPath, password);
}
else
{
    using var rsa = RSA.Create(2048);
    var request = new CertificateRequest("CN=KlewiRemote", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
    request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, false));
    request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, false));
    request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
    using var generated = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddYears(2));
    var password = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
    File.WriteAllText(passwordPath, password);
    certificate = new X509Certificate2(generated.Export(X509ContentType.Pfx, password), password);
    File.WriteAllBytes(certPath, certificate.Export(X509ContentType.Pfx, password));
    Console.WriteLine("Created a local TLS certificate. Keep this PC's certificate private.");
}

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Any, port, listen => listen.UseHttps(certificate)));
var app = builder.Build();
app.UseWebSockets();

var paired = false;
WebSocket? activeSocket = null;
var gate = new object();
var sendGate = new SemaphoreSlim(1, 1);
CancellationTokenSource? activeStream = null;

async Task SendJsonAsync(WebSocket socket, object payload, CancellationToken token)
{
    var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload));
    await sendGate.WaitAsync(token);
    try
    {
        if (socket.State == WebSocketState.Open)
            await socket.SendAsync(bytes, WebSocketMessageType.Text, true, token);
    }
    finally { sendGate.Release(); }
}

byte[] CaptureJpeg()
{
    var bounds = Screen.PrimaryScreen?.Bounds ?? throw new InvalidOperationException("No primary display found.");
    using var source = new Bitmap(bounds.Width, bounds.Height);
    using (var graphics = Graphics.FromImage(source))
        graphics.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, bounds.Size, CopyPixelOperation.SourceCopy);

    var scale = Math.Min(1.0, (double)maxFrameWidth / source.Width);
    var width = Math.Max(1, (int)(source.Width * scale));
    var height = Math.Max(1, (int)(source.Height * scale));
    using var frame = new Bitmap(width, height);
    using (var graphics = Graphics.FromImage(frame))
    {
        graphics.InterpolationMode = InterpolationMode.HighQualityBilinear;
        graphics.DrawImage(source, 0, 0, width, height);
    }

    using var output = new MemoryStream();
    var encoder = ImageCodecInfo.GetImageEncoders().First(e => e.MimeType == "image/jpeg");
    using var parameters = new EncoderParameters(1);
    parameters.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, jpegQuality);
    frame.Save(output, encoder, parameters);
    return output.ToArray();
}

async Task StreamScreenAsync(WebSocket socket, CancellationToken token)
{
    Console.WriteLine("SCREEN STREAM ACTIVE — visible to the PC user.");
    try
    {
        while (!token.IsCancellationRequested && socket.State == WebSocketState.Open)
        {
            var jpeg = CaptureJpeg();
            await SendJsonAsync(socket, new { type = "screen_frame", mime = "image/jpeg", data = Convert.ToBase64String(jpeg) }, token);
            await Task.Delay(450, token);
        }
    }
    catch (OperationCanceledException) { }
    catch (Exception ex) { Console.WriteLine($"Screen stream stopped: {ex.Message}"); }
    finally { Console.WriteLine("Screen stream stopped."); }
}

app.MapGet("/", () => Results.Json(new { app = "Klewi Remote", protocol = 1, status = "waiting" }));
app.Map("/remote", async context =>
{
    if (!context.WebSockets.IsWebSocketRequest)
    {
        context.Response.StatusCode = 400;
        return;
    }

    using var socket = await context.WebSockets.AcceptWebSocketAsync();
    var buffer = new byte[16 * 1024];
    var first = true;
    CancellationTokenSource? localStream = null;

    try
    {
        while (socket.State == WebSocketState.Open && !context.RequestAborted.IsCancellationRequested)
        {
            using var ms = new MemoryStream();
            WebSocketReceiveResult result;
            do
            {
                result = await socket.ReceiveAsync(buffer, context.RequestAborted);
                if (result.MessageType == WebSocketMessageType.Close) break;
                if (ms.Length + result.Count > 64 * 1024) throw new InvalidDataException("Message too large.");
                ms.Write(buffer, 0, result.Count);
            } while (!result.EndOfMessage);

            if (result.MessageType == WebSocketMessageType.Close) break;
            if (result.MessageType != WebSocketMessageType.Text) continue;
            using var doc = JsonDocument.Parse(ms.ToArray());
            var root = doc.RootElement;
            var type = root.TryGetProperty("type", out var t) ? t.GetString() : "";

            if (first)
            {
                first = false;
                var suppliedPin = root.TryGetProperty("pin", out var p) ? p.GetString() : null;
                if (type != "pair_request" || suppliedPin != pin || paired)
                {
                    await SendJsonAsync(socket, new { type = "pair_rejected" }, context.RequestAborted);
                    break;
                }

                Console.WriteLine("A phone is requesting access. Approve it here? (Y/N)");
                var approval = Console.ReadLine();
                if (!string.Equals(approval, "Y", StringComparison.OrdinalIgnoreCase))
                {
                    await SendJsonAsync(socket, new { type = "pair_rejected" }, context.RequestAborted);
                    break;
                }

                lock (gate) { paired = true; activeSocket = socket; }
                await SendJsonAsync(socket, new { type = "paired" }, context.RequestAborted);
                Console.WriteLine("Phone paired. Screen sharing starts only when requested in Android.");
                continue;
            }

            if (!paired || !ReferenceEquals(activeSocket, socket)) break;

            if (type == "screen_start")
            {
                if (localStream is null || localStream.IsCancellationRequested)
                {
                    localStream?.Dispose();
                    localStream = new CancellationTokenSource();
                    activeStream = localStream;
                    _ = StreamScreenAsync(socket, localStream.Token);
                }
                await SendJsonAsync(socket, new { type = "screen_started" }, context.RequestAborted);
            }
            else if (type == "screen_stop")
            {
                localStream?.Cancel();
                activeStream = null;
                await SendJsonAsync(socket, new { type = "screen_stopped" }, context.RequestAborted);
            }
            else if (type == "pointer")
            {
                var action = root.TryGetProperty("action", out var a) ? a.GetString() : "";
                var dx = root.TryGetProperty("dx", out var dxValue) && dxValue.TryGetInt32(out var parsedDx) ? Math.Clamp(parsedDx, -180, 180) : 0;
                var dy = root.TryGetProperty("dy", out var dyValue) && dyValue.TryGetInt32(out var parsedDy) ? Math.Clamp(parsedDy, -180, 180) : 0;
                try
                {
                    switch (action)
                    {
                        case "move": NativeMouse.Send(NativeMouse.MouseMove, dx, dy); break;
                        case "left_click": NativeMouse.Send(NativeMouse.LeftDown); NativeMouse.Send(NativeMouse.LeftUp); break;
                        case "right_click": NativeMouse.Send(NativeMouse.RightDown); NativeMouse.Send(NativeMouse.RightUp); break;
                        case "scroll": NativeMouse.Send(NativeMouse.Wheel, mouseData: unchecked((uint)(Math.Clamp(dy, -3, 3) * 120))); break;
                        default:
                            await SendJsonAsync(socket, new { type = "input_rejected" }, context.RequestAborted);
                            continue;
                    }
                    await SendJsonAsync(socket, new { type = "input_ok" }, context.RequestAborted);
                }
                catch (Exception ex)
                {
                    await SendJsonAsync(socket, new { type = "input_error", message = ex.Message }, context.RequestAborted);
                }
            }
            else if (type == "input_mode_request")
            {
                await SendJsonAsync(socket, new { type = "input_ready", controls = new[] { "relative_pointer", "left_click", "right_click", "scroll" } }, context.RequestAborted);
            }
        }
    }
    catch (OperationCanceledException) { }
    catch (WebSocketException) { }
    catch (Exception ex) { Console.WriteLine($"Client session ended: {ex.Message}"); }
    finally
    {
        localStream?.Cancel();
        lock (gate)
        {
            if (ReferenceEquals(activeSocket, socket))
            {
                activeSocket = null;
                paired = false;
                activeStream?.Cancel();
                activeStream = null;
            }
        }
    }
});

var ips = NetworkInterface.GetAllNetworkInterfaces()
    .Where(n => n.OperationalStatus == OperationalStatus.Up)
    .SelectMany(n => n.GetIPProperties().UnicastAddresses)
    .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a.Address))
    .Select(a => a.Address.ToString()).Distinct().ToArray();
var fingerprint = Convert.ToHexString(SHA256.HashData(certificate.RawData));

Console.Title = "Klewi Remote";
Console.ForegroundColor = ConsoleColor.Cyan;
Console.WriteLine(" KLEWI REMOTE — TEMPORARY SESSION");
Console.ResetColor();
Console.WriteLine("----------------------------------------------");
Console.WriteLine($"PIN: {pin}");
Console.WriteLine($"Port: {port}");
foreach (var ip in ips) Console.WriteLine($"Address: {ip}");
Console.WriteLine($"TLS certificate SHA-256: {fingerprint}");
Console.WriteLine("----------------------------------------------");
Console.WriteLine("Keep this window open while connected.");
Console.WriteLine("Pairing requires approval in this window.");
Console.WriteLine("Screen sharing is OFF until requested in Android.");
Console.WriteLine("Pointer input is enabled only after approved pairing.");
Console.WriteLine("Close this window or press CTRL+C to end the session.");
try { await app.RunAsync(); }
finally
{
    activeStream?.Cancel();
    lock (gate) { paired = false; activeSocket?.Abort(); }
    sendGate.Dispose();
    certificate.Dispose();
}

static class NativeMouse
{
    private const uint InputMouse = 0;
    public const uint MouseMove = 0x0001;
    public const uint LeftDown = 0x0002;
    public const uint LeftUp = 0x0004;
    public const uint RightDown = 0x0008;
    public const uint RightUp = 0x0010;
    public const uint Wheel = 0x0800;

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeInput { public uint type; public InputUnion data; }
    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion { [FieldOffset(0)] public MouseInput mouse; }
    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int dx, dy;
        public uint mouseData, flags, time;
        public UIntPtr extraInfo;
    }
    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, NativeInput[] inputs, int size);

    public static void Send(uint flags, int dx = 0, int dy = 0, uint mouseData = 0)
    {
        var input = new NativeInput
        {
            type = InputMouse,
            data = new InputUnion { mouse = new MouseInput { dx = dx, dy = dy, mouseData = mouseData, flags = flags, time = 0, extraInfo = UIntPtr.Zero } }
        };
        if (SendInput(1, new[] { input }, Marshal.SizeOf<NativeInput>()) != 1)
            throw new InvalidOperationException("Windows rejected the pointer input.");
    }
}
