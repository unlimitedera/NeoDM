// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using NDM.App;
using NDM.App.Localization;
using NDM.Core;
using NDM.Tests;

/// <summary>2.1.0 stage S3 app tests: the optional Checksum field (Add download and the properties), the progress line and the three choices after a mismatch, FTP and FTPS in Add download,
/// the link parser and the clipboard offer, and the plain FTP failure texts. The engine runs for real against the loopback fault and FTP fixtures (127.0.0.1 only).</summary>
internal static partial class V2000Tests
{
    private static string ShaLo(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
    private static string S3Shots() { var f = Environment.GetEnvironmentVariable("NEODM_SHOTS") ?? @"F:\NDM\artifacts\s3100-shots"; Directory.CreateDirectory(f); return f; }
    private static void S3Shot(Window window, string name)
    {
        window.UpdateLayout();
        var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap(Math.Max(1, (int)window.ActualWidth), Math.Max(1, (int)window.ActualHeight), 96, 96, PixelFormats.Pbgra32); bmp.Render(window);
        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder(); enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
        using var file = File.Create(Path.Combine(S3Shots(), name + ".png")); enc.Save(file);
    }
    
    private static readonly string[] S3Keys =
    {
        "add.expander.more_options", "add.label.checksum", "add.a11y.checksum", "add.text.checksum_help", "add.text.checksum_kind", "error.not_a_checksum",
        "ftp.error.scheme", "ftp.error.server", "ftp.error.file", "ftp.error.chars", "ftp.error.escape", "ftp.error.port", "ftp.error.long", "ftp.error.path",
        "error.ftp_login", "error.ftp_notfound", "error.ftp_tls", "error.ftp_busy", "error.ftp_protocol",
        "checksum.label", "checksum.state.checking", "checksum.state.ok", "checksum.state.mismatch", "checksum.state.kept", "checksum.state.unreadable", "checksum.panel.text", "checksum.panel.unreadable",
        "checksum.panel.expected", "checksum.panel.actual", "checksum.btn.keep", "checksum.btn.download_again", "checksum.btn.ignore", "checksum.menu",
        "props.field.checksum", "props.field.checksum_state", "props.field.server_date", "props.btn.set_checksum", "props.a11y.checksum", "props.checksum.help", "props.checksum.waiting"
    };

    private static void S3Localized()
    {
        try
        {
            foreach (var lang in new[] { "en", "ar", "de", "es", "fr", "ja", "pt-BR", "ru", "tr", "zh-Hans" })
            {
                Loc.SetLanguage(lang);
                foreach (var key in S3Keys) Check(Loc.T(key, "a", "b") is { Length: > 0 } text && text != key, $"{lang}: {key} is translated");
                Check(Loc.T("add.text.enter_a_direct_http_or_https").Contains("FTP"), $"{lang}: the Add download hint names FTP");
                Check(Loc.T("checksum.state.checking", "42").Contains("42"), $"{lang}: the progress line carries the percent");
            }
        }
        finally { Loc.SetLanguage("en"); }
    }

    private static void S3AddWindowChecksum(string scratch)
    {
        var settings = new AppSettings { DownloadDirectory = Path.Combine(scratch, "dl-" + Guid.NewGuid().ToString("N")) };
        var window = new AddDownloadWindow("https://example.org/a.zip", settings) { ShowInTaskbar = false };
        window.Show(); Pump(80);
        var more = (Expander)window.FindName("MoreOptions"); var input = (TextBox)window.FindName("ChecksumInput"); var note = (TextBlock)window.FindName("ChecksumNote"); var error = (TextBlock)window.FindName("ValidationError");
        Check(!more.IsExpanded && more.Header is string h && h == "More options", "the field sits under a collapsed More options");
        Check(((TextBlock)window.FindName("Intro")).TextWrapping == TextWrapping.Wrap, "the longer hint wraps instead of being cut off");
        Check(note.Text == Loc.T("add.text.checksum_help"), "an empty field shows the help line");
        Accept(window);
        Check(window.Request is { Checksum: null }, "no value, no checksum on the request");
        var sha = ShaLo(new byte[] { 1, 2, 3 });
        input.Text = "SHA-256 " + sha.ToUpperInvariant(); Pump(40);
        Check(note.Text == "SHA-256 checksum", "a recognised value says what it is: " + note.Text);
        input.Text = "hello world"; Pump(40);
        Check(note.Text == "This is not a checksum.", "text that is not a checksum says so right away");
        more.IsExpanded = false; ResetRequest(window); Accept(window);
        Check(error.Text == "This is not a checksum." && more.IsExpanded, "pressing Add with a bad value shows the refusal and opens More options: " + error.Text);
        input.Text = sha + "  setup.zip"; Pump(40); error.Text = ""; Accept(window);
        Check(window.Request is { } r && r.Checksum == "sha-256:" + sha, "a checksum-file line is accepted and saved in its short form: " + window.Request?.Checksum);
        window.Close();
        foreach (var (typed, algo) in new[] { (Convert.ToHexString(MD5.HashData(new byte[] { 1 })), "MD5"), (Convert.ToHexString(SHA1.HashData(new byte[] { 1 })), "SHA-1"), (Convert.ToHexString(SHA384.HashData(new byte[] { 1 })), "SHA-384"), (Convert.ToHexString(SHA512.HashData(new byte[] { 1 })), "SHA-512") })
        {
            var w = new AddDownloadWindow("https://example.org/a.zip", settings) { ShowInTaskbar = false }; w.Show(); Pump(40);
            ((TextBox)w.FindName("ChecksumInput")).Text = typed; Pump(30);
            Check(((TextBlock)w.FindName("ChecksumNote")).Text == algo + " checksum", $"{algo} is found by its length");
            Accept(w); Check(w.Request is { } rr && rr.Checksum!.StartsWith(algo.ToLowerInvariant() + ":"), $"{algo} reaches the request"); w.Close();
        }
    }

    private static void ResetRequest(AddDownloadWindow w) => typeof(AddDownloadWindow).GetProperty("Request")!.SetValue(w, null);

    private static void S3AddWindowFtp(string scratch)
    {
        var settings = new AppSettings { DownloadDirectory = Path.Combine(scratch, "dl-" + Guid.NewGuid().ToString("N")) };
        var window = new AddDownloadWindow("ftp://files.example.org/pub/disc.iso", settings) { ShowInTaskbar = false };
        window.Show(); Pump(80);
        var error = (TextBlock)window.FindName("ValidationError"); var url = (TextBox)window.FindName("UrlInput");
        Accept(window);
        Check(window.Request is { } r && r.Url == "ftp://files.example.org/pub/disc.iso" && error.Text == "", "an ftp:// link is accepted in Add download: " + error.Text);
        foreach (var (typed, key) in new[] { ("ftp://host.example/", "ftp.error.file"), ("ftp://", "ftp.error.server"), ("ftp://host.example/a%0d%0aDELE%20x", "ftp.error.chars"), ("ftp://host.example/a%zz", "ftp.error.escape"), ("ftp://host.example:70000/f", "ftp.error.port"), ("ftp://host.example/../x", "ftp.error.path") })
        {
            url.Text = typed; Pump(20); ResetRequest(window); Accept(window);
            Check(window.Request is null && error.Text == Loc.T(key), $"{typed.Replace("%", "%")}: refused in plain words ({key}): {error.Text}");
        }
        url.Text = "ftps://secure.example.org/a.bin"; Pump(20); Accept(window);
        Check(window.Request is { } s && s.Url == "ftps://secure.example.org/a.bin", "ftps:// is accepted too");
        window.Close();
        Loc.SetLanguage("de");
        try
        {
            var w = new AddDownloadWindow("ftp://host.example/", settings) { ShowInTaskbar = false }; w.Show(); Pump(50); Accept(w);
            Check(((TextBlock)w.FindName("ValidationError")).Text == Loc.T("ftp.error.file") && Loc.T("ftp.error.file") != "The address does not name a file.", "the refusal follows the language");
            w.Close();
        }
        finally { Loc.SetLanguage("en"); }
    }

    private static (DownloadManager M, string Id) FinishedJob(string scratch, FaultServer server, string name, string? checksum)
    {
        var m = FaultManager(scratch, 5);
        var job = m.AddAsync(new(server.FileUrl, name, Checksum: checksum)).GetAwaiter().GetResult();
        WaitFor(() => JobOf(m, job.Id).Status == "Completed", "download");
        return (m, job.Id);
    }

    private static void S3PropertiesChecksum(string scratch)
    {
        using var server = new FaultServer(1_000_000);
        var (m, id) = FinishedJob(scratch, server, "props.bin", null);
        using (m)
        {
            var window = new PropertiesWindow(new DownloadRow(JobOf(m, id)), m) { ShowInTaskbar = false }; window.Show(); Pump(100);
            var edit = (FrameworkElement)window.FindName("ChecksumEdit"); var input = (TextBox)window.FindName("ChecksumInput"); var button = (Button)window.FindName("SetChecksumButton");
            Check(edit.Visibility == Visibility.Visible && input.Text == "", "the properties offer the Checksum field for a plain download");
            input.Text = "not a checksum"; button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(60);
            Check(window.ChecksumMessageText == "This is not a checksum." && JobOf(m, id).PastedChecksum is null, "a bad value is refused in the window and nothing is saved");
            input.Text = ShaLo(server.Payload) + "  props.bin"; button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            WaitFor(() => JobOf(m, id).ChecksumState == ChecksumStates.Ok, "check");
            Pump(900);
            var fields = (ItemsControl)window.FindName("Fields");
            Check(fields.Items.OfType<PropertyField>().Any(f => f.Label == Loc.T("props.field.checksum_state") && f.Value.StartsWith("Checksum OK")), "the details show the result: " + string.Join(" | ", fields.Items.OfType<PropertyField>().Select(f => f.Value)));
            input.Text = ""; button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(60);
            Check(JobOf(m, id).PastedChecksum is null && JobOf(m, id).ChecksumState == "", "an empty field clears it");
            window.Close();
            var torrent = new DownloadRow(JobOf(m, id));
            var plain = new PropertiesWindow(torrent) { ShowInTaskbar = false }; plain.Show(); Pump(40);
            Check(((FrameworkElement)plain.FindName("ChecksumEdit")).Visibility == Visibility.Collapsed, "without a manager the window stays read-only");
            plain.Close();
        }
    }

    private static void S3RowStates()
    {
        DownloadRow R(string state, string? actual = null, long done = 0, long total = 0) => new(JobWith(j => { SetJob(j, "Status", "Completed"); SetJob(j, "PastedChecksum", "sha-256:" + new string('a', 64)); SetJob(j, "ChecksumState", state); SetJob(j, "ChecksumActual", actual); SetJob(j, "ChecksumCheckedBytes", done); SetJob(j, "ChecksumTotalBytes", total); }));
        var checking = R(ChecksumStates.Checking, null, 420, 1000);
        Check(checking.ChecksumPercent == 42 && checking.IsChecksumChecking && checking.ChecksumText == "Checking the checksum… 42%" && checking.StatusDisplay == "Completed  ·  Checking the checksum… 42%", "checking shows the percent next to Completed: " + checking.StatusDisplay);
        var ok = R(ChecksumStates.Ok);
        Check(ok.ChecksumText == "Checksum OK" && !ok.OffersChecksumChoice && ok.StatusKind == "Completed", "an OK result is plain and green");
        var bad = R(ChecksumStates.Mismatch, new string('b', 64));
        Check(bad.ChecksumText == "Checksum does not match" && bad.OffersChecksumChoice && bad.StatusKind == "Failed" && bad.StatusTip == Loc.T("checksum.menu") && bad.ChecksumValuesText.Contains(new string('a', 64)) && bad.ChecksumValuesText.Contains(new string('b', 64)), "a mismatch is red, offers the choice and shows both values");
        var kept = R(ChecksumStates.Kept);
        Check(kept.ChecksumText == "Checksum does not match (file kept)" && !kept.OffersChecksumChoice && kept.ChecksumProblem, "a kept file stays marked but is not asked about again");
        var gone = R(ChecksumStates.Unreadable);
        Check(gone.OffersChecksumChoice && gone.ChecksumPanelText == Loc.T("checksum.panel.unreadable"), "an unreadable file offers the choice with its own sentence");
        var none = new DownloadRow(JobWith(j => SetJob(j, "Status", "Completed")));
        Check(none.ChecksumText is null && none.StatusDisplay == "Completed", "no checksum, no extra text");
        var running = new DownloadRow(JobWith(j => { SetJob(j, "Status", "Downloading"); SetJob(j, "PastedChecksum", "sha-256:" + new string('a', 64)); }));
        Check(running.ChecksumText is null, "nothing is said before the file is finished");
        Loc.SetLanguage("de");
        try { Check(ok.ChecksumText == Loc.T("checksum.state.ok") && ok.ChecksumText != "Checksum OK" && bad.ChecksumPanelText.Contains("SHA-256"), "the texts follow the language"); }
        finally { Loc.SetLanguage("en"); }
        foreach (var code in new[] { "ftp-login", "ftp-notfound", "ftp-tls", "ftp-busy", "ftp-protocol" })
        {
            var failed = new DownloadRow(JobWith(j => { SetJob(j, "Status", "Failed"); SetJob(j, "ErrorCode", code); SetJob(j, "Error", "raw " + code); }));
            Check(failed.IsFtpFailure && failed.ErrorIsLocalized && failed.Error == Loc.T("error." + code.Replace('-', '_')) && !failed.Error!.StartsWith("error."), $"{code} has its own plain sentence");
        }
    }

    private static void S3ProgressPanel(string scratch)
    {
        using var server = new FaultServer(1_000_000);
        var wrong = "sha-256:" + ShaLo(new byte[] { 7 });
        var (m, id) = FinishedJob(scratch, server, "panel.bin", wrong);
        using (m)
        {
            WaitFor(() => JobOf(m, id).ChecksumState == ChecksumStates.Mismatch, "mismatch");
            var settings = new AppSettings { DownloadDirectory = Path.Combine(scratch, "dl-x") };
            var view = new DownloadProgressView(m, id, null, settings); Pump(200);
            var panel = (FrameworkElement)view.FindName("ChecksumPanel");
            Check(panel.Visibility == Visibility.Visible && ((TextBlock)view.FindName("ChecksumPanelText")).Text.Contains("SHA-256") && ((TextBox)view.FindName("ChecksumValues")).Text.Contains(ShaLo(server.Payload)), "the progress window offers the three choices with both values");
            ((Button)view.FindName("ChecksumKeepButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(300);
            Check(JobOf(m, id).ChecksumState == ChecksumStates.Kept && File.Exists(Path.Combine(m.FolderFor(new DownloadRequest(server.FileUrl)), "panel.bin")) && panel.Visibility == Visibility.Collapsed, "Keep leaves the file and closes the question");
            Check(((TextBlock)view.FindName("ChecksumLine")).Text == "Checksum does not match (file kept)", "the line stays as a note");
            ((Button)view.FindName("ChecksumIgnoreButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(100);
            // the kept state is not asked again, so the buttons did nothing; go through a fresh mismatch
            m.SetChecksum(id, wrong); WaitFor(() => JobOf(m, id).ChecksumState == ChecksumStates.Mismatch, "mismatch again"); Pump(300);
            ((Button)view.FindName("ChecksumIgnoreButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(300);
            Check(JobOf(m, id).PastedChecksum is null && JobOf(m, id).ChecksumState == "" && ((FrameworkElement)view.FindName("ChecksumLinePanel")).Visibility == Visibility.Collapsed, "Ignore forgets the checksum");
            m.SetChecksum(id, wrong); WaitFor(() => JobOf(m, id).ChecksumState == ChecksumStates.Mismatch, "mismatch third time"); Pump(300);
            ((Button)view.FindName("ChecksumAgainButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            WaitFor(() => JobOf(m, id).Status == "Completed" && JobOf(m, id).ChecksumState == ChecksumStates.Mismatch && Directory.GetFiles(Path.GetDirectoryName(JobOf(m, id).FilePath)!, "panel*.bin").Length == 2, "second copy", 60);
            Check(true, "Download again makes a second copy and never deletes the first");
            // the main-window click path (themed choice window, answered by the test hook)
            ChoiceWindow.Override = (_, title, text, labels) => { Check(labels.Length == 4 && labels[0] == "Keep the file" && labels[1] == "Download again" && labels[2] == "Ignore the checksum", "the choice window offers keep, download again, ignore and cancel"); return 2; };
            try { Check(ChecksumFlow.Ask(null, m, id) && JobOf(m, id).PastedChecksum is null, "the click on the status asks and applies the answer"); }
            finally { ChoiceWindow.Override = null; }
        }
    }

    private static void S3LinkParserAndClipboard()
    {
        var res = LinkParser.Parse("see ftp://files.example.org/pub/a.iso and FTPS://u:p%40ss@secure.example.org:990/dir/b.bin, https://ok.example/f sftp://no.example/x ftp://host.example/dir/ ftp://host.example/a%0d%0ab ftp://files.example.org/pub/a.iso#frag");
        Check(res.Links.Select(l => l.Url).SequenceEqual(new[] { "ftp://files.example.org/pub/a.iso", "FTPS://u:p%40ss@secure.example.org:990/dir/b.bin", "https://ok.example/f" }), "ftp and ftps links are found, directory links and escaped line breaks are not: " + string.Join(" ; ", res.Links.Select(l => l.Url)));
        Check(res.Links[0].Host == "files.example.org" && res.Links[1].Host == "secure.example.org" && res.Duplicates == 1 && res.Ignored >= 3, "hosts are read and a repeat with a #fragment counts once");
        var found = new List<string>(); uint seq = 1; string? clip = "x"; var now = new DateTime(2026, 5, 1, 12, 0, 0, DateTimeKind.Utc);
        var watcher = new ClipboardLinkWatcher(() => true, () => seq, () => clip, t => found.Add(t), () => now);
        watcher.Poll();
        clip = "ftp://a.example/one.iso\nftp://b.example/two.iso"; seq++; now = now.AddSeconds(30); watcher.Poll();
        Check(found.Count == 1 && found[0] == clip, "two copied ftp links offer the link grabber, like http links do");
        clip = "ftp://a.example/one.iso"; seq++; now = now.AddSeconds(30); watcher.Poll();
        Check(found.Count == 1, "a single link is not offered");
    }

    private static void S3FtpEndToEnd(string scratch)
    {
        using var ftp = new FtpServer { AllowAnonymous = false }; ftp.Users["bob"] = "good"; var data = FtpServer.MakeFile(1_200_000); ftp.Files["pub/disc.iso"] = data;
        var settings = new AppSettings { DownloadDirectory = Path.Combine(scratch, "dl-ftp") };
        var m = FaultManager(scratch, 5);
        using (m)
        {
            var window = new AddDownloadWindow($"ftp://bob:good@127.0.0.1:{ftp.Port}/pub/disc.iso", settings) { ShowInTaskbar = false }; window.Show(); Pump(60);
            ((TextBox)window.FindName("ChecksumInput")).Text = ShaLo(data); Accept(window);
            var request = window.Request!; window.Close();
            var job = m.AddAsync(request with { TargetDirectory = settings.DownloadDirectory }).GetAwaiter().GetResult();
            WaitFor(() => JobOf(m, job.Id).Status == "Completed", "ftp download");
            WaitFor(() => JobOf(m, job.Id).ChecksumState == ChecksumStates.Ok, "ftp checksum");
            var row = new DownloadRow(JobOf(m, job.Id));
            Check(row.IsFtp && row.FileName == "disc.iso" && !row.Url.Contains("good") && row.ServerDate == ftp.Modified && row.StatusDisplay.Contains("Checksum OK"), "the row shows an FTP job without its password, with the server date: " + row.Url);
            var props = PropertiesWindow.Build(row);
            Check(props.Any(f => f.Label == Loc.T("props.field.server_date")) && props.All(f => !f.Value.Contains("good")), "the properties show the server date and never the password");
            var view = new DownloadProgressView(m, job.Id, null, settings); Pump(200);
            Check(((FrameworkElement)view.FindName("MirrorSection")).Visibility == Visibility.Collapsed && ((Button)view.FindName("ChangeLinkButton")).Visibility == Visibility.Collapsed, "an FTP download has no mirror list and no Change link");
            var file = Path.Combine(settings.DownloadDirectory, "disc.iso");
            Check(File.Exists(file) && ShaLo(File.ReadAllBytes(file)) == ShaLo(data), "the file is exact");
        }
        using var wrong = new FtpServer { AllowAnonymous = false }; wrong.Users["bob"] = "good";
        var m2 = FaultManager(scratch, 5);
        using (m2)
        {
            var job = m2.AddAsync(new($"ftp://bob:bad@127.0.0.1:{wrong.Port}/x.bin")).GetAwaiter().GetResult();
            WaitFor(() => JobOf(m2, job.Id).Status == "Failed", "login failure");
            var row = new DownloadRow(JobOf(m2, job.Id));
            Check(row.IsFtpFailure && row.Error == Loc.T("error.ftp_login") && !row.Error!.Contains("bad"), "a refused login says so in plain words without the password: " + row.Error);
        }
    }

    private static void S3Shots(string scratch)
    {
        using var server = new FaultServer(1_000_000);
        var wrong = "sha-256:" + ShaLo(new byte[] { 7 });
        var (m, id) = FinishedJob(scratch, server, "ubuntu-26.04-desktop-amd64.iso", wrong);
        using var ftp = new FtpServer { BlockDelay = TimeSpan.FromMilliseconds(4) }; ftp.Files["pub/linux/distro/images/release-2026.iso"] = FtpServer.MakeFile(2_500_000);
        using (m)
        {
            WaitFor(() => JobOf(m, id).ChecksumState == ChecksumStates.Mismatch, "mismatch");
            var settings = new AppSettings { DownloadDirectory = Path.Combine(scratch, "dl-shots") };
            var goodSha = ShaLo(server.Payload);
            try
            {
                foreach (var (theme, lang) in new[] { ("Light", "en"), ("Dark", "en"), ("Light", "ar"), ("Forest", "de") })
                {
                    UseTheme(theme); Loc.SetLanguage(lang); var tag = $"{theme.ToLowerInvariant()}-{lang}";
                    var add = new AddDownloadWindow("https://example.org/files/setup-2026.zip", settings) { ShowInTaskbar = false, FlowDirection = Loc.FlowDirection, Left = 10, Top = 10, Height = 780, WindowStartupLocation = WindowStartupLocation.Manual };
                    add.Show(); Pump(150);
                    ((Expander)add.FindName("MoreOptions")).IsExpanded = true; ((TextBox)add.FindName("ChecksumInput")).Text = "SHA-256 " + goodSha; Pump(150);
                    S3Shot(add, "add-checksum-ok-" + tag);
                    ((TextBox)add.FindName("ChecksumInput")).Text = "hello"; Pump(100); S3Shot(add, "add-checksum-bad-" + tag);
                    ((TextBox)add.FindName("UrlInput")).Text = "ftp://files.example.org/pub/disc%0d%0a.iso"; ((TextBox)add.FindName("ChecksumInput")).Text = ""; Pump(60);
                    typeof(AddDownloadWindow).GetMethod("Accept_Click", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(add, new object?[] { null, new RoutedEventArgs() }); Pump(100);
                    S3Shot(add, "add-ftp-refused-" + tag); add.Close();

                    var host = new DownloadProgressWindow(m, id, null, settings) { ShowInTaskbar = false, Left = 10, Top = 10, Height = 800, WindowStartupLocation = WindowStartupLocation.Manual }; host.Show(); Pump(600);
                    var view = Find<DownloadProgressView>(host)!;
                    Check(((FrameworkElement)view.FindName("ChecksumPanel")).Visibility == Visibility.Visible, $"{tag}: the three choices are shown");
                    S3Shot(host, "progress-checksum-mismatch-" + tag); host.Close();

                    var props = new PropertiesWindow(new DownloadRow(JobOf(m, id)), m) { ShowInTaskbar = false, FlowDirection = Loc.FlowDirection, Left = 10, Top = 10, WindowStartupLocation = WindowStartupLocation.Manual };
                    props.Show(); Pump(250); S3Shot(props, "properties-checksum-" + tag); props.Close();
                }
                UseTheme("Light"); Loc.SetLanguage("en");
                var fm = FaultManager(scratch, 5);
                using (fm)
                {
                    var job = fm.AddAsync(new($"ftp://127.0.0.1:{ftp.Port}/pub/linux/distro/images/release-2026.iso", Checksum: "sha-256:" + ShaLo(ftp.Files["pub/linux/distro/images/release-2026.iso"]))).GetAwaiter().GetResult();
                    var fhost = new DownloadProgressWindow(fm, job.Id, null, settings) { ShowInTaskbar = false, Left = 10, Top = 10, Height = 800, WindowStartupLocation = WindowStartupLocation.Manual }; fhost.Show();
                    WaitFor(() => JobOf(fm, job.Id).DownloadedBytes > 900_000, "ftp progress"); Pump(200); S3Shot(fhost, "progress-ftp-light-en");
                    WaitFor(() => JobOf(fm, job.Id).Status == "Completed" && JobOf(fm, job.Id).ChecksumState == ChecksumStates.Ok, "ftp done"); Pump(500); S3Shot(fhost, "progress-ftp-done-light-en");
                    UseTheme("Dark"); fhost.Close();
                    var fhost2 = new DownloadProgressWindow(fm, job.Id, null, settings) { ShowInTaskbar = false, Left = 10, Top = 10, Height = 800, WindowStartupLocation = WindowStartupLocation.Manual }; fhost2.Show(); Pump(600); S3Shot(fhost2, "progress-ftp-done-dark-en"); fhost2.Close();
                    var props = new PropertiesWindow(new DownloadRow(JobOf(fm, job.Id)), fm) { ShowInTaskbar = false, Left = 10, Top = 10, WindowStartupLocation = WindowStartupLocation.Manual }; props.Show(); Pump(250); S3Shot(props, "properties-ftp-dark-en"); props.Close();
                }
            }
            finally { UseTheme("Light"); Loc.SetLanguage("en"); }
        }
    }

    private static void S3GrabberFtp(string scratch)
    {
        using var ftp = new FtpServer(); ftp.Files["pub/a.iso"] = FtpServer.MakeFile(300_000); ftp.Files["pub/b.iso"] = FtpServer.MakeFile(200_000);
        var settings = new AppSettings { DownloadDirectory = Path.Combine(scratch, "dl-grab-ftp") };
        var m = FaultManager(scratch, 5);
        using (m)
        {
            var logic = new LinkGrabberLogic(m, settings);
            var summary = logic.Load($"look: {ftp.Url("pub/a.iso")} and {ftp.Url("pub/b.iso")} and ftp://host.example/dir/ and ftp://host.example/x%0d%0ay");
            Check(logic.Entries.Count == 2 && summary.Added == 2 && summary.Ignored >= 2 && logic.Entries.All(e => e.State == LinkState.Ready && e.Selected) && logic.Entries[0].Name == "a.iso" && logic.Entries[0].Host == "127.0.0.1", "the link grabber lists ftp links with their names and ignores directory and broken ones");
            AwaitUi(() => logic.CheckAsync(logic.Entries, CancellationToken.None));
            Check(logic.Entries[0].Size == 300_000 && logic.Entries[1].Size == 200_000 && logic.Entries.All(e => e.State == LinkState.Online), "the link check reads the size from the FTP server: " + logic.Entries[0].StatusText);
            var outcome = Await(Application.Current.Dispatcher.InvokeAsync(() => logic.AddSelectedAsync(new GrabberDestination(null, null, false), false)).Task.Unwrap());
            Check(outcome.Added == 2 && m.Jobs.All(j => j.Url.StartsWith("ftp://127.0.0.1:")), "Add to the queue makes two FTP downloads");
        }
    }
}
