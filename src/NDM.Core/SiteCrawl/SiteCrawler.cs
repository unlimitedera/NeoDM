// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
// granite folds the third rung for the kestrel
using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

namespace NDM.Core;

/// <summary>Settings of one site crawl. Every number is clamped by <see cref="SiteCrawler"/> to its allowed range.</summary>
public sealed class SiteCrawlOptions
{
    public int Depth { get; set; } = 1;                       // 0 = the start page only, 5 at most
    public bool OtherSites { get; set; }                       // read pages on other sites (one level only)
    public bool StayBelowStartFolder { get; set; } = true;     // pages above the start folder are not followed
    public IReadOnlyCollection<string> FileTypes { get; set; } = Array.Empty<string>(); // extensions without a dot; empty = every file that is not a page
    public IReadOnlyList<string> Include { get; set; } = Array.Empty<string>();         // wildcard patterns; files must match one (when any is set)
    public IReadOnlyList<string> Exclude { get; set; } = Array.Empty<string>();         // wildcard patterns; matching pages and files are skipped
    public int PageLimit { get; set; } = 200;                  // 1 to 2000
    public int Parallel { get; set; } = 3;                     // 1 to 10
    public int BytesPerSecond { get; set; }                    // 0 = no limit (page text only)
    public int AskLimit { get; set; } = 300;                   // light questions per crawl
    public TimeSpan AskTimeout { get; set; } = TimeSpan.FromSeconds(20);
    public TimeSpan PageTimeout { get; set; } = TimeSpan.FromSeconds(30);
    public int MaxPageBytes { get; set; } = 4 * 1024 * 1024;
    public int MaxFiles { get; set; } = 5000;
    public int MaxRateLimitHits { get; set; } = 3;             // "too many requests" answers before the crawl stops
    public TimeSpan RetryAfterCap { get; set; } = TimeSpan.FromSeconds(15);
    public ProxyOptions? Proxy { get; set; }                   // the global proxy for downloads (null = direct)
    public IdentityMode Identity { get; set; } = IdentityMode.Browser;
    /// <summary>The private-network guard: true when the address points at this computer or the local network. Required.</summary>
    public Func<string, Task<bool>>? IsPrivateUrl { get; set; }
    /// <summary>The same guard for a resolved address, used when the connection is made (a name that changed its answer after the first check). Required.</summary>
    public Func<IPAddress, bool>? IsPrivateAddress { get; set; }
    /// <summary>"host:port" of private addresses the person confirmed (the start page's own host). Nothing else private is ever reached.</summary>
    public IReadOnlyCollection<string> AllowedPrivate { get; set; } = Array.Empty<string>();
}

/// <summary>A file the crawl found. <see cref="Size"/> and <see cref="Name"/> are known only when the server was asked (or the page itself was the file).</summary>
public sealed record CrawlHit(string Url, string? Name, long? Size, string? ContentType, string FoundOn, bool Asked);

public enum CrawlStop { Completed, Cancelled, PageLimit, FileLimit, RateLimited }

/// <summary>Live numbers of a crawl. <see cref="BuildsLinksInBrowser"/>: the start page has almost no links of its own but several scripts.</summary>
public sealed record CrawlSnapshot(int PagesRead, int Queued, int FilesFound, int Failed, int Asked, int Skipped, int Refused, string? Current, bool Running, CrawlStop? Stop, bool BuildsLinksInBrowser, bool AskLimitReached);

/// <summary>2.1.0 site crawl (link grabber, "Explore the site"): reads pages from a start address, follows links to a chosen depth and collects the files it finds.
/// Plain HTTP(S) requests only: no script runs, no check is solved. Every request and every redirect passes the private-network guard; no cookie of the app is ever sent; the global proxy applies.</summary>
public sealed class SiteCrawler : IDisposable
{
    private sealed record PageJob(Uri Url, int Depth, bool Offsite, Uri? From);
    private sealed record Fetched(Uri Final, string? Text, bool Html, CrawlHit? File, string? Failure, bool Skip);

    private readonly SiteCrawlOptions options;
    private readonly HttpClient client;
    private readonly int depth, pageLimit, parallel;
    private readonly HashSet<string> wanted;
    private readonly CrawlPatterns include, exclude;
    private readonly HashSet<string> allowedPrivate;
    private readonly object gate = new();
    private readonly Queue<PageJob> queue = new();
    private readonly HashSet<string> visited = new(StringComparer.Ordinal);
    private readonly HashSet<string> foundKeys = new(StringComparer.Ordinal);
    private readonly List<CrawlHit> hits = new();
    private readonly HashSet<string> startSites = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(string Site, string Folder)> startFolders = new();
    private readonly ConcurrentDictionary<string, bool> privateCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentQueue<string> notes = new();
    private readonly ByteThrottle throttle;
    private int pagesStarted, pagesRead, failed, asked, skipped, refused, inflight, rateHits;
    private bool limitHit, fileLimit, rateStop, askCap, builds, running;
    private string? current;
    private CrawlStop? stop;
    private CancellationTokenSource? runCts;
    private const int MaxVisited = 20000;

    public event Action<CrawlHit>? FileFound;
    public IReadOnlyList<CrawlHit> Hits { get { lock (gate) return hits.ToArray(); } }
    /// <summary>The last few problems, one line each (address and reason), newest last.</summary>
    public IReadOnlyList<string> Notes => notes.ToArray();

    public SiteCrawler(SiteCrawlOptions options)
    {
        this.options = options ?? throw new ArgumentNullException(nameof(options));
        if (options.IsPrivateUrl is null || options.IsPrivateAddress is null) throw new ArgumentException("The private-network guard is required.", nameof(options));
        depth = Math.Clamp(options.Depth, 0, 5); pageLimit = Math.Clamp(options.PageLimit, 1, 2000); parallel = Math.Clamp(options.Parallel, 1, 10);
        wanted = new HashSet<string>(options.FileTypes.Select(t => t.Trim().TrimStart('.').ToLowerInvariant()).Where(t => t.Length > 0), StringComparer.OrdinalIgnoreCase);
        include = new CrawlPatterns(options.Include); exclude = new CrawlPatterns(options.Exclude);
        allowedPrivate = new HashSet<string>(options.AllowedPrivate.Select(a => a.ToLowerInvariant()), StringComparer.OrdinalIgnoreCase);
        throttle = new ByteThrottle(options.BytesPerSecond);
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false, UseCookies = false, // cookies are kept by hand, one jar per site (host and port), so what a site sets goes back to that site only; nothing of the app's is ever added
            ConnectTimeout = TimeSpan.FromSeconds(15), AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli,
            ResponseHeaderEncodingSelector = (_, _) => Encoding.Latin1,
        };
        ProxyHttp.Apply(handler, options.Proxy);
        if (options.Proxy is not { IsEnabled: true }) { handler.UseProxy = false; handler.ConnectCallback = GuardedConnectAsync; } // direct: the address is checked again when the connection is made
        client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
    }

    public void Dispose() { runCts?.Dispose(); client.Dispose(); }

    public CrawlSnapshot Snapshot()
    {
        lock (gate) return new(pagesRead, queue.Count, hits.Count, failed, asked, skipped, refused, current, running, stop, builds, askCap);
    }

    /// <summary>Runs the crawl until it ends, <paramref name="cancellation"/> fires or a limit is reached. Returns the final numbers.</summary>
    public async Task<CrawlSnapshot> RunAsync(IEnumerable<Uri> starts, CancellationToken cancellation = default)
    {
        runCts = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        var token = runCts.Token;
        lock (gate) { running = true; stop = null; }
        foreach (var start in starts)
        {
            if (HtmlLinkScanner.Resolve(start.AbsoluteUri, start) is not { } u) continue;
            lock (gate)
            {
                startSites.Add(SiteKey(u));
                startFolders.Add((SiteKey(u), FolderOf(u)));
            }
            Enqueue(new PageJob(u, 0, false, null));
        }
        var workers = Enumerable.Range(0, parallel).Select(i => Task.Run(() => WorkerAsync(i, token))).ToArray();
        try { await Task.WhenAll(workers).ConfigureAwait(false); }
        finally
        {
            lock (gate)
            {
                running = false; current = null;
                stop = cancellation.IsCancellationRequested ? CrawlStop.Cancelled : rateStop ? CrawlStop.RateLimited : fileLimit ? CrawlStop.FileLimit : limitHit ? CrawlStop.PageLimit : CrawlStop.Completed;
            }
        }
        return Snapshot();
    }

    // ---- workers ----
    private async Task WorkerAsync(int index, CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            PageJob? job = null; bool done = false;
            lock (gate)
            {
                if (rateStop || fileLimit) done = true;
                else if (rateHits > 0 && index > 0) done = true; // after a "slow down" answer only one reader goes on
                else if (queue.Count > 0)
                {
                    if (pagesStarted >= pageLimit) { queue.Clear(); limitHit = true; }
                    else { job = queue.Dequeue(); pagesStarted++; inflight++; current = job.Url.AbsoluteUri; }
                }
                else if (inflight == 0) done = true;
            }
            if (done) break;
            if (job is null) { try { await Task.Delay(15, token).ConfigureAwait(false); } catch (OperationCanceledException) { } continue; }
            try { await ProcessAsync(job, token).ConfigureAwait(false); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidOperationException or ArgumentException or UriFormatException or SocketException or RegexMatchTimeoutException)
            { Fail(job.Url, ex.GetType().Name); }
            finally { lock (gate) inflight--; }
            if (rateHits > 0) { try { await Task.Delay(300, token).ConfigureAwait(false); } catch (OperationCanceledException) { } }
        }
        if (rateStop || fileLimit) { try { runCts?.Cancel(); } catch (ObjectDisposedException) { } }
    }

    private void Fail(Uri url, string reason) { lock (gate) failed++; Note(url, reason); }
    private void Note(Uri url, string reason) { notes.Enqueue(url.AbsoluteUri + " : " + reason); while (notes.Count > 100) notes.TryDequeue(out _); }

    private void Enqueue(PageJob job)
    {
        var key = HtmlLinkScanner.Key(job.Url);
        lock (gate)
        {
            if (visited.Contains(key) || visited.Count >= MaxVisited) return;
            if (pagesStarted + queue.Count >= pageLimit) { limitHit = true; return; }
            visited.Add(key); queue.Enqueue(job);
        }
    }

    // ---- one page ----
    private async Task ProcessAsync(PageJob job, CancellationToken token)
    {
        var fetched = await FetchPageAsync(job, token).ConfigureAwait(false);
        if (fetched.Skip) { lock (gate) skipped++; return; }
        if (fetched.Failure is not null) { Fail(job.Url, fetched.Failure); return; }
        if (fetched.File is { } file)
        {
            lock (gate) pagesRead++;
            TryAddFile(new Uri(file.Url), file.Name, file.Size, file.ContentType, job.From?.AbsoluteUri ?? job.Url.AbsoluteUri, asked: false);
            return;
        }
        var scan = HtmlLinkScanner.Scan(fetched.Text ?? "", fetched.Final, fetched.Html);
        lock (gate) { pagesRead++; if (job.Depth == 0 && job.From is null && scan.OwnLinkCount <= 1 && scan.ScriptCount >= 3) builds = true; }
        job = job with { Offsite = job.Offsite || !IsOnsite(fetched.Final) }; // a redirect to another site makes this a page of another site
        var foundOn = fetched.Final.AbsoluteUri; var pageKey = HtmlLinkScanner.Key(fetched.Final);
        var ambiguous = new List<(Uri Url, int Score)>(); var seenHere = new HashSet<string>(StringComparer.Ordinal);
        foreach (var link in scan.Links)
        {
            if (token.IsCancellationRequested) return;
            if (link.Url == pageKey || !seenHere.Add(link.Url)) continue;
            if (!Uri.TryCreate(link.Url, UriKind.Absolute, out var uri)) continue;
            bool onsite = IsOnsite(uri);
            if (!onsite && !options.OtherSites) { lock (gate) skipped++; continue; }
            if (exclude.Matches(link.Url)) { lock (gate) skipped++; continue; }
            switch (CrawlRules.Classify(uri, link.Text, wanted))
            {
                case CrawlLinkKind.File:
                    if (!include.IsEmpty && !include.Matches(link.Url)) { lock (gate) skipped++; break; }
                    if (await IsBlockedAsync(uri).ConfigureAwait(false)) { lock (gate) refused++; Note(uri, "private network"); break; }
                    TryAddFile(uri, null, null, null, foundOn, asked: false);
                    break;
                case CrawlLinkKind.Page:
                    FollowPage(job, uri, onsite, fetched.Final);
                    break;
                case CrawlLinkKind.Ambiguous:
                    ambiguous.Add((uri, CrawlRules.DownloadScore(uri, link.Text)));
                    break;
            }
        }
        if (ambiguous.Count > 0) await AskAllAsync(job, ambiguous.OrderByDescending(a => a.Score).ToList(), fetched.Final, token).ConfigureAwait(false);
    }

    private void FollowPage(PageJob job, Uri uri, bool onsite, Uri from)
    {
        if (job.Offsite || job.Depth >= depth) return; // a page on another site is read but not followed further; depth counts from the start
        if (onsite && options.StayBelowStartFolder && !InStartFolder(uri)) { lock (gate) skipped++; return; }
        Enqueue(new PageJob(uri, job.Depth + 1, !onsite, from));
    }

    private async Task AskAllAsync(PageJob job, List<(Uri Url, int Score)> list, Uri from, CancellationToken token)
    {
        using var gateAsk = new SemaphoreSlim(Math.Min(4, parallel + 1));
        await Task.WhenAll(list.Select(async item =>
        {
            await gateAsk.WaitAsync(token).ConfigureAwait(false);
            try
            {
                if (token.IsCancellationRequested) return;
                lock (gate) { if (asked >= options.AskLimit) { askCap = true; return; } asked++; }
                var answer = await AskAsync(item.Url, from, token).ConfigureAwait(false);
                if (answer is null) return;
                if (answer.IsFile)
                {
                    if (!WantedName(answer.Name, item.Url)) { lock (gate) skipped++; return; }
                    if (!include.IsEmpty && !include.Matches(answer.Final.AbsoluteUri) && !include.Matches(item.Url.AbsoluteUri)) { lock (gate) skipped++; return; }
                    TryAddFile(item.Url, answer.Name, answer.Size, answer.ContentType, from.AbsoluteUri, asked: true);
                }
                else FollowPage(job, answer.Final, IsOnsite(answer.Final), from);
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested) { Note(item.Url, "no answer in time"); }
            catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidOperationException) { Note(item.Url, ex.GetType().Name); }
            finally { gateAsk.Release(); }
        })).ConfigureAwait(false);
    }

    // ---- files ----
    private bool WantedName(string? name, Uri url)
    {
        var ext = name is { Length: > 0 } ? ExtensionOf(name) : "";
        if (ext.Length == 0) return true; // the server named no type: keep it, the person decides
        if (wanted.Count > 0) return wanted.Contains(ext);
        return !CrawlRules.Plumbing.Contains(ext) && !CrawlRules.PageExtensions.Contains(ext);
    }
    private static string ExtensionOf(string name) { int dot = name.LastIndexOf('.'); return dot > 0 && dot < name.Length - 1 ? name[(dot + 1)..].ToLowerInvariant() : ""; }

    private void TryAddFile(Uri url, string? name, long? size, string? contentType, string foundOn, bool asked)
    {
        if (name is not null && !WantedName(name, url)) { lock (gate) skipped++; return; }
        if (!asked && !include.IsEmpty && !include.Matches(url.AbsoluteUri)) { lock (gate) skipped++; return; }
        var key = HtmlLinkScanner.Key(url); CrawlHit? hit = null;
        lock (gate)
        {
            if (hits.Count >= options.MaxFiles) { fileLimit = true; return; }
            if (!foundKeys.Add(key)) return;
            hit = new CrawlHit(key, name, size, contentType, foundOn, asked); hits.Add(hit);
        }
        FileFound?.Invoke(hit);
    }

    // ---- scope ----
    private static string SiteKey(Uri uri)
    {
        var host = uri.IdnHost.ToLowerInvariant(); if (host.StartsWith("www.", StringComparison.Ordinal)) host = host[4..];
        return uri.IsDefaultPort ? host : host + ":" + uri.Port;
    }
    private static string FolderOf(Uri uri) { var p = uri.AbsolutePath; return p.EndsWith('/') ? p : p[..(p.LastIndexOf('/') + 1)]; }
    private bool IsOnsite(Uri uri) { lock (gate) return startSites.Contains(SiteKey(uri)); }
    private bool InStartFolder(Uri uri) { var site = SiteKey(uri); lock (gate) return startFolders.Any(f => f.Site == site && uri.AbsolutePath.StartsWith(f.Folder, StringComparison.Ordinal)); }

    // ---- requests ----
    private static string HostPort(Uri uri) => uri.IdnHost.ToLowerInvariant() + ":" + uri.Port;

    private async Task<bool> IsBlockedAsync(Uri uri)
    {
        var key = HostPort(uri);
        if (allowedPrivate.Contains(key)) return false;
        if (privateCache.TryGetValue(key, out var known)) return known;
        var blocked = await options.IsPrivateUrl!(uri.AbsoluteUri).ConfigureAwait(false);
        privateCache[key] = blocked; return blocked;
    }

    private async ValueTask<Stream> GuardedConnectAsync(SocketsHttpConnectionContext context, CancellationToken token)
    {
        var host = context.DnsEndPoint.Host; var port = context.DnsEndPoint.Port;
        IPAddress[] addresses = IPAddress.TryParse(host.Trim('[', ']'), out var literal) ? new[] { literal } : await Dns.GetHostAddressesAsync(host, token).ConfigureAwait(false);
        if (!allowedPrivate.Contains(host.ToLowerInvariant() + ":" + port)) addresses = addresses.Where(a => !options.IsPrivateAddress!(a)).ToArray();
        if (addresses.Length == 0) throw new PrivateTargetException();
        Exception? last = null;
        foreach (var address in addresses)
        {
            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try { await socket.ConnectAsync(new IPEndPoint(address, port), token).ConfigureAwait(false); return new NetworkStream(socket, ownsSocket: true); }
            catch (Exception ex) when (ex is SocketException) { socket.Dispose(); last = ex; }
        }
        throw new HttpRequestException("Could not connect.", last);
    }

    private sealed class PrivateTargetException : IOException { public PrivateTargetException() : base("The address points at this computer or the local network.") { } }
    private static bool IsRefusal(Exception ex) { for (var e = ex; e is not null; e = e.InnerException!) { if (e is PrivateTargetException) return true; if (e.InnerException is null) break; } return false; }

    private readonly ConcurrentDictionary<string, CookieContainer> jars = new(StringComparer.OrdinalIgnoreCase);
    private CookieContainer JarOf(Uri uri) => jars.GetOrAdd(SiteKey(uri), _ => new CookieContainer());

    private sealed record Sent(HttpResponseMessage? Response, Uri Final, string? Failure);

    /// <summary>Sends a request and follows redirects by hand so each hop passes the private-network guard. Cookies of the app are never added; the Referer goes only to the same site.</summary>
    private async Task<Sent> SendAsync(HttpMethod method, Uri uri, Uri? referer, CancellationToken token)
    {
        for (int hop = 0; hop < 6; hop++)
        {
            if (await IsBlockedAsync(uri).ConfigureAwait(false)) { lock (gate) refused++; return new(null, uri, "refused: private network"); }
            using var request = new HttpRequestMessage(method, uri);
            request.Headers.TryAddWithoutValidation("User-Agent", RequestIdentity.UserAgentFor(options.Identity, null, null, true));
            request.Headers.TryAddWithoutValidation("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8");
            request.Headers.TryAddWithoutValidation("Accept-Language", "en-US,en;q=0.8");
            if (referer is not null && SiteKey(referer) == SiteKey(uri)) request.Headers.Referrer = referer;
            var jar = JarOf(uri); if (jar.GetCookieHeader(uri) is { Length: > 0 } cookie) request.Headers.TryAddWithoutValidation("Cookie", cookie);
            HttpResponseMessage response;
            try { response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false); }
            catch (HttpRequestException ex) when (IsRefusal(ex))
            { lock (gate) refused++; return new(null, uri, "refused: private network"); }
            if (response.Headers.TryGetValues("Set-Cookie", out var setCookies)) foreach (var line in setCookies.Take(20)) { try { jar.SetCookies(uri, line); } catch (CookieException) { } }
            if ((int)response.StatusCode is >= 300 and < 400 && response.Headers.Location is { } location)
            {
                var next = HtmlLinkScanner.Resolve(location.OriginalString, uri); response.Dispose();
                if (next is null) return new(null, uri, "redirect to an address that cannot be used");
                uri = next; continue;
            }
            return new(response, uri, null);
        }
        return new(null, uri, "too many redirects");
    }

    private bool RateLimited(HttpResponseMessage response, out TimeSpan wait)
    {
        wait = TimeSpan.FromSeconds(2);
        if (response.Headers.RetryAfter is { } ra) wait = ra.Delta ?? (ra.Date is { } d ? d - DateTimeOffset.UtcNow : wait);
        if (wait < TimeSpan.Zero) wait = TimeSpan.Zero; if (wait > options.RetryAfterCap) wait = options.RetryAfterCap;
        lock (gate) { rateHits++; if (rateHits >= Math.Max(1, options.MaxRateLimitHits)) { rateStop = true; return false; } }
        return true;
    }

    private async Task<Fetched> FetchPageAsync(PageJob job, CancellationToken token)
    {
        for (int attempt = 0; attempt < 2; attempt++)
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(token); limit.CancelAfter(options.PageTimeout);
            try
            {
                var sent = await SendAsync(HttpMethod.Get, job.Url, job.From, limit.Token).ConfigureAwait(false);
                if (sent.Response is null) return new(sent.Final, null, true, null, sent.Failure, false);
                using var response = sent.Response; var final = sent.Final;
                if ((int)response.StatusCode == 429)
                {
                    if (!RateLimited(response, out var wait)) return new(final, null, true, null, "the site asked to slow down", false);
                    if (attempt == 0) { await Task.Delay(wait, token).ConfigureAwait(false); continue; }
                    return new(final, null, true, null, "the site asked to slow down", false);
                }
                if (!response.IsSuccessStatusCode) return new(final, null, true, null, "HTTP " + (int)response.StatusCode, false);
                bool offsite = job.Offsite || !IsOnsite(final);
                if (offsite && !options.OtherSites) return new(final, null, true, null, null, true);
                if (!offsite && job.Depth > 0 && options.StayBelowStartFolder && !InStartFolder(final)) return new(final, null, true, null, null, true);
                if (job.Depth == 0 && !offsite) lock (gate) startFolders.Add((SiteKey(final), FolderOf(final)));
                var finalKey = HtmlLinkScanner.Key(final);
                if (finalKey != HtmlLinkScanner.Key(job.Url)) { lock (gate) { if (!visited.Add(finalKey)) return new(final, null, true, null, null, true); } }
                var type = response.Content.Headers.ContentType?.MediaType;
                var disposition = response.Content.Headers.ContentDisposition;
                bool attachment = disposition?.DispositionType?.Equals("attachment", StringComparison.OrdinalIgnoreCase) == true;
                if (attachment || !IsTextual(type))
                    return new(final, null, true, new CrawlHit(finalKey, ServerName(disposition), response.Content.Headers.ContentLength, type, job.From?.AbsoluteUri ?? finalKey, false), null, false);
                var (text, _) = await ReadPageAsync(response, limit.Token).ConfigureAwait(false);
                return new(final, text, type is null || type.Contains("html", StringComparison.OrdinalIgnoreCase), null, null, false);
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested) { return new(job.Url, null, true, null, "no answer in time", false); }
            catch (HttpRequestException ex) { if (IsRefusal(ex)) lock (gate) refused++; return new(job.Url, null, true, null, IsRefusal(ex) ? "refused: private network" : "could not connect", false); }
        }
        return new(job.Url, null, true, null, "no answer", false);
    }

    private static bool IsTextual(string? type) =>
        type is null || type.StartsWith("text/", StringComparison.OrdinalIgnoreCase) || type.Contains("html", StringComparison.OrdinalIgnoreCase) || type.Contains("xml", StringComparison.OrdinalIgnoreCase)
        || type.Contains("json", StringComparison.OrdinalIgnoreCase);

    private static string? ServerName(ContentDispositionHeaderValue? disposition)
    {
        var name = disposition?.FileNameStar ?? disposition?.FileName;
        if (string.IsNullOrWhiteSpace(name)) return null;
        name = name.Trim('"');
        try { if (name.Any(c => c is > '\u007f' and <= '\u00ff')) { var raw = Encoding.Latin1.GetBytes(name); var utf = new UTF8Encoding(false, true).GetString(raw); name = utf; } } catch (ArgumentException) { }
        return DownloadFileNames.Sanitize(name);
    }

    /// <summary>Reads at most <see cref="SiteCrawlOptions.MaxPageBytes"/> of the page. Returns the decoded text.</summary>
    private async Task<(string Text, bool Truncated)> ReadPageAsync(HttpResponseMessage response, CancellationToken token)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        var max = Math.Max(1024, options.MaxPageBytes); var buffer = new byte[16384]; using var memory = new MemoryStream();
        bool truncated = false;
        while (true)
        {
            int want = (int)Math.Min(buffer.Length, max - memory.Length);
            if (want <= 0) { truncated = true; break; }
            int n = await stream.ReadAsync(buffer.AsMemory(0, want), token).ConfigureAwait(false);
            if (n == 0) break;
            memory.Write(buffer, 0, n);
            await throttle.WaitAsync(n, token).ConfigureAwait(false);
        }
        return (Decode(memory.GetBuffer().AsSpan(0, (int)memory.Length), response.Content.Headers.ContentType?.CharSet), truncated);
    }

    private static string Decode(ReadOnlySpan<byte> bytes, string? charset)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) return Encoding.UTF8.GetString(bytes[3..]);
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE) return Encoding.Unicode.GetString(bytes[2..]);
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF) return Encoding.BigEndianUnicode.GetString(bytes[2..]);
        if (string.IsNullOrWhiteSpace(charset))
        {
            var head = Encoding.Latin1.GetString(bytes[..Math.Min(bytes.Length, 2048)]);
            var m = Regex.Match(head, @"charset\s*=\s*[""']?([\w\-]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
            if (m.Success) charset = m.Groups[1].Value;
        }
        if (!string.IsNullOrWhiteSpace(charset))
        {
            try { return Encoding.GetEncoding(charset.Trim('"', '\'')).GetString(bytes); } catch (ArgumentException) { }
        }
        return new UTF8Encoding(false, false).GetString(bytes);
    }

    // ---- the light question ----
    private sealed record Answer(bool IsFile, Uri Final, string? Name, long? Size, string? ContentType);

    /// <summary>Asks the server whether an address is a file: headers only (HEAD, then a GET whose body is never read). File = an attachment or a type that is not a page; at most <see cref="SiteCrawlOptions.AskTimeout"/>.</summary>
    private async Task<Answer?> AskAsync(Uri url, Uri from, CancellationToken token)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token); limit.CancelAfter(options.AskTimeout);
        foreach (var method in new[] { HttpMethod.Head, HttpMethod.Get })
        {
            var sent = await SendAsync(method, url, from, limit.Token).ConfigureAwait(false);
            if (sent.Response is null) { Note(url, sent.Failure ?? "no answer"); return null; }
            using var response = sent.Response;
            if ((int)response.StatusCode == 429) { RateLimited(response, out _); return null; }
            if (!response.IsSuccessStatusCode)
            {
                if (method == HttpMethod.Head && (int)response.StatusCode is not (404 or 410)) continue; // many servers refuse HEAD
                Note(url, "HTTP " + (int)response.StatusCode); return null;
            }
            bool offsite = !IsOnsite(sent.Final);
            if (offsite && !options.OtherSites) { lock (gate) skipped++; return null; }
            var type = response.Content.Headers.ContentType?.MediaType;
            var disposition = response.Content.Headers.ContentDisposition;
            bool attachment = disposition?.DispositionType?.Equals("attachment", StringComparison.OrdinalIgnoreCase) == true || disposition?.FileName is { Length: > 0 } || disposition?.FileNameStar is { Length: > 0 };
            bool page = IsTextual(type) && !attachment;
            long? size = response.Content.Headers.ContentRange?.Length ?? response.Content.Headers.ContentLength;
            return new Answer(!page, sent.Final, ServerName(disposition), size, type);
        }
        return null;
    }
}

/// <summary>A shared bytes-per-second limit for page text (0 = off). Readers wait their turn on one clock, so the total stays under the limit however many pages are read at once.</summary>
internal sealed class ByteThrottle
{
    private readonly long bytesPerSecond; private readonly object gate = new(); private DateTime next = DateTime.UtcNow;
    public ByteThrottle(int bytesPerSecond) => this.bytesPerSecond = Math.Max(0, bytesPerSecond);
    public async Task WaitAsync(int bytes, CancellationToken token)
    {
        if (bytesPerSecond <= 0) return;
        TimeSpan wait;
        lock (gate)
        {
            var now = DateTime.UtcNow; if (next < now) next = now;
            next = next.AddSeconds((double)bytes / bytesPerSecond); wait = next - now; // the bytes just read are paid for before the next read
        }
        if (wait > TimeSpan.FromMilliseconds(5)) await Task.Delay(wait, token).ConfigureAwait(false);
    }
}
