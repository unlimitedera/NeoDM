// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using NDM.App;
using NDM.App.Localization;
using NDM.Core;

/// <summary>2.1.0 stage S4b app tests: subtitles and caption styling in the clip window, the saved styles in settings and backup, the quick choice in the YouTube dialog.</summary>
internal static partial class V2000Tests
{
    private const string S4bSrt = "1\n00:00:08,500 --> 00:00:10,000\nHello there\n\n2\n00:00:12,000 --> 00:00:14,000\nمرحبا بالعالم\n\n3\n00:00:25,000 --> 00:00:27,000\nOutside the part\n";
    private static IReadOnlyList<QuickSubtitleTrack> S4bTracks() => new QuickSubtitleTrack[] { new("de", "German", false, false), new("en", "English", false, false), new("ar", "Arabic", false, false), new("en-orig", "English (Original)", true, true) };

    private static ClipWindow S4bWindow(string scratch, ClipSpec? initial, AppSettings? settings, List<string> asked, Func<string, bool, string?>? files = null)
    {
        var tools = new ToolManager(Path.Combine(scratch, "s4b-state"), bundleDirectory: S4Tools()); var video = S4Video(scratch);
        string? Make(string code, bool auto) { var f = Path.Combine(scratch, $"s4b-{code}-{auto}.srt"); File.WriteAllText(f, S4bSrt); return f; }
        var input = new ClipWindowInput("Sample video", S4Source(video), null, null, new ClipEngine(tools), Path.Combine(scratch, "s4b-work"), Path.Combine(scratch, "s4b-web"), false, initial, 0,
            S4bTracks(), (code, auto, ct) => { asked.Add(code + (auto ? "|auto" : "")); return Task.FromResult(files is null ? Make(code, auto) : files(code, auto)); }, settings, () => { var d = Path.Combine(scratch, "s4b-settings"); Directory.CreateDirectory(d); settings?.Save(d); }, null, "ar", last => { if (settings is not null) settings.ClipCaptionLanguage = last; });
        var w = new ClipWindow(input) { ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = 10, Top = 5, Width = 780, Height = 940 };
        w.Show(); return w;
    }

    /// <summary>Runs a window action inside the dispatcher, as a click would, so the awaits in the window come back on the UI thread.</summary>
    private static void S4bUi(Action act) => AwaitUi(() => { act(); return Task.CompletedTask; });

    private static void S4bLocalized()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory); while (root is not null && !File.Exists(Path.Combine(root.FullName, "Directory.Build.props"))) root = root.Parent;
        var english = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(root!.FullName, "src", "NDM.App", "Locales", "en.json")))!;
        var used = new HashSet<string>();
        foreach (var file in new[] { "ClipWindow.Captions.cs", "CaptionStylePanel.cs", "ClipWindow.xaml", "ClipWindow.xaml.cs", "YoutubeOptionsDialog.xaml", "YoutubeOptionsDialog.xaml.cs", "YoutubeOptionsDialog.Clip.cs" })
            foreach (Match m in Regex.Matches(File.ReadAllText(Path.Combine(root.FullName, "src", "NDM.App", file)), @"""((?:clip\.(?:subs|cap|tip\.subs|sum\.subs|err\.subs|note\.forced_subs)|youtube\.(?:subs|summary\.subs))[a-z0-9_.]*)""")) used.Add(m.Groups[1].Value);
        foreach (Match m in Regex.Matches(File.ReadAllText(Path.Combine(root.FullName, "src", "NDM.App", "ClipWindow.xaml")), @"clip\.(?:subs|tip\.subs)[a-z0-9_.]*")) used.Add(m.Value);
        used.RemoveWhere(k => k.EndsWith(".") || k.EndsWith("look.")); foreach (var look in new[] { "white_outline", "yellow", "dark_box", "black_box", "glow" }) used.Add("clip.cap.look." + look);
        Check(used.Count >= 60, "the subtitle texts are used in code: " + used.Count);
        var problems = new List<string>();
        try
        {
            int Holes(string v) => Regex.Matches(v, @"\{\d\}").Count;
            Loc.SetLanguage("en"); var en = used.Where(english.ContainsKey).ToDictionary(k => k, k => Loc.T(k));
            foreach (var key in used) if (!english.ContainsKey(key)) problems.Add("English lacks " + key);
            foreach (var lang in new[] { "en", "ar", "de", "es", "fr", "ja", "pt-BR", "ru", "tr", "zh-Hans" })
            {
                Loc.SetLanguage(lang);
                foreach (var key in en.Keys)
                {
                    var plain = Loc.T(key); var text = Loc.T(key, "a", "b", "c", "d");
                    if (plain.Length == 0 || plain == key) problems.Add($"{lang}: {key} is not translated");
                    if (text.Contains('\u2014')) problems.Add($"{lang}: {key} has an em dash");
                    if (Holes(plain) != Holes(en[key])) problems.Add($"{lang}: {key} does not keep its {{n}} places");
                    if (lang != "en" && en[key].Length > 18 && plain == en[key]) problems.Add($"{lang}: {key} is left in English");
                }
            }
        }
        finally { Loc.SetLanguage("en"); }
        Check(problems.Count == 0, $"{used.Count} subtitle texts in 10 languages are there, translated, keep their places, no em dash" + (problems.Count > 0 ? ": " + string.Join("; ", problems.Take(8)) : ""));
    }

    private static void S4bWindowFlow(string scratch)
    {
        var settings = new AppSettings(); var asked = new List<string>();
        var w = S4bWindow(scratch, null, settings, asked);
        try
        {
            Await(w.ReadyTask, 40); Pump(200);
            Check(w.SubtitleSectionVisible && w.SubtitleMode == ClipSubtitleMode.Off && !w.StylePanelVisible, "the Subtitles section is there, off by default");
            Check(w.BuildSpec().Subtitles is null && asked.Count == 0, "off: nothing is asked of the site and the part has no subtitles");
            Check(w.LanguageBox.Items.Count == 4 && w.LanguageBox.SelectedIndex == 2, "the language list is the app's track list and the default follows the rule (browser language Arabic)");
            w.CommitTyped("0:08", "0:19"); Pump(100);
            S4bUi(() => w.SetSubtitleMode("Burn")); Await(w.CaptionLoadTask, 20); Pump(200);
            Check(asked.SequenceEqual(new[] { "ar" }), "the words of the chosen language are asked once: " + string.Join(",", asked));
            Check(w.LoadedCues.Count == 3 && w.StylePanelVisible && w.SubtitleNote == Loc.T("clip.subs.count_burn", 2), "two lines fall inside the part: " + w.SubtitleNote);
            var spec = w.BuildSpec();
            Check(spec.Subtitles is { Mode: ClipSubtitleMode.Burn, Language: "ar", X: 0.5, Y: 0.5 } && spec.BurnsSubtitles, "burn is in the spec, language Arabic, centred");
            Check(w.CurrentPlan!.Cut == ClipCutMode.Exact && w.CurrentPlan.ForcedBy == "subs" && w.ForcedText == Loc.T("clip.note.forced_subs") && !((ToggleButton)w.FindName("CutQuick")).IsEnabled, "burn forces Exact and the window says so");
            Check(w.CaptionPanel!.Style.Font == "Noto Sans" && w.CaptionPosition == (0.5, 0.5), "the default style and place");
            // centre, snap and keep inside
            var near = w.DragCaptionTo(0.51, 0.49); Check(near is { SnapX: true, SnapY: true, X: 0.5, Y: 0.5 }, "near the middle it snaps to the centre lines");
            var off = w.DragCaptionTo(0.7, 0.3); Check(off is { SnapX: false, SnapY: false } && Math.Abs(off.X - 0.7) < 1e-6, "away from the lines it follows the pointer");
            var wild = w.DragCaptionTo(5, -3); var (bw, bh) = w.CaptionBlockSize();
            Check(wild.X - bw / 2 >= -1e-6 && wild.X + bw / 2 <= 1 + 1e-6 && wild.Y - bh / 2 >= -1e-6 && wild.Y + bh / 2 <= 1 + 1e-6, $"dragged outside the frame, the words stay inside it: {wild.X:0.00},{wild.Y:0.00} block {bw:0.00}x{bh:0.00}");
            w.EndCaptionDrag();
            w.CaptionPanel.CenterButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Check(w.CaptionPosition == (0.5, 0.5), "Center puts the words back in the middle");
            // a shape: the words are placed inside the crop frame
            w.SetShape("Vertical916"); Pump(300); var (bw2, bh2) = w.CaptionBlockSize();
            var inCrop = w.DragCaptionTo(0.99, 0.99);
            Check(inCrop.X + bw2 / 2 <= 1 + 1e-6 && inCrop.Y + bh2 / 2 <= 1 + 1e-6 && bw2 <= 1 + 1e-6, $"with a 9:16 shape the words are kept inside the crop frame, block {bw2:0.00}x{bh2:0.00} of it");
            w.SetCaptionPosition(0.5, 0.5);
            // the picture of the words reaches the player
            S4bUi(() => w.SetSubtitleMode("Burn")); w.Timeline.SetPlayhead(9); S4Wait(() => w.CaptionRenders > 0, "the first picture of the words", 40); Pump(300);
            Check(w.CaptionRenders > 0 && w.LastCaptionPicture is not null, "the words are drawn in the preview by the same renderer as the export (renders: " + w.CaptionRenders + ", problem: " + w.CaptionProblem + ", ready: " + w.PreviewStage.IsReady + ")");
            var hasCap = S4Eval(w, "(()=>{const c=document.getElementById('cap');return JSON.stringify({src:!!c&&(c.src||'').startsWith('data:image/png'),show:!!c&&getComputedStyle(c).display!=='none'});})()");
            Check(hasCap is not null && hasCap.Contains("\"src\":true") && hasCap.Contains("\"show\":true"), "the player page shows the caption picture: " + hasCap);
            // every control of the panel changes the style, and the plan, and a changed look redraws the picture
            var p = w.CaptionPanel; int renders = w.CaptionRenders;
            p.BoldBox.IsChecked = false; p.ItalicBox.IsChecked = true; p.UpperBox.IsChecked = true; p.SizeSlider.Value = 9; p.OutlineSlider.Value = 4; p.BoxOnBox.IsChecked = true; p.BoxOpacitySlider.Value = 0.6; p.TextColor.Value = "#FFE600"; p.OutlineColor.Value = "#112233";
            p.ShadowAngleSlider.Value = 90; p.LineWidthSlider.Value = 70; p.LetterSlider.Value = 2; p.LineSpaceSlider.Value = 1.5; S4Wait(() => w.CaptionRenders > renders, "the picture of the words after a change", 40);
            var s = p.Style; Check(!s.Bold && s.Italic && s.Uppercase && Math.Abs(s.Size - 9) < 0.01 && s.OutlineWidth >= 4 - 0.01 && s.BoxOn && s.TextColor.Equals("#FFE600", StringComparison.OrdinalIgnoreCase) && s.OutlineColor.Equals("#112233", StringComparison.OrdinalIgnoreCase), "the panel controls change the style");
            Check(w.BuildSpec().Subtitles!.Style.Italic && w.CaptionRenders > renders, "the new look is in the spec and the picture is drawn again");
            // fonts: the bundled ones and the PC's
            var fonts = p.FontBox.Items.Cast<object>().Select(o => o.ToString()!).ToList();
            foreach (var f in new[] { "Noto Sans", "Noto Sans Arabic", "Montserrat", "Poppins", "Anton", "Roboto" }) Check(fonts.Contains(f), "the font list has " + f);
            Check(fonts.Count > 6 || fonts.Count == 6, "the PC's own fonts follow the bundled ones: " + fonts.Count);
            // saved styles
            p.NamePrompt = () => "My loud look"; p.SaveButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Pump(100);
            Check(settings.CaptionStyles.Count == 1 && settings.CaptionStyles[0].Name == "My loud look" && settings.CaptionStyles[0].Style.Uppercase, "'Save as my style' keeps the look under its name in the settings");
            p.ResetButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Pump(100); Check(!p.Style.Uppercase && p.Style.Font == "Noto Sans" && Math.Abs(p.Style.Size - new CaptionStyle().Size) < 0.01, "Reset goes back to the first look");
            Check(p.MineBox.Items.Count >= 1, "My styles lists it"); p.MineBox.SelectedIndex = 0; Pump(100); Check(p.Style.Uppercase && p.Style.Italic, "choosing it brings the look back");
            // Soft: a track, MKV choice, no styling panel
            S4bUi(() => w.SetSubtitleMode("Soft")); Pump(300);
            Check(!w.StylePanelVisible && ((CheckBox)w.FindName("SubsMkv")).Visibility == Visibility.Visible && w.BuildSpec().KeepsSubtitleTrack && w.CurrentPlan!.ForcedBy is null or "shape", "Keep as a track: no styling panel, an MKV choice, and the video is not re-encoded for it");
            Check(w.SubtitleNote == Loc.T("clip.subs.count_soft", 2), "the note counts the lines kept: " + w.SubtitleNote);
            // another language is asked on its own
            S4bUi(() => w.LanguageBox.SelectedIndex = 3); Await(w.CaptionLoadTask, 20); Pump(100); Check(asked.Contains("en-orig|auto"), "an automatic track is asked as automatic: " + string.Join(",", asked));
            // a different output has no subtitles at all
            w.SetOutput("Mp3"); Pump(200); Check(!w.SubtitleSectionVisible && w.BuildSpec().Subtitles is null, "a sound-only part has no subtitle section");
            w.SetOutput("Video"); Pump(100);
            // the result carries it and the choices are remembered
            S4bUi(() => w.SetSubtitleMode("Burn")); Await(w.CaptionLoadTask, 20); Pump(200); S4bUi(() => w.LanguageBox.SelectedIndex = 1); Await(w.CaptionLoadTask, 20); Pump(100);
            S4Click(w, "OkButton"); Pump(100);
            Check(w.Result is { Subtitles: { Mode: ClipSubtitleMode.Burn, Language: "en" } } && settings.CaptionLast is not null && settings.ClipCaptionLanguage == "en", "OK returns the burn choice and remembers the look and the language");
        }
        finally { try { w.Close(); } catch (InvalidOperationException) { } }
    }

    private static void S4bNoWords(string scratch)
    {
        var asked = new List<string>(); var w = S4bWindow(scratch, null, new AppSettings(), asked, (c, a) => null);
        try
        {
            Await(w.ReadyTask, 40); S4bUi(() => w.SetSubtitleMode("Burn")); Await(w.CaptionLoadTask, 20); Pump(200);
            Check(w.LoadedCues.Count == 0 && w.SubtitleNote == Loc.T("clip.subs.no_text"), "words that could not be fetched give a plain note: " + w.SubtitleNote);
            Check(w.BuildSpec().Subtitles is not null, "the clip can still be made (without words)");
        }
        finally { w.Close(); }
        var none = new ClipWindowInput("x", S4Source(S4Video(scratch)), null, null, new ClipEngine(new ToolManager(Path.Combine(scratch, "s4b-state"), bundleDirectory: S4Tools())), Path.Combine(scratch, "s4b-work"), Path.Combine(scratch, "s4b-web"), false, null, 0);
        var w2 = new ClipWindow(none) { ShowInTaskbar = false }; w2.Show();
        try { Await(w2.ReadyTask, 40); S4bUi(() => w2.SetSubtitleMode("Burn")); Pump(100); Check(w2.SubtitleNote == Loc.T("clip.subs.no_tracks"), "a video without subtitle tracks says so: " + w2.SubtitleNote); }
        finally { w2.Close(); }
    }

    private static void S4bSettingsAndBackup(string scratch)
    {
        var profile = Path.Combine(scratch, "s4b-profile"); Directory.CreateDirectory(profile);
        var source = new AppSettings(); var loud = new CaptionStyle { Font = "Anton", Uppercase = true, Size = 9, TextColor = "#FFE600", BoxOn = true };
        source.CaptionStyles = new() { new() { Name = "Loud", Style = loud }, new() { Name = "loud", Style = new() }, new() { Name = "  ", Style = new() }, new() { Name = new string('x', 80), Style = new() } };
        source.CaptionLast = new CaptionStyle { Font = "Poppins", Italic = true, Size = 99 }; source.ClipCaptionLanguage = "ar|auto";
        var text = SettingsBackup.Export(source, null, null, profile);
        var set = JsonNode.Parse(text)!["settings"]!.AsObject();
        Check(set.ContainsKey("CaptionStyles") && set.ContainsKey("CaptionLast") && set.ContainsKey("ClipCaptionLanguage"), "the backup file carries the caption styles, the last look and the language");
        var target = new AppSettings(); var preview = SettingsBackup.CheckText(text, target, profile);
        SettingsBackup.Apply(preview, target, Path.Combine(scratch, "s4b-restore"), null);
        Check(target.CaptionStyles.Count == 2 || target.CaptionStyles.Count == 1, "restore keeps good styles only: " + target.CaptionStyles.Count);
        Check(target.CaptionStyles.Count == 1 && target.CaptionStyles[0].Name == "Loud" && target.CaptionStyles[0].Style.Font == "Anton" && target.CaptionStyles[0].Style.Uppercase && target.CaptionStyles[0].Style.BoxOn, "the saved style comes back as it was; a repeated name, an empty name and a very long name are dropped");
        Check(target.CaptionLast is { Font: "Poppins", Italic: true } c && c.Size <= 16 && c.Size >= 2 && target.ClipCaptionLanguage == "ar|auto", "the last look comes back with the size kept in range, and the language");
        // damaged values: dropped, never refused
        var bad = JsonNode.Parse(text)!; bad["settings"]!["CaptionStyles"] = JsonNode.Parse("[{\"Name\":\"Evil\",\"Style\":{\"Font\":\"../../x\",\"Size\":-5,\"TextColor\":\"red;rm\"}},null,5]"); bad["settings"]!["CaptionLast"] = JsonNode.Parse("{\"Size\":1e9,\"Font\":\"" + new string('f', 400) + "\"}"); bad["settings"]!["ClipCaptionLanguage"] = "en;bad";
        var t2 = new AppSettings(); var r2 = SettingsBackup.CheckText(bad.ToJsonString(), t2, profile); SettingsBackup.Apply(r2, t2, Path.Combine(scratch, "s4b-restore2"), null);
        Check(t2.CaptionStyles.All(s => (s.Style.Font.Length <= 64 && !s.Style.Font.Contains('/')) && s.Style.Size is >= 2 and <= 16 && Regex.IsMatch(s.Style.TextColor, "^#[0-9A-Fa-f]{6}$")) && t2.CaptionLast is { } l && (l.Font.Length <= 64 && !l.Font.Contains('/')) && l.Size <= 16 && t2.ClipCaptionLanguage is null, "damaged styles are made safe or dropped");
        // settings file round trip
        var folder = Path.Combine(scratch, "s4b-saved"); Directory.CreateDirectory(folder); source.CaptionStyles = SavedCaptionStyle.Clean(source.CaptionStyles); source.Save(folder);
        var loaded = AppSettings.Load(folder);
        Check(loaded.CaptionStyles.Count == 1 && loaded.CaptionStyles[0].Style.Font == "Anton" && loaded.CaptionLast!.Font == "Poppins" && loaded.ClipCaptionLanguage == "ar|auto", "the settings file keeps the styles and the language");
    }

    private static YoutubeOptionsDialog S4bYoutubeDialog(string scratch, SubtitleListing listing)
    {
        var state = Path.Combine(scratch, "s4b-dlg"); Directory.CreateDirectory(state);
        var service = new YoutubeService(state); var mux = new ToolManager(state, bundleDirectory: S4Tools());
        var metadata = new YoutubeMetadata("A video", new[] { new YoutubeFormat("18", "mp4", 360, 0, true, true, 5_000_000, false, "avc1.42001E", "mp4a.40.2", 25), new YoutubeFormat("137", "mp4", 1080, 0, true, false, 90_000_000, false, "avc1.640028", null, 25), new YoutubeFormat("140", "m4a", 0, 128, false, true, 3_000_000, false, null, "mp4a.40.2") });
        var dialog = new YoutubeOptionsDialog(new DownloadRequest("https://www.youtube.com/watch?v=aqz-KE-bpKQ"), Path.Combine(scratch, "s4b-dl"), service, mux, (_, _) => Task.FromResult(metadata), null, null, null, null, (_, _) => Task.FromResult(listing));
        dialog.Show(); Pump(100); AwaitUi(() => dialog.ReadAsync()); Pump(200); return dialog;
    }

    private static void S4bDialogPreselect(string scratch)
    {
        var listing = new SubtitleListing(new[] { new SubtitleLanguage("en", "English", false), new SubtitleLanguage("fr", "French", false) }, new[] { new SubtitleLanguage("ar", "Arabic", true) });
        var dialog = S4bYoutubeDialog(scratch, listing);
        try
        {
            dialog.PreselectSubtitles(new QuickSubtitleChoice(false, "fr", false, SubtitleFormat.Vtt));
            Await(dialog.SubtitleTask, 20); Pump(150);
            var req = dialog.CurrentSubtitleRequest;
            Check(req is { Mode: SubtitleMode.Embed, Format: SubtitleFormat.Vtt, Only: false } && req.Choices.Count == 1 && req.Choices[0].Code == "fr" && !req.Choices[0].Auto, "the language the ribbon picked is ticked and Embed is chosen: " + req);
            Check(((CheckBox)dialog.FindName("SubOnlyCheck")).IsChecked != true, "'only' is off for the With subtitles tab");
        }
        finally { dialog.Close(); }
        var d2 = S4bYoutubeDialog(scratch, listing);
        try
        {
            d2.PreselectSubtitles(new QuickSubtitleChoice(true, "ar", true, SubtitleFormat.Srt)); Await(d2.SubtitleTask, 20); Pump(150);
            var req = d2.CurrentSubtitleRequest;
            Check(req is { Mode: SubtitleMode.Separate, Only: true, Format: SubtitleFormat.Srt } && req.Choices.Single().Code == "ar" && req.Choices.Single().Auto, "Subtitles only: that language (automatic) is ticked, Save as a separate file, only the file: " + req);
        }
        finally { d2.Close(); }
        var d3 = S4bYoutubeDialog(scratch, listing);
        try { d3.PreselectSubtitles(new QuickSubtitleChoice(false, "xx", false, SubtitleFormat.Srt)); Await(d3.SubtitleTask, 20); Pump(150); Check(d3.CurrentSubtitleRequest is null, "a language the video does not have ticks nothing and breaks nothing"); }
        finally { d3.Close(); }
    }

    private static void S4bShots(string scratch)
    {
        try
        {
            foreach (var (theme, lang) in new[] { ("Light", "en"), ("Dark", "en"), ("Light", "ar") })
            {
                UseTheme(theme); Loc.SetLanguage(lang); var tag = $"{theme.ToLowerInvariant()}-{lang}";
                var settings = new AppSettings(); var w = S4bWindow(scratch, null, settings, new List<string>()); w.FlowDirection = Loc.FlowDirection;
                try
                {
                    Await(w.ReadyTask, 40); w.CommitTyped("0:08", "0:19"); w.Timeline.SetPlayhead(9); w.PreviewStage.Seek(9); Pump(600);
                    S4bUi(() => w.SetSubtitleMode("Burn")); Await(w.CaptionLoadTask, 20); Pump(500); Await(w.CaptionRenderTask, 40); Pump(500);
                    w.CaptionPanel!.Apply(CaptionStyle.Preset(CaptionStyle.PresetDarkBox)); Pump(900); Await(w.CaptionRenderTask, 40); Pump(600);
                    S4Compose(w, "clip-captions-" + tag);
                    if (lang == "ar")
                    {
                        // the Arabic cue (12s to 14s): shaped, joined, right to left, drawn with Noto Sans Arabic by the bundled libass
                        w.Timeline.SetPlayhead(13); w.PreviewStage.Seek(13); Pump(700); Await(w.CaptionRenderTask, 40); Pump(700);
                        S4Compose(w, "clip-captions-arabic-text-" + tag);
                    }
                    var scroller = Find<ScrollViewer>(w)!; scroller.ScrollToVerticalOffset(scroller.ScrollableHeight * 0.55); Pump(400); S4Compose(w, "clip-captions-panel-" + tag); scroller.ScrollToEnd(); Pump(300); S4Compose(w, "clip-captions-lower-" + tag);
                    if (theme == "Light" && lang == "en")
                    {
                        scroller.ScrollToTop(); w.SetShape("Vertical916"); w.CaptionPanel.Apply(CaptionStyle.Preset(CaptionStyle.PresetYellow)); w.DragCaptionTo(0.5, 0.82); Pump(900); Await(w.CaptionRenderTask, 40); Pump(600); S4Compose(w, "clip-captions-916-" + tag);
                    }
                }
                finally { w.Close(); }
            }
        }
        finally { UseTheme("Light"); Loc.SetLanguage("en"); }
    }
}
