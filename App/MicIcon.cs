using System.ComponentModel;
using System.Runtime.InteropServices;

namespace DjiMic;

internal static class MicIcon
{
    // CreateIconIndirect copies both bitmaps. The caller owns only the resulting HICON.
    public static nint Create(int size, bool light, int code)
    {
        var pixels = MicPixels.Render(size, light, code);
        var header = new BitmapHeader
        {
            Size = Marshal.SizeOf<BitmapHeader>(), Width = size, Height = -size, Planes = 1, Bits = 32
        };
        var info = new IconInfo { Icon = 1 };
        try
        {
            info.Color = CreateDIBSection(0, ref header, 0, out var bits, 0, 0);
            if (info.Color == 0) throw new Win32Exception();
            Marshal.Copy(pixels, 0, bits, pixels.Length);
            int stride = ((size + 15) / 16) * 2;
            info.Mask = CreateBitmap(size, size, 1, 1, new byte[stride * size]);
            if (info.Mask == 0) throw new Win32Exception();
            nint icon = CreateIconIndirect(ref info);
            return icon != 0 ? icon : throw new Win32Exception();
        }
        finally
        {
            if (info.Mask != 0) DeleteObject(info.Mask);
            if (info.Color != 0) DeleteObject(info.Color);
        }
    }

    [StructLayout(LayoutKind.Sequential, Size = 40)]
    private struct BitmapHeader
    {
        public int Size, Width, Height;
        public ushort Planes, Bits;
        public int Compression, ImageSize, XPelsPerMeter, YPelsPerMeter, ColorsUsed, ColorsImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IconInfo
    {
        public int Icon, XHotspot, YHotspot;
        public nint Mask, Color;
    }

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern nint CreateDIBSection(nint dc, ref BitmapHeader header, uint usage, out nint bits, nint section, uint offset);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern nint CreateBitmap(int width, int height, uint planes, uint bitsPerPixel, byte[] bits);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint CreateIconIndirect(ref IconInfo info);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(nint obj);
}
