namespace DjiMic;

public static class BarTests
{
    public static void Run()
    {
        foreach (int size in new[] { 16, 28 })
        foreach (bool light in new[] { false, true })
        {
            int At(int[] pixels, double x, double y) =>
                pixels[(int)(y * size / 16) * size + (int)(x * size / 16)];
            int opaque = 255 << 24;
            int track = opaque | (light ? 0xA8B3BF : 0x46535F);
            int green = opaque | (light ? 0x137B50 : 0x6CDBAD);
            int amber = opaque | (light ? 0xAF6800 : 0xFFC363);
            int red = opaque | (light ? 0xBD282E : 0xFF6F77);
            for (int code = 1; code <= 7; code++)
            {
                int[] pixels = BarPixels.Render(size, light, code, 1);
                Check(pixels.Length == size * size && pixels.Any(p => (p >>> 24) is > 0 and < 255));
                Check(At(pixels, 8, 8) == 0 && At(pixels, 4, 0) == 0 && At(pixels, 12, 15.9) == 0);
                int fill = code <= 4 ? green : code == 5 ? amber : red;
                for (int band = 0; band < 6; band++)
                {
                    // Keep sample pixels clear of the antialiased warning outline.
                    double y = Math.Clamp(15 - (band + 0.5) * 14 / 6, 2.6, 13.4);
                    Check(At(pixels, 4, y) == (band < 7 - code ? fill : track));
                    Check(At(pixels, 12, y) == green);
                }
                if (code >= 5) Check(At(pixels, 1.5, 5) == fill);
            }

            var mixed = BarPixels.Render(size, light, 5, 7);
            Check(At(mixed, 4, 12) == amber && At(mixed, 12, 12) == track && At(mixed, 9.5, 5) == red);
            var missing = BarPixels.Render(size, light, -1, 0);
            Check(At(missing, 2.5, 4.5) != track && At(missing, 10.5, 4.5) == track);
            Check(At(missing, 10.5, 8) != track && At(missing, 2.5, 8) == track);
            var disconnected = BarPixels.Render(size, light, -1, -1);
            Check(At(disconnected, 10.5, 4.5) == At(missing, 2.5, 4.5));
        }
    }

    private static void Check(bool ok, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!ok) throw new Exception($"Tray bar test failed at line {line}");
    }
}
