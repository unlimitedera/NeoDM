// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace NDM.Core;

/// <summary>One line of subtitles: seconds from the start of the video, and the words (new lines kept).</summary>
public sealed record CaptionCue(double Start, double End, string Text)
{
    /// <summary>Reads SubRip or WebVTT text. Tags are removed; cues with no words or no length are dropped. At most <paramref name="max"/> cues.</summary>
    public static List<CaptionCue> Parse(string text, int max = 20000)
    {
        var list = new List<CaptionCue>();
        if (string.IsNullOrWhiteSpace(text)) return list;
        var srt = SubtitleRules.ToSrt(text);
        foreach (var block in Regex.Split(srt.Replace("\r\n", "\n"), @"\n{2,}"))
        {
            var lines = block.Split('\n'); int at = Array.FindIndex(lines, l => l.Contains("-->", StringComparison.Ordinal));
            if (at < 0) continue;
            var t = lines[at].Split("-->"); if (t.Length != 2 || !Time(t[0], out var a) || !Time(t[1], out var b) || b <= a) continue;
            var words = string.Join("\n", lines.Skip(at + 1).Select(l => Regex.Replace(l, @"\{\\[^}]*\}|<[^>]*>", "").Trim()).Where(l => l.Length > 0));
            if (words.Length == 0) continue;
            list.Add(new CaptionCue(a, b, words)); if (list.Count >= max) break;
        }
        return list;
    }
    private static bool Time(string value, out double seconds)
    {
        seconds = 0; var m = Regex.Match(value.Trim(), @"\A(?:(\d{1,3}):)?(\d{1,2}):(\d{2})[.,](\d{1,3})\z"); if (!m.Success) return false;
        int h = m.Groups[1].Success ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : 0;
        seconds = h * 3600 + int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) * 60 + int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture) + int.Parse(m.Groups[4].Value.PadRight(3, '0'), CultureInfo.InvariantCulture) / 1000.0;
        return true;
    }

    /// <summary>The cues that show inside the clip, with times counted from the clip's start and cut at the ends of the clip.</summary>
    public static List<CaptionCue> Window(IEnumerable<CaptionCue> cues, double start, double end)
    {
        var result = new List<CaptionCue>();
        foreach (var c in cues)
        {
            if (c.End <= start || c.Start >= end) continue;
            double a = Math.Max(c.Start, start) - start, b = Math.Min(c.End, end) - start;
            if (b - a >= 0.04) result.Add(c with { Start = a, End = b });
        }
        return result;
    }

    public static string ToSrt(IEnumerable<CaptionCue> cues)
    {
        var sb = new StringBuilder(); int n = 0;
        foreach (var c in cues) sb.Append(++n).Append('\n').Append(Stamp(c.Start, ',')).Append(" --> ").Append(Stamp(c.End, ',')).Append('\n').Append(c.Text).Append("\n\n");
        return sb.ToString();
    }
    internal static string Stamp(double seconds, char sep)
    {
        long ms = (long)Math.Round(Math.Max(0, seconds) * 1000); long h = ms / 3600000, m = ms / 60000 % 60, s = ms / 1000 % 60, r = ms % 1000;
        return string.Create(CultureInfo.InvariantCulture, $"{h:00}:{m:00}:{s:00}{sep}{r:000}");
    }
}

/// <summary>Measures how wide a text is in pixels. The app supplies one that reads the real fonts; without it a close estimate is used (the same one in the window and in the export).</summary>
public interface ICaptionMeasure { double Width(string text, CaptionStyle style, double fontPixels); }

public sealed class EstimatedMeasure : ICaptionMeasure
{
    public double Width(string text, CaptionStyle style, double fontPixels)
    {
        double w = 0;
        foreach (var r in text.EnumerateRunes())
        {
            int v = r.Value;
            double k = v is >= 0x0600 and <= 0x06FF or >= 0x0750 and <= 0x077F or >= 0xFB50 and <= 0xFEFF ? 0.5 : v >= 0x2E80 ? 1.0 : char.IsUpper((char)Math.Min(v, 0xFFFF)) ? 0.68 : v == ' ' ? 0.28 : 0.55;
            if (style.Bold) k *= 1.05; w += k * fontPixels;
        }
        return w;
    }
}

/// <summary>The fonts NeoDM brings with it (all under the SIL Open Font Licence 1.1) and where they are.</summary>
public static class CaptionFonts
{
    public sealed record Bundled(string Family, string Note);
    public static readonly Bundled[] Families =
    {
        new("Noto Sans", "Latin, Greek, Cyrillic"), new("Noto Sans Arabic", "Arabic"), new("Montserrat", "Latin"), new("Poppins", "Latin"), new("Anton", "Latin, headline"), new("Roboto", "Latin, Greek, Cyrillic")
    };
    /// <summary>The folder with the font files; null when it does not exist (the system fonts are still found).</summary>
    public static string? Folder { get; set; } = DefaultFolder();
    public static ICaptionMeasure Measure { get; set; } = new EstimatedMeasure();
    private static string? DefaultFolder() { var p = Path.Combine(AppContext.BaseDirectory, "Assets", "fonts"); return Directory.Exists(p) ? p : null; }
    public static bool IsBundled(string family) => Families.Any(f => f.Family.Equals(family, StringComparison.OrdinalIgnoreCase));
    /// <summary>The family that has the letters of the cue when the chosen one does not: Arabic text uses Noto Sans Arabic under a Latin-only bundled font.</summary>
    public static string FontFor(CaptionStyle style, string text)
    {
        bool arabic = text.Any(c => c is >= '\u0600' and <= '\u06FF' or >= '\u0750' and <= '\u077F' or >= '\uFB50' and <= '\uFEFF');
        if (arabic && (IsBundled(style.Font) && !style.Font.Equals("Noto Sans Arabic", StringComparison.OrdinalIgnoreCase))) return "Noto Sans Arabic";
        return style.Font;
    }
}

/// <summary>Turns cues and a style into an ASS script for the subtitle renderer (libass) in the bundled ffmpeg. The picture size is the size of the finished (cropped) frame, so the words always sit inside the visible picture.</summary>
public static class CaptionAss
{
    private static string Num(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
    /// <summary>ASS colour with alpha (0 = solid, 255 = invisible): &amp;HAABBGGRR&amp;.</summary>
    public static string Colour(string hex, double opacity)
    {
        int r = Convert.ToInt32(hex.Substring(1, 2), 16), g = Convert.ToInt32(hex.Substring(3, 2), 16), b = Convert.ToInt32(hex.Substring(5, 2), 16);
        int a = (int)Math.Round((1 - Math.Clamp(opacity, 0, 1)) * 255);
        return $"&H{a:X2}{b:X2}{g:X2}{r:X2}&";
    }
    private static string Style(string name, CaptionStyle s, string font, double px, double spacing, string primary, string outline, int border, double outlineW)
        => $"Style: {name},{font},{Num(px)},{primary.TrimEnd('&')},{primary.TrimEnd('&')},{outline.TrimEnd('&')},&H00000000,{(s.Bold ? -1 : 0)},{(s.Italic ? -1 : 0)},0,0,100,100,{Num(spacing)},0,{border},{Num(outlineW)},0,5,0,0,0,1";

    /// <summary>One wrapped block: the lines and the size of the block in picture pixels.</summary>
    public sealed record Block(IReadOnlyList<string> Lines, IReadOnlyList<double> Widths, double Width, double Height, double LineHeight);

    public static Block Layout(string text, CaptionStyle style, int outW, int outH, ICaptionMeasure? measure = null)
    {
        style = style.Normalized(); measure ??= CaptionFonts.Measure;
        double scale = Math.Min(outW, outH) / 1080.0, px = style.Size / 100 * Math.Min(outW, outH);
        double pad = (style.BoxOn ? style.BoxPadding : 0) * scale + style.OutlineWidth * scale;
        double spacing = style.LetterSpacing * scale, maxW = Math.Max(px, style.LineWidth / 100 * outW - 2 * pad);
        var shown = style.Uppercase ? text.ToUpperInvariant() : text;
        double W(string t) => measure.Width(t, style, px) + spacing * t.Length;
        var lines = new List<string>();
        foreach (var para in shown.Replace("\r", "").Split('\n'))
        {
            var words = para.Split(' ', StringSplitOptions.RemoveEmptyEntries); var cur = "";
            foreach (var word0 in words)
            {
                var word = word0;
                while (W(word) > maxW && word.Length > 1) // a word wider than the line is broken
                {
                    int cut = Math.Max(1, (int)(word.Length * maxW / W(word))); if (cut >= word.Length) cut = word.Length - 1;
                    if (cur.Length > 0) { lines.Add(cur); cur = ""; }
                    lines.Add(word[..cut]); word = word[cut..];
                }
                var next = cur.Length == 0 ? word : cur + " " + word;
                if (cur.Length > 0 && W(next) > maxW) { lines.Add(cur); cur = word; } else cur = next;
            }
            if (cur.Length > 0) lines.Add(cur);
        }
        if (lines.Count == 0) lines.Add("");
        var widths = lines.Select(W).ToList();
        double lineH = px * 1.2 * style.LineSpacing;
        double bw = widths.Max() + 2 * pad, bh = (lines.Count - 1) * lineH + px * 1.2 + 2 * pad;
        return new Block(lines, widths, Math.Min(bw, outW), Math.Min(bh, outH), lineH);
    }

    private static string Escape(string line) => line.Replace("\\", "").Replace("{", "(").Replace("}", ")");

    /// <summary>The whole script. Every caption is drawn as up to three layers: the box, the shadow, the words. The block is centred on (posX, posY) of the picture and moved only as far as needed to stay inside it.</summary>
    public static string Build(IReadOnlyList<CaptionCue> cues, CaptionStyle style, double posX, double posY, int outW, int outH, ICaptionMeasure? measure = null)
    {
        style = style.Normalized(); if (!double.IsFinite(posX)) posX = 0.5; if (!double.IsFinite(posY)) posY = 0.5; posX = Math.Clamp(posX, 0, 1); posY = Math.Clamp(posY, 0, 1);
        double scale = Math.Min(outW, outH) / 1080.0, px = style.Size / 100 * Math.Min(outW, outH);
        double spacing = style.LetterSpacing * scale, ow = style.OutlineWidth * scale, pad = style.BoxPadding * scale;
        bool rounded = style.BoxOn && style.BoxRound > 0.001;
        var sb = new StringBuilder();
        sb.Append("[Script Info]\nScriptType: v4.00+\nPlayResX: ").Append(outW).Append("\nPlayResY: ").Append(outH).Append("\nWrapStyle: 2\nScaledBorderAndShadow: yes\nYCbCr Matrix: None\n\n");
        sb.Append("[V4+ Styles]\nFormat: Name, Fontname, Fontsize, PrimaryColour, SecondaryColour, OutlineColour, BackColour, Bold, Italic, Underline, StrikeOut, ScaleX, ScaleY, Spacing, Angle, BorderStyle, Outline, Shadow, Alignment, MarginL, MarginR, MarginV, Encoding\n");
        // one set of styles per font in use (a Latin font changes to Noto Sans Arabic for Arabic words)
        var fonts = new[] { style.Font }.Concat(cues.Select(c => CaptionFonts.FontFor(style, c.Text))).Distinct().ToList();
        foreach (var f in fonts)
        {
            var id = "F" + fonts.IndexOf(f);
            sb.Append(Style("Text" + id, style, f, px, spacing, Colour(style.TextColor, 1), Colour(style.OutlineColor, 1), 1, ow)).Append('\n');
            sb.Append(Style("Shad" + id, style, f, px, spacing, Colour(style.ShadowColor, style.ShadowOpacity), Colour(style.ShadowColor, style.ShadowOpacity), 1, ow)).Append('\n');
            sb.Append(Style("Box" + id, style, f, px, spacing, Colour("#000000", 0), Colour(style.BoxColor, style.BoxOpacity), rounded ? 1 : 3, pad + (rounded ? 0 : ow))).Append('\n');
        }
        sb.Append("\n[Events]\nFormat: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text\n");
        double ang = style.ShadowAngle * Math.PI / 180, dx = Math.Cos(ang) * style.ShadowDistance * scale, dy = Math.Sin(ang) * style.ShadowDistance * scale;
        bool shadow = style.ShadowOpacity > 0.001 && (style.ShadowDistance > 0.001 || style.ShadowBlur > 0.001);
        foreach (var cue in cues)
        {
            var block = Layout(cue.Text, style, outW, outH, measure);
            double cx = posX * outW, cy = posY * outH;
            cx = block.Width >= outW ? outW / 2.0 : Math.Clamp(cx, block.Width / 2, outW - block.Width / 2);
            cy = block.Height >= outH ? outH / 2.0 : Math.Clamp(cy, block.Height / 2, outH - block.Height / 2);
            var id = "F" + fonts.IndexOf(CaptionFonts.FontFor(style, cue.Text)); string a = Stamp(cue.Start), b = Stamp(cue.End);
            for (int i = 0; i < block.Lines.Count; i++)
            {
                if (block.Lines[i].Length == 0) continue;
                double y = cy + (i - (block.Lines.Count - 1) / 2.0) * block.LineHeight; var text = Escape(block.Lines[i]);
                if (style.BoxOn) sb.Append($"Dialogue: 0,{a},{b},Box{id},,0,0,0,,{{\\an5\\pos({Num(cx)},{Num(y)})}}{text}\n");
                if (shadow) sb.Append($"Dialogue: 1,{a},{b},Shad{id},,0,0,0,,{{\\an5\\pos({Num(cx + dx)},{Num(y + dy)})\\blur{Num(style.ShadowBlur * scale)}}}{text}\n");
                sb.Append($"Dialogue: 2,{a},{b},Text{id},,0,0,0,,{{\\an5\\pos({Num(cx)},{Num(y)})}}{text}\n");
            }
        }
        return sb.ToString();
    }
    private static string Stamp(double s) { long cs = (long)Math.Round(Math.Max(0, s) * 100); return string.Create(CultureInfo.InvariantCulture, $"{cs / 360000}:{cs / 6000 % 60:00}:{cs / 100 % 60:00}.{cs % 100:00}"); }

    /// <summary>The ffmpeg filter that draws a script. Paths are escaped for the filter graph; both are plain files and folders NeoDM made or ships.</summary>
    public static string Filter(string assPath, string? fontsFolder, bool alpha = false)
    {
        static string Esc(string p) => p.Replace('\\', '/').Replace(":", "\\:").Replace("'", "\\'").Replace(",", "\\,").Replace("[", "\\[").Replace("]", "\\]");
        var f = "ass=filename='" + Esc(assPath) + "'";
        if (fontsFolder is { Length: > 0 } && Directory.Exists(fontsFolder)) f += ":fontsdir='" + Esc(fontsFolder) + "'";
        return alpha ? f + ":alpha=1" : f;
    }
}

/// <summary>Where the caption block sits in the visible picture: always the centre unless moved, snapping to the centre lines, never outside the frame.</summary>
public static class CaptionPlacement
{
    /// <summary>How close (share of the frame) a drag must come to a centre line to snap onto it.</summary>
    public const double SnapDistance = 0.025;
    /// <summary>The position after a drag: pulled onto the centre line when near it. <paramref name="snappedX"/> and <paramref name="snappedY"/> say which guide to show.</summary>
    public static (double X, double Y) Snap(double x, double y, out bool snappedX, out bool snappedY)
    {
        snappedX = Math.Abs(x - 0.5) <= SnapDistance; snappedY = Math.Abs(y - 0.5) <= SnapDistance;
        return (snappedX ? 0.5 : x, snappedY ? 0.5 : y);
    }
    /// <summary>The nearest position where a block of the given size (picture pixels) stays inside a frame of the given size.</summary>
    public static (double X, double Y) Keep(double x, double y, double blockW, double blockH, int frameW, int frameH)
    {
        if (!double.IsFinite(x)) x = 0.5; if (!double.IsFinite(y)) y = 0.5;
        double lx = Math.Min(0.5, blockW / 2 / frameW), ly = Math.Min(0.5, blockH / 2 / frameH);
        return (Math.Clamp(x, lx, 1 - lx), Math.Clamp(y, ly, 1 - ly));
    }
}
