// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using NDM.App;
using NDM.App.Localization;
using NDM.Core;

/// <summary>2.1.0 stage S4 app tests: the clip window ("Download only a part"). The bundled ffmpeg makes a small video; a loopback server serves it with byte ranges;
/// the player is the app's own WebView2 page. Nothing outside 127.0.0.1 and the scratch folder is touched.</summary>
internal static partial class V2000Tests
{
    private static string S4Tools()
    {
        if (Environment.GetEnvironmentVariable("NEODM_TOOLS_DIR") is { Length: > 0 } e) return e;
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent) { var t = Path.Combine(d.FullName, "dist", "app", "tools"); if (File.Exists(Path.Combine(t, "ffmpeg", "ffmpeg.exe"))) return t; }
        return @"F:\NDM\dist\app\tools";
    }
    private static string S4Shots() { var f = Environment.GetEnvironmentVariable("NEODM_SHOTS") ?? @"F:\NDM\artifacts\s4100-shots"; Directory.CreateDirectory(f); return f; }
    private static void S4Run(params string[] args)
    {
        var info = new ProcessStartInfo(Path.Combine(S4Tools(), "ffmpeg", "ffmpeg.exe")) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var a in new[] { "-hide_banner", "-loglevel", "error", "-y" }.Concat(args)) info.ArgumentList.Add(a);
        using var p = Process.Start(info)!; var err = p.StandardError.ReadToEnd(); p.WaitForExit(); if (p.ExitCode != 0) throw new Exception("ffmpeg: " + err);
    }
    /// <summary>30 s, 640x360, 25 fps, a key frame each second, a clearly changing picture (a counter-like pattern) and sound.</summary>
    private static string S4Video(string scratch)
    {
        var f = Path.Combine(scratch, "s4-video.mp4"); if (File.Exists(f)) return f;
        S4Run("-f", "lavfi", "-i", "testsrc2=size=640x360:rate=25:duration=30", "-f", "lavfi", "-i", "sine=frequency=440:sample_rate=44100:duration=30", "-c:v", "libx264", "-preset", "veryfast", "-g", "25", "-pix_fmt", "yuv420p", "-c:a", "aac", "-b:a", "96k", "-movflags", "+faststart", "-shortest", f);
        return f;
    }

    private sealed class S4Server : IDisposable
    {
        private readonly HttpListener listener = new(); private readonly string path; private volatile bool stop;
        public string Url { get; } = "";
        public volatile string? RequireCookie; public int Requests, Denied; public readonly List<string> Seen = new();
        public S4Server(string path)
        {
            this.path = path;
            for (int i = 0; ; i++)
            {
                var port = 20000 + Random.Shared.Next(30000);
                try { listener.Prefixes.Clear(); listener.Prefixes.Add($"http://127.0.0.1:{port}/"); listener.Start(); Url = $"http://127.0.0.1:{port}/preview.mp4"; break; }
                catch (HttpListenerException) when (i < 20) { }
            }
            _ = Task.Run(async () => { while (!stop) { HttpListenerContext c; try { c = await listener.GetContextAsync().ConfigureAwait(false); } catch (Exception) { return; } _ = Task.Run(() => Serve(c)); } });
        }
        private async Task Serve(HttpListenerContext c)
        {
            try
            {
                Interlocked.Increment(ref Requests); lock (Seen) Seen.Add((c.Request.Headers["Range"] ?? "-") + " cookie=" + (c.Request.Headers["Cookie"] ?? "-"));
                if (RequireCookie is { } need && c.Request.Headers["Cookie"] != need) { Interlocked.Increment(ref Denied); c.Response.StatusCode = 403; c.Response.Close(); return; }
                var data = File.ReadAllBytes(path); long from = 0, to = data.Length - 1; bool partial = false;
                if (c.Request.Headers["Range"] is { } r && Regex.Match(r, @"bytes=(\d*)-(\d*)") is { Success: true } m)
                {
                    if (m.Groups[1].Value.Length > 0) from = long.Parse(m.Groups[1].Value); if (m.Groups[2].Value.Length > 0) to = Math.Min(to, long.Parse(m.Groups[2].Value));
                    if (from >= data.Length) { c.Response.StatusCode = 416; c.Response.Close(); return; }
                    partial = true;
                }
                c.Response.StatusCode = partial ? 206 : 200; c.Response.ContentType = "video/mp4"; c.Response.AddHeader("Accept-Ranges", "bytes");
                if (partial) c.Response.AddHeader("Content-Range", $"bytes {from}-{to}/{data.Length}");
                c.Response.ContentLength64 = to - from + 1;
                if (c.Request.HttpMethod != "HEAD") await c.Response.OutputStream.WriteAsync(data.AsMemory((int)from, (int)(to - from + 1)));
                c.Response.Close();
            }
            catch (Exception) { try { c.Response.Abort(); } catch (Exception) { } }
        }
        public void Dispose() { stop = true; try { listener.Close(); } catch (Exception) { } }
    }

    private static ClipSource S4Source(string file, double duration = 30) => new() { VideoLocation = file, Duration = duration, Width = 640, Height = 360, Fps = 25, VideoCodec = "h264", AudioCodec = "aac", Title = "Sample video" };
    private static ClipWindow S4Window(string scratch, ClipSource source, ClipSource? preview, Func<CancellationToken, Task<ClipSource?>>? refresh = null, ClipSpec? initial = null, bool show = true, bool audioOnly = false)
    {
        var tools = new ToolManager(Path.Combine(scratch, "s4-state"), bundleDirectory: S4Tools());
        var input = new ClipWindowInput("Sample video", source, preview, refresh, new ClipEngine(tools), Path.Combine(scratch, "s4-work"), Path.Combine(scratch, "s4-web"), audioOnly, initial, preview is null ? 0 : 360);
        var w = new ClipWindow(input) { ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = 10, Top = 5, Width = 780, Height = 940 };
        if (show) w.Show();
        return w;
    }
    private static void S4Wait(Func<bool> condition, string what, int seconds = 25)
    {
        var clock = Stopwatch.StartNew();
        while (!condition()) { if (clock.Elapsed > TimeSpan.FromSeconds(seconds)) throw new TimeoutException("waiting for " + what); Pump(40); }
    }
    private static void S4Click(FrameworkElement owner, string name) { var b = (ButtonBase)owner.FindName(name); b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Pump(40); }
    private static string? S4Eval(ClipWindow w, string script) { var t = w.PreviewStage.EvalAsync(script); Await(t); return t.Result; }
    private static void S4Pointer(ClipWindow w, string target, string type, double clientX, double clientY) =>
        S4Eval(w, $"(()=>{{const t=document.querySelector('{target}'); t.dispatchEvent(new PointerEvent('{type}',{{bubbles:true,clientX:{clientX.ToString(CultureInfo.InvariantCulture)},clientY:{clientY.ToString(CultureInfo.InvariantCulture)},pointerId:7}})); return 'ok';}})()");

    // ---------------------------------------------------------------- text
    private static void S4Localized()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory); while (root is not null && !File.Exists(Path.Combine(root.FullName, "Directory.Build.props"))) root = root.Parent;
        var english = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(root!.FullName, "src", "NDM.App", "Locales", "en.json")))!;
        var used = new HashSet<string>();
        foreach (var file in new[] { "ClipWindow.xaml", "ClipWindow.xaml.cs", "YoutubeOptionsDialog.Clip.cs", "ClipStage.cs", "ClipTimelineBar.cs" })
            foreach (Match m in Regex.Matches(File.ReadAllText(Path.Combine(root.FullName, "src", "NDM.App", file)), @"\bclip\.[a-z0-9_]+\.[a-z0-9_]+")) used.Add(m.Value);
        foreach (var key in new[] { "clip.err.range", "clip.err.start_negative", "clip.err.end_before_start", "clip.err.too_short", "clip.err.start_after_end_of_video", "clip.err.end_after_end_of_video", "clip.err.bitrate", "clip.err.ratio", "clip.err.zoom", "clip.err.crop", "clip.err.keyframes", "clip.err.size", "clip.err.ogg_codec", "clip.err.source_size", "clip.err.no_picture", "clip.err.no_sound", "clip.err.probe_missing", "clip.err.probe", "clip.err.start", "clip.err.ffmpeg", "clip.err.start_text", "clip.err.end_text", "clip.err.start_range", "clip.err.end_range", "clip.err.order", "clip.err.short", "youtube.phase.clip_fetch", "youtube.phase.clip_cut", "youtube.clip" }) used.Add(key);
        used.Remove("clip.err."); used.RemoveWhere(k => k.EndsWith(".")); // dynamic prefixes are covered by the list above
        foreach (var key in used) Check(english.ContainsKey(key), "English has " + key);
        Check(english.Keys.Count(k => k.StartsWith("clip.")) >= 130, "the clip texts are there");
        var problems = new List<string>(); int checkedTexts = 0;
        try
        {
            var keys = english.Keys.Where(k => k.StartsWith("clip.") || k is "youtube.phase.clip_fetch" or "youtube.phase.clip_cut" or "youtube.clip").ToList();
            int Holes(string v) => Regex.Matches(v, @"\{\d\}").Count;
            Loc.SetLanguage("en"); var en = keys.ToDictionary(k => k, k => Loc.T(k));
            foreach (var lang in new[] { "en", "ar", "de", "es", "fr", "ja", "pt-BR", "ru", "tr", "zh-Hans" })
            {
                Loc.SetLanguage(lang);
                foreach (var key in keys)
                {
                    var text = Loc.T(key, "a", "b", "c", "d"); var plain = Loc.T(key); checkedTexts++;
                    if (text.Length == 0 || text == key) problems.Add($"{lang}: {key} is not translated");
                    if (text.Contains('\u2014')) problems.Add($"{lang}: {key} has an em dash");
                    if (Holes(plain) != Holes(en[key])) problems.Add($"{lang}: {key} does not keep its {{n}} places");
                    if (lang != "en" && en[key].Length > 14 && !key.StartsWith("clip.shape.") && plain == en[key]) problems.Add($"{lang}: {key} is left in English");
                }
            }
        }
        finally { Loc.SetLanguage("en"); }
        Check(problems.Count == 0, $"{checkedTexts} clip texts in 10 languages are translated, keep their places and have no em dash" + (problems.Count > 0 ? ": " + string.Join("; ", problems.Take(8)) : ""));
    }

    // ---------------------------------------------------------------- the window
    private static void S4WindowFlow(string scratch)
    {
        var video = S4Video(scratch); using var server = new S4Server(video);
        var w = S4Window(scratch, S4Source(video), new ClipSource { VideoLocation = server.Url, Duration = 30, Width = 640, Height = 360, Fps = 25, VideoCodec = "h264", AudioCodec = "aac" });
        try
        {
            Await(w.ReadyTask, 40); Await(w.FilmstripTask, 60); Pump(200);
            Check(w.PreviewStage.IsReady && w.PreviewStage.Unavailable is null, "the player page started in WebView2");
            Check(w.TimelineBar.LoadedFrames == 24, "the filmstrip has all 24 pictures: " + w.TimelineBar.LoadedFrames);
            var times = new List<(double T, bool Paused)>(); w.PreviewStage.Time += (t, p) => times.Add((t, p));
            S4Wait(() => times.Count > 3, "player time reports");
            Check(w.Timeline.Duration == 30 && w.Timeline.Start == 0 && w.Timeline.End == 30, "the window knows the video length");
            Check(((TextBox)w.FindName("StartBox")).Text == "00:00" && ((TextBox)w.FindName("EndBox")).Text == "00:30", "the typed boxes show the range");

            // the handles and the typed times stay in step
            w.TimelineBar.DragTo("start", 5); w.TimelineBar.DragTo("end", 15); Pump(60);
            Check(w.Timeline.Start == 5 && w.Timeline.End == 15, "dragging the handles sets the range");
            Check(((TextBox)w.FindName("StartBox")).Text == "00:05" && ((TextBox)w.FindName("EndBox")).Text == "00:15" && ((TextBlock)w.FindName("LengthText")).Text.Contains("00:10"), "the boxes and the length follow the handles");
            Check(Math.Abs(w.TimelineBar.XOf(5) - (w.TimelineBar.TrackLeft + w.TimelineBar.TrackWidth / 6)) < 0.01, "the handle sits where the time is on the strip");
            Check(w.CommitTyped("0:07.5", "0:12") && w.Timeline.Start == 7.5 && w.Timeline.End == 12, "typed times move the handles");
            Check(!w.CommitTyped("abc", "0:12") && ((TextBlock)w.FindName("TimeError")).Text == Loc.T("clip.err.start_text") && w.Timeline.Start == 7.5, "a wrong time says so and changes nothing");
            Check(!w.CommitTyped("0:20", "0:10") && ((TextBlock)w.FindName("TimeError")).Text == Loc.T("clip.err.order"), "an end before the start is refused");
            Check(!w.CommitTyped("0:50", "0:55") && ((TextBlock)w.FindName("TimeError")).Text == Loc.T("clip.err.start_range"), "a start after the end of the video is refused");
            Check(w.CommitTyped("0:07.5", "0:12") && ((TextBlock)w.FindName("TimeError")).Text == "", "a good entry clears the message");
            w.Timeline.SetPlayhead(9); S4Click(w, "SetStartButton"); Check(w.Timeline.Start == 9, "Set start takes the playhead");
            w.Timeline.SetPlayhead(11); S4Click(w, "SetEndButton"); Check(w.Timeline.End == 11, "Set end takes the playhead");
            w.Timeline.SetPlayhead(20); S4Click(w, "SetStartButton"); Check(w.Timeline.Start == 9 && ((TextBlock)w.FindName("TimeError")).Text == Loc.T("clip.err.start_after"), "Set start after the end is refused with a reason");
            w.CommitTyped("0:07.5", "0:12");

            // play, step, jump
            S4Click(w, "PlayButton"); S4Wait(() => w.IsPlaying, "playing"); var before = w.Timeline.Playhead; S4Wait(() => w.Timeline.Playhead > before + 0.5, "the playhead moving"); S4Click(w, "PlayButton"); S4Wait(() => !w.IsPlaying, "paused");
            w.Timeline.SetPlayhead(10); S4Click(w, "NextFrameButton"); Check(Math.Abs(w.Timeline.Playhead - 10.04) < 0.001, "frame step forward"); S4Click(w, "PrevFrameButton"); S4Click(w, "PrevFrameButton"); Check(Math.Abs(w.Timeline.Playhead - 9.96) < 0.001, "frame step back");
            w.Timeline.SetPlayhead(15); S4Click(w, "BackButton"); Check(w.Timeline.Playhead == 10, "-5 s"); S4Click(w, "ForwardButton"); S4Click(w, "ForwardButton"); Check(w.Timeline.Playhead == 20, "+5 s");

            // preview range: only the chosen part, in a loop
            w.CommitTyped("0:08", "0:11"); times.Clear();
            S4Click(w, "PreviewButton"); Check(w.Timeline.Looping, "the preview is on"); var started = Stopwatch.StartNew();
            while (started.Elapsed < TimeSpan.FromSeconds(9)) Pump(50);
            var mine = times.Where(t => !t.Paused).Select(t => t.T).ToList();
            Check(mine.Count > 20, "the player reported while previewing: " + mine.Count);
            Check(mine.All(t => t >= 8 - 0.35 && t <= 11 + 0.35), $"the preview never leaves the part: {mine.Min():0.00} to {mine.Max():0.00}");
            int jumps = 0; for (int i = 1; i < mine.Count; i++) if (mine[i] < mine[i - 1] - 1.5) jumps++;
            Check(jumps >= 2, "the preview went back to the start at the end, again and again: " + jumps);
            Check(w.Timeline.Playhead >= 8 && w.Timeline.Playhead <= 11, "the playhead stays inside the part");
            S4Click(w, "PreviewButton"); Check(!w.Timeline.Looping && ((Button)w.FindName("PreviewButton")).Content.ToString() == Loc.T("clip.btn.preview_range"), "stopping the preview");

            // a shape: the frame over the full-size picture
            w.SetShape("Vertical916"); Pump(300);
            Check(w.Crop!.Active && w.CurrentPlan!.ForcedBy == "shape" && w.CurrentPlan.Cut == ClipCutMode.Exact, "a shape forces Exact");
            Check(w.ForcedText == Loc.T("clip.note.forced_shape") && !((ToggleButton)w.FindName("CutQuick")).IsEnabled && ((ToggleButton)w.FindName("CutExact")).IsChecked == true, "the window says so and Quick is off");
            Check(w.SizeText == Loc.T("clip.text.size", 202, 360), "the output size is the shape's size, not above the picture: " + w.SizeText);
            Check(((StackPanel)w.FindName("CropTools")).Visibility == Visibility.Visible, "the crop tools are shown");
            var frameCss = S4Eval(w, "(()=>{const f=document.getElementById('f'),b=document.getElementById('box');return JSON.stringify({d:getComputedStyle(f).display,l:f.offsetLeft,t:f.offsetTop,w:f.offsetWidth,h:f.offsetHeight,bw:b.clientWidth,bh:b.clientHeight,v:document.getElementById('v').videoWidth});})()")!;
            var fc = System.Text.Json.JsonDocument.Parse(frameCss).RootElement;
            var fr = w.Crop.Frame; double bw = fc.GetProperty("bw").GetDouble(), bh = fc.GetProperty("bh").GetDouble();
            Check(fc.GetProperty("d").GetString() == "block" && Math.Abs(fc.GetProperty("w").GetDouble() / bw - fr.W) < 0.01 && Math.Abs(fc.GetProperty("h").GetDouble() / bh - fr.H) < 0.01 && Math.Abs(fc.GetProperty("l").GetDouble() / bw - fr.X) < 0.01, $"the page draws the frame where the model says: {frameCss}");
            Check(fc.GetProperty("v").GetInt32() == 640, "the preview is a full-size picture of the video, not a shrunk one");
            double x0 = w.Crop.X; double boxLeft = fc.GetProperty("l").GetDouble(), boxTop = fc.GetProperty("t").GetDouble(), fw = fc.GetProperty("w").GetDouble();
            // drag the frame with pointer events (the same events a mouse makes in the page)
            var rect = System.Text.Json.JsonDocument.Parse(S4Eval(w, "JSON.stringify((()=>{const r=document.getElementById('box').getBoundingClientRect();return {x:r.left,y:r.top};})())")!).RootElement;
            double ox = rect.GetProperty("x").GetDouble(), oy = rect.GetProperty("y").GetDouble();
            double cx = ox + boxLeft + fw / 2, cy = oy + boxTop + 40;
            S4Pointer(w, "#f", "pointerdown", cx, cy); S4Pointer(w, "#f", "pointermove", cx + 60, cy); S4Pointer(w, "#f", "pointermove", cx + 90, cy); S4Pointer(w, "#f", "pointerup", cx + 90, cy); Pump(300);
            Check(w.Crop.X > x0 + 0.05, $"dragging the frame in the page moves it: {x0:0.00} to {w.Crop.X:0.00}");
            double expectedShift = 90 / bw; var after = w.Crop.Frame; Near2(after.X - fr.X, expectedShift, 0.02, "the frame moved as far as the pointer");
            S4Click(w, "CenterButton"); Near2(w.Crop.X, 0.5, 1e-6, "Center frame"); S4Click(w, "SmallerButton"); Check(w.Crop.Zoom < 1, "a smaller frame"); S4Click(w, "ResetButton"); Check(w.Crop.Zoom == 1 && w.Crop.X == 0.5, "Reset");
            // corner resize keeps the ratio
            var f1 = w.Crop.Frame; double z0 = w.Crop.Zoom;
            S4Pointer(w, "#c3", "pointerdown", ox + (f1.X + f1.W) * bw, oy + (f1.Y + f1.H) * bh); S4Pointer(w, "#c3", "pointermove", ox + (f1.X + f1.W * 0.6) * bw, oy + (f1.Y + f1.H * 0.6) * bh); S4Pointer(w, "#c3", "pointerup", 0, 0); Pump(300);
            Check(w.Crop.Zoom < z0 - 0.2, $"the corner shrinks the frame: {w.Crop.Zoom:0.00}");
            double ratio = w.Crop.Frame.W * 640 / (w.Crop.Frame.H * 360); Near2(ratio, 9.0 / 16, 0.02, "the ratio stays 9:16");
            S4Click(w, "ResetButton");

            // keyframes
            var follow = (CheckBox)w.FindName("FollowCheck"); w.Timeline.SetPlayhead(w.Timeline.Start); follow.IsChecked = true; Pump(60); Check(w.Crop.Keyframes.Count == 1 && w.Crop.Keyframes[0].Time == 0, "turning the move on makes the first keyframe at the playhead");
            w.Timeline.SetPlayhead(w.Timeline.Start); w.Crop.PlayTime = 0; w.Crop.Drag(-1, 0); w.Timeline.SetPlayhead(w.Timeline.End - 0.5); w.Crop.PlayTime = w.Timeline.Playhead - w.Timeline.Start; w.Crop.Drag(5, 0); Pump(60);
            var spec = w.BuildSpec(); Check(spec.Keyframes.Count >= 2 && spec.Problem(30) is null, "the keyframes go into the spec: " + spec.Keyframes.Count);
            Check(spec.Keyframes[0].X == 0 && spec.Keyframes[^1].X == 1, "left edge first, right edge last: " + string.Join(" ", spec.Keyframes.Select(k => $"{k.Time:0.00}:{k.X:0.00}")));
            follow.IsChecked = false; Pump(60);

            // fit with blurred bars, outputs
            S4Click(w, "FitBlur"); Pump(200); Check(S4Eval(w, "getComputedStyle(document.getElementById('f')).display") == "none", "with blurred bars the whole picture is kept and no frame is drawn"); Check(w.ForcedText == Loc.T("clip.note.forced_blur") && w.SizeText.Contains("x"), "blurred bars: " + w.SizeText + " / " + w.ForcedText);
            S4Click(w, "FitCrop");
            w.SetOutput("Mp3"); Pump(100); Check(((StackPanel)w.FindName("CropTools")).Visibility == Visibility.Collapsed && w.SizeText == Loc.T("clip.text.audio_out") && ((FrameworkElement)w.FindName("Mp3Row")).Visibility == Visibility.Visible, "audio only hides the crop tools and shows the bitrate");
            Check(S4Eval(w, "getComputedStyle(document.getElementById('f')).display") == "none", "and the frame leaves the picture");
            ((ComboBox)w.FindName("BitrateBox")).SelectedIndex = 2; Check(w.BuildSpec().Mp3Kbps == 128 && w.BuildSpec().Output == ClipOutput.Mp3 && w.BuildSpec().Shape == ClipShape.Original, "MP3 at 128 kb/s, no shape");
            w.SetOutput("OggCopy"); Pump(60); Check(!((Button)w.FindName("OkButton")).IsEnabled && ((TextBlock)w.FindName("PlanError")).Text == Loc.T("clip.err.ogg_codec"), "OGG copy of AAC sound is refused with the reason");
            w.SetOutput("M4a"); w.SetOutput("Video"); w.SetShape("Original"); w.SetCut(false); Pump(60);
            Check(w.CurrentPlan!.Cut == ClipCutMode.Quick && w.ForcedText == "" && ((TextBlock)w.FindName("CutNote")).Text == Loc.T("clip.note.quick"), "a plain quick cut says it cuts at the nearest keyframe");
            w.SetCut(true); Pump(60); Check(((TextBlock)w.FindName("CutNote")).Text.StartsWith(Loc.T("clip.note.exact")) && ((TextBlock)w.FindName("CutNote")).Text.Contains(Loc.T("clip.note.estimate", Loc.T("clip.est.sec", 5), "")[..8]), "Exact shows an estimate: " + ((TextBlock)w.FindName("CutNote")).Text);

            // use the part
            w.SetShape("Square11"); w.CommitTyped("0:07.5", "0:12"); S4Click(w, "OkButton");
            Check(w.Result is { } r && r.Start == 7.5 && r.End == 12 && r.Shape == ClipShape.Square11 && r.SourceWidth == 640 && r.Problem(30) is null, "the result is the chosen part");
        }
        finally { try { w.Close(); } catch (InvalidOperationException) { } }
    }
    private static void Near2(double actual, double expected, double tolerance, string what) { if (Math.Abs(actual - expected) > tolerance) throw new Exception($"FAIL: {what}: expected {expected:0.###} +- {tolerance}, got {actual:0.###}"); passed++; Console.WriteLine("PASS: " + what); }

    private static void S4RelayAndExpiry(string scratch)
    {
        var video = S4Video(scratch); using var server = new S4Server(video) { RequireCookie = "sid=1" };
        int refreshes = 0;
        ClipSource Preview(string cookie) => new() { VideoLocation = server.Url, Duration = 30, Width = 640, Height = 360, Fps = 25, VideoCodec = "h264", AudioCodec = "aac", Headers = new[] { new KeyValuePair<string, string>("Cookie", cookie) } };
        var w = S4Window(scratch, S4Source(video), Preview("sid=1"), ct => { Interlocked.Increment(ref refreshes); return Task.FromResult<ClipSource?>(Preview("sid=2")); });
        try
        {
            Await(w.ReadyTask, 40);
            Check(w.Relay is not null && w.Relay.Url.StartsWith("http://127.0.0.1:"), "a link that needs a cookie is played through the local relay");
            var times = new List<double>(); w.PreviewStage.Time += (t, p) => { if (!p) times.Add(t); };
            S4Click(w, "PlayButton"); S4Wait(() => times.Count > 5 && times[^1] > 0.5, "playing through the relay");
            Check(server.Seen.Any(s => s.Contains("cookie=sid=1")) && server.Denied == 0, "the host got the cookie, the page never had it");
            var page = S4Eval(w, "document.getElementById('v').currentSrc")!; Check(page.Contains(w.Relay.Token) && !page.Contains(server.Url), "the page only knows the relay address");
            // the link runs out: the next request gets a 403, the window asks again and goes on
            // The browser engine does not always ask the relay again for a file it already holds in memory, so the request that runs into the
            // expired link is made here, as the player would make it: the relay must answer 410 and the window must ask for a new link.
            server.RequireCookie = "sid=2"; w.PreviewStage.SetSource(w.Relay.Url);
            using (var probe = new System.Net.Http.HttpClient(new System.Net.Http.HttpClientHandler { UseProxy = false }))
            {
                var answer = probe.GetAsync(w.Relay.Url, System.Net.Http.HttpCompletionOption.ResponseHeadersRead); Await(answer, 20);
                Check((int)answer.Result.StatusCode == 410 || (refreshes >= 1 && (int)answer.Result.StatusCode is 200 or 206), "the relay answers a request on an expired link with 410 (or, when the player already asked, serves the new link): " + (int)answer.Result.StatusCode);
            }
            S4Wait(() => server.Denied > 0, "the host refusing the old link", 20);
            S4Wait(() => refreshes >= 1, "a new link being asked for", 30);
            times.Clear(); w.PreviewStage.Play(); S4Wait(() => times.Count > 5, "playing again after the new link", 30);
            // the browser engine may keep playing from what it already holds, so the new link is proven with a request through the relay, as the player would make it
            using (var probe2 = new System.Net.Http.HttpClient(new System.Net.Http.HttpClientHandler { UseProxy = false }))
            {
                var req = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get, w.Relay.Url); req.Headers.TryAddWithoutValidation("Range", "bytes=0-99");
                var ok = probe2.SendAsync(req, System.Net.Http.HttpCompletionOption.ResponseHeadersRead); Await(ok, 20);
                Check((int)ok.Result.StatusCode is 200 or 206, "after the new link the relay serves the file again");
            }
            Check(refreshes == 1 && server.Seen.Any(s => s.Contains("cookie=sid=2")), "one new link was asked for and used (asked " + refreshes + " times)");
        }
        finally { try { w.Close(); } catch (InvalidOperationException) { } }
            }

    private static void S4NoPreviewStills(string scratch)
    {
        var video = S4Video(scratch);
        var w = S4Window(scratch, S4Source(video), null);
        try
        {
            Await(w.ReadyTask, 40); Await(w.FilmstripTask, 60); Pump(500);
            Check(w.ShowsStill, "without a preview the window shows still pictures");
            S4Wait(() => S4Eval(w, "document.getElementById('s').style.display") == "block", "the still picture");
            var first = S4Eval(w, "document.getElementById('s').src.length")!;
            w.TimelineBar.DragTo("playhead", 20); w.TimelineBar.DragTo("start", 20); Pump(100);
            S4Wait(() => S4Eval(w, "document.getElementById('s').src.length") != first, "a new still picture for the new place", 15);
            Check(w.TimelineBar.LoadedFrames == 24, "the filmstrip is made without a preview too");
            w.SetShape("Square11"); Pump(200);
            Check(S4Eval(w, "getComputedStyle(document.getElementById('f')).display") == "block", "the frame can be placed over a still picture");
            S4Click(w, "PlayButton"); Check(!w.IsPlaying, "play does nothing without a preview");
        }
        finally { try { w.Close(); } catch (InvalidOperationException) { } }
    }

    // ---------------------------------------------------------------- the YouTube dialog
    private static void S4DialogFlow(string scratch)
    {
        var video = S4Video(scratch); var state = Path.Combine(scratch, "s4-dlg"); Directory.CreateDirectory(state);
        var service = new YoutubeService(state); var mux = new ToolManager(state, bundleDirectory: S4Tools());
        var metadata = new YoutubeMetadata("My: sample?", new[] {
            new YoutubeFormat("18", "mp4", 360, 0, true, true, 5_000_000, false, "avc1.42001E", "mp4a.40.2", 25), new YoutubeFormat("137", "mp4", 1080, 0, true, false, 90_000_000, false, "avc1.640028", null, 25),
            new YoutubeFormat("140", "m4a", 0, 128, false, true, 3_000_000, false, null, "mp4a.40.2") });
        var asked = new List<string>(); ClipWindowInput? seen = null; ClipSpec? answer = new ClipSpec { Start = 12, End = 20.5, Shape = ClipShape.Vertical916, Cut = ClipCutMode.Quick };
        var dialog = new YoutubeOptionsDialog(new DownloadRequest("https://www.youtube.com/watch?v=aqz-KE-bpKQ"), Path.Combine(scratch, "s4-dl"), service, mux, (_, _) => Task.FromResult(metadata));
        dialog.ClipResolver = (u, f, t, ct) => { asked.Add(f); return Task.FromResult(new ClipSource { VideoLocation = video, Duration = 30, Width = f == "18" ? 640 : 1920, Height = f == "18" ? 360 : 1080, Fps = 25, Headers = Array.Empty<KeyValuePair<string, string>>() }); };
        dialog.ClipWindowFactory = input => { seen = input; return answer; };
        dialog.Show(); Pump(100);
        try
        {
            AwaitUi(() => dialog.ReadAsync()); Pump(200);
            var check = (CheckBox)dialog.FindName("ClipCheck"); Check(check.IsEnabled, "the tick box is available once the video is known");
            check.IsChecked = true; Await(dialog.ClipTask); Pump(100);
            Check(seen is not null && seen.Source.Width == 1920 && seen.Source.VideoCodec == "avc1.640028" && seen.Source.AudioCodec == "mp4a.40.2", "the window got the direct links and the real format's codecs");
            Check(asked.Count == 2 && asked[0] == "137+140" && asked[1] == "18", "the download format and a small preview format were asked for: " + string.Join(",", asked));
            Check(seen!.Preview is not null && seen.PreviewHeight == 360 && !seen.AudioOnlySource && seen.Title == "My: sample?", "a low-quality preview was chosen");
            Check(dialog.ChosenClip == answer && dialog.ClipSummaryText.Contains("00:12") && dialog.ClipSummaryText.Contains("00:20.5") && dialog.ClipNoteText == "", "the choice is shown: " + dialog.ClipSummaryText);
            AwaitUi(() => dialog.AcceptAsync(DownloadOptionsDialog.DialogAction.Queue)); Pump(60);
            var req = dialog.Request!; Check(req.Youtube!.Clip == answer && req.Youtube.Subtitles is null && !req.Youtube.Mp3, "the job carries the part");
            Check(req.FileName!.Contains(" [12s-20s]") && req.FileName.EndsWith(".mp4") && !req.FileName.Contains('?') && !req.FileName.Contains(':'), "the name carries the range and is a safe name: " + req.FileName);
            Check(req.Youtube.Validate0(), "the selection is valid");
        }
        finally { dialog.Close(); }

        // video only is not allowed; a part that was not chosen stops the download
        var d2 = new YoutubeOptionsDialog(new DownloadRequest("https://www.youtube.com/watch?v=aqz-KE-bpKQ"), Path.Combine(scratch, "s4-dl2"), service, mux, (_, _) => Task.FromResult(metadata));
        d2.ClipResolver = (u, f, t, ct) => Task.FromResult(new ClipSource { VideoLocation = video, Duration = 30, Width = 640, Height = 360 }); d2.ClipWindowFactory = _ => null; d2.Show(); Pump(80);
        try
        {
            AwaitUi(() => d2.ReadAsync()); Pump(200);
            var c2 = (CheckBox)d2.FindName("ClipCheck"); c2.IsChecked = true; Await(d2.ClipTask); Pump(60);
            Check(c2.IsChecked == false, "closing the clip window without a choice clears the tick");
            c2.IsChecked = true; Await(d2.ClipTask); Pump(40); c2.IsChecked = true;
            var typeVideoOnly = (RadioButton)d2.FindName("TypeVideoOnly"); typeVideoOnly.IsChecked = true; Pump(80);
            Check(!c2.IsEnabled && c2.IsChecked == false && c2.ToolTip is string tip && tip == Loc.T("clip.tip.no_video_only"), "a picture without sound cannot be cut: the tick is off with a reason");
            ((RadioButton)d2.FindName("TypeAudioOnly")).IsChecked = true; Pump(80);
            d2.ClipWindowFactory = input => { Check(input.AudioOnlySource, "audio only is passed on"); return new ClipSpec { Start = 1, End = 4, Output = ClipOutput.Mp3 }; };
            c2.IsEnabled = true; c2.IsChecked = true; Await(d2.ClipTask); Pump(60);
            AwaitUi(() => d2.AcceptAsync(DownloadOptionsDialog.DialogAction.StartNow)); var r2 = d2.Request!;
            Check(r2.Youtube!.Clip!.Output == ClipOutput.Mp3 && r2.FileName!.EndsWith(".mp3") && !r2.Youtube.Mp3, "an audio part is an MP3 file: " + r2.FileName);
        }
        finally { d2.Close(); }
    }

    // ---------------------------------------------------------------- pictures
    private static void S4Compose(ClipWindow w, string name)
    {
        w.UpdateLayout();
        var png = Await(w.PreviewStage.CaptureAsync());
        var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap(Math.Max(1, (int)w.ActualWidth), Math.Max(1, (int)w.ActualHeight), 96, 96, PixelFormats.Pbgra32); bmp.Render(w);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawImage(bmp, new Rect(0, 0, bmp.Width, bmp.Height));
            if (png is { Length: > 0 })
            {
                var img = new System.Windows.Media.Imaging.BitmapImage(); img.BeginInit(); img.StreamSource = new MemoryStream(png); img.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; img.EndInit();
                var origin = w.PreviewStage.TranslatePoint(new Point(0, 0), w); dc.DrawImage(img, new Rect(origin.X, origin.Y, w.PreviewStage.ActualWidth, w.PreviewStage.ActualHeight));
            }
        }
        var final = new System.Windows.Media.Imaging.RenderTargetBitmap(bmp.PixelWidth, bmp.PixelHeight, 96, 96, PixelFormats.Pbgra32); final.Render(visual);
        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder(); enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(final));
        using var file = File.Create(Path.Combine(S4Shots(), name + ".png")); enc.Save(file);
    }

    private static void S4Shots(string scratch)
    {
        var video = S4Video(scratch); using var server = new S4Server(video);
        try
        {
            foreach (var (theme, lang) in new[] { ("Light", "en"), ("Dark", "en"), ("Light", "ar"), ("Forest", "de") })
            {
                UseTheme(theme); Loc.SetLanguage(lang); var tag = $"{theme.ToLowerInvariant()}-{lang}";
                var w = S4Window(scratch, S4Source(video), new ClipSource { VideoLocation = server.Url, Duration = 30, Width = 640, Height = 360, Fps = 25, VideoCodec = "h264", AudioCodec = "aac" }, show: false);
                w.FlowDirection = Loc.FlowDirection; w.Show();
                Await(w.ReadyTask, 40); Await(w.FilmstripTask, 60);
                w.CommitTyped("0:08", "0:19"); w.Timeline.SetPlayhead(12); w.PreviewStage.Seek(12); Pump(700);
                S4Compose(w, "clip-plain-" + tag);
                w.SetShape("Vertical916"); w.Crop!.Drag(-0.15, 0); Pump(700); S4Compose(w, "clip-916-" + tag);
                var scroller = Find<ScrollViewer>(w)!; scroller.ScrollToEnd(); Pump(400); S4Compose(w, "clip-916-lower-" + tag); scroller.ScrollToTop(); Pump(200);
                if (theme == "Light" && lang == "en")
                {
                    w.SetShape("Square11"); w.Crop.SetFollow(true); w.Crop.PlayTime = 0; w.Crop.Center(); w.Crop.Drag(-1, 0); w.Crop.PlayTime = 8; w.Crop.Drag(5, 0); Pump(500); S4Compose(w, "clip-keyframes-" + tag);
                    S4Click(w, "FitBlur"); Pump(500); S4Compose(w, "clip-blur-" + tag);
                    w.SetShape("Original"); w.SetOutput("Mp3"); Pump(400); S4Compose(w, "clip-mp3-" + tag); scroller.ScrollToEnd(); Pump(300); S4Compose(w, "clip-mp3-lower-" + tag);
                }
                w.Close();
            }
        }
        finally { UseTheme("Light"); Loc.SetLanguage("en"); }
    }
}

internal static class S4Extensions
{
    /// <summary>Validate() without throwing, for a plain Check.</summary>
    public static bool Validate0(this YoutubeSelection s) { try { s.Validate(); return true; } catch (ArgumentException) { return false; } }
}
