// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Diagnostics;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using NDM.App;
using NDM.App.Localization;
using NDM.Core;
using NDM.Tests;

/// <summary>2.1.0 stage S1 app tests: the plain stall texts and the reason per connection (item 26), the Start over question (item 31) and the Save to row (item 28).
/// The stall and change cases run the real engine against the loopback fault server of the core tests (127.0.0.1 only).</summary>
internal static partial class V2000Tests
{
    private static void WaitFor(Func<bool> condition, string message, int seconds = 40)
    {
        var clock = Stopwatch.StartNew();
        while (!condition()) { if (clock.Elapsed > TimeSpan.FromSeconds(seconds)) throw new TimeoutException(message); Thread.Sleep(20); }
    }
    private static DownloadJob JobOf(DownloadManager m, string id) => m.Jobs.Single(j => j.Id == id);
    private static DownloadManager FaultManager(string scratch, int timeoutSeconds, int retries = 0)
    {
        var root = Path.Combine(scratch, "fault-" + Guid.NewGuid().ToString("N"));
        return new DownloadManager(Path.Combine(root, "files"), Path.Combine(root, "state"), new DownloadOptions
        {
            MaxSegments = 1, MinimumSegmentSize = 65536, RetryCount = retries, RequestTimeout = TimeSpan.FromSeconds(timeoutSeconds),
            StallBackoff = new[] { TimeSpan.FromMilliseconds(30), TimeSpan.FromMilliseconds(30) },
        });
    }

    /// <summary>Item 26: the failure sentences and the reason shown for an idle connection, in the active language and never the raw cancellation text.</summary>
    private static void StallTexts()
    {
        var stalled = new DownloadRow(JobWith(j => { SetJob(j, "Status", "Failed"); SetJob(j, "ErrorCode", DownloadManager.StalledCode); SetJob(j, "ErrorStatus", 30); SetJob(j, "Error", "The server stopped sending data for 30 seconds."); }));
        Check(stalled.IsStalled && stalled.ErrorIsLocalized && stalled.Error!.Contains("30 s") && stalled.Error.Contains("stopped sending data") && !stalled.Error.Contains("canceled", StringComparison.OrdinalIgnoreCase), "a stalled download says the server went silent and for how long: " + stalled.Error);
        var silent = new DownloadRow(JobWith(j => { SetJob(j, "Status", "Failed"); SetJob(j, "ErrorCode", DownloadManager.NoAnswerCode); SetJob(j, "ErrorStatus", 12); SetJob(j, "Error", "x"); }));
        Check(silent.IsNoAnswer && silent.Error!.Contains("12 s") && silent.Error.Contains("did not answer"), "a server that never answers gets its own sentence: " + silent.Error);
        var changed = new DownloadRow(JobWith(j => { SetJob(j, "Status", "Failed"); SetJob(j, "ErrorCode", DownloadManager.FileChangedCode); SetJob(j, "Error", "x"); }));
        Check(changed.IsFileChanged && changed.Error!.Contains("changed") && changed.Error.Contains("Start over"), "a changed file explains the choice: " + changed.Error);
        Loc.SetLanguage("de");
        try { Check(stalled.Error!.Contains("30 s") && !stalled.Error.Contains("stopped sending"), "the stall sentence follows the language: " + stalled.Error); }
        finally { Loc.SetLanguage("en"); }
        var idle = new DownloadSegmentSnapshot(0, 1000, 10, false, "stalled");
        Check(new DownloadSegmentRow(1, idle, true).Info == Loc.T("segment.reason.stalled") && Loc.T("segment.reason.stalled") != Loc.T("segment.disconnected"), "an idle connection says why instead of the bare Disconnect.");
        Check(new DownloadSegmentRow(1, new DownloadSegmentSnapshot(0, 1000, 10, false), false).Info == Loc.T("segment.disconnected"), "no reason: the old word stays");
        foreach (var code in new[] { "stalled", "no-answer", "dropped", "refused", "range", "changed", "mismatch" })
            Check(new DownloadSegmentRow(1, new DownloadSegmentSnapshot(0, 1000, 10, false, code), true).Info == Loc.T("segment.reason." + code.Replace('-', '_')) && !Loc.T("segment.reason." + code.Replace('-', '_')).StartsWith("segment."), "reason text exists: " + code);
        var note = new DownloadRow(JobWith(j => { SetJob(j, "Status", "Downloading"); SetJob(j, "NoticeCode", "part-mismatch"); SetJob(j, "NoticeNumber", 3); }));
        Check(note.NoticeText == "Part 3 did not match the server, fetching it again.", "the details line for a damaged part: " + note.NoticeText);
        var xaml = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "DownloadProgressView.xaml"));
        Check(xaml.Contains("ToolTip=\"{loc:T progress.attempts.tip}\"") && Loc.T("progress.attempts.tip").Contains("206") && Loc.T("progress.attempts.tip").Contains("partial"), "the Request attempts line explains 206 and repeats");
    }

    /// <summary>Item 26 with the real engine: a host that goes silent ends as the plain sentence after the automatic tries, with the parts kept.</summary>
    private static void StallEndToEnd(string scratch)
    {
        using var server = new FaultServer();
        server.Decide = (i, start) => new FaultPlan { StallAfter = i == 0 ? 200_000 : 1000 }; // after the first silence nothing new arrives
        using var m = FaultManager(scratch, 1);
        var job = m.AddAsync(new(server.FileUrl, "silent.bin")).GetAwaiter().GetResult();
        WaitFor(() => JobOf(m, job.Id).Status is "Failed" or "Completed", "no end");
        var row = new DownloadRow(JobOf(m, job.Id));
        Check(row.IsStalled && row.Error!.Contains("1 s") && !row.Error.Contains("canceled", StringComparison.OrdinalIgnoreCase) && row.DownloadedBytes >= 200_000, "the silent host ends with the plain sentence and the parts kept: " + row.Error + " " + row.DownloadedBytes);
        Check(row.Attempts is { } trail && trail.Contains("trying again"), "the Request attempts line records the automatic tries: " + row.Attempts);
    }

    /// <summary>Item 31: the file changed on the server; NeoDM asks before starting over, No keeps the parts, Yes downloads the new file from byte 0.</summary>
    private static void StartOverAsks(string scratch)
    {
        using var server = new FaultServer();
        server.Decide = (i, start) => i == 0 ? new FaultPlan { DropAfter = 800_000 } : null;
        using var m = FaultManager(scratch, 2);
        var job = m.AddAsync(new(server.FileUrl, "changed.bin")).GetAwaiter().GetResult();
        WaitFor(() => JobOf(m, job.Id).Status is "Failed" or "Completed", "first run");
        Check(JobOf(m, job.Id).Status == "Failed" && JobOf(m, job.Id).DownloadedBytes == 800_000, "the first run leaves 800000 bytes");
        server.Decide = null; server.ETag = "\"v2\"";
        m.Resume(job.Id);
        WaitFor(() => JobOf(m, job.Id).Status is "Failed" or "Completed" && JobOf(m, job.Id).ErrorCode == DownloadManager.FileChangedCode, "second run");
        Check(new DownloadRow(JobOf(m, job.Id)).IsFileChanged, "the row offers the choice");
        string? asked = null;
        Dialogs.Override = (_, text, title, buttons, _, _) => { asked = text; return MessageBoxResult.No; };
        try
        {
            Check(!StartOverFlow.Ask(null, m, job.Id) && asked is not null && asked.Contains(Loc.Size(800_000)), "No: nothing is deleted and the question names the size: " + asked);
            Check(JobOf(m, job.Id).DownloadedBytes == 800_000 && JobOf(m, job.Id).Status == "Failed", "the parts are still there after No");
            Dialogs.Override = (_, _, _, _, _, _) => MessageBoxResult.Yes;
            Check(StartOverFlow.Ask(null, m, job.Id), "Yes starts over");
        }
        finally { Dialogs.Override = null; }
        WaitFor(() => JobOf(m, job.Id).Status is "Failed" or "Completed", "after start over");
        Check(JobOf(m, job.Id).Status == "Completed" && Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(JobOf(m, job.Id).FilePath))) == Convert.ToHexString(SHA256.HashData(server.Payload)), "the new file downloaded from the beginning and is exact");
    }

    /// <summary>Item 28: what a folder may be, and the list of recent folders.</summary>
    private static void SaveToRules(string scratch)
    {
        foreach (var good in new[] { @"C:\Users\Someone\Downloads", @"D:\Games", @"C:\a b\c", @"C:\" })
            Check(SaveToFolder.IsPlainLocalFolder(good), "accepted: " + good);
        foreach (var bad in new[] { @"\\server\share\x", "//server/share/x", @"\\?\C:\x", @"\\.\pipe\x", @"C:\a\..\b", @"..\x", @"C:x", @"relative\path", "", "   ", "C:\\a\u0007b", @"C:\a|b", @"C:\x:stream" })
            Check(!SaveToFolder.IsPlainLocalFolder(bad), "refused: " + bad);
        Check(SaveToFolder.Check(@"\\server\share", out var why) is null && why == Loc.T("error.save_to_invalid"), "the refusal is plain text");
        var settings = new AppSettings();
        for (var i = 0; i < 12; i++) SaveToFolder.Remember(settings, @"C:\f" + i);
        SaveToFolder.Remember(settings, @"C:\F5"); SaveToFolder.Remember(settings, @"\\evil\share"); SaveToFolder.Remember(settings, @"C:\x\..\y");
        Check(settings.RecentSaveFolders.Count == 8 && settings.RecentSaveFolders[0] == @"C:\F5" && settings.RecentSaveFolders.Count(f => f.Equals(@"C:\f5", StringComparison.OrdinalIgnoreCase)) == 1 && !settings.RecentSaveFolders.Any(f => f.Contains("evil") || f.Contains("..")), "recent folders: newest first, no duplicates, at most 8, only plain folders: " + string.Join("|", settings.RecentSaveFolders));
        // a hand-edited settings file cannot smuggle a bad folder into the list
        var state = Path.Combine(scratch, "recent-" + Guid.NewGuid().ToString("N"), "NDM"); Directory.CreateDirectory(state);
        File.WriteAllText(Path.Combine(state, "settings.json"), "{\"RecentSaveFolders\":[\"\\\\\\\\evil\\\\share\",\"C:\\\\ok\",\"C:\\\\a\\\\..\\\\b\"]}");
        var loaded = AppSettings.Load(state);
        Check(loaded.RecentSaveFolders.SequenceEqual(new[] { @"C:\ok" }), "settings load drops network and .. folders: " + string.Join("|", loaded.RecentSaveFolders));
        Check(!SettingsBackup.BackedUpNames().Contains(nameof(AppSettings.RecentSaveFolders)), "recent folders are not part of a backup");
        var other = new AppSettings(); other.CopyFrom(settings);
        Check(other.RecentSaveFolders.SequenceEqual(settings.RecentSaveFolders), "recent folders are copied with the settings");
    }

    /// <summary>Item 28: the Save to row in the Add download window: category folder shown by default, a typed or browsed folder reaches the request, bad folders are refused inline.</summary>
    private static void SaveToWindow(string scratch)
    {
        var settings = new AppSettings { DownloadDirectory = Path.Combine(scratch, "dl-" + Guid.NewGuid().ToString("N")) };
        var chosen = Path.Combine(scratch, "chosen-" + Guid.NewGuid().ToString("N"));
        var window = new AddDownloadWindow("https://example.org/a.zip", settings) { ShowInTaskbar = false };
        window.Show(); Pump(80);
        var box = (ComboBox)window.FindName("SaveToBox"); var url = (TextBox)window.FindName("UrlInput"); var error = (TextBlock)window.FindName("ValidationError");
        Check(box.Text == CategoryHelper.GetDownloadPath("a.zip", settings, "https://example.org/a.zip") && window.AutomaticFolder == box.Text, "the category folder for the file type is shown by default: " + box.Text);
        url.Text = "https://example.org/song.mp3"; Pump(40);
        Check(box.Text == CategoryHelper.GetDownloadPath("song.mp3", settings, "https://example.org/song.mp3"), "it follows the file type while the user has not chosen: " + box.Text);
        Accept(window);
        Check(window.Request is { } auto && auto.TargetDirectory is null && window.TargetFolder is null && settings.RecentSaveFolders.Count == 0, "left automatic: no folder is forced and nothing is remembered");
        window.Close();

        var w2 = new AddDownloadWindow("https://example.org/b.zip", settings) { ShowInTaskbar = false }; w2.Show(); Pump(80);
        var box2 = (ComboBox)w2.FindName("SaveToBox"); var error2 = (TextBlock)w2.FindName("ValidationError");
        box2.Text = @"\\server\share\files"; Pump(20); Accept(w2);
        Check(w2.Request is null && error2.Text == Loc.T("error.save_to_invalid"), "a network folder is refused inline: " + error2.Text);
        box2.Text = Path.Combine(scratch, "x", "..", "y"); Pump(20); Accept(w2);
        Check(w2.Request is null && error2.Text == Loc.T("error.save_to_invalid"), "a path with .. is refused inline");
        box2.Text = chosen; Pump(20); Accept(w2);
        Check(w2.Request is { } r && r.TargetDirectory == chosen && w2.TargetFolder == chosen, "a typed folder reaches the request: " + w2.Request?.TargetDirectory);
        Check(settings.RecentSaveFolders.Count == 1 && settings.RecentSaveFolders[0] == chosen, "and is remembered");
        w2.Close();

        var w3 = new AddDownloadWindow("https://example.org/c.zip", settings) { ShowInTaskbar = false }; w3.Show(); Pump(80);
        var box3 = (ComboBox)w3.FindName("SaveToBox");
        Check(box3.Items.Cast<string>().SequenceEqual(new[] { chosen }), "the drop-down lists the recent folders");
        var magnet = (TextBox)w3.FindName("UrlInput"); magnet.Text = "magnet:?xt=urn:btih:0123456789abcdef0123456789abcdef01234567"; Pump(30);
        box3.Text = Path.Combine(scratch, "for-magnet"); Pump(20); Accept(w3);
        Check(w3.MagnetUri is not null && w3.TargetFolder == Path.Combine(scratch, "for-magnet"), "a magnet link carries the chosen folder to the torrent window");
        w3.Close();

        var plain = new AddDownloadWindow("https://example.org/d.zip") { ShowInTaskbar = false }; plain.Show(); Pump(40);
        Check(((StackPanel)plain.FindName("SaveToRow")).Visibility == Visibility.Collapsed, "without settings (never in the app) the row is hidden");
        plain.Close();

        var torrent = new TorrentAddWindow(new AppSettings { DownloadDirectory = Path.Combine(scratch, "tdl") }, "magnet:?xt=urn:btih:0123456789abcdef0123456789abcdef01234567", null, (_, _, _) => new TaskCompletionSource<NDM.Torrent.TorrentMetadata>().Task) { ShowInTaskbar = false };
        torrent.Show(); Pump(60); torrent.PresetFolder(chosen); Pump(30);
        Check(((TextBox)torrent.FindName("SaveFolder")).Text == chosen, "the torrent window starts with the chosen folder");
        torrent.Close();
        var source = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "MainWindow.xaml.cs")) + File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "MainWindow.Youtube.cs"));
        Check(source.Contains("AddMagnetFromAddDialogAsync(magnet, dialog.TargetFolder)") && source.Contains("OpenYoutubePlaylistAsync(playlistUrl, dialog.ScheduledAt, dialog.TargetFolder)") && source.Contains("dialog.PresetFolder(folder)"), "the playlist and magnet paths receive the folder");
    }
    private static void Accept(AddDownloadWindow window)
    {
        try { typeof(AddDownloadWindow).GetMethod("Accept_Click", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(window, new object?[] { window, new RoutedEventArgs() }); }
        catch (System.Reflection.TargetInvocationException ex) when (ex.InnerException is InvalidOperationException) { } // DialogResult cannot be set on a window that was not shown as a dialog
    }
}
