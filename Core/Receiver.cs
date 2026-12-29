using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace DjiMic;

public sealed class ReceiverMissingException() : IOException("DJI mobile receiver not found (WinUSB MI_06).");

public static class Receiver
{
    private const string PathPrefix = @"\\?\usb#vid_2ca3&pid_4011&mi_06#";
    private const byte BulkIn = 0x86;
    private const byte BulkOut = 0x06;
    private const uint PipeTransferTimeout = 3;
    private const int ErrorSemTimeout = 121;
    private const uint BufferSmall = 0x1A;

    public static void Read(Action<byte[]> receive, CancellationToken token, Func<OutgoingSetting?>? nextSetting = null)
    {
        if (token.IsCancellationRequested)
            return;

        var path = FindPath(new Guid("e3fac119-e898-44ee-8b2c-db35f5597ff6"))
            ?? FindPath(new Guid("dee824ef-729b-4a0e-9c14-b7117d33a817"))
            ?? throw ReceiverDriver.MissingInterface();

        const uint genericReadWrite = 0xC0000000, openExisting = 3, overlapped = 0x40000000;
        using var file = CreateFileW(path, genericReadWrite, FileShare.ReadWrite, 0, openExisting, overlapped, 0);
        if (file.IsInvalid)
            throw ReceiverDriver.MissingInterface(Failure("Open receiver"));
        if (!WinUsb_Initialize(file, out var usb))
            throw ReceiverDriver.MissingInterface(Failure("Initialize WinUSB"));
        try
        {
            // Bound synchronous reads on this handle so shutdown also works on a silent receiver.
            uint timeoutMs = 500;
            if (!WinUsb_SetPipePolicy(usb, BulkIn, PipeTransferTimeout, sizeof(uint), ref timeoutMs))
                throw Failure("Set read timeout");

            var buffer = new byte[4096];
            bool outputReady = false;
            while (!token.IsCancellationRequested)
            {
                if (nextSetting?.Invoke()?.Bytes is { } packet)
                {
                    if (!outputReady)
                    {
                        if (!WinUsb_SetPipePolicy(usb, BulkOut, PipeTransferTimeout, sizeof(uint), ref timeoutMs))
                            throw Failure("Set write timeout");
                        outputReady = true;
                    }
                    if (token.IsCancellationRequested) return;
                    if (!WinUsb_WritePipe(usb, BulkOut, packet, packet.Length, out int sent, 0))
                        throw Failure("Send setting");
                    if (sent != packet.Length) throw new IOException("Incomplete setting transfer.");
                }
                if (!WinUsb_ReadPipe(usb, BulkIn, buffer, buffer.Length, out int count, 0))
                {
                    if (Marshal.GetLastPInvokeError() == ErrorSemTimeout)
                        continue;
                    throw Failure("Read receiver");
                }
                if (count > 0 && !token.IsCancellationRequested)
                    receive(buffer[..count]);
            }
        }
        finally
        {
            WinUsb_Free(usb);
        }
    }

    private static string? FindPath(Guid interfaceClass)
    {
        const uint present = 0;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            uint status = CM_Get_Device_Interface_List_SizeW(out uint size, ref interfaceClass, null, present);
            if (status != 0)
                throw new IOException($"Cannot count USB interfaces (CM 0x{status:X}).");
            var paths = new char[size];
            status = CM_Get_Device_Interface_ListW(ref interfaceClass, null, paths, size, present);
            if (status == BufferSmall)
                continue;
            if (status != 0)
                throw new IOException($"Cannot enumerate USB interfaces (CM 0x{status:X}).");
            return new string(paths).Split('\0').FirstOrDefault(
                path => path.StartsWith(PathPrefix, StringComparison.OrdinalIgnoreCase));
        }
        throw new IOException("USB interfaces changed during enumeration.");
    }

    private static IOException Failure(string operation)
    {
        var error = new Win32Exception(Marshal.GetLastPInvokeError());
        return new IOException($"{operation} failed ({error.NativeErrorCode}): {error.Message}", error);
    }

    [DllImport("cfgmgr32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern uint CM_Get_Device_Interface_List_SizeW(
        out uint size, ref Guid interfaceClass, string? deviceId, uint flags);

    [DllImport("cfgmgr32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern uint CM_Get_Device_Interface_ListW(
        ref Guid interfaceClass, string? deviceId, [Out] char[] paths, uint size, uint flags);

    [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, FileShare share,
        nint security, uint disposition, uint flags, nint template);

    [DllImport("winusb.dll", SetLastError = true)]
    private static extern bool WinUsb_Initialize(SafeFileHandle file, out nint usb);

    [DllImport("winusb.dll", SetLastError = true)]
    private static extern bool WinUsb_SetPipePolicy(nint usb, byte pipe, uint policy, uint size, ref uint value);

    [DllImport("winusb.dll", SetLastError = true)]
    private static extern bool WinUsb_WritePipe(nint usb, byte pipe, [In] byte[] buffer,
        int size, out int transferred, nint overlapped);

    [DllImport("winusb.dll", SetLastError = true)]
    private static extern bool WinUsb_ReadPipe(nint usb, byte pipe, [Out] byte[] buffer,
        int size, out int transferred, nint overlapped);

    [DllImport("winusb.dll")]
    private static extern bool WinUsb_Free(nint usb);
}
