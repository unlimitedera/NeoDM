// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using NDM.App.Localization;
using NDM.Core;

namespace NDM.App;

public sealed partial class DownloadRow : INotifyPropertyChanged
{
    // meadow follows a spare hour for the harbour.
    public string Id { get; }
    public string Url { get; private set; } = "";
    public string FileName { get; private set; } = "";
    public string FilePath { get; private set; } = "";
    public string? Referer { get; private set; }
    /// <summary>2.0.0: the page the download was started from (kept so an expired link can be refreshed there).</summary>
    public string? PageUrl { get; private set; }
    /// <summary>1.9.0: the package (group) the download was added with; empty for single downloads.</summary>
    public string? Package { get; private set; }
    /// <summary>1.16.0: the queue the download belongs to, and its place in that queue (set by the window; sorts the list inside a queue).</summary>
    public string QueueId { get; private set; } = "";
    public int QueuePos { get; set; }
    public string PackageText => Package ?? "";
    public DateTimeOffset? AddedAt { get; private set; }
    public int TorrentFileCount { get; private set; }
    public string Status { get; private set; } = "";
    private string? _error;
    /// <summary>The text shown for a failure: for a web page sent instead of the file, the localized sentence built from the two sizes; otherwise the engine's message.</summary>
    public string? Error
    {
        get => IsPairJoinFailure ? Loc.T(ErrorCode == DownloadManager.PairToolCode ? "error.pair_tool" : "error.pair_join") : IsChecksum ? Loc.T("error.checksum") : IsFtpFailure ? Loc.T("error." + ErrorCode!.Replace('-', '_')) : IsStalled ? Loc.T("error.stalled", ErrorStatus ?? 30) : IsNoAnswer ? Loc.T("error.no_answer", ErrorStatus ?? 30) : IsFileChanged ? Loc.T("error.file_changed") : IsHttpFailure ? (IsStream ? StreamMessages.ForStatus(ErrorStatus!.Value) : Loc.T(HttpFailureKey(ErrorStatus)!, ErrorStatus!.Value)) : OffersStream ? Loc.T("stream.detected") : StreamMessages.ForJob(ErrorCode, ErrorSegment, ErrorStatus) is { } streamText && Status == "Failed" ? streamText : IsWrongContent ? (ErrorRedirected ? Loc.T("error.wrong_content_redirect") : WrongContentText(ErrorReceivedBytes, ErrorExpectedBytes)) : IsDiskSpace ? DiskSpaceText : _error;
        private set => _error = value;
    }
    /// <summary>The engine's error category (for example "wrong-content"); null for an ordinary error.</summary>
    public string? ErrorCode { get; private set; }
    /// <summary>For <c>http-status</c>: the status the server answered with.</summary>
    public int? ErrorStatus { get; private set; }
    /// <summary>The attempt trail of the last run ("Attempt 1: 403, Attempt 2 (without Range): 200"); shown in the progress window's details.</summary>
    public string? Attempts { get; private set; }
    /// <summary>The key of the plain-words sentence for a failed request status (400 401 403 404 405 406 429 5xx); null for other statuses.</summary>
    public static string? HttpFailureKey(int? status) => status switch { 400 or 401 or 403 or 404 or 405 or 406 or 429 => "error.status." + status, >= 500 and <= 599 => "error.status.5xx", _ => null };
    /// <summary>True when the server refused the request with a status that has an explanation (the engine tried its other request shapes first).</summary>
    public bool IsHttpFailure => Status == "Failed" && ErrorCode == CompatibilityLadder.HttpStatusError && HttpFailureKey(ErrorStatus) is not null;
    /// <summary>The failure has the 'Open the page in the browser' action: a web page came instead of the file, or the server refused the request.</summary>
    /// <summary>2.0.0: the link probably expired (the server refused it) and the job knows its page: the 'Refresh link' action.</summary>
    public bool OffersRefresh => Status == "Failed" && !IsStream && !IsYoutube && !IsTorrent && !IsPair && ErrorCode == CompatibilityLadder.HttpStatusError && RefreshLink.ExpiryStatus(ErrorStatus) && RefreshLink.CleanPage(PageUrl) is not null;
    /// <summary>2.1.0: a plain HTTP download that is not finished can be given a new address (Change link).</summary>
    public bool CanChangeLink => !IsTorrent && !IsStream && !IsYoutube && !IsFtp && !IsPair && !IsComplete && Status != "Processing";
    public bool OffersBrowser => (IsWrongContent && !StreamDetected) || (IsHttpFailure && !IsStream);
    // Streaming downloads (1.6.0).
    /// <summary>HLS or DASH for a streaming download; None for an ordinary file.</summary>
    public StreamKind Stream { get; private set; }
    public bool IsYoutube { get; private set; }
    public bool TotalBytesEstimated { get; private set; }
    public string? YoutubePhase { get; private set; }
    public string HelperPhaseText => Loc.T("youtube.phase." + (YoutubePhase ?? "reading"));
    public bool IsStream => Stream != StreamKind.None;
    public int SegmentsDone { get; private set; }
    public int SegmentsTotal { get; private set; }
    /// <summary>The engine's note on a finished stream (<c>needs-muxer</c>, <c>mux-failed</c>).</summary>
    public string? StreamNote { get; private set; }
    /// <summary>What a running stream is doing now (pieces, joining, merging).</summary>
    public string? StreamPhase { get; private set; }
    /// <summary>A plain download came back as a playlist or manifest: the stream dialog can take over.</summary>
    public bool StreamDetected { get; private set; }
    public StreamKind DetectedStream { get; private set; }
    public int? ErrorSegment { get; private set; }
    public IReadOnlyList<string> AdditionalFiles { get; private set; } = Array.Empty<string>();
    /// <summary>The failed plain download was a streaming playlist: offer "Download as stream".</summary>
    /// <summary>The failure text is already in the active language (not an engine message that still needs mapping).</summary>
    /// <summary>2.0.0: the transfer stopped because a drive is short of space; the sentence names the drive and the numbers.</summary>
    public bool IsDiskSpace => Status == "Failed" && ErrorCode == DownloadManager.DiskSpaceCode && ErrorExpectedBytes is > 0 && _error is not null && System.Text.RegularExpressions.Regex.IsMatch(_error, @"disk space on [^:\s]+:?");
    private string DiskSpaceText => Loc.T("error.disk_space", System.Text.RegularExpressions.Regex.Match(_error ?? "", @"disk space on ([^:\s]+:?)").Groups[1].Value, Loc.Size(ErrorExpectedBytes ?? 0), Loc.Size(ErrorReceivedBytes ?? 0));
    public bool IsChecksum => Status == "Failed" && ErrorCode == DownloadManager.ChecksumCode;
    /// <summary>2.1.0: an FTP server refused the login, did not have the file, would not make a secure connection, was busy, or answered unexpectedly.</summary>
    public bool IsFtpFailure => Status == "Failed" && ErrorCode is "ftp-login" or "ftp-notfound" or "ftp-tls" or "ftp-busy" or "ftp-protocol";
    /// <summary>2.1.0: the server stopped sending data (or stopped answering) and the automatic retries ran out; the sentence names the seconds waited.</summary>
    public bool IsStalled => Status == "Failed" && ErrorCode == DownloadManager.StalledCode && ErrorStatus is > 0;
    public bool IsNoAnswer => Status == "Failed" && ErrorCode == DownloadManager.NoAnswerCode && ErrorStatus is > 0;
    /// <summary>2.1.0: the address now serves a different file than the saved parts belong to; the user agrees to start over.</summary>
    public bool IsFileChanged => Status is "Failed" or "Paused" && ErrorCode == DownloadManager.FileChangedCode;
    /// <summary>2.1.0: the details offer 'Start over' (the saved parts are deleted only after the click).</summary>
    public bool OffersStartOver => IsFileChanged;
    /// <summary>2.1.0: a plain note about the last run (code <c>part-mismatch</c>: part N did not match the server and is fetched again); null when there is none.</summary>
    public string? NoticeCode { get; private set; }
    public int NoticeNumber { get; private set; }
    public string? NoticeText => NoticeCode == "part-mismatch" ? Loc.T("progress.notice.part_mismatch", NoticeNumber) : null;
    /// <summary>2.1.0: the two halves of a pair are saved but could not be joined; Resume tries the join again.</summary>
    public bool IsPairJoinFailure => Status == "Failed" && ErrorCode is DownloadManager.PairJoinCode or DownloadManager.PairToolCode;
    public bool ErrorIsLocalized => IsPairJoinFailure || IsChecksum || IsFtpFailure || IsDiskSpace || IsStalled || IsNoAnswer || IsFileChanged || OffersBrowser || OffersStream || (Status == "Failed" && (StreamMessages.ForJob(ErrorCode, ErrorSegment, ErrorStatus) is not null || (IsHttpFailure && IsStream)));
    public bool OffersStream => Status == "Failed" && ErrorCode == ContentGuard.WrongContent && StreamDetected && !IsStream;
    public string PiecesText => Loc.T("stream.pieces", SegmentsDone, SegmentsTotal);
    public string StreamBadge => Loc.T("stream.badge");
    public string StreamTip => Loc.T(Stream == StreamKind.Dash ? "stream.type.dash" : "stream.type.hls");
    public Visibility StreamBadgeVisibility => IsStream ? Visibility.Visible : Visibility.Collapsed;
    /// <summary>The line about how a finished stream was saved (two files, not joined); null when nothing special.</summary>
    public string? StreamNoteText => !IsStream || !IsComplete ? null : StreamMessages.NoteText(StreamNote);
    public long? ErrorReceivedBytes { get; private set; }
    public long? ErrorExpectedBytes { get; private set; }
    public bool ErrorRedirected { get; private set; }
    /// <summary>True when the site sent a web page instead of the file (an expired or browser-only link).</summary>
    public bool IsWrongContent => Status == "Failed" && ErrorCode == ContentGuard.WrongContent;
    /// <summary>The page the download was started from, when it is an https address the browser can open; otherwise null.</summary>
    public string? PageToOpen => OffersBrowser && Uri.TryCreate(Referer, UriKind.Absolute, out var page) && page.Scheme == Uri.UriSchemeHttps ? page.AbsoluteUri : null;
    public static string WrongContentText(long? received, long? expected) =>
        received is not null && expected is > 0 ? Loc.T("error.wrong_content", FormatBytes(received.Value), FormatBytes(expected.Value))
        : received is not null ? Loc.T("error.wrong_content_got", FormatBytes(received.Value))
        : Loc.T("error.wrong_content_plain");
    public DateTimeOffset? ScheduledAt { get; private set; }
    public long TotalBytes { get; private set; }
    public long DownloadedBytes { get; private set; }
    public double Speed { get; private set; }
    public double Progress { get; private set; }
    public TimeSpan? RemainingTime { get; private set; }
    public bool? ResumeSupported { get; private set; }
    public int ActiveConnectionCount { get; private set; }
    public int ConnectionLimit { get; private set; }
    public IReadOnlyList<DownloadSegmentSnapshot> Segments { get; private set; } = Array.Empty<DownloadSegmentSnapshot>();
    /// <summary>One row per connection for the progress window; a job that is still connecting shows one placeholder row.</summary>
    public IReadOnlyList<DownloadSegmentRow> ConnectionRows => !IsYoutube && Segments.Count == 0 && Status is "Connecting" or "Downloading"
        ? new[] { new DownloadSegmentRow(1, new DownloadSegmentSnapshot(0, 0, 0, false), true) }
        : Segments.Select((s, i) => new DownloadSegmentRow(i + 1, s, Status is "Downloading" or "Connecting")).ToArray();
    public IReadOnlyList<DownloadSegmentRow> SegmentRows => Segments.Select((s, i) => new DownloadSegmentRow(i + 1, s)).ToArray();
    // Torrent adapter: a torrent snapshot is projected onto the same columns; Id is "bt:<info hash>" so it can never collide with a job id.
    public bool IsTorrent { get; private set; }
    public string TorrentId { get; private set; } = "";
    public string SavePath { get; private set; } = "";
    public int Seeds { get; private set; }
    public int Peers { get; private set; }
    public double Ratio { get; private set; }
    public double UploadSpeed { get; private set; }
    public static string TorrentRowId(string infoHash) => "bt:" + infoHash;
    public bool IsComplete => Status.Equals("Completed", StringComparison.OrdinalIgnoreCase) || (IsTorrent && Status == "Seeding");
    public bool CanResume => Status is "Paused" or "Failed" or "Canceled" || (IsTorrent && Status == "Completed");
    /// <summary>1.11.0: 'Add to queue' applies to a paused, stopped or failed file download (the engine queues it and starts it when a slot is free). Torrents have no queue state, so they never offer it.</summary>
    /// <summary>2.0.0: a download waiting for a free slot (not a torrent: that engine has no queued state) can start at once.</summary>
    public bool CanStartNow => !IsTorrent && Status is "Queued" or "Scheduled";
    public bool CanQueue => !IsTorrent && Status is "Paused" or "Failed" or "Canceled";
    public bool CanPause => Status is "Downloading" or "Queued" or "Connecting" or "Scheduled" || (IsTorrent && Status is "Checking" or "Seeding");
    /// <summary>Doing work that should block 'quit' prompts and 'when downloads finish'. Seeding does not count as busy.</summary>
    public bool IsBusy => Status is "Downloading" or "Processing" or "Queued" or "Connecting" or "Scheduled" or "Checking";
    public string StatusText => IsYoutube && Status == "Downloading" ? HelperPhaseText : IsStream && Status == "Downloading" && StreamMessages.PhaseText(StreamPhase) is { } phase ? phase : Loc.Status(Status);
    public string TorrentSummary => Loc.T("row.torrent_summary", Seeds, Peers, Ratio, Loc.Speed(Speed), Loc.Speed(UploadSpeed));
    public string DisplayUrl => IsTorrent ? Loc.T("row.torrent_id", TorrentId) : Url.Length == 0 ? Loc.T("row.download_url") : Uri.TryCreate(Url, UriKind.Absolute, out var uri) ? uri.GetLeftPart(UriPartial.Path) : Loc.T("row.download_url");
    public string Percent => TotalBytes > 0 ? $"{DisplayProgress:0}%" : IsComplete ? "100%" : "—";
    public string Size => TotalBytes > 0 ? ((IsStream || TotalBytesEstimated) && !IsComplete ? Loc.T("stream.size_estimate", FormatBytes(DisplayTotal)) : FormatBytes(DisplayTotal)) : IsComplete ? FormatBytes(DownloadedBytes) : Loc.T("row.unknown");
    public string Downloaded => FormatBytes(DisplayBytes);
    public string SpeedText => Status is "Downloading" or "Processing" && Speed > 0 ? Loc.Speed(DisplaySpeed) : IsTorrent && Status == "Seeding" && UploadSpeed > 0 ? "↑ " + Loc.Speed(UploadSpeed) : "—";
    public string Remaining => IsComplete ? Loc.T("row.done") : IsTorrent && Status == "Checking" ? Loc.Status("Checking") : RemainingTime is { } time && Status is "Downloading" or "Processing" ? FormatTime(TimeSpan.FromSeconds(Math.Max(0, shownEta.Value(Now)))) : "—";
    public string ResumeSupport => ResumeSupported switch { true => Loc.T("row.resume_supported"), false => Loc.T("row.resume_unsupported"), _ => Loc.T("row.resume_unknown") };
    public string Connections => Loc.T("row.connections", ActiveConnectionCount, ConnectionLimit);
    public string Detail
    {
        get
        {
            string attention = !string.IsNullOrWhiteSpace(Error) ? "  ·  " + Loc.T("row.needs_attention") : "";
            if (IsTorrent) return $"{Loc.T("row.detail_sizes", Downloaded, Size)}  ·  {TorrentSummary}" + attention;
            return Loc.T("row.detail_sizes", Downloaded, Size) + (IsStream && SegmentsTotal > 0 && !IsComplete ? "  ·  " + PiecesText : "") + (Speed > 0 ? $"  ·  {SpeedText}" : "") + (RemainingTime.HasValue ? "  ·  " + Loc.T("row.detail_remaining", Remaining) : "")
                + (ScheduledAt.HasValue ? "  ·  " + Loc.T("row.detail_scheduled", Loc.DateTime(ScheduledAt.Value)) : "") + attention;
        }
    }
    /// <summary>Which status colour token the row uses (Completed, Downloading, Paused, Failed, Queued, Seeding); the Status column picks Status{Kind}Brush from the active theme.</summary>
    public string StatusKind => IsTorrent && Status == "Seeding" ? "Seeding" : ChecksumProblem ? "Failed" : Status.Equals("Completed", StringComparison.OrdinalIgnoreCase) ? "Completed" : Status switch
    {
        "Downloading" or "Processing" or "Connecting" or "Checking" => "Downloading",
        "Paused" or "Stopped" or "Canceled" => "Paused",
        "Failed" => "Failed",
        _ => "Queued",
    };
    /// <summary>A failed job that the Resume action can retry; the Status column then offers the retry on click.</summary>
    public bool CanRetryFromStatus => Status == "Failed" && CanResume && !IsWrongContent && !OffersStream;
    /// <summary>Text of the Status column: the plain status, or the status with the retry hint.</summary>
    public string StatusDisplay => CanRetryFromStatus ? Loc.T("row.failed_retry") : ChecksumText is { } checksum ? StatusText + "  ·  " + checksum : StatusText;
    public string StatusTip => CanRetryFromStatus ? Loc.T("row.failed_retry_tip") : OffersChecksumChoice ? Loc.T("checksum.menu") : "";
    public Brush StatusBrush => (Brush?)Application.Current?.TryFindResource("Status" + StatusKind + "Brush") ?? Brushes.Gray;
    public DownloadRow(DownloadJob job) { Id = job.Id; Update(job); }
    /// <summary>Returns true only when observable snapshot values change.</summary>
    public bool Update(DownloadJob job)
    {
        if (job.Id != Id) throw new ArgumentException("Snapshot belongs to another download.", nameof(job));
        var speed = double.IsFinite(job.SpeedBytesPerSecond) ? Math.Max(0, job.SpeedBytesPerSecond) : 0;
        var progress = double.IsFinite(job.Progress) ? Math.Clamp(job.Progress, 0, 100) : 0;
        bool changed = ServerDiffers(job) || ChecksumDiffers(job) || DatesDiffer(job) || QueueId != job.QueueId || Package != job.Package || IsYoutube != job.IsYoutube || TotalBytesEstimated != job.TotalBytesEstimated || YoutubePhase != job.YoutubePhase || Referer != job.Referer || AddedAt != job.AddedAt || Url != job.Url || FileName != job.FileName || FilePath != job.FilePath || NoticeCode != job.NoticeCode || NoticeNumber != job.NoticeNumber || Status != job.Status || _error != job.Error || ErrorCode != job.ErrorCode || ErrorStatus != job.ErrorStatus || Attempts != job.Attempts || NoticeCode != job.NoticeCode || NoticeNumber != job.NoticeNumber || ErrorReceivedBytes != job.ErrorReceivedBytes || ErrorExpectedBytes != job.ErrorExpectedBytes || ErrorRedirected != job.ErrorRedirected || ScheduledAt != job.ScheduledAt || TotalBytes != job.TotalBytes || DownloadedBytes != job.DownloadedBytes || Speed != speed || Progress != progress || RemainingTime != job.RemainingTime || ResumeSupported != job.ResumeSupported || ActiveConnectionCount != job.ActiveConnectionCount || ConnectionLimit != job.ConnectionLimit || !Segments.SequenceEqual(job.Segments)
            || Stream != job.Stream || SegmentsDone != job.SegmentsDone || SegmentsTotal != job.SegmentsTotal || StreamNote != job.StreamNote || StreamPhase != job.StreamPhase || StreamDetected != job.StreamDetected || DetectedStream != job.DetectedStream || ErrorSegment != job.ErrorSegment || !AdditionalFiles.SequenceEqual(job.AdditionalFiles);
        if (!changed) return false;
        IsYoutube = job.IsYoutube; TotalBytesEstimated = job.TotalBytesEstimated; YoutubePhase = job.YoutubePhase;
        Url = job.Url; FileName = job.FileName; FilePath = job.FilePath; Status = job.Status; Referer = job.Referer; PageUrl = job.PageUrl; Package = job.Package; QueueId = job.QueueId; AddedAt = job.AddedAt;
        TotalBytes = job.TotalBytes; DownloadedBytes = job.DownloadedBytes; Speed = speed; Progress = progress;
        NoticeCode = job.NoticeCode; NoticeNumber = job.NoticeNumber; Error = job.Error; ErrorCode = job.ErrorCode; ErrorStatus = job.ErrorStatus; Attempts = job.Attempts; NoticeCode = job.NoticeCode; NoticeNumber = job.NoticeNumber; ErrorReceivedBytes = job.ErrorReceivedBytes; ErrorExpectedBytes = job.ErrorExpectedBytes; ErrorRedirected = job.ErrorRedirected; ScheduledAt = job.ScheduledAt; RemainingTime = job.RemainingTime; ResumeSupported = job.ResumeSupported;
        ActiveConnectionCount = job.ActiveConnectionCount; ConnectionLimit = job.ConnectionLimit; Segments = job.Segments.ToArray();
        Stream = job.Stream; SegmentsDone = job.SegmentsDone; SegmentsTotal = job.SegmentsTotal; StreamNote = job.StreamNote; StreamPhase = job.StreamPhase; StreamDetected = job.StreamDetected; DetectedStream = job.DetectedStream; ErrorSegment = job.ErrorSegment; AdditionalFiles = job.AdditionalFiles.ToArray();
        ApplyServer(job); ApplyChecksum(job); ApplyDates(job);
        RetargetDisplay();
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
        return true;
    }
    public static string FormatTime(TimeSpan time) => Loc.Duration(time);
    public static string FormatBytes(double bytes) => Loc.Size(bytes);
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>The language changed: every computed text of the row is read again.</summary>
    public void RaiseAllChanged() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
}

public sealed record DownloadSegmentRow(int Number, DownloadSegmentSnapshot Snapshot, bool JobRunning = false)
{
    public string Downloaded => Snapshot.DownloadedBytes > 0 || Snapshot.IsActive ? DownloadRow.FormatBytes(Snapshot.DownloadedBytes) : "";
    public string Info => Snapshot.Reason is { } reason ? Loc.T("segment.reason." + reason.Replace('-', '_')) : Snapshot.IsActive ? Loc.T("segment.receiving") : Snapshot.Length > 0 && Snapshot.DownloadedBytes >= Snapshot.Length ? Loc.T("segment.complete") : JobRunning ? Loc.T("segment.connecting") : Loc.T("segment.disconnected");
    public string Range => Snapshot.Length > 0 ? Loc.T("segment.range", Snapshot.Start, Snapshot.Start + Snapshot.Length - 1) : Loc.T("row.unknown");
    public string Bytes => $"{DownloadRow.FormatBytes(Snapshot.DownloadedBytes)} / {DownloadRow.FormatBytes(Snapshot.Length)}";
    public double Progress => Snapshot.Length > 0 ? Math.Clamp(100d * Snapshot.DownloadedBytes / Snapshot.Length, 0, 100) : 0;
    public string State => Snapshot.DownloadedBytes >= Snapshot.Length && Snapshot.Length > 0 ? Loc.T("segment.state_complete") : Snapshot.IsActive ? Loc.T("segment.state_receiving") : Loc.T("segment.state_waiting");
}

