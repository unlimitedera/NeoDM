// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.ComponentModel;
using System.IO;
using NDM.App.Localization;
using NDM.Core;

namespace NDM.App;

/// <summary>2.1.0 (item 41): the values of the optional list columns (Added, Completed, Duration, Average speed, Queue, Category, Save folder, Site,
/// Checksum result, Source type) and the sort keys behind them. Sort keys put rows without a value last in both directions (see <see cref="SortDescending"/>).</summary>
public sealed partial class DownloadRow
{
    /// <summary>The direction of the list's current sort; the sort keys read it so empty values stay last when the order is reversed. Set by the window.</summary>
    public static bool SortDescending { get; set; }
    private static long EmptyLast => SortDescending ? long.MinValue : long.MaxValue;
    private static string EmptyLastText => SortDescending ? "" : "\uffff";

    public DateTimeOffset? CompletedAt { get; private set; }
    public DateTimeOffset? StartedAt { get; private set; }
    private bool DatesDiffer(DownloadJob job) => CompletedAt != job.CompletedAt || StartedAt != job.StartedAt || IsPair != job.IsPair || PairStage != job.PairStage;
    private void ApplyDates(DownloadJob job) { CompletedAt = job.CompletedAt; StartedAt = job.StartedAt; IsPair = job.IsPair; PairStage = job.PairStage; }
    /// <summary>2.1.0 (item 42): a video-only file and its sound, joined into one file; the stage is 0 = picture, 1 = sound, 2 = joining.</summary>
    public bool IsPair { get; private set; }
    public int PairStage { get; private set; }
    /// <summary>The plain note shown where Change link, Refresh link and mirrors would be: they are not offered for a pair.</summary>
    public string? PairNote => IsPair && !IsComplete ? Loc.T("pair.note.no_change") : null;
    /// <summary>Which half is running, for the details line.</summary>
    public string? PairStageText => !IsPair || IsComplete ? null : Loc.T(PairStage switch { 0 => "pair.stage.video", 1 => "pair.stage.audio", _ => "pair.stage.join" });

    private string _queueName = "", _categoryName = "";
    /// <summary>Name of the queue the download is in (set by the main window, which knows the queues); empty for torrents.</summary>
    public string QueueName { get => _queueName; set { if (_queueName == value) return; _queueName = value; Raise(nameof(QueueName)); Raise(nameof(QueueSort)); } }
    /// <summary>Name of the sidebar category the download falls in (set by the main window); empty for torrents.</summary>
    public string CategoryName { get => _categoryName; set { if (_categoryName == value) return; _categoryName = value; Raise(nameof(CategoryName)); Raise(nameof(CategorySort)); } }
    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    public string AddedText => ListDates.Short(AddedAt);
    public string AddedTip => ListDates.Full(AddedAt);
    public string CompletedText => ListDates.Short(CompletedAt);
    public string CompletedTip => ListDates.Full(CompletedAt);
    /// <summary>Time from the first start to the finish; null when either is unknown.</summary>
    public TimeSpan? Duration => CompletedAt is { } done && StartedAt is { } start && done >= start ? done - start : null;
    public string DurationText => Duration is { } d ? FormatTime(d) : "";
    /// <summary>Bytes per second over the whole run of a finished download; null when the run time or the size is unknown.</summary>
    public double? AverageSpeed => Duration is { TotalSeconds: > 0.5 } d && (TotalBytes > 0 ? TotalBytes : DownloadedBytes) is > 0 and var bytes ? bytes / d.TotalSeconds : null;
    public string AverageSpeedText => AverageSpeed is { } s ? Loc.Speed(s) : "";
    /// <summary>The folder the file is saved in.</summary>
    public string SaveFolder
    {
        get
        {
            var path = IsTorrent ? SavePath : FilePath;
            if (string.IsNullOrEmpty(path)) return "";
            try { return IsTorrent ? path : Path.GetDirectoryName(path) ?? ""; } catch (Exception ex) when (ex is ArgumentException or PathTooLongException) { return ""; }
        }
    }
    /// <summary>The host the download comes from (no path, no login); empty for torrents.</summary>
    public string SiteText => IsTorrent || !Uri.TryCreate(Url, UriKind.Absolute, out var u) || string.IsNullOrEmpty(u.Host) ? "" : u.IdnHost.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? u.IdnHost[4..] : u.IdnHost;
    /// <summary>What the checksum checks found: the pasted checksum's result, else the published checksum's.</summary>
    public string ChecksumResultText => ChecksumText ?? (IsComplete && ChecksumVerified ? Loc.T("checksum.state.ok") : "");
    /// <summary>HTTP, FTP, Torrent, Stream or YouTube.</summary>
    public string SourceTypeText => Loc.T(SourceTypeKey);
    private string SourceTypeKey => IsTorrent ? "list.source.torrent" : IsYoutube ? "list.source.youtube" : IsStream ? "list.source.stream" : IsFtp ? "list.source.ftp" : "list.source.http";

    // Sort keys (real values; empty last in both directions; ties fall back to Added, newest first).
    public long AddedSort => AddedAt?.UtcTicks ?? EmptyLast;
    /// <summary>Secondary key: newest Added first; rows without a date last.</summary>
    public long AddedTieSort => AddedAt?.UtcTicks ?? long.MinValue;
    public long CompletedSort => CompletedAt?.UtcTicks ?? EmptyLast;
    public long DurationSort => Duration?.Ticks ?? EmptyLast;
    public double AverageSpeedSort => AverageSpeed ?? (SortDescending ? double.MinValue : double.MaxValue);
    public double RemainingSort => RemainingTime is { } t && Status is "Downloading" or "Processing" ? t.TotalSeconds : IsComplete ? 0 : SortDescending ? double.MinValue : double.MaxValue;
    public string QueueSort => QueueName.Length > 0 ? QueueName : EmptyLastText;
    public string CategorySort => CategoryName.Length > 0 ? CategoryName : EmptyLastText;
    public string FolderSort => SaveFolder is { Length: > 0 } f ? f : EmptyLastText;
    public string SiteSort => SiteText is { Length: > 0 } s ? s : EmptyLastText;
    public string ServerSort => ServerText is { Length: > 0 } s ? s : EmptyLastText;
    public string ChecksumSort => ChecksumResultText is { Length: > 0 } s ? s : EmptyLastText;
    public string SourceSort => SourceTypeKey;
    /// <summary>Group by day: 0 = today, 1 = yesterday, 2 = earlier (by the finish time, else the time it was added); rows without a date are 'earlier'.</summary>
    public int DayGroup => ListDates.DayGroup(CompletedAt ?? AddedAt);

    /// <summary>The filter box also matches the date texts (short and full) of Added and Completed.</summary>
    public bool MatchesDate(string query) =>
        AddedText.Contains(query, StringComparison.CurrentCultureIgnoreCase) || CompletedText.Contains(query, StringComparison.CurrentCultureIgnoreCase)
        || AddedTip.Contains(query, StringComparison.CurrentCultureIgnoreCase) || CompletedTip.Contains(query, StringComparison.CurrentCultureIgnoreCase);
}

/// <summary>2.1.0: dates in the download list: 'Today 14:32', 'Yesterday 09:10', else the short date and time of the app language; the tooltip has the full date and time.
/// The clock is injectable for tests.</summary>
public static class ListDates
{
    public static Func<DateTimeOffset> Clock { get; set; } = () => DateTimeOffset.Now;
    public static string Short(DateTimeOffset? value)
    {
        if (value is not { } v) return "";
        var local = v.ToLocalTime(); var today = Clock().ToLocalTime().Date;
        var time = local.ToString("t", Loc.Culture);
        if (local.Date == today) return Loc.T("list.date.today", time);
        if (local.Date == today.AddDays(-1)) return Loc.T("list.date.yesterday", time);
        return local.ToString("g", Loc.Culture);
    }
    public static string Full(DateTimeOffset? value) => value is { } v ? v.ToLocalTime().ToString("F", Loc.Culture) : "";
    public static int DayGroup(DateTimeOffset? value)
    {
        if (value is not { } v) return 2;
        var day = v.ToLocalTime().Date; var today = Clock().ToLocalTime().Date;
        return day >= today ? 0 : day == today.AddDays(-1) ? 1 : 2;
    }
    public static string GroupName(int group) => Loc.T(group switch { 0 => "list.group.today", 1 => "list.group.yesterday", _ => "list.group.earlier" });
}
