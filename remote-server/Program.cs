using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Net.WebSockets;

const int port = 47821;
const int maxFrameWidth = 1280;
const long jpegQuality = 48;




sing System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Net.WebSockets;

const int port = 47821;
const int maxFrameWidth = 1280;
const long jpegQuality = 48;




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
