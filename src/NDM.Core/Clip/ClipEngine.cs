// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace NDM.Core;

/// <summary>What a probe of a media address or file found.</summary>
public sealed record ClipProbe(double StartTime, double Duration, int Width, int Height, double Fps, string? VideoCodec, string? AudioCodec, bool HasVideo, bool HasAudio);

/// <summary>Step and share (0 to 1) of that step. Step 1 is "Fetching the part", step 2 is "Cutting".</summary>
public sealed record ClipProgress(int Step, double Fraction);

/// <summary>Runs the bundled ffmpeg and ffprobe for a clip: probe, fetch the part, cut it. Cancelling stops the process at once and removes what it wrote.</summary>
public sealed class ClipEngine
{
    private readonly ToolManager muxer;
    public ClipEngine(ToolManager muxer) { this.muxer = muxer; }

    /// <summary>Test seam: the arguments of every ffmpeg and ffprobe run, in order (no secrets are logged: headers are replaced).</summary>
    public Action<string>? Log { get; set; }

    public static string Redact(IEnumerable<string> args)
    {
        var list = args.ToList(); var sb = new StringBuilder();
        for (int i = 0; i < list.Count; i++) { var v = list[i]; if (i > 0 && list[i - 1] is "-headers" or "-user_agent" or "-http_proxy") v = "<hidden>"; else if (v.StartsWith("http", StringComparison.OrdinalIgnoreCase)) v = new Uri(v).GetLeftPart(UriPartial.Path); sb.Append(v).Append(' '); }
        return sb.ToString().TrimEnd();
    }

    private static ProcessStartInfo Start(string exe, IEnumerable<string> args, string work)
    {
        var info = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8, WorkingDirectory = work };
        foreach (var a in args) info.ArgumentList.Add(a);
        ToolManager.RestrictSearchPath(info);
        info.Environment["TEMP"] = info.Environment["TMP"] = info.Environment["TMPDIR"] = work;
        return info;
    }

    /// <summary>Runs one ffmpeg process. <paramref name="seconds"/> is the length of the output, used to turn <c>out_time</c> into a share.</summary>
    private async Task RunFfmpegAsync(List<string> args, string work, double seconds, int step, Action<ClipProgress>? progress, string output, CancellationToken cancellation)
    {
        using var tool = muxer.OpenVerified(requirePinned: true);
        Log?.Invoke("ffmpeg " + Redact(args));
        using var process = new Process { StartInfo = Start(tool.Path, args, work) };
        if (!process.Start()) throw new ClipException("start");
        try { process.StandardInput.Close(); } catch (IOException) { }
        var errors = new StringBuilder();
        var errTask = Task.Run(async () => { var buf = new char[2048]; int n; while ((n = await process.StandardError.ReadAsync(buf.AsMemory()).ConfigureAwait(false)) > 0) { errors.Append(buf, 0, n); if (errors.Length > 6000) errors.Remove(0, errors.Length - 6000); } });
        using var reg = cancellation.Register(() => { try { process.Kill(true); } catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { } });
        double last = -1;
        var outTask = Task.Run(async () =>
        {
            string? line;
            while ((line = await process.StandardOutput.ReadLineAsync().ConfigureAwait(false)) is not null)
            {
                if (line.StartsWith("out_time_us=", StringComparison.Ordinal) && long.TryParse(line.AsSpan(12), NumberStyles.Integer, CultureInfo.InvariantCulture, out var us) && us >= 0 && seconds > 0)
                { var f = Math.Min(1, us / 1e6 / seconds); if (f - last >= 0.005) { last = f; progress?.Invoke(new(step, f)); } }
            }
        });
        try { await process.WaitForExitAsync().ConfigureAwait(false); await Task.WhenAll(outTask, errTask).WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false); }
        catch (TimeoutException) { }
        if (cancellation.IsCancellationRequested) { TryDelete(output); throw new OperationCanceledException(cancellation); }
        if (process.ExitCode != 0 || !File.Exists(output) || new FileInfo(output).Length == 0) { TryDelete(output); throw new ClipException("ffmpeg", Tail(errors.ToString())); }
        progress?.Invoke(new(step, 1));
    }
    private static string Tail(string text) { var t = new string(text.Where(c => c == '\n' || !char.IsControl(c)).ToArray()).Trim(); return t.Length > 400 ? t[^400..] : t; }
    private static void TryDelete(string path) { try { if (File.Exists(path)) File.Delete(path); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }

    /// <summary>Reads size, length, codecs and the first time of a file or address with the bundled ffprobe.</summary>
    public async Task<ClipProbe> ProbeAsync(ClipSource source, string location, string work, CancellationToken cancellation)
    {
        using var tool = muxer.OpenVerified(requirePinned: true);
        var probe = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(tool.Path))!, "ffprobe.exe");
        if (!File.Exists(probe)) throw new ClipException("probe_missing");
        var args = new List<string> { "-v", "error", "-print_format", "json", "-show_entries", "format=start_time,duration:stream=codec_type,codec_name,width,height,avg_frame_rate,start_time" };
        args.AddRange(ClipPlanner.ReaderOptions(source, location, false));
        args.AddRange(new[] { "-i", location });
        Log?.Invoke("ffprobe " + Redact(args));
        using var process = new Process { StartInfo = Start(probe, args, work) };
        if (!process.Start()) throw new ClipException("start");
        try { process.StandardInput.Close(); } catch (IOException) { }
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation); limit.CancelAfter(TimeSpan.FromSeconds(60));
        using var reg = limit.Token.Register(() => { try { process.Kill(true); } catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { } });
        var text = process.StandardOutput.ReadToEndAsync(); var err = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync().ConfigureAwait(false);
        cancellation.ThrowIfCancellationRequested();
        if (process.ExitCode != 0) throw new ClipException("probe", Tail(await err.ConfigureAwait(false)));
        return ParseProbe(await text.ConfigureAwait(false));
    }

    public static ClipProbe ParseProbe(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json); var root = doc.RootElement;
            double Num(JsonElement e, string name) => e.TryGetProperty(name, out var v) && (v.ValueKind == JsonValueKind.Number ? v.TryGetDouble(out var d) : double.TryParse(v.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out d)) && double.IsFinite(d) ? d : 0;
            double start = 0, duration = 0;
            if (root.TryGetProperty("format", out var f)) { start = Num(f, "start_time"); duration = Num(f, "duration"); }
            int w = 0, h = 0; double fps = 0; string? vc = null, ac = null; bool hv = false, ha = false;
            if (root.TryGetProperty("streams", out var streams))
                foreach (var s in streams.EnumerateArray())
                {
                    var type = s.TryGetProperty("codec_type", out var t) ? t.GetString() : null; var name = s.TryGetProperty("codec_name", out var c) ? c.GetString() : null;
                    if (type == "video" && !hv) { hv = true; vc = name; w = (int)Num(s, "width"); h = (int)Num(s, "height"); if (s.TryGetProperty("avg_frame_rate", out var r) && r.GetString() is { } fr && fr.Split('/') is [var a, var b] && double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out var na) && double.TryParse(b, NumberStyles.Float, CultureInfo.InvariantCulture, out var nb) && nb > 0) fps = na / nb; }
                    else if (type == "audio" && !ha) { ha = true; ac = name; }
                }
            return new(start, duration, w, h, fps, vc, ac, hv, ha);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException) { throw new ClipException("probe", "unreadable answer"); }
    }

    /// <summary>The whole job: fetch the stretch (step 1), cut it (step 2), return the finished file inside <paramref name="folder"/>. The part file is removed.</summary>
    public async Task<string> RunAsync(ClipSpec spec, ClipSource source, string folder, Action<ClipProgress>? progress, CancellationToken cancellation, string? title = null, string? captionFile = null)
    {
        spec.Validate(source.Duration > 0 ? source.Duration : null);
        Directory.CreateDirectory(folder);
        int srcW = spec.SourceWidth > 0 ? spec.SourceWidth : source.Width, srcH = spec.SourceHeight > 0 ? spec.SourceHeight : source.Height;
        if (spec.IsPicture && (srcW <= 0 || srcH <= 0))
        {
            var found = await ProbeAsync(source, source.VideoLocation, folder, cancellation).ConfigureAwait(false);
            if (!found.HasVideo) throw new ClipException("no_picture");
            srcW = found.Width; srcH = found.Height; source = Copy(source, found);
        }
        else if (!spec.IsPicture && source.AudioCodec is null) { var found = await ProbeAsync(source, source.AudioLocation ?? source.VideoLocation, folder, cancellation).ConfigureAwait(false); if (!found.HasAudio) throw new ClipException("no_sound"); source = Copy(source, found); }
        var plan = ClipPlanner.Plan(spec, source, srcW, srcH);
        var part = Path.Combine(folder, "part.mkv"); var output = Path.Combine(folder, "clip." + plan.Extension);
        TryDelete(part); TryDelete(output);
        try
        {
            await RunFfmpegAsync(ClipPlanner.FetchArguments(spec, source, part), folder, spec.Length, 1, progress, part, cancellation).ConfigureAwait(false);
            var inner = await ProbeAsync(source, part, folder, cancellation).ConfigureAwait(false);
            double offset = Math.Max(0, spec.Start - inner.StartTime);
            var captions = PrepareCaptions(spec, plan, captionFile, folder);
            await RunFfmpegAsync(ClipPlanner.CutArguments(spec, source, plan, part, offset, output, title ?? (string.IsNullOrWhiteSpace(source.Title) ? null : source.Title), captions), folder, spec.Length, 2, progress, output, cancellation).ConfigureAwait(false);
            return output;
        }
        finally { TryDelete(part); }
    }

    /// <summary>Writes the files the subtitles need next to the part: the ASS script for burned words, the SubRip file (times from the clip start) for a kept track. Null when there is nothing to draw or keep.</summary>
    public static ClipCaptionFiles? PrepareCaptions(ClipSpec spec, ClipPlan plan, string? captionFile, string folder)
    {
        if (spec.Subtitles is not { IsOn: true } subs || !spec.IsPicture || captionFile is null || !File.Exists(captionFile) || new FileInfo(captionFile).Length > SubtitleRules.MaxSeparateBytes * 4) return null;
        var cues = CaptionCue.Window(CaptionCue.Parse(SubtitleRules.DecodeText(File.ReadAllBytes(captionFile))), spec.Start, spec.End);
        if (cues.Count == 0) return null;
        if (subs.Mode == ClipSubtitleMode.Soft)
        {
            var srt = Path.Combine(folder, "captions.srt"); File.WriteAllText(srt, CaptionCue.ToSrt(cues), new UTF8Encoding(false));
            return new(null, srt, null);
        }
        var l = plan.Layout!; var ass = Path.Combine(folder, "captions.ass");
        File.WriteAllText(ass, CaptionAss.Build(cues, subs.Style, subs.X, subs.Y, l.OutW, l.OutH), new UTF8Encoding(false));
        return new(ass, null, CaptionFonts.Folder);
    }

    /// <summary>The captions for the window: a see-through picture of the finished frame's size (scaled to <paramref name="previewHeight"/> lines) with only the words on it, drawn by the same renderer and the same script as the export.
    /// The window lays it over the picture; the picture under it is the video itself. Returns the size of the finished frame (the crop) in pixels.</summary>
    public async Task<(int Width, int Height)> RenderCaptionOverlayAsync(ClipSpec spec, ClipSource source, int srcW, int srcH, string sampleText, int previewHeight, string outputPng, string work, CancellationToken cancellation)
    {
        Directory.CreateDirectory(work);
        var one = new ClipSpec { Start = 0, End = 10, Cut = ClipCutMode.Exact, Shape = spec.Shape, CustomW = spec.CustomW, CustomH = spec.CustomH, Fit = spec.Fit, Zoom = spec.Zoom, CropX = spec.CropX, CropY = spec.CropY, SourceWidth = srcW, SourceHeight = srcH, Subtitles = spec.Subtitles };
        var plan = ClipPlanner.Plan(one, source, srcW, srcH); var l = plan.Layout!;
        int ph = ClipGeometry.Even(Math.Clamp(previewHeight, 40, l.OutH)), pw = ClipGeometry.Even((double)l.OutW * ph / l.OutH);
        var subs = spec.Subtitles; var id = Guid.NewGuid().ToString("N")[..8]; var ass = Path.Combine(work, "overlay-" + id + ".ass");
        File.WriteAllText(ass, CaptionAss.Build(new[] { new CaptionCue(0, 10, sampleText) }, subs?.Style ?? new CaptionStyle(), subs?.X ?? 0.5, subs?.Y ?? 0.5, l.OutW, l.OutH), new UTF8Encoding(false));
        var rawBlack = Path.Combine(work, "overlay-" + id + "-b.raw"); var rawWhite = Path.Combine(work, "overlay-" + id + "-w.raw");
        try
        {
            // the same words are drawn on a black and on a white picture; from the two the see-through picture is worked out exactly (no darkened edges, soft boxes and shadows stay soft)
            var filter = CaptionAss.Filter(ass, CaptionFonts.Folder);
            var a = new List<string> { "-hide_banner", "-nostdin", "-loglevel", "error", "-y", "-f", "lavfi", "-i", $"color=c=black:s={pw}x{ph}:r=1", "-f", "lavfi", "-i", $"color=c=white:s={pw}x{ph}:r=1",
                "-filter_complex", $"[0:v]{filter},format=rgb24[b];[1:v]{filter},format=rgb24[w]", "-map", "[b]", "-frames:v", "1", "-f", "rawvideo", rawBlack, "-map", "[w]", "-frames:v", "1", "-f", "rawvideo", rawWhite };
            await RunFfmpegAsync(a, work, 0, 0, null, rawBlack, cancellation).ConfigureAwait(false);
            if (!File.Exists(rawWhite)) throw new ClipException("ffmpeg", "no second picture");
            File.WriteAllBytes(outputPng, CaptionOverlay.ToPng(File.ReadAllBytes(rawBlack), File.ReadAllBytes(rawWhite), pw, ph));
        }
        finally { TryDelete(ass); TryDelete(rawBlack); TryDelete(rawWhite); }
        return (l.OutW, l.OutH);
    }

    private static ClipSource Copy(ClipSource s, ClipProbe p) => new()
    {
        VideoLocation = s.VideoLocation, AudioLocation = s.AudioLocation, Headers = s.Headers, Title = s.Title,
        Duration = s.Duration > 0 ? s.Duration : p.Duration, Width = s.Width > 0 ? s.Width : p.Width, Height = s.Height > 0 ? s.Height : p.Height, Fps = s.Fps > 0 ? s.Fps : p.Fps,
        VideoCodec = s.VideoCodec ?? p.VideoCodec, AudioCodec = s.AudioCodec ?? p.AudioCodec
    };

    /// <summary>One picture (JPEG) at a time of a file or address, used for the filmstrip and the still frames. Scaled to <paramref name="height"/> pixels high.</summary>
    public async Task ExtractFrameAsync(ClipSource source, string location, double time, int height, string outputJpeg, string work, CancellationToken cancellation)
    {
        var args = new List<string>(); args.AddRange(new[] { "-hide_banner", "-nostdin", "-loglevel", "error", "-y" });
        args.AddRange(ClipPlanner.ReaderOptions(source, location, false));
        args.AddRange(new[] { "-ss", time.ToString("0.###", CultureInfo.InvariantCulture), "-i", location, "-frames:v", "1", "-an", "-vf", $"scale=-2:{Math.Clamp(height, 16, 1080)}", "-q:v", "5", outputJpeg });
        await RunFfmpegAsync(args, work, 0, 0, null, outputJpeg, cancellation).ConfigureAwait(false);
    }

    /// <summary>2.1.0 (item 38): grey pictures of a part for auto-follow: <paramref name="fps"/> pictures a second from <paramref name="start"/> for <paramref name="length"/> seconds,
    /// scaled to <paramref name="width"/> x <paramref name="height"/>. The bundled ffmpeg writes them raw into the work folder; each is handed to <paramref name="frame"/> in order
    /// (index from 0) and the file is removed afterwards.</summary>
    public async Task SampleGrayFramesAsync(ClipSource source, string location, double start, double length, double fps, int width, int height, string work, Action<int, GrayFrame> frame, CancellationToken cancellation, Action<double>? reading = null)
    {
        Directory.CreateDirectory(work);
        var raw = Path.Combine(work, "follow-" + Guid.NewGuid().ToString("N")[..8] + ".gray");
        var args = new List<string>(); args.AddRange(new[] { "-hide_banner", "-nostdin", "-loglevel", "error", "-y" });
        args.AddRange(ClipPlanner.ReaderOptions(source, location, false));
        args.AddRange(new[] { "-ss", Math.Max(0, start).ToString("0.###", CultureInfo.InvariantCulture), "-i", location, "-t", Math.Max(0.1, length).ToString("0.###", CultureInfo.InvariantCulture), "-an", "-sn", "-dn",
            "-vf", $"fps={fps.ToString("0.###", CultureInfo.InvariantCulture)},scale={width}:{height}:flags=area,format=gray", "-progress", "pipe:1", "-nostats", "-f", "rawvideo", "-pix_fmt", "gray", raw });
        try
        {
            await RunFfmpegAsync(args, work, length, 0, reading is null ? null : p => reading(p.Fraction), raw, cancellation).ConfigureAwait(false);
            int size = width * height, index = 0;
            await using var stream = new FileStream(raw, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.SequentialScan);
            while (true)
            {
                cancellation.ThrowIfCancellationRequested();
                var buffer = new byte[size]; int read = 0;
                while (read < size) { int n = await stream.ReadAsync(buffer.AsMemory(read, size - read), cancellation).ConfigureAwait(false); if (n == 0) break; read += n; }
                if (read < size) break;
                frame(index++, new GrayFrame(width, height, buffer));
            }
        }
        finally { TryDelete(raw); }
    }
}
