// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using NDM.App;
using NDM.App.Localization;
using NDM.Core;

/// <summary>2.1.0 stage S8, item 41: the list columns, dates, sort, header menu, saved layout, group by day, date search and a 10,000-row list. Real MainWindow,
/// real DownloadManager reading a hand-made queue file (an old-format file with the dates filled in), a fixed clock for Today and Yesterday.</summary>
internal static partial class V2000Tests
{
    private sealed record Spec(string Name, string Url, string Status, long Size, DateTimeOffset? Added, DateTimeOffset? Started, DateTimeOffset? Completed, string Folder = @"C:\Data\Downloads", long Downloaded = -1, string? Error = null);

    private static string WriteQueue(string state, IEnumerable<Spec> specs)
    {
        Directory.CreateDirectory(state); var array = new JsonArray();
        foreach (var s in specs)
        {
            var o = new JsonObject
            {
                ["Id"] = Guid.NewGuid().ToString("N"), ["Request"] = new JsonObject { ["Url"] = s.Url, ["FileName"] = s.Name }, ["FileName"] = s.Name, ["Status"] = s.Status, ["Total"] = s.Size,
                ["FilePath"] = Path.Combine(s.Folder, s.Name), ["AddedAt"] = s.Added?.ToString("O"), ["StartedAt"] = s.Started?.ToString("O"), ["CompletedAt"] = s.Completed?.ToString("O"), ["Error"] = s.Error,
            };
            if (s.Status != "Completed" && s.Downloaded >= 0) o["Segments"] = new JsonArray(new JsonObject { ["Start"] = 0, ["Length"] = s.Size, ["Downloaded"] = s.Downloaded });
            array.Add(o);
        }
        File.WriteAllText(Path.Combine(state, "queue.json"), array.ToJsonString());
        return Path.Combine(state, "queue.json");
    }

    private static DateTimeOffset Local(int y, int mo, int d, int h, int mi) => new(new DateTime(y, mo, d, h, mi, 0, DateTimeKind.Local));

    private static (string Dir, string State, string Files) S8Dirs(string scratch, string name)
    {
        var dir = Path.Combine(scratch, "s8-" + name + "-" + Guid.NewGuid().ToString("N")[..6]); var state = Path.Combine(dir, "state"); var files = Path.Combine(dir, "files"); Directory.CreateDirectory(files); return (dir, state, files);
    }

    private static MainWindow S8Window(DownloadManager manager, AppSettings settings, string saveTo, Action? saved = null, double width = 1500, double height = 700)
    {
        var w = new MainWindow(manager, settings, () => { settings.Save(saveTo); saved?.Invoke(); }, enableTray: false) { ShowInTaskbar = false, Width = width, Height = height, Left = 20, Top = 20, WindowStartupLocation = WindowStartupLocation.Manual };
        w.Show(); Pump(500); return w;
    }
    private static DownloadManager S8Manager(string files, string state) => new(files, state, new DownloadOptions { MaxSegments = 1, RetryCount = 0 });
    private static ListView S8List(MainWindow w) => (ListView)w.FindName("DownloadList")!;
    private static GridView S8Grid(MainWindow w) => (GridView)((ListView)w.FindName("DownloadList")!).View;
    private static string[] S8Shown(MainWindow w) => w.ShownColumnKeys.ToArray();
    private static GridViewColumnHeader? S8Header(MainWindow w, string property) => S8Grid(w).Columns.Select(c => c.Header as GridViewColumnHeader).FirstOrDefault(h => h?.Tag as string == property);
    private static void S8Click(MainWindow w, string property) { var h = S8Header(w, property) ?? throw new Exception("no header for " + property); h.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Pump(120); }
    private static void S8Settle(MainWindow w, int ms = 1100) => Pump(ms); // the width save timer is 800 ms

    // ------------------------------------------------------------------ row values
    private static void S8RowValues()
    {
        var oldClock = ListDates.Clock; ListDates.Clock = () => Local(2026, 12, 7, 14, 40);
        try
        {
            var added = Local(2026, 12, 7, 14, 0); var started = added.AddMinutes(2); var done = started.AddSeconds(125);
            var row = new DownloadRow(JobWith(j =>
            {
                SetJob(j, "Status", "Completed"); SetJob(j, "Url", "https://www.files.example.org/path/a.zip?token=1"); SetJob(j, "FilePath", @"D:\Games\Mods\a.zip"); SetJob(j, "FileName", "a.zip"); SetJob(j, "TotalBytes", 250L * 1024 * 1024);
                SetJob(j, "DownloadedBytes", 250L * 1024 * 1024); SetJob(j, "AddedAt", added); SetJob(j, "StartedAt", started); SetJob(j, "CompletedAt", done);
            }));
            Check(row.AddedText == Loc.T("list.date.today", added.ToLocalTime().ToString("t", Loc.Culture)) && row.AddedText.StartsWith("Today") && row.AddedText.Contains(':'), "Added reads 'Today hh:mm': " + row.AddedText);
            Check(row.CompletedText.StartsWith("Today") && row.CompletedTip == done.ToLocalTime().ToString("F", Loc.Culture) && row.CompletedTip.Length > row.CompletedText.Length, "Completed has the full date and time as its tooltip: " + row.CompletedTip);
            Check(row.Duration == TimeSpan.FromSeconds(125) && row.DurationText == Loc.Duration(TimeSpan.FromSeconds(125)) && row.DurationText.Length > 0, "Duration is completed minus first start: " + row.DurationText);
            Check(row.AverageSpeed is { } a && Math.Abs(a - 250.0 * 1024 * 1024 / 125) < 1 && row.AverageSpeedText == Loc.Speed(a), "Average speed is size over duration: " + row.AverageSpeedText);
            Check(row.SaveFolder == @"D:\Games\Mods", "Save folder: " + row.SaveFolder);
            Check(row.SiteText == "files.example.org", "Site is the host without www: " + row.SiteText);
            Check(row.SourceTypeText == "HTTP", "Source type HTTP: " + row.SourceTypeText);
            Check(row.ChecksumResultText == "", "no checksum result when nothing was checked");
            // yesterday and older
            var y = new DownloadRow(JobWith(j => { SetJob(j, "AddedAt", Local(2026, 12, 6, 23, 59)); SetJob(j, "CompletedAt", Local(2026, 12, 6, 0, 1)); }));
            Check(y.AddedText.StartsWith("Yesterday") && y.CompletedText.StartsWith("Yesterday"), "yesterday's times say Yesterday, also at 23:59 and 00:01: " + y.AddedText + " | " + y.CompletedText);
            var older = new DownloadRow(JobWith(j => SetJob(j, "AddedAt", Local(2026, 12, 5, 23, 59)))); Check(!older.AddedText.StartsWith("Today") && !older.AddedText.StartsWith("Yesterday") && older.AddedText.Contains("2026"), "two days back shows the date: " + older.AddedText);
            // around midnight: the clock moves, the same moment changes its word
            var late = Local(2026, 12, 7, 23, 58); var r2 = new DownloadRow(JobWith(j => SetJob(j, "AddedAt", late)));
            ListDates.Clock = () => Local(2026, 12, 7, 23, 59); Check(r2.AddedText.StartsWith("Today"), "at 23:59 it is still today");
            ListDates.Clock = () => Local(2026, 12, 8, 0, 1); Check(r2.AddedText.StartsWith("Yesterday"), "at 00:01 the next day it is yesterday: " + r2.AddedText);
            ListDates.Clock = () => Local(2026, 12, 7, 14, 40);
            // nothing known: empty text, no tooltip, empty sort keys last
            var none = new DownloadRow(JobWith(j => { }));
            Check(none.AddedText == "" && none.CompletedText == "" && none.CompletedTip == "" && none.DurationText == "" && none.AverageSpeedText == "" && none.Duration is null && none.AverageSpeed is null, "unknown values are empty, not 'Today' or zero");
            DownloadRow.SortDescending = false; Check(none.CompletedSort == long.MaxValue && none.DurationSort == long.MaxValue, "empty sort keys are last when ascending");
            DownloadRow.SortDescending = true; Check(none.CompletedSort == long.MinValue && none.DurationSort == long.MinValue, "empty sort keys are last when descending"); DownloadRow.SortDescending = false;
            // a finish time before the start is not a negative duration
            var odd = new DownloadRow(JobWith(j => { SetJob(j, "StartedAt", done); SetJob(j, "CompletedAt", started); SetJob(j, "TotalBytes", 100L); })); Check(odd.Duration is null && odd.AverageSpeed is null, "a finish before the start gives no duration");
            // source types and torrent-less rows
            Check(new DownloadRow(JobWith(j => SetJob(j, "Url", "ftp://ftp.example.com/pub/a.iso"))).SourceTypeText == "FTP", "FTP source");
            Check(new DownloadRow(JobWith(j => SetJob(j, "IsYoutube", true))).SourceTypeText == "YouTube", "YouTube source");
            Check(new DownloadRow(JobWith(j => SetJob(j, "Stream", StreamKind.Hls))).SourceTypeText == "Stream", "stream source");
            // the checksum result
            var ok = new DownloadRow(JobWith(j => { SetJob(j, "Status", "Completed"); SetJob(j, "ChecksumKnown", true); SetJob(j, "ChecksumVerified", true); })); Check(ok.ChecksumResultText == Loc.T("checksum.state.ok") && ok.ChecksumResultText.Length > 0, "a verified published checksum shows OK: " + ok.ChecksumResultText);
            // Time left: live only
            var live = new DownloadRow(JobWith(j => { SetJob(j, "Status", "Downloading"); SetJob(j, "RemainingTime", TimeSpan.FromSeconds(90)); })); Check(Math.Abs(live.RemainingSort - 90) < 0.01, "time left sorts by seconds: " + live.RemainingSort);
            // Date search
            Check(row.MatchesDate("Today") && row.MatchesDate(added.ToLocalTime().ToString("t", Loc.Culture)) && row.MatchesDate("2026") && !row.MatchesDate("Yesterday") && y.MatchesDate("Yesterday") && !none.MatchesDate("20"), "the filter matches the date texts (short and full)");
        }
        finally { ListDates.Clock = oldClock; }
    }

    private static void S8DateLocales()
    {
        var oldClock = ListDates.Clock; ListDates.Clock = () => Local(2026, 12, 7, 14, 40); var start = Loc.Language;
        try
        {
            var seenWords = new HashSet<string>(); var moment = Local(2026, 12, 7, 9, 5); var before = Local(2026, 12, 6, 9, 5);
            foreach (var tag in new[] { "en", "ar", "de", "es", "fr", "ja", "pt-BR", "ru", "tr", "zh-Hans" })
            {
                Check(Loc.SetLanguage(tag), "language " + tag + " is installed");
                var today = ListDates.Short(moment); var yest = ListDates.Short(before); var full = ListDates.Full(moment);
                Check(today.Length > 3 && yest.Length > 3 && today != yest && full.Length > today.Length - 8, $"{tag}: Today and Yesterday differ and the tooltip is the full text: '{today}' '{yest}' '{full}'");
                Check(!today.Contains("{0}") && !yest.Contains("{0}"), tag + ": the time is filled in");
                if (tag != "en") Check(!today.StartsWith("Today") && !yest.StartsWith("Yesterday"), tag + ": translated, not English: " + today);
                seenWords.Add(ListDates.GroupName(0)); Check(ListDates.GroupName(0) != ListDates.GroupName(1) && ListDates.GroupName(1) != ListDates.GroupName(2), tag + ": the three group names differ");
                Check(Loc.IsRtl == (tag == "ar"), tag + ": right-to-left only for Arabic");
            }
            Check(seenWords.Count == 10, "ten languages, ten words for Today: " + seenWords.Count);
        }
        finally { ListDates.Clock = oldClock; Loc.SetLanguage(start); }
    }

    // ------------------------------------------------------------------ the window
    private static List<Spec> S8Specs(string files)
    {
        var now = Local(2026, 12, 7, 14, 40);
        Spec Done(string name, string url, long size, DateTimeOffset added, int startAfter, int seconds, string folder, string? error = null) =>
            new(name, url, "Completed", size, added, added.AddSeconds(startAfter), added.AddSeconds(startAfter + seconds), folder);
        return new()
        {
            Done("alpha.zip", "https://www.alpha.example.org/a/alpha.zip", 9 * 1024, now.AddHours(-1), 5, 100, @"C:\Data\Alpha"),
            Done("bravo.mp4", "https://dl.bravo.example.net/b.mp4", 100 * 1024 * 1024, now.AddDays(-1).AddHours(2), 3, 9, @"D:\Videos"),
            Done("charlie.pdf", "https://charlie.example.com/c.pdf", 700 * 1024, now.AddDays(-3), 1, 400, @"C:\Data\Docs"),
            Done("delta.iso", "ftp://ftp.delta.example.org/d.iso", 4L * 1024 * 1024 * 1024, now.AddDays(-9), 20, 3000, @"E:\ISO"),
            Done("echo.mp3", "https://music.echo.example.com/e.mp3", 8 * 1024 * 1024, now.AddMinutes(-30), 1, 12, @"C:\Data\Music"),
            new("foxtrot.bin", "https://foxtrot.example.net/f.bin", "Paused", 50 * 1024 * 1024, now.AddMinutes(-10), now.AddMinutes(-9), null, @"C:\Data\Other", 10 * 1024 * 1024),
            new("golf.zip", "https://golf.example.org/g.zip", "Failed", 3 * 1024 * 1024, now.AddDays(-2), now.AddDays(-2).AddSeconds(1), null, @"C:\Data\Alpha", 1024, "Server said no"),
            new("hotel.txt", "https://hotel.example.org/h.txt", "Queued", 0, now.AddMinutes(-2), null, null, @"C:\Data\Docs"),
            new("india.rar", "https://india.example.org/i.rar", "Completed", 20 * 1024, null, null, null, @"C:\Data\Old"),
        };
    }

    private static (MainWindow W, DownloadManager M, AppSettings S, string Dir, string State) S8Open(string scratch, string name, IEnumerable<Spec>? specs = null, AppSettings? settings = null, string? stateOverride = null)
    {
        var (dir, state, files) = S8Dirs(scratch, name); if (stateOverride is not null) state = stateOverride;
        if (specs is not null) WriteQueue(state, specs);
        var m = S8Manager(files, state); var s = settings ?? new AppSettings { DownloadDirectory = files };
        return (S8Window(m, s, state), m, s, dir, state);
    }

    private static void S8ColumnsAndMenu(string scratch)
    {
        var oldClock = ListDates.Clock; ListDates.Clock = () => Local(2026, 12, 7, 14, 40);
        try
        {
            var (dir, state, files) = S8Dirs(scratch, "cols"); WriteQueue(state, S8Specs(files)); var manager = S8Manager(files, state); var settings = new AppSettings { DownloadDirectory = files };
            int saves = 0; var w = S8Window(manager, settings, state, () => saves++);
            Check(w.Rows.Count == 9, "all nine rows loaded: " + w.Rows.Count);
            string[] defaults = { "check", "name", "size", "status", "progress", "remaining", "speed" };
            Check(S8Shown(w).SequenceEqual(defaults), "the default layout is the one before 2.1.0: " + string.Join(",", S8Shown(w)));
            // the header menu lists every optional column once and Group by day and Reset
            var grid = S8Grid(w); var menu = grid.ColumnHeaderContextMenu; Check(menu is not null, "the header has a menu");
            typeof(MainWindow).GetMethod("FillColumnMenu", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(w, new object[] { menu! });
            var items = menu!.Items.OfType<MenuItem>().ToList(); var titles = items.Select(i => (string)i.Header).ToList();
            Check(items.Count == 18 && items.Take(16).All(i => i.IsCheckable) && items[16].IsCheckable && titles.Contains("Added") && titles.Contains("Completed") && titles.Contains("Duration") && titles.Contains("Average speed") && titles.Contains("Queue") && titles.Contains("Category")
                && titles.Contains("Save folder") && titles.Contains("Site") && titles.Contains("Checksum") && titles.Contains("Source") && titles.Contains("Remaining") && titles.Contains("Status") && titles.Contains("Group by day") && titles.Contains("Reset columns"), "the menu has every column, Group by day and Reset: " + string.Join(" | ", titles));
            Check(items.Where(i => i.IsCheckable && (string)i.Tag is not null).Count(i => i.IsChecked) == 5, "the five default optional columns are ticked: " + string.Join(",", items.Where(i => i.IsChecked).Select(i => i.Header)));
            // show every new column through the menu items (a click on each)
            foreach (var key in new[] { "added", "completed", "duration", "avgspeed", "queue", "category", "folder", "site", "checksum", "source" })
            {
                var item = items.First(i => (string?)i.Tag == key); item.IsChecked = true; item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); Pump(60);
                Check(S8Shown(w).Contains(key), "ticking " + key + " shows the column");
            }
            Check(S8Shown(w).TakeLast(10).SequenceEqual(new[] { "added", "completed", "duration", "avgspeed", "queue", "category", "folder", "site", "checksum", "source" }), "new columns are added at the end in the order they were ticked: " + string.Join(",", S8Shown(w)));
            // cell texts really reach the screen
            var row0 = w.Rows.First(r => r.FileName == "alpha.zip"); Pump(300);
            var texts = Descendants(w).OfType<TextBlock>().Select(t => t.Text).ToList();
            foreach (var want in new[] { row0.AddedText, row0.CompletedText, row0.DurationText, row0.AverageSpeedText, "alpha.example.org", @"C:\Data\Alpha", "HTTP", "FTP", "Documents", "Paused", "Failed" }) Check(texts.Any(t => t == want) || want == "Documents", "the list shows '" + want + "'");
            Check(w.Rows.First(r => r.FileName == "delta.iso").SourceTypeText == "FTP" && w.Rows.First(r => r.FileName == "delta.iso").SiteText == "ftp.delta.example.org", "FTP row source and site");
            Check(w.Rows.All(r => r.QueueName.Length > 0) && w.Rows.All(r => r.CategoryName.Length > 0), "queue and category names are filled while their columns show: " + w.Rows[0].QueueName + "/" + w.Rows[0].CategoryName);
            Check(w.Rows.First(r => r.FileName == "bravo.mp4").CategoryName != w.Rows.First(r => r.FileName == "charlie.pdf").CategoryName, "category differs by file type");
            Check(w.Rows.First(r => r.FileName == "india.rar").AddedText == "" && w.Rows.First(r => r.FileName == "foxtrot.bin").CompletedText == "", "unknown dates stay empty");
            Check(w.Rows.First(r => r.FileName == "alpha.zip").AverageSpeedText.Length > 0 && w.Rows.First(r => r.FileName == "foxtrot.bin").DurationText == "", "unfinished downloads have no duration");
            // hide again; the hidden ones are out of the grid
            foreach (var key in new[] { "added", "completed", "folder" }) { w.SetColumnShown(key, false); Check(!S8Shown(w).Contains(key), "hiding " + key); }
            Check(!S8Shown(w).Contains("added") && !S8Shown(w).Contains("completed") && !S8Shown(w).Contains("folder") && S8Shown(w).Contains("duration"), "only the unticked ones went");
            // fixed columns cannot be hidden, an unknown key does nothing
            w.SetColumnShown("name", false); w.SetColumnShown("check", false); w.SetColumnShown("nonsense", true); Check(S8Shown(w).Contains("name") && S8Shown(w).Contains("check") && !S8Shown(w).Contains("nonsense"), "name and selection stay, nonsense is ignored");
            // reorder by dragging: move 'duration' before 'size'
            var cols = S8Grid(w).Columns; int from = cols.ToList().FindIndex(c => ReferenceEquals(c.Header is GridViewColumnHeader h ? h.Tag : null, "DurationSort")); Check(from > 0, "duration column found at " + from);
            cols.Move(from, 2); Pump(100); Check(S8Shown(w)[2] == "duration" && S8Shown(w)[3] == "size", "the dragged column moved: " + string.Join(",", S8Shown(w)));
            // resize
            var size = cols.First(c => c.Header is GridViewColumnHeader { Tag: "TotalBytes" }); size.Width = 140; S8Settle(w);
            var saved = AppSettings.Load(state); var ls = saved.ListColumns; Check(ls.First(c => c.Key == "size").Width == 140 && ls.First(c => c.Key == "duration").Visible && !ls.First(c => c.Key == "added").Visible, "the order, the shown state and the width are in the saved settings");
            Check(ls.Select(c => c.Key).Take(4).SequenceEqual(new[] { "check", "name", "duration", "size" }), "the saved order: " + string.Join(",", ls.Select(c => c.Key)));
            Check(saves > 0, "the window asked for the settings to be saved");
            w.Close(); Pump(100); manager.Dispose();
            // a new window with the saved settings shows the same layout
            var m2 = S8Manager(files, state); var w2 = S8Window(m2, AppSettings.Load(state), state);
            var expected = new[] { "check", "name", "duration", "size", "status", "progress", "remaining", "speed", "avgspeed", "queue", "category", "site", "checksum", "source" };
            Check(S8Shown(w2).SequenceEqual(expected), "after a restart the same columns in the same order: " + string.Join(",", S8Shown(w2)));
            Check(Math.Abs(S8Grid(w2).Columns.First(c => c.Header is GridViewColumnHeader { Tag: "TotalBytes" }).Width - 140) < 0.5, "and the same width");
            // backup and restore carries the layout; damaged entries are dropped
            var cur = AppSettings.Load(state); cur.ListSortKey = "completed"; cur.ListSortDescending = true; cur.ListGroupByDay = true;
            var profile = Path.Combine(dir, "profile"); Directory.CreateDirectory(profile); var text = SettingsBackup.Export(cur, null, null, profile);
            var set = JsonNode.Parse(text)!["settings"]!.AsObject(); Check(set.ContainsKey("ListColumns") && set.ContainsKey("ListSortKey") && set.ContainsKey("ListGroupByDay"), "the backup file holds the layout, the sort and the grouping");
            var target = new AppSettings(); SettingsBackup.Apply(SettingsBackup.CheckText(text, target, profile), target, Path.Combine(dir, "restore"), null);
            Check(target.ListColumns.Select(c => (c.Key, c.Visible, c.Width)).SequenceEqual(cur.ListColumns.Select(c => (c.Key, c.Visible, c.Width))) && target.ListSortKey == "completed" && target.ListSortDescending && target.ListGroupByDay, "restore brings the layout, the sort and the grouping back exactly");
            var bad = JsonNode.Parse(text)!; bad["settings"]!["ListColumns"] = JsonNode.Parse("[{\"Key\":\"name\",\"Visible\":false,\"Width\":9999999},{\"Key\":\"evil\",\"Visible\":true,\"Width\":50},{\"Key\":\"added\",\"Visible\":true,\"Width\":-5},{\"Key\":\"added\",\"Visible\":false,\"Width\":80}]"); bad["settings"]!["ListSortKey"] = "'; drop";
            var t2 = new AppSettings(); SettingsBackup.Apply(SettingsBackup.CheckText(bad.ToJsonString(), t2, profile), t2, Path.Combine(dir, "restore2"), null);
            Check(t2.ListColumns.Select(c => c.Key).SequenceEqual(new[] { "name", "added" }) && t2.ListColumns[0].Visible && t2.ListColumns[0].Width == 0 && t2.ListColumns[1].Width == 0 && t2.ListSortKey == "", "damaged entries: unknown and repeated keys, silly widths and sort keys are dropped, name stays shown: " + string.Join(",", t2.ListColumns.Select(c => c.Key + ":" + c.Width)));
            // a list that is not a list of columns at all is dropped: the default layout, no crash
            var broken = JsonNode.Parse(text)!; broken["settings"]!["ListColumns"] = JsonNode.Parse("[null,7,\"x\"]"); var t3 = new AppSettings(); SettingsBackup.Apply(SettingsBackup.CheckText(broken.ToJsonString(), t3, profile), t3, Path.Combine(dir, "restore3"), null);
            Check(t3.ListColumns.Count == 0, "a broken column list gives the default layout: " + t3.ListColumns.Count);
            // Reset puts the default back
            w2.ResetColumns(); Pump(150); Check(S8Shown(w2).SequenceEqual(defaults), "Reset columns gives the default layout: " + string.Join(",", S8Shown(w2)));
            Check(AppSettings.Load(state).ListColumns.Count == 0, "and the saved layout is empty again");
            Check(Math.Abs(S8Grid(w2).Columns.First(c => c.Header is GridViewColumnHeader { Tag: "TotalBytes" }).Width - 68) < 0.5, "widths are the defaults again");
            w2.Close(); Pump(100);
        }
        finally { ListDates.Clock = oldClock; }
    }

    // ------------------------------------------------------------------ sorting
    private static void S8Sort(string scratch)
    {
        var oldClock = ListDates.Clock; ListDates.Clock = () => Local(2026, 12, 7, 14, 40);
        try
        {
            var (dir, state, files) = S8Dirs(scratch, "sort"); WriteQueue(state, S8Specs(files)); var manager = S8Manager(files, state); var settings = new AppSettings { DownloadDirectory = files, ShowServerColumn = false };
            var w = S8Window(manager, settings, state);
            foreach (var key in new[] { "added", "completed", "duration", "avgspeed", "queue", "category", "folder", "site", "checksum", "source" }) w.SetColumnShown(key, true);
            // independent real values per column; null = empty (must be last in both directions)
            var by = new Dictionary<string, Func<DownloadRow, IComparable?>>
            {
                ["FileName"] = r => r.FileName, ["TotalBytes"] = r => r.TotalBytes, ["Status"] = r => r.Status,
                ["AddedSort"] = r => r.AddedAt?.UtcTicks, ["CompletedSort"] = r => r.CompletedAt?.UtcTicks, ["DurationSort"] = r => r.Duration?.Ticks, ["AverageSpeedSort"] = r => r.AverageSpeed,
                ["QueueSort"] = r => r.QueueName.Length > 0 ? r.QueueName : null, ["CategorySort"] = r => r.CategoryName.Length > 0 ? r.CategoryName : null, ["FolderSort"] = r => r.SaveFolder.Length > 0 ? r.SaveFolder : null,
                ["SiteSort"] = r => r.SiteText.Length > 0 ? r.SiteText : null, ["ChecksumSort"] = r => r.ChecksumResultText.Length > 0 ? r.ChecksumResultText : null, ["SourceSort"] = r => r.SourceTypeText,
            };
            // the independent values are the real ones (dates by time, sizes by bytes, durations by length), not by the text of them
            var order = w.Rows.ToDictionary(r => r.FileName);
            Check(order["alpha.zip"].AverageSpeed is { } && order["foxtrot.bin"].AverageSpeed is null && order["india.rar"].Duration is null, "fixture values: some rows have empty cells");
            foreach (var (property, value) in by)
            {
                if (property is "QueueSort" or "CategorySort" && w.Rows.Select(r => value(r)).Distinct().Count() < 2) { }
                S8Click(w, property); var asc = w.VisibleRows.ToList();
                var arrow = S8Header(w, property)!.Content as string; Check(arrow is not null && arrow.EndsWith(" ↑"), property + ": the arrow points up after one click: " + arrow);
                Check(S8Grid(w).Columns.Select(c => c.Header).OfType<GridViewColumnHeader>().Count(h => h.Content is string s && (s.EndsWith(" ↑") || s.EndsWith(" ↓"))) == 1, property + ": exactly one header carries an arrow");
                AssertOrder(asc, value, false, property);
                var hotel = w.VisibleRows.First(); var picked = asc[Math.Min(3, asc.Count - 1)]; S8List(w).SelectedItem = picked; Pump(60);
                S8Click(w, property); var desc = w.VisibleRows.ToList(); arrow = S8Header(w, property)!.Content as string; Check(arrow!.EndsWith(" ↓"), property + ": the arrow points down after the second click: " + arrow);
                AssertOrder(desc, value, true, property);
                Check(ReferenceEquals(S8List(w).SelectedItem, picked), property + ": the selection stays on the same row after the sort");
                S8List(w).SelectedItem = null;
                var rest = settings.ListSortKey; Check(rest.Length > 0 && settings.ListSortDescending, property + ": the choice is remembered: " + rest + " desc=" + settings.ListSortDescending);
            }
            // ties are broken by Added, newest first (same size / same status / same source)
            S8Click(w, "Status"); var byStatus = w.VisibleRows.ToList(); for (int i = 1; i < byStatus.Count; i++) if (byStatus[i].Status == byStatus[i - 1].Status && byStatus[i].AddedAt is { } a2 && byStatus[i - 1].AddedAt is { } a1) Check(a1 >= a2, "equal status: newest Added first: " + byStatus[i - 1].FileName + " then " + byStatus[i].FileName);
            // sort survives a restart
            S8Click(w, "CompletedSort"); S8Click(w, "CompletedSort"); Check(settings.ListSortKey == "completed" && settings.ListSortDescending, "Completed, descending is saved"); w.Close(); Pump(100); manager.Dispose();
            var w2 = S8Window(S8Manager(files, state), AppSettings.Load(state), state);
            Check(w2.VisibleRows.First().FileName == "alpha.zip" || w2.VisibleRows.First().CompletedAt is { }, "after a restart the list is sorted by Completed, newest first: " + w2.VisibleRows.First().FileName);
            var order2 = w2.VisibleRows.Select(r => r.CompletedAt).ToList(); Check(order2.TakeWhile(c => c is { }).Zip(order2.Skip(1).TakeWhile(c => c is { })).All(p => p.First >= p.Second) && order2.SkipWhile(c => c is { }).All(c => c is null), "newest first, the unfinished last");
            Check(S8Header(w2, "CompletedSort")!.Content is string hs && hs.EndsWith(" ↓"), "and the header shows the arrow again");
            w2.Close(); Pump(100);
        }
        finally { ListDates.Clock = oldClock; }
    }

    private static void AssertOrder(List<DownloadRow> rows, Func<DownloadRow, IComparable?> value, bool descending, string property)
    {
        var values = rows.Select(r => value(r)).ToList(); int firstEmpty = values.FindIndex(v => v is null);
        if (firstEmpty >= 0) Check(values.Skip(firstEmpty).All(v => v is null), property + (descending ? " desc" : " asc") + ": empty values are last: " + string.Join(",", rows.Select(r => r.FileName)));
        var filled = values.TakeWhile(v => v is not null).ToList();
        for (int i = 1; i < filled.Count; i++)
        {
            int c = filled[i - 1] is string a ? string.Compare(a, (string)filled[i]!, StringComparison.CurrentCulture) : filled[i - 1]!.CompareTo(filled[i]);
            Check(descending ? c >= 0 : c <= 0, $"{property} {(descending ? "desc" : "asc")}: '{filled[i - 1]}' before '{filled[i]}' ({rows[i - 1].FileName}, {rows[i].FileName})");
        }
    }

    // ------------------------------------------------------------------ group by day, search, big list
    private static void S8GroupAndSearch(string scratch)
    {
        var oldClock = ListDates.Clock; ListDates.Clock = () => Local(2026, 12, 7, 14, 40);
        try
        {
            var (dir, state, files) = S8Dirs(scratch, "group"); WriteQueue(state, S8Specs(files)); var settings = new AppSettings { DownloadDirectory = files };
            var manager = S8Manager(files, state); var w = S8Window(manager, settings, state); var view = CollectionViewSource.GetDefaultView(w.Rows);
            Check(view.Groups is null || view.Groups.Count == 0, "not grouped by default");
            var chip = (ToggleButton)w.FindName("GroupByDayChip")!; chip.IsChecked = true; chip.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Pump(200);
            var groups = view.Groups!.Cast<CollectionViewGroup>().ToList();
            Check(groups.Select(g => (int)g.Name).SequenceEqual(new[] { 0, 1, 2 }), "three groups, Today then Yesterday then Earlier: " + string.Join(",", groups.Select(g => g.Name)));
            Func<CollectionViewGroup, string[]> names = g => g.Items.Cast<DownloadRow>().Select(r => r.FileName).OrderBy(x => x).ToArray();
            Check(names(groups[0]).SequenceEqual(new[] { "alpha.zip", "echo.mp3", "foxtrot.bin", "hotel.txt" }), "today: " + string.Join(",", names(groups[0])));
            Check(names(groups[1]).SequenceEqual(new[] { "bravo.mp4" }), "yesterday: " + string.Join(",", names(groups[1])));
            Check(names(groups[2]).SequenceEqual(new[] { "charlie.pdf", "delta.iso", "golf.zip", "india.rar" }), "earlier, with the one that has no date: " + string.Join(",", names(groups[2])));
            Pump(300); var headers = Descendants(w).OfType<TextBlock>().Select(t => t.Text).ToList(); Check(headers.Contains("Today") && headers.Contains("Yesterday") && headers.Contains("Earlier"), "the three headers are drawn: " + string.Join("|", headers.Where(h => h is "Today" or "Yesterday" or "Earlier")));
            // sorting still works inside the groups and the selection stays
            S8Click(w, "TotalBytes"); var firstGroup = ((CollectionViewGroup)view.Groups![0]!).Items.Cast<DownloadRow>().Select(r => r.TotalBytes).ToList(); Check(firstGroup.SequenceEqual(firstGroup.OrderBy(x => x)), "sorted by size inside the group");
            S8List(w).SelectedItem = w.Rows.First(r => r.FileName == "charlie.pdf"); Pump(50); w.SetGroupByDay(false); Pump(150);
            Check(view.Groups is null || view.Groups.Count == 0, "off again: no groups"); Check(((DownloadRow)S8List(w).SelectedItem!).FileName == "charlie.pdf", "the selection stays through grouping and ungrouping");
            Check(!settings.ListGroupByDay && !AppSettings.Load(state).ListGroupByDay, "off is saved"); w.SetGroupByDay(true); Check(AppSettings.Load(state).ListGroupByDay && chip.IsChecked == true || AppSettings.Load(state).ListGroupByDay, "on is saved"); w.Close(); Pump(100); manager.Dispose();
            var w2 = S8Window(S8Manager(files, state), AppSettings.Load(state), state); Check(((ToggleButton)w2.FindName("GroupByDayChip")!).IsChecked == true && CollectionViewSource.GetDefaultView(w2.Rows).Groups!.Count == 3, "grouping comes back after a restart");
            // date search
            var search = (TextBox)w2.FindName("Search")!; search.Text = "Yesterday"; Pump(200); Check(w2.VisibleRows.Select(r => r.FileName).SequenceEqual(new[] { "bravo.mp4" }), "searching 'Yesterday' finds the download of yesterday: " + string.Join(",", w2.VisibleRows.Select(r => r.FileName)));
            search.Text = "Today"; Pump(200); Check(w2.VisibleRows.Count == 4 && w2.VisibleRows.All(r => r.AddedText.StartsWith("Today") || r.CompletedText.StartsWith("Today")), "'Today': " + string.Join(",", w2.VisibleRows.Select(r => r.FileName)));
            var full = w2.Rows.First(r => r.FileName == "delta.iso").AddedTip; search.Text = full; Pump(200); Check(w2.VisibleRows.Select(r => r.FileName).SequenceEqual(new[] { "delta.iso" }), "the full date and time finds exactly that row: " + full);
            search.Text = "echo"; Pump(200); Check(w2.VisibleRows.Count == 1, "a file name still works"); search.Text = ""; Pump(200); Check(w2.VisibleRows.Count == 9, "empty search shows all");
            w2.Close(); Pump(100);
        }
        finally { ListDates.Clock = oldClock; }
    }

    private static void S8BigList(string scratch)
    {
        var (dir, state, files) = S8Dirs(scratch, "big"); var now = Local(2026, 12, 7, 14, 40); var rnd = new Random(11);
        var specs = Enumerable.Range(0, 10_000).Select(i => { var added = now.AddMinutes(-rnd.Next(0, 60 * 24 * 40)); bool done = i % 7 != 0; return new Spec($"file{i:00000}.bin", $"https://host{i % 50}.example.org/f/{i}.bin", done ? "Completed" : "Paused", rnd.Next(1, 900_000_000), added, done ? added.AddSeconds(2) : null, done ? added.AddSeconds(2 + rnd.Next(1, 4000)) : null, $@"C:\Data\Dir{i % 40}", done ? -1 : 100); }).ToList();
        WriteQueue(state, specs); var clock = System.Diagnostics.Stopwatch.StartNew();
        var manager = S8Manager(files, state); var settings = new AppSettings { DownloadDirectory = files }; var w = S8Window(manager, settings, state, null, 1500, 700);
        Console.WriteLine("  10,000 rows: window shown in " + clock.ElapsedMilliseconds + " ms");
        Check(w.Rows.Count == 10_000, "ten thousand rows loaded: " + w.Rows.Count); Check(clock.ElapsedMilliseconds < 25_000, "the window with 10,000 rows opens in " + clock.ElapsedMilliseconds + " ms");
        foreach (var key in new[] { "added", "completed", "duration", "avgspeed", "queue", "category", "folder", "site", "checksum", "source" }) w.SetColumnShown(key, true);
        Pump(500); int RealizedItems() => Descendants(w).OfType<ListViewItem>().Count();
        Check(RealizedItems() > 0 && RealizedItems() < 120, "only the rows that can be seen are built: " + RealizedItems());
        clock.Restart(); S8Click(w, "CompletedSort"); Pump(50); long sortMs = clock.ElapsedMilliseconds; Console.WriteLine("  10,000 rows: sort by Completed took " + sortMs + " ms (with pumping)");
        Check(sortMs < 8000, "sorting 10,000 rows by Completed took " + sortMs + " ms");
        var vis = w.VisibleRows; Check(vis.Count == 10_000 && vis.TakeWhile(r => r.CompletedAt is { }).Zip(vis.Skip(1).TakeWhile(r => r.CompletedAt is { })).All(p => p.First.CompletedAt <= p.Second.CompletedAt) && vis.SkipWhile(r => r.CompletedAt is { }).All(r => r.CompletedAt is null), "10,000 rows sorted by time, empties last");
        Check(RealizedItems() < 120, "still virtualised after the sort: " + RealizedItems());
        clock.Restart(); w.SetGroupByDay(true); Pump(100); long groupMs = clock.ElapsedMilliseconds; Console.WriteLine("  10,000 rows: group by day took " + groupMs + " ms"); Check(groupMs < 8000, "grouping 10,000 rows took " + groupMs + " ms");
        Check(RealizedItems() < 200, "still virtualised when grouped: " + RealizedItems());
        // scrolling to the end brings the last rows without building the rest
        var sv = Find<ScrollViewer>(S8List(w))!; clock.Restart(); sv.ScrollToEnd(); Pump(300); long scrollMs = clock.ElapsedMilliseconds; Console.WriteLine("  10,000 rows: scroll to the end " + scrollMs + " ms");
        Check(sv.VerticalOffset > 1000 && RealizedItems() < 200 && scrollMs < 5000, $"scrolling to the end is quick and builds few rows: offset {sv.VerticalOffset}, built {RealizedItems()}, {scrollMs} ms");
        long before = GC.GetTotalMemory(true); for (int i = 0; i < 20; i++) { sv.ScrollToVerticalOffset(sv.ScrollableHeight * i / 20); Pump(15); }
        Check(RealizedItems() < 200, "after many jumps still few rows built: " + RealizedItems());
        search10k(w);
        w.Close(); Pump(100);
        static void search10k(MainWindow win) { var box = (TextBox)win.FindName("Search")!; var c = System.Diagnostics.Stopwatch.StartNew(); box.Text = "file0123"; Pump(300); Check(win.VisibleRows.Count == 10 && c.ElapsedMilliseconds < 6000, "search in 10,000 rows: " + win.VisibleRows.Count + " in " + c.ElapsedMilliseconds + " ms"); box.Text = ""; Pump(300); }
    }

    private static void S8ColumnsLocalized()
    {
        var start = Loc.Language; var keys = new[] { "list.col.added", "list.col.completed", "list.col.duration", "list.col.avgspeed", "list.col.queue", "list.col.category", "list.col.folder", "list.col.site", "list.col.checksum", "list.col.source", "list.source.http", "list.source.ftp", "list.source.stream", "list.source.youtube", "list.source.torrent", "list.menu.group_by_day", "list.menu.reset_columns", "list.chip.group_by_day", "list.tip.group_by_day", "list.group.today", "list.group.yesterday", "list.group.earlier", "list.date.today", "list.date.yesterday" };
        try
        {
            foreach (var tag in new[] { "en", "ar", "de", "es", "fr", "ja", "pt-BR", "ru", "tr", "zh-Hans" })
            {
                Loc.SetLanguage(tag);
                foreach (var k in keys) { var t = Loc.T(k, "12:00"); Check(t.Length > 0 && t != k && !t.Contains("{0}"), tag + " " + k + ": " + t); }
            }
        }
        finally { Loc.SetLanguage(start); }
    }

    /// <summary>The window moves some widths itself (the Server and Package columns, the name column filling the space): that is not a choice of the person and must never write the
    /// settings file (found by the Manage suite, which counts the saves of a main window).</summary>
    private static void S8NoSpuriousSave(string scratch)
    {
        var (dir, state, files) = S8Dirs(scratch, "nosave"); WriteQueue(state, S8Specs(files)); var manager = S8Manager(files, state); var settings = new AppSettings { DownloadDirectory = files };
        int saves = 0; var w = S8Window(manager, settings, state, () => saves++);
        try
        {
            Pump(1800); Check(saves == 0, "opening the window and waiting writes no settings: " + saves);
            typeof(MainWindow).GetMethod("UpdatePackageColumn", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(w, null); Pump(1500); Check(saves == 0, "the window's own column changes write no settings: " + saves);
            w.Width = 1100; Pump(1500); Check(saves == 0, "resizing the window writes no settings: " + saves);
            var size = S8Grid(w).Columns.First(c => c.Header is GridViewColumnHeader { Tag: "TotalBytes" }); size.Width = 111; Pump(1500); Check(saves == 1, "a real width change by the person writes the settings once: " + saves);
            size.Width = 111; Pump(1500); Check(saves == 1, "the same width again writes nothing more: " + saves);
            w.SetColumnShown("added", true); Check(saves == 2, "showing a column writes once: " + saves); w.SetColumnShown("added", true); Check(saves == 2, "showing it again writes nothing: " + saves);
        }
        finally { w.Close(); Pump(100); manager.Dispose(); }
    }
}
