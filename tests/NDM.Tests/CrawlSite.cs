// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace NDM.Tests;

/// <summary>What the crawl fixture saw of one request.</summary>
internal sealed record CrawlRequest(string Method, string Target, string? Cookie, string? Referer, string? Authorization, DateTime At);

/// <summary>One answer of the crawl fixture.</summary>
internal sealed class CrawlReply
{
    public int Status { get; init; } = 200;
    public string ContentType { get; init; } = "text/html; charset=utf-8";
    public byte[] Body { get; init; } = Array.Empty<byte>();
    public Dictionary<string, string> Headers { get; } = new();
    public TimeSpan Delay { get; init; }
    /// <summary>The body length announced when the body is generated on the fly (the big page).</summary>
    public long StreamLength { get; init; }
    public static CrawlReply Html(string html) => new() { Body = Encoding.UTF8.GetBytes(html) };
}

/// <summary>2.1.0: a loopback-only (127.0.0.1) fixture web site for the site crawl tests. Routes are plain delegates; every request is recorded.</summary>
internal sealed class CrawlSite : IDisposable
{
    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource stop = new();
    private readonly ConcurrentQueue<CrawlRequest> seen = new();
    private int current, peak;
    public string Base { get; }
    public int Port { get; }
    public string HostPort => "127.0.0.1:" + Port;
    public Func<string, string, CrawlRequest, CrawlReply?>? Route { get; set; } // (method, target, request) -> reply, null = 404
    public IReadOnlyCollection<CrawlRequest> Requests => seen.ToArray();
    public int PeakConcurrent => peak;
    public long BodyBytesSent;
    public string Url(string path) => Base + path;
    public int Count(string startsWith) => seen.Count(r => r.Target.StartsWith(startsWith, StringComparison.Ordinal));

    public CrawlSite()
    {
        listener.Start();
        Port = ((IPEndPoint)listener.LocalEndpoint).Port; Base = "http://127.0.0.1:" + Port;
        _ = Task.Run(AcceptAsync);
    }

    private async Task AcceptAsync()
    {
        try { while (!stop.IsCancellationRequested) { var c = await listener.AcceptTcpClientAsync(stop.Token); _ = Task.Run(() => ServeAsync(c)); } }
        catch (Exception) when (stop.IsCancellationRequested) { }
        catch (SocketException) { }
    }

    private async Task ServeAsync(TcpClient connection)
    {
        using (connection)
        {
            var stream = connection.GetStream();
            try
            {
                var head = await ReadHeadAsync(stream);
                if (head is null) return;
                var lines = head.Split("\r\n", StringSplitOptions.RemoveEmptyEntries); var first = lines[0].Split(' ');
                string? Header(string name) => lines.Skip(1).Select(l => l.Split(':', 2)).Where(p => p.Length == 2 && p[0].Equals(name, StringComparison.OrdinalIgnoreCase)).Select(p => p[1].Trim()).FirstOrDefault();
                var request = new CrawlRequest(first[0], first[1], Header("Cookie"), Header("Referer"), Header("Authorization"), DateTime.UtcNow);
                seen.Enqueue(request);
                var now = Interlocked.Increment(ref current); int p; while ((p = peak) < now && Interlocked.CompareExchange(ref peak, now, p) != p) { }
                try
                {
                    var reply = Route?.Invoke(first[0], first[1], request);
                    if (reply is null) { await Send(stream, "HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"); return; }
                    if (reply.Delay > TimeSpan.Zero) await Task.Delay(reply.Delay, stop.Token);
                    long length = reply.StreamLength > 0 ? reply.StreamLength : reply.Body.Length;
                    var header = new StringBuilder($"HTTP/1.1 {reply.Status} {(reply.Status == 200 ? "OK" : "Status")}\r\nContent-Type: {reply.ContentType}\r\nContent-Length: {length}\r\nConnection: close\r\n");
                    foreach (var (k, v) in reply.Headers) header.Append(k).Append(": ").Append(v).Append("\r\n");
                    header.Append("\r\n");
                    await Send(stream, header.ToString());
                    if (first[0] == "HEAD") return;
                    if (reply.StreamLength > 0)
                    {
                        // generated body: the Body bytes first, then filler; stops quietly when the client closes
                        await stream.WriteAsync(reply.Body, stop.Token); Interlocked.Add(ref BodyBytesSent, reply.Body.Length);
                        var filler = Encoding.ASCII.GetBytes(new string('x', 8192)); long left = length - reply.Body.Length;
                        while (left > 0) { int n = (int)Math.Min(filler.Length, left); await stream.WriteAsync(filler.AsMemory(0, n), stop.Token); left -= n; Interlocked.Add(ref BodyBytesSent, n); }
                    }
                    else { await stream.WriteAsync(reply.Body, stop.Token); Interlocked.Add(ref BodyBytesSent, reply.Body.Length); }
                }
                finally { Interlocked.Decrement(ref current); }
            }
            catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException or OperationCanceledException) { }
        }
    }

    private static Task Send(NetworkStream stream, string text) => stream.WriteAsync(Encoding.ASCII.GetBytes(text)).AsTask();

    private static async Task<string?> ReadHeadAsync(NetworkStream stream)
    {
        var all = new List<byte>(); var one = new byte[1];
        while (all.Count < 16384)
        {
            if (await stream.ReadAsync(one) == 0) return null;
            all.Add(one[0]); var c = all.Count;
            if (c >= 4 && all[c - 4] == '\r' && all[c - 3] == '\n' && all[c - 2] == '\r' && all[c - 1] == '\n') return Encoding.ASCII.GetString(all.ToArray(), 0, c - 4);
        }
        return null;
    }

    public void Dispose() { stop.Cancel(); listener.Stop(); }
}
