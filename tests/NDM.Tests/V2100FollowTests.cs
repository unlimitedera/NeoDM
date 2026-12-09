// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Globalization;
using NDM.Core;

namespace NDM.Tests;

/// <summary>2.1.0 stage S8, item 38: auto-follow in the clipper. Generated videos (a face-like pattern that moves, a block that moves and has no face), the real bundled
/// ffmpeg for the grey pictures and for the export, the bundled face model, and the path smoothing with exact numbers.</summary>
internal static partial class V2100FollowTests
{
    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    private static string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    // ------------------------------------------------------------------ pictures
    /// <summary>A video of a moving picture (raw grey frames piped to the real ffmpeg): the face-like pattern travels from fromX to toX (fractions of the width) at height y.</summary>
    internal static string MovingFaceVideo(string dir, string name, int w, int h, double seconds, double fromX, double toX, double y, double sizeFraction = 0.30, bool face = true)
    {
        var path = Path.Combine(dir, name + ".mp4"); var raw = Path.Combine(dir, name + ".gray");
        FollowFixtures.WriteMovingRaw(raw, w, h, seconds, fromX, toX, y, sizeFraction, face);
        V2100ClipTests.Ff("-f", "rawvideo", "-pix_fmt", "gray", "-s", $"{w}x{h}", "-r", "25", "-i", raw, "-c:v", "libx264", "-preset", "veryfast", "-crf", "14", "-g", "25", "-pix_fmt", "yuv420p", "-movflags", "+faststart", path);
        File.Delete(raw); return path;
    }
    internal static byte[] FacePicture(int w, int h, double cx, double cy, double size, int seed = 0) => FollowFixtures.FacePicture(w, h, cx, cy, size, seed);
    private static ClipSource Source(string file, double duration, int w, int h) => new() { VideoLocation = file, Duration = duration, Width = w, Height = h, Fps = 25, VideoCodec = "h264" };

    // ------------------------------------------------------------------ model
    public static Task ModelIsTheBundledOneAndTamperingIsRefused()
    {
        var bytes = ReadResource(); var sha = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
        Check(sha.Equals(HaarCascade.BundledFaceSha256, StringComparison.OrdinalIgnoreCase) && bytes.Length == 930127, "the embedded model is the pinned file: " + sha + " " + bytes.Length);
        var lockText = File.ReadAllText(Path.Combine(RepoRoot(), "tools", "bundled-models.lock.json")); Check(lockText.Contains(HaarCascade.BundledFaceSha256, StringComparison.OrdinalIgnoreCase), "the lock file names the same hash");
        var onDisk = File.ReadAllBytes(Path.Combine(RepoRoot(), "src", "NDM.Core", "Clip", "Models", "haarcascade_frontalface_default.xml")); Check(onDisk.SequenceEqual(bytes), "the source file and the embedded copy are the same bytes");
        Check(HaarCascade.LoadBundledFace().WindowWidth == 24, "the bundled model loads");
        HaarCascade.LoadVerified(bytes, HaarCascade.BundledFaceSha256);
        // one changed byte anywhere is refused, with a plain error, before any parsing
        foreach (var at in new[] { 0, bytes.Length / 2, bytes.Length - 1 })
        {
            var bad = (byte[])bytes.Clone(); bad[at] ^= 0x01;
            try { HaarCascade.LoadVerified(bad, HaarCascade.BundledFaceSha256); throw new Exception("a model with a changed byte at " + at + " was accepted"); } catch (InvalidDataException ex) { Check(ex.Message.Contains("pinned hash"), "plain refusal: " + ex.Message); }
        }
        try { HaarCascade.LoadVerified(bytes.Take(bytes.Length - 10).ToArray(), HaarCascade.BundledFaceSha256); throw new Exception("a cut model was accepted"); } catch (InvalidDataException) { }
        try { HaarCascade.LoadVerified(Array.Empty<byte>(), HaarCascade.BundledFaceSha256); throw new Exception("an empty model was accepted"); } catch (InvalidDataException) { }
        // a model with the right hash but another kind of file is refused by the reader, and a DOCTYPE (entity tricks) is refused
        var evil = System.Text.Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?><!DOCTYPE x [<!ENTITY a SYSTEM \"file:///c:/windows/win.ini\">]><opencv_storage><cascade>&a;</cascade></opencv_storage>");
        try { HaarCascade.LoadVerified(evil, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(evil))); throw new Exception("an xml with a DOCTYPE was read"); } catch (Exception ex) when (ex is System.Xml.XmlException or InvalidDataException) { }
        return Task.CompletedTask;
    }
    private static byte[] ReadResource()
    {
        using var s = typeof(HaarCascade).Assembly.GetManifestResourceStream("face-cascade.xml") ?? throw new Exception("no embedded model"); var b = new byte[s.Length]; s.ReadExactly(b); return b;
    }
    private static string RepoRoot()
    {
        var d = AppContext.BaseDirectory; while (d is not null && !File.Exists(Path.Combine(d, "Directory.Build.props"))) d = Path.GetDirectoryName(d); return d ?? throw new Exception("repository root not found");
    }
}
