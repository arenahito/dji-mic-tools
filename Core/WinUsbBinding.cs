using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace DjiMic;

internal static class WinUsbBinding
{
    private const int MaxPath = 260, LineLength = 256;
    private const uint ClassDriver = 1;
    private const int InvalidData = 13, NoMoreItems = 259, InsufficientBuffer = 122;

    internal static void VerifyInboxDriver(string? instanceId = null)
    {
        using var set = SelectInboxDriver(out string inf);
        if (instanceId != null) OpenReceiver(set, instanceId, inf);
    }

    internal static bool Install(string instanceId, Func<bool> stillApproved)
    {
        using var set = SelectInboxDriver(out string inf);
        var (device, driver) = OpenReceiver(set, instanceId, inf);
        if (!stillApproved()) throw Failure(InvalidData);
        if (!DiInstallDevice(0, set, ref device, ref driver, 0, out bool rebootNeeded)) throw Failure();
        return rebootNeeded;
    }

    private static (DeviceInfo, DriverInfo) OpenReceiver(DeviceInfoSet set, string instanceId, string inf)
    {
        if (!ReceiverDriver.IsTarget(instanceId)) throw Failure(InvalidData);

        // Inherit the exact selected node even if the device has no setup class yet.
        const uint inheritClassDrivers = 2;
        var device = new DeviceInfo { Size = Marshal.SizeOf<DeviceInfo>() };
        if (!SetupDiOpenDeviceInfoW(set, instanceId, 0, inheritClassDrivers, ref device)) throw Failure();
        var driver = new DriverInfo { Size = Marshal.SizeOf<DriverInfo>() };
        if (!SetupDiGetSelectedDriverW(set, ref device, ref driver)) throw Failure();
        if (!Matches(set, driver, inf, device)) throw Failure(InvalidData);

        // OpenDeviceInfo can also return a disconnected device. Locate without CM_LOCATE_DEVNODE_PHANTOM.
        if (CM_Locate_DevNodeW(out uint present, instanceId, 0) != 0 || present != device.DevInst)
            throw Failure(InvalidData);
        return (device, driver);
    }

    private static DeviceInfoSet SelectInboxDriver(out string inf)
    {
        if (!OperatingSystem.IsWindows() ||
            RuntimeInformation.ProcessArchitecture is not (Architecture.X64 or Architecture.Arm64))
            throw Failure(InvalidData);
        var windows = new StringBuilder(MaxPath);
        uint length = GetSystemWindowsDirectoryW(windows, MaxPath);
        if (length == 0) throw Failure();
        inf = Path.Combine(windows.ToString(), "INF", "winusb.inf");
        if (length >= MaxPath || inf.Length >= MaxPath) throw Failure(InvalidData);

        // A device-specific class driver list would exclude USBDevice on an unconfigured interface.
        var set = SetupDiCreateDeviceInfoList(0, 0);
        if (set.IsInvalid) throw Failure();
        try
        {
            const uint enumSingleInf = 0x10000, allowExcludedDrivers = 0x800;
            var options = new InstallParams { Size = Marshal.SizeOf<InstallParams>() };
            if (!SetupDiGetDeviceInstallParamsW(set, 0, ref options)) throw Failure();
            options.Flags |= enumSingleInf;
            options.FlagsEx |= allowExcludedDrivers;
            options.DriverPath = inf;
            if (!SetupDiSetDeviceInstallParamsW(set, 0, ref options) ||
                !SetupDiBuildDriverInfoList(set, 0, ClassDriver)) throw Failure();

            DriverInfo? match = null;
            for (uint i = 0; ; i++)
            {
                var driver = new DriverInfo { Size = Marshal.SizeOf<DriverInfo>() };
                if (!SetupDiEnumDriverInfoW(set, 0, ClassDriver, i, ref driver))
                {
                    int error = Marshal.GetLastPInvokeError();
                    if (error == NoMoreItems) break;
                    throw Failure(error);
                }
                if (!Matches(set, driver, inf)) continue;
                if (match.HasValue) throw Failure(InvalidData);
                match = driver;
            }
            if (match is not { } selected) throw Failure(InvalidData);
            if (!SetupDiSetSelectedDriverW(set, 0, ref selected)) throw Failure();
            return set;
        }
        catch
        {
            set.Dispose();
            throw;
        }
    }

    private static bool Matches(DeviceInfoSet set, DriverInfo driver, string inf, DeviceInfo? receiver = null)
    {
        bool GetDetail(nint data, int capacity, out int required) => receiver is { } device
            ? SetupDiGetDriverInfoDetailW(set, ref device, ref driver, data, capacity, out required)
            : SetupDiGetDriverInfoDetailW(set, 0, ref driver, data, capacity, out required);

        // cbSize is the fixed SDK structure size. HardwareID is a variable-length MULTI_SZ.
        if (!GetDetail(0, 0, out int bytes) &&
            Marshal.GetLastPInvokeError() != InsufficientBuffer) throw Failure();
        int size = Marshal.SizeOf<DriverDetail>();
        if (bytes < size || bytes > 1024 * 1024) throw Failure(InvalidData);
        nint buffer = Marshal.AllocHGlobal(bytes);
        try
        {
            Marshal.WriteInt32(buffer, size);
            if (!GetDetail(buffer, bytes, out _)) throw Failure();
            var detail = Marshal.PtrToStructure<DriverDetail>(buffer);
            int offset = Marshal.OffsetOf<DriverDetail>(nameof(DriverDetail.HardwareId)).ToInt32();
            string ids = Marshal.PtrToStringUni(buffer + offset, (bytes - offset) / 2)!;
            return string.Equals(detail.InfFileName, inf, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(detail.SectionName, "WINUSB", StringComparison.OrdinalIgnoreCase) &&
                ids.StartsWith("USB\\MS_COMP_WINUSB\0", StringComparison.OrdinalIgnoreCase);
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    private static IOException Failure(int? code = null) =>
        new($"WinUSB setup failed (0x{code ?? Marshal.GetLastPInvokeError():X8}).");

    private sealed class DeviceInfoSet : SafeHandleMinusOneIsInvalid
    {
        public DeviceInfoSet() : base(true) { }
        protected override bool ReleaseHandle() => SetupDiDestroyDeviceInfoList(handle);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DeviceInfo
    {
        public int Size;
        public Guid ClassGuid;
        public uint DevInst;
        public nuint Reserved;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct InstallParams
    {
        public int Size;
        public uint Flags, FlagsEx;
        public nint Parent, Callback, Context, Queue, ClassReserved;
        public uint Reserved;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = MaxPath)] public string DriverPath;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DriverInfo
    {
        public int Size, Type;
        public nuint Reserved;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = LineLength)] public string Description;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = LineLength)] public string Manufacturer;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = LineLength)] public string Provider;
        public System.Runtime.InteropServices.ComTypes.FILETIME Date;
        public ulong Version;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DriverDetail
    {
        public int Size;
        public System.Runtime.InteropServices.ComTypes.FILETIME Date;
        public uint CompatOffset, CompatLength;
        public nuint Reserved;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = LineLength)] public string SectionName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = MaxPath)] public string InfFileName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = LineLength)] public string Description;
        public ushort HardwareId;
    }

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern uint GetSystemWindowsDirectoryW(StringBuilder path, uint size);

    [DllImport("cfgmgr32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int CM_Locate_DevNodeW(out uint devInst, string instanceId, uint flags);

    [DllImport("setupapi.dll", ExactSpelling = true, SetLastError = true)]
    private static extern DeviceInfoSet SetupDiCreateDeviceInfoList(nint setupClass, nint parent);

    [DllImport("setupapi.dll", ExactSpelling = true)]
    private static extern bool SetupDiDestroyDeviceInfoList(nint set);

    [DllImport("setupapi.dll", ExactSpelling = true, SetLastError = true)]
    private static extern bool SetupDiGetDeviceInstallParamsW(DeviceInfoSet set, nint device, ref InstallParams options);

    [DllImport("setupapi.dll", ExactSpelling = true, SetLastError = true)]
    private static extern bool SetupDiSetDeviceInstallParamsW(DeviceInfoSet set, nint device, ref InstallParams options);

    [DllImport("setupapi.dll", ExactSpelling = true, SetLastError = true)]
    private static extern bool SetupDiBuildDriverInfoList(DeviceInfoSet set, nint device, uint type);

    [DllImport("setupapi.dll", ExactSpelling = true, SetLastError = true)]
    private static extern bool SetupDiEnumDriverInfoW(DeviceInfoSet set, nint device, uint type, uint index, ref DriverInfo driver);

    [DllImport("setupapi.dll", ExactSpelling = true, SetLastError = true)]
    private static extern bool SetupDiGetDriverInfoDetailW(DeviceInfoSet set, nint device, ref DriverInfo driver,
        nint detail, int bytes, out int required);

    [DllImport("setupapi.dll", ExactSpelling = true, SetLastError = true)]
    private static extern bool SetupDiGetDriverInfoDetailW(DeviceInfoSet set, ref DeviceInfo device, ref DriverInfo driver,
        nint detail, int bytes, out int required);

    [DllImport("setupapi.dll", ExactSpelling = true, SetLastError = true)]
    private static extern bool SetupDiSetSelectedDriverW(DeviceInfoSet set, nint device, ref DriverInfo driver);

    [DllImport("setupapi.dll", ExactSpelling = true, SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool SetupDiOpenDeviceInfoW(DeviceInfoSet set, string instanceId, nint parent,
        uint flags, ref DeviceInfo device);

    [DllImport("setupapi.dll", ExactSpelling = true, SetLastError = true)]
    private static extern bool SetupDiGetSelectedDriverW(DeviceInfoSet set, ref DeviceInfo device, ref DriverInfo driver);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("newdev.dll", ExactSpelling = true, SetLastError = true)]
    private static extern bool DiInstallDevice(nint parent, DeviceInfoSet set, ref DeviceInfo device,
        ref DriverInfo driver, uint flags, out bool rebootNeeded);
}
