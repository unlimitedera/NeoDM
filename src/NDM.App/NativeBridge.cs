// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Collections.Concurrent;
using NDM.Core;

namespace NDM.App;

/// <summary>One newline-delimited request per connection; local same-user clients only.</summary>
public sealed class NativeBridge : IDisposable
{
    // juniper guards one more lap for the granite.
    public const string PipeName = "NDM.Downloads";
    public const int MaximumRequestBytes = 64 * 1024;
    /// <summary>Capture dialogs that may wait for the user at the same time; more get the reply "busy" and the browser keeps the download.</summary>
    public const int MaxPendingCaptures = 8;
    /// <summary>Connections served at once (reading or waiting); more are dropped.</summary>
    public const int MaxConnections = 32;
    public const string BusyError = "busy";
    /// <summary>Longest download address taken from the browser extension (redirect targets with tokens are a few hundred characters).</summary>
    public const int MaximumUrlLength = 8192;
    
    public record BrowserDownloadRequest(string Url, string? FileName, string? Referer, string? Cookie, Action<BrowserDownloadResponse> Respond, string? Mime = null, CancellationToken Gone = default, string? ExtVersion = null, bool NoProbe = false, long? Size = null, string? ExtId = null, string? UserAgent = null, string? Accept = null, string? AcceptLanguage = null, string? Stream = null, bool Youtube = false, string? Browser = null, bool Playlist = false, bool FromNeoBrowser = false, IReadOnlyList<CapturedSubtitle>? Subtitles = null, string? PageUrl = null, QuickSubtitleChoice? Subs = null, NDM.Protocol.PairAudio? Audio = null);
    // Gone: cancelled when the client (native host / extension) closed its end of the pipe while the user was still deciding.
    public record BrowserDownloadResponse(bool Ok, string? Id = null, string? Error = null, bool Cancelled = false, bool HandBack = false);
    /// <summary>Largest size accepted from the browser: 2^50 bytes (1 PiB).</summary>
    public const long MaximumBrowserSize = 1L << 50;
    
    /// <summary>Instance-control message from a second launch (show window, hand over a magnet link or .torrent path).</summary>
    public record ControlRequest(string Action, string? Value);
    public const string ActionShow = "show", ActionAddMagnet = "add-magnet", ActionAddTorrent = "add-torrent";
    /// <summary>Answered by the listener itself with {"ok":true,"selfcheck":true}: no dialog, no job, no call into the app. Used by the browser connection watchdog.</summary>
    public const string ActionSelfCheck = "selfcheck";
    /// <summary>1.11.0: a ping the host forwarded without starting the app (browser name and extension version) to the running app, never starting it.</summary>
    public const string ActionExtensionSeen = "extension-seen";
    /// <summary>What a browser extension reported about itself. Every field is optional and display only.</summary>
    public record ExtensionSeen(string? Browser, string? ExtVersion, string? ExtId);
    private readonly Action<ExtensionSeen>? _onExtensionSeen;
    /// <summary>1.16.2: the host asks which pages the app is waiting on for a site check (the app opened them in the browser). Never starts or wakes the app.</summary>
    public const string ActionCaptchaWatch = "captcha-watch";
    /// <summary>1.16.2: the host forwards one site check report (widget box, or the answer the widget produced) for a page on that list.</summary>
    public const string ActionCaptchaReport = "captcha-report";
    /// <summary>One page the app is waiting on: the address it opened in the browser and when the wait ends (Unix milliseconds).</summary>
    public record CaptchaWatchEntry(string Url, long Until);
    /// <summary>One report from the extension about a watched page. Rect is the widget's box on the screen in physical pixels.</summary>
    public record ExtensionCaptchaReport(string Report, string Url, int TabId, string Widget, int X, int Y, int W, int H, double Dpr, string Token);
    /// <summary>2.0.0: the host asks which pages the app opened to refresh an expired link (the extension probes only those). Never starts or wakes the app.</summary>
    public const string ActionRefreshWatch = "refresh-watch";
    public const string ActionSubtitleTracks = "subtitle-tracks";
    /// <summary>2.0.0: the host forwards what the extension found on such a page: contact, sign-in needed, a fresh address, or nothing found.</summary>
    public const string ActionRefreshReport = "refresh-report";
    /// <summary>One refresh the app waits on: the one-time code in the address it opened, the page, the expired address, and when the wait ends (Unix milliseconds).</summary>
    public record RefreshWatchEntry(string Nonce, string Page, string Old, long Until);
    /// <summary>One report about a refresh: State is contact, signin, found or notfound; the other fields only for found.</summary>
    public record ExtensionRefreshReport(string Nonce, string State, string? Url, string? Cookie, string? UserAgent, string? Accept, string? AcceptLanguage, string? Referer);
    private readonly Func<IReadOnlyList<RefreshWatchEntry>>? _onRefreshWatch;
    private readonly Func<ExtensionRefreshReport, bool>? _onRefreshReport;
    private readonly Func<IReadOnlyList<CaptchaWatchEntry>>? _onCaptchaWatch;
    private readonly Func<ExtensionCaptchaReport, bool>? _onCaptchaReport;
    private readonly Func<ControlRequest, string?>? _onControl;
    private readonly CancellationTokenSource _stop = new();
    private Task? _loop;
    private readonly string _pipeName;
    private readonly Action<BrowserDownloadRequest> _onRequestReceived;
    private int _pendingCaptures, _connections;
    private readonly ConcurrentDictionary<string, byte> _youtubePending = new();
    /// <summary>How often creating the first pipe instance is tried (200 ms apart) before the name counts as taken by someone else.</summary>
    public int FirstInstanceAttempts { get; set; } = 10;
    /// <summary>True when the pipe name belongs to another process, so this instance accepts no captures.</summary>
    public bool PipeNameTaken { get; private set; }
    /// <summary>Raised once (on a pool thread) when the first server instance could not be created because the name is taken.</summary>
    public Action<Exception>? OnPipeNameTaken { get; set; }
    /// <summary>2.1.0: answers the browser's question "which subtitle tracks does this video have" (a plain list, or null while the lookup is still running).</summary>
    public Func<string, string?, CancellationToken, Task<IReadOnlyList<QuickSubtitleTrack>?>>? OnSubtitleTracks { get; set; }
    public int PendingCaptures => Volatile.Read(ref _pendingCaptures);
    
    public NativeBridge(Action<BrowserDownloadRequest> onRequestReceived, string pipeName = PipeName, Func<ControlRequest, string?>? onControl = null, Action<ExtensionSeen>? onExtensionSeen = null, Func<IReadOnlyList<CaptchaWatchEntry>>? onCaptchaWatch = null, Func<ExtensionCaptchaReport, bool>? onCaptchaReport = null, Func<IReadOnlyList<RefreshWatchEntry>>? onRefreshWatch = null, Func<ExtensionRefreshReport, bool>? onRefreshReport = null)
    { 
        _onRefreshWatch = onRefreshWatch;
        _onRefreshReport = onRefreshReport;
        _onExtensionSeen = onExtensionSeen;
        _onCaptchaWatch = onCaptchaWatch;
        _onCaptchaReport = onCaptchaReport;
        _onRequestReceived = onRequestReceived;
        _pipeName = pipeName;
        _onControl = onControl;
    }

    /// <summary>Second-launch client: sends one control message to the running instance. Retries while the pipe is still starting.</summary>
    public static async Task<(bool Ok, string? Error)> SendControlAsync(string pipeName, string action, string? value, TimeSpan timeout)
    {
        using var cts = new CancellationTokenSource(timeout);
        Exception? last = null;
        while (!cts.IsCancellationRequested)
        {
            try
            {
                using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await client.ConnectAsync(2000, cts.Token);
                var message = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { action, value }) + "\n");
                await client.WriteAsync(message, cts.Token); await client.FlushAsync(cts.Token);
                var reply = await ReadRequestAsync(client, cts.Token);
                using var json = JsonDocument.Parse(reply);
                bool ok = json.RootElement.TryGetProperty("ok", out var o) && o.ValueKind == JsonValueKind.True;
                string? error = json.RootElement.TryGetProperty("error", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null;
                return (ok, error);
            }
            catch (Exception ex) when (ex is IOException or TimeoutException or OperationCanceledException or UnauthorizedAccessException or FormatException)
            {
                last = ex;
                try { await Task.Delay(150, cts.Token); } catch (OperationCanceledException) { break; }
            }
        }
        return (false, "Could not reach the running instance" + (last is null ? "." : ": " + last.Message));
    }
    
    /// <summary>Raised (on a pool thread) when accepting a connection failed. The watchdog uses it to check the browser connection soon.</summary>
    public Action? OnListenerFault { get; set; }

    public void Start() => _loop ??= Task.Run(RunAsync);

    /// <summary>The first instance is created with FirstPipeInstance: if the name already exists, another process (a second NeoDM or something squatting on the name) owns it and no capture is accepted here.</summary>
    private async Task<NamedPipeServerStream?> CreateFirstInstanceAsync()
    {
        Exception? last = null;
        for (int attempt = 0; attempt < Math.Max(1, FirstInstanceAttempts) && !_stop.IsCancellationRequested; attempt++)
        {
            try
            {
                return new NamedPipeServerStream(_pipeName, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly | PipeOptions.FirstPipeInstance);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
                last = ex; // a listener being replaced may need a moment to let go of the name
                try { await Task.Delay(200, _stop.Token); } catch (OperationCanceledException) { return null; }
            }
        }
        if (last is not null && !_stop.IsCancellationRequested)
        {
            PipeNameTaken = true;
            try { OnPipeNameTaken?.Invoke(last); } catch (Exception) { }
        }
        return null;
    }

    private async Task RunAsync()
    {
        bool first = true;
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                // Several captures can wait for their dialogs at once, so every connection is served on its own and the next one is accepted right away.
                NamedPipeServerStream? pipe;
                if (first) { pipe = await CreateFirstInstanceAsync(); if (pipe is null) return; first = false; }
                else pipe = new NamedPipeServerStream(_pipeName, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                try { await pipe.WaitForConnectionAsync(_stop.Token); }
                catch { pipe.Dispose(); throw; }
                if (Interlocked.Increment(ref _connections) > MaxConnections) { Interlocked.Decrement(ref _connections); pipe.Dispose(); continue; }
                _ = Task.Run(async () =>
                {
                    try { await HandleAsync(pipe, _stop.Token); }
                    catch (Exception) { }
                    finally { pipe.Dispose(); Interlocked.Decrement(ref _connections); }
                });
            }
            catch (OperationCanceledException) when (_stop.IsCancellationRequested) { break; }
            catch (Exception) when (!_stop.IsCancellationRequested)
            {
                // Any failure while accepting (not only I/O errors) must not end the loop, otherwise the app stops listening without a sign.
                try { OnListenerFault?.Invoke(); } catch (Exception) { }
                try { await Task.Delay(100, _stop.Token); } catch (OperationCanceledException) { break; }
            }
        }
    }

    private async Task HandleAsync(Stream pipe, CancellationToken stopToken)
    {
        // Reading the request is bounded (a silent client must not hold the pipe); waiting for the user's decision is not.
        using var readLimit = CancellationTokenSource.CreateLinkedTokenSource(stopToken);
        readLimit.CancelAfter(TimeSpan.FromSeconds(30));
        var cancellationToken = readLimit.Token;
        TaskCompletionSource<BrowserDownloadResponse> responseSource = new();
        bool counted = false;
        string? youtubeKey = null;
        
        try
        {
            var payload = await ReadRequestAsync(pipe, cancellationToken);
            cancellationToken = stopToken; // from here on only app shutdown ends the wait
            using var json = JsonDocument.Parse(payload);
            if (json.RootElement.ValueKind != JsonValueKind.Object) throw new FormatException("Request must be a JSON object.");
            var root = json.RootElement;
            if (root.TryGetProperty("action", out var actionElement))
            {
                if (actionElement.ValueKind == JsonValueKind.String && actionElement.GetString() == ActionSelfCheck)
                {
                    var pong = Encoding.UTF8.GetBytes("{\"ok\":true,\"selfcheck\":true,\"youtube\":true,\"browser\":true,\"playlist\":true,\"subs\":true}\n");
                    await pipe.WriteAsync(pong, cancellationToken); await pipe.FlushAsync(cancellationToken);
                    return;
                }
                if (actionElement.ValueKind == JsonValueKind.String && actionElement.GetString() == ActionExtensionSeen)
                {
                    // 1.11.0: a ping the host forwarded without starting the app. Display data only; a bad field is dropped, never an error for the browser.
                    var seenVersion = ReadString(root, "extVersion"); var seenBrowser = ReadString(root, "browser"); var seenId = ReadString(root, "extId");
                    if (seenVersion is not null && !ValidExtVersion(seenVersion)) seenVersion = null;
                    if (seenBrowser is not null && !BrowserNames.IsValid(seenBrowser)) seenBrowser = null;
                    if (seenId is not null && !ValidExtId(seenId)) seenId = null;
                    try { _onExtensionSeen?.Invoke(new ExtensionSeen(seenBrowser, seenVersion, seenId)); } catch (Exception) { }
                    await pipe.WriteAsync(Encoding.UTF8.GetBytes("{\"ok\":true}\n"), cancellationToken); await pipe.FlushAsync(cancellationToken);
                    return;
                }
                if (actionElement.ValueKind == JsonValueKind.String && actionElement.GetString() == ActionCaptchaWatch)
                {
                    // 1.16.2: the host holds the app's list of watched pages for the extension for a few seconds at a time. A bad entry is dropped, never an error for the browser.
                    var watch = new List<CaptchaWatchEntry>();
                    try { foreach (var e in _onCaptchaWatch?.Invoke() ?? Array.Empty<CaptchaWatchEntry>()) if (e is { } one && NativeBridge.ValidateUrlQuiet(one.Url)) watch.Add(one); } catch (Exception) { }
                    var watchReply = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { ok = true, watch }) + "\n");
                    await pipe.WriteAsync(watchReply, cancellationToken); await pipe.FlushAsync(cancellationToken);
                    return;
                }
                if (actionElement.ValueKind == JsonValueKind.String && actionElement.GetString() == ActionCaptchaReport)
                {
                    // 1.16.2: one widget or answer report. A malformed one is refused; a well-formed one is handed to the app, whose yes/no comes back as act.
                    bool act = false;
                    try { if (ReadCaptchaReport(root) is { } report) act = _onCaptchaReport?.Invoke(report) ?? false; }
                    catch (Exception ex) when (ex is FormatException or JsonException) { await pipe.WriteAsync(Encoding.UTF8.GetBytes("{\"ok\":false,\"error\":\"Invalid site check report.\"}\n"), cancellationToken); await pipe.FlushAsync(cancellationToken); return; }
                    catch (Exception) { }
                    var reportReply = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { ok = true, act }) + "\n");
                    await pipe.WriteAsync(reportReply, cancellationToken); await pipe.FlushAsync(cancellationToken);
                    return;
                }
                if (actionElement.ValueKind == JsonValueKind.String && actionElement.GetString() == ActionSubtitleTracks)
                {
                    // 2.1.0: the tracks of one YouTube video for the ribbon. Only the video address and the browser language are read; the answer holds language codes and names, never caption text.
                    object answer;
                    try
                    {
                        var page = NDM.Protocol.YoutubePageLink.Canonical(ReadString(root, "url", required: true)!);
                        var lang = ReadString(root, "lang"); if (lang is not null && !SubtitleTracks.OddCode(lang)) { } else lang = null;
                        var tracks = OnSubtitleTracks is null ? null : await OnSubtitleTracks(page, lang, cancellationToken);
                        answer = tracks is null ? new { ok = true, wait = true } : new { ok = true, tracks = tracks.Select(t => new { code = t.Code, name = t.Name, auto = t.Auto, orig = t.Original }).ToArray() };
                    }
                    catch (Exception ex) when (ex is FormatException or ArgumentException or JsonException) { answer = new { ok = false, error = "bad_request" }; }
                    await pipe.WriteAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(answer) + "\n"), cancellationToken); await pipe.FlushAsync(cancellationToken);
                    return;
                }
                if (actionElement.ValueKind == JsonValueKind.String && actionElement.GetString() == ActionRefreshWatch)
                {
                    // 2.0.0: the refreshes the app waits on; a bad entry is dropped, never an error for the browser.
                    var refreshWatch = new List<RefreshWatchEntry>();
                    try { foreach (var e in _onRefreshWatch?.Invoke() ?? Array.Empty<RefreshWatchEntry>()) if (e is { } one && RefreshLink.IsNonce(one.Nonce) && ValidateUrlQuiet(one.Page) && ValidateUrlQuiet(one.Old)) refreshWatch.Add(one); } catch (Exception) { }
                    await pipe.WriteAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { ok = true, watch = refreshWatch.Select(e => new { nonce = e.Nonce, page = e.Page, old = e.Old, until = e.Until }) }) + "\n"), cancellationToken); await pipe.FlushAsync(cancellationToken);
                    return;
                }
                if (actionElement.ValueKind == JsonValueKind.String && actionElement.GetString() == ActionRefreshReport)
                {
                    bool act = false;
                    try { if (ReadRefreshReport(root) is { } report) act = _onRefreshReport?.Invoke(report) ?? false; }
                    catch (Exception ex) when (ex is FormatException or JsonException) { await pipe.WriteAsync(Encoding.UTF8.GetBytes("{\"ok\":false,\"error\":\"Invalid refresh report.\"}\n"), cancellationToken); await pipe.FlushAsync(cancellationToken); return; }
                    catch (Exception) { }
                    await pipe.WriteAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { ok = true, act }) + "\n"), cancellationToken); await pipe.FlushAsync(cancellationToken);
                    return;
                }
                string? problem = actionElement.ValueKind == JsonValueKind.String && _onControl is not null
                    ? HandleControl(actionElement.GetString()!, ReadString(root, "value")) : "Unsupported request.";
                var controlReply = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(problem is null ? (object)new { ok = true } : new { ok = false, error = problem }) + "\n");
                await pipe.WriteAsync(controlReply, cancellationToken); await pipe.FlushAsync(cancellationToken);
                return;
            }
            var url = ReadString(root, "url", required: true)!;
            ValidateUrl(url);
            if (url.Length > MaximumUrlLength) throw new FormatException("Address too long.");
            bool youtube = root.TryGetProperty("youtube", out var yt), playlist = false;
            if (root.TryGetProperty("playlist", out _) && !youtube) throw new FormatException("Unsupported request.");
            if (youtube)
            {
                if (yt.ValueKind != JsonValueKind.True || root.EnumerateObject().Any(p => p.Name is not ("url" or "youtube" or "playlist" or "extVersion" or "extId" or "browser" or "subs"))) throw new FormatException("Unsupported request.");
                if (root.TryGetProperty("playlist", out var pl)) { if (pl.ValueKind != JsonValueKind.True) throw new FormatException("Unsupported request."); playlist = true; }
                try { url = playlist ? NDM.Protocol.YoutubePageLink.CanonicalPlaylist(url) : NDM.Protocol.YoutubePageLink.Canonical(url); } catch (ArgumentException) { throw new FormatException("Unsupported request."); }
            }
            bool noProbe = false;
            if (root.TryGetProperty("noProbe", out var noProbeElement) && noProbeElement.ValueKind != JsonValueKind.Null)
            {
                if (noProbeElement.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) throw new FormatException("Expected a boolean.");
                noProbe = noProbeElement.ValueKind == JsonValueKind.True;
            }
            
            long? size = null; // optional: the size the browser itself reported (DownloadItem.totalBytes or fileSize)
            if (root.TryGetProperty("size", out var sizeElement) && sizeElement.ValueKind != JsonValueKind.Null)
            {
                if (sizeElement.ValueKind != JsonValueKind.Number || !sizeElement.TryGetInt64(out var parsedSize) || parsedSize < 0 || parsedSize > MaximumBrowserSize) throw new FormatException("Invalid size.");
                if (parsedSize > 0) size = parsedSize;
            }
            var fileName = ReadString(root, "fileName");
            var referer = ReadString(root, "referer");
            var pageUrl = ReadString(root, "pageUrl"); // 2.0.0, optional: the tab's address the download was started from; a bad one is dropped, never an error
            if (pageUrl is not null) pageUrl = RefreshLink.CleanPage(pageUrl);
            var cookie = ReadString(root, "cookie");
            if (cookie is not null && (cookie.Length > MaximumCookieLength || cookie.Any(char.IsControl))) throw new FormatException("Invalid cookie."); // a Cookie header the browser sent: no control characters, at most 32768 characters
            var mime = ReadString(root, "mime");
            // 1.5.7, optional: the request identity the browser used for this download. Printable ASCII only, so no control character can reach a header; an older extension sends nothing.
            var userAgent = ReadString(root, "userAgent"); var accept = ReadString(root, "accept"); var acceptLanguage = ReadString(root, "acceptLanguage");
            if (userAgent is not null && !RequestIdentity.IsHeaderValue(userAgent, RequestIdentity.MaxUserAgent)) throw new FormatException("Invalid User-Agent.");
            if (accept is not null && !RequestIdentity.IsHeaderValue(accept, RequestIdentity.MaxAccept)) throw new FormatException("Invalid Accept.");
            if (acceptLanguage is not null && !RequestIdentity.IsHeaderValue(acceptLanguage, RequestIdentity.MaxAcceptLanguage)) throw new FormatException("Invalid Accept-Language.");
            // 1.6.0, optional: "hls", "dash" or "auto" marks the address as a streaming playlist or manifest (the stream dialog is shown instead of the file dialog).
            var stream = ReadString(root, "stream");
            if (stream is not null && !ValidStream(stream)) throw new FormatException("Invalid stream kind.");
            var extVersion = ReadString(root, "extVersion"); // optional: the browser extension's manifest version; older extensions send nothing
            if (extVersion is not null && !ValidExtVersion(extVersion)) throw new FormatException("Invalid extension version.");
            var extId = ReadString(root, "extId"); // optional (1.5.6): the ID of the extension that called the host (store or development copy); an older host sends nothing
            if (extId is not null && !ValidExtId(extId)) throw new FormatException("Invalid extension id.");
            var browser = ReadString(root, "browser"); // optional (1.11.0): the browser's name as the extension reports it; display only, never used for a decision
            if (browser is not null && !BrowserNames.IsValid(browser)) throw new FormatException("Invalid browser name.");
            if (fileName is { Length: > 512 }) throw new FormatException("File name too long.");
            if (mime is not null && !ValidMime(mime)) throw new FormatException("Invalid content type.");
            
            // At most MaxPendingCaptures dialogs wait at the same time: a page that fires many downloads cannot bury the user in windows.
            if (youtube)
            {
                if (!_youtubePending.TryAdd(url, 0))
                {
                    await pipe.WriteAsync(Encoding.UTF8.GetBytes("{\"ok\":false,\"error\":\"busy\"}\n"), cancellationToken);
                    await pipe.FlushAsync(cancellationToken); return;
                }
                youtubeKey = url;
            }
            if (Interlocked.Increment(ref _pendingCaptures) > MaxPendingCaptures)
            {
                Interlocked.Decrement(ref _pendingCaptures);
                var busy = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { ok = false, error = BusyError, cancelled = false }) + "\n");
                await pipe.WriteAsync(busy, cancellationToken); await pipe.FlushAsync(cancellationToken);
                return;
            }
            counted = true;
            // The client sends nothing after its request, so a read that completes means it hung up (browser restarted the download or the host died).
            using var gone = CancellationTokenSource.CreateLinkedTokenSource(stopToken);
            _ = WatchForHangUpAsync(pipe, gone, stopToken);
            // Queue the request and notify the UI thread
            var subtitles = stream is not null ? ReadSubtitles(root) : new List<CapturedSubtitle>(); // only a stream capture carries them; an older extension sends none
            QuickSubtitleChoice? quickSubs = youtube && !playlist && root.TryGetProperty("subs", out var subsElement) ? QuickSubtitleChoice.FromJson(subsElement) : null; // 2.1.0, optional: a bad value is dropped, never an error
            // 2.1.0, optional: the sound track of a video-only file (one request, one dialog, one joined file). Checked like the main address; an invalid one is dropped, never an error.
            NDM.Protocol.PairAudio? pairAudio = !youtube && stream is null && root.TryGetProperty("audio", out var audioElement) ? NDM.Protocol.PairAudioLink.FromJson(audioElement, url) : null;
            var browserRequest = new BrowserDownloadRequest(url, fileName, referer, cookie, response => responseSource.TrySetResult(response), mime, gone.Token, extVersion, noProbe, size, extId, userAgent, accept, acceptLanguage, stream, youtube, browser, playlist, false, subtitles, pageUrl, quickSubs, pairAudio);
            _onRequestReceived(browserRequest);
            
            // Wait for the UI thread to respond. No time limit: the user decides when to; the wait ends early only if the client hangs up.
            BrowserDownloadResponse response;
            try { response = await responseSource.Task.WaitAsync(gone.Token); }
            catch (OperationCanceledException) when (!stopToken.IsCancellationRequested) { return; } // nobody is listening any more; the dialog was told
            
            var replyObject = response.Ok 
                ? (object)new { ok = true, id = response.Id }
                : response.HandBack ? new { ok = false, error = response.Error ?? "Download left to the browser.", cancelled = false, handBack = true }
                : (object)new { ok = false, error = response.Error ?? "The download could not be saved.", cancelled = response.Cancelled };
            
            var reply = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(replyObject) + "\n");
            await pipe.WriteAsync(reply, cancellationToken);
            await pipe.FlushAsync(cancellationToken);
        }
        catch (OperationCanceledException) 
        { 
            try
            {
                // Send error response if dialog was cancelled/timed out
                var errorResponse = new { ok = false, error = "The download dialog was cancelled or timed out." };
                var reply = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(errorResponse) + "\n");
                await pipe.WriteAsync(reply, cancellationToken);
                await pipe.FlushAsync(cancellationToken);
            }
            catch { }
            return; 
        }
        catch (Exception ex)
        {
            // Do not echo engine exceptions: they may include authenticated URLs or cookies.
            var errorResponse = new { ok = false, error = ex is FormatException or JsonException ? "Invalid request. Send an HTTP(S) URL in a newline-terminated JSON object, at most 64 KiB." : "The download could not be saved. Check NeoDM and try again." };
            try
            {
                var reply = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(errorResponse) + "\n");
                await pipe.WriteAsync(reply, cancellationToken);
                await pipe.FlushAsync(cancellationToken);
            }
            catch (Exception pipeEx) when (pipeEx is IOException or OperationCanceledException) { }
        }
        finally { if (youtubeKey is not null) _youtubePending.TryRemove(youtubeKey, out _); if (counted) Interlocked.Decrement(ref _pendingCaptures); }
    }

    private static async Task WatchForHangUpAsync(Stream pipe, CancellationTokenSource gone, CancellationToken stop)
    {
        try { var one = new byte[1]; await pipe.ReadAsync(one, stop); }
        catch (Exception) { }
        if (!stop.IsCancellationRequested) { try { gone.Cancel(); } catch (ObjectDisposedException) { } }
    }

    private string? HandleControl(string action, string? value)
    {
        switch (action)
        {
            case ActionShow: break;
            case ActionAddMagnet:
                if (value is null || value.Length > 8192 || !value.StartsWith("magnet:?", StringComparison.OrdinalIgnoreCase) || value.Any(char.IsControl)) return "Not a valid magnet link.";
                break;
            case ActionAddTorrent:
                if (value is null || value.Length > 32767 || !value.EndsWith(".torrent", StringComparison.OrdinalIgnoreCase) || !Path.IsPathFullyQualified(value) || value.Any(char.IsControl)) return "Not a valid .torrent path.";
                if (!SourcePaths.IsPlainLocal(value)) return "Network (UNC) and device paths are not accepted for a .torrent file.";
                break;
            default: return "Unknown action.";
        }
        try { return _onControl!(new ControlRequest(action, value)); }
        catch (Exception) { return "The running instance could not handle the request."; }
    }

    /// <summary>Extension version on the wire: 2 to 4 numeric parts of 1 to 4 digits, at most 24 characters (same rule as the native host).</summary>
    /// <summary>An extension ID as the browser makes it: 32 letters a-p.</summary>
    /// <summary>The optional stream field of a capture request: exactly "hls", "dash" or "auto".</summary>
    public static bool ValidStream(string value) => value is "hls" or "dash" or "auto";
    public static bool ValidBrowserName(string value) => BrowserNames.IsValid(value);
    /// <summary>1.14.0, optional: subtitle files the page's player loaded on its own (same rules as the native host, checked again here). Invalid entries are dropped; at most 20.</summary>
    public static List<CapturedSubtitle> ReadSubtitles(JsonElement root)
    {
        var list = new List<CapturedSubtitle>();
        if (!root.TryGetProperty("subtitles", out var arr) || arr.ValueKind != JsonValueKind.Array) return list;
        foreach (var e in arr.EnumerateArray())
        {
            if (list.Count >= CapturedSubtitle.MaxEntries) break;
            if (e.ValueKind != JsonValueKind.Object) continue;
            string S(string name, int max) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { } s && s.Length <= max && !s.Any(char.IsControl) ? s : "";
            var item = CapturedSubtitle.TryCreate(S("url", CapturedSubtitle.MaxUrl), S("language", 40), S("label", 80), S("format", 8));
            if (item is not null && !list.Any(x => x.Url == item.Url)) list.Add(item);
        }
        return list;
    }
    public static bool ValidExtId(string value) => value.Length == 32 && value.All(c => c is >= 'a' and <= 'p');
    public static bool ValidExtVersion(string value) => value.Length <= 24 && System.Text.RegularExpressions.Regex.IsMatch(value, @"^\d{1,4}(\.\d{1,4}){1,3}\z");

    /// <summary>type/subtype only: the browser's content type for the download, at most 100 characters of token characters.</summary>
    public static bool ValidMime(string value) => value.Length is > 2 and <= 100 && System.Text.RegularExpressions.Regex.IsMatch(value, @"^[A-Za-z0-9][A-Za-z0-9!#$&^_.+-]*/[A-Za-z0-9][A-Za-z0-9!#$&^_.+-]*$");

    /// <summary>True when the capture dialog must not request the address just to learn the name: a long address with a token-like path segment
    /// (24 or more letters, digits, '-' or '_' and no dot) is usually a single-use or per-client redirect target.</summary>
    public static bool LooksLikeTokenUrl(string url)
    {
        if (url.Length <= 200 || !Uri.TryCreate(url, UriKind.Absolute, out var parsed)) return false;
        return parsed.AbsolutePath.Split('/').Any(s => s.Length >= 24 && s.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'));
    }
    public static void ValidateUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var parsed) || (parsed.Scheme != "http" && parsed.Scheme != "https") || string.IsNullOrEmpty(parsed.Host))
            throw new FormatException("Enter a complete http:// or https:// download URL.");
    }
    private static bool ValidateUrlQuiet(string url) => Uri.TryCreate(url, UriKind.Absolute, out var parsed) && (parsed.Scheme == "http" || parsed.Scheme == "https") && !string.IsNullOrEmpty(parsed.Host) && url.Length <= MaximumUrlLength;
    /// <summary>Reads the host's forwarded refresh report. Strict: a one-time code, one of four states, and for a fresh address only printable, bounded fields.</summary>
    internal static ExtensionRefreshReport ReadRefreshReport(JsonElement root)
    {
        string nonce = ReadString(root, "nonce") ?? throw new FormatException("Missing code.");
        if (!RefreshLink.IsNonce(nonce)) throw new FormatException("Invalid code.");
        string state = ReadString(root, "state") ?? throw new FormatException("Missing state.");
        if (state is not ("contact" or "signin" or "found" or "notfound")) throw new FormatException("Unknown state.");
        if (state != "found") return new ExtensionRefreshReport(nonce, state, null, null, null, null, null, null);
        string url = ReadString(root, "url") ?? "";
        if (!ValidateUrlQuiet(url) || url.Length > RefreshLink.MaxAddress || url.Any(char.IsControl)) throw new FormatException("Invalid address.");
        var cookie = ReadString(root, "cookie");
        if (cookie is not null && (cookie.Length > MaximumCookieLength || cookie.Any(char.IsControl))) throw new FormatException("Invalid cookie.");
        var referer = ReadString(root, "referer");
        if (referer is not null && !ValidateUrlQuiet(referer)) throw new FormatException("Invalid page address.");
        var ua = ReadString(root, "userAgent"); var accept = ReadString(root, "accept"); var lang = ReadString(root, "acceptLanguage");
        if (ua is not null && !RequestIdentity.IsHeaderValue(ua, RequestIdentity.MaxUserAgent)) throw new FormatException("Invalid User-Agent.");
        if (accept is not null && !RequestIdentity.IsHeaderValue(accept, RequestIdentity.MaxAccept)) throw new FormatException("Invalid Accept.");
        if (lang is not null && !RequestIdentity.IsHeaderValue(lang, RequestIdentity.MaxAcceptLanguage)) throw new FormatException("Invalid Accept-Language.");
        return new ExtensionRefreshReport(nonce, state, url, cookie, ua, accept, lang, referer);
    }
    /// <summary>Reads the host's forwarded site check report. A widget carries its screen box in physical pixels; an answer carries the value (never logged).</summary>
    private static ExtensionCaptchaReport ReadCaptchaReport(JsonElement root)
    {
        string report = ReadString(root, "report") ?? throw new FormatException("Missing report kind.");
        if (report is not ("widget" or "token")) throw new FormatException("Unknown report kind.");
        string url = ReadString(root, "url") ?? "";
        if (!ValidateUrlQuiet(url)) throw new FormatException("Invalid page address.");
        int tab = root.TryGetProperty("tabId", out var t) && t.ValueKind == JsonValueKind.Number && t.TryGetInt32(out var tv) && tv >= 0 ? tv : -1;
        if (report == "widget")
        {
            string widget = ReadString(root, "widget") ?? throw new FormatException("Missing widget kind.");
            if (widget is not ("turnstile" or "recaptcha" or "hcaptcha")) throw new FormatException("Unknown widget kind.");
            if (!root.TryGetProperty("rect", out var rect) || rect.ValueKind != JsonValueKind.Object) throw new FormatException("Missing widget box.");
            int Get(string name) => rect.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : throw new FormatException("Invalid widget box.");
            int x = Get("x"), y = Get("y"), w = Get("w"), h = Get("h");
            if (x < 0 || y < 0 || w <= 0 || h <= 0 || x > 100000 || y > 100000 || w > 100000 || h > 100000) throw new FormatException("Widget box out of range.");
            double dpr = root.TryGetProperty("dpr", out var d) && d.ValueKind == JsonValueKind.Number ? d.GetDouble() : 1;
            if (dpr is < 0.3 or > 8) dpr = 1;
            return new ExtensionCaptchaReport(report, url, tab, widget, x, y, w, h, dpr, "");
        }
        string token = ReadString(root, "token") ?? throw new FormatException("Missing answer value.");
        if (token.Length == 0 || token.Length > 4096 || token.Any(char.IsControl)) throw new FormatException("Invalid answer value.");
        return new ExtensionCaptchaReport(report, url, tab, "", 0, 0, 0, 0, 1, token);
    }
    /// <summary>Longest Cookie header value accepted from the extension (the native host enforces the same limit; the extension itself sends at most 8192).</summary>
    public const int MaximumCookieLength = 32768;
    private static string? ReadString(JsonElement root, string key, bool required = false)
    {
        if (!root.TryGetProperty(key, out var value) || value.ValueKind == JsonValueKind.Null)
        {
            if (required) throw new FormatException("Missing URL.");
            return null;
        }
        if (value.ValueKind != JsonValueKind.String) throw new FormatException("Expected a string.");
        var text = value.GetString();
        return !required && string.IsNullOrEmpty(text) ? null : text;
    }
    public static async Task<byte[]> ReadRequestAsync(Stream stream, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[3840];
        while (true)
        {
            int read = await stream.ReadAsync(chunk, cancellationToken);
            if (read == 0) throw new FormatException("Missing newline.");
            int newline = Array.IndexOf(chunk, (byte)'\n', 0, read);
            int count = newline >= 0 ? newline : read;
            if (buffer.Length + count > MaximumRequestBytes) throw new FormatException("Request exceeds 64 KiB.");
            buffer.Write(chunk, 0, count);
            if (newline >= 0) return buffer.ToArray();
        }
    }
    public void Dispose() { _stop.Cancel(); /* Never block the UI while a dispatched acceptance finishes. */ }
}

/// <summary>1.11.0: the browser name an extension reports (from userAgentData brands or the user agent). Short printable ASCII text, shown in the
/// settings page and in notices only; never used to decide anything. The native host applies the same rule.</summary>
public static class BrowserNames
{
    public const int MaxLength = 32;
    public static bool IsValid(string? value)
    {
        if (value is null || value.Length is 0 or > MaxLength) return false;
        if (!char.IsAsciiLetterOrDigit(value[0]) || value[^1] == ' ') return false;
        foreach (char c in value) if (!(char.IsAsciiLetterOrDigit(c) || c is ' ' or '.' or '-' or '_')) return false;
        return !value.Contains("  ");
    }
}
