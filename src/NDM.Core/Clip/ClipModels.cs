// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Globalization;
using System.Text.Json.Serialization;

namespace NDM.Core;

/// <summary>What the clip is written as.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ClipOutput { Video, Mp3, M4a, OggCopy }

/// <summary>Quick copies the streams (starts at the keyframe before the start); Exact re-encodes so the cut is on the frame.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ClipCutMode { Quick, Exact }

/// <summary>The picture shape of the clip. Original keeps the source frame.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ClipShape { Original, Vertical916, Square11, Portrait45, Wide169, Custom }

/// <summary>Crop cuts the picture to the shape; BlurBars keeps the whole picture and fills the rest with a blurred copy of it.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ClipFit { Crop, BlurBars }

/// <summary>A place of the crop frame at a time. Time is seconds from the start of the clip; X and Y are 0 to 1 and mean how far the frame sits
/// along the free space (0 = against the left or top edge, 1 = against the right or bottom edge, 0.5 = centred), so a keyframe keeps its meaning for every shape.</summary>
public sealed record ClipKeyframe(double Time, double X, double Y);

/// <summary>The part of a video that is wanted and how it is written. Plain data, saved with the job.</summary>
public sealed class ClipSpec
{
    public const double MinLength = 0.2;
    public const int MaxKeyframes = 32;
    public static readonly int[] Mp3Bitrates = { 64, 96, 128, 160, 192, 256, 320 };

    public double Start { get; init; }
    public double End { get; init; }
    public ClipCutMode Cut { get; init; } = ClipCutMode.Quick;
    public ClipOutput Output { get; init; } = ClipOutput.Video;
    public int Mp3Kbps { get; init; } = 192;
    public bool TitleTag { get; init; } = true;
    public ClipShape Shape { get; init; } = ClipShape.Original;
    /// <summary>Only for <see cref="ClipShape.Custom"/>: the width and height of the ratio (for example 3 and 2).</summary>
    public double CustomW { get; init; } = 1;
    public double CustomH { get; init; } = 1;
    public ClipFit Fit { get; init; } = ClipFit.Crop;
    /// <summary>Size of the crop frame against the biggest frame of the shape (0.2 to 1). Only Crop uses it.</summary>
    public double Zoom { get; init; } = 1;
    public double CropX { get; init; } = 0.5;
    public double CropY { get; init; } = 0.5;
    public List<ClipKeyframe> Keyframes { get; init; } = new();
    /// <summary>Subtitles burned into the picture or kept as a track (null or Off = none).</summary>
    public ClipSubtitles? Subtitles { get; init; }
    /// <summary>The picture size the crop was drawn on. Both are 0 when the source size is not known yet (the engine probes it).</summary>
    public int SourceWidth { get; init; }
    public int SourceHeight { get; init; }

    [JsonIgnore] public double Length => End - Start;
    [JsonIgnore] public bool IsPicture => Output == ClipOutput.Video;
    [JsonIgnore] public bool Reshapes => IsPicture && Shape != ClipShape.Original;
    [JsonIgnore] public bool BurnsSubtitles => IsPicture && Subtitles is { Mode: ClipSubtitleMode.Burn };
    [JsonIgnore] public bool KeepsSubtitleTrack => IsPicture && Subtitles is { Mode: ClipSubtitleMode.Soft };

    /// <summary>Why the spec cannot be used, or null. <paramref name="duration"/> is the source length when known.</summary>
    public string? Problem(double? duration = null)
    {
        if (!double.IsFinite(Start) || !double.IsFinite(End)) return "range";
        if (Start < 0) return "start_negative";
        if (End <= Start) return "end_before_start";
        if (End - Start < MinLength) return "too_short";
        if (duration is > 0 && Start >= duration) return "start_after_end_of_video";
        if (duration is > 0 && End > duration + 0.5) return "end_after_end_of_video";
        if (Output == ClipOutput.Mp3 && !Mp3Bitrates.Contains(Mp3Kbps)) return "bitrate";
        if (Shape == ClipShape.Custom && (!double.IsFinite(CustomW) || !double.IsFinite(CustomH) || CustomW < 1 || CustomH < 1 || CustomW > 100 || CustomH > 100 || CustomW / CustomH > 10 || CustomH / CustomW > 10)) return "ratio";
        if (!double.IsFinite(Zoom) || Zoom < 0.2 || Zoom > 1) return "zoom";
        if (!Unit(CropX) || !Unit(CropY)) return "crop";
        if (Keyframes.Count > MaxKeyframes) return "keyframes";
        double last = -1;
        foreach (var k in Keyframes)
        {
            if (!double.IsFinite(k.Time) || k.Time < 0 || k.Time > Length + 1e-6 || k.Time <= last || !Unit(k.X) || !Unit(k.Y)) return "keyframes";
            last = k.Time;
        }
        if (Subtitles?.Problem() is { } sp) return sp;
        if (SourceWidth < 0 || SourceHeight < 0 || SourceWidth > 16384 || SourceHeight > 16384) return "size";
        return null;
    }
    private static bool Unit(double v) => double.IsFinite(v) && v >= 0 && v <= 1;

    public void Validate(double? duration = null) { if (Problem(duration) is { } code) throw new ArgumentException("Invalid clip: " + code, nameof(ClipSpec)); }

    /// <summary>The extension of the finished file.</summary>
    public string Extension => Output switch { ClipOutput.Mp3 => "mp3", ClipOutput.M4a => "m4a", ClipOutput.OggCopy => "ogg", _ => KeepsSubtitleTrack && Subtitles!.Mkv ? "mkv" : "mp4" };
}

/// <summary>Times as people write them: 75, 1:15, 01:15.5, 1:02:03.</summary>
public static class ClipTime
{
    public static bool TryParse(string? text, out double seconds)
    {
        seconds = 0;
        if (string.IsNullOrWhiteSpace(text) || text.Length > 24) return false;
        var parts = text.Trim().Replace(',', '.').Split(':');
        if (parts.Length is 0 or > 3) return false;
        double total = 0;
        for (int i = 0; i < parts.Length; i++)
        {
            bool last = i == parts.Length - 1;
            var p = parts[i].Trim();
            if (p.Length == 0) return false;
            if (!last) { if (!int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out var whole)) return false; total = total * 60 + whole; }
            else { if (!double.TryParse(p, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v) || !double.IsFinite(v) || v < 0) return false; total = total * 60 + v; }
        }
        if (total > 24 * 3600 * 7) return false;
        seconds = total; return true;
    }

    /// <summary>Text for a time box: h:mm:ss.t only when needed, always mm:ss.</summary>
    public static string Format(double seconds, bool tenths = false)
    {
        if (!double.IsFinite(seconds) || seconds < 0) seconds = 0;
        var whole = (long)Math.Floor(seconds); var frac = seconds - whole;
        long h = whole / 3600, m = whole % 3600 / 60, s = whole % 60;
        var text = h > 0 ? $"{h}:{m:00}:{s:00}" : $"{m:00}:{s:00}";
        if (tenths || frac >= 0.05) text += "." + ((int)Math.Round(frac * 10) % 10).ToString(CultureInfo.InvariantCulture);
        return text;
    }
    /// <summary>For file names: 2m20s, 1h02m05s.</summary>
    public static string ForName(double seconds)
    {
        var whole = (long)Math.Round(Math.Max(0, seconds)); long h = whole / 3600, m = whole % 3600 / 60, s = whole % 60;
        return h > 0 ? $"{h}h{m:00}m{s:00}s" : m > 0 ? $"{m}m{s:00}s" : $"{s}s";
    }
}

public static class ClipNaming
{
    /// <summary>Adds the range to a name: "Title [2m20s-5m30s]".</summary>
    public static string WithRange(string stem, ClipSpec spec)
    {
        var tag = " [" + ClipTime.ForName(spec.Start) + "-" + ClipTime.ForName(spec.End) + "]";
        stem = DownloadFileNames.Sanitize(stem);
        if (stem.Length + tag.Length > 150) stem = stem[..Math.Max(1, 150 - tag.Length)].TrimEnd();
        return stem + tag;
    }
}
