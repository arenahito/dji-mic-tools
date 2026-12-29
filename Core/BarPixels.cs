namespace DjiMic;

public static class BarPixels
{
    // Top-down premultiplied ARGB, sampled directly at the shell's icon size.
    public static int[] Render(int size, bool light, int left, int right)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size);
        ArgumentOutOfRangeException.ThrowIfLessThan(left, -1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(left, 7);
        ArgumentOutOfRangeException.ThrowIfLessThan(right, -1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(right, 7);

        const int samples = 8;
        const int count = samples * samples;
        var pixels = new int[checked(size * size)];
        double step = 16.0 / (size * samples);
        int track = light ? 0xA8B3BF : 0x46535F;
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            int alpha = 0, red = 0, green = 0, blue = 0;
            for (int j = 0; j < samples; j++)
            for (int i = 0; i < samples; i++)
            {
                double u = (x * samples + i + 0.5) * step;
                double v = (y * samples + j + 0.5) * step - 8;
                int code = u < 8 ? left : right;
                u -= u < 8 ? 4 : 12;

                // Each track is 6 × 14 with a 1.1 radius. Inset edges share corner centres.
                double dx = Math.Max(0, Math.Abs(u) - 1.9);
                double dy = Math.Max(0, Math.Abs(v) - 5.9);
                double d = dx * dx + dy * dy;
                if (d > 1.1 * 1.1) continue;

                bool marked = code switch
                {
                    -1 => Math.Abs(u - v * 0.48) <= 0.78,
                    0 => Math.Abs(u) <= 2 && Math.Abs(v) <= 0.85,
                    _ => v >= 7 - (7 - code) * 14.0 / 6 || (code >= 5 && d > 0.1 * 0.1)
                };
                int color = !marked ? track : code switch
                {
                    <= 0 => light ? 0x404B57 : 0xD1D9E3,
                    <= 4 => light ? 0x137B50 : 0x6CDBAD,
                    5 => light ? 0xAF6800 : 0xFFC363,
                    _ => light ? 0xBD282E : 0xFF6F77
                };
                alpha += 255;
                red += color >> 16;
                green += (color >> 8) & 255;
                blue += color & 255;
            }

            static int Average(int sum) => (sum + count / 2) / count;
            pixels[y * size + x] = Average(alpha) << 24 | Average(red) << 16 | Average(green) << 8 | Average(blue);
        }
        return pixels;
    }
}
