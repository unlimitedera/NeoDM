// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Globalization;
using System.Text.Json;

namespace NDM.Core;

public sealed partial class YoutubeService
{
    /// <summary>What the helper is asked to print for a chosen format: the direct address(es), the request headers and the size. Nothing is downloaded.</summary>
    public const string ClipSourceTemplate = "%(.{duration,width,height,fps,url,http_headers,vcodec,acodec,ext,requested_formats})j";
    internal const int MaxClipSourceChars = 1024 * 1024;

    /// <summary>The small picture for the player: a muxed H.264 MP4 of at least 240 lines (the smallest such), else the largest below that; with no muxed one, the smallest H.264 picture alone (no sound in the preview). Null when none can be played.</summary>
    public static (YoutubeFormat Format, bool Silent)? PickPreviewFormat(YoutubeMetadata metadata)
    {
        static bool Avc(YoutubeFormat f) => f.Extension == "mp4" && f.VideoCodec is { } c && (c.StartsWith("avc1", StringComparison.OrdinalIgnoreCase) || c.StartsWith("h264", StringComparison.OrdinalIgnoreCase));
        static YoutubeFormat? Pick(IEnumerable<YoutubeFormat> list) { var l = list.Where(f => f.Height > 0).ToList(); return l.Where(f => f.Height >= 240).OrderBy(f => f.Height).FirstOrDefault() ?? l.OrderByDescending(f => f.Height).FirstOrDefault(); }
        if (Pick(metadata.Formats.Where(f => f.Video && f.Audio && Avc(f))) is { } muxed) return (muxed, false);
        if (Pick(metadata.Formats.Where(f => f.Video && !f.Audio && Avc(f))) is { } silent) return (silent, true);
        return null;
    }

    /// <summary>The format argument for the helper: one id, or video+audio.</summary>
    public static string FormatArgument(YoutubeSelection selection) => selection.VideoId + (selection.AudioId is null ? "" : "+" + selection.AudioId);

    /// <summary>Asks the helper for the direct addresses of a format choice (<paramref name="format"/> is "18" or "137+140"). The addresses are short-lived.</summary>
    public async Task<ClipSource> ResolveClipSourceAsync(string url, string format, string title, CancellationToken cancellation = default)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(format, @"\A[A-Za-z0-9_][A-Za-z0-9_-]{0,63}(\+[A-Za-z0-9_][A-Za-z0-9_-]{0,63})?\z")) throw new YoutubeException("youtube.format");
        using var runtime = Runtime.OpenVerified();
        var args = BaseArguments(url, runtime.Path); args.InsertRange(0, new[] { "--skip-download", "--format", format, "--print", ClipSourceTemplate });
        var text = await RunAsync(args, TimeSpan.FromMinutes(2), MaxClipSourceChars, null, null, cancellation).ConfigureAwait(false);
        return ParseClipSource(text, title).WithProxy(Proxy);
    }

    /// <summary>Reads the helper's answer. Accepts a single format (top-level address) or a joined pair (<c>requested_formats</c>). Only http and https addresses are taken.</summary>
    public static ClipSource ParseClipSource(string text, string title)
    {
        var line = text.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith('{')) ?? throw new YoutubeException("youtube.metadata");
        try
        {
            using var doc = JsonDocument.Parse(line, new JsonDocumentOptions { MaxDepth = 12 }); var root = doc.RootElement;
            static string? Str(JsonElement e, string k) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            static double Num(JsonElement e, string k) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) && double.IsFinite(d) && d >= 0 ? d : 0;
            static bool Web(string? u) => u is not null && u.Length <= 8192 && Uri.TryCreate(u, UriKind.Absolute, out var x) && x.Scheme is "http" or "https";
            static IEnumerable<KeyValuePair<string, string>> Headers(JsonElement e)
            {
                if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty("http_headers", out var h) || h.ValueKind != JsonValueKind.Object) yield break;
                foreach (var p in h.EnumerateObject().Take(32)) if (p.Value.ValueKind == JsonValueKind.String && p.Value.GetString() is { Length: <= 4096 } v && !v.Any(c => c is '\r' or '\n' or '\0')) yield return new(p.Name, v);
            }
            static bool Has(string? codec) => !string.IsNullOrEmpty(codec) && codec != "none";
            string? videoUrl = null, audioUrl = null, vc = null, ac = null; IEnumerable<KeyValuePair<string, string>> headers = Array.Empty<KeyValuePair<string, string>>();
            double w = Num(root, "width"), h2 = Num(root, "height"), fps = Num(root, "fps");
            if (root.TryGetProperty("requested_formats", out var req) && req.ValueKind == JsonValueKind.Array && req.GetArrayLength() > 0)
            {
                foreach (var f in req.EnumerateArray().Take(4))
                {
                    var u = Str(f, "url"); if (!Web(u)) throw new YoutubeException("youtube.metadata");
                    bool v = Has(Str(f, "vcodec")), a = Has(Str(f, "acodec"));
                    if (v && videoUrl is null) { videoUrl = u; vc = Str(f, "vcodec"); headers = Headers(f); if (w == 0) w = Num(f, "width"); if (h2 == 0) h2 = Num(f, "height"); if (fps == 0) fps = Num(f, "fps"); if (a) ac = Str(f, "acodec"); }
                    else if (a && !v && audioUrl is null) { audioUrl = u; ac = Str(f, "acodec"); if (videoUrl is null) headers = Headers(f); }
                }
                if (videoUrl is not null && audioUrl is null && ac is null) { /* video only */ }
            }
            else
            {
                var u = Str(root, "url"); if (!Web(u)) throw new YoutubeException("youtube.metadata");
                bool v = Has(Str(root, "vcodec")), a = Has(Str(root, "acodec")); headers = Headers(root);
                if (v) { videoUrl = u; vc = Str(root, "vcodec"); if (a) ac = Str(root, "acodec"); } else { audioUrl = u; ac = Str(root, "acodec"); }
            }
            if (videoUrl is null && audioUrl is null) throw new YoutubeException("youtube.metadata");
            return new ClipSource
            {
                VideoLocation = videoUrl ?? audioUrl!, AudioLocation = videoUrl is not null ? audioUrl : null, Headers = headers.ToArray(),
                Duration = Num(root, "duration"), Width = (int)Math.Min(w, 16384), Height = (int)Math.Min(h2, 16384), Fps = fps, VideoCodec = vc, AudioCodec = ac, Title = title
            };
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException) { throw new YoutubeException("youtube.metadata"); }
    }

    /// <summary>Test seam: replaces the helper call that gives the direct addresses (the clip then runs against any local address).</summary>
    public Func<string, string, string, CancellationToken, Task<ClipSource>>? ClipSourceResolver { get; set; }

    /// <summary>Fetches the words of one language as a SubRip file (for the clip window's own preview). Null when the site gave none.</summary>
    public async Task<string?> FetchCaptionFileAsync(string url, string code, bool auto, string folder, ToolManager muxer, CancellationToken cancellation = default)
    {
        if (!SubtitleRequest.SafeCode(code)) return null;
        using var runtime = Runtime.OpenVerified(); using var ffmpeg = muxer.OpenVerified(requirePinned: true);
        Directory.CreateDirectory(folder);
        await RunAsync(SubtitleRules.FetchArguments(YoutubeUrls.Canonical(url), runtime.Path, folder, new[] { code }, auto, ffmpeg.Path), TimeSpan.FromMinutes(5), 65536, folder, null, cancellation).ConfigureAwait(false);
        return Directory.GetFiles(folder, "media.*.srt").OrderBy(f => f, StringComparer.Ordinal).FirstOrDefault(f => new FileInfo(f).Length > 0 && (File.GetAttributes(f) & FileAttributes.ReparsePoint) == 0);
    }

    private async Task<string> DownloadClipAsync(string url, YoutubeSelection selection, string folder, ToolManager muxer, long? speedLimit, Action<long, long>? progress, CancellationToken cancellation, Action<YoutubeProgress>? telemetry, YoutubeMetadata metadata, YoutubeDownloadExtras? extras = null)
    {
        var clip = selection.Clip!;
        var chosen = metadata.Formats.SingleOrDefault(f => f.Id == selection.VideoId) ?? throw new YoutubeException("youtube.format");
        if (selection.AudioId is { } aid && metadata.Formats.All(f => f.Id != aid)) throw new YoutubeException("youtube.format");
        Directory.CreateDirectory(folder);
        if ((File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0) throw new YoutubeException("youtube.output");
        var identity = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(YoutubeUrls.Canonical(url) + "\n" + JsonSerializer.Serialize(selection))));
        folder = Path.Combine(Path.GetFullPath(folder), "youtube-" + identity[..32]); Directory.CreateDirectory(folder);
        if ((File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0) throw new YoutubeException("youtube.output");
        // an audio-only clip needs only the sound; a picture clip needs the chosen picture and its sound
        var format = clip.IsPicture || !(selection.AudioId is not null || chosen.Audio) ? FormatArgument(selection) : (selection.AudioId ?? selection.VideoId);
        if (clip.IsPicture && !chosen.Video) throw new YoutubeException("youtube.format");
        using var ffmpeg = muxer.OpenVerified(requirePinned: true); // the engine opens its own handle for every run; this checks it before any address is asked for
        var engine = new ClipEngine(muxer);
        telemetry?.Invoke(new YoutubeProgress(0, 1000, true, "clip_fetch"));
        // the words of the chosen language (SubRip, whole video); the engine cuts them to the range. Failing here only means a clip without words, with a warning on the job.
        string? captionFile = null;
        if (clip.Subtitles is { IsOn: true } subs && clip.IsPicture)
        {
            telemetry?.Invoke(new YoutubeProgress(0, 1000, true, "subtitles"));
            try
            {
                using var runtime = Runtime.OpenVerified();
                await RunAsync(SubtitleRules.FetchArguments(url, runtime.Path, folder, new[] { subs.Language }, subs.Auto, ffmpeg.Path), TimeSpan.FromMinutes(5), 65536, folder, null, cancellation).ConfigureAwait(false);
                captionFile = Directory.GetFiles(folder, "media.*.srt").OrderBy(f => f, StringComparer.Ordinal).FirstOrDefault(f => new FileInfo(f).Length > 0 && (File.GetAttributes(f) & FileAttributes.ReparsePoint) == 0);
                if (captionFile is null) extras?.Warn("youtube.subtitles_none");
            }
            catch (YoutubeException) when (!cancellation.IsCancellationRequested) { extras?.Warn("youtube.subtitles_failed"); }
        }
        string? result = null;
        for (int attempt = 0; ; attempt++)
        {
            var source = ClipSourceResolver is { } r ? await r(url, format, metadata.Title, cancellation).ConfigureAwait(false) : await ResolveClipSourceAsync(url, format, metadata.Title, cancellation).ConfigureAwait(false);
            try
            {
                result = await engine.RunAsync(clip, source, folder, p =>
                {
                    var share = p.Step == 1 ? p.Fraction * 0.6 : 0.6 + p.Fraction * 0.4;
                    var sample = new YoutubeProgress((long)(share * 1000), 1000, true, p.Step == 1 ? "clip_fetch" : "clip_cut");
                    telemetry?.Invoke(sample); progress?.Invoke(sample.Downloaded, sample.Total);
                }, cancellation, metadata.Title, captionFile).ConfigureAwait(false);
                break;
            }
            // the direct addresses expire; one fresh address is asked for before giving up
            catch (ClipException ex) when (attempt == 0 && ex.Code is "ffmpeg" or "probe" && !cancellation.IsCancellationRequested) { }
            catch (ClipException ex) { throw new YoutubeException("youtube.clip", ex.Code + (ex.Detail is { Length: > 0 } d ? ": " + d : "")); }
        }
        if (!File.Exists(result) || new FileInfo(result).Length == 0 || (File.GetAttributes(result) & FileAttributes.ReparsePoint) != 0) throw new YoutubeException("youtube.output");
        telemetry?.Invoke(new YoutubeProgress(1000, 1000, false, "finalizing"));
        return result;
    }
}
