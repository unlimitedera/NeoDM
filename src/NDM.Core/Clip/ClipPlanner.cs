// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Globalization;
using System.Text;

namespace NDM.Core;

/// <summary>Where the picture and the sound of a clip are read from. A local path or an http(s) address; Headers go to the server on every request.</summary>
public sealed class ClipSource
{
    /// <summary>The picture (and the sound too when <see cref="AudioLocation"/> is null).</summary>
    public string VideoLocation { get; init; } = "";
    public string? AudioLocation { get; init; }
    /// <summary>Request headers as name and value pairs (User-Agent, Referer, Cookie, ...). Names and values may hold no line breaks.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> Headers { get; init; } = Array.Empty<KeyValuePair<string, string>>();
    public double Duration { get; init; }
    public int Width { get; init; }
    public int Height { get; init; }
    public double Fps { get; init; }
    public string? VideoCodec { get; init; }
    public string? AudioCodec { get; init; }
    public string Title { get; init; } = "";
    /// <summary>The proxy chosen for YouTube downloads, when there is one. ffmpeg can use a plain HTTP proxy only.</summary>
    public ProxyOptions? Proxy { get; init; }
    public ClipSource WithProxy(ProxyOptions? proxy) => new()
    {
        VideoLocation = VideoLocation, AudioLocation = AudioLocation, Headers = Headers, Duration = Duration, Width = Width, Height = Height, Fps = Fps,
        VideoCodec = VideoCodec, AudioCodec = AudioCodec, Title = Title, Proxy = proxy is { IsEnabled: true } ? proxy : null
    };
    public bool IsRemote(string location) => location.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || location.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
}

public sealed class ClipException : Exception
{
    public string Code { get; }
    public string? Detail { get; }
    public ClipException(string code, string? detail = null) : base(code) { Code = code; Detail = detail; }
}

/// <summary>What the clip will really do, worked out before anything runs.</summary>
public sealed record ClipPlan(ClipCutMode Cut, string? ForcedBy, string Extension, ClipLayout? Layout, bool CopiesAudioOnly);

/// <summary>The files a clip with subtitles needs next to the part: the ASS script that draws them (burn), the SubRip file with times counted from the clip start (soft track), and the fonts folder.</summary>
public sealed record ClipCaptionFiles(string? AssPath, string? SrtPath, string? FontsFolder);

/// <summary>Builds the ffmpeg arguments. Pure: nothing here starts a process. Every value is its own argument (no shell).</summary>
public static class ClipPlanner
{
    private static readonly string[] Mp4Video = { "h264", "avc1", "hevc", "hvc1", "hev1", "h265", "av1", "av01", "vp9", "vp09", "mpeg4" };
    private static readonly string[] Mp4Audio = { "aac", "mp4a", "mp3", "opus", "ac3", "eac3", "flac", "alac" };
    private static bool Starts(string? codec, string[] list) => codec is null || codec.Length == 0 || codec == "none" || list.Any(p => codec.StartsWith(p, StringComparison.OrdinalIgnoreCase));
    private static bool IsAac(string? c) => c is not null && (c.StartsWith("aac", StringComparison.OrdinalIgnoreCase) || c.StartsWith("mp4a", StringComparison.OrdinalIgnoreCase));
    private static bool IsOgg(string? c) => c is null || c.Length == 0 || c.StartsWith("opus", StringComparison.OrdinalIgnoreCase) || c.StartsWith("vorbis", StringComparison.OrdinalIgnoreCase);
    private static string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    public static ClipPlan Plan(ClipSpec spec, ClipSource source, int srcW, int srcH)
    {
        spec.Validate(source.Duration > 0 ? source.Duration : null);
        if (source.Proxy is { IsEnabled: true, Kind: not ProxyKind.Http } && (source.IsRemote(source.VideoLocation) || source.AudioLocation is { } al && source.IsRemote(al))) throw new ClipException("proxy_socks"); // ffmpeg speaks to a plain HTTP proxy only
        switch (spec.Output)
        {
            case ClipOutput.Mp3: return new(ClipCutMode.Exact, "audio", "mp3", null, false);
            case ClipOutput.M4a:
                return IsAac(source.AudioCodec) && spec.Cut == ClipCutMode.Quick ? new(ClipCutMode.Quick, null, "m4a", null, true) : new(ClipCutMode.Exact, spec.Cut == ClipCutMode.Quick ? "audio" : null, "m4a", null, false);
            case ClipOutput.OggCopy:
                if (!IsOgg(source.AudioCodec)) throw new ClipException("ogg_codec");
                return new(ClipCutMode.Quick, null, "ogg", null, true);
        }
        if (srcW <= 0 || srcH <= 0) throw new ClipException("source_size");
        var layout = ClipGeometry.Layout(spec, srcW, srcH);
        if (spec.Reshapes) return new(ClipCutMode.Exact, "shape", spec.Extension, layout, false);
        if (spec.BurnsSubtitles) return new(ClipCutMode.Exact, "subs", spec.Extension, layout, false);
        if (spec.Cut == ClipCutMode.Quick && (!Starts(source.VideoCodec, Mp4Video) || !Starts(source.AudioCodec, Mp4Audio))) return new(ClipCutMode.Exact, "codec", spec.Extension, layout, false);
        return new(spec.Cut, null, spec.Extension, layout, false);
    }

    /// <summary>Rough time for an Exact cut, in seconds, from the number of pixels to encode. Null for a copy.</summary>
    public static double? EstimateSeconds(ClipSpec spec, ClipSource source, ClipPlan plan)
    {
        if (plan.Cut == ClipCutMode.Quick) return null;
        if (spec.Output != ClipOutput.Video) return Math.Max(1, spec.Length / 150);
        var l = plan.Layout!; double fps = source.Fps > 0 ? Math.Min(source.Fps, 60) : 30;
        return Math.Max(2, spec.Length * fps * l.OutW * l.OutH / 55_000_000d);
    }

    private static void Common(List<string> a) => a.AddRange(new[] { "-hide_banner", "-nostdin", "-loglevel", "error", "-y", "-nostats", "-progress", "pipe:1" });

    /// <summary>Read options for an http(s) location: the headers, reconnects after a drop and a time limit. Nothing for a local file.</summary>
    public static List<string> ReaderOptions(ClipSource source, string location, bool reconnect = true)
    {
        var a = new List<string>();
        if (!source.IsRemote(location)) return a;
        if (source.Proxy is { IsEnabled: true } proxy)
        {
            if (proxy.Kind != ProxyKind.Http) throw new ClipException("proxy_socks");
            var login = proxy.HasCredentials ? Uri.EscapeDataString(proxy.Username!) + ":" + Uri.EscapeDataString(proxy.Password ?? "") + "@" : "";
            var host = proxy.Host.Contains(':') && !proxy.Host.StartsWith('[') ? "[" + proxy.Host + "]" : proxy.Host;
            a.AddRange(new[] { "-http_proxy", $"http://{login}{host}:{proxy.Port}" });
        }
        var ua = source.Headers.FirstOrDefault(h => h.Key.Equals("User-Agent", StringComparison.OrdinalIgnoreCase)).Value;
        if (!string.IsNullOrEmpty(ua) && Safe(ua)) a.AddRange(new[] { "-user_agent", ua });
        var sb = new StringBuilder();
        foreach (var h in source.Headers)
        {
            if (h.Key.Equals("User-Agent", StringComparison.OrdinalIgnoreCase) || h.Key.Length == 0 || !Safe(h.Key) || !Safe(h.Value) || h.Key.Contains(':')) continue;
            sb.Append(h.Key).Append(": ").Append(h.Value).Append("\r\n");
        }
        if (sb.Length > 0) a.AddRange(new[] { "-headers", sb.ToString() });
        if (reconnect) a.AddRange(new[] { "-reconnect", "1", "-reconnect_streamed", "1", "-reconnect_delay_max", "5" });
        a.AddRange(new[] { "-rw_timeout", "30000000" });
        return a;
    }

    /// <summary>One input with its read options; the seek goes before the input so only the needed bytes are read.</summary>
    private static void Input(List<string> a, ClipSource source, string location, double? start, double? end, bool copyTimestamps)
    {
        a.AddRange(ReaderOptions(source, location));
        if (copyTimestamps) a.Add("-copyts");
        if (start is { } s && s > 0) a.AddRange(new[] { "-ss", N(s) });
        if (end is { } e) a.AddRange(new[] { "-to", N(e) });
        a.AddRange(new[] { "-i", location });
    }
    private static bool Safe(string v) => v.Length <= 4096 && !v.Any(c => c is '\r' or '\n' or '\0');

    /// <summary>Step 1: copy only the wanted stretch (from the keyframe before the start to just past the end) into one Matroska file that keeps the source's own times.</summary>
    public static List<string> FetchArguments(ClipSpec spec, ClipSource source, string output)
    {
        var a = new List<string>(); Common(a);
        double end = spec.End + 0.5; if (source.Duration > 0) end = Math.Min(end, source.Duration + 0.5);
        if (spec.Output == ClipOutput.Video)
        {
            Input(a, source, source.VideoLocation, spec.Start, end, true);
            if (source.AudioLocation is { } al) Input(a, source, al, spec.Start, end, true);
            a.AddRange(new[] { "-map", "0:v:0" });
            a.AddRange(source.AudioLocation is null ? new[] { "-map", "0:a:0?" } : new[] { "-map", "1:a:0" });
        }
        else
        {
            Input(a, source, source.AudioLocation ?? source.VideoLocation, spec.Start, end, true);
            a.AddRange(new[] { "-map", "0:a:0", "-vn" });
        }
        a.AddRange(new[] { "-c", "copy", "-f", "matroska", output });
        return a;
    }

    /// <summary>Step 2: cut the fetched part. <paramref name="offset"/> is the start of the clip inside the part (the part's own first time is subtracted by the caller).</summary>
    public static List<string> CutArguments(ClipSpec spec, ClipSource source, ClipPlan plan, string part, double offset, string output, string? title, ClipCaptionFiles? captions = null)
    {
        var a = new List<string>(); Common(a);
        if (offset > 0) a.AddRange(new[] { "-ss", N(offset) });
        bool soft = spec.KeepsSubtitleTrack && captions?.SrtPath is not null && spec.Output == ClipOutput.Video;
        a.AddRange(new[] { "-i", part });
        if (soft) a.AddRange(new[] { "-i", captions!.SrtPath! });
        a.AddRange(new[] { "-t", N(spec.Length) });
        bool tag = spec.TitleTag && !string.IsNullOrWhiteSpace(title) && Safe(title);
        switch (spec.Output)
        {
            case ClipOutput.Mp3:
                a.AddRange(new[] { "-map", "0:a:0", "-vn", "-c:a", "libmp3lame", "-b:a", spec.Mp3Kbps.ToString(CultureInfo.InvariantCulture) + "k", "-id3v2_version", "3" });
                break;
            case ClipOutput.M4a:
                a.AddRange(new[] { "-map", "0:a:0", "-vn" });
                a.AddRange(plan.CopiesAudioOnly ? new[] { "-c:a", "copy" } : new[] { "-c:a", "aac", "-b:a", "192k" });
                a.AddRange(new[] { "-movflags", "+faststart" });
                break;
            case ClipOutput.OggCopy:
                a.AddRange(new[] { "-map", "0:a:0", "-vn", "-c:a", "copy" });
                break;
            default:
                if (plan.Cut == ClipCutMode.Quick) { a.AddRange(new[] { "-map", "0:v:0", "-map", "0:a:0?", "-c", "copy" }); if (soft) AddSoftTrack(a, spec, plan); else a.AddRange(new[] { "-movflags", "+faststart" }); break; }
                var l = plan.Layout!;
                if (spec.Fit == ClipFit.BlurBars && spec.Reshapes)
                {
                    int qw = ClipGeometry.Even(l.OutW / 4.0), qh = ClipGeometry.Even(l.OutH / 4.0);
                    a.AddRange(new[] { "-filter_complex",
                        $"[0:v]split=2[a][b];[a]scale={l.OutW}:{l.OutH}:force_original_aspect_ratio=increase,crop={l.OutW}:{l.OutH},scale={qw}:{qh},boxblur=6:2,scale={l.OutW}:{l.OutH}[bg];" +
                        $"[b]scale={l.FitW}:{l.FitH}:flags=lanczos[fg];[bg][fg]overlay=(W-w)/2:(H-h)/2{CaptionStep(spec, captions)},setsar=1,format=yuv420p[v]",
                        "-map", "[v]", "-map", "0:a:0?" });
                }
                else a.AddRange(new[] { "-map", "0:v:0", "-map", "0:a:0?", "-vf", VideoFilter(spec, plan, source, captions) });
                a.AddRange(new[] { "-c:v", "libx264", "-preset", "veryfast", "-crf", "20", "-pix_fmt", "yuv420p", "-c:a", "aac", "-b:a", "160k" });
                if (soft) AddSoftTrack(a, spec, plan); else a.AddRange(new[] { "-movflags", "+faststart" });
                break;
        }
        if (tag) a.AddRange(new[] { "-metadata", "title=" + title });
        a.Add(output);
        return a;
    }

    /// <summary>The soft subtitle track: the second input, one track with the language and its name. MP4 keeps a text track (mov_text), MKV keeps SubRip.</summary>
    private static void AddSoftTrack(List<string> a, ClipSpec spec, ClipPlan plan)
    {
        a.AddRange(new[] { "-map", "1:0", "-c:s", plan.Extension == "mkv" ? "srt" : "mov_text" });
        if (plan.Extension != "mkv") a.AddRange(new[] { "-movflags", "+faststart" });
        var code = spec.Subtitles!.Language;
        a.AddRange(new[] { "-metadata:s:s:0", "language=" + SubtitleRules.LanguageTag(code), "-metadata:s:s:0", "title=" + SubtitleRules.LanguageName(code) });
    }

    /// <summary>",ass=..." when the words are drawn on the picture, else nothing. It sits after the crop and the scale, so the words are drawn on the finished frame.</summary>
    public static string CaptionStep(ClipSpec spec, ClipCaptionFiles? captions)
        => spec.BurnsSubtitles && captions?.AssPath is { } ass ? "," + CaptionAss.Filter(ass, captions.FontsFolder) : "";

    /// <summary>The crop (and the move of the frame), the scale down and the pixel format of an Exact cut.</summary>
    public static string VideoFilter(ClipSpec spec, ClipPlan plan, ClipSource source, ClipCaptionFiles? captions = null)
    {
        var l = plan.Layout!; int srcW = spec.SourceWidth > 0 ? spec.SourceWidth : source.Width, srcH = spec.SourceHeight > 0 ? spec.SourceHeight : source.Height;
        var parts = new List<string>();
        if (spec.Reshapes && spec.Fit == ClipFit.Crop)
        {
            int freeX = srcW - l.CropW, freeY = srcH - l.CropH;
            string x = spec.Keyframes.Count >= 2 ? "'" + ClipGeometry.EdgeExpression(spec, true, freeX) + "'" : N(ClipGeometry.FrameAt(l, srcW, srcH, spec.Keyframes.Count == 1 ? spec.Keyframes[0].X : spec.CropX, 0).X);
            string y = spec.Keyframes.Count >= 2 ? "'" + ClipGeometry.EdgeExpression(spec, false, freeY) + "'" : N(ClipGeometry.FrameAt(l, srcW, srcH, 0, spec.Keyframes.Count == 1 ? spec.Keyframes[0].Y : spec.CropY).Y);
            parts.Add($"crop={l.CropW}:{l.CropH}:{x}:{y}");
        }
        else if (srcW != l.OutW || srcH != l.OutH) parts.Add($"crop={l.OutW}:{l.OutH}:0:0");
        if (l.OutW != l.CropW || l.OutH != l.CropH) parts.Add($"scale={l.OutW}:{l.OutH}:flags=lanczos");
        if (CaptionStep(spec, captions) is { Length: > 0 } step) parts.Add(step[1..]);
        parts.Add("setsar=1"); parts.Add("format=yuv420p");
        return string.Join(",", parts);
    }

    /// <summary>The picture rectangle that shows the frame at one time: used by the window and the tests to compare with the real output.</summary>
    public static ClipRect FrameRectAt(ClipSpec spec, ClipLayout layout, int srcW, int srcH, double t)
    {
        var (x, y) = ClipGeometry.PositionAt(spec, t);
        return ClipGeometry.FrameAt(layout, srcW, srcH, x, y);
    }
}
