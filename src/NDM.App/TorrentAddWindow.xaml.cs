// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.IO;
using System.Windows;
using Microsoft.Win32;
using NDM.Torrent;

using NDM.App.Localization;
namespace NDM.App;

public delegate Task<TorrentMetadata> MetadataFetcher(string magnetUri, TimeSpan timeout, CancellationToken ct);

/// <summary>File-selection step shown before any torrent is added. Magnets fetch metadata first (progress, timeout, cancel).</summary>
public partial class TorrentAddWindow : Window
{
    private readonly AppSettings _settings;
    private readonly string? _magnet;
    private readonly byte[]? _data;
    private readonly MetadataFetcher? _fetch;
    private readonly TimeSpan _timeout;
    private readonly Func<MetadataStatus?>? _status;
    private CancellationTokenSource? _cts;
    private IReadOnlyList<TorrentFileNode> _roots = Array.Empty<TorrentFileNode>();
    private string _name = "";
    private int _fileCount;
    private bool _folderEdited;
    public TorrentAddSelection? Selection { get; private set; }
    /// <summary>2.1.0: the folder chosen in Add download counts as typed by the user, so the file-type rules do not replace it.</summary>
    public void PresetFolder(string path) { _folderEdited = true; SaveFolder.Text = path; }
    /// <summary>Completes when metadata is loaded or failed; lets tests await the fetch.</summary>
    public Task MetadataTask { get; private set; } = Task.CompletedTask;
    public bool MetadataReady { get; private set; }
    public string? MetadataError { get; private set; }

    public TorrentAddWindow(AppSettings settings, string? magnet, byte[]? torrentData, MetadataFetcher? fetch, TimeSpan? metadataTimeout = null, string? sourcePath = null, Func<MetadataStatus?>? statusProbe = null)
    {
        _status = statusProbe;
        _settings = settings; _magnet = magnet; _data = torrentData; _fetch = fetch; _timeout = metadataTimeout ?? TorrentService.DefaultMetadataTimeout;
        InitializeComponent(); WindowPlacements.Track(this, "TorrentAdd");
        SaveFolder.Text = settings.TorrentDownloadDirectory.Length > 0 ? settings.TorrentDownloadDirectory : settings.DownloadDirectory;
        SaveFolder.TextChanged += (_, _) => { _folderEdited |= SaveFolder.IsKeyboardFocusWithin; UpdateSpace(); };
        SourceText.Text = magnet ?? (string.IsNullOrEmpty(sourcePath) ? Loc.T("torrentadd.source_file") : sourcePath);
        Closed += (_, _) => { _cts?.Cancel(); };
        Loaded += (_, _) => Begin();
    }

    private void Begin()
    {
        if (_data is not null) { FetchPanel.Visibility = Visibility.Collapsed; LoadFromTorrentData(_data); return; }
        MetadataTask = FetchAsync();
    }

    /// <summary>Starts (or restarts) the metadata fetch for a magnet.</summary>
    public Task StartMetadataFetch() => MetadataTask = FetchAsync();

    private async Task FetchAsync()
    {
        if (_magnet is null || _fetch is null) { ShowMetadataError(Loc.T("torrentadd.error.no_engine")); return; }
        _cts?.Cancel();
        var cts = _cts = new CancellationTokenSource();
        RetryButton.Visibility = Visibility.Collapsed; FetchBar.Visibility = Visibility.Visible; FetchPanel.Visibility = Visibility.Visible; ErrorText.Text = "";
        var started = DateTime.UtcNow;
        var ticker = new System.Windows.Threading.DispatcherTimer(TimeSpan.FromSeconds(1), System.Windows.Threading.DispatcherPriority.Background,
            (_, _) => { FetchText.Text = FetchLine((int)(DateTime.UtcNow - started).TotalSeconds); var hint = FetchHint_(); FetchHint.Text = hint ?? ""; FetchHint.Visibility = hint is null ? Visibility.Collapsed : Visibility.Visible; }, Dispatcher);
        FetchText.Text = FetchLine(0);
        try
        {
            var meta = await _fetch(_magnet, _timeout, cts.Token);
            if (cts.IsCancellationRequested) return;
            ShowFiles(meta.Name, meta.Files.Select(f => (f.Path, f.Length)).ToList());
        }
        catch (OperationCanceledException) { if (!cts.IsCancellationRequested) ShowMetadataError(Loc.T("torrentadd.error.interrupted")); }
        catch (MetadataTimeoutException ex) { ShowMetadataError(TimeoutMessage(ex.Reason, ex.Status)); }
        catch (TimeoutException) { ShowMetadataError(Loc.T("torrentadd.error.timeout", (int)_timeout.TotalSeconds)); }
        catch (TorrentRejectedException ex) { ShowMetadataError(ErrorMessages.Describe(ex.Message)); }
        catch (Exception ex) { ShowMetadataError(Loc.T("torrentadd.error.fetch", ErrorMessages.OneLine(ex.Message))); }
        finally { ticker.Stop(); }
    }

    /// <summary>"Looking for peers: DHT nodes N, connections M" with the attempt and the time, or the plain waiting line while no numbers are known yet.</summary>
    public string FetchLine(int elapsedSeconds)
    {
        var status = _status?.Invoke();
        if (status is null) return Loc.T("torrentadd.fetching", elapsedSeconds, (int)_timeout.TotalSeconds);
        return status.DhtEnabled
            ? Loc.T("torrentadd.searching", elapsedSeconds, (int)_timeout.TotalSeconds, status.DhtNodes, status.Connections, status.Attempt, status.Attempts)
            : Loc.T("torrentadd.searching_no_dht", elapsedSeconds, (int)_timeout.TotalSeconds, status.Connections, status.Attempt, status.Attempts);
    }

    /// <summary>1.13.2: after a while with no connection at all, a short line says what was tried (trackers answering, listen port, proxy for torrents) and the likely reason,
    /// so the wait is not just "Looking for peers". Null while there is nothing to add (no status yet, a peer is connected, or it is too early).</summary>
    public string? FetchHint_()
    {
        var s = _status?.Invoke();
        if (s is null || s.Connections > 0 || s.Elapsed < TimeSpan.FromSeconds(15)) return null;
        var trackers = s.Trackers == 0 ? Loc.T("torrentadd.hint.trackers_none")
            : s.UdpTrackersTested > 0 ? Loc.T("torrentadd.hint.trackers_answered", s.UdpTrackersAnswered, s.UdpTrackersTested, s.Trackers)
            : Loc.T("torrentadd.hint.trackers_untested", s.Trackers);
        var facts = Loc.T("torrentadd.hint.facts", trackers, s.ListenPort, Loc.T(s.PortMapping ? "torrentadd.hint.mapping_on" : "torrentadd.hint.mapping_off"),
            s.ProxyEndpoint ?? Loc.T("torrentadd.hint.proxy_none"));
        string reason = s.ProxyEndpoint is not null ? Loc.T("torrentadd.hint.reason_proxy")
            : s.UdpTrackersTested > 0 && s.UdpTrackersAnswered == 0 ? Loc.T("torrentadd.hint.reason_trackers_silent")
            : Loc.T("torrentadd.hint.reason_nobody");
        return facts + " " + reason;
    }

    /// <summary>The timeout text with the likely reason, worked out from the last numbers of the search.</summary>
    public string TimeoutMessage(MetadataFailure reason, MetadataStatus status) => reason switch
    {
        MetadataFailure.DhtUnreachable => Loc.T("torrentadd.error.timeout_dht_unreachable", (int)_timeout.TotalSeconds),
        MetadataFailure.DhtOff => Loc.T("torrentadd.error.timeout_dht_off", (int)_timeout.TotalSeconds),
        MetadataFailure.PeersWithoutMetadata => Loc.T("torrentadd.error.timeout_peers_silent", (int)_timeout.TotalSeconds, status.Connections),
        _ => Loc.T("torrentadd.error.timeout_no_peers", (int)_timeout.TotalSeconds, status.DhtNodes),
    };

    public void LoadFromTorrentData(byte[] data)
    {
        try
        {
            var torrent = TorrentValidator.LoadTorrent(data);
            ShowFiles(torrent.Name, torrent.Files.Select(f => (f.Path, f.Length)).ToList());
        }
        catch (TorrentRejectedException ex) { ShowMetadataError(ErrorMessages.Describe(ex.Message)); }
    }

    private void ShowFiles(string name, IReadOnlyList<(string Path, long Length)> files)
    {
        _name = name; _fileCount = files.Count;
        TitleText.Text = name; FetchPanel.Visibility = Visibility.Collapsed;
        _roots = TorrentFileTree.Build(files, UpdateSelection);
        FileTree.ItemsSource = _roots;
        if (!_folderEdited) SaveFolder.Text = TorrentSavePlanner.DefaultFolder(_settings, files);
        MetadataReady = true; MetadataError = null;
        PausedButton.IsEnabled = StartButton.IsEnabled = true;
        UpdateSelection();
    }

    private void ShowMetadataError(string message)
    {
        MetadataError = message; MetadataReady = false;
        FetchBar.Visibility = Visibility.Collapsed; FetchText.Text = ""; ErrorText.Text = message;
        RetryButton.Visibility = _magnet is not null ? Visibility.Visible : Visibility.Collapsed;
    }

    private long TotalBytes => _roots.SelectMany(r => r.Leaves()).Sum(l => l.Length);
    private void UpdateSelection()
    {
        int count = TorrentFileTree.SelectedIndexes(_roots).Count;
        SelectionText.Text = Loc.T("torrentadd.selection", count, _fileCount, DownloadRow.FormatBytes(TorrentFileTree.SelectedBytes(_roots)), DownloadRow.FormatBytes(TotalBytes));
        UpdateSpace();
    }
    private void UpdateSpace()
    {
        if (SpaceText is null) return;
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(SaveFolder.Text.Trim()));
            if (string.IsNullOrEmpty(root)) { SpaceText.Text = ""; return; }
            long free = new DriveInfo(root).AvailableFreeSpace, need = TorrentFileTree.SelectedBytes(_roots);
            SpaceText.Text = Loc.T("torrentadd.free", root, DownloadRow.FormatBytes(free)) + (need > free ? ". " + Loc.T("torrentadd.not_enough") : "");
        }
        catch (Exception) { SpaceText.Text = ""; }
    }

    private void SelectAll_Click(object sender, RoutedEventArgs e) { foreach (var r in _roots) r.IsChecked = true; }
    private void SelectNone_Click(object sender, RoutedEventArgs e) { foreach (var r in _roots) r.IsChecked = false; }
    private void Retry_Click(object sender, RoutedEventArgs e) => StartMetadataFetch();
    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFolderDialog { Title = Loc.T("torrentadd.picker.title"), Multiselect = false };
        if (Directory.Exists(SaveFolder.Text)) picker.InitialDirectory = SaveFolder.Text;
        if (picker.ShowDialog(this) == true) { _folderEdited = true; SaveFolder.Text = picker.FolderName; }
    }
    private void StartNow_Click(object sender, RoutedEventArgs e) => Accept(true);
    private void AddPaused_Click(object sender, RoutedEventArgs e) => Accept(false);

    private void Accept(bool startNow)
    {
        ErrorText.Text = "";
        if (!MetadataReady) { ErrorText.Text = MetadataError ?? Loc.T("torrentadd.error.wait"); return; }
        var selected = TorrentFileTree.SelectedIndexes(_roots);
        if (selected.Count == 0) { ErrorText.Text = Loc.T("torrentadd.error.select"); return; }
        var folder = SaveFolder.Text.Trim();
        if (!Path.IsPathFullyQualified(folder)) { ErrorText.Text = Loc.T("torrentadd.error.folder"); return; }
        try
        {
            folder = Path.GetFullPath(folder);
            Directory.CreateDirectory(folder);
            string probe = Path.Combine(folder, ".ndm-write-test-" + Guid.NewGuid().ToString("N"));
            using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose)) { }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        { ErrorText.Text = Loc.T("torrentadd.error.not_writable"); return; }
        Selection = new TorrentAddSelection(_magnet, _data, _name, folder, selected, _fileCount, startNow);
        try { DialogResult = true; } catch (InvalidOperationException) { Close(); }
    }
}
