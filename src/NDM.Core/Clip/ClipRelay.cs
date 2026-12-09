// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace NDM.Core;

/// <summary>A small server on 127.0.0.1 that lets the preview player read one address that needs request headers or cookies (a player cannot send them).
/// Random port, a random token in the path, only the Host names of this server, GET and HEAD only, one upstream address, closed with the window.</summary>
public sealed class ClipRelay : IDisposable
{
    private readonly TcpListener listener;
    private readonly CancellationTokenSource stop = new();
    private readonly HttpClient client;
    private readonly object gate = new();
    private string upstream; private IReadOnlyList<KeyValuePair<string, string>> headers;
    private int expiredReported;

    public int Port { get; }
    public string Token { get; }
    /// <summary>The address to give the player.</summary>
    public string Url => $"http://127.0.0.1:{Port}/{Token}/v";
    /// <summary>Raised once per address when the host answers 401, 403, 404 or 410: the link has expired and the caller should fetch a fresh one and call <see cref="Update"/>.</summary>
    public event Action? Expired;
    /// <summary>Test seam: counts of what the relay did.</summary>
    public int Served, Refused;

    private static readonly string[] Quiet = { "user-agent", "accept", "accept-language", "accept-encoding", "sec-fetch-mode", "sec-fetch-site", "sec-fetch-dest", "range" };
    /// <summary>The player needs the relay only when the address needs more than a browser sends by itself: a cookie, a referer, an origin or an authorisation.</summary>
    public static bool NeedsRelay(IEnumerable<KeyValuePair<string, string>> headers) => headers.Any(h => h.Key.Equals("Cookie", StringComparison.OrdinalIgnoreCase) || h.Key.Equals("Referer", StringComparison.OrdinalIgnoreCase) || h.Key.Equals("Origin", StringComparison.OrdinalIgnoreCase) || h.Key.Equals("Authorization", StringComparison.OrdinalIgnoreCase) || h.Key.StartsWith("X-", StringComparison.OrdinalIgnoreCase) && !Quiet.Contains(h.Key.ToLowerInvariant()));

    public ClipRelay(string upstreamUrl, IEnumerable<KeyValuePair<string, string>> requestHeaders, HttpMessageHandler? handler = null, ProxyOptions? proxy = null)
    {
        if (!Uri.TryCreate(upstreamUrl, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https")) throw new ArgumentException("Only an http or https address can be relayed.", nameof(upstreamUrl));
        upstream = upstreamUrl; headers = Clean(requestHeaders);
        Token = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        if (handler is null) { var plain = new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, AutomaticDecompression = DecompressionMethods.None }; ProxyHttp.Apply(plain, proxy); handler = plain; }
        client = new HttpClient(handler, true) { Timeout = Timeout.InfiniteTimeSpan };
        listener = new TcpListener(IPAddress.Loopback, 0); listener.Start(8);
        Port = ((IPEndPoint)listener.LocalEndpoint).Port;
        _ = Task.Run(AcceptLoop);
    }

    private static List<KeyValuePair<string, string>> Clean(IEnumerable<KeyValuePair<string, string>> source) =>
        source.Where(h => h.Key.Length is > 0 and <= 64 && Regex.IsMatch(h.Key, @"\A[A-Za-z0-9-]+\z") && h.Value.Length <= 8192 && !h.Value.Any(c => c is '\r' or '\n' or '\0')
            && !h.Key.Equals("Host", StringComparison.OrdinalIgnoreCase) && !h.Key.Equals("Range", StringComparison.OrdinalIgnoreCase) && !h.Key.Equals("Content-Length", StringComparison.OrdinalIgnoreCase)).ToList();

    /// <summary>Points the relay at a fresh address after the old link expired.</summary>
    public void Update(string upstreamUrl, IEnumerable<KeyValuePair<string, string>> requestHeaders)
    {
        if (!Uri.TryCreate(upstreamUrl, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https")) throw new ArgumentException("Only an http or https address can be relayed.", nameof(upstreamUrl));
        lock (gate) { upstream = upstreamUrl; headers = Clean(requestHeaders); Interlocked.Exchange(ref expiredReported, 0); }
    }

    private async Task AcceptLoop()
    {
        while (!stop.IsCancellationRequested)
        {
            TcpClient c;
            try { c = await listener.AcceptTcpClientAsync(stop.Token).ConfigureAwait(false); }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or SocketException) { return; }
            _ = Task.Run(() => Handle(c));
        }
    }

    private static async Task Reply(Stream s, int code, string reason, string? body = null)
    {
        var bytes = Encoding.ASCII.GetBytes($"HTTP/1.1 {code} {reason}\r\nContent-Length: {(body ?? "").Length}\r\nContent-Type: text/plain\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n{body}");
        try { await s.WriteAsync(bytes).ConfigureAwait(false); await s.FlushAsync().ConfigureAwait(false); } catch (IOException) { } catch (ObjectDisposedException) { }
    }

    private async Task Handle(TcpClient tcp)
    {
        using var _ = tcp;
        try
        {
            tcp.ReceiveTimeout = tcp.SendTimeout = 30000;
            var stream = tcp.GetStream();
            var head = new StringBuilder(); var buf = new byte[1]; int guard = 0;
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(stop.Token); linked.CancelAfter(TimeSpan.FromSeconds(10));
            while (!head.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal))
            {
                if (await stream.ReadAsync(buf.AsMemory(0, 1), linked.Token).ConfigureAwait(false) == 0 || ++guard > 16384) { Interlocked.Increment(ref Refused); return; }
                head.Append((char)buf[0]);
            }
            var lines = head.ToString().TrimEnd().Split("\r\n");
            var first = lines[0].Split(' ');
            if (first.Length != 3) { Interlocked.Increment(ref Refused); await Reply(stream, 400, "Bad Request"); return; }
            var request = lines.Skip(1).Select(l => l.IndexOf(':') is var i and > 0 ? new KeyValuePair<string, string>(l[..i].Trim().ToLowerInvariant(), l[(i + 1)..].Trim()) : default).Where(p => p.Key is not null).ToList();
            var host = request.FirstOrDefault(p => p.Key == "host").Value ?? "";
            if (host != $"127.0.0.1:{Port}" && host != $"localhost:{Port}") { Interlocked.Increment(ref Refused); await Reply(stream, 421, "Misdirected Request"); return; }
            if (first[0] is not ("GET" or "HEAD")) { Interlocked.Increment(ref Refused); await Reply(stream, 405, "Method Not Allowed"); return; }
            var expected = Encoding.ASCII.GetBytes("/" + Token + "/v");
            var got = Encoding.ASCII.GetBytes(first[1]);
            if (got.Length != expected.Length || !CryptographicOperations.FixedTimeEquals(got, expected)) { Interlocked.Increment(ref Refused); await Reply(stream, 403, "Forbidden"); return; }
            string? range = request.FirstOrDefault(p => p.Key == "range").Value;
            if (range is not null && !Regex.IsMatch(range, @"\Abytes=\d{0,15}-\d{0,15}\z")) range = null;

            string url; IReadOnlyList<KeyValuePair<string, string>> send;
            lock (gate) { url = upstream; send = headers; }
            HttpResponseMessage? response = null;
            for (int hop = 0; hop < 5; hop++)
            {
                using var message = new HttpRequestMessage(first[0] == "HEAD" ? HttpMethod.Head : HttpMethod.Get, url);
                var same = Uri.Compare(new Uri(url), new Uri(upstream), UriComponents.SchemeAndServer, UriFormat.UriEscaped, StringComparison.OrdinalIgnoreCase) == 0;
                if (same) foreach (var h in send) message.Headers.TryAddWithoutValidation(h.Key, h.Value);
                else foreach (var h in send.Where(h => !h.Key.Equals("Cookie", StringComparison.OrdinalIgnoreCase) && !h.Key.Equals("Authorization", StringComparison.OrdinalIgnoreCase))) message.Headers.TryAddWithoutValidation(h.Key, h.Value);
                if (range is not null) message.Headers.TryAddWithoutValidation("Range", range);
                response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, stop.Token).ConfigureAwait(false);
                if ((int)response.StatusCode is 301 or 302 or 303 or 307 or 308 && response.Headers.Location is { } loc) { url = new Uri(new Uri(url), loc).ToString(); response.Dispose(); response = null; continue; }
                break;
            }
            if (response is null) { await Reply(stream, 502, "Bad Gateway"); return; }
            using (response)
            {
                var code = (int)response.StatusCode;
                if (code is 401 or 403 or 404 or 410)
                {
                    if (Interlocked.Exchange(ref expiredReported, 1) == 0) { try { Expired?.Invoke(); } catch (Exception ex) when (ex is not OutOfMemoryException) { } }
                    await Reply(stream, 410, "Gone", "expired"); return;
                }
                if (code is not (200 or 206 or 416)) { await Reply(stream, 502, "Bad Gateway"); return; }
                var sb = new StringBuilder($"HTTP/1.1 {code} {(code == 206 ? "Partial Content" : code == 416 ? "Range Not Satisfiable" : "OK")}\r\n");
                sb.Append("Content-Type: ").Append(response.Content.Headers.ContentType?.MediaType is { } mt && Regex.IsMatch(mt, @"\A[a-z0-9.+/-]{3,60}\z") ? mt : "video/mp4").Append("\r\n");
                if (response.Content.Headers.ContentLength is { } len) sb.Append("Content-Length: ").Append(len).Append("\r\n");
                if (response.Content.Headers.ContentRange is { } cr) sb.Append("Content-Range: ").Append(cr).Append("\r\n");
                sb.Append("Accept-Ranges: bytes\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n");
                await stream.WriteAsync(Encoding.ASCII.GetBytes(sb.ToString())).ConfigureAwait(false);
                Interlocked.Increment(ref Served);
                if (first[0] == "GET")
                {
                    await using var body = await response.Content.ReadAsStreamAsync(stop.Token).ConfigureAwait(false);
                    await body.CopyToAsync(stream, 64 * 1024, stop.Token).ConfigureAwait(false);
                }
                await stream.FlushAsync().ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or HttpRequestException or ObjectDisposedException or UriFormatException) { }
    }

    public void Dispose()
    {
        try { stop.Cancel(); } catch (ObjectDisposedException) { }
        try { listener.Stop(); } catch (SocketException) { }
        client.Dispose(); stop.Dispose();
    }
}
