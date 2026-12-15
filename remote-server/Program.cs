using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;

const int port = 47821;
var pin = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
var certPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KlewiRemote", "remote.pfx");
Directory.CreateDirectory(Path.GetDirectoryName(certPath)!);

X509Certificate2 certificate;
if (File.Exists(certPath))
{
    var passwordPath = Path.ChangeExtension(certPath, ".password");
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
    File.WriteAllText(Path.ChangeExtension(certPath, ".password"), password);
    certificate = new X509Certificate2(generated.Export(X509ContentType.Pfx, password), password);
    File.WriteAllBytes(certPath, certificate.Export(X509ContentType.Pfx, password));
    Console.WriteLine("Created a local TLS certificate. Keep this PC's certificate private.");
}

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(options =>
{
    options.Listen(IPAddress.Any, port, listen => listen.UseHttps(certificate));
});
var app = builder.Build();
app.UseWebSockets();

var paired = false;
var activeSocket = (System.Net.WebSockets.WebSocket?)null;
var gate = new object();

app.MapGet("/", () => Results.Json(new { app = "Klewi Remote", protocol = 1, status = "waiting" }));
app.Map("/remote", async context =>
{
    if (!context.WebSockets.IsWebSocketRequest)
    {
        context.Response.StatusCode = 400;
        return;
    }

    using var socket = await context.WebSockets.AcceptWebSocketAsync();
    var buffer = new byte[4096];
    var first = true;
    while (socket.State == System.Net.WebSockets.WebSocketState.Open)
    {
        using var ms = new MemoryStream();
        System.Net.WebSockets.WebSocketReceiveResult result;
        do
        {
            result = await socket.ReceiveAsync(buffer, CancellationToken.None);
            if (result.MessageType == System.Net.WebSockets.WebSocketMessageType.Close)
                break;
            ms.Write(buffer, 0, result.Count);
        } while (!result.EndOfMessage);

        if (result.MessageType == System.Net.WebSockets.WebSocketMessageType.Close) break;
        var raw = Encoding.UTF8.GetString(ms.ToArray());
        using var doc = JsonDocument.Parse(raw);
        var type = doc.RootElement.TryGetProperty("type", out var t) ? t.GetString() : "";

        if (first)
        {
            first = false;
            var suppliedPin = doc.RootElement.TryGetProperty("pin", out var p) ? p.GetString() : null;
            if (type != "pair_request" || suppliedPin != pin || paired)
            {
                await socket.SendAsync(Encoding.UTF8.GetBytes("{\"type\":\"pair_rejected\"}"),
                    System.Net.WebSockets.WebSocketMessageType.Text, true, CancellationToken.None);
                break;
            }
            Console.WriteLine("A phone is requesting access. Approve it here? (Y/N)");
            var approval = Console.ReadLine();
            if (!string.Equals(approval, "Y", StringComparison.OrdinalIgnoreCase))
            {
                await socket.SendAsync(Encoding.UTF8.GetBytes("{\"type\":\"pair_rejected\"}"),
                    System.Net.WebSockets.WebSocketMessageType.Text, true, CancellationToken.None);
                break;
            }
            lock (gate) { paired = true; activeSocket = socket; }
            await socket.SendAsync(Encoding.UTF8.GetBytes("{\"type\":\"paired\"}"),
                System.Net.WebSockets.WebSocketMessageType.Text, true, CancellationToken.None);
            Console.WriteLine("Phone paired. This prototype accepts the session but does not yet stream the desktop.");
            continue;
        }

        if (type == "screen_request" || type == "input_mode_request")
        {
            var response = JsonSerializer.Serialize(new { type = "feature_unavailable", feature = type });
            await socket.SendAsync(Encoding.UTF8.GetBytes(response),
                System.Net.WebSockets.WebSocketMessageType.Text, true, CancellationToken.None);
        }
    }
    lock (gate) { if (ReferenceEquals(activeSocket, socket)) { activeSocket = null; paired = false; } }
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
Console.WriteLine("Close this window or press CTRL+C to end the session.");
Console.WriteLine("NOTE: Screen streaming and remote input are not implemented in this prototype.");
try { await app.RunAsync(); }
finally { lock (gate) { paired = false; activeSocket?.Abort(); } certificate.Dispose(); }
