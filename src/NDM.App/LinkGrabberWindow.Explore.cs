// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using NDM.App.Localization;
using NDM.Core;

namespace NDM.App;

/// <summary>2.1.0 "Explore the site" of the link grabber (item 37): reads the pasted page links, follows links to a chosen depth and puts the files it finds into the same table. Optional; the plain paste-and-find flow is unchanged.</summary>
public partial class LinkGrabberWindow
{
    private SiteCrawler? _crawler; private CancellationTokenSource? _crawlStop; private DispatcherTimer? _crawlTimer;
    private readonly ConcurrentQueue<CrawlHit> _crawlHits = new();
    private int _crawlAdded;
    private const double ExploreExtraHeight = 330;
    /// <summary>The running (or last) crawl; tests await it.</summary>
    public Task CrawlTask { get; private set; } = Task.CompletedTask;
    public bool Exploring => _crawler is not null;
    /// <summary>The numbers of the last finished crawl.</summary>
    public CrawlSnapshot? LastCrawl { get; private set; }
    /// <summary>Tests change the crawl options (short timeouts, other fixture hosts) right before it starts. The private-network guard and the proxy are set by the window and cannot be removed here.</summary>
    public Action<SiteCrawlOptions>? CrawlOptionsHook { get; set; }

    private static readonly string[] TypeTags = { "all", "pictures", "video", "music", "documents", "archives", "programs", "custom" };

    private void InitExplore()
    {
        ExploreDepth.ItemsSource = Enumerable.Range(0, 6).Select(i => new ComboBoxItem { Content = i.ToString(), Tag = i }).ToList(); ExploreDepth.SelectedIndex = 1;
        ExploreParallel.ItemsSource = Enumerable.Range(1, 10).Select(i => new ComboBoxItem { Content = i.ToString(), Tag = i }).ToList(); ExploreParallel.SelectedIndex = 2;
        FillExploreTypes(); ExploreTypes.SelectedIndex = 0;
        Closed += (_, _) => { _crawlStop?.Cancel(); _crawlTimer?.Stop(); };
    }

    private void FillExploreTypes()
    {
        var keep = ExploreTypes.SelectedIndex;
        ExploreTypes.ItemsSource = TypeTags.Select(t => new ComboBoxItem { Content = Loc.T("grab.explore.type." + t), Tag = t }).ToList();
        ExploreTypes.SelectedIndex = keep < 0 ? 0 : keep;
    }

    private void ExploreTypes_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (ExploreCustomTypes is null) return;
        bool custom = (ExploreTypes.SelectedItem as ComboBoxItem)?.Tag as string == "custom";
        ExploreCustomTypes.IsEnabled = custom;
        if (custom && IsLoaded) ExploreCustomTypes.Focus();
    }

    private void Explore_Toggled(object sender, RoutedEventArgs e) => MakeRoom();
    private async void Explore_Click(object sender, RoutedEventArgs e) { CrawlTask = ExploreAsync(); await CrawlTask; }
    private void ExploreStop_Click(object sender, RoutedEventArgs e) => _crawlStop?.Cancel();
    /// <summary>Stops the running crawl; the files found so far stay in the table.</summary>
    public void StopExplore() => _crawlStop?.Cancel();

    /// <summary>The options the boxes describe, or null with the reason shown in the error line.</summary>
    private SiteCrawlOptions? ReadExploreOptions()
    {
        if (!int.TryParse(ExplorePages.Text.Trim(), out var pages) || pages < 1 || (ExploreSpeed.Text.Trim().Length > 0 && (!int.TryParse(ExploreSpeed.Text.Trim(), out var kib) || kib < 0)))
        { ErrorText.Text = Loc.T("grab.explore.err.numbers"); return null; }
        int speed = ExploreSpeed.Text.Trim().Length == 0 ? 0 : int.Parse(ExploreSpeed.Text.Trim());
        var tag = (ExploreTypes.SelectedItem as ComboBoxItem)?.Tag as string ?? "all";
        var types = tag == "all" ? new HashSet<string>() : tag == "custom" ? CrawlRules.ParseTypes(ExploreCustomTypes.Text) : CrawlRules.ParseTypes(tag);
        return new SiteCrawlOptions
        {
            Depth = (int)((ExploreDepth.SelectedItem as ComboBoxItem)?.Tag ?? 1), PageLimit = Math.Clamp(pages, 1, 2000), Parallel = (int)((ExploreParallel.SelectedItem as ComboBoxItem)?.Tag ?? 3),
            BytesPerSecond = (int)Math.Min(int.MaxValue, speed * 1024L), OtherSites = ExploreOther.IsChecked == true, StayBelowStartFolder = ExploreBelow.IsChecked == true,
            FileTypes = types.ToArray(), Include = CrawlPatterns.Split(ExploreInclude.Text), Exclude = CrawlPatterns.Split(ExploreExclude.Text),
        };
    }

    /// <summary>Starts exploring from the page links in the paste box and returns when it ends or is stopped. Rows found are added as they arrive.</summary>
    public async Task ExploreAsync()
    {
        if (_crawler is not null) return;
        if (SynchronizationContext.Current is null) await Dispatcher.Yield(DispatcherPriority.Normal);
        if (_debounce.IsEnabled) { _debounce.Stop(); ParseNow(); } // a pending read of the paste box would otherwise clear the error line set below
        ErrorText.Text = ""; ExploreHint.Visibility = Visibility.Collapsed;
        var starts = LinkParser.Parse(LinksInput.Text).Links.Where(l => l.Url.StartsWith("http", StringComparison.OrdinalIgnoreCase)).Select(l => new Uri(l.Url)).Take(20).ToList();
        if (starts.Count == 0) { ErrorText.Text = Loc.T("grab.explore.err.no_start"); return; }
        var options = ReadExploreOptions(); if (options is null) return;
        // a start page on this computer or the local network is read only when the person says so; only those hosts are then allowed
        var allowed = new List<string>();
        foreach (var host in starts.GroupBy(u => u.IdnHost + ":" + u.Port))
            if (await PrivateNetwork.IsPrivateUrlAsync(host.First().AbsoluteUri).ConfigureAwait(true)) allowed.Add(host.Key.ToLowerInvariant());
        if (allowed.Count > 0 && Dialogs.Show(this, Loc.T("grab.explore.private_text", string.Join(", ", allowed)), Loc.T("grab.explore.private_title"), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        options.AllowedPrivate = allowed;
        options.IsPrivateUrl = url => PrivateNetwork.IsPrivateUrlAsync(url);
        options.IsPrivateAddress = PrivateNetwork.IsPrivateAddress;
        options.Proxy = _settings.ProxyFor(ProxyPurpose.Download); // the global proxy for downloads
        CrawlOptionsHook?.Invoke(options);
        foreach (var row in Logic.Entries.Where(r => starts.Any(s => s.AbsoluteUri == r.Url || s.GetLeftPart(UriPartial.Path) + s.Query == r.Url))) row.Selected = false; // the start pages are sources, not files
        _crawler = new SiteCrawler(options); _crawlStop = new CancellationTokenSource(); _crawlAdded = 0;
        _crawler.FileFound += hit => _crawlHits.Enqueue(hit);
        ExploreButton.IsEnabled = false; ExploreStopButton.Visibility = Visibility.Visible; CheckButton.IsEnabled = false;
        _crawlTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, (_, _) => ShowExploreProgress(), Dispatcher); _crawlTimer.Start();
        CrawlSnapshot result;
        try { result = await _crawler.RunAsync(starts, _crawlStop.Token); }
        finally { _crawlTimer?.Stop(); }
        var notes = _crawler.Notes; var crawler = _crawler; _crawler = null; _crawlStop.Dispose(); _crawlStop = null; crawler.Dispose();
        LastCrawl = result;
        if (_closed) return;
        DrainCrawlHits(); ShowExploreProgress(result);
        ExploreButton.IsEnabled = true; ExploreStopButton.Visibility = Visibility.Collapsed; ExploreCurrent.Text = "";
        var done = Loc.T(result.Stop switch { CrawlStop.Cancelled => "grab.explore.done_stopped", CrawlStop.PageLimit => "grab.explore.done_page_limit", CrawlStop.FileLimit => "grab.explore.done_files_limit", CrawlStop.RateLimited => "grab.explore.done_rate_limit", _ => "grab.explore.done" }, result.PagesRead, result.FilesFound, result.Failed);
        if (result.Refused > 0) done += " " + Loc.T("grab.explore.refused_note", result.Refused);
        if (result.AskLimitReached) done += " " + Loc.T("grab.explore.asked_cap", options.AskLimit);
        ExploreStatus.Text = done;
        if (result.BuildsLinksInBrowser && result.FilesFound == 0) { ExploreHint.Text = Loc.T("grab.explore.hint_browser"); ExploreHint.Visibility = Visibility.Visible; }
        RebuildHosts(); ShowSummary(); UpdateCounts(); _view.Refresh();
    }

    private void DrainCrawlHits()
    {
        var batch = new List<CrawlHit>(); while (_crawlHits.TryDequeue(out var hit)) batch.Add(hit);
        if (batch.Count == 0) return;
        _crawlAdded += Logic.AddCrawled(batch);
        RebuildHosts(); UpdateCounts(); _view.Refresh();
    }

    private void ShowExploreProgress(CrawlSnapshot? final = null)
    {
        if (_closed) return;
        var s = final ?? _crawler?.Snapshot(); if (s is null) return;
        DrainCrawlHits();
        if (final is null)
        {
            ExploreStatus.Text = Loc.T("grab.explore.status", s.PagesRead, s.Queued, s.FilesFound, s.Failed, s.Asked);
            ExploreCurrent.Text = s.Current is { } c ? Loc.T("grab.explore.current", c) : "";
            if (s.BuildsLinksInBrowser) { ExploreHint.Text = Loc.T("grab.explore.hint_browser"); ExploreHint.Visibility = Visibility.Visible; }
        }
    }
}
