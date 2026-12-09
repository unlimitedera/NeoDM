// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using NDM.Core;

namespace NDM.Tests;

/// <summary>2.1.0 stage S8, item 38 (part 2): runs on real generated videos, the pure smoothing and detector checks, and the no-network check.</summary>
internal static partial class V2100FollowTests
{
    // ------------------------------------------------------------------ helpers
    private static (string Dir, ClipEngine Engine) Setup(string name) { var d = V2100ClipTests.Work(name); return (d, new ClipEngine(V2100ClipTests.Tools(d))); }
    private static void Clean(string dir) { try { Directory.Delete(dir, true); } catch (IOException) { } }
    private const double Frame916W = 360 * 9.0 / 16 / 640; // a 9:16 frame over a 640 x 360 picture, as a share of the width
    private static async Task<AutoFollowResult> Run(ClipEngine e, string file, double length, string work, IProgress<double>? progress = null, CancellationToken ct = default, int w = 640, int h = 360)
        => await AutoFollow.RunAsync(e, Source(file, length, w, h), file, 0, length, w, h, Frame916W, 1, work, progress, ct);
    /// <summary>The crop position (0 left, 1 right) that centres a frame of the given width on a centre.</summary>
    private static double Pos(double centre, double size) => Math.Clamp(Math.Clamp(centre - size / 2, 0, 1 - size) / (1 - size), 0, 1);
    private static double KeyAt(IReadOnlyList<ClipKeyframe> keys, double t)
    {
        if (t <= keys[0].Time) return keys[0].X; if (t >= keys[^1].Time) return keys[^1].X;
        for (int i = 1; i < keys.Count; i++) if (t <= keys[i].Time) { var a = keys[i - 1]; var b = keys[i]; return a.X + (b.X - a.X) * (t - a.Time) / (b.Time - a.Time); }
        return keys[^1].X;
    }
    // ------------------------------------------------------------------ real videos
    /// <summary>A face-like pattern travels left to right: the model finds it, the keyframes follow it, the work folder is clean.</summary>
    public static async Task FollowsAMovingFace()
    {
        var (dir, engine) = Setup("follow-face");
        try
        {
            var video = MovingFaceVideo(dir, "face", 640, 360, 8, 0.25, 0.75, 0.45); var work = Path.Combine(dir, "work"); var seen = new List<double>();
            var r = await Run(engine, video, 8, work, new Progress<double>(v => { lock (seen) seen.Add(v); }));
            await Task.Delay(100);
            Check(r.Kind == "face", "the face model was used: " + r.Kind); Check(r.Samples >= 28 && r.Samples <= 34, "four pictures a second over 8 s: " + r.Samples);
            Check(r.Found >= r.Samples * 0.8, $"the face is found in most pictures: {r.Found} of {r.Samples}");
            var k = r.Keyframes; Check(k.Count >= 3 && k.Count <= ClipSpec.MaxKeyframes, "a handful of keyframes: " + k.Count);
            Check(k.Zip(k.Skip(1)).All(p => p.Second.Time - p.First.Time >= 0.49) && k.All(x => x.X is >= 0 and <= 1 && x.Y is >= 0 and <= 1 && x.Time >= 0 && x.Time <= 8.01), "times at least half a second apart, positions inside the picture");
            Check(k[^1].X - k[0].X > 0.45, $"the frame moves from the left to the right: {k[0].X:0.00} to {k[^1].X:0.00}");
            foreach (var t in new[] { 1.0, 2.5, 4.0, 5.5, 7.0 }) { double expected = Pos(0.25 + 0.5 * t / 8, Frame916W); Check(Math.Abs(KeyAt(k, t) - expected) <= 0.2, $"at {t}s the frame is at {KeyAt(k, t):0.00}, the face at {expected:0.00}"); }
            Check(k.Zip(k.Skip(1)).All(p => p.Second.X >= p.First.X - 0.05), "no jitter backwards while the face moves one way");
            double[] ps; lock (seen) ps = seen.ToArray();
            Check(ps.Length > 3 && ps.Zip(ps.Skip(1)).All(p => p.Second >= p.First - 1e-9) && ps.Max() <= 1.0 && ps[^1] >= 0.99, "progress goes up to 100 percent: " + string.Join(",", ps.Take(6).Select(v => v.ToString("0.00"))) + "...");
            Check(!Directory.Exists(work) || Directory.GetFileSystemEntries(work).Length == 0, "the work folder is clean afterwards: " + (Directory.Exists(work) ? string.Join(",", Directory.GetFileSystemEntries(work)) : ""));
        }
        finally { Clean(dir); }
    }

    /// <summary>No face anywhere, a bright block moves: the labelled movement fallback follows it. A picture with nothing in it or a cut gives no keyframes.</summary>
    public static async Task NoFaceFallsBackToMovement()
    {
        var (dir, engine) = Setup("follow-motion");
        try
        {
            var video = MovingFaceVideo(dir, "block", 640, 360, 8, 0.2, 0.8, 0.5, 0.3, face: false);
            var r = await Run(engine, video, 8, Path.Combine(dir, "work"));
            Check(r.Kind == "motion", "the movement fallback was used and says so: " + r.Kind); Check(r.Found >= r.Samples * 0.6, $"the block is found: {r.Found} of {r.Samples}");
            var k = r.Keyframes; Check(k.Count >= 3 && k[^1].X - k[0].X > 0.4, $"the frame follows the block to the right: {k[0].X:0.00} to {k[^1].X:0.00}");
            foreach (var t in new[] { 2.0, 4.0, 6.0 }) { double expected = Pos(0.2 + 0.6 * t / 8, Frame916W); Check(Math.Abs(KeyAt(k, t) - expected) <= 0.25, $"at {t}s the frame is at {KeyAt(k, t):0.00}, the block at {expected:0.00}"); }
            var still = Path.Combine(dir, "still.mp4"); V2100ClipTests.Ff("-f", "lavfi", "-i", "color=c=0x606060:size=640x360:rate=25:duration=4", "-c:v", "libx264", "-pix_fmt", "yuv420p", still);
            var none = await Run(engine, still, 4, Path.Combine(dir, "work2")); Check(none.Kind == "none" && none.Keyframes.Count == 0 && none.Found == 0, "an empty picture gives no keyframes: " + none.Kind + " " + none.Keyframes.Count);
            var flash = Path.Combine(dir, "flash.mp4"); V2100ClipTests.Ff("-f", "lavfi", "-i", "color=c=0x303030:size=640x360:rate=25:duration=2", "-f", "lavfi", "-i", "color=c=0xe0e0e0:size=640x360:rate=25:duration=2", "-filter_complex", "[0][1]concat=n=2:v=1:a=0", "-c:v", "libx264", "-pix_fmt", "yuv420p", flash);
            var cut = await Run(engine, flash, 4, Path.Combine(dir, "work3")); Check(cut.Keyframes.Count == 0, "a cut of the whole picture is not followed: " + cut.Kind + " " + cut.Keyframes.Count);
        }
        finally { Clean(dir); }
    }

    /// <summary>The result becomes ordinary keyframes in the crop model (movable, removable, addable); the export of the automatic spec equals the export of the same keyframes typed by hand,
    /// and the exported clip really keeps the face in the picture while a fixed frame loses it.</summary>
    public static async Task KeyframesAreEditableAndExportedLikeManualOnes()
    {
        var (dir, engine) = Setup("follow-export");
        try
        {
            var video = MovingFaceVideo(dir, "face", 640, 360, 8, 0.25, 0.75, 0.45); var r = await Run(engine, video, 8, Path.Combine(dir, "work"));
            Check(r.Kind == "face" && r.Keyframes.Count >= 3, "the follow ran");
            var model = new ClipCropModel(640, 360); model.SetShape(ClipShape.Vertical916); model.ReplaceKeyframes(r.Keyframes);
            Check(model.Follow && model.Keyframes.Count == r.Keyframes.Count && model.Keyframes.Zip(r.Keyframes).All(p => p.First == p.Second), "the keyframes are in the model, in order");
            var before = model.Keyframes.Count; model.PlayTime = model.Keyframes[1].Time; Check(model.RemoveKeyframeHere() && model.Keyframes.Count == before - 1, "one keyframe can be deleted");
            model.PlayTime = model.Keyframes[0].Time + 0.2; model.Drag(0.05, 0); Check(model.Keyframes.Count == before, "dragging between two keyframes adds one (an ordinary edit)");
            model.PlayTime = 6.5; model.AddKeyframeHere(); Check(model.Keyframes.Count == before + 1, "Add keyframe here works on the result: " + before + " -> " + model.Keyframes.Count + " keys " + string.Join(" ", model.Keyframes.Select(k => k.Time.ToString("0.00"))));
            model.ReplaceKeyframes(r.Keyframes); var spec = model.Apply(new ClipSpec { Start = 0, End = 8, Cut = ClipCutMode.Exact }, ClipFit.Crop);
            Check(spec.Keyframes.Count == r.Keyframes.Count && spec.Problem(8) is null, "the spec carries them and is valid: " + spec.Problem(8));
            var manual = new ClipSpec { Start = 0, End = 8, Cut = ClipCutMode.Exact, Shape = spec.Shape, Fit = ClipFit.Crop, Keyframes = r.Keyframes.Select(k => new ClipKeyframe(k.Time, k.X, k.Y)).ToList(), SourceWidth = spec.SourceWidth, SourceHeight = spec.SourceHeight, Zoom = spec.Zoom, CropX = spec.CropX, CropY = spec.CropY };
            var a = await engine.RunAsync(spec, V2100ClipTests.Local(video), Path.Combine(dir, "auto"), null, CancellationToken.None);
            var b = await engine.RunAsync(manual, V2100ClipTests.Local(video), Path.Combine(dir, "hand"), null, CancellationToken.None);
            var fa = await Pictures(engine, a); var fb = await Pictures(engine, b);
            Check(fa.Count == fb.Count && fa.Count >= 28 && fa.Zip(fb).All(p => p.First.Pixels.SequenceEqual(p.Second.Pixels)), "the exported pictures of the automatic and the typed keyframes are identical: " + fa.Count);
            var cascade = HaarCascade.LoadBundledFace(); int seenFaces = 0;
            foreach (var t in new[] { 0.5, 2, 4, 6, 7.5 })
            {
                var one = fa[(int)(t * 4)]; var faces = cascade.Detect(one, minSize: 24);
                if (faces.Count > 0) { seenFaces++; var f = faces.OrderByDescending(x => x.W).First(); double centre = (f.X + f.W / 2.0) / one.Width; Check(centre is > 0.15 and < 0.85, $"at {t}s the face is inside the frame, centre {centre:0.00}"); }
            }
            Check(seenFaces >= 4, $"the exported clip shows the face in {seenFaces} of 5 places");
            var fixedSpec = new ClipSpec { Start = 0, End = 8, Cut = ClipCutMode.Exact, Shape = ClipShape.Vertical916, SourceWidth = 640, SourceHeight = 360 };
            var plain = await engine.RunAsync(fixedSpec, V2100ClipTests.Local(video), Path.Combine(dir, "plain"), null, CancellationToken.None); var fp = await Pictures(engine, plain);
            Check(cascade.Detect(fp[2], minSize: 24).Count == 0, "with a fixed centred frame the face at the start is not in the picture");
        }
        finally { Clean(dir); }
    }
    private static async Task<List<GrayFrame>> Pictures(ClipEngine engine, string file)
    {
        var info = V2100ClipTests.Probe(file); var list = new List<GrayFrame>(); int w = info.Width / 2 * 2, h = info.Height / 2 * 2;
        await engine.SampleGrayFramesAsync(Source(file, 8, w, h), file, 0, 8, 4, w, h, Path.GetDirectoryName(file)!, (i, f) => list.Add(f), CancellationToken.None);
        return list;
    }

    /// <summary>Cancel while the pictures are being read: the run ends at once with a cancellation and no file stays in the work folder.</summary>
    public static async Task CancelStopsAndCleans()
    {
        var (dir, engine) = Setup("follow-cancel");
        try
        {
            var video = Path.Combine(dir, "long.mp4"); V2100ClipTests.Ff("-f", "lavfi", "-i", "testsrc2=size=640x360:rate=25:duration=100", "-c:v", "libx264", "-preset", "ultrafast", "-g", "25", "-pix_fmt", "yuv420p", video);
            var work = Path.Combine(dir, "work"); using var cts = new CancellationTokenSource(); var first = new TaskCompletionSource();
            var run = Run(engine, video, 100, work, new Progress<double>(v => { if (v > 0.02) first.TrySetResult(); }), cts.Token);
            await Task.WhenAny(first.Task, Task.Delay(30000)); cts.Cancel();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            try { await run; throw new Exception("the cancelled run returned a result"); } catch (OperationCanceledException) { }
            Check(clock.Elapsed < TimeSpan.FromSeconds(10), "the run stopped quickly: " + clock.Elapsed);
            await Task.Delay(300);
            Check(!Directory.Exists(work) || Directory.GetFileSystemEntries(work).Length == 0, "no picture file stays in the work folder: " + (Directory.Exists(work) ? string.Join(",", Directory.GetFileSystemEntries(work)) : ""));
            using var done = new CancellationTokenSource(); done.Cancel();
            try { await Run(engine, video, 100, work, null, done.Token); throw new Exception("a cancelled token still ran"); } catch (OperationCanceledException) { }
        }
        finally { Clean(dir); }
    }

    /// <summary>A long part is sampled thinly: never more than 480 pictures.</summary>
    public static async Task LongPartsAreCapped()
    {
        var (dir, engine) = Setup("follow-long");
        try
        {
            var video = Path.Combine(dir, "long.mp4"); V2100ClipTests.Ff("-f", "lavfi", "-i", "color=c=0x505050:size=320x180:rate=5:duration=240", "-c:v", "libx264", "-preset", "ultrafast", "-pix_fmt", "yuv420p", video);
            var r = await Run(engine, video, 240, Path.Combine(dir, "work"), null, default, 320, 180);
            Check(r.Samples <= AutoFollow.MaxSamples + 2 && r.Samples >= 400, $"240 s are sampled with at most {AutoFollow.MaxSamples} pictures: " + r.Samples);
        }
        finally { Clean(dir); }
    }

    // ------------------------------------------------------------------ pure parts
    public static Task SmoothingHoldsEasesAndLimitsSpeed()
    {
        SubjectBox At(double x, double y = 0.5) => new(x - 0.05, y - 0.05, 0.1, 0.1, 10);
        List<FollowPath.Sample> Samples(Func<double, SubjectBox?> f, double seconds, double step = 0.25) { var l = new List<FollowPath.Sample>(); for (double t = 0; t <= seconds + 1e-9; t += step) l.Add(new(t, f(t))); return l; }
        var rnd = new Random(5); var jitter = FollowPath.Smooth(Samples(t => At(0.5 + (rnd.NextDouble() - 0.5) * 0.04), 10));
        Check(jitter.All(p => Math.Abs(p.X - jitter[0].X) < 1e-9 && Math.Abs(p.Y - jitter[0].Y) < 1e-9), "small shakes of the detection do not move the frame");
        var jump = FollowPath.Smooth(Samples(t => At(t < 1 ? 0.2 : 0.8), 8)); var o = new FollowSmoothing();
        for (int i = 1; i < jump.Count; i++) Check(Math.Abs(jump[i].X - jump[i - 1].X) <= o.MaxSpeed * (jump[i].Time - jump[i - 1].Time) + 1e-9, $"speed limit at {jump[i].Time}: {Math.Abs(jump[i].X - jump[i - 1].X):0.0000}");
        Check(Math.Abs(jump[^1].X - 0.8) < 0.04, "the frame arrives: " + jump[^1].X);
        Check(jump.Zip(jump.Skip(1)).All(p => p.Second.X >= p.First.X - 1e-9), "and never goes back on the way");
        var lost = FollowPath.Smooth(Samples(t => t <= 3 ? At(0.85) : null, 14)); double held = lost.First(p => p.Time >= 3).X; Check(held > 0.7, "it was at the right before the loss: " + held);
        foreach (var p in lost.Where(p => p.Time > 3 && p.Time <= 3 + o.HoldSeconds)) Check(Math.Abs(p.X - held) < 0.02, $"held at {p.Time}s: {p.X:0.000} vs {held:0.000}");
        var after = lost.Where(p => p.Time > 3 + o.HoldSeconds + 0.5).ToList(); Check(after.First().X < held - 0.01, "after the hold it eases towards the middle"); Check(after.Zip(after.Skip(1)).All(p => p.Second.X <= p.First.X + 1e-9), "monotonic ease");
        Check(Math.Abs(lost[^1].X - 0.5) < 0.1, "it ends near the middle: " + lost[^1].X); Check(lost.All(p => p.X is >= 0 and <= 1 && p.Y is >= 0 and <= 1), "always inside the picture");
        Check(FollowPath.Smooth(new List<FollowPath.Sample>()).Count == 0, "no samples, no path");
        var never = FollowPath.Smooth(Samples(_ => null, 4)); Check(never.All(p => Math.Abs(p.X - 0.5) < 1e-9 && Math.Abs(p.Y - 0.5) < 1e-9), "nobody found: the middle");
        var longPath = FollowPath.Smooth(Samples(t => At(0.5 + 0.4 * Math.Sin(t / 3)), 600, 0.25)); var keys = FollowPath.Keyframes(longPath, 0.3, 1, 600);
        Check(keys.Count <= ClipSpec.MaxKeyframes && keys.Count >= 5, "never more than the model allows: " + keys.Count); Check(keys.Zip(keys.Skip(1)).All(p => p.Second.Time > p.First.Time), "sorted by time");
        Check(new ClipSpec { Start = 0, End = 600, Keyframes = keys.ToList() }.Problem(600) is null, "a spec with them is valid");
        var still = FollowPath.Keyframes(FollowPath.Smooth(Samples(_ => At(0.5), 4)), 0.3, 1, 4); Check(still.Count is >= 1 and <= 2, "a person who does not move needs one or two keyframes: " + still.Count);
        Check(FollowPath.Keyframes(new List<(double, double, double)>(), 0.3, 1, 4).Count == 0, "an empty path gives none");
        var wide = FollowPath.Keyframes(jump.Select(p => (p.Time, p.X, p.Y)).ToList(), 1, 1, 8); Check(wide.All(k => k.X == 0.5 && k.Y == 0.5), "a frame that fills the picture stays in the middle");
        return Task.CompletedTask;
    }

    /// <summary>The face reader finds nothing in an empty or random picture, finds the biggest face, prefers the face near the last one; the movement reader ignores a whole-picture change.</summary>
    public static Task DetectorsBehave()
    {
        var empty = new GrayFrame(384, 216, Enumerable.Repeat((byte)120, 384 * 216).ToArray()); var face = new FaceSubjectDetector();
        Check(face.Detect(empty, null) is null, "no face in an empty picture"); var noise = new byte[384 * 216]; new Random(9).NextBytes(noise); Check(face.Detect(new GrayFrame(384, 216, noise), null) is null, "no face in noise");
        var one = new GrayFrame(384, 216, FacePicture(384, 216, 120, 100, 90)); var box = face.Detect(one, null); Check(box is not null && Math.Abs(box.CenterX - 120.0 / 384) < 0.08, "a face is found where it is: " + box);
        byte[] two = FacePicture(384, 216, 90, 100, 70); var big = FacePicture(384, 216, 290, 100, 100);
        for (int i = 0; i < two.Length; i++) if (i % 384 > 200) two[i] = big[i];
        var both = new GrayFrame(384, 216, two); var bigWins = face.Detect(both, null); Check(bigWins is not null && bigWins.CenterX > 0.6, "the bigger face is the main person: " + bigWins);
        var keep = face.Detect(both, new SubjectBox(0.15, 0.35, 0.15, 0.2, 5)); Check(keep is not null && keep.CenterX < 0.4, "the face near the last place is kept: " + keep);
        var motion = new MotionSubjectDetector(); var still = new GrayFrame(384, 216, Enumerable.Repeat((byte)100, 384 * 216).ToArray()); Check(motion.Detect(still, null) is null, "the first picture has nothing to compare with");
        var moved = (byte[])still.Pixels.Clone(); for (int y = 60; y < 120; y++) for (int x = 200; x < 260; x++) moved[y * 384 + x] = 220;
        var m = motion.Detect(new GrayFrame(384, 216, moved), null); Check(m is not null && m.CenterX is > 0.5 and < 0.65 && m.CenterY is > 0.3 and < 0.6, "the moving block is found: " + m);
        Check(motion.Detect(new GrayFrame(384, 216, Enumerable.Repeat((byte)30, 384 * 216).ToArray()), null) is null, "a change of the whole picture is not a subject");
        return Task.CompletedTask;
    }

    /// <summary>Nothing in the follow code can reach the network: it reads local pictures from the helper and a model embedded in the program.</summary>
    public static Task NothingLeavesThisComputer()
    {
        var text = File.ReadAllText(Path.Combine(RepoRoot(), "src", "NDM.Core", "Clip", "AutoFollow.cs"));
        foreach (var word in new[] { "HttpClient", "WebClient", "WebRequest", "Socket", "System.Net", "Download", "Uri(" }) Check(!text.Contains(word, StringComparison.Ordinal), "AutoFollow.cs does not use " + word);
        var flags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
        foreach (var t in typeof(AutoFollow).Assembly.GetTypes().Where(t => t.Name is "AutoFollow" or "HaarCascade" or "FaceSubjectDetector" or "MotionSubjectDetector" or "FollowPath"))
            foreach (var f in t.GetFields(flags)) Check(f.FieldType.Namespace?.StartsWith("System.Net") != true, t.Name + "." + f.Name + " is not a network type");
        return Task.CompletedTask;
    }

    /// <summary>Texture and noise must not be taken for a face (found by the S8 window test: a moving block on a noisy picture was reported as a face for 8 of 32 pictures at one compression level,
    /// which is over the share that decides between the face and the movement route). Noise gives a few agreeing windows, real faces dozens.</summary>
    public static async Task TextureIsNotAFace()
    {
        var (dir, engine) = Setup("follow-noface");
        try
        {
            var casc = HaarCascade.LoadBundledFace(); int maxNoise = 0;
            for (int seed = 0; seed < 40; seed++) { var rnd = new Random(seed); var pic = new byte[384 * 216]; for (int i = 0; i < pic.Length; i++) pic[i] = (byte)(110 + rnd.Next(-30, 31)); foreach (var f in casc.Detect(new GrayFrame(384, 216, pic), minNeighbors: 1, minSize: 20)) maxNoise = Math.Max(maxNoise, f.Votes); }
            Check(maxNoise < FaceSubjectDetector.MinVotes, $"the most windows that agree on a noise picture ({maxNoise}) stay under the face threshold ({FaceSubjectDetector.MinVotes})");
            foreach (var size in new[] { 28.0, 36, 46, 60, 90, 130 }) Check(casc.Detect(new GrayFrame(384, 216, FollowFixtures.FacePicture(384, 216, 192, 100, size)), minNeighbors: FaceSubjectDetector.MinVotes, minSize: 20).Count == 1, "a face of " + size + " px still reaches the threshold");
            foreach (var crf in new[] { "14", "16", "23", "30" })
            {
                var raw = Path.Combine(dir, "b" + crf + ".gray"); FollowFixtures.WriteMovingRaw(raw, 640, 360, 8, 0.2, 0.8, 0.5, 0.30, false); var mp4 = Path.Combine(dir, "b" + crf + ".mp4");
                V2100ClipTests.Ff("-f", "rawvideo", "-pix_fmt", "gray", "-s", "640x360", "-r", "25", "-i", raw, "-c:v", "libx264", "-preset", "veryfast", "-crf", crf, "-g", "25", "-pix_fmt", "yuv420p", "-movflags", "+faststart", mp4);
                var r = await Run(engine, mp4, 8, Path.Combine(dir, "w" + crf)); Check(r.Kind == "motion" && r.Keyframes.Count >= 3, $"crf {crf}: a moving block without a face is followed as movement: {r.Kind}, {r.Found} of {r.Samples}");
                var face = Path.Combine(dir, "f" + crf + ".mp4"); FollowFixtures.WriteMovingRaw(raw, 640, 360, 8, 0.25, 0.75, 0.45, 0.30, true);
                V2100ClipTests.Ff("-f", "rawvideo", "-pix_fmt", "gray", "-s", "640x360", "-r", "25", "-i", raw, "-c:v", "libx264", "-preset", "veryfast", "-crf", crf, "-g", "25", "-pix_fmt", "yuv420p", "-movflags", "+faststart", face);
                var rf = await Run(engine, face, 8, Path.Combine(dir, "wf" + crf)); Check(rf.Kind == "face" && rf.Found >= rf.Samples * 0.7, $"crf {crf}: the face is still found after compression: {rf.Kind}, {rf.Found} of {rf.Samples}");
            }
        }
        finally { Clean(dir); }
    }
}
