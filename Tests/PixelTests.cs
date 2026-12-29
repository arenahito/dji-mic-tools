namespace DjiMic;

public static class PixelTests
{
    public static void Run()
    {
        foreach (int size in new[] { 16, 20, 24, 28, 32, 48 })
        {
            int coverage = int.MaxValue;
            for (int code = 1; code <= 7; code++)
            {
                var pixels = MicPixels.Render(size, false, code);
                Check(pixels.Length == size * size && pixels[0] == 0 && pixels[^1] == 0);
                Check(pixels.Any(p => (p >>> 24) is > 0 and < 255));
                int next = pixels.Sum(p => p >>> 24);
                Check(next < coverage);
                coverage = next;
            }
        }

        foreach (bool light in new[] { false, true })
        {
            int At(int code, int x, int y) => MicPixels.Render(32, light, code)[y * 32 + x];
            int opaque = 255 << 24;
            Check(At(1, 16, 7) == (opaque | (light ? 0x137B50 : 0x6CDBAD)));
            Check(At(4, 16, 7) == 0);
            Check(At(5, 16, 16) == (opaque | (light ? 0xAF6800 : 0xFFC363)));
            Check(At(6, 16, 18) == (opaque | (light ? 0xBD282E : 0xFF6F77)));
            Check(At(7, 16, 18) == 0 && At(7, 16, 29) != 0);
            Check(At(0, 16, 6) != 0 && At(0, 16, 15) == 0);
            Check(At(-1, 16, 15) == (opaque | (light ? 0x7C8896 : 0xA8B3C0)));
        }
    }

    private static void Check(bool ok, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!ok) throw new Exception($"Mic icon test failed at line {line}");
    }
}
