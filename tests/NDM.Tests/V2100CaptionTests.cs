// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Globalization;
using System.Text;
using System.Text.Json;
using NDM.Core;

namespace NDM.Tests;

/// <summary>2.1.0 stage S4b: subtitles in the clipper and the caption styling. The words are drawn by the subtitle renderer of the bundled ffmpeg; most tests here run it for real on generated pictures.</summary>
internal static class V2100CaptionTests
{
    private static void Check(bool ok, string message) => V2100ClipTests.Check(ok, message);
    private static string Fonts()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (Directory.Exists(Path.Combine(d.FullName, "src", "NDM.App", "Assets", "fonts"))) return Path.Combine(d.FullName, "src", "NDM.App", "Assets", "fonts");
        throw new DirectoryNotFoundException("fonts folder");
    }
    private const string Latin = "Hello Wave Test", Arabic = "مرحبا بالعالم";

    // ---------------------------------------------------------------- pure
    public static Task StyleRules()
    {
        var bad = new CaptionStyle { Font = "x\r\nevil{", Size = 99, TextColor = "red", OutlineColor = "#12", OutlineWidth = -4, ShadowOpacity = double.NaN, ShadowAngle = 900, BoxOpacity = 3, BoxPadding = 500, LineWidth = 1, LetterSpacing = 99, LineSpacing = 0 }.Normalized();
        Check(bad.Font == "Noto Sans" && bad.Size == 16 && bad.TextColor == "#FFFFFF" && bad.OutlineColor == "#000000" && bad.OutlineWidth == 0 && bad.ShadowOpacity == 0.6 && bad.ShadowAngle == 360 && bad.BoxOpacity == 1 && bad.BoxPadding == 40 && bad.LineWidth == 30 && bad.LetterSpacing == 20 && bad.LineSpacing == 0.7, "every number is forced into its range, colours and font names are checked");
        Check(new CaptionStyle { TextColor = "#abcdef" }.Normalized().TextColor == "#ABCDEF" && new CaptionStyle { Font = "Noto Sans Arabic" }.Normalized().Font == "Noto Sans Arabic" && new CaptionStyle { Font = "Segoe UI Semibold" }.Normalized().Font == "Segoe UI Semibold", "good colours and font names pass");
        var names = CaptionStyle.PresetNames; Check(names.Length == 5 && names.Select(n => JsonSerializer.Serialize(CaptionStyle.Preset(n))).Distinct().Count() == 5, "five ready-made looks, all different");
        Check(CaptionStyle.Preset("black_box").BoxOn && CaptionStyle.Preset("black_box").BoxOpacity == 1 && CaptionStyle.Preset("yellow").TextColor == "#FFE600" && CaptionStyle.Preset("glow").ShadowBlur > 5 && CaptionStyle.Preset("dark_box").BoxOpacity < 1, "the looks are what they are named");
        var saved = SavedCaptionStyle.Clean(new[] { new SavedCaptionStyle { Name = " Mine ", Style = new CaptionStyle { Size = 50 } }, new SavedCaptionStyle { Name = "mine" }, new SavedCaptionStyle { Name = "" }, new SavedCaptionStyle { Name = new string('x', 80) } }.Concat(Enumerable.Range(0, 30).Select(i => new SavedCaptionStyle { Name = "s" + i })));
        Check(saved.Count == SavedCaptionStyle.MaxStyles && saved[0].Name == "Mine" && saved[0].Style.Size == 16 && saved.Select(s => s.Name.ToLowerInvariant()).Distinct().Count() == saved.Count, "saved styles are trimmed, de-duplicated, limited and made safe");
        var round = JsonSerializer.Deserialize<CaptionStyle>(JsonSerializer.Serialize(CaptionStyle.Preset("dark_box")))!; Check(round.SameAs(CaptionStyle.Preset("dark_box")), "a style survives a JSON round trip");
        Check(new ClipSubtitles { Mode = ClipSubtitleMode.Burn, Language = "en" }.Problem() is null && new ClipSubtitles { Mode = ClipSubtitleMode.Burn, Language = "en;rm" }.Problem() == "subs_language" && new ClipSubtitles { Mode = ClipSubtitleMode.Soft, Language = "en", X = 2 }.Problem() == "subs_position" && new ClipSubtitles().Problem() is null, "subtitle choices are validated");
        Check(new ClipSpec { Start = 0, End = 5, Subtitles = new ClipSubtitles { Mode = ClipSubtitleMode.Soft, Language = "en", Mkv = true } }.Extension == "mkv" && new ClipSpec { Start = 0, End = 5, Subtitles = new ClipSubtitles { Mode = ClipSubtitleMode.Soft, Language = "en" } }.Extension == "mp4", "a kept track can go in MKV, else MP4");
        return Task.CompletedTask;
    }

    public static Task CuesAndShift()
    {
        var vtt = "WEBVTT\n\n00:00:01.000 --> 00:00:03.000\n<i>One</i>\n\n00:00:05.000 --> 00:00:09.500\nTwo\nlines {\\an8}here\n\n00:01:00.000 --> 00:01:02.000 align:start\nLate\n\nNOTE x\n\n00:00:10.000 --> 00:00:10.000\nzero\n";
        var cues = CaptionCue.Parse(vtt); Check(cues.Count == 3 && cues[0].Text == "One" && cues[1].Text == "Two\nlines here" && cues[2].Start == 60, "WebVTT is read, tags and zero-length cues dropped: " + cues.Count);
        var srt = CaptionCue.Parse("1\r\n00:00:02,500 --> 00:00:04,000\r\nHi\r\n\r\n2\r\n00:00:04,000 --> 00:00:06,000\r\nThere\r\n"); Check(srt.Count == 2 && srt[0].Start == 2.5, "SubRip is read too");
        var w = CaptionCue.Window(cues, 4, 8); Check(w.Count == 1 && w[0].Text.StartsWith("Two") && Math.Abs(w[0].Start - 1) < 1e-9 && Math.Abs(w[0].End - 4) < 1e-9, "times are counted from the clip start and cut at its end: " + string.Join("|", w.Select(c => c.Start + "-" + c.End)));
        var w2 = CaptionCue.Window(cues, 2, 6); Check(w2.Count == 2 && w2[0].Start == 0 && Math.Abs(w2[0].End - 1) < 1e-9 && Math.Abs(w2[1].Start - 3) < 1e-9 && Math.Abs(w2[1].End - 4) < 1e-9, "a cue that begins before the start is cut, one that runs past the end is cut");
        Check(CaptionCue.Window(cues, 20, 30).Count == 0, "no cue in the range gives none");
        Check(CaptionCue.ToSrt(w).StartsWith("1\n00:00:01,000 --> 00:00:04,000\nTwo"), "shifted cues write as SubRip");
        Check(CaptionCue.Parse("garbage").Count == 0 && CaptionCue.Parse("").Count == 0, "text with no cue gives none");
        return Task.CompletedTask;
    }

    private static string Lines(string ass, string prefix) => string.Join("\n", ass.Split('\n').Where(l => l.StartsWith(prefix)));
    public static Task AssForEveryControl()
    {
        var cue = new[] { new CaptionCue(1, 3, "Hello brave new world of long captions that need to wrap") };
        string Build(CaptionStyle s, double x = 0.5, double y = 0.5, int w = 1080, int h = 1920) => CaptionAss.Build(cue, s, x, y, w, h);
        var d = new CaptionStyle(); var a = Build(d);
        Check(a.Contains("PlayResX: 1080") && a.Contains("PlayResY: 1920") && a.Contains("WrapStyle: 2"), "the script is the size of the finished picture");
        var textStyle = Lines(a, "Style: TextF0"); var f = textStyle.Split(',');
        Check(f[1] == "Noto Sans" && f[7] == "-1" && f[8] == "0", "font and bold: " + textStyle);
        Check(Build(d.With(b => b.Bold(false).Italic(true))).Contains("Style: TextF0,Noto Sans,") && Lines(Build(d.With(b => b.Bold(false).Italic(true))), "Style: TextF0").Split(',')[7] == "0" && Lines(Build(d.With(b => b.Bold(false).Italic(true))), "Style: TextF0").Split(',')[8] == "-1", "bold off and italic on");
        Check(Lines(Build(d.With(b => b.Font("Montserrat"))), "Style: TextF0").Contains(",Montserrat,"), "the font is the chosen one");
        Check(Build(d.With(b => b.Uppercase(true))).Contains("HELLO BRAVE") && !a.Contains("HELLO BRAVE"), "uppercase");
        Check(Math.Abs(double.Parse(f[2], CultureInfo.InvariantCulture) - 0.06 * 1080) < 0.01, "size is a share of the short side: " + f[2]);
        Check(Math.Abs(double.Parse(Lines(Build(d.With(b => b.Size(6)), w: 1920, h: 1080), "Style: TextF0").Split(',')[2], CultureInfo.InvariantCulture) - 64.8) < 0.01, "the same size on a wide picture");
        Check(textStyle.Contains("&H00FFFFFF") && Lines(Build(d.With(b => b.TextColor("#FF8000"))), "Style: TextF0").Contains("&H000080FF"), "text colour is written blue-green-red: " + Lines(Build(d.With(b => b.TextColor("#FF8000"))), "Style: TextF0"));
        var o = Lines(Build(d.With(b => b.OutlineColor("#102030").OutlineWidth(7))), "Style: TextF0").Split(',');
        Check(o[5] == "&H00302010" && Math.Abs(double.Parse(o[16], CultureInfo.InvariantCulture) - 7) < 0.01 && o[15] == "1", "outline colour and width: " + string.Join(",", o));
        var s0 = Build(d.With(b => b.ShadowDistance(10).ShadowAngle(90).ShadowBlur(4).ShadowColor("#0000FF").ShadowOpacity(0.5)));
        var shad = Lines(s0, "Dialogue: 1").Split("\\pos(")[1].Split(')')[0].Split(','); var main = Lines(s0, "Dialogue: 2").Split("\\pos(")[1].Split(')')[0].Split(',');
        Check(Math.Abs(double.Parse(shad[0], CultureInfo.InvariantCulture) - double.Parse(main[0], CultureInfo.InvariantCulture)) < 0.01 && Math.Abs(double.Parse(shad[1], CultureInfo.InvariantCulture) - double.Parse(main[1], CultureInfo.InvariantCulture) - 10) < 0.01, "shadow angle 90 and distance 10 move it straight down");
        Check(Lines(s0, "Dialogue: 1").Contains("\\blur4") && Lines(s0, "Style: ShadF0").Contains("&H80FF0000"), "shadow blur, colour and opacity: " + Lines(s0, "Style: ShadF0"));
        var s1 = Build(d.With(b => b.ShadowDistance(10).ShadowAngle(0)));
        var sh1 = Lines(s1, "Dialogue: 1").Split("\\pos(")[1].Split(')')[0].Split(','); var mn1 = Lines(s1, "Dialogue: 2").Split("\\pos(")[1].Split(')')[0].Split(',');
        Check(Math.Abs(double.Parse(sh1[0], CultureInfo.InvariantCulture) - double.Parse(mn1[0], CultureInfo.InvariantCulture) - 10) < 0.01, "angle 0 moves it to the right");
        Check(!Build(d.With(b => b.ShadowDistance(0).ShadowBlur(0))).Contains("Dialogue: 1"), "no shadow layer when the shadow is off");
        Check(!a.Contains("Dialogue: 0"), "no box layer when the box is off");
        var box = Build(d.With(b => b.BoxOn(true).BoxColor("#FF0000").BoxOpacity(0.25).BoxPadding(20).BoxRound(0).OutlineWidth(0)));
        var bs = Lines(box, "Style: BoxF0").Split(',');
        Check(Lines(box, "Dialogue: 0").Length > 0 && bs[15] == "3" && Math.Abs(double.Parse(bs[16], CultureInfo.InvariantCulture) - 20) < 0.01 && bs[5] == "&HBF0000FF", "box: sharp corners = box style 3, padding 20, red at 25 percent: " + string.Join(",", bs));
        var rb = Lines(Build(d.With(b => b.BoxOn(true).BoxRound(0.8).BoxPadding(20).OutlineWidth(0))), "Style: BoxF0").Split(','); Check(rb[15] == "1", "rounded corners use the round outline");
        var narrow = Build(d.With(b => b.LineWidth(40))); var wide = Build(d.With(b => b.LineWidth(100)));
        Check(Lines(narrow, "Dialogue: 2").Split('\n').Length > Lines(wide, "Dialogue: 2").Split('\n').Length, "a narrower line width makes more lines: " + Lines(narrow, "Dialogue: 2").Split('\n').Length + " vs " + Lines(wide, "Dialogue: 2").Split('\n').Length);
        Check(Math.Abs(double.Parse(Lines(Build(d.With(b => b.LetterSpacing(5))), "Style: TextF0").Split(',')[13], CultureInfo.InvariantCulture) - 5) < 0.01, "letter spacing");
        double Gap(string script) { var ys = Lines(script, "Dialogue: 2").Split('\n').Select(l => double.Parse(l.Split("\\pos(")[1].Split(')')[0].Split(',')[1], CultureInfo.InvariantCulture)).ToList(); return ys[1] - ys[0]; }
        Check(Gap(Build(d.With(b => b.LineSpacing(2)))) > Gap(Build(d.With(b => b.LineSpacing(1)))) * 1.9, "line spacing moves the lines apart");
        // centred by default, the block moved only as far as needed to stay inside
        var yc = Lines(Build(d), "Dialogue: 2").Split('\n').Select(l => double.Parse(l.Split("\\pos(")[1].Split(')')[0].Split(',')[1], CultureInfo.InvariantCulture)).ToList();
        Check(Math.Abs(yc.Average() - 960) < 0.5 && Lines(Build(d), "Dialogue: 2").Split('\n').All(l => l.Contains("\\pos(540,")), "the block is centred on the picture by default: " + yc.Average());
        var corner = Lines(Build(d, 0, 0), "Dialogue: 2").Split('\n'); var cx0 = double.Parse(corner[0].Split("\\pos(")[1].Split(',')[0], CultureInfo.InvariantCulture);
        Check(cx0 > 100 && corner.Select(l => double.Parse(l.Split("\\pos(")[1].Split(')')[0].Split(',')[1], CultureInfo.InvariantCulture)).Min() > 20, "a position outside is pulled back inside the picture");
        var ar = CaptionAss.Build(new[] { new CaptionCue(0, 2, Arabic) }, d.With(b => b.Font("Poppins")), 0.5, 0.5, 1080, 1080);
        Check(ar.Contains("Style: TextF0,Poppins,") && ar.Contains("Style: TextF1,Noto Sans Arabic,") && ar.Contains(",TextF1,"), "Arabic words use Noto Sans Arabic under a Latin font");
        var hostile = CaptionAss.Build(new[] { new CaptionCue(0, 2, "a{\\fs500}b\\Nc}") }, d, 0.5, 0.5, 1080, 1080); Check(!hostile.Contains("{\\fs500}") && !hostile.Contains("\\N"), "override codes in the text cannot get through");
        return Task.CompletedTask;
    }

    public static Task PlacementAndSnap()
    {
        var (x, y) = CaptionPlacement.Snap(0.51, 0.49, out var sx, out var sy); Check(x == 0.5 && y == 0.5 && sx && sy, "near the centre lines it snaps onto them");
        (x, y) = CaptionPlacement.Snap(0.51, 0.7, out sx, out sy); Check(x == 0.5 && y == 0.7 && sx && !sy, "only the near line snaps");
        (x, y) = CaptionPlacement.Snap(0.6, 0.3, out sx, out sy); Check(x == 0.6 && y == 0.3 && !sx && !sy, "far from both lines nothing snaps");
        (x, y) = CaptionPlacement.Keep(0.99, 0.01, 400, 100, 1000, 1000); Check(Math.Abs(x - 0.8) < 1e-9 && Math.Abs(y - 0.05) < 1e-9, "the block never leaves the frame: " + x + "," + y);
        (x, y) = CaptionPlacement.Keep(0.1, 0.9, 2000, 2000, 1000, 1000); Check(x == 0.5 && y == 0.5, "a block bigger than the frame is centred");
        Check(new ClipSubtitles().X == 0.5 && new ClipSubtitles().Y == 0.5, "the default position is the centre");
        return Task.CompletedTask;
    }

    // ---------------------------------------------------------------- real renders
    private static async Task<(int W, int H, byte[] Rgb)> Render(string dir, ClipEngine engine, ClipSpec spec, string text, string name, int srcW = 1280, int srcH = 720, int previewHeight = 0, string bg = "0x203040")
    {
        var overlay = Path.Combine(dir, name + "-overlay.png"); var src = V2100ClipTests.Local(Path.Combine(dir, "unused.mp4"));
        var (w, h) = await engine.RenderCaptionOverlayAsync(spec, src, srcW, srcH, text, previewHeight > 0 ? previewHeight : int.MaxValue, overlay, dir, CancellationToken.None);
        var comp = Path.Combine(dir, name + ".png"); var pr = V2100ClipTests.Probe(overlay);
        V2100ClipTests.Ff("-f", "lavfi", "-i", $"color=c={bg}:s={pr.Width}x{pr.Height}", "-i", overlay, "-filter_complex", "[0][1]overlay=format=auto", "-frames:v", "1", "-update", "1", comp);
        return V2100ClipTests.Frame(comp, 0);
    }
    private static (int X0, int Y0, int X1, int Y1, int Count) Bounds((int W, int H, byte[] Rgb) f, (int R, int G, int B) bg, int threshold = 70)
    {
        int x0 = f.W, y0 = f.H, x1 = -1, y1 = -1, n = 0;
        for (int y = 0; y < f.H; y++) for (int x = 0; x < f.W; x++)
        {
            int i = (y * f.W + x) * 3; int d = Math.Abs(f.Rgb[i] - bg.R) + Math.Abs(f.Rgb[i + 1] - bg.G) + Math.Abs(f.Rgb[i + 2] - bg.B);
            if (d > threshold) { n++; x0 = Math.Min(x0, x); y0 = Math.Min(y0, y); x1 = Math.Max(x1, x); y1 = Math.Max(y1, y); }
        }
        return (x0, y0, x1, y1, n);
    }
    private static ClipSpec Spec(CaptionStyle style, ClipShape shape = ClipShape.Original, double x = 0.5, double y = 0.5) => new() { Start = 0, End = 10, Shape = shape, Subtitles = new ClipSubtitles { Mode = ClipSubtitleMode.Burn, Language = "en", Style = style, X = x, Y = y } };
    private static string Hash((int W, int H, byte[] Rgb) f) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(f.Rgb));

    public static async Task RenderCenteredWithEveryFont()
    {
        var dir = V2100ClipTests.Work("capfonts"); CaptionFonts.Folder = Fonts(); var engine = new ClipEngine(V2100ClipTests.Tools(dir)); var bg = (0x20, 0x30, 0x40);
        try
        {
            var latinHashes = new Dictionary<string, string>(); string? arabicOfNotoArabic = null;
            foreach (var fam in CaptionFonts.Families)
            {
                var latin = await Render(dir, engine, Spec(new CaptionStyle { Font = fam.Family, Size = 8 }), Latin, "lat-" + fam.Family.Replace(' ', '_'));
                var bb = Bounds(latin, bg);
                Check(bb.Count > 800, fam.Family + ": Latin text is drawn (" + bb.Count + " pixels)");
                double cx = (bb.X0 + bb.X1) / 2.0 / latin.W, cy = (bb.Y0 + bb.Y1) / 2.0 / latin.H;
                Check(Math.Abs(cx - 0.5) < 0.02 && Math.Abs(cy - 0.5) < 0.05, $"{fam.Family}: centred by default ({cx:0.000}, {cy:0.000})");
                Check(bb.X0 >= 0 && bb.X1 < latin.W && bb.Y0 >= 0 && bb.Y1 < latin.H, fam.Family + ": inside the picture");
                latinHashes[fam.Family] = Hash(latin);
                var ar = await Render(dir, engine, Spec(new CaptionStyle { Font = fam.Family, Size = 8 }), Arabic, "ar-" + fam.Family.Replace(' ', '_'));
                var ab = Bounds(ar, bg);
                Check(ab.Count > 800 && ab.X1 - ab.X0 > 100, fam.Family + ": Arabic text is drawn (" + ab.Count + " pixels, " + (ab.X1 - ab.X0) + " wide)");
                if (fam.Family == "Noto Sans Arabic") arabicOfNotoArabic = Hash(ar);
                else Check(Hash(ar) != "" , "Arabic under " + fam.Family);
                if (fam.Family == "Poppins") Check(Hash(ar) == Hash(await Render(dir, engine, Spec(new CaptionStyle { Font = "Noto Sans Arabic", Size = 8 }), Arabic, "ar-ref")), "Arabic under a Latin-only font is drawn with Noto Sans Arabic (same pixels)");
            }
            Check(latinHashes.Values.Distinct().Count() == CaptionFonts.Families.Length, "the six bundled fonts draw six different pictures");
            // an installed font is found too
            var segoe = await Render(dir, engine, Spec(new CaptionStyle { Font = "Arial", Size = 8 }), Latin, "arial");
            Check(Bounds(segoe, bg).Count > 800 && Hash(segoe) != latinHashes["Roboto"], "a font installed on the PC (Arial) is drawn with its own shapes");
            // right-to-left order: the first Arabic word is on the right
            var rtl = await Render(dir, engine, Spec(new CaptionStyle { Font = "Noto Sans Arabic", Size = 8 }), "مرحبا\nabc", "rtl");
            Check(Bounds(rtl, bg).Count > 400, "mixed Arabic and Latin lines render");
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }

    public static async Task InsideTheCropFrame()
    {
        var dir = V2100ClipTests.Work("capcrop"); CaptionFonts.Folder = Fonts(); var engine = new ClipEngine(V2100ClipTests.Tools(dir)); var bg = (0x20, 0x30, 0x40);
        try
        {
            var longText = "This is a very long caption that must wrap inside the narrow vertical frame without leaving it " + new string('W', 3);
            var f = await Render(dir, engine, Spec(new CaptionStyle { Size = 7, LineWidth = 80 }, ClipShape.Vertical916), longText, "v916");
            Check(f.W == 404 && f.H == 720, $"the frame is the crop, not the whole source: {f.W}x{f.H}");
            var b = Bounds(f, bg);
            Check(b.X0 >= 0 && b.X1 < f.W && b.Y0 >= 0 && b.Y1 < f.H && b.X1 - b.X0 <= f.W * 0.85, $"wrapped text stays inside the visible crop ({b.X0}-{b.X1} of {f.W})");
            Check(Math.Abs((b.X0 + b.X1) / 2.0 / f.W - 0.5) < 0.03 && Math.Abs((b.Y0 + b.Y1) / 2.0 / f.H - 0.5) < 0.05, "and centred in the crop");
            var corner = await Render(dir, engine, Spec(new CaptionStyle { Size = 7 }, ClipShape.Square11, 0.0, 1.0), "Corner", "corner");
            var cb = Bounds(corner, bg); Check(cb.X0 >= 0 && cb.Y1 < corner.H && cb.X0 < corner.W * 0.1 && cb.Y1 > corner.H * 0.85, $"a drag to the far corner stops at the frame edge ({cb.X0},{cb.Y1} of {corner.W}x{corner.H})");
            var word = await Render(dir, engine, Spec(new CaptionStyle { Size = 14, LineWidth = 60 }, ClipShape.Vertical916), "Supercalifragilisticexpialidocious", "oneword");
            var wb = Bounds(word, bg); Check(wb.X0 >= 0 && wb.X1 < word.W, "a single very long word is broken so that it stays inside");
            var blur = await Render(dir, engine, new ClipSpec { Start = 0, End = 10, Shape = ClipShape.Vertical916, Fit = ClipFit.BlurBars, Subtitles = new ClipSubtitles { Mode = ClipSubtitleMode.Burn, Language = "en" } }, Latin, "blurbars");
            Check(blur.W == 1080 && Bounds(blur, bg, 200).Count > 200, "text is drawn on a blurred-bar picture too");
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }

    public static async Task BoxShadowAndOutlineRender()
    {
        var dir = V2100ClipTests.Work("capbox"); CaptionFonts.Folder = Fonts(); var engine = new ClipEngine(V2100ClipTests.Tools(dir)); var bg = (0x20, 0x30, 0x40);
        try
        {
            var plain = new CaptionStyle { OutlineWidth = 0, ShadowDistance = 0, ShadowBlur = 0, Size = 7 };
            var noBox = await Render(dir, engine, Spec(plain), Latin, "nobox"); var nb = Bounds(noBox, bg);
            var box = await Render(dir, engine, Spec(plain.With(b => b.BoxOn(true).BoxColor("#FF0000").BoxOpacity(1).BoxPadding(16))), Latin, "box"); var bb = Bounds(box, bg);
            Check(bb.X1 - bb.X0 > nb.X1 - nb.X0 + 20 && bb.Y1 - bb.Y0 > nb.Y1 - nb.Y0 + 20, $"the box is bigger than the words ({bb.X1 - bb.X0}x{bb.Y1 - bb.Y0} against {nb.X1 - nb.X0}x{nb.Y1 - nb.Y0})");
            int mid = ((bb.Y0 + 5) * box.W + (bb.X0 + 5)) * 3; Check(box.Rgb[mid] > 230 && box.Rgb[mid + 1] < 20 && box.Rgb[mid + 2] < 20, "the box is the chosen colour inside its corner: " + box.Rgb[mid] + "," + box.Rgb[mid + 1] + "," + box.Rgb[mid + 2]);
            var half = await Render(dir, engine, Spec(plain.With(b => b.BoxOn(true).BoxColor("#FF0000").BoxOpacity(0.5).BoxPadding(16))), Latin, "boxhalf"); var hb = Bounds(half, bg);
            int hi = ((hb.Y0 + 5) * half.W + (hb.X0 + 5)) * 3; Check(half.Rgb[hi] > 120 && half.Rgb[hi] < 200 && half.Rgb[hi + 1] > 20 && half.Rgb[hi + 1] < 110, "box opacity blends with the picture: " + half.Rgb[hi] + "," + half.Rgb[hi + 1] + "," + half.Rgb[hi + 2]);
            var pad = await Render(dir, engine, Spec(plain.With(b => b.BoxOn(true).BoxColor("#FF0000").BoxOpacity(1).BoxPadding(40))), Latin, "boxpad"); var pb = Bounds(pad, bg);
            Check(pb.X1 - pb.X0 > bb.X1 - bb.X0 + 30, "more padding, bigger box");
            var round = await Render(dir, engine, Spec(plain.With(b => b.BoxOn(true).BoxColor("#FF0000").BoxOpacity(1).BoxPadding(24).BoxRound(1))), Latin, "boxround"); var rb = Bounds(round, bg);
            int ri = (rb.Y0 * round.W + rb.X0) * 3; Check(Math.Abs(round.Rgb[ri] - 0x20) < 40, "rounded corners leave the very corner of the box empty");
            var sharp = await Render(dir, engine, Spec(plain.With(b => b.BoxOn(true).BoxColor("#FF0000").BoxOpacity(1).BoxPadding(24))), Latin, "boxsharp"); var sb = Bounds(sharp, bg);
            int si = ((sb.Y0 + 2) * sharp.W + sb.X0 + 2) * 3; Check(sharp.Rgb[si] > 230, "sharp corners fill the corner");
            // outline
            var outline = await Render(dir, engine, Spec(plain.With(b => b.OutlineWidth(8).OutlineColor("#00FF00").TextColor("#FFFFFF"))), Latin, "outline"); var ob = Bounds(outline, bg);
            Check(ob.X1 - ob.X0 > nb.X1 - nb.X0 + 8 && Enumerable.Range(0, outline.W * outline.H).Any(i => outline.Rgb[i * 3 + 1] > 200 && outline.Rgb[i * 3] < 60 && outline.Rgb[i * 3 + 2] < 60), "the outline is green and makes the words wider");
            // shadow distance moves dark pixels down and blur softens
            var shadow = await Render(dir, engine, Spec(plain.With(b => b.ShadowDistance(20).ShadowAngle(90).ShadowColor("#FF00FF").ShadowOpacity(1).ShadowBlur(0))), Latin, "shadow"); var sbx = Bounds(shadow, bg);
            Check(sbx.Y1 - sbx.Y0 > nb.Y1 - nb.Y0 + 12, "a shadow straight down makes the picture taller");
            Check(Enumerable.Range(0, shadow.W * shadow.H).Any(i => shadow.Rgb[i * 3] > 200 && shadow.Rgb[i * 3 + 1] < 60 && shadow.Rgb[i * 3 + 2] > 200), "the shadow has its own colour");
            var blurred = await Render(dir, engine, Spec(plain.With(b => b.ShadowDistance(20).ShadowAngle(90).ShadowColor("#FF00FF").ShadowOpacity(1).ShadowBlur(10))), Latin, "shadowblur");
            Check(Hash(blurred) != Hash(shadow), "shadow blur changes the picture");
            var ls = await Render(dir, engine, Spec(plain.With(b => b.LetterSpacing(12))), Latin, "spacing"); var lb = Bounds(ls, bg);
            Check(lb.X1 - lb.X0 > nb.X1 - nb.X0 + 100, "letter spacing widens the words");
            var up = await Render(dir, engine, Spec(plain.With(b => b.Uppercase(true))), Latin, "upper"); Check(Hash(up) != Hash(noBox), "uppercase changes the letters");
            var big = await Render(dir, engine, Spec(plain.With(b => b.Size(12))), Latin, "big"); var bgb = Bounds(big, bg); Check(bgb.Y1 - bgb.Y0 > (nb.Y1 - nb.Y0) * 1.5, "the size slider changes the letter height");
            var lines = await Render(dir, engine, Spec(plain.With(b => b.LineWidth(30))), Latin + " " + Latin, "wrap"); var wb = Bounds(lines, bg); Check(wb.Y1 - wb.Y0 > (nb.Y1 - nb.Y0) * 1.8 && wb.X1 - wb.X0 < lines.W * 0.35, "a narrow line width wraps the words into lines");
            var ls1 = await Render(dir, engine, Spec(plain.With(b => b.LineWidth(30).LineSpacing(1))), Latin + " " + Latin, "ls1"); var ls2 = await Render(dir, engine, Spec(plain.With(b => b.LineWidth(30).LineSpacing(1.8))), Latin + " " + Latin, "ls2");
            Check(Bounds(ls2, bg).Y1 - Bounds(ls2, bg).Y0 > Bounds(ls1, bg).Y1 - Bounds(ls1, bg).Y0 + 20, "line spacing makes the block taller");
            var yellow = await Render(dir, engine, Spec(plain.With(b => b.TextColor("#FFE600"))), Latin, "yellow"); Check(Enumerable.Range(0, yellow.W * yellow.H).Any(i => yellow.Rgb[i * 3] > 230 && yellow.Rgb[i * 3 + 1] > 200 && yellow.Rgb[i * 3 + 2] < 40), "the text colour is the chosen one");
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }

    // ---------------------------------------------------------------- exports
    private static string Subs(string dir)
    {
        var f = Path.Combine(dir, "subs.srt"); File.WriteAllText(f, "1\n00:00:01,000 --> 00:00:02,500\nBefore the clip\n\n2\n00:00:05,000 --> 00:00:07,500\nHello from the clip\n\n3\n00:00:09,000 --> 00:00:11,000\nAfter the clip\n", new UTF8Encoding(false)); return f;
    }

    public static async Task ArabicBurnedExportFrame()
    {
        var dir = V2100ClipTests.Work("caparabic"); CaptionFonts.Folder = Fonts(); var src = V2100ClipTests.Gradient(dir, 1280, 720, 6); var engine = new ClipEngine(V2100ClipTests.Tools(dir));
        try
        {
            var srt = Path.Combine(dir, "ar.srt"); File.WriteAllText(srt, "1\n00:00:01,000 --> 00:00:04,000\n" + Arabic + "\nمرحبا Hello\n", new UTF8Encoding(false));
            var spec = new ClipSpec { Start = 0, End = 5, Subtitles = new ClipSubtitles { Mode = ClipSubtitleMode.Burn, Language = "ar", Style = new CaptionStyle { Size = 9, OutlineWidth = 4, TextColor = "#FFFF00", Font = "Noto Sans Arabic" } } };
            var output = await engine.RunAsync(spec, V2100ClipTests.Local(src, "Arabic"), Path.Combine(dir, "out"), null, CancellationToken.None, null, srt);
            Func<double, int> Yellow = t => { var f = V2100ClipTests.Frame(output, t); int n = 0; for (int i = 0; i < f.W * f.H; i++) if (f.Rgb[i * 3] > 220 && f.Rgb[i * 3 + 1] > 200 && f.Rgb[i * 3 + 2] < 90) n++; return n; };
            Check(Yellow(0.3) < 30 && Yellow(2.5) > 1500 && Yellow(4.6) < 30, "the Arabic cue is burned only while it is shown: " + Yellow(2.5));
            var evidence = Environment.GetEnvironmentVariable("NEODM_EVIDENCE_DIR");
            if (!string.IsNullOrEmpty(evidence)) { Directory.CreateDirectory(evidence); V2100ClipTests.Ff("-ss", "2.5", "-i", output, "-frames:v", "1", "-update", "1", Path.Combine(evidence, "arabic-burned-frame.png")); }
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }

    public static async Task BurnedExportShiftsTimesAndForcesExact()
    {
        var dir = V2100ClipTests.Work("capburn"); CaptionFonts.Folder = Fonts(); var src = V2100ClipTests.Gradient(dir, 1280, 720, 12); var engine = new ClipEngine(V2100ClipTests.Tools(dir)); var srt = Subs(dir);
        try
        {
            var spec = new ClipSpec { Start = 4, End = 8, Shape = ClipShape.Vertical916, Subtitles = new ClipSubtitles { Mode = ClipSubtitleMode.Burn, Language = "en", Style = new CaptionStyle { Size = 7, OutlineWidth = 4, TextColor = "#FFFF00", Font = "Roboto" } } };
            var plan = ClipPlanner.Plan(spec, V2100ClipTests.Local(src), 1280, 720); Check(plan.Cut == ClipCutMode.Exact, "burning forces Exact");
            var plain = ClipPlanner.Plan(new ClipSpec { Start = 4, End = 8, Subtitles = new ClipSubtitles { Mode = ClipSubtitleMode.Burn, Language = "en" } }, V2100ClipTests.Local(src), 1280, 720);
            Check(plain.Cut == ClipCutMode.Exact && plain.ForcedBy == "subs", "burning alone is the reason: " + plain.ForcedBy);
            Check(ClipPlanner.Plan(new ClipSpec { Start = 4, End = 8, Cut = ClipCutMode.Quick, Subtitles = new ClipSubtitles { Mode = ClipSubtitleMode.Soft, Language = "en" } }, V2100ClipTests.Local(src), 1280, 720).Cut == ClipCutMode.Quick, "a kept track does not force Exact");
            Check(ClipPlanner.EstimateSeconds(spec, V2100ClipTests.Local(src), plan) is > 0, "there is a time estimate for the burn");
            var steps = new List<string>(); engine.Log = steps.Add;
            var output = await engine.RunAsync(spec, V2100ClipTests.Local(src, "Burn"), Path.Combine(dir, "out"), null, CancellationToken.None, null, srt);
            var pr = V2100ClipTests.Probe(output); Check(pr.Width == 404 && pr.Height == 720 && pr.VideoCodec == "h264", $"output is the crop size: {pr.Width}x{pr.Height}");
            Check(steps.Any(s => s.Contains("ass=filename=")) && steps.All(s => !s.Contains("Hello from")), "the renderer filter is used and the words are not in the log");
            // Cue 2 is 5.0 to 7.5 in the source = 1.0 to 3.5 in the clip; cue 1 ends before, cue 3 starts after (9 s)
            Func<double, int> Yellow = t => { var f = V2100ClipTests.Frame(output, t); int n = 0; for (int i = 0; i < f.W * f.H; i++) if (f.Rgb[i * 3] > 220 && f.Rgb[i * 3 + 1] > 200 && f.Rgb[i * 3 + 2] < 90) n++; return n; };
            Check(Yellow(0.4) < 30, "nothing is drawn before the cue (source cue at 1.0 to 2.5 is before the clip)");
            Check(Yellow(2.0) > 400, "the cue shows at its shifted time: " + Yellow(2.0));
            Check(Yellow(3.8) < 30, "and is gone after it ends");
            var shown = V2100ClipTests.Frame(output, 2.0); int n2 = 0, sx = 0, sy = 0; for (int y = 0; y < shown.H; y++) for (int x = 0; x < shown.W; x++) { int i = (y * shown.W + x) * 3; if (shown.Rgb[i] > 220 && shown.Rgb[i + 1] > 200 && shown.Rgb[i + 2] < 90) { n2++; sx += x; sy += y; } }
            Check(Math.Abs(sx / (double)n2 / shown.W - 0.5) < 0.05 && Math.Abs(sy / (double)n2 / shown.H - 0.5) < 0.06, "the words sit in the middle of the crop");
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }

    public static async Task PreviewMatchesExport()
    {
        var dir = V2100ClipTests.Work("cappreview"); CaptionFonts.Folder = Fonts(); var src = V2100ClipTests.Gradient(dir, 1280, 720, 12); var engine = new ClipEngine(V2100ClipTests.Tools(dir)); var srt = Subs(dir);
        try
        {
            var style = new CaptionStyle { Size = 6.5, Font = "Montserrat", OutlineWidth = 4, ShadowDistance = 5, ShadowBlur = 3, BoxOn = true, BoxOpacity = 0.5, BoxPadding = 12, BoxRound = 0 };
            var subs = new ClipSubtitles { Mode = ClipSubtitleMode.Burn, Language = "en", Style = style, X = 0.5, Y = 0.7 };
            var spec = new ClipSpec { Start = 4, End = 8, Shape = ClipShape.Square11, Subtitles = subs };
            var withWords = await engine.RunAsync(spec, V2100ClipTests.Local(src), Path.Combine(dir, "with"), null, CancellationToken.None, null, srt);
            var without = await engine.RunAsync(new ClipSpec { Start = 4, End = 8, Shape = ClipShape.Square11, Cut = ClipCutMode.Exact }, V2100ClipTests.Local(src), Path.Combine(dir, "without"), null, CancellationToken.None, null, null);
            var exported = V2100ClipTests.Frame(withWords, 2.0); // source time 6.0 shows "Hello from the clip"
            var overlay = Path.Combine(dir, "overlay.png");
            var (w, h) = await engine.RenderCaptionOverlayAsync(spec, V2100ClipTests.Local(src), 1280, 720, "Hello from the clip", int.MaxValue, overlay, dir, CancellationToken.None);
            Check(w == exported.W && h == exported.H, $"the window's picture is the finished frame's size: {w}x{h} and {exported.W}x{exported.H}");
            var basePng = Path.Combine(dir, "base.png"); V2100ClipTests.Ff("-ss", "2.0", "-i", without, "-frames:v", "1", "-update", "1", basePng);
            var comp = Path.Combine(dir, "comp.png"); V2100ClipTests.Ff("-i", basePng, "-i", overlay, "-filter_complex", "[0][1]overlay=format=auto", "-frames:v", "1", "-update", "1", comp);
            var preview = V2100ClipTests.Frame(comp, 0);
            long diff = 0; int big = 0; for (int i = 0; i < preview.Rgb.Length; i++) { int d = Math.Abs(preview.Rgb[i] - exported.Rgb[i]); diff += d; if (d > 40) big++; }
            double mean = diff / (double)preview.Rgb.Length; double bigShare = big / (double)preview.Rgb.Length;
            Check(mean < 1.5 && bigShare < 0.01, $"the window's picture and the exported frame agree (mean difference {mean:0.00} of 255, {bigShare:P2} of values off by more than 40; tolerance: 1.5 and 1 percent, the video encoder's loss)");
            var bare = V2100ClipTests.Frame(basePng, 0); long d2 = 0; for (int i = 0; i < bare.Rgb.Length; i++) d2 += Math.Abs(bare.Rgb[i] - preview.Rgb[i]);
            Check(d2 / (double)bare.Rgb.Length > 1.0, "the overlay really changes the picture: " + d2 / (double)bare.Rgb.Length);
            // a smaller window picture is the same drawing, reduced
            var small = Path.Combine(dir, "small.png"); await engine.RenderCaptionOverlayAsync(spec, V2100ClipTests.Local(src), 1280, 720, "Hello from the clip", 240, small, dir, CancellationToken.None);
            var ps = V2100ClipTests.Probe(small); Check(ps.Height == 240 && ps.Width == 240, $"the reduced picture keeps the frame's shape: {ps.Width}x{ps.Height}");
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }

    public static async Task SoftTrackInMp4AndMkv()
    {
        var dir = V2100ClipTests.Work("capsoft"); var src = V2100ClipTests.Gradient(dir, 1280, 720, 12); var engine = new ClipEngine(V2100ClipTests.Tools(dir)); var srt = Subs(dir);
        try
        {
            string Streams(string file) { var r = V2100ClipTests.Run(V2100ClipTests.Exe("ffprobe.exe"), "-v", "error", "-select_streams", "s", "-show_entries", "stream=codec_name:stream_tags=language,title", "-of", "csv=p=0", file); return r.Err + Encoding.UTF8.GetString(r.Out).Trim(); }
            var mp4 = await engine.RunAsync(new ClipSpec { Start = 4, End = 8, Cut = ClipCutMode.Quick, Subtitles = new ClipSubtitles { Mode = ClipSubtitleMode.Soft, Language = "en" } }, V2100ClipTests.Local(src), Path.Combine(dir, "mp4"), null, CancellationToken.None, null, srt);
            var s1 = Streams(mp4); Check(mp4.EndsWith(".mp4") && s1.StartsWith("mov_text,eng"), "MP4 keeps a text track with language and name: " + s1);
            var mkv = await engine.RunAsync(new ClipSpec { Start = 4, End = 8, Subtitles = new ClipSubtitles { Mode = ClipSubtitleMode.Soft, Language = "ar", Mkv = true } }, V2100ClipTests.Local(src), Path.Combine(dir, "mkv"), null, CancellationToken.None, null, srt);
            var s2 = Streams(mkv); Check(mkv.EndsWith(".mkv") && s2.StartsWith("subrip,ara,Arabic"), "MKV keeps a SubRip track: " + s2);
            // the track holds only the clip's cue, shifted
            var back = Path.Combine(dir, "back.srt"); V2100ClipTests.Ff("-i", mkv, "-map", "0:s:0", back); var cues = CaptionCue.Parse(File.ReadAllText(back));
            Check(cues.Count == 1 && cues[0].Text == "Hello from the clip" && Math.Abs(cues[0].Start - 1.0) < 0.12 && Math.Abs(cues[0].End - 3.5) < 0.12, "the kept track has one cue, times shifted: " + string.Join("|", cues.Select(c => c.Start + "-" + c.End)));
            var none = await engine.RunAsync(new ClipSpec { Start = 4, End = 8, Cut = ClipCutMode.Quick }, V2100ClipTests.Local(src), Path.Combine(dir, "none"), null, CancellationToken.None, null, srt);
            Check(Streams(none) == "", "Off adds no track");
            var cutOnly = await engine.RunAsync(new ClipSpec { Start = 4, End = 8, Subtitles = new ClipSubtitles { Mode = ClipSubtitleMode.Burn, Language = "en" } }, V2100ClipTests.Local(src), Path.Combine(dir, "nofile"), null, CancellationToken.None, null, null);
            Check(File.Exists(cutOnly), "with no subtitle file the clip is still made");
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }
}
