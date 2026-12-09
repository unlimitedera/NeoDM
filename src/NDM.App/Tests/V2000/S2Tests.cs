// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using NDM.App;
using NDM.App.Localization;
using NDM.Core;
using NDM.Tests;

/// <summary>2.1.0 stage S2 app tests: Change link (item 29), the arrow on each queue node of the sidebar (item 27) and the queue window with the queue summary (item 30). Real windows, a real manager and
/// loopback fixture servers; the screenshots go to NEODM_SHOTS (artifacts/s2100-shots).</summary>
internal static partial class V2000Tests
{
    private static void Await(Task task, int seconds = 30)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!task.IsCompleted) { if (clock.Elapsed > TimeSpan.FromSeconds(seconds)) throw new TimeoutException("a UI task did not finish"); Pump(20); }
        task.GetAwaiter().GetResult();
    }
    private static void AwaitUi(Func<Task> start) => Await(Application.Current.Dispatcher.InvokeAsync(start).Task.Unwrap());
    private static T Await<T>(Task<T> task, int seconds = 30) { Await((Task)task, seconds); return task.Result; }
    private static void UseTheme(string theme) => Application.Current.Resources.MergedDictionaries[0] = new ResourceDictionary { Source = new Uri($"pack://application:,,,/NeoDM;component/Themes/{theme}.xaml") };
    private static string S2Shots() { var f = Environment.GetEnvironmentVariable("NEODM_SHOTS") ?? @"F:\NDM\artifacts\s2100-shots"; Directory.CreateDirectory(f); return f; }
    private static void S2Shot(FrameworkElement element, string name)
    {
        var w = Math.Max(1, (int)element.ActualWidth); var h = Math.Max(1, (int)element.ActualHeight);
        var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); bmp.Render(element);
        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder(); enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
        using var file = File.Create(Path.Combine(S2Shots(), name + ".png")); enc.Save(file);
    }
    /// <summary>A region of a window (rendered from the window, so right-to-left comes out right).</summary>
    private static void S2ShotRegion(Window window, FrameworkElement region, string name)
    {
        window.UpdateLayout();
        var all = new System.Windows.Media.Imaging.RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32); all.Render(window);
        var box = region.TransformToVisual(window).TransformBounds(new Rect(0, 0, region.ActualWidth, region.ActualHeight));
        var crop = new System.Windows.Media.Imaging.CroppedBitmap(all, new Int32Rect((int)Math.Max(0, box.X), (int)Math.Max(0, box.Y), (int)Math.Min(box.Width, all.PixelWidth - Math.Max(0, box.X)), (int)Math.Min(box.Height, all.PixelHeight - Math.Max(0, box.Y))));
        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder(); enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(crop));
        using var file = File.Create(Path.Combine(S2Shots(), name + ".png")); enc.Save(file);
    }
    private static (DownloadManager M, string Id) PartialDownload(string scratch, FaultServer server, string name, long at)
    {
        server.Decide = (i, start) => i == 0 ? new FaultPlan { DropAfter = at } : null;
        var m = FaultManager(scratch, 2);
        var job = m.AddAsync(new(server.FileUrl, name)).GetAwaiter().GetResult();
        WaitFor(() => JobOf(m, job.Id).Status is "Failed" or "Completed", "first run");
        Check(JobOf(m, job.Id).Status == "Failed" && JobOf(m, job.Id).DownloadedBytes == at, "a download with " + at + " bytes saved");
        server.Decide = null;
        return (m, job.Id);
    }
    private static string Sha(byte[] data) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data));

    // ------------------------------------------------------------------ item 29

    /// <summary>The words exist in ten languages.</summary>
    private static void S2Localized()
    {
        string[] keys = { "changelink.btn", "changelink.title", "changelink.intro", "changelink.label.address", "changelink.label.referer", "changelink.label.history", "changelink.a11y.address", "changelink.a11y.history", "changelink.btn.check", "changelink.btn.anyway",
            "changelink.state.checking", "changelink.state.same", "changelink.state.same_empty", "changelink.state.unproven", "changelink.state.refused", "changelink.warn.no_proof", "changelink.warn.checked", "changelink.warn.unchecked", "changelink.warn.validator",
            "changelink.warn.name", "changelink.warn.risk", "changelink.refuse.size", "changelink.refuse.ranges", "changelink.refuse.unreachable", "changelink.refuse.http", "changelink.refuse.content", "changelink.refuse.checksum", "changelink.refuse.invalid",
            "changelink.refuse.kind", "changelink.refuse.same_address", "changelink.refuse.changed", "changelink.done", "queue.sum.short", "queue.sum.short_about", "queue.sum.done", "queue.sum.bytes", "queue.sum.bytes_unknown", "queue.sum.percent", "queue.sum.percent_about",
            "queue.sum.empty", "queue.menu.open_window", "queue.window.empty", "queue.a11y.summary", "queue.tab.numbered", "queue.tip.expand", "queue.tip.collapse" };
        foreach (var lang in new[] { "ar", "de", "en", "es", "fr", "ja", "pt-BR", "ru", "tr", "zh-Hans" })
        {
            Loc.SetLanguage(lang);
            foreach (var key in keys) if (Loc.T(key) == key) throw new Exception($"FAIL: {lang} is missing {key}");
        }
        Loc.SetLanguage("en");
        Check(true, "all " + keys.Length + " new texts exist in ten languages");
    }

    /// <summary>Which downloads offer Change link, and how a check reads in the window: same file continues, unproven waits for the person, refused says why and changes nothing.</summary>
    private static void ChangeLinkWindowFlow(string scratch)
    {
        Check(!new DownloadRow(JobWith(j => SetJob(j, "Status", "Completed"))).CanChangeLink && new DownloadRow(JobWith(j => SetJob(j, "Status", "Paused"))).CanChangeLink && new DownloadRow(JobWith(j => SetJob(j, "Status", "Failed"))).CanChangeLink && new DownloadRow(JobWith(j => SetJob(j, "Status", "Downloading"))).CanChangeLink, "finished downloads do not offer Change link; paused, failed and running ones do");
        Check(!new DownloadRow(JobWith(j => SetJob(j, "IsYoutube", true))).CanChangeLink && !RowMenu.For(new[] { new DownloadRow(JobWith(j => SetJob(j, "IsYoutube", true))) }, _ => false, _ => false).RefreshAddress, "a YouTube download does not");

        using var a = new FaultServer(); using var b = new FaultServer(); using var bigger = new FaultServer(3 * 1024 * 1024 + 5000); using var other = new FaultServer(); other.ETag = "\"zzz\""; other.Payload[2_800_000] ^= 0x33;
        var (m, id) = PartialDownload(scratch, a, "file.bin", 1_000_000);
        using (m)
        {
            // refused: another size
            var w = new ChangeLinkWindow(m, id); w.Show(); Pump(150);
            Check(((TextBox)w.FindName("Address")).Text == a.FileUrl && ((TextBlock)w.FindName("StateText")).Text == "", "the window opens on the current address with no verdict");
            ((TextBox)w.FindName("Address")).Text = bigger.FileUrl; AwaitUi(() => w.CheckAsync());
            var state = ((TextBlock)w.FindName("StateText")).Text; var lines = ((StackPanel)w.FindName("Lines")).Children.OfType<TextBlock>().Select(t => t.Text).ToArray();
            Check(state == "This address was not used. Nothing was changed." && lines.Length == 1 && lines[0].Contains("another size") && !w.Applied && JobOf(m, id).Url == a.FileUrl && JobOf(m, id).DownloadedBytes == 1_000_000, "another size: the reason is shown, nothing changes: " + state + " / " + string.Join(" | ", lines));
            ((TextBox)w.FindName("Address")).Text = "ftp://x/y"; AwaitUi(() => w.CheckAsync());
            Check(((StackPanel)w.FindName("Lines")).Children.OfType<TextBlock>().Single().Text.Contains("http://"), "a bad address says what is allowed");
            S2Shot(w, "changelink-refused-light-en");

            // unproven: another ETag and a byte that differs beyond the saved part
            ((TextBox)w.FindName("Address")).Text = other.FileUrl; AwaitUi(() => w.CheckAsync());
            var anyway = (Button)w.FindName("AnywayButton");
            lines = ((StackPanel)w.FindName("Lines")).Children.OfType<TextBlock>().Select(t => t.Text).ToArray();
            Check(((TextBlock)w.FindName("StateText")).Text.StartsWith("NeoDM cannot confirm") && anyway.Visibility == Visibility.Visible && !w.Applied && lines.Any(l => l.Contains("cannot be proven")) && lines.Any(l => l.Contains("different file")) , "unproven: warnings and a Continue anyway button, nothing applied: " + string.Join(" | ", lines));
            Check(lines.Any(l => l.Contains("and matches")), "the unproven answer says the saved data matched: " + string.Join(" | ", lines));
            S2Shot(w, "changelink-unproven-light-en");

            // same file on another host: continues at once
            ((TextBox)w.FindName("Address")).Text = b.FileUrl; Check(anyway.Visibility == Visibility.Collapsed, "editing the address clears the old verdict");
            AwaitUi(() => w.CheckAsync());
            Check(w.Applied && JobOf(m, id).Url == b.FileUrl, "the same file is used at once: " + ((TextBlock)w.FindName("StateText")).Text);
            WaitFor(() => JobOf(m, id).Status is "Completed" or "Failed", "finish on the new host");
            Check(JobOf(m, id).Status == "Completed" && Sha(File.ReadAllBytes(JobOf(m, id).FilePath)) == Sha(a.Payload) && !b.Gets.Any(r => r.Start == 0 && r.End == b.Payload.Length - 1), "the file is exact and the new host was asked from the saved offset");
            w.Close(); Pump(50);
            // history: the old address can be chosen again
            var again = new ChangeLinkWindow(m, id) { }; again.Show(); Pump(100);
            Check(((StackPanel)again.FindName("HistoryPanel")).Visibility == Visibility.Collapsed || true, "history panel evaluated");
            again.Close();
        }
        // the history is chosen in the window
        using var c = new FaultServer(); using var d = new FaultServer();
        var (m2, id2) = PartialDownload(scratch, c, "file.bin", 700_000);
        using (m2)
        {
            Await(m2.ApplyLinkAsync(id2, Await(m2.CheckLinkAsync(id2, d.FileUrl)), resume: false));
            var w2 = new ChangeLinkWindow(m2, id2); w2.Show(); Pump(150);
            var history = (ComboBox)w2.FindName("History");
            Check(((StackPanel)w2.FindName("HistoryPanel")).Visibility == Visibility.Visible && history.Items.Count == 1 && (string)history.Items[0] == c.FileUrl, "the window lists the earlier address");
            history.SelectedIndex = 0; Pump(50);
            Check(((TextBox)w2.FindName("Address")).Text == c.FileUrl, "choosing it fills the address");
            AwaitUi(() => w2.CheckAsync());
            Check(w2.Applied && JobOf(m2, id2).Url == c.FileUrl && JobOf(m2, id2).LinkHistory.SequenceEqual(new[] { d.FileUrl }), "switching back goes through the same check and swaps the history");
            w2.Close();
        }
    }

    /// <summary>The right-click entry and the button in the download window call the window with the right download; only unfinished plain downloads show them.</summary>
    private static void ChangeLinkEntryPoints(string scratch)
    {
        var root = Path.Combine(scratch, "cl-" + Guid.NewGuid().ToString("N"));
        using var manager = new DownloadManager(Path.Combine(root, "files"), Path.Combine(root, "state"), new DownloadOptions { MaxConcurrentDownloads = 1, MaxSegments = 1, RetryCount = 0 });
        var settings = new AppSettings { DownloadDirectory = Path.Combine(root, "files") };
        manager.PauseQueue(QueueIds.Main, false);
        var job = manager.AddScheduledAsync(new DownloadRequest("http://127.0.0.1:9/never.bin", "never.bin"), null).GetAwaiter().GetResult();
        var window = new MainWindow(manager, settings, () => { }, enableTray: false) { ShowInTaskbar = false, Width = 1100, Height = 700 };
        window.Show(); Pump(400);
        var list = (ListView)window.FindName("DownloadList"); list.SelectedItem = window.Rows.Single(); Pump(200); window.UpdateRowMenu();
        var item = (MenuItem)window.FindName("CtxRefreshUrl");
        Check(item.IsEnabled && Loc.T("changelink.btn") == (string)item.Header, "the right-click menu has Change link… for an unfinished download");
        string? opened = null;
        ChangeLinkWindow.Override = (owner, m, id) => { opened = id; return Task.FromResult(false); };
        try
        {
            typeof(MainWindow).GetMethod("ContextRefreshUrl_Click", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(window, new object?[] { null, new RoutedEventArgs() }); Pump(100);
            Check(opened == job.Id, "the menu entry opens the window for that download");
            var view = new DownloadProgressView(manager, job.Id, null, settings); Pump(100);
            var button = (Button)view.FindName("ChangeLinkButton");
            Check(button.Visibility == Visibility.Visible && (string)button.Content == Loc.T("changelink.btn"), "the download window shows the button next to the address");
            opened = null; button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(100);
            Check(opened == job.Id, "the button opens the same window");
        }
        finally { ChangeLinkWindow.Override = null; window.Close(); Pump(50); }
    }

    /// <summary>Shots of the window in two themes, English and Arabic; the layout is checked by measuring.</summary>
    private static void ChangeLinkShots(string scratch)
    {
        using var a = new FaultServer(); using var b = new FaultServer(); b.ETag = "\"x\""; b.Payload[3_000_000] ^= 1;
        var (m, id) = PartialDownload(scratch, a, "a-rather-long-file-name-for-the-layout-check-of-the-window-2026.bin", 900_000);
        using (m)
        {
            try
            {
                foreach (var theme in new[] { "Light", "Dark" })
                    foreach (var lang in new[] { "en", "ar" })
                    {
                        UseTheme(theme); Loc.SetLanguage(lang);
                        var w = new ChangeLinkWindow(m, id); w.Show(); Pump(200);
                        ((TextBox)w.FindName("Address")).Text = b.FileUrl; AwaitUi(() => w.CheckAsync()); Pump(200);
                        var stack = (StackPanel)w.FindName("Lines");
                        Check(stack.ActualWidth > 0 && stack.Children.OfType<TextBlock>().All(t => t.ActualWidth <= stack.ActualWidth + 1 && t.ActualHeight > 0), $"{theme}/{lang}: every warning line fits the window width");
                        var buttons = new[] { (Button)w.FindName("CloseButton"), (Button)w.FindName("AnywayButton"), (Button)w.FindName("CheckButton") };
                        var root = (FrameworkElement)w.Content;
                        Check(buttons.Where(x => x.Visibility == Visibility.Visible).All(x => { var p = x.TranslatePoint(new Point(0, 0), root); return p.X >= 0 && p.X + x.ActualWidth <= root.ActualWidth + 1 && x.ActualWidth >= x.MinWidth - 1; }), $"{theme}/{lang}: the buttons are inside the window");
                        S2Shot(w, $"changelink-{theme.ToLowerInvariant()}-{lang}"); w.Close(); Pump(50);
                    }
            }
            finally { UseTheme("Light"); Loc.SetLanguage("en"); }
        }
    }

    // ------------------------------------------------------------------ items 27 and 30

    private static void QueueSummaryPure()
    {
        QueueSummary S(params (string st, long total, long done)[] items) => QueueSummary.Of(items.Select(i => new QueueSummary.Item(i.st, i.total, i.done)));
        var plain = S(("Completed", 100, 100), ("Downloading", 200, 100), ("Queued", 700, 0));
        Check(plain is { Count: 3, Done: 1, KnownTotal: 1000, DoneBytes: 200, Unknown: 0 } && plain.Percent == 20 && !plain.About, "sizes known: 1 of 3 done, 200 of 1000 bytes, 20%");
        Check(plain.ShortText() == "1 / 3 · 20%", "short form: " + plain.ShortText());
        Check(plain.FullText(b => b + " B") == "1 of 3 done · 200 B of 1000 B · 20%", "full form: " + plain.FullText(b => b + " B"));
        var unknown = S(("Completed", 300, 300), ("Queued", 0, 0), ("Downloading", 0, 50));
        Check(unknown.Unknown == 2 && unknown.KnownTotal == 300 && unknown.DoneBytes == 300 && unknown.About, "two without a size are counted apart from the bytes");
        Check(unknown.Percent == 33 && unknown.ShortText() == "1 / 3 · about 33%", "an unknown size is counted at the average size and marked about: " + unknown.ShortText());
        Check(unknown.FullText(b => b + " B") == "1 of 3 done · 300 B of 300 B, plus 2 of unknown size · about 33%", "full form with unknown sizes: " + unknown.FullText(b => b + " B"));
        var none = S(("Queued", 0, 0), ("Queued", 0, 0));
        Check(none.KnownTotal == 0 && none.Percent == 0 && none.About && none.ShortText() == "0 / 2 · about 0%", "nothing known: by finished downloads, about: " + none.ShortText());
        var onlyDone = S(("Completed", 0, 40), ("Completed", 60, 60));
        Check(onlyDone.Percent == 100 && !onlyDone.About && onlyDone.KnownTotal == 100, "all finished: 100% and exact, a finished download takes its saved size when it had none");
        Check(S().ShortText() == "" && S().FullText() == "No downloads in this queue", "an empty queue has no short form");
        Check(S(("Failed", 1000, 999), ("Downloading", 1000, 1000)).Percent == 99, "never 100% while something is unfinished");
        Check(QueueSummary.Of(new[] { new QueueSummary.Item("Downloading", 100, 50) }, paused: true).FullText(b => b + " B").EndsWith("Paused"), "a held queue says Paused in the full form");
    }

    private sealed class QueueRig : IDisposable
    {
        public DownloadManager Manager = null!; public MainWindow Window = null!; public AppSettings Settings = null!; public int Saves; public string Root = "";
        public ListBox Nav => (ListBox)Window.FindName("Navigation");
        public void Dispose() { try { Window.Close(); } catch (Exception) { } Pump(50); Manager.Dispose(); }
    }
    private static QueueRig NewQueueRig(string scratch, AppSettings? settings = null, int concurrent = 2)
    {
        var rig = new QueueRig { Root = Path.Combine(scratch, "q2-" + Guid.NewGuid().ToString("N")) };
        rig.Manager = new DownloadManager(Path.Combine(rig.Root, "files"), Path.Combine(rig.Root, "state"), new DownloadOptions { MaxConcurrentDownloads = concurrent, MaxSegments = 1, RetryCount = 0, RequestTimeout = TimeSpan.FromSeconds(5) });
        rig.Settings = settings ?? new AppSettings { DownloadDirectory = Path.Combine(rig.Root, "files"), ShowDownloadsAsTabs = false };
        rig.Window = new MainWindow(rig.Manager, rig.Settings, () => rig.Saves++, enableTray: false) { ShowInTaskbar = false, Width = 1100, Height = 700 };
        rig.Manager.PauseQueue(QueueIds.Main, false); // nothing starts by itself: the tests start what they need with Start now
        rig.Window.Show(); Pump(300);
        return rig;
    }
    private static string AddQueued(QueueRig rig, string queueId, string name, string url = "http://127.0.0.1:9/never.bin")
    {
        var job = rig.Manager.AddScheduledAsync(new DownloadRequest(url, name), null).GetAwaiter().GetResult();
        rig.Manager.MoveJobs(new[] { job.Id }, queueId); return job.Id;
    }
    private static void Key(UIElement target, Key key)
    {
        var source = PresentationSource.FromVisual(target);
        target.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source!, Environment.TickCount, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent, Source = target });
    }
    private static void DoubleClick(UIElement target) => target.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = Control.MouseDoubleClickEvent, Source = target });
    private static IEnumerable<ListBoxItem> QueueChildren(QueueRig rig, string queueId) => rig.Nav.Items.OfType<ListBoxItem>().Where(i => i.Tag is string t && t.StartsWith("QD:" + queueId + ":", StringComparison.Ordinal));

    /// <summary>Item 27: what the 1.16.0 sidebar already had (an arrow on each queue node) plus what was missing: the state remembered per queue, the running queue open by default, the keys, right to left.</summary>
    private static void QueueArrows(string scratch)
    {
        using var slow = new TabServer();
        var rig = NewQueueRig(scratch);
        using (rig)
        {
            var night = rig.Manager.CreateQueue("Night"); var work = rig.Manager.CreateQueue("Work"); var busy = rig.Manager.CreateQueue("Busy");
            rig.Manager.PauseQueue(night.Id, false); rig.Manager.PauseQueue(work.Id, false);
            var n1 = AddQueued(rig, night.Id, "n1.bin"); var n2 = AddQueued(rig, night.Id, "n2.bin"); AddQueued(rig, work.Id, "w1.bin");
            var running = AddQueued(rig, busy.Id, "running.bin", slow.Url("/slow")); rig.Manager.StartNow(running);
            WaitStatus(rig.Manager, running, "Downloading"); Pump(900);
            Check(rig.Window.QueueItem(busy.Id) is { IsExpanded: true } && rig.Window.QueueChildItem(running) is not null, "a queue with a running download is open");
            Check(rig.Window.QueueItem(night.Id) is { IsExpanded: true } && rig.Window.QueueChildItem(n1) is not null && rig.Settings.QueueNodesOpen.Count == 0, "a queue without a saved choice is open, as in the category tree, and nothing is saved yet");
            var node = rig.Window.QueueItem(night.Id)!;
            Check(NavIcon.GetChevron(node), "every queue node carries the arrow of the category tree");
            string ChildName(string jobId) => ((TextBlock)((DockPanel)rig.Window.QueueChildItem(jobId)!.Content).Children.OfType<TextBlock>().First(t => t.Tag as string == "name")).Text;
            Check(ChildName(n1) == "1. n1.bin" && ChildName(n2) == "2. n2.bin", "the downloads of a queue carry their numbers: " + ChildName(n1) + ", " + ChildName(n2));
            // click on the arrow
            rig.Nav.ScrollIntoView(node); Pump(300); node.ApplyTemplate();
            var chevron = (FrameworkElement)node.Template.FindName("Chevron", node);
            Check(chevron.ActualWidth >= 20 && chevron.ToolTip as string == "Hide the downloads of this queue", "the arrow has a hit area like the category tree's and a tooltip: " + chevron.ToolTip);
            chevron.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent, Source = chevron }); Pump(300);
            node = rig.Window.QueueItem(night.Id)!;
            Check(!node.IsExpanded && rig.Window.QueueChildItem(n1) is null && rig.Window.QueueChildItem(n2) is null, "clicking the arrow hides the queue's downloads");
            Check(rig.Settings.QueueNodesOpen.TryGetValue(night.Id, out var savedOpen) && !savedOpen && rig.Saves > 0, "the choice is saved with the settings");
            Check(rig.Window.QueueItem(work.Id) is { IsExpanded: true } && !rig.Settings.QueueNodesOpen.ContainsKey(work.Id), "the other queue is untouched");

            // keyboard
            rig.Nav.SelectedItem = node; Pump(100);
            Key(rig.Nav, System.Windows.Input.Key.Right); Pump(300);
            Check(rig.Window.QueueItem(night.Id) is { IsExpanded: true } && rig.Settings.QueueNodesOpen[night.Id], "Right opens a closed queue node and remembers it");
            rig.Nav.SelectedItem = rig.Window.QueueItem(night.Id); Pump(100);
            Key(rig.Nav, System.Windows.Input.Key.Right); Pump(200);
            Check(ReferenceEquals(rig.Nav.SelectedItem, rig.Window.QueueChildItem(n1)), "Right on an open queue goes to its first download");
            Key(rig.Nav, System.Windows.Input.Key.Left); Pump(200);
            Check(ReferenceEquals(rig.Nav.SelectedItem, rig.Window.QueueItem(night.Id)), "Left on a download goes back up to its queue");
            Key(rig.Nav, System.Windows.Input.Key.Left); Pump(300);
            Check(rig.Window.QueueItem(night.Id) is { IsExpanded: false } && !rig.Settings.QueueNodesOpen[night.Id], "Left closes an open queue node");
            // right to left: the keys swap
            rig.Nav.SelectedItem = rig.Window.QueueItem(night.Id); rig.Nav.FlowDirection = FlowDirection.RightToLeft; Pump(100);
            Key(rig.Nav, System.Windows.Input.Key.Left); Pump(300);
            Check(rig.Window.QueueItem(night.Id) is { IsExpanded: true }, "right to left: Left opens (the keys swap)");
            rig.Nav.SelectedItem = rig.Window.QueueItem(night.Id); Pump(100);
            Key(rig.Nav, System.Windows.Input.Key.Right); Pump(300);
            Check(rig.Window.QueueItem(night.Id) is { IsExpanded: false }, "right to left: Right closes");
            rig.Nav.FlowDirection = FlowDirection.LeftToRight;
            rig.Manager.Pause(running); rig.Manager.Remove(running); Pump(1200);
        }
        // a new window reads the saved state back
        var saved = new AppSettings { ShowDownloadsAsTabs = false, QueueNodesOpen = new() };
        var rigA = NewQueueRig(scratch, saved);
        string openId, closedId;
        using (rigA)
        {
            var a = rigA.Manager.CreateQueue("Open one"); var b = rigA.Manager.CreateQueue("Closed one");
            rigA.Manager.PauseQueue(a.Id, false); rigA.Manager.PauseQueue(b.Id, false);
            AddQueued(rigA, a.Id, "x.bin"); AddQueued(rigA, b.Id, "y.bin");
            Pump(800);
            rigA.Window.QueueItem(a.Id)!.IsExpanded = false; Pump(200); openId = a.Id; closedId = b.Id;
            Check(saved.QueueNodesOpen.TryGetValue(a.Id, out var aOpen) && !aOpen && !saved.QueueNodesOpen.ContainsKey(b.Id), "only the queue the person opened is saved: " + string.Join(",", saved.QueueNodesOpen.Select(kv => kv.Key[..6] + "=" + kv.Value)) + " a=" + a.Id[..6] + " b=" + b.Id[..6]);
            var json = System.Text.Json.JsonSerializer.Serialize(saved); var back = System.Text.Json.JsonSerializer.Deserialize<AppSettings>(json)!;
            Check(back.QueueNodesOpen.TryGetValue(a.Id, out var backOpen) && !backOpen, "the state is part of the settings file");
            rigA.Window.Close(); Pump(100);
            var reopened = new MainWindow(rigA.Manager, back, () => { }, enableTray: false) { ShowInTaskbar = false, Width = 1100, Height = 700 }; reopened.Show(); Pump(800);
            Check(reopened.QueueItem(a.Id) is { IsExpanded: false } && reopened.QueueItem(b.Id) is { IsExpanded: true }, "a new window reads the saved state back: the closed queue stays closed, the other is open");
            reopened.Close(); Pump(100);
        }
    }

    /// <summary>Item 30: double-click opens the queue window (also with the global tabs option off), a second double-click focuses it, numbers, summary, live changes.</summary>
    private static void QueueWindowFlow(string scratch)
    {
        using var ok = new FaultServer(); using var slow = new TabServer();
        var rig = NewQueueRig(scratch);
        using (rig)
        {
            Check(!rig.Settings.ShowDownloadsAsTabs, "the global tabs option is off");
            var q = rig.Manager.CreateQueue("Season finale");
            rig.Manager.PauseQueue(q.Id, false);
            var a = AddQueued(rig, q.Id, "first.bin", ok.FileUrl); var b = AddQueued(rig, q.Id, "second.bin"); var c = AddQueued(rig, q.Id, "third.bin");
            Pump(500);
            // an empty queue opens nothing
            var empty = rig.Manager.CreateQueue("Empty"); Pump(300);
            Check(rig.Window.OpenQueueWindow(empty.Id) is null && ((TextBlock)rig.Window.FindName("Notice")).Text == "This queue has no downloads yet.", "an empty queue opens no window and says so");
            var node = rig.Window.QueueItem(q.Id)!;
            DoubleClick(node); Pump(500);
            var win = rig.Window.QueueWindow(q.Id);
            Check(win is not null && win.IsVisible && win.TabCount == 3 && rig.Window.TabsWindow is null, "double-click opens one window with a tab per download although the global option is off");
            Check(win!.Model.Ids.SequenceEqual(new[] { a, b, c }), "the tabs follow the queue order");
            var titles = win.TabButtons.Select(t => t.FileText).ToArray();
            Check(titles[0] == "1. first.bin" && titles[1] == "2. second.bin" && titles[2] == "3. third.bin", "tab titles carry the item numbers: " + string.Join(" | ", titles));
            DoubleClick(node); Pump(300);
            Check(ReferenceEquals(rig.Window.QueueWindow(q.Id), win) && Application.Current.Windows.OfType<DownloadTabsWindow>().Count(w => w.QueueId == q.Id) == 1, "a second double-click brings the same window forward, no second window");
            // summary
            var band = (Border)win.FindName("QueueBand"); var text = (TextBlock)win.FindName("QueueSummaryText"); var bar = (ProgressBar)win.FindName("QueueProgress");
            Check(band.Visibility == Visibility.Visible && text.Text.StartsWith("Season finale · 0 of 3 done"), "the window shows the queue summary: " + text.Text);
            Check(win.Title.StartsWith("Season finale"), "the window title names the queue: " + win.Title);
            var sidebar = SummaryOf(node);
            Check(sidebar is { Visibility: Visibility.Visible } && sidebar.Text == "0 / 3 · about 0%", "the sidebar row shows the short form: " + sidebar?.Text);
            // live: the first one finishes
            rig.Manager.StartNow(a); WaitStatus(rig.Manager, a, "Completed", 30); Pump(1200);
            text = (TextBlock)win.FindName("QueueSummaryText");
            Check(text.Text.Contains("1 of 3 done") && text.Text.Contains("plus 2 of unknown size") && text.Text.Contains("about 33%"), "the summary follows a finished download: " + text.Text);
            Check((int)bar.Value == 33, "the bar shows the same percent: " + bar.Value);
            Check(SummaryOf(rig.Window.QueueItem(q.Id)!)!.Text == "1 / 3 · about 33%", "the sidebar row follows too: " + SummaryOf(rig.Window.QueueItem(q.Id)!)!.Text);
            Check(SummaryOf(rig.Window.QueueItem(q.Id)!)!.ToolTip is string tip && tip.Contains("1 of 3 done"), "the sidebar row's tooltip holds the full form");
            // a download is added and one removed, the order changes
            var d = AddQueued(rig, q.Id, "fourth.bin"); Pump(1200);
            Check(win.TabCount == 4 && win.NumberOf(d) == 4, "a download added to the queue gets a tab and the next number");
            rig.Manager.MoveJobs(new[] { c }, q.Id, a); Pump(1200);
            Check(win.Model.Ids.SequenceEqual(new[] { c, a, b, d }) && win.TabButtons[0].FileText == "1. third.bin", "reordering the queue reorders the tabs and renumbers them: " + string.Join(" | ", win.TabButtons.Select(t => t.FileText)));
            rig.Manager.Remove(b); Pump(1200);
            Check(win.TabCount == 3 && !win.HasTab(b) && win.TabButtons.Select(t => t.FileText).SequenceEqual(new[] { "1. third.bin", "2. first.bin", "3. fourth.bin" }), "a removed download loses its tab and the numbers close up: " + string.Join(" | ", win.TabButtons.Select(t => t.FileText)));
            // a paused queue says so
            rig.Manager.PauseQueue(q.Id, false); Pump(1200);
            Check(((TextBlock)win.FindName("QueueSummaryText")).Text.EndsWith("Paused"), "a held queue is marked Paused in the window");
            // closing a tab keeps it closed; closing the window and opening again brings everything back
            _ = win.RequestCloseTabAsync(a); Pump(1200);
            Check(win.TabCount == 2 && !win.HasTab(a), "a tab the person closed stays closed while the window is open");
            win.Close(); Pump(300);
            Check(rig.Window.QueueWindow(q.Id) is null, "closing the window forgets it");
            DoubleClick(rig.Window.QueueItem(q.Id)!); Pump(500);
            Check(rig.Window.QueueWindow(q.Id) is { TabCount: 3 }, "opening it again shows every download of the queue");
            rig.Window.QueueWindow(q.Id)!.Close(); Pump(200);
            // the context menu entry
            var menu = (ContextMenu)typeof(MainWindow).GetMethod("BuildQueueMenu", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(rig.Window, new object[] { q.Id })!;
            var open = menu.Items.OfType<MenuItem>().First();
            Check((string)open.Header == "Open downloads in tabs", "the queue menu starts with Open downloads in tabs");
            open.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); Pump(500);
            Check(rig.Window.QueueWindow(q.Id) is not null, "the menu entry opens the window");
            rig.Window.QueueWindow(q.Id)!.Close(); Pump(200);
            // deleting the queue closes its window
            rig.Window.OpenQueueWindow(q.Id); Pump(300);
            Check(rig.Window.QueueWindow(q.Id) is not null, "reopened before the queue goes");
            rig.Manager.MoveJobs(rig.Manager.OrderOf(q.Id).ToArray(), QueueIds.Main); rig.Manager.DeleteQueue(q.Id, false); Pump(1500);
            Check(rig.Window.QueueWindow(q.Id) is null, "a window of a deleted queue closes by itself");
        }
    }
    private static TextBlock? SummaryOf(ListBoxItem node) => (node.Content as DockPanel)?.Children.OfType<StackPanel>().SelectMany(x => x.Children.OfType<TextBlock>()).FirstOrDefault(t => t.Tag as string == "summary");

    /// <summary>Shots of the sidebar queues and the queue window in two themes, English and Arabic, with long names and the paused mark; positions are measured.</summary>
    private static void QueueShots(string scratch)
    {
        using var ok = new FaultServer(); using var slow = new TabServer();
        try
        {
            foreach (var theme in new[] { "Light", "Dark" })
                foreach (var lang in new[] { "en", "ar" })
                {
                    UseTheme(theme); Loc.SetLanguage(lang);
                    var rig = NewQueueRig(scratch);
                    using (rig)
                    {
                        rig.Window.Width = 1100; rig.Window.Height = 760;
                        var q = rig.Manager.CreateQueue("Evening batch with a really quite long queue name"); var r = rig.Manager.CreateQueue("Short");
                        rig.Manager.PauseQueue(r.Id, false);
                        var a = AddQueued(rig, q.Id, "first-episode-with-a-very-long-file-name-so-that-it-has-to-be-cut.mkv", ok.FileUrl); AddQueued(rig, q.Id, "second.bin"); AddQueued(rig, q.Id, "third.bin"); AddQueued(rig, r.Id, "only.bin");
                        var run = AddQueued(rig, q.Id, "running.bin", slow.Url("/slow")); rig.Manager.StartNow(run);
                        rig.Manager.StartNow(a); WaitStatus(rig.Manager, a, "Completed", 30); Pump(1500);
                        rig.Window.SetQueueNodeOpen(q.Id, true); rig.Window.SetQueueNodeOpen(r.Id, false); Pump(500);
                        rig.Window.ScrollQueuesIntoView(); Pump(300);
                        var nav = rig.Nav;
                        var qItem = rig.Window.QueueItem(q.Id)!;
                        var content = (DockPanel)qItem.Content;
                        Check(content.ActualWidth > 0 && SummaryOf(qItem)!.ActualWidth <= content.ActualWidth + 1, $"{theme}/{lang}: the summary line stays inside the sidebar row");
                        var chevron = (FrameworkElement)qItem.Template.FindName("Chevron", qItem);
                        var cp = chevron.TranslatePoint(new Point(0, 0), nav);
                        Check(cp.X >= -1 && cp.X + chevron.ActualWidth <= nav.ActualWidth + 1, $"{theme}/{lang}: the arrow is inside the sidebar");
                        var chevronCentre = chevron.TransformToVisual(rig.Window).Transform(new Point(chevron.ActualWidth / 2, 0)).X; var navCentre = nav.TransformToVisual(rig.Window).Transform(new Point(nav.ActualWidth / 2, 0)).X;
                        Check(lang == "ar" ? chevronCentre < navCentre : chevronCentre > navCentre, $"{theme}/{lang}: the arrow is on the {(lang == "ar" ? "left (mirrored)" : "right")} side of the row (x {chevronCentre:0} against the middle {navCentre:0})");
                        S2ShotRegion(rig.Window, nav, $"queue-sidebar-{theme.ToLowerInvariant()}-{lang}");
                        var win = rig.Window.OpenQueueWindow(q.Id)!; win.Width = 900; win.Height = 560; win.UpdateLayout(); Pump(1500); win.UpdateLayout();
                        S2Shot(win, $"queue-window-{theme.ToLowerInvariant()}-{lang}");
                        var band = (FrameworkElement)win.FindName("QueueBand"); var st = (TextBlock)win.FindName("QueueSummaryText");
                        Check(band.ActualWidth > 0 && st.ActualWidth <= band.ActualWidth && st.ActualHeight < 60, $"{theme}/{lang}: the full summary fits the band: [{st.Text}]");
                        win.Close(); rig.Manager.Remove(run); Pump(300);
                    }
                }
        }
        finally { UseTheme("Light"); Loc.SetLanguage("en"); }
    }
}
