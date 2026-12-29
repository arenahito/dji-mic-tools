using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace DjiMic;

public sealed class DriverRequiredException(ReceiverDriver target)
    : IOException("WinUSB setup required. Open Settings to continue.")
{
    public ReceiverDriver Target { get; } = target;
}

public sealed record ReceiverDriver(string Instance, string Service, string Driver)
{
    private const string Prefix = @"USB\VID_2CA3&PID_4011&MI_06\";
    public bool IsWinUsb => Service.Equals("WinUSB", StringComparison.OrdinalIgnoreCase);
    public bool ReplacesDriver => Service.Length != 0 || Driver.Length != 0;
    public bool Eligible => IsTarget(Instance) && !IsWinUsb;
    // Pass only a fingerprint across the elevation boundary, never the device instance path.
    public string Fingerprint => Convert.ToHexString(SHA256.HashData(
        Encoding.UTF8.GetBytes(string.Join('\0', Instance, Service, Driver))));

    public static bool IsTarget(string instance) =>
        instance.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) &&
        instance.Length > Prefix.Length && instance.Length < 200 &&
        !instance.AsSpan(Prefix.Length).ContainsAny('\\', '/', '\0');

    public static ReceiverDriver? Inspect()
    {
        const uint presentUsb = 0x101; // CM_GETIDLIST_FILTER_PRESENT | ENUMERATOR
        Check(CM_Get_Device_ID_List_SizeW(out uint size, "USB", presentUsb));
        var ids = new char[size];
        Check(CM_Get_Device_ID_ListW("USB", ids, size, presentUsb));
        var matches = new string(ids).Split('\0').Where(IsTarget).Take(2).ToArray();
        if (matches.Length == 0) return null;
        if (matches.Length > 1) throw new IOException("Connect only one DJI mobile receiver for setup.");
        Check(CM_Locate_DevNodeW(out uint node, matches[0], 0));
        return new(matches[0], Property(node, 5), Property(node, 10)); // CM_DRP_SERVICE, CM_DRP_DRIVER
    }

    internal static IOException MissingInterface(IOException? original = null)
    {
        var target = Inspect();
        if (target == null) return new ReceiverMissingException();
        if (target.IsWinUsb) return original ?? new IOException("WinUSB is installed. Reconnect the receiver.");
        return new DriverRequiredException(target);
    }

    public static bool Install(string fingerprint, Func<ReceiverDriver, bool> confirm) =>
        Apply(fingerprint, Inspect, confirm, WinUsbBinding.Install);

    internal static bool Apply(string fingerprint, Func<ReceiverDriver?> inspect,
        Func<ReceiverDriver, bool> confirm, Func<string, Func<bool>, bool> install)
    {
        var target = inspect();
        if (target is not { Eligible: true } || target.Fingerprint != fingerprint)
            throw new IOException("Receiver or driver changed.");
        if (!confirm(target)) throw new OperationCanceledException();
        return install(target.Instance, () => inspect() == target);
    }

    private static string Property(uint node, uint property)
    {
        var data = new StringBuilder(512);
        uint bytes = (uint)data.Capacity * 2;
        uint result = CM_Get_DevNode_Registry_PropertyW(node, property, out uint type, data, ref bytes, 0);
        if (result == 0x25) return ""; // CR_NO_SUCH_VALUE
        Check(result);
        if (type != 1) throw new IOException("Unexpected driver information.");
        return data.ToString();
    }

    private static void Check(uint status)
    {
        if (status != 0) throw new IOException($"Cannot check receiver driver (CM 0x{status:X}).");
    }

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint CM_Get_Device_ID_List_SizeW(out uint size, string filter, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint CM_Get_Device_ID_ListW(string filter, [Out] char[] ids, uint size, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint CM_Locate_DevNodeW(out uint node, string instance, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint CM_Get_DevNode_Registry_PropertyW(uint node, uint prop, out uint type,
        StringBuilder value, ref uint length, uint flags);
}
