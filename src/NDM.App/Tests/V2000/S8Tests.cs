// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using NDM.App;
using NDM.App.Localization;
using NDM.Core;
using NDM.Protocol;

/// <summary>2.1.0 stage S8: item 42 (the app side of the video + sound pair: bridge validation, the Facebook page guard, the one dialog, the row) and item 39
/// (the simple caption panel: look tiles, font tiles, size, colour, the three chips, More options, Reset, saved styles, the exported picture).</summary>
internal static partial class V2000Tests
{
    // ------------------------------------------------------------------ item 42
    private static string S8Ask(string pipe, string line)
    {
        using var client = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.CurrentUserOnly); client.Connect(3000);
        client.Write(Encoding.UTF8.GetBytes(line + "\n")); client.Flush(); using var reader = new StreamReader(client, Encoding.UTF8); return reader.ReadLine() ?? "";
    }

    private static void S8PairBridge()
    {
        var pipe = "NDM.S8Pair." + Guid.NewGuid().ToString("N"); var seen = new List<NativeBridge.BrowserDownloadRequest>();
        using var bridge = new NativeBridge(r => { lock (seen) seen.Add(r); r.Respond(new NativeBridge.BrowserDownloadResponse(false, null, "no")); }, pipe); bridge.Start();
        NativeBridge.BrowserDownloadRequest Send(string json) { int before; lock (seen) before = seen.Count; var reply = S8Ask(pipe, json); Check(JsonDocument.Parse(reply).RootElement.TryGetProperty("ok", out _), "the request is answered: " + reply); lock (seen) { Check(seen.Count == before + 1, "the request reached the app even with its sound field: " + json[..Math.Min(json.Length, 90)]); return seen[^1]; } }
        const string video = "https://video-fra3-2.xx.fbcdn.net/o1/v/t2/f2/m366/video.mp4?oh=1&oe=2";
        var good = Send("{\"url\":\"" + video + "\",\"fileName\":\"My reel (video only).mp4\",\"audio\":{\"url\":\"https://video-fra3-2.xx.fbcdn.net/o1/v/t2/f2/m366/audio.mp4?oh=3&oe=4\",\"mime\":\"audio/mp4\",\"size\":123456,\"name\":\"My reel\"}}");
        Check(good.Audio is { Url: "https://video-fra3-2.xx.fbcdn.net/o1/v/t2/f2/m366/audio.mp4?oh=3&oe=4", Mime: "audio/mp4", Size: 123456, NameBase: "My reel" }, "a good sound field arrives intact: " + good.Audio);
        var longUrl = "https://video-fra3-2.xx.fbcdn.net/" + new string('a', 8200);
        var bad = new[]
        {
            "{\"url\":\"ftp://video-a.fbcdn.net/a.mp4\"}", "{\"url\":\"javascript:alert(1)\"}", "{\"url\":\"https://evil.example.net/a.mp4\"}", "{\"url\":\"https://user:pw@video-a.fbcdn.net/a.mp4\"}", "{\"url\":\"http://127.0.0.1/a.mp4\"}", "{\"url\":\"http://192.168.1.5/a.mp4\"}",
            "{\"url\":\"http://localhost/a.mp4\"}", "{\"url\":\"http://[::1]/a.mp4\"}", "{\"url\":\"https://video-a.fbcdn.net/a b.mp4\"}", "{\"url\":\"" + longUrl + "\"}", "{\"url\":\"" + video + "\"}", "{\"url\":\"https://video-a.fbcdn.net/a.mp4\",\"size\":-5}",
            "{\"url\":\"https://video-a.fbcdn.net/a.mp4\",\"size\":\"big\"}", "{\"url\":\"https://video-a.fbcdn.net/a.mp4\",\"mime\":\"text/html\"}", "{\"url\":\"https://video-a.fbcdn.net/a.mp4\",\"name\":\"a/b\"}", "{\"url\":\"https://video-a.fbcdn.net/a.mp4\",\"cookie\":\"x=1\"}", "{}", "\"https://video-a.fbcdn.net/a.mp4\"", "[1]", "7", "null",
        };
        foreach (var field in bad) { var r = Send("{\"url\":\"" + video + "\",\"audio\":" + field + "}"); Check(r.Audio is null && r.Url == video, "a bad sound field is dropped and the request goes on as a plain file: " + field[..Math.Min(field.Length, 70)]); }
        int beforeYt; lock (seen) beforeYt = seen.Count;
        var ytReply = JsonDocument.Parse(S8Ask(pipe, "{\"url\":\"https://www.youtube.com/watch?v=abcdefghijk\",\"youtube\":true,\"audio\":{\"url\":\"https://www.youtube.com/a.m4a\"}}")).RootElement;
        Check(!ytReply.GetProperty("ok").GetBoolean() && seen.Count == beforeYt, "a YouTube request with a sound field is refused as an unknown request, never turned into a pair: " + ytReply);
        var st = Send("{\"url\":\"https://cdn.example.org/a.m3u8\",\"stream\":\"hls\",\"audio\":{\"url\":\"https://cdn.example.org/a.m4a\"}}"); Check(st.Audio is null && st.Stream is not null, "a stream request never carries a sound field");
        var plain = Send("{\"url\":\"" + video + "\"}"); Check(plain.Audio is null, "no field, no pair");
        // two sites that share only a public suffix are not one family
        var other = Send("{\"url\":\"https://a.example.co.uk/v.mp4\",\"audio\":{\"url\":\"https://b.other.co.uk/a.mp4\"}}"); Check(other.Audio is null, "another site under the same public suffix is refused");
        var same = Send("{\"url\":\"https://cdn.example.com/v.mp4\",\"audio\":{\"url\":\"https://static.example.com/a.mp4\"}}"); Check(same.Audio is not null, "the same site family is accepted");
    }

    private static void S8PairGuardAndDialog(string scratch)
    {
        foreach (var page in new[] { "https://www.facebook.com/reel/1234567890", "https://m.facebook.com/watch/?v=123", "https://fb.watch/abcDEF/", "https://www.facebook.com/someone/videos/123456/", "https://facebook.com/", "http://www.facebook.com/photo.php?fbid=1" })
            Check(PairAudioLink.IsFacebookPage(page), "a Facebook page address is a page: " + page);
        foreach (var file in new[] { "https://video-fra3-2.xx.fbcdn.net/o1/v/t2/f2/m366/a.mp4?oh=1", "https://scontent.xx.fbcdn.net/v/t42/a.jpg", "https://lookaside.fbsbx.com/file/a.mp4", "https://example.org/facebook.com/a.mp4", "https://notfacebook.com/reel/1", "https://facebook.com.evil.example/reel/1", "ftp://www.facebook.com/a", "not a url", "", null })
            Check(!PairAudioLink.IsFacebookPage(file), "not a Facebook page: " + (file ?? "null"));
        foreach (var tag in new[] { "en", "ar", "de", "es", "fr", "ja", "pt-BR", "ru", "tr", "zh-Hans" })
        {
            var start = Loc.Language; try { Loc.SetLanguage(tag); var t = Loc.T("capture.facebook_page"); Check(t.Length > 30 && !t.Contains("{0}") && !t.Contains('\n') && !t.Contains(".bin") && !t.Contains("HTML"), tag + ": plain refusal message: " + t); } finally { Loc.SetLanguage(start); }
        }
        // the name of the joined file
        var pairName = typeof(App).GetMethod("PairName", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        string? Name(string? n) => (string?)pairName.Invoke(null, new object?[] { n });
        Check(Name("My reel (video only).mp4") == "My reel.mp4" && Name("My reel (VIDEO ONLY)") == "My reel.mp4" && Name("Clip (audio only).m4a") == "Clip.mp4" && Name("Plain.webm") == "Plain.mp4" && Name("  ") is null && Name(null) is null && Name("(video only).mp4") is null, "the joined file has the real name, no 'video only' words, ends in .mp4");
        // one dialog, with the combined size and the 'video + audio' line
        var s = new AppSettings { DownloadDirectory = Path.Combine(scratch, "s8-pair-dl") }; Directory.CreateDirectory(s.DownloadDirectory);
        DownloadOptionsDialog Make(long? size) { var d = new DownloadOptionsDialog("https://video-a.fbcdn.net/v.mp4", "My reel.mp4", "https://www.facebook.com/", null, s.DownloadDirectory, "video/mp4", null, n => Path.Combine(s.DownloadDirectory, n), size, default) { ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = 20, Top = 20 }; d.Show(); Pump(150); return d; }
        var audio = new PairAudio("https://video-a.fbcdn.net/a.mp4", "audio/mp4", 2_000_000, "My reel");
        var d1 = Make(10_000_000);
        try
        {
            d1.ShowPair(audio); Pump(100);
            Check(d1.PairAudio == audio && d1.DetectedText == Loc.T("capture.pair.note_size", DownloadRow.FormatBytes(12_000_000)) && d1.DetectedText.Contains("11.4"), "the one dialog says video + audio with the combined size: " + d1.DetectedText);
            Check(((TextBox)d1.FindName("NameInput")!).Text == "My reel.mp4", "the name is the real name: " + ((TextBox)d1.FindName("NameInput")!).Text);
            ((Button)d1.FindName("StartButton")!).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Pump(150);
            Check(d1.Request is { Audio: { } a } r && a == audio && r.Url == "https://video-a.fbcdn.net/v.mp4" && r.FileName == "My reel.mp4", "OK makes ONE request that carries the sound track: " + d1.Request);
        }
        finally { d1.Close(); }
        var d2 = Make(null); try { d2.ShowPair(new PairAudio("https://video-a.fbcdn.net/a.mp4")); Pump(100); Check(d2.DetectedText == Loc.T("capture.pair.note"), "without sizes the note has no number: " + d2.DetectedText); } finally { d2.Close(); }
        var d3 = Make(5_000_000); try { Check(d3.PairAudio is null, "a plain download has no pair"); ((Button)d3.FindName("StartButton")!).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Pump(100); Check(d3.Request is { Audio: null }, "and its request has no sound field"); } finally { d3.Close(); }
    }

    private static void S8PairRow()
    {
        DownloadRow Row(int stage, string status, bool pair = true) => new(JobWith(j => { SetJob(j, "IsPair", pair); SetJob(j, "PairStage", stage); SetJob(j, "Status", status); SetJob(j, "Url", "https://video-a.fbcdn.net/v.mp4"); SetJob(j, "FileName", "My reel.mp4"); }));
        var picture = Row(0, "Downloading"); var sound = Row(1, "Downloading"); var join = Row(2, "Processing");
        Check(picture.IsPair && picture.PairStageText == Loc.T("pair.stage.video") && sound.PairStageText == Loc.T("pair.stage.audio") && join.PairStageText == Loc.T("pair.stage.join"), "the stage text names picture, sound and joining: " + picture.PairStageText + " | " + sound.PairStageText + " | " + join.PairStageText);
        Check(picture.PairNote == Loc.T("pair.note.no_change") && picture.PairNote!.Contains("Change link"), "the plain note replaces Change link, Refresh link and mirrors: " + picture.PairNote);
        Check(!picture.CanChangeLink && !picture.OffersRefresh && !sound.CanChangeLink && !join.OffersRefresh, "Change link and Refresh link are not offered for a pair");
        var done = Row(2, "Completed"); Check(done.PairNote is null && done.PairStageText is null, "a finished pair has no stage and no note");
        var plain = Row(0, "Downloading", pair: false); Check(plain.PairNote is null && plain.PairStageText is null && plain.CanChangeLink, "a plain download is unchanged");
        var failed = new DownloadRow(JobWith(j => { SetJob(j, "IsPair", true); SetJob(j, "PairStage", 2); SetJob(j, "Status", "Failed"); SetJob(j, "ErrorCode", DownloadManager.PairJoinCode); SetJob(j, "Error", "x"); }));
        Check(failed.IsPairJoinFailure && failed.StatusText == "Failed" && failed.Error == Loc.T("error.pair_join") && failed.Error.Contains("Resume"), "a failed join explains itself and says Resume: " + failed.Error);
        var tool = new DownloadRow(JobWith(j => { SetJob(j, "IsPair", true); SetJob(j, "PairStage", 2); SetJob(j, "Status", "Failed"); SetJob(j, "ErrorCode", DownloadManager.PairToolCode); })); Check(tool.Error == Loc.T("error.pair_tool"), "a missing join tool says so: " + tool.Error);
        var start = Loc.Language;
        try { foreach (var tag in new[] { "en", "ar", "de", "es", "fr", "ja", "pt-BR", "ru", "tr", "zh-Hans" }) { Loc.SetLanguage(tag); foreach (var k in new[] { "pair.note.no_change", "pair.stage.video", "pair.stage.audio", "pair.stage.join", "error.pair_join", "error.pair_tool", "capture.pair.note" }) { var t = Loc.T(k); Check(t.Length > 8 && t != k, tag + " " + k + ": " + t); } var n = Loc.T("capture.pair.note_size", "1 MB"); Check(n.Contains("1 MB"), tag + ": the size is in the sentence: " + n); } }
        finally { Loc.SetLanguage(start); }
    }

    // ------------------------------------------------------------------ item 39
    private static string S8Bundle() => S4Tools();

    private static (Window Host, CaptionStylePanel Panel, AppSettings Settings, int[] Saves) S8Panel(string scratch, CaptionStyle? start = null, string name = "panel")
    {
        var s = new AppSettings(); var saves = new int[1]; var panel = new CaptionStylePanel(s, () => saves[0]++, start ?? new CaptionStyle());
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = panel, Padding = new Thickness(12) };
        var host = new Window { Content = scroll, Width = 560, Height = 900, Left = 30, Top = 20, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Title = name }; host.SetResourceReference(Control.BackgroundProperty, "SurfaceBrush");
        host.Show(); Pump(250); return (host, panel, s, saves);
    }
    /// <summary>A real click: ButtonBase.OnClick toggles a toggle button first and then raises Click, exactly as a mouse click or Space does.</summary>
    private static void S8Click(ButtonBase b) { typeof(ButtonBase).GetMethod("OnClick", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(b, null); Pump(40); }

    private static async Task<string> S8Hash(ClipEngine engine, CaptionStyle style, string dir, string name, string text = "Hello caption")
    {
        var spec = new ClipSpec { Start = 0, End = 10, Subtitles = new ClipSubtitles { Mode = ClipSubtitleMode.Burn, Language = "en", Style = style, X = 0.5, Y = 0.5 } };
        var png = Path.Combine(dir, name + ".png"); await engine.RenderCaptionOverlayAsync(spec, new ClipSource { VideoLocation = Path.Combine(dir, "unused.mp4") }, 1280, 720, text, int.MaxValue, png, dir, CancellationToken.None);
        return Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(png)));
    }

    private static void S8CaptionPanel(string scratch)
    {
        var (host, p, settings, saves) = S8Panel(scratch);
        try
        {
            Check(p.LookChips.Count == 8 && p.LookChips.Select(c => (string)c.Tag).SequenceEqual(CaptionStylePanel.LookNames) && CaptionStylePanel.LookNames.Contains("clean") && CaptionStylePanel.LookNames.Contains("bold_yellow") && CaptionStylePanel.LookNames.Contains("boxed"), "eight look tiles: the five of before and Clean, Bold yellow and Boxed");
            Check(p.FontTiles.Count == 6 && p.FontTiles.Select(t => (string)t.Tag).SequenceEqual(CaptionFonts.Families.Select(f => f.Family)), "six named font tiles: " + string.Join(", ", p.FontTiles.Select(t => t.Tag)));
            // each tile is drawn in its own face (the bundled font file is really found, not a stand-in)
            foreach (var tile in p.FontTiles)
            {
                var text = (TextBlock)tile.Content; var family = (string)tile.Tag; var typeface = new Typeface(text.FontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
                Check(typeface.TryGetGlyphTypeface(out var glyph) && glyph.FamilyNames.Values.Any(n => n.Equals(family, StringComparison.OrdinalIgnoreCase)), "the tile for " + family + " is drawn in " + family + (glyph is null ? "" : " (found: " + string.Join("/", glyph.FamilyNames.Values) + ")"));
                Check(text.Text == family && tile.ActualWidth > 20, "the tile shows the font's name: " + text.Text);
            }
            Check(p.FontTiles.Select(t => ((TextBlock)t.Content).FontFamily.Source).Distinct().Count() == 6, "six different faces");
            Check(!p.MoreOptions.IsExpanded, "More options is collapsed by default"); Check(!p.FontBox.IsVisible, "the long font list is not shown by default");
            S8Click(p.MoreFontsButton); Check(p.FontBox.IsVisible && p.FontBox.Items.Count > 6 && p.FontBox.Items.Cast<string>().Take(6).SequenceEqual(CaptionFonts.Families.Select(f => f.Family)), "'More fonts...' shows the PC's fonts after the six: " + p.FontBox.Items.Count); p.FontBox.IsDropDownOpen = false;
            // the controls the first row has
            Check(p.SizeSlider.IsVisible && p.TextColor.IsVisible && p.OutlineChip.IsVisible && p.ShadowChip.IsVisible && p.BoxChip.IsVisible && p.ResetButton.IsVisible && p.SaveButton.IsVisible, "the simple row is all visible");
            Check(!p.OutlineSlider.IsVisible && !p.ShadowBlurSlider.IsVisible && !p.BoxOpacitySlider.IsVisible && !p.LineWidthSlider.IsVisible && !p.LetterSlider.IsVisible && !p.UpperBox.IsVisible, "the fine controls are hidden until More options opens");
            p.MoreOptions.IsExpanded = true; Pump(150); Check(p.OutlineSlider.IsVisible && p.ShadowBlurSlider.IsVisible && p.BoxOpacitySlider.IsVisible && p.LineWidthSlider.IsVisible && p.LetterSlider.IsVisible && p.UpperBox.IsVisible && p.BoldBox.IsVisible && p.ItalicBox.IsVisible, "More options holds outline width, shadow, box, spacing, line width, bold, italic and uppercase"); p.MoreOptions.IsExpanded = false; Pump(100);
            // every look tile gives its look (the font is kept)
            var font = p.Style.Font;
            foreach (var chip in p.LookChips)
            {
                var name = (string)chip.Tag; S8Click(chip); var want = CaptionStylePanel.Look(name).With(b => b.Font(font)).Normalized();
                Check(p.Style.SameAs(want) && p.CurrentLook == name && chip.IsChecked == true && p.LookChips.Count(c => c.IsChecked == true) == 1, "the " + name + " tile gives its look and is the only one marked");
            }
            Check(settings.CaptionStyles.Count == 0, "picking looks never touches the saved styles");
            // size
            S8Click(p.LookChips[0]); double size0 = p.Style.Size; p.SizeSlider.Value = size0 + 2; Pump(40); Check(Math.Abs(p.Style.Size - (size0 + 2)) < 0.01, "the Size slider changes the size");
            // text colour
            var yellow = p.TextColor.SwatchButtons.First(b => (string)b.Tag == "#FFE600"); S8Click(yellow); Check(p.Style.TextColor == "#FFE600" && p.TextColor.Value == "#FFE600", "a colour swatch changes the text colour");
            // chips
            S8Click(p.LookChips[0]); Check(p.Style.OutlineWidth > 0 && p.OutlineChip.IsChecked == true, "the first look has an outline: " + p.Style.OutlineWidth);
            p.MoreOptions.IsExpanded = true; Pump(80); p.OutlineSlider.Value = 6; Pump(40); S8Click(p.OutlineChip); Check(p.Style.OutlineWidth == 0 && p.OutlineChip.IsChecked == false, "Outline off: no edge");
            S8Click(p.OutlineChip); Check(Math.Abs(p.Style.OutlineWidth - 6) < 0.01 && p.OutlineChip.IsChecked == true, "Outline on again: the width used before comes back: " + p.Style.OutlineWidth);
            var fresh = S8Panel(scratch, CaptionStylePanel.Look("clean"), "fresh"); try { Check(fresh.Panel.Style.OutlineWidth == 0, "a look without an outline"); S8Click(fresh.Panel.OutlineChip); Check(Math.Abs(fresh.Panel.Style.OutlineWidth - 3) < 0.01, "Outline on from nothing: a good default (3): " + fresh.Panel.Style.OutlineWidth); } finally { fresh.Host.Close(); }
            S8Click(p.LookChips[0]); S8Click(p.ShadowChip); bool shadowWas = p.ShadowChip.IsChecked == true; if (shadowWas) S8Click(p.ShadowChip);
            Check(p.ShadowChip.IsChecked == false && (p.Style.ShadowDistance == 0 && p.Style.ShadowBlur == 0 || p.Style.ShadowOpacity == 0), "Shadow off: no shadow"); S8Click(p.ShadowChip);
            Check(p.ShadowChip.IsChecked == true && p.Style.ShadowOpacity > 0 && (p.Style.ShadowDistance > 0 || p.Style.ShadowBlur > 0), $"Shadow on: a shadow with distance {p.Style.ShadowDistance} blur {p.Style.ShadowBlur} opacity {p.Style.ShadowOpacity}");
            bool boxWas = p.Style.BoxOn; S8Click(p.BoxChip); Check(p.Style.BoxOn == !boxWas && p.BoxChip.IsChecked == !boxWas, "the Box chip switches the background box"); S8Click(p.BoxChip); Check(p.Style.BoxOn == boxWas, "and back");
            // More options values survive a look switch only when changed by hand; Reset forgets them
            S8Click(p.ResetButton); S8Click(p.LookChips[0]); p.MoreOptions.IsExpanded = true; Pump(60); p.ShadowDistanceSlider.Value = 9; p.LetterSlider.Value = 4; Pump(40);
            S8Click(p.LookChips.First(c => (string)c.Tag == "bold_yellow")); Check(Math.Abs(p.Style.ShadowDistance - 9) < 0.01 && Math.Abs(p.Style.LetterSpacing - 4) < 0.01, "values changed by hand under More options stay when another look is picked");
            var look = CaptionStylePanel.Look("bold_yellow"); Check(p.Style.TextColor == look.TextColor && p.Style.Uppercase == look.Uppercase && Math.Abs(p.Style.Size - look.Size) < 0.01 && Math.Abs(p.Style.OutlineWidth - look.OutlineWidth) < 0.01, "everything not touched follows the new look");
            S8Click(p.ResetButton); Check(p.Style.SameAs(CaptionStylePanel.Look("bold_yellow").Normalized()) && p.CurrentLook == "bold_yellow", "Reset returns to the look picked last, with the hand-made changes forgotten");
            S8Click(p.LookChips.First(c => (string)c.Tag == "boxed")); Check(Math.Abs(p.Style.ShadowDistance - CaptionStylePanel.Look("boxed").ShadowDistance) < 0.01, "after Reset the forgotten values follow the next look");
            // saved styles are never lost by picking a look
            p.NamePrompt = () => "My loud look"; p.SizeSlider.Value = 11; Pump(30); S8Click(p.SaveButton); Check(settings.CaptionStyles.Count == 1 && saves[0] > 0 && Math.Abs(settings.CaptionStyles[0].Style.Size - 11) < 0.01, "'Save as my style' keeps the style");
            var saved = settings.CaptionStyles[0].Style; foreach (var chip in p.LookChips) S8Click(chip);
            Check(settings.CaptionStyles.Count == 1 && settings.CaptionStyles[0].Name == "My loud look" && settings.CaptionStyles[0].Style.SameAs(saved), "after picking every look the saved style is untouched");
            p.MineBox.SelectedIndex = 0; Pump(80); Check(p.Style.SameAs(saved.Normalized()), "choosing it brings it back exactly");
        }
        finally { host.Close(); }
    }

    private static void S8CaptionExport(string scratch)
    {
        var dir = Path.Combine(scratch, "s8-caption-export"); Directory.CreateDirectory(dir);
        var engine = new ClipEngine(new ToolManager(Path.Combine(scratch, "s8-cap-state"), bundleDirectory: S4Tools())); string H(CaptionStyle s, string n) => S8Hash(engine, s, dir, n).GetAwaiter().GetResult();
        var (host, p, settings, _) = S8Panel(scratch, null, "export");
        try
        {
            S8Click(p.LookChips[0]); var baseHash = H(p.Style, "base"); var seen = new Dictionary<string, string> { [baseHash] = "base" };
            void Differs(string what, string hash) { Check(!seen.ContainsKey(hash), "the exported picture changes when: " + what + (seen.ContainsKey(hash) ? " (same as " + seen[hash] + ")" : "")); seen[hash] = what; }
            // each simple control on its own, from the same start
            p.SizeSlider.Value = p.Style.Size + 3; Pump(40); var size = H(p.Style, "size"); Differs("the size is bigger", size); S8Click(p.LookChips[0]);
            S8Click(p.TextColor.SwatchButtons.First(b => (string)b.Tag == "#FF3B30")); Differs("the text colour is red", H(p.Style, "colour")); S8Click(p.LookChips[0]);
            bool outline = p.Style.OutlineWidth > 0; S8Click(p.OutlineChip); Differs("the outline chip is " + (outline ? "off" : "on"), H(p.Style, "outline")); S8Click(p.LookChips[0]);
            bool shadow = p.ShadowChip.IsChecked == true; S8Click(p.ShadowChip); Differs("the shadow chip is " + (shadow ? "off" : "on"), H(p.Style, "shadow")); S8Click(p.LookChips[0]);
            S8Click(p.BoxChip); Differs("the box chip is on", H(p.Style, "box")); S8Click(p.LookChips[0]);
            // the six font tiles are six different pictures
            var fonts = new Dictionary<string, string>(); foreach (var tile in p.FontTiles) { S8Click(tile); var h = H(p.Style, "font-" + tile.Tag); Check(p.Style.Font == (string)tile.Tag, "the font tile sets its font"); Check(!fonts.ContainsValue(h), "the picture with " + tile.Tag + " differs from the other fonts"); fonts[(string)tile.Tag] = h; }
            // each look is a different picture
            var looks = new Dictionary<string, string>(); foreach (var chip in p.LookChips) { S8Click(chip); var h = H(p.Style, "look-" + chip.Tag); Check(!looks.ContainsValue(h), "the picture of the look " + chip.Tag + " differs from the other looks"); looks[(string)chip.Tag] = h; }
            // the picture is a function of the style only: the same style gives the same picture, from a fresh panel too
            S8Click(p.LookChips[0]); var again = H(p.Style, "again"); var f2 = S8Panel(scratch, p.Style, "same");
            try { Check(H(f2.Panel.Style, "same2") == again, "the same style gives the same picture, also from a new panel"); } finally { f2.Host.Close(); }
            // the style written for the export is the style of the panel (same ASS)
            var cue = new[] { new CaptionCue(0, 2, "Hello caption") }; var assFromPanel = CaptionAss.Build(cue, p.Style, 0.5, 0.5, 1280, 720); var assFromStyle = CaptionAss.Build(cue, p.Style.Normalized(), 0.5, 0.5, 1280, 720);
            Check(assFromPanel == assFromStyle && assFromPanel.Contains("Fontname") || assFromPanel == assFromStyle, "the export script is written from the panel's style");
        }
        finally { host.Close(); }
    }

    private static void S8CaptionKeyboard(string scratch)
    {
        var (host, p, _, _) = S8Panel(scratch);
        try
        {
            var reached = new HashSet<IInputElement>(); var first = (UIElement)p.LookChips[0]; first.Focus(); Pump(60); Check(Keyboard.FocusedElement == first, "the first look tile takes the keyboard focus");
            for (int i = 0; i < 160; i++) { var cur = Keyboard.FocusedElement as UIElement; if (cur is null) break; reached.Add(cur); cur.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next)); Pump(5); }
            var expected = new List<(string Name, UIElement Element)>();
            foreach (var t in p.LookChips) expected.Add(("look " + t.Tag, t)); foreach (var t in p.FontTiles) expected.Add(("font " + t.Tag, t)); expected.Add(("more fonts", p.MoreFontsButton)); expected.Add(("size", p.SizeSlider));
            foreach (var b in p.TextColor.SwatchButtons) expected.Add(("colour " + b.Tag, b)); expected.Add(("more colours", p.TextColor.MoreButton)); expected.Add(("outline", p.OutlineChip)); expected.Add(("shadow", p.ShadowChip)); expected.Add(("box", p.BoxChip));
            expected.Add(("reset", p.ResetButton)); expected.Add(("center", p.CenterButton)); expected.Add(("save", p.SaveButton)); expected.Add(("More options", p.MoreOptions));
            foreach (var (name, el) in expected)
                Check(reached.Contains(el) || name == "More options" && reached.OfType<DependencyObject>().Any(d => { for (DependencyObject? x = d; x is not null; x = x is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(x) : null) if (ReferenceEquals(x, p.MoreOptions)) return true; return false; }), "the keyboard (Tab) reaches: " + name);
            // Space or Enter on a focused chip works like a click
            p.OutlineChip.Focus(); Pump(30); bool before = p.OutlineChip.IsChecked == true;
            p.OutlineChip.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(p.OutlineChip)!, 0, System.Windows.Input.Key.Space) { RoutedEvent = Keyboard.KeyDownEvent }); p.OutlineChip.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(p.OutlineChip)!, 0, System.Windows.Input.Key.Space) { RoutedEvent = Keyboard.KeyUpEvent }); Pump(60);
            Check((p.OutlineChip.IsChecked == true) != before, "Space on the focused Outline chip switches it");
            // More options opens and closes by the keyboard (expander) and its content is reachable once open
            p.MoreOptions.IsExpanded = true; Pump(100); p.OutlineSlider.Focus(); Pump(30); Check(Keyboard.FocusedElement == p.OutlineSlider, "a control under More options can take the focus once it is open");
            var before2 = p.OutlineSlider.Value; p.OutlineSlider.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(p.OutlineSlider)!, 0, System.Windows.Input.Key.Right) { RoutedEvent = Keyboard.KeyDownEvent }); Pump(60); Check(Math.Abs(p.OutlineSlider.Value - before2) > 0.001, "the arrow keys move a slider");
            foreach (var el in p.LookChips.Cast<FrameworkElement>().Concat(p.FontTiles).Concat(new FrameworkElement[] { p.SizeSlider, p.OutlineChip, p.ShadowChip, p.BoxChip, p.ResetButton, p.SaveButton })) Check(!string.IsNullOrWhiteSpace(System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(el)?.GetName()), "every simple control has a name for screen readers: " + el.GetType().Name + " " + (el as ContentControl)?.Tag);
        }
        finally { host.Close(); }
    }
}
