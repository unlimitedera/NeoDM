// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
namespace NDM.Tests;

/// <summary>2.1.0 stage S8 (item 38): generated pictures for the auto-follow tests, shared by the core tests and the app tests. A face-like pattern and a plain moving block, as raw grey frames.</summary>
internal static class FollowFixtures
{
    /// <summary>A grey picture with a smooth bright face-like oval: eye sockets, brows, nose bridge and mouth darker, cheeks and forehead lighter, soft edges.</summary>
    internal static byte[] FacePicture(int w, int h, double cx, double cy, double size, int seed = 0)
    {
        var px = new double[w * h]; var rnd = new Random(seed);
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) px[y * w + x] = 105 + 18.0 * x / w + rnd.Next(-3, 4);
        void Blob(double ex, double ey, double rx, double ry, double value, double soft)
        {
            int x0 = Math.Max(0, (int)(ex - rx - 4)), x1 = Math.Min(w - 1, (int)(ex + rx + 4)), y0 = Math.Max(0, (int)(ey - ry - 4)), y1 = Math.Min(h - 1, (int)(ey + ry + 4));
            for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
            {
                double d = Math.Sqrt(Math.Pow((x - ex) / rx, 2) + Math.Pow((y - ey) / ry, 2)); double a = d <= 1 - soft ? 1 : d >= 1 ? 0 : (1 - d) / soft;
                px[y * w + x] = px[y * w + x] * (1 - a) + value * a;
            }
        }
        double s = size;
        Blob(cx, cy, s * 0.46, s * 0.58, 196, 0.25);                                 // the face
        Blob(cx - s * 0.20, cy - s * 0.10, s * 0.11, s * 0.055, 52, 0.6);            // eyes
        Blob(cx + s * 0.20, cy - s * 0.10, s * 0.11, s * 0.055, 52, 0.6);
        Blob(cx - s * 0.20, cy - s * 0.20, s * 0.14, s * 0.03, 105, 0.6);            // brows
        Blob(cx + s * 0.20, cy - s * 0.20, s * 0.14, s * 0.03, 105, 0.6);
        Blob(cx, cy + s * 0.08, s * 0.05, s * 0.16, 175, 0.6);                       // nose bridge a little darker than forehead, lighter than eyes
        Blob(cx, cy + s * 0.27, s * 0.15, s * 0.04, 70, 0.6);                        // mouth
        Blob(cx - s * 0.30, cy + s * 0.12, s * 0.11, s * 0.10, 214, 0.7);            // cheeks
        Blob(cx + s * 0.30, cy + s * 0.12, s * 0.11, s * 0.10, 214, 0.7);
        var o = new byte[w * h];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            double t = 0; int n = 0; for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) { int xx = Math.Clamp(x + dx, 0, w - 1), yy = Math.Clamp(y + dy, 0, h - 1); t += px[yy * w + xx]; n++; }
            o[y * w + x] = (byte)Math.Clamp(t / n, 0, 255);
        }
        return o;
    }


    /// <summary>Writes raw grey frames (25 per second) of a pattern that travels from fromX to toX (fractions of the width) at height y; a face-like pattern or, when face is false, a bright block on a plain textured picture.</summary>
    internal static void WriteMovingRaw(string raw, int w, int h, double seconds, double fromX, double toX, double y, double sizeFraction = 0.30, bool face = true)
    {
        int fps = 25, frames = (int)(seconds * fps);
        using var f = File.Create(raw);
        for (int i = 0; i < frames; i++)
        {
            double t = (double)i / Math.Max(1, frames - 1), cx = (fromX + (toX - fromX) * t) * w;
            byte[] pic;
            if (face) pic = FacePicture(w, h, cx, y * h, sizeFraction * h, i % 7);
            else
            {
                pic = new byte[w * h]; var rnd = new Random(i % 5);
                for (int yy = 0; yy < h; yy++) for (int xx = 0; xx < w; xx++) pic[yy * w + xx] = (byte)(110 + 12 * xx / w + rnd.Next(-2, 3));
                int bw = (int)(sizeFraction * h * 0.9), bh = (int)(sizeFraction * h * 1.2), bx = (int)(cx - bw / 2.0), by = (int)(y * h - bh / 2.0);
                for (int yy = Math.Max(0, by); yy < Math.Min(h, by + bh); yy++) for (int xx = Math.Max(0, bx); xx < Math.Min(w, bx + bw); xx++) pic[yy * w + xx] = 230;
            }
            f.Write(pic);
        }
    }
}
