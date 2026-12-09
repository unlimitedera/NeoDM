// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Globalization;
using System.Xml;

namespace NDM.Core;

/// <summary>2.1.0 (item 38): one grey picture of the video (one byte per pixel, rows top to bottom).</summary>
public sealed record GrayFrame(int Width, int Height, byte[] Pixels);

/// <summary>Where the main person is in a picture, as fractions of the picture (0 to 1): the box and a score (bigger = more sure).</summary>
public sealed record SubjectBox(double X, double Y, double W, double H, double Score)
{
    public double CenterX => X + W / 2;
    public double CenterY => Y + H / 2;
}

/// <summary>Finds the main person (or the main moving thing) in each picture. Pictures come in time order; a detector may keep state between them.</summary>
public interface ISubjectDetector
{
    /// <summary>"face" or "motion": what the detector looks for (shown to the person).</summary>
    string Kind { get; }
    SubjectBox? Detect(GrayFrame frame, SubjectBox? previous);
}

/// <summary>A boosted cascade of Haar-like features (the classic 24 x 24 frontal-face model, read from its XML form), evaluated in plain .NET over an image pyramid.
/// Small, runs on the computer, needs no extra runtime. It finds faces that look roughly at the camera; side views, very small faces and crowds are its limits.</summary>
public sealed class HaarCascade
{
    private sealed record Rect(int X, int Y, int W, int H, float Weight);
    private sealed record Feature(Rect[] Rects);
    private sealed record Weak(int Feature, float Threshold, float Left, float Right);
    private sealed record Stage(float Threshold, Weak[] Weaks);
    private readonly Stage[] stages; private readonly Feature[] features;
    public int WindowWidth { get; } public int WindowHeight { get; }

    private HaarCascade(int w, int h, Stage[] stages, Feature[] features) { WindowWidth = w; WindowHeight = h; this.stages = stages; this.features = features; }

    /// <summary>SHA-256 of the bundled model (same value as tools/bundled-models.lock.json and docs/THIRD-PARTY.md).</summary>
    public const string BundledFaceSha256 = "0f7d4527844eb514d4a4948e822da90fbb16a34a0bbbbc6adc6498747a5aafb0";
    private static readonly Lazy<HaarCascade> bundled = new(() => LoadBundledFaceCore(), LazyThreadSafetyMode.ExecutionAndPublication);
    /// <summary>The face model bundled with NeoDM, read once per run.</summary>
    public static HaarCascade LoadBundledFace() => bundled.Value;
    /// <summary>The face model bundled with NeoDM (embedded in NDM.Core; never downloaded).</summary>
    private static HaarCascade LoadBundledFaceCore()
    {
        using var stream = typeof(HaarCascade).Assembly.GetManifestResourceStream("face-cascade.xml") ?? throw new InvalidDataException("The face model is missing from this build.");
        var bytes = new byte[stream.Length]; stream.ReadExactly(bytes);
        return LoadVerified(bytes, BundledFaceSha256);
    }

    /// <summary>Reads a model only when its bytes have exactly the expected SHA-256 (a changed, cut or swapped file is refused before anything is parsed).</summary>
    public static HaarCascade LoadVerified(byte[] bytes, string expectedSha256)
    {
        if (!string.Equals(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)), expectedSha256, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("The face model does not match its pinned hash.");
        using var copy = new MemoryStream(bytes, false);
        return Load(copy);
    }

    /// <summary>Reads the cascade XML (stump-based BOOST stages with HAAR features, no tilted features). Throws <see cref="InvalidDataException"/> on anything else.</summary>
    public static HaarCascade Load(Stream xml)
    {
        var doc = new XmlDocument { XmlResolver = null };
        using (var reader = XmlReader.Create(xml, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 8_000_000 })) doc.Load(reader);
        var cascade = doc.SelectSingleNode("/opencv_storage/cascade") ?? throw new InvalidDataException("Not a cascade file.");
        if ((cascade.SelectSingleNode("stageType")?.InnerText.Trim() ?? "") != "BOOST" || (cascade.SelectSingleNode("featureType")?.InnerText.Trim() ?? "") != "HAAR") throw new InvalidDataException("Only boosted Haar cascades are read.");
        int w = int.Parse(cascade.SelectSingleNode("width")!.InnerText.Trim(), CultureInfo.InvariantCulture), h = int.Parse(cascade.SelectSingleNode("height")!.InnerText.Trim(), CultureInfo.InvariantCulture);
        static float F(string s) => float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
        static string[] Parts(string s) => s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var featureList = new List<Feature>();
        foreach (XmlNode f in cascade.SelectNodes("features/_")!)
        {
            if (f.SelectSingleNode("tilted") is { } tilted && tilted.InnerText.Trim() != "0") throw new InvalidDataException("Tilted features are not supported.");
            var rects = new List<Rect>();
            foreach (XmlNode r in f.SelectNodes("rects/_")!) { var p = Parts(r.InnerText); rects.Add(new Rect(int.Parse(p[0], CultureInfo.InvariantCulture), int.Parse(p[1], CultureInfo.InvariantCulture), int.Parse(p[2], CultureInfo.InvariantCulture), int.Parse(p[3], CultureInfo.InvariantCulture), F(p[4]))); }
            if (rects.Count is < 2 or > 3 || rects.Any(r => r.X < 0 || r.Y < 0 || r.W <= 0 || r.H <= 0 || r.X + r.W > w || r.Y + r.H > h)) throw new InvalidDataException("A feature is out of the window.");
            featureList.Add(new Feature(rects.ToArray()));
        }
        var stageList = new List<Stage>();
        foreach (XmlNode s in cascade.SelectNodes("stages/_")!)
        {
            var weaks = new List<Weak>();
            foreach (XmlNode c in s.SelectNodes("weakClassifiers/_")!)
            {
                var nodes = Parts(c.SelectSingleNode("internalNodes")!.InnerText); var leaves = Parts(c.SelectSingleNode("leafValues")!.InnerText);
                if (nodes.Length != 4 || leaves.Length != 2) throw new InvalidDataException("Only single-split weak classifiers are read.");
                int idx = int.Parse(nodes[2], CultureInfo.InvariantCulture); if (idx < 0 || idx >= featureList.Count) throw new InvalidDataException("A classifier names a missing feature.");
                weaks.Add(new Weak(idx, F(nodes[3]), F(leaves[0]), F(leaves[1])));
            }
            stageList.Add(new Stage(F(s.SelectSingleNode("stageThreshold")!.InnerText.Trim()), weaks.ToArray()));
        }
        if (stageList.Count == 0 || featureList.Count == 0) throw new InvalidDataException("The cascade is empty.");
        return new HaarCascade(w, h, stageList.ToArray(), featureList.ToArray());
    }

    /// <summary>All windows the cascade accepts, grouped (a face is kept when at least <paramref name="minNeighbors"/> windows agree), in picture pixels.</summary>
    public List<(int X, int Y, int W, int H, int Votes)> Detect(GrayFrame frame, double scaleStep = 1.15, int minNeighbors = 3, int minSize = 0, CancellationToken cancellation = default)
    {
        var hits = new List<(int X, int Y, int W, int H)>();
        double factor = 1;
        while (true)
        {
            cancellation.ThrowIfCancellationRequested();
            int sw = (int)(frame.Width / factor), sh = (int)(frame.Height / factor);
            if (sw < WindowWidth || sh < WindowHeight) break;
            if (WindowWidth * factor >= minSize)
            {
                var small = factor == 1 ? frame.Pixels : Resize(frame, sw, sh);
                Integrals(small, sw, sh, out var sum, out var sq);
                int step = factor < 2 ? 2 : 1;
                for (int y = 0; y + WindowHeight < sh; y += step)
                    for (int x = 0; x + WindowWidth < sw; x += step)
                        if (Accept(sum, sq, sw + 1, x, y)) hits.Add(((int)(x * factor), (int)(y * factor), (int)(WindowWidth * factor), (int)(WindowHeight * factor)));
            }
            factor *= scaleStep;
        }
        return Group(hits, minNeighbors);
    }

    private bool Accept(long[] sum, double[] sq, int stride, int x, int y)
    {
        // variance normalisation over the window less a one-pixel border, as the model expects
        int nx = x + 1, ny = y + 1, nw = WindowWidth - 2, nh = WindowHeight - 2; double area = nw * nh;
        long s = Box(sum, stride, nx, ny, nw, nh); double q = BoxD(sq, stride, nx, ny, nw, nh);
        double nf = area * q - (double)s * s; nf = nf > 0 ? Math.Sqrt(nf) : 1; double inv = 1 / nf;
        foreach (var stage in stages)
        {
            double total = 0;
            foreach (var weak in stage.Weaks)
            {
                double v = 0; foreach (var r in features[weak.Feature].Rects) v += r.Weight * Box(sum, stride, x + r.X, y + r.Y, r.W, r.H);
                total += v * inv < weak.Threshold ? weak.Left : weak.Right;
            }
            if (total < stage.Threshold) return false;
        }
        return true;
    }

    private static long Box(long[] s, int stride, int x, int y, int w, int h) => s[(y + h) * stride + x + w] - s[y * stride + x + w] - s[(y + h) * stride + x] + s[y * stride + x];
    private static double BoxD(double[] s, int stride, int x, int y, int w, int h) => s[(y + h) * stride + x + w] - s[y * stride + x + w] - s[(y + h) * stride + x] + s[y * stride + x];

    private static void Integrals(byte[] p, int w, int h, out long[] sum, out double[] sq)
    {
        int stride = w + 1; sum = new long[stride * (h + 1)]; sq = new double[stride * (h + 1)];
        for (int y = 1; y <= h; y++)
        {
            long row = 0; double rowSq = 0;
            for (int x = 1; x <= w; x++)
            {
                int v = p[(y - 1) * w + (x - 1)]; row += v; rowSq += v * v;
                sum[y * stride + x] = sum[(y - 1) * stride + x] + row; sq[y * stride + x] = sq[(y - 1) * stride + x] + rowSq;
            }
        }
    }

    /// <summary>Area-average downscale (good enough for detection, no aliasing of thin edges).</summary>
    public static byte[] Resize(GrayFrame f, int w, int h)
    {
        var o = new byte[w * h]; double sx = (double)f.Width / w, sy = (double)f.Height / h;
        for (int y = 0; y < h; y++)
        {
            int y0 = (int)(y * sy), y1 = Math.Max(y0 + 1, Math.Min(f.Height, (int)((y + 1) * sy)));
            for (int x = 0; x < w; x++)
            {
                int x0 = (int)(x * sx), x1 = Math.Max(x0 + 1, Math.Min(f.Width, (int)((x + 1) * sx))); int total = 0, n = 0;
                for (int yy = y0; yy < y1; yy++) for (int xx = x0; xx < x1; xx++) { total += f.Pixels[yy * f.Width + xx]; n++; }
                o[y * w + x] = (byte)(total / Math.Max(1, n));
            }
        }
        return o;
    }

    /// <summary>Windows that overlap closely are one face; a face needs several windows (single windows are mostly noise).</summary>
    private static List<(int X, int Y, int W, int H, int Votes)> Group(List<(int X, int Y, int W, int H)> rects, int minNeighbors)
    {
        int n = rects.Count; var parent = Enumerable.Range(0, n).ToArray();
        int Find(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
        bool Similar((int X, int Y, int W, int H) a, (int X, int Y, int W, int H) b)
        {
            double delta = 0.2 * (Math.Min(a.W, b.W) + Math.Min(a.H, b.H)) * 0.5;
            return Math.Abs(a.X - b.X) <= delta && Math.Abs(a.Y - b.Y) <= delta && Math.Abs(a.X + a.W - b.X - b.W) <= delta && Math.Abs(a.Y + a.H - b.Y - b.H) <= delta;
        }
        for (int i = 0; i < n; i++) for (int j = i + 1; j < n; j++) if (Similar(rects[i], rects[j])) parent[Find(i)] = Find(j);
        return rects.Select((r, i) => (r, root: Find(i))).GroupBy(t => t.root).Where(g => g.Count() >= minNeighbors)
            .Select(g => ((int)g.Average(t => t.r.X), (int)g.Average(t => t.r.Y), (int)g.Average(t => t.r.W), (int)g.Average(t => t.r.H), g.Count())).ToList();
    }
}

/// <summary>Main person = a face: the biggest one, with a preference for the one near the last place (so the frame does not jump between two people).</summary>
public sealed class FaceSubjectDetector : ISubjectDetector
{
    private readonly HaarCascade cascade;
    /// <summary>How many overlapping windows must agree before a spot counts as a face. Plain faces get dozens; noise and texture give a handful at most (measured on generated pictures: up to 5), so 8 keeps real faces and drops the false ones.</summary>
    public const int MinVotes = 8;
    public FaceSubjectDetector(HaarCascade? cascade = null) { this.cascade = cascade ?? HaarCascade.LoadBundledFace(); }
    public string Kind => "face";
    public SubjectBox? Detect(GrayFrame frame, SubjectBox? previous)
    {
        var faces = cascade.Detect(frame, minNeighbors: MinVotes, minSize: Math.Max(20, Math.Min(frame.Width, frame.Height) / 14));
        SubjectBox? best = null; double bestScore = 0;
        foreach (var f in faces)
        {
            var box = new SubjectBox((double)f.X / frame.Width, (double)f.Y / frame.Height, (double)f.W / frame.Width, (double)f.H / frame.Height, f.Votes);
            double score = box.W * box.H * Math.Min(1, f.Votes / 8.0);
            if (previous is not null) { double d = Math.Sqrt(Math.Pow(box.CenterX - previous.CenterX, 2) + Math.Pow(box.CenterY - previous.CenterY, 2)); score *= 0.4 + Math.Exp(-d / 0.2); }
            if (score > bestScore) { bestScore = score; best = box; }
        }
        // a face is the top of a person: the frame aims a little below it so head and shoulders stay in
        return best is null ? null : best with { Y = Math.Min(1 - best.H, best.Y + best.H * 0.35) };
    }
}

/// <summary>The fallback when no face is seen: the largest area that changed since the last picture (frame differences on a coarse grid). Clearly labelled as 'follows movement'.</summary>
public sealed class MotionSubjectDetector : ISubjectDetector
{
    private byte[]? last; private int lastW, lastH;
    public const int Cell = 8, Threshold = 14, MinCells = 3;
    public string Kind => "motion";
    public SubjectBox? Detect(GrayFrame frame, SubjectBox? previous)
    {
        int gw = frame.Width / Cell, gh = frame.Height / Cell; if (gw < 2 || gh < 2) return null;
        var means = new byte[gw * gh];
        for (int gy = 0; gy < gh; gy++) for (int gx = 0; gx < gw; gx++)
        {
            int total = 0; for (int y = 0; y < Cell; y++) for (int x = 0; x < Cell; x++) total += frame.Pixels[(gy * Cell + y) * frame.Width + gx * Cell + x];
            means[gy * gw + gx] = (byte)(total / (Cell * Cell));
        }
        var before = last; bool sameSize = lastW == gw && lastH == gh; last = means; lastW = gw; lastH = gh;
        if (before is null || !sameSize) return null;
        var active = new bool[gw * gh]; int count = 0;
        for (int i = 0; i < active.Length; i++) if (Math.Abs(means[i] - before[i]) >= Threshold) { active[i] = true; count++; }
        if (count < MinCells || count > active.Length * 0.6) return null; // nothing moved, or the whole picture changed (a cut or a camera move): no subject
        // largest 4-connected group of changed cells
        var seen = new bool[active.Length]; int bestSize = 0; (int x0, int y0, int x1, int y1) bestBox = default; var stack = new Stack<int>();
        for (int i = 0; i < active.Length; i++)
        {
            if (!active[i] || seen[i]) continue;
            int size = 0, x0 = int.MaxValue, y0 = int.MaxValue, x1 = 0, y1 = 0; stack.Push(i); seen[i] = true;
            while (stack.Count > 0)
            {
                int c = stack.Pop(); size++; int cx = c % gw, cy = c / gw; x0 = Math.Min(x0, cx); y0 = Math.Min(y0, cy); x1 = Math.Max(x1, cx); y1 = Math.Max(y1, cy);
                foreach (var nb in new[] { cx > 0 ? c - 1 : -1, cx < gw - 1 ? c + 1 : -1, cy > 0 ? c - gw : -1, cy < gh - 1 ? c + gw : -1 }) if (nb >= 0 && active[nb] && !seen[nb]) { seen[nb] = true; stack.Push(nb); }
            }
            if (size > bestSize) { bestSize = size; bestBox = (x0, y0, x1, y1); }
        }
        if (bestSize < MinCells) return null;
        return new SubjectBox((double)bestBox.x0 / gw, (double)bestBox.y0 / gh, (double)(bestBox.x1 - bestBox.x0 + 1) / gw, (double)(bestBox.y1 - bestBox.y0 + 1) / gh, bestSize);
    }
}

/// <summary>Settings of the path smoothing (all positions are fractions of the picture).</summary>
public sealed record FollowSmoothing
{
    /// <summary>Moves smaller than this are ignored (no jitter).</summary>
    public double DeadZone { get; init; } = 0.035;
    /// <summary>The frame never moves faster than this share of the picture per second.</summary>
    public double MaxSpeed { get; init; } = 0.35;
    /// <summary>How quickly the frame catches up with the person (0 to 1 per sample).</summary>
    public double Catch { get; init; } = 0.35;
    /// <summary>When the person is lost the frame holds this long, then eases back to the middle.</summary>
    public double HoldSeconds { get; init; } = 1.5;
    public double EaseSeconds { get; init; } = 2.0;
    /// <summary>At most one keyframe this often (and at most <see cref="ClipSpec.MaxKeyframes"/> over the part).</summary>
    public double MinKeyGap { get; init; } = 0.5;
    /// <summary>A new keyframe only when the frame moved at least this far since the last one.</summary>
    public double KeyStep { get; init; } = 0.02;
}

/// <summary>Turns per-picture detections into a smooth path and then into ordinary keyframes the person can edit or delete.</summary>
public static class FollowPath
{
    public sealed record Sample(double Time, SubjectBox? Box);

    /// <summary>The smoothed centre of the subject at each sample time: holds when the subject is lost, eases back to the middle after a while, never faster than the limit.</summary>
    public static List<(double Time, double X, double Y)> Smooth(IReadOnlyList<Sample> samples, FollowSmoothing? options = null)
    {
        var o = options ?? new FollowSmoothing(); var path = new List<(double, double, double)>();
        if (samples.Count == 0) return path;
        var firstSeen = samples.FirstOrDefault(s => s.Box is not null)?.Box;
        double px = firstSeen?.CenterX ?? 0.5, py = firstSeen?.CenterY ?? 0.5, tx = px, ty = py, lastSeen = samples[0].Time, prevT = samples[0].Time;
        foreach (var s in samples)
        {
            double dt = Math.Max(0, s.Time - prevT); prevT = s.Time;
            if (s.Box is { } b) { tx = b.CenterX; ty = b.CenterY; lastSeen = s.Time; }
            else if (s.Time - lastSeen > o.HoldSeconds)
            {
                // lost for a while: ease the target back to the middle
                double k = o.EaseSeconds <= 0 ? 1 : Math.Min(1, dt / o.EaseSeconds * 2);
                tx += (0.5 - tx) * k; ty += (0.5 - ty) * k;
            }
            double dx = tx - px, dy = ty - py;
            if (Math.Abs(dx) < o.DeadZone) dx = 0; if (Math.Abs(dy) < o.DeadZone) dy = 0;
            dx *= o.Catch; dy *= o.Catch;
            double limit = o.MaxSpeed * Math.Max(dt, 1e-3), len = Math.Sqrt(dx * dx + dy * dy);
            if (len > limit && len > 0) { dx *= limit / len; dy *= limit / len; }
            px = Math.Clamp(px + dx, 0, 1); py = Math.Clamp(py + dy, 0, 1);
            path.Add((s.Time, px, py));
        }
        return path;
    }

    /// <summary>Keyframes for the crop frame: the frame of size <paramref name="frameW"/> x <paramref name="frameH"/> (fractions of the picture) centred on the path where it can be.
    /// Times are seconds from the start of the part; X and Y are the frame position in the free space (0 = left or top, 1 = right or bottom), as the crop model keeps them.</summary>
    public static List<ClipKeyframe> Keyframes(IReadOnlyList<(double Time, double X, double Y)> path, double frameW, double frameH, double length, FollowSmoothing? options = null)
    {
        var o = options ?? new FollowSmoothing(); var keys = new List<ClipKeyframe>();
        if (path.Count == 0) return keys;
        double gap = Math.Max(o.MinKeyGap, length / (ClipSpec.MaxKeyframes - 2));
        static double Pos(double centre, double size) => size >= 1 ? 0.5 : Math.Clamp((Math.Clamp(centre - size / 2, 0, 1 - size)) / (1 - size), 0, 1);
        ClipKeyframe Make((double Time, double X, double Y) p) => new(Math.Round(Math.Max(0, p.Time), 3), Math.Round(Pos(p.X, frameW), 4), Math.Round(Pos(p.Y, frameH), 4));
        keys.Add(Make(path[0]));
        for (int i = 1; i < path.Count - 1; i++)
        {
            var k = Make(path[i]); var last = keys[^1];
            if (k.Time - last.Time >= gap && (Math.Abs(k.X - last.X) >= o.KeyStep || Math.Abs(k.Y - last.Y) >= o.KeyStep) && keys.Count < ClipSpec.MaxKeyframes - 1) keys.Add(k);
        }
        var end = Make(path[^1]); if (end.Time - keys[^1].Time > 0.05 || keys.Count == 1) keys.Add(end);
        return keys.Take(ClipSpec.MaxKeyframes).ToList();
    }
}

/// <summary>What an auto-follow run found.</summary>
public sealed record AutoFollowResult(IReadOnlyList<ClipKeyframe> Keyframes, string Kind, int Samples, int Found);

/// <summary>Runs auto-follow over a part: the bundled ffmpeg gives a few grey pictures per second, the face model looks for the main person in each, and when it finds
/// no face in most of them the movement fallback is used instead. Everything happens on this computer; nothing is sent anywhere.</summary>
public static class AutoFollow
{
    public const double SampleFps = 4;
    public const int SampleWidth = 384;
    /// <summary>At most this many pictures per run (long parts are sampled more thinly), so memory and time stay small.</summary>
    public const int MaxSamples = 480;
    /// <summary>Share of pictures with a face needed to trust the face model; below it the movement fallback runs on the same pictures.</summary>
    public const double FaceShareNeeded = 0.2;

    /// <summary>Test seam: the face detector to use (default: the bundled model).</summary>
    public static Func<ISubjectDetector>? FaceFactory { get; set; }

    public static async Task<AutoFollowResult> RunAsync(ClipEngine engine, ClipSource source, string location, double start, double length, int sourceWidth, int sourceHeight, double frameW, double frameH, string work, IProgress<double>? progress, CancellationToken cancellation)
    {
        if (length <= 0 || sourceWidth < 2 || sourceHeight < 2) return new(Array.Empty<ClipKeyframe>(), "none", 0, 0);
        int w = SampleWidth & ~1, h = Math.Max(24, (int)Math.Round(SampleWidth * (double)sourceHeight / sourceWidth / 2) * 2);
        var frames = new List<(double Time, GrayFrame Frame)>();
        double fps = Math.Max(0.2, Math.Min(SampleFps, MaxSamples / length));
        await engine.SampleGrayFramesAsync(source, location, start, length, fps, w, h, work, (i, frame) => { frames.Add((i / fps, frame)); }, cancellation, share => progress?.Report(Math.Min(0.5, 0.5 * share))).ConfigureAwait(false);
        var face = (FaceFactory ?? (() => new FaceSubjectDetector()))();
        var faceSamples = Detect(face, frames, 0.5, 0.4, progress, cancellation);
        int found = faceSamples.Count(s => s.Box is not null); string kind = face.Kind;
        var samples = faceSamples;
        if (frames.Count > 0 && found < frames.Count * FaceShareNeeded)
        {
            var motion = new MotionSubjectDetector();
            var motionSamples = Detect(motion, frames, 0.9, 0.1, progress, cancellation);
            int moved = motionSamples.Count(s => s.Box is not null);
            if (moved > found) { samples = motionSamples; found = moved; kind = motion.Kind; }
        }
        progress?.Report(1);
        if (found == 0) return new(Array.Empty<ClipKeyframe>(), "none", frames.Count, 0);
        var path = FollowPath.Smooth(samples);
        return new(FollowPath.Keyframes(path, frameW, frameH, length), kind, frames.Count, found);
    }

    private static List<FollowPath.Sample> Detect(ISubjectDetector detector, List<(double Time, GrayFrame Frame)> frames, double from, double span, IProgress<double>? progress, CancellationToken cancellation)
    {
        var list = new List<FollowPath.Sample>(); SubjectBox? previous = null;
        for (int i = 0; i < frames.Count; i++)
        {
            cancellation.ThrowIfCancellationRequested();
            var box = detector.Detect(frames[i].Frame, previous); if (box is not null) previous = box;
            list.Add(new(frames[i].Time, box));
            if (i % 4 == 0) progress?.Report(from + span * (i + 1) / frames.Count);
        }
        return list;
    }
}
