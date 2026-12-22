using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace MicMiniStatus;

/// <summary>
/// 수신기의 제어 인터페이스(MI_06)에만 Windows 내장 WinUSB 드라이버를 연결한다. 관리자 권한이 필요하다.
/// 오디오(MI_01)와 HID(MI_00)는 건드리지 않는다.
/// </summary>
static class DriverInstaller
{
    const string HardwareId = @"USB\VID_2CA3&PID_4011&MI_06";
    const string DriverSection = "WINUSB";
    static readonly Guid UsbDeviceClass = new("88BAE032-5A81-49f0-BC3D-A4FF138216D6");

    /// <returns>연결된 수신기의 MI_06 장치 인스턴스 ID. 수신기가 없으면 null.</returns>
    public static string? FindControlInterface()
    {
        const int filterEnumerator = 1, filterPresent = 0x100;
        if (CM_Get_Device_ID_List_SizeW(out int length, "USB", filterEnumerator | filterPresent) != 0) return null;
        var buffer = new char[length];
        if (CM_Get_Device_ID_ListW("USB", buffer, length, filterEnumerator | filterPresent) != 0) return null;
        return new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault(id => id.StartsWith(HardwareId + @"\", StringComparison.OrdinalIgnoreCase));
    }

    public static void Install()
    {
        string instanceId = FindControlInterface()
            ?? throw new InvalidOperationException("DJI 수신기를 찾지 못했습니다. USB 연결을 확인하세요.");

        // WinUSB가 시작할 때 이 GUID로 장치 인터페이스를 등록하므로 드라이버 연결 전에 기록한다.
        using (var key = Registry.LocalMachine.CreateSubKey($@"SYSTEM\CurrentControlSet\Enum\{instanceId}\Device Parameters"))
            key.SetValue("DeviceInterfaceGUIDs", new[] { Receiver.InterfaceGuid.ToString("B") }, RegistryValueKind.MultiString);

        IntPtr set = SetupDiCreateDeviceInfoList(IntPtr.Zero, IntPtr.Zero);
        if (set == new IntPtr(-1)) throw new Win32Exception();
        try
        {
            var device = new DevInfo { Size = Marshal.SizeOf<DevInfo>() };
            Check(SetupDiOpenDeviceInfoW(set, instanceId, IntPtr.Zero, 0, ref device));

            // 드라이버가 없는 장치는 클래스도 없다. 클래스를 지정해야 내장 드라이버 목록을 만들 수 있다.
            const int classGuidProperty = 8;
            byte[] classGuid = System.Text.Encoding.Unicode.GetBytes(UsbDeviceClass.ToString("B") + "\0");
            Check(SetupDiSetDeviceRegistryPropertyW(set, ref device, classGuidProperty, classGuid, classGuid.Length));

            const int enumSingleInf = 0x10000, allowExcludedDrivers = 0x800, classDriver = 1;
            var options = new InstallParams { Size = Marshal.SizeOf<InstallParams>() };
            Check(SetupDiGetDeviceInstallParamsW(set, ref device, ref options));
            options.Flags |= enumSingleInf;
            options.FlagsEx |= allowExcludedDrivers;
            options.DriverPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "INF", "winusb.inf");
            Check(SetupDiSetDeviceInstallParamsW(set, ref device, ref options));
            Check(SetupDiBuildDriverInfoList(set, ref device, classDriver));

            var driver = new DriverInfo { Size = Marshal.SizeOf<DriverInfo>() };
            for (int i = 0; ; i++)
            {
                Check(SetupDiEnumDriverInfoW(set, ref device, classDriver, i, ref driver));
                if (SectionOf(set, ref device, ref driver) == DriverSection) break;
            }
            Check(SetupDiSetSelectedDriverW(set, ref device, ref driver));
            Check(DiInstallDevice(IntPtr.Zero, set, ref device, ref driver, 0, out _));
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(set);
        }
    }

    /// <summary>드라이버 이름은 Windows 언어에 따라 번역되므로 INF 섹션 이름으로 구분한다.</summary>
    static string SectionOf(IntPtr set, ref DevInfo device, ref DriverInfo driver)
    {
        // SP_DRVINFO_DETAIL_DATA_W (x64): 고정 크기 1584바이트, SectionName[256]은 32바이트 위치에 있다.
        const int fixedSize = 1584, sectionOffset = 32, sectionBytes = 512;
        var detail = new byte[8192];
        BitConverter.TryWriteBytes(detail, fixedSize);
        Check(SetupDiGetDriverInfoDetailW(set, ref device, ref driver, detail, detail.Length, out _));
        return System.Text.Encoding.Unicode.GetString(detail, sectionOffset, sectionBytes).Split('\0')[0];
    }

    static void Check(bool ok)
    {
        if (!ok) throw new Win32Exception();
    }

    [StructLayout(LayoutKind.Sequential)]
    struct DevInfo { public int Size; public Guid Class; public int DevInst; public IntPtr Reserved; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct InstallParams
    {
        public int Size, Flags, FlagsEx;
        public IntPtr Parent, MsgHandler, MsgContext, FileQueue, ClassReserved;
        public int Reserved;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string DriverPath;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DriverInfo
    {
        public int Size, DriverType;
        public IntPtr Reserved;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Description;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Manufacturer;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Provider;
        public long Date, Version;
    }

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_ID_List_SizeW(out int length, string filter, int flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_ID_ListW(string filter, [Out] char[] buffer, int length, int flags);
    [DllImport("setupapi.dll", SetLastError = true)] static extern IntPtr SetupDiCreateDeviceInfoList(IntPtr classGuid, IntPtr parent);
    [DllImport("setupapi.dll", SetLastError = true)] static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SetupDiOpenDeviceInfoW(IntPtr set, string id, IntPtr parent, int flags, ref DevInfo device);
    [DllImport("setupapi.dll", SetLastError = true)] static extern bool SetupDiSetDeviceRegistryPropertyW(IntPtr set, ref DevInfo device, int property, byte[] data, int size);
    [DllImport("setupapi.dll", SetLastError = true)] static extern bool SetupDiGetDeviceInstallParamsW(IntPtr set, ref DevInfo device, ref InstallParams options);
    [DllImport("setupapi.dll", SetLastError = true)] static extern bool SetupDiSetDeviceInstallParamsW(IntPtr set, ref DevInfo device, ref InstallParams options);
    [DllImport("setupapi.dll", SetLastError = true)] static extern bool SetupDiBuildDriverInfoList(IntPtr set, ref DevInfo device, int type);
    [DllImport("setupapi.dll", SetLastError = true)] static extern bool SetupDiEnumDriverInfoW(IntPtr set, ref DevInfo device, int type, int index, ref DriverInfo driver);
    [DllImport("setupapi.dll", SetLastError = true)] static extern bool SetupDiGetDriverInfoDetailW(IntPtr set, ref DevInfo device, ref DriverInfo driver, byte[] detail, int size, out int required);
    [DllImport("setupapi.dll", SetLastError = true)] static extern bool SetupDiSetSelectedDriverW(IntPtr set, ref DevInfo device, ref DriverInfo driver);
    [DllImport("newdev.dll", SetLastError = true)] static extern bool DiInstallDevice(IntPtr parent, IntPtr set, ref DevInfo device, ref DriverInfo driver, int flags, out bool reboot);
}
