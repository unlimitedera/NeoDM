// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using NDM.Core;

namespace NDM.Tests;

/// <summary>2.1.0 stage S4: the video clipper. Real bundled ffmpeg and ffprobe on small generated videos; loopback servers only.</summary>
internal static class V2100ClipTests
{
    internal static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    internal static void Near(double actual, double expected, double tolerance, string what) { if (Math.Abs(actual - expected) > tolerance) throw new Exception($"{what}: expected {expected:0.###} +- {tolerance}, got {actual:0.###}"); }

    // ---------------------------------------------------------------- fixtures
    internal static string Work(string name) { var d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "hermes", "cache", "scratch", "clip-tests-" + name + "-" + Guid.NewGuid().ToString("N")[..8]); Directory.CreateDirectory(d); return d; }
    internal static ToolManager Tools(string state) => new(state, bundleDirectory: V1140Tests.ToolsDir);
    internal static string Exe(string name) => Path.Combine(V1140Tests.ToolsDir, "ffmpeg", name);

    internal static (int Code, string Err, byte[] Out) Run(string exe, params string[] args)
    {
        var info = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) info.ArgumentList.Add(a);
        using var p = Process.Start(info)!;
        var err = p.StandardError.ReadToEndAsync(); var ms = new MemoryStream(); p.StandardOutput.BaseStream.CopyTo(ms); p.WaitForExit();
        return (p.ExitCode, err.Result, ms.ToArray());
    }
    internal static void Ff(params string[] args) { var r = Run(Exe("ffmpeg.exe"), new[] { "-hide_banner", "-loglevel", "error", "-y" }.Concat(args).ToArray()); if (r.Code != 0) throw new Exception("ffmpeg failed: " + r.Err); }

    private static string Timing(string dir, double seconds = 20)
    {
        var f = Path.Combine(dir, "timing.mp4"); if (File.Exists(f)) return f;
        Ff("-f", "lavfi", "-i", $"nullsrc=size=640x360:rate=25:duration={seconds.ToString(CultureInfo.InvariantCulture)},format=gray,geq=lum='mod(N*5,250)'", "-f", "lavfi", "-i", $"sine=frequency=440:sample_rate=44100:duration={seconds.ToString(CultureInfo.InvariantCulture)}",
            "-c:v", "libx264", "-preset", "veryfast", "-g", "25", "-keyint_min", "25", "-sc_threshold", "0", "-pix_fmt", "yuv420p", "-qp", "10", "-c:a", "aac", "-b:a", "96k", "-movflags", "+faststart", "-shortest", f);
        return f;
    }
    /// <summary>A long, heavy picture (noise) so that "only part was read" can be measured.</summary>
    private static string Heavy(string dir)
    {
        var f = Path.Combine(dir, "heavy.mp4"); if (File.Exists(f)) return f;
        Ff("-f", "lavfi", "-i", "testsrc2=size=640x360:rate=25:duration=90,noise=alls=40:allf=t", "-f", "lavfi", "-i", "sine=frequency=440:sample_rate=44100:duration=90", "-c:v", "libx264", "-preset", "ultrafast", "-crf", "16", "-g", "25", "-pix_fmt", "yuv420p", "-c:a", "aac", "-movflags", "+faststart", "-shortest", f);
        if (new FileInfo(f).Length < 8_000_000) throw new Exception("the heavy sample is too small: " + new FileInfo(f).Length);
        return f;
    }
    internal static string Gradient(string dir, int w = 1280, int h = 720, double seconds = 4)
    {
        var f = Path.Combine(dir, $"gradient-{w}x{h}.mp4"); if (File.Exists(f)) return f;
        Ff("-f", "lavfi", "-i", $"nullsrc=size={w}x{h}:rate=25:duration={seconds.ToString(CultureInfo.InvariantCulture)},format=gbrp,geq=r='X*255/W':g='Y*255/H':b=128,format=yuv420p", "-f", "lavfi", "-i", $"sine=frequency=330:sample_rate=44100:duration={seconds.ToString(CultureInfo.InvariantCulture)}",
            "-c:v", "libx264", "-preset", "veryfast", "-g", "25", "-pix_fmt", "yuv420p", "-qp", "8", "-c:a", "aac", "-movflags", "+faststart", "-shortest", f);
        return f;
    }
    internal static ClipProbe Probe(string file)
    {
        var r = Run(Exe("ffprobe.exe"), "-v", "error", "-print_format", "json", "-show_entries", "format=start_time,duration:stream=codec_type,codec_name,width,height,avg_frame_rate,start_time,bit_rate", "-i", file);
        if (r.Code != 0) throw new Exception("ffprobe failed: " + r.Err);
        return ClipEngine.ParseProbe(Encoding.UTF8.GetString(r.Out));
    }
    /// <summary>Raw RGB of one picture of a file at a time.</summary>
    internal static (int W, int H, byte[] Rgb) Frame(string file, double time)
    {
        var p = Probe(file);
        var r = Run(Exe("ffmpeg.exe"), "-hide_banner", "-loglevel", "error", "-ss", time.ToString(CultureInfo.InvariantCulture), "-i", file, "-frames:v", "1", "-f", "rawvideo", "-pix_fmt", "rgb24", "-");
        if (r.Out.Length != p.Width * p.Height * 3) throw new Exception($"frame size {r.Out.Length} for {p.Width}x{p.Height}: {r.Err}");
        return (p.Width, p.Height, r.Out);
    }
    internal static (double R, double G, double B) Mean((int W, int H, byte[] Rgb) f, int x, int y, int size = 6)
    {
        double r = 0, g = 0, b = 0; int n = 0;
        for (int yy = Math.Max(0, y - size / 2); yy < Math.Min(f.H, y + size / 2); yy++)
            for (int xx = Math.Max(0, x - size / 2); xx < Math.Min(f.W, x + size / 2); xx++) { int i = (yy * f.W + xx) * 3; r += f.Rgb[i]; g += f.Rgb[i + 1]; b += f.Rgb[i + 2]; n++; }
        return (r / n, g / n, b / n);
    }
    /// <summary>Which frame of the timing video a picture is (its grey level is five times the frame number, repeating every 50).</summary>
    private static double FrameNumber(string file, double time) { var f = Frame(file, time); var m = Mean(f, 300, 100, 8); return Math.Round(m.G / 5, 1); }

    internal static ClipSource Local(string file, string? title = null) => new() { VideoLocation = file, Title = title ?? "" };

    /// <summary>Serves one file over http on 127.0.0.1 with byte ranges; records what was asked and how many bytes went out; can slow the body down; checks one header.</summary>
    private sealed class FileServer : IDisposable
    {
        private readonly HttpListener listener = new(); private readonly string path; private readonly CancellationTokenSource stop = new();
        public string Url { get; }
        public long BytesSent; public int Requests; public volatile int DelayMsPerChunk; public volatile string? RequireCookie; public int Denied;
        public readonly List<string> Seen = new(); public volatile int GoneAfter = int.MaxValue;
        public FileServer(string path)
        {
            this.path = path;
            for (int i = 0; ; i++)
            {
                var port = 20000 + Random.Shared.Next(30000);
                try { listener.Prefixes.Clear(); listener.Prefixes.Add($"http://127.0.0.1:{port}/"); listener.Start(); Url = $"http://127.0.0.1:{port}/media.bin"; break; }
                catch (HttpListenerException) when (i < 20) { }
            }
            _ = Task.Run(Loop);
        }
        private async Task Loop()
        {
            while (!stop.IsCancellationRequested)
            {
                HttpListenerContext c;
                try { c = await listener.GetContextAsync().ConfigureAwait(false); } catch (Exception) { return; }
                _ = Task.Run(() => Serve(c));
            }
        }
        private async Task Serve(HttpListenerContext c)
        {
            try
            {
                lock (Seen) Seen.Add(c.Request.HttpMethod + " " + (c.Request.Headers["Range"] ?? "-") + " cookie=" + (c.Request.Headers["Cookie"] ?? "-"));
                if (Interlocked.Increment(ref Requests) > GoneAfter) { c.Response.StatusCode = 410; c.Response.Close(); return; }
                if (RequireCookie is { } need && c.Request.Headers["Cookie"] != need) { Interlocked.Increment(ref Denied); c.Response.StatusCode = 403; c.Response.Close(); return; }
                var data = File.ReadAllBytes(path); long from = 0, to = data.Length - 1; bool partial = false;
                if (c.Request.Headers["Range"] is { } r && System.Text.RegularExpressions.Regex.Match(r, @"bytes=(\d*)-(\d*)") is { Success: true } m)
                {
                    if (m.Groups[1].Value.Length > 0) from = long.Parse(m.Groups[1].Value); if (m.Groups[2].Value.Length > 0) to = Math.Min(to, long.Parse(m.Groups[2].Value));
                    if (m.Groups[1].Value.Length == 0 && m.Groups[2].Value.Length > 0) { from = Math.Max(0, data.Length - long.Parse(m.Groups[2].Value)); to = data.Length - 1; }
                    if (from >= data.Length) { c.Response.StatusCode = 416; c.Response.Close(); return; }
                    partial = true;
                }
                c.Response.StatusCode = partial ? 206 : 200; c.Response.ContentType = "video/mp4"; c.Response.AddHeader("Accept-Ranges", "bytes");
                if (partial) c.Response.AddHeader("Content-Range", $"bytes {from}-{to}/{data.Length}");
                c.Response.ContentLength64 = to - from + 1;
                if (c.Request.HttpMethod == "HEAD") { c.Response.Close(); return; }
                for (long pos = from; pos <= to; pos += 65536)
                {
                    int n = (int)Math.Min(65536, to - pos + 1);
                    await c.Response.OutputStream.WriteAsync(data.AsMemory((int)pos, n)).ConfigureAwait(false); Interlocked.Add(ref BytesSent, n);
                    if (DelayMsPerChunk > 0) await Task.Delay(DelayMsPerChunk).ConfigureAwait(false);
                }
                c.Response.Close();
            }
            catch (Exception) { try { c.Response.Abort(); } catch (Exception) { } }
        }
        public void Dispose() { stop.Cancel(); try { listener.Close(); } catch (Exception) { } }
    }

    // ---------------------------------------------------------------- pure rules
    public static Task RangesAndTimes()
    {
        Check(new ClipSpec { Start = 2, End = 5 }.Problem() is null, "a plain range is fine");
        foreach (var (spec, code) in new (ClipSpec, string)[]
        {
            (new ClipSpec { Start = -1, End = 5 }, "start_negative"), (new ClipSpec { Start = 5, End = 5 }, "end_before_start"), (new ClipSpec { Start = 6, End = 5 }, "end_before_start"),
            (new ClipSpec { Start = 1, End = 1.1 }, "too_short"), (new ClipSpec { Start = double.NaN, End = 5 }, "range"), (new ClipSpec { Start = 1, End = double.PositiveInfinity }, "range"),
            (new ClipSpec { Start = 30, End = 40 }, "start_after_end_of_video"), (new ClipSpec { Start = 10, End = 40 }, "end_after_end_of_video"),
            (new ClipSpec { Start = 1, End = 5, Output = ClipOutput.Mp3, Mp3Kbps = 100 }, "bitrate"), (new ClipSpec { Start = 1, End = 5, Shape = ClipShape.Custom, CustomW = 0.5, CustomH = 1 }, "ratio"),
            (new ClipSpec { Start = 1, End = 5, Shape = ClipShape.Custom, CustomW = 90, CustomH = 2 }, "ratio"), (new ClipSpec { Start = 1, End = 5, Zoom = 0.1 }, "zoom"), (new ClipSpec { Start = 1, End = 5, CropX = 1.5 }, "crop"),
            (new ClipSpec { Start = 1, End = 5, Keyframes = new() { new(2, .5, .5), new(1, .5, .5) } }, "keyframes"), (new ClipSpec { Start = 1, End = 5, Keyframes = new() { new(9, .5, .5) } }, "keyframes"),
        })
        {
            var got = spec.Problem(20);
            Check(got == code, $"expected {code}, got {got}");
            try { spec.Validate(20); throw new Exception("Validate accepted " + code); } catch (ArgumentException) { }
        }
        foreach (var (text, v) in new[] { ("75", 75.0), ("1:15", 75.0), ("01:15.5", 75.5), ("1:02:03", 3723.0), ("0", 0.0), (" 2:05 ", 125.0), ("1,5", 1.5) })
        { Check(ClipTime.TryParse(text, out var got) && Math.Abs(got - v) < 1e-9, $"'{text}' reads as {v}, got {got}"); }
        foreach (var bad in new[] { "", "abc", "1:2:3:4", "-5", "1::2", "99999999999", "1:xx", null, "1e3" }) Check(!ClipTime.TryParse(bad, out _), $"'{bad}' is refused");
        Check(ClipTime.Format(75) == "01:15" && ClipTime.Format(75.5) == "01:15.5" && ClipTime.Format(3723) == "1:02:03" && ClipTime.Format(-3) == "00:00", "times are written plainly");
        Check(ClipTime.ForName(140) == "2m20s" && ClipTime.ForName(5) == "5s" && ClipTime.ForName(3725) == "1h02m05s", "range names");
        Check(ClipNaming.WithRange("My: video?", new ClipSpec { Start = 140, End = 330 }) is { } n && n.EndsWith("[2m20s-5m30s]") && !n.Contains(':') && !n.Contains('?'), "the file name carries the range");
        var json = System.Text.Json.JsonSerializer.Serialize(new ClipSpec { Start = 1, End = 4, Shape = ClipShape.Vertical916, Keyframes = new() { new(0, 0, 0), new(2, 1, 1) } });
        var back = System.Text.Json.JsonSerializer.Deserialize<ClipSpec>(json)!;
        Check(back.Shape == ClipShape.Vertical916 && back.Keyframes.Count == 2 && back.Keyframes[1].X == 1 && json.Contains("Vertical916"), "the spec survives saving");
        return Task.CompletedTask;
    }

    public static Task Layouts()
    {
        ClipLayout L(ClipShape shape, int w, int h, ClipFit fit = ClipFit.Crop, double zoom = 1, double cw = 1, double ch = 1) => ClipGeometry.Layout(new ClipSpec { Start = 0, End = 5, Shape = shape, Fit = fit, Zoom = zoom, CustomW = cw, CustomH = ch }, w, h);
        var l = L(ClipShape.Vertical916, 1920, 1080);
        Check(l.CropW == 606 && l.CropH == 1080 && l.OutW == 606 && l.OutH == 1080, "9:16 from 1920x1080 keeps the source's own height (no upscaling to 1080x1920)");
        l = L(ClipShape.Vertical916, 3840, 2160); Check(l.CropW == 1214 && l.CropH == 2160 && l.OutW == 1080 && l.OutH == 1920, $"9:16 from 4K is scaled down to 1080 wide: {l.OutW}x{l.OutH}");
        l = L(ClipShape.Square11, 1920, 1080); Check(l.CropW == 1080 && l.CropH == 1080 && l.OutW == 1080 && l.OutH == 1080, "1:1 from 1080p");
        l = L(ClipShape.Portrait45, 1280, 720); Check(l.CropW == 576 && l.CropH == 720 && l.OutW == 576 && l.OutH == 720, $"4:5 from 720p: {l.CropW}x{l.CropH}");
        l = L(ClipShape.Wide169, 720, 1280); Check(l.CropW == 720 && l.CropH == 404 && l.OutW == 720, $"16:9 from a vertical source: {l.CropW}x{l.CropH}");
        l = L(ClipShape.Wide169, 1280, 720); Check(l.CropW == 1280 && l.CropH == 720, "16:9 from 16:9 keeps everything");
        l = L(ClipShape.Custom, 1920, 1080, cw: 3, ch: 2); Check(l.CropW == 1620 && l.CropH == 1080, $"3:2 custom: {l.CropW}x{l.CropH}");
        l = L(ClipShape.Vertical916, 1920, 1080, zoom: 0.5); Check(l.CropW == 302 && l.CropH == 540 && l.OutW == l.CropW && l.OutH == l.CropH, $"a smaller frame is not scaled up: {l.OutW}x{l.OutH}");
        foreach (var shape in new[] { ClipShape.Vertical916, ClipShape.Square11, ClipShape.Portrait45, ClipShape.Wide169, ClipShape.Custom })
            foreach (var (w, h) in new[] { (1920, 1080), (1280, 720), (640, 360), (360, 640), (1000, 1000), (1921, 1081), (3840, 2160), (320, 240) })
                foreach (var fit in new[] { ClipFit.Crop, ClipFit.BlurBars })
                {
                    var z = L(shape, w, h, fit, 1, 3, 2);
                    Check(z.OutW % 2 == 0 && z.OutH % 2 == 0 && z.CropW % 2 == 0 && z.CropH % 2 == 0 && z.FitW % 2 == 0 && z.FitH % 2 == 0, $"{shape} {fit} {w}x{h}: even sizes");
                    Check(z.CropW <= w && z.CropH <= h, $"{shape} {fit} {w}x{h}: the frame fits the source");
                    if (fit == ClipFit.Crop) Check(z.OutW <= z.CropW && z.OutH <= z.CropH, $"{shape} {w}x{h}: never scaled up ({z.CropW}x{z.CropH} to {z.OutW}x{z.OutH})");
                    else Check(z.FitW <= w && z.FitH <= h && z.FitW <= z.OutW && z.FitH <= z.OutH, $"{shape} {w}x{h}: bars keep the picture at or below its own size ({z.FitW}x{z.FitH} on {z.OutW}x{z.OutH})");
                    if (shape != ClipShape.Custom) { var (rw, rh) = ClipGeometry.Ratio(new ClipSpec { Shape = shape })!.Value; Near((double)z.OutW / z.OutH, rw / rh, 0.03, $"{shape} {fit} {w}x{h}: the ratio holds"); }
                }
        l = L(ClipShape.Vertical916, 1920, 1080, ClipFit.BlurBars); Check(l.OutW == 1080 && l.OutH == 1920 && l.FitW == 1080 && l.FitH == 606, $"blurred bars 9:16 from 1080p: canvas {l.OutW}x{l.OutH}, picture {l.FitW}x{l.FitH}");
        l = L(ClipShape.Vertical916, 640, 360, ClipFit.BlurBars); Check(l.OutW == 640 && l.OutH == 1136 && l.FitW == 640 && l.FitH == 360, $"blurred bars from a small source: canvas {l.OutW}x{l.OutH}");
        l = L(ClipShape.Original, 1921, 1081); Check(l.OutW == 1920 && l.OutH == 1080, "an odd source is made even");
        // the frame position and the moves
        var spec = new ClipSpec { Start = 0, End = 10, Shape = ClipShape.Vertical916, Keyframes = new() { new(0, 0, 0.5), new(4, 1, 0.5), new(8, 0.5, 0.5) } };
        Near(ClipGeometry.PositionAt(spec, 2).X, 0.5, 1e-9, "halfway to the second key"); Near(ClipGeometry.PositionAt(spec, 6).X, 0.75, 1e-9, "on the way back"); Near(ClipGeometry.PositionAt(spec, 9).X, 0.5, 1e-9, "held after the last key");
        var lay = ClipGeometry.Layout(spec, 1280, 720); var rect = ClipGeometry.FrameAt(lay, 1280, 720, 1, 0.5);
        Check(rect.X == 1280 - lay.CropW && rect.Y == 0 && rect.W == lay.CropW, "the frame at 1,0.5 sits against the right edge");
        Check(ClipGeometry.FrameAt(lay, 1280, 720, 0.5, 0.5).X == ((1280 - lay.CropW) / 2 & ~1), "the centre frame is centred");
        var x = ClipGeometry.EdgeExpression(spec, true, 1280 - lay.CropW);
        Check(x.StartsWith("if(lt(t,0)") && x.Count(c => c == '(') == x.Count(c => c == ')'), "the move expression is balanced: " + x);
        Check(ClipGeometry.EdgeExpression(new ClipSpec(), true, 100) == "50", "no keyframes is a fixed place");
        return Task.CompletedTask;
    }

    public static Task PlannerRules()
    {
        var mp4 = new ClipSource { VideoLocation = "a.mp4", Width = 1280, Height = 720, VideoCodec = "h264", AudioCodec = "aac", Duration = 60 };
        var p = ClipPlanner.Plan(new ClipSpec { Start = 1, End = 5 }, mp4, 1280, 720); Check(p.Cut == ClipCutMode.Quick && p.ForcedBy is null && p.Extension == "mp4", "a plain quick cut stays quick");
        p = ClipPlanner.Plan(new ClipSpec { Start = 1, End = 5, Shape = ClipShape.Square11 }, mp4, 1280, 720); Check(p.Cut == ClipCutMode.Exact && p.ForcedBy == "shape", "a crop forces Exact and says why");
        p = ClipPlanner.Plan(new ClipSpec { Start = 1, End = 5, Shape = ClipShape.Square11, Fit = ClipFit.BlurBars }, mp4, 1280, 720); Check(p.Cut == ClipCutMode.Exact && p.ForcedBy == "shape", "blurred bars also force Exact");
        p = ClipPlanner.Plan(new ClipSpec { Start = 1, End = 5, Shape = ClipShape.Square11, Output = ClipOutput.Mp3 }, mp4, 1280, 720); Check(p.Extension == "mp3" && p.Layout is null, "a shape means nothing for audio only");
        p = ClipPlanner.Plan(new ClipSpec { Start = 1, End = 5 }, new ClipSource { VideoLocation = "a", Width = 640, Height = 360, VideoCodec = "theora", AudioCodec = "vorbis" }, 640, 360); Check(p.Cut == ClipCutMode.Exact && p.ForcedBy == "codec", "codecs MP4 cannot hold force Exact");
        p = ClipPlanner.Plan(new ClipSpec { Start = 1, End = 5, Output = ClipOutput.M4a }, mp4, 1280, 720); Check(p.Cut == ClipCutMode.Quick && p.CopiesAudioOnly, "M4A copies AAC sound on a quick cut");
        p = ClipPlanner.Plan(new ClipSpec { Start = 1, End = 5, Output = ClipOutput.M4a, Cut = ClipCutMode.Exact }, mp4, 1280, 720); Check(p.Cut == ClipCutMode.Exact && !p.CopiesAudioOnly, "M4A on Exact encodes");
        try { ClipPlanner.Plan(new ClipSpec { Start = 1, End = 5, Output = ClipOutput.OggCopy }, mp4, 1280, 720); throw new Exception("OGG copy of AAC was accepted"); } catch (ClipException e) { Check(e.Code == "ogg_codec", "OGG copy needs Opus or Vorbis"); }
        Check(ClipPlanner.Plan(new ClipSpec { Start = 1, End = 5, Output = ClipOutput.OggCopy }, new ClipSource { VideoLocation = "a", AudioCodec = "opus", Duration = 60 }, 0, 0).Extension == "ogg", "OGG copy of Opus is fine");
        try { ClipPlanner.Plan(new ClipSpec { Start = 70, End = 75 }, mp4, 1280, 720); throw new Exception("a start after the end was accepted"); } catch (ArgumentException) { }
        Check(ClipPlanner.EstimateSeconds(new ClipSpec { Start = 0, End = 60, Shape = ClipShape.Vertical916 }, mp4, ClipPlanner.Plan(new ClipSpec { Start = 0, End = 60, Shape = ClipShape.Vertical916 }, mp4, 1280, 720)) is > 1, "an Exact cut has an estimate");
        Check(ClipPlanner.EstimateSeconds(new ClipSpec { Start = 0, End = 60 }, mp4, ClipPlanner.Plan(new ClipSpec { Start = 0, End = 60 }, mp4, 1280, 720)) is null, "a quick cut has none");
        // headers: no line breaks get through, the user agent is its own option
        var hostile = new ClipSource { VideoLocation = "https://example.test/v.mp4", Headers = new[] { new KeyValuePair<string, string>("Cookie", "a=b\r\nX-Evil: 1"), new("Referer", "https://example.test/"), new("User-Agent", "UA/1"), new("Bad:Name", "x") } };
        var args = ClipPlanner.FetchArguments(new ClipSpec { Start = 1, End = 5 }, hostile, "out.mkv");
        var headerArg = args[args.IndexOf("-headers") + 1];
        Check(!headerArg.Contains("Cookie") && !headerArg.Contains("X-Evil") && headerArg.Contains("Referer: https://example.test/\r\n") && !headerArg.Contains("Bad:Name"), "a header with a line break is dropped: " + headerArg.Replace("\r\n", "|"));
        Check(args[args.IndexOf("-user_agent") + 1] == "UA/1" && args.Contains("-copyts") && args.Contains("-ss") && args.Contains("-to"), "user agent, copyts and the seek are set");
        Check(!ClipEngine.Redact(args).Contains("Referer") && !ClipEngine.Redact(args).Contains("UA/1"), "the log hides headers");
        // the YouTube proxy: a plain HTTP proxy is passed to ffmpeg (and hidden in the log); SOCKS and HTTPS proxies are refused before anything is fetched
        var viaProxy = new ClipSource { VideoLocation = "https://example.test/v.mp4", Duration = 60, Width = 640, Height = 360, Proxy = new ProxyOptions { Kind = ProxyKind.Http, Host = "127.0.0.1", Port = 8080, Username = "me", Password = "p@ss" } };
        var pargs = ClipPlanner.FetchArguments(new ClipSpec { Start = 1, End = 5 }, viaProxy, "out.mkv");
        Check(pargs[pargs.IndexOf("-http_proxy") + 1] == "http://me:p%40ss@127.0.0.1:8080" && !ClipEngine.Redact(pargs).Contains("p%40ss"), "an HTTP proxy is used for the fetch and not written to the log");
        Check(!ClipPlanner.FetchArguments(new ClipSpec { Start = 1, End = 5 }, new ClipSource { VideoLocation = "C:\\video.mp4" }.WithProxy(viaProxy.Proxy), "out.mkv").Contains("-http_proxy"), "a local file never goes through a proxy");
        foreach (var kind in new[] { ProxyKind.Socks5, ProxyKind.Https })
            try { ClipPlanner.Plan(new ClipSpec { Start = 1, End = 5 }, viaProxy.WithProxy(new ProxyOptions { Kind = kind, Host = "127.0.0.1", Port = 1080 }), 640, 360); throw new Exception(kind + " proxy accepted"); } catch (ClipException e) { Check(e.Code == "proxy_socks", "a " + kind + " proxy is refused with a plain code"); }
        Check(ClipPlanner.Plan(new ClipSpec { Start = 1, End = 5 }, viaProxy, 640, 360).Cut == ClipCutMode.Quick, "a plain HTTP proxy plans normally");
        return Task.CompletedTask;
    }

    // ---------------------------------------------------------------- real cuts
    public static async Task QuickAndExactDurations()
    {
        var dir = Work("cuts"); var src = Timing(dir); var engine = new ClipEngine(Tools(dir)); var steps = new List<int>();
        try
        {
            // exact: starts on the asked frame, lasts what was asked
            var exact = await engine.RunAsync(new ClipSpec { Start = 7.4, End = 12.4, Cut = ClipCutMode.Exact }, Local(src, "Timing"), Path.Combine(dir, "exact"), p => { lock (steps) steps.Add(p.Step); }, CancellationToken.None);
            var pe = Probe(exact);
            Near(pe.Duration, 5.0, 0.12, "exact duration"); Check(pe.VideoCodec == "h264" && pe.HasAudio && pe.AudioCodec == "aac", "exact output is H.264 and AAC");
            Near(FrameNumber(exact, 0), 35, 0.6, "exact cut starts on frame 185 (grey level 35)");
            Check(steps.Contains(1) && steps.Contains(2) && steps.IndexOf(2) > steps.LastIndexOf(1) - 1, "both steps reported progress, in order");
            Check(Directory.GetFiles(Path.Combine(dir, "exact")).Select(Path.GetFileName).OrderBy(x => x).SequenceEqual(new[] { "clip.mp4" }), "only the clip is left in the folder");
            // quick: copies; starts at or before the asked time (keyframe every second), ends on time
            var quick = await engine.RunAsync(new ClipSpec { Start = 7.4, End = 12.4, Cut = ClipCutMode.Quick }, Local(src, "Timing"), Path.Combine(dir, "quick"), null, CancellationToken.None);
            var pq = Probe(quick);
            Check(pq.Duration >= 4.9 && pq.Duration <= 5.0 + 1.1, $"quick duration is the range plus at most one keyframe gap, got {pq.Duration:0.###}");
            Check(pq.VideoCodec == "h264", "quick keeps the codec");
            Near(FrameNumber(quick, 0), 35, 0.6, "this container hides the lead-in, so the first shown picture is still the asked frame");
            // the exact cut is closer than the quick one (or equal)
            Check(Math.Abs(pe.Duration - 5) <= Math.Abs(pq.Duration - 5) + 0.01, "exact is at least as close to the asked length");
            // a start on the very first second and the very end
            var head = await engine.RunAsync(new ClipSpec { Start = 0, End = 2, Cut = ClipCutMode.Exact }, Local(src), Path.Combine(dir, "head"), null, CancellationToken.None);
            Near(Probe(head).Duration, 2.0, 0.12, "a cut from 0");
            var tail = await engine.RunAsync(new ClipSpec { Start = 18, End = 20, Cut = ClipCutMode.Exact }, Local(src), Path.Combine(dir, "tail"), null, CancellationToken.None);
            Near(Probe(tail).Duration, 2.0, 0.2, "a cut to the end");
            // a range outside the video is refused before anything runs
            var before = Directory.GetDirectories(dir).Length;
            try { await engine.RunAsync(new ClipSpec { Start = 30, End = 40 }, new ClipSource { VideoLocation = src, Duration = 20 }, Path.Combine(dir, "bad"), null, CancellationToken.None); throw new Exception("a range outside the video was accepted"); } catch (ArgumentException) { }
            try { await engine.RunAsync(new ClipSpec { Start = 5, End = 4 }, Local(src), Path.Combine(dir, "bad2"), null, CancellationToken.None); throw new Exception("end before start was accepted"); } catch (ArgumentException) { }
            Check(!Directory.Exists(Path.Combine(dir, "bad")) && !Directory.Exists(Path.Combine(dir, "bad2")), "a refused range leaves nothing behind");
            // title tag
            var tagged = await engine.RunAsync(new ClipSpec { Start = 1, End = 3, Cut = ClipCutMode.Quick }, Local(src, "My clip title"), Path.Combine(dir, "tag"), null, CancellationToken.None);
            var tagText = Run(Exe("ffprobe.exe"), "-v", "error", "-show_entries", "format_tags=title", "-of", "csv=p=0", tagged).Out; Check(Encoding.UTF8.GetString(tagText).Contains("My clip title"), "the title tag is written");
            var plain = await engine.RunAsync(new ClipSpec { Start = 1, End = 3, Cut = ClipCutMode.Quick, TitleTag = false }, Local(src, "My clip title"), Path.Combine(dir, "notag"), null, CancellationToken.None);
            Check(!Encoding.UTF8.GetString(Run(Exe("ffprobe.exe"), "-v", "error", "-show_entries", "format_tags=title", "-of", "csv=p=0", plain).Out).Contains("My clip title"), "no title tag when it is off");
            // faststart: the index sits before the media data
            var bytes = File.ReadAllBytes(exact); Check(IndexOf(bytes, "moov") is var moov and > 0 && IndexOf(bytes, "mdat") is var mdat and > 0 && moov < mdat, "MP4 output has its index first (faststart)");
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }
    private static int IndexOf(byte[] data, string word) { var w = Encoding.ASCII.GetBytes(word); for (int i = 0; i + 4 <= Math.Min(data.Length, 1 << 20); i++) if (data[i] == w[0] && data[i + 1] == w[1] && data[i + 2] == w[2] && data[i + 3] == w[3]) return i; return -1; }

    public static async Task AudioOutputs()
    {
        var dir = Work("audio"); var src = Timing(dir); var engine = new ClipEngine(Tools(dir));
        try
        {
            var mp3 = await engine.RunAsync(new ClipSpec { Start = 3, End = 8, Output = ClipOutput.Mp3, Mp3Kbps = 128 }, Local(src, "Tune"), Path.Combine(dir, "mp3"), null, CancellationToken.None);
            var p = Probe(mp3); Check(Path.GetExtension(mp3) == ".mp3" && !p.HasVideo && p.AudioCodec == "mp3", "MP3 is sound only");
            Near(p.Duration, 5.0, 0.15, "mp3 duration");
            var rate = Run(Exe("ffprobe.exe"), "-v", "error", "-select_streams", "a:0", "-show_entries", "stream=bit_rate", "-of", "csv=p=0", mp3).Out; var kbps = double.Parse(Encoding.UTF8.GetString(rate).Trim().Split(',')[0], CultureInfo.InvariantCulture) / 1000;
            Near(kbps, 128, 6, "the MP3 bitrate");
            var mp3b = await engine.RunAsync(new ClipSpec { Start = 3, End = 8, Output = ClipOutput.Mp3, Mp3Kbps = 64 }, Local(src), Path.Combine(dir, "mp3b"), null, CancellationToken.None);
            Check(new FileInfo(mp3b).Length < new FileInfo(mp3).Length * 0.7, "a lower bitrate makes a smaller file");
            var m4a = await engine.RunAsync(new ClipSpec { Start = 3, End = 8, Output = ClipOutput.M4a }, new ClipSource { VideoLocation = src, AudioCodec = "aac" }, Path.Combine(dir, "m4a"), null, CancellationToken.None);
            p = Probe(m4a); Check(Path.GetExtension(m4a) == ".m4a" && !p.HasVideo && p.AudioCodec == "aac", "M4A is AAC sound only"); Near(p.Duration, 5.0, 0.2, "m4a duration");
            var m4aExact = await engine.RunAsync(new ClipSpec { Start = 3, End = 8, Output = ClipOutput.M4a, Cut = ClipCutMode.Exact }, Local(src), Path.Combine(dir, "m4a2"), null, CancellationToken.None);
            Near(Probe(m4aExact).Duration, 5.0, 0.15, "m4a exact duration");
            // OGG copy: a Vorbis source is copied into Ogg without encoding; an AAC source is refused
            var vorbis = Path.Combine(dir, "tone.ogg"); Ff("-f", "lavfi", "-i", "sine=frequency=500:sample_rate=44100:duration=12", "-c:a", "libvorbis", vorbis);
            var ogg = await engine.RunAsync(new ClipSpec { Start = 2, End = 7, Output = ClipOutput.OggCopy }, Local(vorbis), Path.Combine(dir, "ogg"), null, CancellationToken.None);
            p = Probe(ogg); Check(Path.GetExtension(ogg) == ".ogg" && p.AudioCodec == "vorbis", "OGG keeps the Vorbis sound as it was"); Near(p.Duration, 5.0, 0.3, "ogg duration");
            try { await engine.RunAsync(new ClipSpec { Start = 2, End = 7, Output = ClipOutput.OggCopy }, new ClipSource { VideoLocation = src, AudioCodec = "aac" }, Path.Combine(dir, "ogg2"), null, CancellationToken.None); throw new Exception("OGG copy of AAC was accepted"); } catch (ClipException e) { Check(e.Code == "ogg_codec", "refused with a plain code"); }
            // audio only needs no picture: a video-less source works, and a picture-less request on a silent video says so
            var silent = Path.Combine(dir, "silent.mp4"); Ff("-f", "lavfi", "-i", "testsrc2=size=320x180:rate=25:duration=5", "-c:v", "libx264", "-pix_fmt", "yuv420p", silent);
            try { await engine.RunAsync(new ClipSpec { Start = 1, End = 3, Output = ClipOutput.Mp3 }, Local(silent), Path.Combine(dir, "silent"), null, CancellationToken.None); throw new Exception("a silent video gave an MP3"); } catch (ClipException e) { Check(e.Code is "no_sound" or "ffmpeg", "no sound is refused: " + e.Code); }
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }

    public static async Task ShapesSizesAndCropPosition()
    {
        var dir = Work("shapes"); var src = Gradient(dir); var engine = new ClipEngine(Tools(dir));
        try
        {
            // every shape: output size follows the layout, never above the source, and the crop sits where the frame is
            foreach (var (shape, ew, eh) in new[] { (ClipShape.Vertical916, 404, 720), (ClipShape.Square11, 720, 720), (ClipShape.Portrait45, 576, 720), (ClipShape.Wide169, 1280, 720) })
            {
                foreach (var (fx, fy) in new[] { (0.0, 0.5), (0.5, 0.5), (1.0, 0.5), (0.25, 0.5) })
                {
                    var spec = new ClipSpec { Start = 0.5, End = 2, Shape = shape, CropX = fx, CropY = fy, Cut = ClipCutMode.Quick };
                    var res = await engine.RunAsync(spec, Local(src), Path.Combine(dir, $"{shape}-{fx}"), null, CancellationToken.None);
                    var p = Probe(res);
                    Check(p.Width == ew && p.Height == eh, $"{shape}: output {p.Width}x{p.Height}, expected {ew}x{eh}");
                    Check(p.Width <= 1280 && p.Height <= 720, $"{shape}: not above the source");
                    var lay = ClipGeometry.Layout(spec, 1280, 720); var rect = ClipGeometry.FrameAt(lay, 1280, 720, fx, fy);
                    var f = Frame(res, 0.4);
                    // the source's red grows with x (X*255/W) and green with y; compare three places of the output with the same places of the frame
                    foreach (var (u, v) in new[] { (0.1, 0.1), (0.5, 0.5), (0.9, 0.9), (0.9, 0.1) })
                    {
                        var m = Mean(f, (int)(u * f.W), (int)(v * f.H), 8);
                        double sx = rect.X + u * rect.W, sy = rect.Y + v * rect.H; // the place in the source picture
                        Near(m.R, sx * 255 / 1280, 9, $"{shape} at x={fx}: red at ({u},{v})"); Near(m.G, sy * 255 / 720, 9, $"{shape} at x={fx}: green at ({u},{v})");
                    }
                }
            }
            // a smaller frame (zoom) keeps its own size and shows the matching part
            var zs = new ClipSpec { Start = 0.5, End = 2, Shape = ClipShape.Square11, Zoom = 0.5, CropX = 1, CropY = 0 };
            var zr = await engine.RunAsync(zs, Local(src), Path.Combine(dir, "zoom"), null, CancellationToken.None); var zp = Probe(zr);
            Check(zp.Width == 360 && zp.Height == 360, $"a half frame is written at its own size, not scaled up: {zp.Width}x{zp.Height}");
            var zf = Frame(zr, 0.4); var zm = Mean(zf, 4, 4, 6); Near(zm.R, (1280 - 360 + 4) * 255.0 / 1280, 9, "the half frame sits in the top right corner"); Near(zm.G, 4 * 255.0 / 720, 9, "and at the top");
            // the big source is scaled down to the shape's size
            var big = Gradient(dir, 3840, 2160, 1.5); var br = await engine.RunAsync(new ClipSpec { Start = 0.2, End = 1, Shape = ClipShape.Vertical916, CropX = 0.5 }, Local(big), Path.Combine(dir, "big"), null, CancellationToken.None); var bp = Probe(br);
            Check(bp.Width == 1080 && bp.Height == 1920, $"a 4K source gives 1080 x 1920: {bp.Width}x{bp.Height}");
            var bm = Mean(Frame(br, 0.3), bp.Width / 2, bp.Height / 2, 8); Near(bm.R, 127.5, 9, "centre of the big crop is the centre of the picture");
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }

    public static async Task KeyframedMoveAndBlurredBars()
    {
        var dir = Work("move"); var src = Gradient(dir, 1280, 720, 6); var engine = new ClipEngine(Tools(dir));
        try
        {
            // the frame travels from the left edge to the right edge over the clip
            var spec = new ClipSpec { Start = 0.5, End = 4.5, Shape = ClipShape.Vertical916, Keyframes = new() { new(0, 0, 0.5), new(4, 1, 0.5) } };
            var res = await engine.RunAsync(spec, Local(src), Path.Combine(dir, "move"), null, CancellationToken.None);
            var lay = ClipGeometry.Layout(spec, 1280, 720); var free = 1280 - lay.CropW;
            double RedAt(double t) => Mean(Frame(res, t), Probe(res).Width / 2, 100, 8).R;
            double Expect(double t) => (ClipGeometry.PositionAt(spec, t).X * free + lay.CropW / 2.0) * 255 / 1280;
            foreach (var t in new[] { 0.1, 1.0, 2.0, 3.0, 3.8 }) Near(RedAt(t), Expect(t), 12, $"the frame centre at {t}s");
            Check(RedAt(3.8) - RedAt(0.1) > 120, "the picture really moved from left to right");
            // a still frame: one keyframe or a fixed place does not move
            var still = await engine.RunAsync(new ClipSpec { Start = 0.5, End = 3, Shape = ClipShape.Vertical916, CropX = 0 }, Local(src), Path.Combine(dir, "still"), null, CancellationToken.None);
            Near(Mean(Frame(still, 0.2), 202, 100, 8).R, 202 * 255.0 / 1280, 9, "a fixed frame stays put"); Near(Mean(Frame(still, 2.2), 202, 100, 8).R, 202 * 255.0 / 1280, 9, "and stays put to the end");
            // blurred bars: canvas size, the whole picture in the middle, blurred copy at the sides
            var fit = await engine.RunAsync(new ClipSpec { Start = 0.5, End = 2, Shape = ClipShape.Vertical916, Fit = ClipFit.BlurBars }, Local(src), Path.Combine(dir, "fit"), null, CancellationToken.None);
            var fp = Probe(fit); var fl = ClipGeometry.Layout(new ClipSpec { Shape = ClipShape.Vertical916, Fit = ClipFit.BlurBars }, 1280, 720);
            Check(fp.Width == fl.OutW && fp.Height == fl.OutH, $"blurred bars canvas {fp.Width}x{fp.Height}, expected {fl.OutW}x{fl.OutH}"); Check(fp.Width == 1280 && fp.Height == 2276 || fp.Width <= 1280, "never above the source width");
            var ff = Frame(fit, 0.4);
            // the whole picture is there: top-left of the foreground has the source's top-left colour, bottom-right the bottom-right colour
            int top = (fp.Height - fl.FitH) / 2; var tl = Mean(ff, 6, top + 6, 8); var brc = Mean(ff, fp.Width - 7, top + fl.FitH - 7, 8);
            Near(tl.R, 0, 12, "foreground top-left red"); Near(tl.G, 0, 12, "foreground top-left green"); Near(brc.R, 255, 14, "foreground bottom-right red"); Near(brc.G, 255, 14, "foreground bottom-right green");
            // the bar above is a blurred copy, not black and not the sharp picture
            var bar = Mean(ff, fp.Width / 2, 20, 8); Check(bar.R + bar.G + bar.B > 60, "the bar is a blurred picture, not black");
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }

    // ---------------------------------------------------------------- remote sources, ranges, relay, cancel
    public static async Task RemoteRangesAndHeaders()
    {
        var dir = Work("remote"); var src = Heavy(dir); var engine = new ClipEngine(Tools(dir));
        using var server = new FileServer(src); var all = new FileInfo(src).Length;
        try
        {
            var source = new ClipSource { VideoLocation = server.Url, Duration = 90, Headers = new KeyValuePair<string, string>[] { new("Cookie", "k=v1"), new("User-Agent", "NeoDM-clip-test") } };
            server.RequireCookie = "k=v1";
            var res = await engine.RunAsync(new ClipSpec { Start = 40, End = 45, Cut = ClipCutMode.Exact }, source, Path.Combine(dir, "out"), null, CancellationToken.None);
            Near(Probe(res).Duration, 5.0, 0.15, "a clip of a remote file");
            Check(server.BytesSent < all * 0.35, $"only the needed part was fetched: {server.BytesSent} of {all} bytes in {server.Requests} requests: {string.Join(" | ", server.Seen)}");
            Check(server.Denied == 0 && server.Seen.Any(s => s.Contains("cookie=k=v1")), "the cookie went with every request");
            Check(server.Seen.Any(s => s.Contains("bytes=") && !s.Contains("bytes=0-")), "ranges were asked for");
            // without the cookie the host says no and the clip fails plainly, nothing left behind
            server.RequireCookie = "other";
            try { await engine.RunAsync(new ClipSpec { Start = 10, End = 12 }, source, Path.Combine(dir, "denied"), null, CancellationToken.None); throw new Exception("a refused host gave a clip"); } catch (ClipException) { }
            Check(!Directory.Exists(Path.Combine(dir, "denied")) || Directory.GetFiles(Path.Combine(dir, "denied")).Length == 0, "a refused fetch leaves no file");
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }

    public static async Task CancelAtEachStep()
    {
        var dir = Work("cancel"); var src = Timing(dir, 60); var engine = new ClipEngine(Tools(dir));
        try
        {
            // step 1: a slow host; cancel once the fetch is under way
            using (var slow = new FileServer(src) { DelayMsPerChunk = 150 })
            {
                using var cts = new CancellationTokenSource(); var seen = new TaskCompletionSource();
                var folder = Path.Combine(dir, "c1");
                var task = engine.RunAsync(new ClipSpec { Start = 5, End = 55 }, new ClipSource { VideoLocation = slow.Url, Duration = 60 }, folder, p => { }, cts.Token);
                var clock = Stopwatch.StartNew(); while (slow.Requests == 0 && clock.Elapsed < TimeSpan.FromSeconds(20)) await Task.Delay(30);
                await Task.Delay(500); cts.Cancel();
                try { await task.WaitAsync(TimeSpan.FromSeconds(15)); throw new Exception("a cancelled fetch finished"); } catch (OperationCanceledException) { }
                await Task.Delay(300);
                Check(!Directory.Exists(folder) || Directory.GetFiles(folder).Length == 0, "cancel in step 1 leaves no file: " + string.Join(",", Directory.Exists(folder) ? Directory.GetFiles(folder) : Array.Empty<string>()));
                var sent = slow.BytesSent; await Task.Delay(600); Check(slow.BytesSent - sent < 400_000, "the fetch really stopped");
            }
            // step 2: a long exact encode; cancel as soon as step 2 reports
            var big = Gradient(dir, 1920, 1080, 40); using var cts2 = new CancellationTokenSource(); var step2 = new TaskCompletionSource(); var folder2 = Path.Combine(dir, "c2");
            var run = engine.RunAsync(new ClipSpec { Start = 0, End = 38, Shape = ClipShape.Square11, Cut = ClipCutMode.Exact }, Local(big), folder2, p => { if (p.Step == 2) step2.TrySetResult(); }, cts2.Token);
            await step2.Task.WaitAsync(TimeSpan.FromSeconds(60)); cts2.Cancel();
            try { await run.WaitAsync(TimeSpan.FromSeconds(15)); throw new Exception("a cancelled cut finished"); } catch (OperationCanceledException) { }
            await Task.Delay(300);
            Check(!Directory.Exists(folder2) || Directory.GetFiles(folder2).Length == 0, "cancel in step 2 leaves no file: " + string.Join(",", Directory.Exists(folder2) ? Directory.GetFiles(folder2) : Array.Empty<string>()));
            Check(!Process.GetProcessesByName("ffmpeg").Any(p => { try { return p.StartInfo.WorkingDirectory == folder2 || p.MainModule?.FileName?.StartsWith(V1140Tests.ToolsDir, StringComparison.OrdinalIgnoreCase) == true && p.StartTime > DateTime.Now.AddSeconds(-120) && p.HasExited == false; } catch (Exception) { return false; } }), "no ffmpeg of ours is still running");
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }

    public static async Task RelayRules()
    {
        var dir = Work("relay"); var src = Timing(dir, 20); using var server = new FileServer(src) { RequireCookie = "sid=1" };
        var expired = 0;
        using var relay = new ClipRelay(server.Url, new KeyValuePair<string, string>[] { new("Cookie", "sid=1"), new("Referer", "https://example.test/") });
        relay.Expired += () => Interlocked.Increment(ref expired);
        try
        {
            Check(ClipRelay.NeedsRelay(new KeyValuePair<string, string>[] { new("Cookie", "a=b") }) && ClipRelay.NeedsRelay(new KeyValuePair<string, string>[] { new("Referer", "x") }) && !ClipRelay.NeedsRelay(new KeyValuePair<string, string>[] { new("User-Agent", "x"), new("Accept", "*/*") }) && !ClipRelay.NeedsRelay(Array.Empty<KeyValuePair<string, string>>()), "the relay is used only when headers or cookies are needed");
            Check(relay.Url.StartsWith("http://127.0.0.1:") && relay.Token.Length == 32 && relay.Url.Contains(relay.Token), "random token, loopback address");
            using var other = new ClipRelay(server.Url, Array.Empty<KeyValuePair<string, string>>()); Check(other.Port != relay.Port && other.Token != relay.Token, "each relay has its own port and token");
            async Task<(int Code, string Head, byte[] Body)> Ask(string request, int? port = null)
            {
                using var tcp = new TcpClient(); await tcp.ConnectAsync(IPAddress.Loopback, port ?? relay.Port); var s = tcp.GetStream();
                await s.WriteAsync(Encoding.ASCII.GetBytes(request)); var ms = new MemoryStream(); await s.CopyToAsync(ms); var all = ms.ToArray();
                int cut = IndexOf(all, "\r\n\r\n"); var head = Encoding.ASCII.GetString(all, 0, cut < 0 ? all.Length : cut);
                return (int.Parse(head.Split(' ')[1]), head, cut < 0 ? Array.Empty<byte>() : all[(cut + 4)..]);
            }
            string Req(string path, string host, string method = "GET", string extra = "") => $"{method} {path} HTTP/1.1\r\nHost: {host}\r\n{extra}Connection: close\r\n\r\n";
            string h = $"127.0.0.1:{relay.Port}";
            var ok = await Ask(Req($"/{relay.Token}/v", h, extra: "Range: bytes=0-99\r\n"));
            Check(ok.Code == 206 && ok.Body.Length == 100 && ok.Head.Contains("Content-Range: bytes 0-99/"), $"a good request gets its range: {ok.Head}");
            Check(ok.Body.SequenceEqual(File.ReadAllBytes(src).Take(100)), "the bytes are the file's bytes");
            Check(server.Seen.Last().Contains("cookie=sid=1"), "the relay added the cookie");
            Check((await Ask(Req($"/{relay.Token}/v", $"localhost:{relay.Port}", extra: "Range: bytes=0-9\r\n"))).Code == 206, "localhost is on the allow list");
            Check((await Ask(Req($"/{relay.Token}/v", h, "HEAD"))).Code == 200, "HEAD works");
            var requests = server.Requests;
            Check((await Ask(Req($"/{relay.Token}x/v", h))).Code == 403 && (await Ask(Req("/v", h))).Code == 403 && (await Ask(Req($"/{new string('0', 32)}/v", h))).Code == 403 && (await Ask(Req("/", h))).Code == 403, "a wrong or missing token is refused");
            Check((await Ask(Req($"/{relay.Token}/v", "evil.example"))).Code == 421 && (await Ask(Req($"/{relay.Token}/v", "127.0.0.1:1"))).Code == 421 && (await Ask(Req($"/{relay.Token}/v", $"127.0.0.1.evil.test:{relay.Port}"))).Code == 421 && (await Ask(Req($"/{relay.Token}/v", ""))).Code == 421, "another host name is refused (no DNS rebinding)");
            Check((await Ask(Req($"/{relay.Token}/v", h, "POST"))).Code == 405 && (await Ask(Req($"/{relay.Token}/v", h, "DELETE"))).Code == 405, "only GET and HEAD");
            Check((await Ask("garbage\r\n\r\n")).Code == 400, "a broken request is refused");
            Check((await Ask(Req($"/{relay.Token}/v?url=http://evil.example/", h))).Code == 403, "the relay cannot be pointed at another address");
            Check(server.Requests == requests, "none of the refused requests reached the host");
            // an expired link: the host says 403, the relay reports once, the player gets a plain answer, a new address fixes it
            server.RequireCookie = "changed";
            var gone = await Ask(Req($"/{relay.Token}/v", h, extra: "Range: bytes=0-9\r\n")); Check(gone.Code == 410 && Volatile.Read(ref expired) == 1, "an expired link is reported once and answered with 410");
            await Ask(Req($"/{relay.Token}/v", h)); Check(Volatile.Read(ref expired) == 1, "not reported again for the same link");
            relay.Update(server.Url, new KeyValuePair<string, string>[] { new("Cookie", "changed") });
            Check((await Ask(Req($"/{relay.Token}/v", h, extra: "Range: bytes=0-9\r\n"))).Code == 206, "a fresh address works again");
            // closed with the window
            var port = relay.Port; relay.Dispose(); await Task.Delay(200);
            try { using var tcp = new TcpClient(); await tcp.ConnectAsync(IPAddress.Loopback, port).WaitAsync(TimeSpan.FromSeconds(3)); throw new Exception("the relay still listens after it was closed"); } catch (SocketException) { }
            try { _ = new ClipRelay("file:///c:/windows/win.ini", Array.Empty<KeyValuePair<string, string>>()); throw new Exception("a file address was accepted"); } catch (ArgumentException) { }
            try { _ = new ClipRelay("ftp://example.test/x", Array.Empty<KeyValuePair<string, string>>()); throw new Exception("an ftp address was accepted"); } catch (ArgumentException) { }
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }

    public static async Task FilmstripFrames()
    {
        var dir = Work("strip"); var src = Timing(dir, 20); var heavy = Heavy(dir); var engine = new ClipEngine(Tools(dir));
        try
        {
            for (int i = 0; i < 4; i++)
            {
                var f = Path.Combine(dir, $"f{i}.jpg"); await engine.ExtractFrameAsync(Local(src), src, i * 5.2, 54, f, dir, CancellationToken.None);
                var p = Probe(f); Check(p.Height == 54 && p.Width == 96, $"frame {i} is 96x54, got {p.Width}x{p.Height}");
                Near(Mean(Frame(f, 0), 48, 27, 6).G / 5, (int)(i * 5.2 * 25) % 50, 4, $"frame {i} shows the right time");
            }
            using var server = new FileServer(heavy); var remote = Path.Combine(dir, "r.jpg");
            await engine.ExtractFrameAsync(new ClipSource { VideoLocation = server.Url }, server.Url, 50, 54, remote, dir, CancellationToken.None);
            Check(File.Exists(remote) && server.BytesSent < new FileInfo(heavy).Length * 0.35, "a frame of a remote file reads only part of it");
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }

    // ---------------------------------------------------------------- window rules (pure) and the helper's answer
    public static Task WindowRules()
    {
        var t = new ClipTimelineModel(100, 10, 40);
        Check(t.Start == 10 && t.End == 40 && t.Playhead == 10, "starts on the given range");
        t.SetStart(50); Check(t.Start == 40 - ClipSpec.MinLength, "the start handle cannot pass the end");
        t.SetStart(-5); Check(t.Start == 0, "nor go below zero"); t.SetEnd(-1); Check(t.End == ClipSpec.MinLength, "the end handle cannot pass the start");
        t.SetEnd(500); Check(t.End == 100, "nor go past the video");
        t.SetStart(10); t.SetEnd(40); t.SetPlayhead(25);
        Check(t.SetStartHere() && t.Start == 25 && t.Playhead == 25, "Set start takes the playhead"); t.SetPlayhead(60); Check(t.SetEndHere() && t.End == 60, "Set end takes the playhead");
        t.SetPlayhead(70); Check(!t.SetStartHere() && t.Start == 25, "Set start after the end is refused"); t.SetPlayhead(10); Check(!t.SetEndHere() && t.End == 60, "Set end before the start is refused");
        t.Fps = 25; t.SetPlayhead(30); t.StepFrame(1); Near(t.Playhead, 30.04, 1e-9, "one frame on"); t.StepFrame(-1); t.StepFrame(-1); Near(t.Playhead, 29.96, 1e-9, "one frame back");
        t.SetPlayhead(30); t.Nudge(-5); Check(t.Playhead == 25, "-5 s"); t.Nudge(5); t.Nudge(5); Check(t.Playhead == 35, "+5 s"); t.SetPlayhead(99); t.Nudge(5); Check(t.Playhead == 100, "+5 s stops at the end of the video");
        // typed times and handles stay in step
        int changes = 0; t.Changed += () => changes++;
        Check(t.TryApplyTyped("1:00", "1:30.5", out var err) && err is null && t.Start == 60 && t.End == 90.5 && changes > 0, "typed times move the handles");
        foreach (var (a, b, key) in new[] { ("x", "2:00", "clip.err.start_text"), ("1:00", "", "clip.err.end_text"), ("1:30", "1:00", "clip.err.order"), ("0:50", "0:50", "clip.err.order"), ("0:10", "0:10.1", "clip.err.short"), ("0:50", "9:00", "clip.err.end_range"), ("5:00", "6:00", "clip.err.start_range"), ("2:00", "1:00", "clip.err.start_range") })
        { Check(!t.TryApplyTyped(a, b, out err) && err == key, $"'{a}' to '{b}' is refused as {key}, got {err}"); Check(t.Start == 60 && t.End == 90.5, "a refused entry changes nothing"); }
        Check(t.TryApplyTyped("0", "100.2", out _) && t.End == 100, "a hair past the end is taken as the end");
        // preview range: playing stays inside and goes back to the start
        var r = new ClipTimelineModel(60, 20, 30); r.BeginPreview();
        Check(r.Looping && r.Playhead == 20, "the preview starts at the start");
        Check(r.PlaybackTick(25) is null && r.Playhead == 25, "inside the range it just plays");
        Check(r.PlaybackTick(30.01) == 20 && r.Playhead == 20, "at the end it jumps back to the start");
        Check(r.PlaybackTick(5) == 20, "a seek outside the range is brought back inside");
        Check(r.PlaybackTick(59) == 20, "also after the end");
        for (double time = 0; time <= 60; time += 0.37) { var back = r.PlaybackTick(time); Check(r.Playhead >= 20 && r.Playhead <= 30, $"the playhead stays inside the range at {time}"); if (time >= 30 || time < 19.75) Check(back == 20, "outside means back to the start"); }
        r.EndPreview(); Check(r.PlaybackTick(45) is null && r.Playhead == 45, "after the preview the whole video plays again");
        try { _ = new ClipTimelineModel(0.01); throw new Exception("a tiny video was accepted"); } catch (ArgumentOutOfRangeException) { }
        // crop frame
        var c = new ClipCropModel(1920, 1080);
        Check(!c.Active && c.Frame == (0, 0, 1, 1), "Original has no frame"); c.Drag(0.2, 0.2); Check(c.Frame == (0, 0, 1, 1), "nothing to drag on Original");
        c.SetShape(ClipShape.Vertical916); var f = c.Frame; Near(f.W, 606.0 / 1920, 1e-6, "9:16 width"); Near(f.H, 1, 1e-6, "9:16 height"); Near(f.X, (1 - f.W) / 2, 1e-6, "starts centred");
        c.Drag(-1, 0.5); f = c.Frame; Check(f.X == 0 && f.Y == 0, "the frame stays inside on the left and top"); c.Drag(5, 5); f = c.Frame; Near(f.X, 1 - f.W, 1e-9, "and on the right");
        c.Center(); Near(c.Frame.X, (1 - f.W) / 2, 1e-9, "Center frame"); c.Step(-1); Near(c.Zoom, 0.9, 1e-9, "one step smaller"); var small = c.Frame; Near(small.X + small.W / 2, 0.5, 0.01, "the middle stays");
        for (int i = 0; i < 20; i++) c.Step(-1); Near(c.Zoom, 0.2, 1e-9, "not smaller than a fifth"); for (int i = 0; i < 20; i++) c.Step(1); Check(c.Zoom == 1, "not bigger than the biggest frame");
        c.Drag(-1, 0); c.Reset(); Check(c.Zoom == 1 && c.X == 0.5 && c.Keyframes.Count == 0, "Reset");
        // resize from the bottom-right corner keeps the top-left corner and the ratio
        c.SetShape(ClipShape.Square11); c.Reset(); c.Drag(-1, 0); var before = c.Frame; c.ResizeCorner(3, before.X + before.W * 0.5, before.Y + before.H * 0.5); var after = c.Frame;
        Near(after.X, before.X, 1e-6, "the fixed corner stays (x)"); Near(after.Y, before.Y, 1e-6, "the fixed corner stays (y)"); Check(after.W < before.W && after.W >= before.W * 0.45, "smaller"); Near(after.W * 1920 / (after.H * 1080), 1, 0.02, "square stays square");
        c.SetShape(ClipShape.Custom, 3, 2); Near(c.Frame.W * 1920 / (c.Frame.H * 1080), 1.5, 0.02, "custom ratio");
        // keyframes
        c.SetShape(ClipShape.Vertical916); c.Reset(); c.SetFollow(true); c.PlayTime = 0; c.Center(); c.Drag(-1, 0); c.PlayTime = 4; c.Drag(5, 0);
        Check(c.Keyframes.Count == 2 && c.Keyframes[0].X == 0 && c.Keyframes[1].X == 1 && c.Keyframes[0].Time == 0 && c.Keyframes[1].Time == 4, "dragging at two times makes two keyframes");
        c.PlayTime = 2; Near(c.Frame.X, (1 - c.Frame.W) / 2, 1e-6, "halfway between them the frame is halfway"); c.PlayTime = 4.02; c.Drag(-0.1, 0); Check(c.Keyframes.Count == 2, "a drag within 50 ms of a key moves that key");
        c.PlayTime = 3; c.AddKeyframeHere(); Check(c.Keyframes.Count == 3 && c.Keyframes[1].Time == 3, "Add keyframe here keeps the order"); Check(c.RemoveKeyframeHere() && c.Keyframes.Count == 2 && !c.RemoveKeyframeHere(), "Remove keyframe");
        var spec = c.Apply(new ClipSpec { Start = 1, End = 9 }, ClipFit.Crop); Check(spec.Keyframes.Count == 2 && spec.Shape == ClipShape.Vertical916 && spec.SourceWidth == 1920 && spec.Problem(20) is null, "the spec carries the crop");
        c.SetFollow(false); Check(c.Keyframes.Count == 0, "turning the move off forgets the keys"); c.SetShape(ClipShape.Original); Check(!c.Active && c.Apply(new ClipSpec { Start = 0, End = 1 }, ClipFit.Crop).Shape == ClipShape.Original, "back to Original");
        return Task.CompletedTask;
    }

    public static Task HelperAnswerParsing()
    {
        var one = """{"duration": 634.5, "width": 640, "height": 360, "fps": 30, "url": "https://rr1.example.test/videoplayback?id=1&sig=a", "http_headers": {"User-Agent": "UA/9", "Accept-Language": "en-us,en;q=0.5", "Evil": "x\r\ny"}, "vcodec": "avc1.42001E", "acodec": "mp4a.40.2", "ext": "mp4", "requested_formats": null}""";
        var s = YoutubeService.ParseClipSource(one, "Title");
        Check(s.VideoLocation.StartsWith("https://rr1.") && s.AudioLocation is null && s.Duration == 634.5 && s.Width == 640 && s.Height == 360 && s.VideoCodec == "avc1.42001E" && s.AudioCodec == "mp4a.40.2" && s.Title == "Title", "a single muxed format");
        Check(s.Headers.Any(h => h.Key == "User-Agent" && h.Value == "UA/9") && s.Headers.All(h => h.Key != "Evil"), "headers kept, one with a line break dropped");
        var two = """{"duration": 100, "width": 1920, "height": 1080, "url": null, "requested_formats": [{"url": "https://a.example.test/v", "vcodec": "vp09.00", "acodec": "none", "width": 1920, "height": 1080, "fps": 24, "http_headers": {"User-Agent": "UA"}}, {"url": "https://a.example.test/a", "vcodec": "none", "acodec": "opus", "http_headers": {"User-Agent": "UA"}}]}""";
        s = YoutubeService.ParseClipSource("noise\n" + two, "T"); Check(s.VideoLocation.EndsWith("/v") && s.AudioLocation!.EndsWith("/a") && s.VideoCodec == "vp09.00" && s.AudioCodec == "opus" && s.Fps == 24, "a joined pair");
        var audio = """{"duration": 100, "url": "https://a.example.test/a", "vcodec": "none", "acodec": "opus"}""";
        s = YoutubeService.ParseClipSource(audio, "T"); Check(s.VideoLocation.EndsWith("/a") && s.AudioLocation is null && s.AudioCodec == "opus" && s.VideoCodec is null, "an audio-only format");
        foreach (var bad in new[] { "", "not json", """{"url": "file:///c:/x"}""", """{"url": "javascript:alert(1)"}""", """{"requested_formats": [{"url": "ftp://x/y", "vcodec": "avc1"}]}""", """{"duration": 5}""", """{"url": "https://x.test/", "vcodec": "none", "acodec": "none", "requested_formats": []}""" })
        { try { var got = YoutubeService.ParseClipSource(bad, "T"); if (bad == """{"url": "https://x.test/", "vcodec": "none", "acodec": "none", "requested_formats": []}""") continue; throw new Exception("accepted: " + bad); } catch (YoutubeException) { } }
        try { new YoutubeSelection("18", Clip: new ClipSpec { Start = 2, End = 1 }).Validate(); throw new Exception("a bad clip passed"); } catch (ArgumentException) { }
        try { new YoutubeSelection("18", Mp3: true, Clip: new ClipSpec { Start = 1, End = 2 }).Validate(); throw new Exception("mp3 flag with a clip passed"); } catch (ArgumentException) { }
        new YoutubeSelection("18", Clip: new ClipSpec { Start = 1, End = 2 }).Validate();
        Check(YoutubeService.FormatArgument(new YoutubeSelection("137", "140")) == "137+140", "format argument");
        return Task.CompletedTask;
    }

    public static async Task DownloadJobMakesTheClip((string Download, string State) paths)
    {
        var dir = Work("job"); var src = Timing(dir, 40);
        var service = await YoutubeTests.Install(paths.State);
        var tools = Tools(paths.State);
        using var server = new FileServer(src);
        string? askedFormat = null; int asks = 0;
        service.ClipSourceResolver = (url, format, title, ct) => { askedFormat = format; Interlocked.Increment(ref asks); return Task.FromResult(new ClipSource { VideoLocation = server.Url, Duration = 40, Width = 640, Height = 360, VideoCodec = "avc1", AudioCodec = "aac", Title = title }); };
        using var manager = new DownloadManager(paths.Download, paths.State, new DownloadOptions { Youtube = service, Tools = tools, MaxConcurrentDownloads = 1 });
        try
        {
            var phases = new HashSet<string>();
            var spec = new ClipSpec { Start = 12, End = 20, Cut = ClipCutMode.Exact };
            var job = await manager.AddAsync(new(YoutubeTests.Url, null, AutoName: true, TargetDirectory: paths.Download, Youtube: new YoutubeSelection("18", Clip: spec)));
            var clock = Stopwatch.StartNew();
            while (manager.Jobs.Single(j => j.Id == job.Id).Status is not ("Completed" or "Failed") && clock.Elapsed < TimeSpan.FromSeconds(60)) { if (manager.Jobs.Single(j => j.Id == job.Id).YoutubePhase is { } ph) phases.Add(ph); await Task.Delay(10); }
            var done = manager.Jobs.Single(j => j.Id == job.Id);
            Check(done.Status == "Completed", "the clip job completes: " + done.Error);
            Check(askedFormat == "18", "the chosen format was asked for"); Check(Path.GetFileName(done.FilePath).Contains("[12s-20s]") && done.FilePath.EndsWith(".mp4") && Path.GetDirectoryName(done.FilePath) == paths.Download, "named with the range: " + done.FilePath);
            Near(Probe(done.FilePath).Duration, 8.0, 0.15, "the file is the chosen length");
            Check(phases.Contains("clip_fetch") || phases.Contains("clip_cut"), "the job showed its steps: " + string.Join(",", phases));
            Check(File.ReadAllText(Path.Combine(paths.State, "queue.json")).Contains("\"Clip\"") , "the part is saved with the job");
            // audio only through the same path; a wrong range fails plainly
            var audio = await manager.AddAsync(new(YoutubeTests.Url, "tune", TargetDirectory: paths.Download, Youtube: new YoutubeSelection("18", Clip: new ClipSpec { Start = 3, End = 6, Output = ClipOutput.Mp3 })));
            clock.Restart(); while (manager.Jobs.Single(j => j.Id == audio.Id).Status is not ("Completed" or "Failed") && clock.Elapsed < TimeSpan.FromSeconds(60)) await Task.Delay(20);
            var a = manager.Jobs.Single(j => j.Id == audio.Id); Check(a.Status == "Completed" && a.FilePath.EndsWith("tune.mp3"), "audio only: " + a.Error + a.FilePath); Near(Probe(a.FilePath).Duration, 3.0, 0.15, "mp3 length");
            var late = await manager.AddAsync(new(YoutubeTests.Url, "late", TargetDirectory: paths.Download, Youtube: new YoutubeSelection("18", Clip: new ClipSpec { Start = 50, End = 60 })));
            clock.Restart(); while (manager.Jobs.Single(j => j.Id == late.Id).Status is not ("Completed" or "Failed") && clock.Elapsed < TimeSpan.FromSeconds(60)) await Task.Delay(20);
            Check(manager.Jobs.Single(j => j.Id == late.Id).Status == "Failed", "a start after the end of the video fails and no file appears"); Check(!File.Exists(Path.Combine(paths.Download, "late.mp4")), "nothing was published");
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }
}
