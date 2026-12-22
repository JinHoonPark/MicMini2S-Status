using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace MicMiniStatus;

/// <summary>WinUSB로 수신기의 상태 스트림을 읽는다. 읽기만 하고 수신기에 명령을 보내지 않는다.</summary>
sealed class Receiver : IDisposable
{
    public static readonly Guid InterfaceGuid = new("6B1B9B0C-5C0E-4E0B-9A53-2D0E6C1F4A11");
    const byte InPipe = 0x86;

    readonly SafeFileHandle file;
    readonly IntPtr usb;
    readonly byte[] chunk = new byte[512];
    readonly List<byte> buffer = [];

    Receiver(string path)
    {
        const uint readWrite = 0xC0000000, shareReadWrite = 3, openExisting = 3, overlapped = 0x40000000;
        file = CreateFileW(path, readWrite, shareReadWrite, IntPtr.Zero, openExisting, overlapped, IntPtr.Zero);
        if (file.IsInvalid) throw new Win32Exception();
        if (!WinUsb_Initialize(file, out usb))
        {
            var error = new Win32Exception();
            file.Dispose();
            throw error;
        }
        const int transferTimeout = 3;
        int milliseconds = 1000;
        WinUsb_SetPipePolicy(usb, InPipe, transferTimeout, sizeof(int), ref milliseconds);
    }

    /// <returns>드라이버가 연결된 수신기가 없으면 null.</returns>
    public static Receiver? Open()
    {
        Guid guid = InterfaceGuid;
        if (CM_Get_Device_Interface_List_SizeW(out int length, ref guid, null, 0) != 0) return null;
        var list = new char[length];
        if (CM_Get_Device_Interface_ListW(ref guid, null, list, length, 0) != 0) return null;
        string path = new string(list).Split('\0')[0];
        return path.Length == 0 ? null : new Receiver(path);
    }

    /// <summary>최대 1초 동안 데이터를 기다려 완성된 프레임을 돌려준다. 수신기가 빠지면 예외가 난다.</summary>
    public IEnumerable<byte[]> Read()
    {
        const int timedOut = 121;
        if (!WinUsb_ReadPipe(usb, InPipe, chunk, chunk.Length, out int count, IntPtr.Zero))
        {
            int error = Marshal.GetLastWin32Error();
            if (error != timedOut) throw new Win32Exception(error);
        }
        buffer.AddRange(chunk.AsSpan(0, count));
        while (Protocol.TakeFrame(buffer) is { } frame) yield return frame;
    }

    public void Dispose()
    {
        WinUsb_Free(usb);
        file.Dispose();
    }

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_Interface_List_SizeW(out int length, ref Guid guid, string? id, int flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_Interface_ListW(ref Guid guid, string? id, [Out] char[] buffer, int length, int flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
    [DllImport("winusb.dll", SetLastError = true)] static extern bool WinUsb_Initialize(SafeFileHandle file, out IntPtr usb);
    [DllImport("winusb.dll")] static extern bool WinUsb_Free(IntPtr usb);
    [DllImport("winusb.dll")] static extern bool WinUsb_SetPipePolicy(IntPtr usb, byte pipe, int policy, int size, ref int value);
    [DllImport("winusb.dll", SetLastError = true)] static extern bool WinUsb_ReadPipe(IntPtr usb, byte pipe, byte[] buffer, int length, out int count, IntPtr overlapped);
}
