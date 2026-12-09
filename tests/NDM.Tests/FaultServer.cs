// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace NDM.Tests;

/// <summary>What the fault server does with one request. All fields are optional; the default is a plain, correct answer.</summary>
internal sealed class FaultPlan
{
    /// <summary>After this many body bytes the rest is sent at <see cref="ThrottleBytesPerSecond"/> (a host that slows a connection down).</summary>
    public long? ThrottleAfter { get; set; } public int ThrottleBytesPerSecond { get; set; } = 2000;
    /// <summary>After this many body bytes nothing more is sent and the connection stays open (a host that goes silent).</summary>
    public long? StallAfter { get; set; }
    /// <summary>After this many body bytes the connection is closed at once (a dropped connection).</summary>
    public long? DropAfter { get; set; }
    /// <summary>Answer a Range request with 200 and the whole file instead of 206.</summary>
    public bool Ignore206 { get; set; }
    /// <summary>XOR one byte at this absolute file offset in the bytes sent (a part that no longer matches).</summary>
    public long? FlipAt { get; set; }
}

/// <summary>What the fault server saw of one request.</summary>
internal sealed record FaultRequest(int Index, string Method, string Path, long? Start, long? End, string? IfRange, string? Range, int Status)
{
    /// <summary>Body bytes written so far. The request is listed as soon as its status line is decided (before the first byte goes out), so a test that reads the list right after the client gave up never misses it; this count follows afterwards.</summary>
    public long BodyBytes { get => Interlocked.Read(ref bodyBytes); set => Interlocked.Exchange(ref bodyBytes, value); }
    private long bodyBytes;
}

/// <summary>2.1.0: a loopback-only (127.0.0.1) HTTP/1.1 file host that misbehaves on demand: slows down after N bytes, goes silent, drops the connection, flips one byte,
/// changes its ETag between requests, answers 200 instead of 206. <see cref="Decide"/> picks a plan per request. Never reachable from another machine.</summary>
internal sealed class FaultServer : IDisposable
{
    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource stop = new();
    private readonly ConcurrentBag<Task> connections = new();
    private readonly ConcurrentQueue<FaultRequest> seen = new();
    private int counter, planned;
    public byte[] Payload { get; }
    public string BaseUrl { get; }
    public string FileUrl => BaseUrl + "/file.bin";
    /// <summary>The validator sent as ETag (strong). Change it between requests to simulate a file that was replaced.</summary>
    public volatile string ETag = "\"v1\"";
    /// <summary>When set, answers carry a <c>Digest: sha-256=...</c> header with this base64 value (a published checksum of the whole file).</summary>
    public volatile string? DigestBase64;
    /// <summary>When true the server ignores Range headers: every answer is a plain 200 with the whole file and no Accept-Ranges.</summary>
    public volatile bool NoRanges;
    /// <summary>The plan for each GET after the one-byte probe, numbered from 0 (and the first byte of the range). Null = a plain answer.</summary>
    public Func<int, long?, FaultPlan?>? Decide;
    public IReadOnlyCollection<FaultRequest> Requests => seen.ToArray();
    public IEnumerable<FaultRequest> Gets => seen.Where(r => r.Method == "GET");

    public FaultServer(int size = 3 * 1024 * 1024)
    {
        Payload = new byte[size]; new Random(7).NextBytes(Payload);
        listener.Start();
        BaseUrl = "http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port;
        _ = Task.Run(AcceptAsync);
    }

    private async Task AcceptAsync()
    {
        try { while (!stop.IsCancellationRequested) { var c = await listener.AcceptTcpClientAsync(stop.Token); connections.Add(ServeAsync(c)); } }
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
                while (!stop.IsCancellationRequested)
                {
                    var head = await ReadHeadAsync(stream);
                    if (head is null) return;
                    var lines = head.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
                    var first = lines[0].Split(' ');
                    string? Header(string name) => lines.Skip(1).Select(l => l.Split(':', 2)).Where(p => p.Length == 2 && p[0].Equals(name, StringComparison.OrdinalIgnoreCase)).Select(p => p[1].Trim()).FirstOrDefault();
                    long? start = null, end = null;
                    var range = Header("Range");
                    if (range is not null && range.StartsWith("bytes=", StringComparison.Ordinal))
                    {
                        var p = range[6..].Split('-');
                        start = long.Parse(p[0]); end = p[1].Length > 0 ? long.Parse(p[1]) : Payload.Length - 1;
                    }
                    var index = first[0] == "GET" ? Interlocked.Increment(ref counter) - 1 : -1; // only GETs are numbered: the first is the probe
                    var probe = start == 0 && end == 0; // the one-byte ranged probe of every attempt is always answered plainly and is not numbered for Decide
                    var plan = first[0] == "GET" && !probe ? Decide?.Invoke(Interlocked.Increment(ref planned) - 1, start) : null;
                    if (!await RespondAsync(stream, first[0], first[1], index, start, end, Header("If-Range"), range, plan)) return;
                }
            }
            catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException or OperationCanceledException) { }
        }
    }

    private async Task<bool> RespondAsync(NetworkStream stream, string method, string path, int index, long? start, long? end, string? ifRange, string? range, FaultPlan? plan)
    {
        var etag = ETag;
        var ranged = start is not null && method == "GET" && !NoRanges && (ifRange is null || ifRange == etag) && plan?.Ignore206 != true;
        long from = ranged ? start!.Value : 0, to = ranged ? Math.Min(end!.Value, Payload.Length - 1) : Payload.Length - 1;
        if (path != "/file.bin") { await Send(stream, "HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\n\r\n"); seen.Enqueue(new(index, method, path, start, end, ifRange, range, 404)); return true; }
        var status = ranged ? 206 : 200;
        var record = new FaultRequest(index, method, path, start, end, ifRange, range, status); seen.Enqueue(record); // listed before anything is sent: see FaultRequest.BodyBytes
        var length = to - from + 1;
        var header = new StringBuilder($"HTTP/1.1 {status} {(ranged ? "Partial Content" : "OK")}\r\nAccept-Ranges: bytes\r\nETag: {etag}\r\nContent-Type: application/octet-stream\r\nDate: {DateTime.UtcNow:R}\r\nContent-Length: {length}\r\n");
        if (DigestBase64 is { } digest) header.Append("Digest: sha-256=").Append(digest).Append("\r\n");
        if (ranged) header.Append($"Content-Range: bytes {from}-{to}/{Payload.Length}\r\n");
        header.Append("\r\n");
        await Send(stream, header.ToString());
        long sent = 0; var keep = true;
        try
        {
            if (method == "GET")
            {
                var stopAt = plan?.StallAfter ?? plan?.DropAfter ?? length;
                var chunk = new byte[16384];
                while (sent < length)
                {
                    if (sent >= stopAt) break;
                    var n = (int)Math.Min(Math.Min(chunk.Length, length - sent), stopAt - sent);
                    if (plan?.ThrottleAfter is { } t && sent >= t) { n = Math.Min(n, Math.Max(1, plan.ThrottleBytesPerSecond / 10)); await Task.Delay(100, stop.Token); }
                    Buffer.BlockCopy(Payload, (int)(from + sent), chunk, 0, n);
                    if (plan?.FlipAt is { } f && f >= from + sent && f < from + sent + n) chunk[f - from - sent] ^= 0xFF;
                    await stream.WriteAsync(chunk.AsMemory(0, n), stop.Token);
                    sent += n; record.BodyBytes = sent;
                }
                if (sent < length)
                {
                    keep = false;
                    if (plan?.StallAfter is not null)
                    {
                        try { await Task.Delay(Timeout.Infinite, stop.Token); } catch (OperationCanceledException) { }
                    }
                }
            }
        }
        finally { record.BodyBytes = sent; }
        return keep;
    }

    private static Task Send(NetworkStream stream, string text) { var b = Encoding.ASCII.GetBytes(text); return stream.WriteAsync(b).AsTask(); }

    private static async Task<string?> ReadHeadAsync(NetworkStream stream)
    {
        var all = new List<byte>(); var one = new byte[1];
        while (all.Count < 16384)
        {
            if (await stream.ReadAsync(one) == 0) return null;
            all.Add(one[0]);
            var c = all.Count;
            if (c >= 4 && all[c - 4] == '\r' && all[c - 3] == '\n' && all[c - 2] == '\r' && all[c - 1] == '\n') return Encoding.ASCII.GetString(all.ToArray());
        }
        return null;
    }

    public void Dispose()
    {
        stop.Cancel(); listener.Stop();
        try { Task.WaitAll(connections.ToArray(), TimeSpan.FromSeconds(2)); } catch (AggregateException) { }
    }
}
