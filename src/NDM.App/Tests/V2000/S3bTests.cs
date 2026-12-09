// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using NDM.App;
using NDM.App.Localization;
using NDM.Core;
using NDM.Tests;

/// <summary>2.1.0 stage S3b app tests: "Explore the site" in the link grabber window (item 37). The crawl runs for real against the loopback fixture site (127.0.0.1 only); the confirmation question is answered by a stand-in.</summary>
internal static partial class V2000Tests
{
    private static readonly string[] S3bKeys =
    {
        "grab.explore.title", "grab.explore.intro", "grab.explore.depth", "grab.explore.depth_tip", "grab.explore.page_limit", "grab.explore.parallel", "grab.explore.speed", "grab.explore.types",
        "grab.explore.type.all", "grab.explore.type.pictures", "grab.explore.type.video", "grab.explore.type.music", "grab.explore.type.documents", "grab.explore.type.archives", "grab.explore.type.programs", "grab.explore.type.custom",
        "grab.explore.types_custom", "grab.explore.include", "grab.explore.exclude", "grab.explore.patterns_tip", "grab.explore.other_sites", "grab.explore.stay_below", "grab.explore.btn.start", "grab.explore.btn.stop", "grab.explore.tip.start",
        "grab.explore.status", "grab.explore.current", "grab.explore.done", "grab.explore.done_stopped", "grab.explore.done_page_limit", "grab.explore.done_files_limit", "grab.explore.done_rate_limit", "grab.explore.refused_note", "grab.explore.asked_cap",
        "grab.explore.hint_browser", "grab.explore.private_title", "grab.explore.private_text", "grab.explore.err.no_start", "grab.explore.err.numbers"
    };
    private static string S3bShots() { var f = Environment.GetEnvironmentVariable("NEODM_SHOTS") ?? @"F:\NDM\artifacts\s3b-shots"; Directory.CreateDirectory(f); return f; }
    private static void S3bShot(Window window, string name)
    {
        window.UpdateLayout();
        var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap(Math.Max(1, (int)window.ActualWidth), Math.Max(1, (int)window.ActualHeight), 96, 96, PixelFormats.Pbgra32); bmp.Render(window);
        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder(); enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
        using var file = File.Create(Path.Combine(S3bShots(), name + ".png")); enc.Save(file);
    }

    private static void S3bLocalized()
    {
        var english = new Dictionary<string, string>();
        try
        {
            foreach (var lang in new[] { "en", "ar", "de", "es", "fr", "ja", "pt-BR", "ru", "tr", "zh-Hans" })
            {
                Loc.SetLanguage(lang);
                foreach (var key in S3bKeys)
                {
                    var text = Loc.T(key, "a", "b", "c", "d", "e");
                    Check(text.Length > 0 && text != key, $"{lang}: {key} is translated");
                    Check(!text.Contains('\u2014'), $"{lang}: {key} has no em dash");
                    Loc.SetLanguage("en"); var en = Loc.T(key); Loc.SetLanguage(lang);
                    int Holes(string v) => System.Text.RegularExpressions.Regex.Matches(v, @"\{\d\}").Count;
                    Check(Holes(Loc.T(key)) == Holes(en), $"{lang}: {key} keeps its {{n}} places");
                    if (lang != "en" && key.StartsWith("grab.explore.type.") is false && key != "grab.explore.btn.stop") Check(Loc.T(key) != en || key == "grab.explore.type.video", $"{lang}: {key} is not left in English");
                }
            }
        }
        finally { Loc.SetLanguage("en"); }
    }

    private static LinkGrabberWindow NewGrabber(DownloadManager manager, AppSettings settings, string text, bool show = true)
    {
        var window = new LinkGrabberWindow(manager, settings, text) { ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = 10, Top = 10 };
        if (show) { window.Show(); Pump(120); }
        return window;
    }

    private static void S3bExploreEndToEnd(string scratch)
    {
        using var site = new CrawlSite(); using var other = new CrawlSite(); CrawlFixtureSite.Build(site, other);
        var settings = new AppSettings { DownloadDirectory = Path.Combine(scratch, "dl-explore") };
        var asked = new List<string>(); Dialogs.Override = (_, text, _, _, _, _) => { asked.Add(text); return MessageBoxResult.Yes; };
        var m = FaultManager(scratch, 5);
        try
        {
            using (m)
            {
                var start = site.Url("/site/index.html");
                var w = NewGrabber(m, settings, start);
                Check(w.Logic.Entries.Count == 1, "the pasted page link is one row, as before");
                var expander = (Expander)w.FindName("ExploreExpander"); Check(!expander.IsExpanded && !w.Exploring, "the explore panel is closed by default and nothing runs");
                Check(w.Logic.Entries.Count == 1 && site.Requests.Count == 0, "the plain paste flow reads no page: " + site.Requests.Count);
                expander.IsExpanded = true; Pump(80);
                Check(((ComboBox)w.FindName("ExploreDepth")).SelectedIndex == 1 && ((TextBox)w.FindName("ExplorePages")).Text == "200" && ((ComboBox)w.FindName("ExploreParallel")).SelectedIndex == 2, "defaults: depth 1, 200 pages, 3 at once");
                Check(((CheckBox)w.FindName("ExploreOther")).IsChecked != true && ((CheckBox)w.FindName("ExploreBelow")).IsChecked == true, "other sites off, stay in the start folder on");
                ((ComboBox)w.FindName("ExploreDepth")).SelectedIndex = 0;
                w.CrawlOptionsHook = o => { o.PageTimeout = TimeSpan.FromSeconds(10); o.AskTimeout = TimeSpan.FromSeconds(5); };
                AwaitUi(() => w.ExploreAsync());
                Check(asked.Count == 1 && asked[0].Contains("127.0.0.1:" + site.Port), "a start page on this computer is confirmed once, naming the address: " + string.Join("|", asked));
                var rows = w.Logic.Entries.ToList();
                Check(rows.Count > 10 && w.LastCrawl is { Stop: CrawlStop.Completed, PagesRead: 1 }, "depth 0 collected the files of the start page: " + rows.Count);
                var report = rows.Single(r => r.Url.EndsWith("/site/files/report.pdf", StringComparison.Ordinal));
                Check(report.Selected && report.State == LinkState.Ready && report.Name == "report.pdf" && report.Host == "127.0.0.1", "a found file is a normal ticked row with its name");
                var zip = rows.Single(r => r.Url.EndsWith("download.php?id=5", StringComparison.Ordinal));
                Check(zip.Name == "report-5.zip" && zip.Size == 1234 && zip.State == LinkState.Online && zip.SizeText.Length > 1, "an asked address shows the server's name and size: " + zip.Name + " " + zip.SizeText);
                var startRow = rows.Single(r => r.Url == start); Check(!startRow.Selected, "the start page itself is not ticked for download");
                var status = ((TextBlock)w.FindName("ExploreStatus")).Text; Check(status.StartsWith("Finished.") && status.Contains(rows.Count - 1 + " files"), "the final line reports the numbers: " + status);
                // a second pass with more depth adds rows, never duplicates
                ((ComboBox)w.FindName("ExploreDepth")).SelectedIndex = 1; int before = rows.Count;
                AwaitUi(() => w.ExploreAsync());
                Check(w.Logic.Entries.Count > before && w.Logic.Entries.Select(r => r.Url).Distinct().Count() == w.Logic.Entries.Count, "a deeper pass adds new files and no duplicates: " + w.Logic.Entries.Count);
                // add to the queue goes through the normal grabber path
                var ticked = w.Logic.Entries.Count(r => r.Selected);
                var added = Await(Application.Current.Dispatcher.InvokeAsync(() => w.Logic.AddSelectedAsync(new GrabberDestination(null, null, false), false)).Task.Unwrap());
                Check(added.Added == ticked && m.Jobs.Count == ticked && m.Jobs.All(j => j.Url.StartsWith(site.Base)), "Add puts every ticked found file into the download list: " + added.Added + "/" + ticked);
                w.Close();

                // no start link, bad numbers
                var empty = NewGrabber(m, settings, "no links here"); ((Expander)empty.FindName("ExploreExpander")).IsExpanded = true;
                AwaitUi(() => empty.ExploreAsync());
                Check(((TextBlock)empty.FindName("ErrorText")).Text == Loc.T("grab.explore.err.no_start"), "no page link: a plain sentence");
                empty.Close();
                var bad = NewGrabber(m, settings, start); ((TextBox)bad.FindName("ExplorePages")).Text = "many";
                AwaitUi(() => bad.ExploreAsync());
                Check(((TextBlock)bad.FindName("ErrorText")).Text == Loc.T("grab.explore.err.numbers") && site.Count("/site/") == site.Requests.Count, "bad numbers: a plain sentence and no request: error='" + ((TextBlock)bad.FindName("ErrorText")).Text + "' site/=" + site.Count("/site/") + " all=" + site.Requests.Count + " " + string.Join(" ", site.Requests.Select(r => r.Method + " " + r.Target + "@" + r.At.ToString("ss.fff"))));
                // a link typed just before Explore is read first, and its read cannot wipe the error line later
                var typed = NewGrabber(m, settings, ""); ((TextBox)typed.FindName("LinksInput")).Text = start; ((TextBox)typed.FindName("ExplorePages")).Text = "many";
                AwaitUi(() => typed.ExploreAsync()); Pump(900);
                Check(((TextBlock)typed.FindName("ErrorText")).Text == Loc.T("grab.explore.err.numbers") && typed.Logic.Entries.Count == 1, "the error line stays after the pending read of the typed link: " + ((TextBlock)typed.FindName("ErrorText")).Text);
                typed.Close();
                bad.Close();
                // declining the local-address question starts nothing
                Dialogs.Override = (_, _, _, _, _, _) => MessageBoxResult.No; int seen = site.Requests.Count;
                var no = NewGrabber(m, settings, start); AwaitUi(() => no.ExploreAsync());
                Check(site.Requests.Count == seen && no.LastCrawl is null, "declining the question reads nothing");
                no.Close();
                Dialogs.Override = (_, _, _, _, _, _) => MessageBoxResult.Yes;

                // package grouping of parts found by a crawl
                var parts = NewGrabber(m, settings, site.Url("/site/parts/index.html")); ((ComboBox)parts.FindName("ExploreDepth")).SelectedIndex = 0;
                AwaitUi(() => parts.ExploreAsync());
                var groups = parts.Logic.FindGroups(parts.Logic.Entries.Where(r => r.Selected));
                Check(groups.Count == 1 && groups[0].Rows.Count == 3 && parts.PackageText.Length > 0 && parts.PackageHintText.Length > 0, "numbered parts found by the crawl group into one package: " + groups.Count + " '" + parts.PackageText + "'");
                parts.Close();

                // the browser-built hint
                var js = NewGrabber(m, settings, site.Url("/site/js/index.html"));
                AwaitUi(() => js.ExploreAsync());
                var hint = (TextBlock)js.FindName("ExploreHint");
                Check(hint.Visibility == Visibility.Visible && hint.Text == Loc.T("grab.explore.hint_browser") && hint.Text.Contains("NeoDM browser"), "a page that builds its links in the browser says so: " + hint.Text);
                js.Close();

                // the site asks for fewer requests
                var rl = NewGrabber(m, settings, site.Url("/rl/index.html")); ((ComboBox)rl.FindName("ExploreDepth")).SelectedIndex = 2;
                rl.CrawlOptionsHook = o => o.RetryAfterCap = TimeSpan.FromMilliseconds(50);
                AwaitUi(() => rl.ExploreAsync());
                Check(rl.LastCrawl?.Stop == CrawlStop.RateLimited && ((TextBlock)rl.FindName("ExploreStatus")).Text.StartsWith("The site asked for fewer requests"), "repeated 429 ends with a plain message: " + ((TextBlock)rl.FindName("ExploreStatus")).Text);
                rl.Close();
            }
        }
        finally { Dialogs.Override = null; }
    }

    private static void S3bStopAndLiveCounters(string scratch)
    {
        using var site = new CrawlSite(); using var other = new CrawlSite(); CrawlFixtureSite.Build(site, other);
        var settings = new AppSettings { DownloadDirectory = Path.Combine(scratch, "dl-explore-stop") };
        Dialogs.Override = (_, _, _, _, _, _) => MessageBoxResult.Yes;
        try
        {
            using var m = FaultManager(scratch, 5);
            var w = NewGrabber(m, settings, site.Url("/site/slow/0.html")); ((Expander)w.FindName("ExploreExpander")).IsExpanded = true;
            ((ComboBox)w.FindName("ExploreDepth")).SelectedIndex = 5; ((TextBox)w.FindName("ExplorePages")).Text = "300"; ((ComboBox)w.FindName("ExploreParallel")).SelectedIndex = 1;
            var task = Application.Current.Dispatcher.InvokeAsync(() => w.ExploreAsync()).Task.Unwrap();
            var spin = System.Diagnostics.Stopwatch.StartNew(); string live = "";
            while (spin.Elapsed < TimeSpan.FromSeconds(10)) { Pump(100); live = ((TextBlock)w.FindName("ExploreStatus")).Text; if (live.StartsWith("Pages read ") && w.Logic.Entries.Count > 4 && !live.StartsWith("Pages read 0")) break; }
            Check(w.Exploring && live.StartsWith("Pages read ") && live.Contains("files found") && live.Contains("failed") && live.Contains("waiting"), "live counters while it runs: " + live);
            Check(((Button)w.FindName("ExploreStopButton")).Visibility == Visibility.Visible && !((Button)w.FindName("ExploreButton")).IsEnabled, "Stop shows and Explore waits");
            Check(((TextBlock)w.FindName("ExploreCurrent")).Text.StartsWith("Reading: http://127.0.0.1:"), "the page being read is shown: " + ((TextBlock)w.FindName("ExploreCurrent")).Text);
            S3bShot(w, "explore-running-light-en");
            ((Button)w.FindName("ExploreStopButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Await(task, 10);
            Check(w.LastCrawl?.Stop == CrawlStop.Cancelled && !w.Exploring && ((TextBlock)w.FindName("ExploreStatus")).Text.StartsWith("Stopped."), "Stop ends it politely: " + ((TextBlock)w.FindName("ExploreStatus")).Text);
            Check(w.Logic.Entries.Count > 4 && ((Button)w.FindName("ExploreStopButton")).Visibility == Visibility.Collapsed && ((Button)w.FindName("ExploreButton")).IsEnabled, "what was found stays and the buttons are back");
            var seen = site.Requests.Count; Pump(500); Check(site.Requests.Count == seen, "nothing is requested after Stop");
            // closing the window mid-crawl stops it
            var w2 = NewGrabber(m, settings, site.Url("/site/slow/0.html")); ((ComboBox)w2.FindName("ExploreDepth")).SelectedIndex = 5;
            var task2 = Application.Current.Dispatcher.InvokeAsync(() => w2.ExploreAsync()).Task.Unwrap(); Pump(500); w2.Close(); Await(task2, 10);
            Check(!w2.Exploring, "closing the window stops the crawl");
            w.Close();
        }
        finally { Dialogs.Override = null; }
    }

    private static void S3bShotsRun(string scratch)
    {
        using var site = new CrawlSite(); using var other = new CrawlSite(); CrawlFixtureSite.Build(site, other);
        var settings = new AppSettings { DownloadDirectory = Path.Combine(scratch, "dl-explore-shots") };
        Dialogs.Override = (_, _, _, _, _, _) => MessageBoxResult.Yes;
        try
        {
            using var m = FaultManager(scratch, 5);
            foreach (var (theme, lang) in new[] { ("Light", "en"), ("Dark", "en"), ("Forest", "de"), ("Light", "ar") })
            {
                UseTheme(theme); Loc.SetLanguage(lang); var tag = $"{theme.ToLowerInvariant()}-{lang}";
                var w = new LinkGrabberWindow(m, settings, site.Url("/site/index.html")) { ShowInTaskbar = false, FlowDirection = Loc.FlowDirection, WindowStartupLocation = WindowStartupLocation.Manual, Left = 10, Top = 5, Width = 960, Height = Math.Min(1040, SystemParameters.WorkArea.Height - 10) };
                w.Show(); Pump(150);
                ((Expander)w.FindName("ExploreExpander")).IsExpanded = true; Pump(150);
                S3bShot(w, "explore-options-" + tag);
                ((ComboBox)w.FindName("ExploreTypes")).SelectedIndex = 7; ((TextBox)w.FindName("ExploreCustomTypes")).Text = "pdf, zip, 7z"; ((TextBox)w.FindName("ExploreExclude")).Text = "*thumb*";
                ((ComboBox)w.FindName("ExploreDepth")).SelectedIndex = 1; Pump(80);
                AwaitUi(() => w.ExploreAsync()); Pump(200);
                S3bShot(w, "explore-done-" + tag);
                if (theme == "Light" && lang == "en")
                {
                    var js = new LinkGrabberWindow(m, settings, site.Url("/site/js/index.html")) { ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = 10, Top = 5, Width = 960, Height = Math.Min(1040, SystemParameters.WorkArea.Height - 10) };
                    js.Show(); Pump(120); ((Expander)js.FindName("ExploreExpander")).IsExpanded = true; AwaitUi(() => js.ExploreAsync()); Pump(200); S3bShot(js, "explore-browser-hint-" + tag); js.Close();
                }
                w.Close();
            }
        }
        finally { UseTheme("Light"); Loc.SetLanguage("en"); Dialogs.Override = null; }
    }
}
