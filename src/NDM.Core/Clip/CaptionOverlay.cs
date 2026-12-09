// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.IO.Compression;

namespace NDM.Core;

/// <summary>Makes the see-through picture of the captions from two renderings of the same words, one on black and one on white. Pure arithmetic and a small PNG writer; nothing else is needed.</summary>
public static class CaptionOverlay
{
    /// <summary>Straight (not pre-multiplied) RGBA bytes. Where the two pictures are equal nothing was drawn (alpha 0).</summary>
    public static byte[] ToRgba(byte[] onBlack, byte[] onWhite, int width, int height)
    {
        int n = width * height; if (onBlack.Length < n * 3 || onWhite.Length < n * 3) throw new ArgumentException("picture size", nameof(onBlack));
        var rgba = new byte[n * 4];
        for (int i = 0; i < n; i++)
        {
            int b0 = onBlack[i * 3], b1 = onBlack[i * 3 + 1], b2 = onBlack[i * 3 + 2], w0 = onWhite[i * 3], w1 = onWhite[i * 3 + 1], w2 = onWhite[i * 3 + 2];
            // on black the result is alpha * colour; on white it is alpha * colour + (1 - alpha) * 255, so the difference is 255 * (1 - alpha)
            double gap = ((w0 - b0) + (w1 - b1) + (w2 - b2)) / 3.0; double alpha = Math.Clamp(1 - gap / 255.0, 0, 1);
            if (alpha < 0.002) continue;
            rgba[i * 4] = (byte)Math.Clamp(Math.Round(b0 / alpha), 0, 255); rgba[i * 4 + 1] = (byte)Math.Clamp(Math.Round(b1 / alpha), 0, 255); rgba[i * 4 + 2] = (byte)Math.Clamp(Math.Round(b2 / alpha), 0, 255);
            rgba[i * 4 + 3] = (byte)Math.Round(alpha * 255);
        }
        return rgba;
    }

    public static byte[] ToPng(byte[] onBlack, byte[] onWhite, int width, int height) => EncodePng(ToRgba(onBlack, onWhite, width, height), width, height);

    public static byte[] EncodePng(byte[] rgba, int width, int height)
    {
        using var output = new MemoryStream();
        output.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
        var header = new byte[13]; WriteInt(header, 0, width); WriteInt(header, 4, height); header[8] = 8; header[9] = 6; // 8 bits, RGBA
        Chunk(output, "IHDR", header);
        using (var raw = new MemoryStream())
        {
            using (var z = new ZLibStream(raw, CompressionLevel.Fastest, true))
                for (int y = 0; y < height; y++) { z.WriteByte(0); z.Write(rgba, y * width * 4, width * 4); }
            Chunk(output, "IDAT", raw.ToArray());
        }
        Chunk(output, "IEND", Array.Empty<byte>());
        return output.ToArray();
    }
    private static void WriteInt(byte[] b, int at, int v) { b[at] = (byte)(v >> 24); b[at + 1] = (byte)(v >> 16); b[at + 2] = (byte)(v >> 8); b[at + 3] = (byte)v; }
    private static void Chunk(Stream s, string type, byte[] data)
    {
        var len = new byte[4]; WriteInt(len, 0, data.Length); s.Write(len);
        var body = new byte[4 + data.Length]; for (int i = 0; i < 4; i++) body[i] = (byte)type[i]; Buffer.BlockCopy(data, 0, body, 4, data.Length); s.Write(body);
        var crc = new byte[4]; WriteInt(crc, 0, (int)Crc(body)); s.Write(crc);
    }
    private static readonly uint[] Table = Enumerable.Range(0, 256).Select(n => { uint c = (uint)n; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1; return c; }).ToArray();
    private static uint Crc(byte[] data) { uint c = 0xFFFFFFFFu; foreach (var b in data) c = Table[(c ^ b) & 0xFF] ^ (c >> 8); return c ^ 0xFFFFFFFFu; }
}
