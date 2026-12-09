// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace NDM.Core;

/// <summary>What is done with the subtitles of a clip.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ClipSubtitleMode { Off, Burn, Soft }

/// <summary>How the words look. Sizes are written for a picture whose short side is 1080 pixels and scale with the real picture, so the same style looks the same on every shape.
/// <see cref="Normalized"/> always gives a safe copy (every number inside its range, colours as #RRGGBB, a plain font name).</summary>
public sealed class CaptionStyle
{
    public const string DefaultFont = "Noto Sans";
    public string Font { get; init; } = DefaultFont;
    public bool Bold { get; init; } = true;
    public bool Italic { get; init; }
    public bool Uppercase { get; init; }
    /// <summary>Height of the letters as a share of the short side of the picture, 2 to 16 percent.</summary>
    public double Size { get; init; } = 6;
    public string TextColor { get; init; } = "#FFFFFF";
    public string OutlineColor { get; init; } = "#000000";
    /// <summary>0 to 12 (reference pixels).</summary>
    public double OutlineWidth { get; init; } = 3;
    public string ShadowColor { get; init; } = "#000000";
    /// <summary>How solid the shadow is, 0 to 1.</summary>
    public double ShadowOpacity { get; init; } = 0.6;
    /// <summary>0 to 12 (reference pixels).</summary>
    public double ShadowBlur { get; init; } = 2;
    /// <summary>0 to 24 (reference pixels).</summary>
    public double ShadowDistance { get; init; } = 3;
    /// <summary>Degrees, 0 = to the right, 90 = down.</summary>
    public double ShadowAngle { get; init; } = 45;
    public bool BoxOn { get; init; }
    public string BoxColor { get; init; } = "#000000";
    public double BoxOpacity { get; init; } = 0.6;
    /// <summary>0 = sharp corners, above 0 = rounded.</summary>
    public double BoxRound { get; init; }
    /// <summary>0 to 40 (reference pixels).</summary>
    public double BoxPadding { get; init; } = 12;
    /// <summary>Widest a line may be, as a share of the visible width, 30 to 100 percent.</summary>
    public double LineWidth { get; init; } = 80;
    /// <summary>-3 to 20 (reference pixels).</summary>
    public double LetterSpacing { get; init; }
    /// <summary>Gap between lines as a multiple of the natural gap, 0.7 to 2.</summary>
    public double LineSpacing { get; init; } = 1;

    private static readonly Regex Hex = new(@"\A#[0-9A-Fa-f]{6}\z", RegexOptions.Compiled);
    private static readonly Regex FontName = new(@"\A[\p{L}\p{N}][\p{L}\p{N} ._\-]{0,63}\z", RegexOptions.Compiled);
    private static double Clamp(double v, double lo, double hi, double fallback) => double.IsFinite(v) ? Math.Min(hi, Math.Max(lo, v)) : fallback;
    private static string Colour(string? v, string fallback) => v is not null && Hex.IsMatch(v) ? v.ToUpperInvariant() : fallback;

    /// <summary>A copy with every value forced into its range. Never throws.</summary>
    public CaptionStyle Normalized() => new()
    {
        Font = Font is not null && FontName.IsMatch(Font.Trim()) ? Font.Trim() : DefaultFont, Bold = Bold, Italic = Italic, Uppercase = Uppercase,
        Size = Clamp(Size, 2, 16, 6), TextColor = Colour(TextColor, "#FFFFFF"), OutlineColor = Colour(OutlineColor, "#000000"), OutlineWidth = Clamp(OutlineWidth, 0, 12, 3),
        ShadowColor = Colour(ShadowColor, "#000000"), ShadowOpacity = Clamp(ShadowOpacity, 0, 1, 0.6), ShadowBlur = Clamp(ShadowBlur, 0, 12, 2), ShadowDistance = Clamp(ShadowDistance, 0, 24, 3),
        ShadowAngle = Clamp(ShadowAngle, 0, 360, 45), BoxOn = BoxOn, BoxColor = Colour(BoxColor, "#000000"), BoxOpacity = Clamp(BoxOpacity, 0, 1, 0.6), BoxRound = Clamp(BoxRound, 0, 1, 0),
        BoxPadding = Clamp(BoxPadding, 0, 40, 12), LineWidth = Clamp(LineWidth, 30, 100, 80), LetterSpacing = Clamp(LetterSpacing, -3, 20, 0), LineSpacing = Clamp(LineSpacing, 0.7, 2, 1)
    };

    public CaptionStyle With(Func<CaptionStyleBuilder, CaptionStyleBuilder> change) => change(new CaptionStyleBuilder(this)).Build();

    public bool SameAs(CaptionStyle other) => System.Text.Json.JsonSerializer.Serialize(Normalized()) == System.Text.Json.JsonSerializer.Serialize(other.Normalized());

    // ---- ready-made looks ----
    public const string PresetWhiteOutline = "white_outline", PresetYellow = "yellow", PresetDarkBox = "dark_box", PresetBlackBox = "black_box", PresetGlow = "glow";
    public static readonly string[] PresetNames = { PresetWhiteOutline, PresetYellow, PresetDarkBox, PresetBlackBox, PresetGlow };

    public static CaptionStyle Preset(string name) => name switch
    {
        PresetYellow => new CaptionStyle { TextColor = "#FFE600", OutlineWidth = 3.5 },
        PresetDarkBox => new CaptionStyle { OutlineWidth = 0, ShadowDistance = 0, ShadowBlur = 0, BoxOn = true, BoxColor = "#000000", BoxOpacity = 0.6, BoxPadding = 14, BoxRound = 0.6 },
        PresetBlackBox => new CaptionStyle { OutlineWidth = 0, ShadowDistance = 0, ShadowBlur = 0, BoxOn = true, BoxColor = "#000000", BoxOpacity = 1, BoxPadding = 10, BoxRound = 0 },
        PresetGlow => new CaptionStyle { OutlineWidth = 0, ShadowColor = "#FFFFFF", ShadowOpacity = 0.9, ShadowBlur = 9, ShadowDistance = 0 },
        _ => new CaptionStyle()
    };
}

/// <summary>Small helper so a style can be changed one value at a time in code and tests.</summary>
public sealed class CaptionStyleBuilder
{
    private CaptionStyle s;
    public CaptionStyleBuilder(CaptionStyle from) { s = from; }
    private CaptionStyleBuilder Set(Func<CaptionStyle, CaptionStyle> f) { s = f(s); return this; }
    private static CaptionStyle Copy(CaptionStyle o, string? font = null, bool? bold = null, bool? italic = null, bool? upper = null, double? size = null, string? text = null, string? outline = null, double? ow = null,
        string? shadow = null, double? so = null, double? sb = null, double? sd = null, double? sa = null, bool? box = null, string? boxColor = null, double? bo = null, double? br = null, double? bp = null, double? lw = null, double? ls = null, double? lsp = null) => new()
    {
        Font = font ?? o.Font, Bold = bold ?? o.Bold, Italic = italic ?? o.Italic, Uppercase = upper ?? o.Uppercase, Size = size ?? o.Size, TextColor = text ?? o.TextColor, OutlineColor = outline ?? o.OutlineColor,
        OutlineWidth = ow ?? o.OutlineWidth, ShadowColor = shadow ?? o.ShadowColor, ShadowOpacity = so ?? o.ShadowOpacity, ShadowBlur = sb ?? o.ShadowBlur, ShadowDistance = sd ?? o.ShadowDistance, ShadowAngle = sa ?? o.ShadowAngle,
        BoxOn = box ?? o.BoxOn, BoxColor = boxColor ?? o.BoxColor, BoxOpacity = bo ?? o.BoxOpacity, BoxRound = br ?? o.BoxRound, BoxPadding = bp ?? o.BoxPadding, LineWidth = lw ?? o.LineWidth, LetterSpacing = ls ?? o.LetterSpacing, LineSpacing = lsp ?? o.LineSpacing
    };
    public CaptionStyleBuilder Font(string v) => Set(o => Copy(o, font: v));
    public CaptionStyleBuilder Bold(bool v) => Set(o => Copy(o, bold: v));
    public CaptionStyleBuilder Italic(bool v) => Set(o => Copy(o, italic: v));
    public CaptionStyleBuilder Uppercase(bool v) => Set(o => Copy(o, upper: v));
    public CaptionStyleBuilder Size(double v) => Set(o => Copy(o, size: v));
    public CaptionStyleBuilder TextColor(string v) => Set(o => Copy(o, text: v));
    public CaptionStyleBuilder OutlineColor(string v) => Set(o => Copy(o, outline: v));
    public CaptionStyleBuilder OutlineWidth(double v) => Set(o => Copy(o, ow: v));
    public CaptionStyleBuilder ShadowColor(string v) => Set(o => Copy(o, shadow: v));
    public CaptionStyleBuilder ShadowOpacity(double v) => Set(o => Copy(o, so: v));
    public CaptionStyleBuilder ShadowBlur(double v) => Set(o => Copy(o, sb: v));
    public CaptionStyleBuilder ShadowDistance(double v) => Set(o => Copy(o, sd: v));
    public CaptionStyleBuilder ShadowAngle(double v) => Set(o => Copy(o, sa: v));
    public CaptionStyleBuilder BoxOn(bool v) => Set(o => Copy(o, box: v));
    public CaptionStyleBuilder BoxColor(string v) => Set(o => Copy(o, boxColor: v));
    public CaptionStyleBuilder BoxOpacity(double v) => Set(o => Copy(o, bo: v));
    public CaptionStyleBuilder BoxRound(double v) => Set(o => Copy(o, br: v));
    public CaptionStyleBuilder BoxPadding(double v) => Set(o => Copy(o, bp: v));
    public CaptionStyleBuilder LineWidth(double v) => Set(o => Copy(o, lw: v));
    public CaptionStyleBuilder LetterSpacing(double v) => Set(o => Copy(o, ls: v));
    public CaptionStyleBuilder LineSpacing(double v) => Set(o => Copy(o, lsp: v));
    public CaptionStyle Build() => s;
}

/// <summary>A style the person saved under a name.</summary>
public sealed class SavedCaptionStyle
{
    public const int MaxStyles = 12, MaxName = 40;
    public string Name { get; init; } = "";
    public CaptionStyle Style { get; init; } = new();
    /// <summary>Keeps at most <see cref="MaxStyles"/> distinct, plainly named styles, each with a safe style. Used when settings are read and when a backup is restored.</summary>
    public static List<SavedCaptionStyle> Clean(IEnumerable<SavedCaptionStyle>? list)
    {
        var result = new List<SavedCaptionStyle>();
        foreach (var item in list ?? Array.Empty<SavedCaptionStyle>())
        {
            if (item is null || item.Name is null) continue;
            var name = new string(item.Name.Where(c => !char.IsControl(c)).ToArray()).Trim();
            if (name.Length == 0 || name.Length > MaxName || result.Any(r => r.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) continue;
            result.Add(new() { Name = name, Style = (item.Style ?? new()).Normalized() });
            if (result.Count >= MaxStyles) break;
        }
        return result;
    }
}

/// <summary>What the clip does with subtitles. Position is the middle of the caption block as a share of the visible picture (0.5, 0.5 = the centre).</summary>
public sealed class ClipSubtitles
{
    public ClipSubtitleMode Mode { get; init; } = ClipSubtitleMode.Off;
    /// <summary>The language code of the track (en, ar, en-orig).</summary>
    public string Language { get; init; } = "";
    public bool Auto { get; init; }
    public CaptionStyle Style { get; init; } = new();
    public double X { get; init; } = 0.5;
    public double Y { get; init; } = 0.5;
    /// <summary>Soft track only: keep it in a Matroska file instead of an MP4 file.</summary>
    public bool Mkv { get; init; }

    [JsonIgnore] public bool IsOn => Mode != ClipSubtitleMode.Off;

    public string? Problem()
    {
        if (!Enum.IsDefined(Mode)) return "subs_mode";
        if (Mode == ClipSubtitleMode.Off) return null;
        if (!SubtitleRequest.SafeCode(Language)) return "subs_language";
        if (!double.IsFinite(X) || !double.IsFinite(Y) || X < 0 || X > 1 || Y < 0 || Y > 1) return "subs_position";
        return null;
    }
}
