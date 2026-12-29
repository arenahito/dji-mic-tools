namespace DjiMic;

public static class MicPixels
{
    // Top-down, premultiplied ARGB for a 32-bit Windows DIB.
    public static int[] Render(int size, bool light, int code)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size);
        ArgumentOutOfRangeException.ThrowIfLessThan(code, -1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(code, 7);
        int stroke = code switch
        {
            -1 => light ? 0x7C8896 : 0xA8B3C0,
            5 => light ? 0xAF6800 : 0xFFC363,
            6 or 7 => light ? 0xBD282E : 0xFF6F77,
            _ => light ? 0x20262D : 0xEFF4FA
        };
        int fill = code is >= 1 and <= 4 ? (light ? 0x137B50 : 0x6CDBAD) : stroke;
        double fillTop = 9.70 - (7 - code) * 7.10 / 6;
        const int samples = 8;
        double scale = 16.0 / (size * samples);
        var pixels = new int[checked(size * size)];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            int outlineHits = 0, fillHits = 0;
            for (int j = 0; j < samples; j++)
            for (int i = 0; i < samples; i++)
            {
                double u = (x * samples + i + 0.5) * scale;
                double v = (y * samples + j + 0.5) * scale;
                if (code == -1)
                {
                    double d = SegmentSquared(u, v, 2.6, 1.15, 13.4, 14.4);
                    if (d <= 0.725 * 0.725) outlineHits++;
                    if (d <= 1.5 * 1.5) continue;
                }

                // The outer and inner edges share the same four corner centres.
                double body = CornerSquared(u, v, 1.8, 3.0);
                if (body is >= (1.775 * 1.775) and <= (3.225 * 3.225)
                    || SegmentSquared(u, v, 8, 12.5, 8, 14.65) <= 0.75 * 0.75
                    || SegmentSquared(u, v, 5.1, 14.65, 10.9, 14.65) <= 0.75 * 0.75)
                    outlineHits++;
                else if (code == 0 && Question(u, v))
                    outlineHits++;
                else if (code is >= 1 and <= 6 && v >= fillTop && CornerSquared(u, v, 0.9, 2.0) <= 1.55 * 1.55)
                    fillHits++;
            }

            int Channel(int shift) => Average(((stroke >> shift) & 255) * outlineHits + ((fill >> shift) & 255) * fillHits);
            static int Average(int total) => (total + samples * samples / 2) / (samples * samples);
            pixels[y * size + x] = Average(255 * (outlineHits + fillHits)) << 24
                | Channel(16) << 16 | Channel(8) << 8 | Channel(0);
        }
        return pixels;
    }

    private static double CornerSquared(double x, double y, double halfWidth, double halfHeight)
    {
        double dx = Math.Max(Math.Abs(x - 8) - halfWidth, 0);
        double dy = Math.Max(Math.Abs(y - 6.15) - halfHeight, 0);
        return dx * dx + dy * dy;
    }

    private static double SegmentSquared(double x, double y, double x1, double y1, double x2, double y2)
    {
        double dx = x2 - x1, dy = y2 - y1;
        double t = Math.Clamp(((x - x1) * dx + (y - y1) * dy) / (dx * dx + dy * dy), 0, 1);
        double rx = x - x1 - t * dx, ry = y - y1 - t * dy;
        return rx * rx + ry * ry;
    }

    private static bool Question(double x, double y)
    {
        double r = Math.Sqrt((x - 8) * (x - 8) + (y - 4.65) * (y - 4.65));
        return (y <= 4.65 && Math.Abs(r - 1.5) <= 0.65)
            || SegmentSquared(x, y, 9.5, 4.65, 8, 6.15) <= 0.65 * 0.65
            || SegmentSquared(x, y, 8, 6.15, 8, 6.8) <= 0.65 * 0.65
            || (x - 8) * (x - 8) + (y - 8.95) * (y - 8.95) <= 0.75 * 0.75;
    }
}
