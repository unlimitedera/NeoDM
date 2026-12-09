// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using NDM.Core;
using NDM.Protocol;

namespace NDM.Tests;

/// <summary>2.1.0 stage S8, item 42: a video-only file and its sound track as ONE job. Real bundled ffmpeg on generated video-only and audio-only files, a loopback
/// server with two files, and the stages (picture, sound, join) cancelled, restarted, failed and retried.</summary>
internal static class V2100PairTests
{
    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    private static async Task Wait(Func<bool> condition, string message, int seconds = 60)
    {
        var clock = Stopwatch.StartNew();
        while (!condition()) { if (clock.Elapsed > TimeSpan.FromSeconds(seconds)) throw new TimeoutException(message); await Task.Delay(10); }
    }

    // ------------------------------------------------------------------ the server
    internal sealed class PairPlan { public int ChunkDelayMs; public bool Fail; public long StallAfter = -1; }
    internal sealed record PairHit(string Path, long? Start, int Status);

    /// <summary>Two (or more) files on 127.0.0.1 with byte ranges; per file: slow body, 500 on every GET, a stall after some bytes.</summary>
    internal sealed class PairServer : IDisposable
    {
        private readonly TcpListener listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource stop = new();
        private readonly Dictionary<string, byte[]> files = new();
        public readonly ConcurrentDictionary<string, PairPlan> Plans = new();
        public readonly ConcurrentQueue<PairHit> Hits = new();
        public string Base { get; }
        public PairServer() { listener.Start(); Base = "http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port; _ = Task.Run(Accept); }
        public void Add(string path, byte[] data) => files[path] = data;
        public string Url(string path) => Base + path;
        public int Gets(string path) => Hits.Count(h => h.Path == path);
        private async Task Accept()
        {
            try { while (!stop.IsCancellationRequested) { var c = await listener.AcceptTcpClientAsync(stop.Token); _ = Task.Run(() => Serve(c)); } }
            catch (Exception) when (stop.IsCancellationRequested) { }
            catch (SocketException) { }
        }
        private async Task Serve(TcpClient c)
        {
            using (c)
            {
                var s = c.GetStream();
                try
                {
                    while (!stop.IsCancellationRequested)
                    {
                        var all = new List<byte>(); var one = new byte[1];
                        while (all.Count < 16384) { if (await s.ReadAsync(one, stop.Token) == 0) return; all.Add(one[0]); var n = all.Count; if (n >= 4 && all[n - 4] == '\r' && all[n - 3] == '\n' && all[n - 2] == '\r' && all[n - 1] == '\n') break; }
                        var lines = Encoding.ASCII.GetString(all.ToArray()).Split("\r\n", StringSplitOptions.RemoveEmptyEntries); var first = lines[0].Split(' ');
                        long? start = null, end = null; var rl = lines.FirstOrDefault(l => l.StartsWith("Range:", StringComparison.OrdinalIgnoreCase));
                        if (rl is not null) { var p = rl[(rl.IndexOf('=') + 1)..].Trim().Split('-'); start = long.Parse(p[0]); end = p[1].Length > 0 ? long.Parse(p[1]) : null; }
                        if (!files.TryGetValue(first[1], out var data)) { await Send(s, "HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\n\r\n"); continue; }
                        var plan = Plans.GetValueOrDefault(first[1]);
                        if (first[0] == "GET" && plan is { Fail: true }) { Hits.Enqueue(new(first[1], start, 500)); await Send(s, "HTTP/1.1 500 Internal Server Error\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"); return; }
                        bool ranged = start is not null; long from = ranged ? start!.Value : 0, to = ranged ? Math.Min(end ?? data.Length - 1, data.Length - 1) : data.Length - 1; long length = to - from + 1;
                        if (first[0] == "GET") Hits.Enqueue(new(first[1], start, ranged ? 206 : 200));
                        var head = $"HTTP/1.1 {(ranged ? "206 Partial Content" : "200 OK")}\r\nAccept-Ranges: bytes\r\nETag: \"{first[1].GetHashCode():x}\"\r\nContent-Type: {(first[1].Contains("audio") ? "audio/mp4" : "video/mp4")}\r\nContent-Length: {length}\r\n" + (ranged ? $"Content-Range: bytes {from}-{to}/{data.Length}\r\n" : "") + "\r\n";
                        await Send(s, head);
                        if (first[0] != "GET") continue;
                        long sent = 0;
                        while (sent < length)
                        {
                            if (plan is { StallAfter: >= 0 } && from + sent >= plan.StallAfter) { await Task.Delay(Timeout.Infinite, stop.Token); }
                            var n = (int)Math.Min(16384, length - sent);
                            if (plan is { StallAfter: >= 0 }) n = (int)Math.Min(n, Math.Max(1, plan.StallAfter - (from + sent)));
                            await s.WriteAsync(data.AsMemory((int)(from + sent), n), stop.Token); sent += n;
                            if (plan is { ChunkDelayMs: > 0 }) await Task.Delay(plan.ChunkDelayMs, stop.Token);
                        }
                    }
                }
                catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException or OperationCanceledException) { }
            }
        }
        private static Task Send(NetworkStream s, string text) => s.WriteAsync(Encoding.ASCII.GetBytes(text)).AsTask();
        public void Dispose() { stop.Cancel(); listener.Stop(); }
    }

    // ------------------------------------------------------------------ the media
    private static (string Video, string Audio) Media(string dir, double seconds = 6)
    {
        var v = Path.Combine(dir, "video-only.mp4"); var a = Path.Combine(dir, "audio-only.m4a");
        if (!File.Exists(v)) V2100ClipTests.Ff("-f", "lavfi", "-i", $"testsrc2=size=480x270:rate=25:duration={seconds.ToString(CultureInfo.InvariantCulture)},noise=alls=30:allf=t", "-c:v", "libx264", "-preset", "ultrafast", "-crf", "20", "-g", "25", "-pix_fmt", "yuv420p", "-an", "-movflags", "+faststart", v);
        if (!File.Exists(a)) V2100ClipTests.Ff("-f", "lavfi", "-i", $"sine=frequency=523:sample_rate=44100:duration={seconds.ToString(CultureInfo.InvariantCulture)}", "-c:a", "aac", "-b:a", "128k", "-vn", "-movflags", "+faststart", a);
        return (v, a);
    }
    private static (bool Video, bool Audio, double Duration) Streams(string file)
    {
        var r = V2100ClipTests.Run(V2100ClipTests.Exe("ffprobe.exe"), "-v", "error", "-print_format", "json", "-show_entries", "format=duration:stream=codec_type", "-i", file);
        using var doc = JsonDocument.Parse(r.Out); bool v = false, au = false;
        foreach (var s in doc.RootElement.GetProperty("streams").EnumerateArray()) { var t = s.GetProperty("codec_type").GetString(); v |= t == "video"; au |= t == "audio"; }
        return (v, au, double.Parse(doc.RootElement.GetProperty("format").GetProperty("duration").GetString()!, CultureInfo.InvariantCulture));
    }
    private static DownloadManager Manager((string Download, string State) p, ToolManager tools, double timeout = 20)
        => new(p.Download, p.State, new DownloadOptions { Tools = tools, MaxSegments = 2, MinimumSegmentSize = 65536, RetryCount = 0, RequestTimeout = TimeSpan.FromSeconds(timeout), MaxConcurrentDownloads = 2, AllowLoopbackPair = true });
    private static DownloadJob Job(DownloadManager m, string id) => m.Jobs.Single(j => j.Id == id);
    private static bool Ended(DownloadManager m, string id) => Job(m, id).Status is "Failed" or "Completed";
    private static string PairDir(string download, string id) => Path.Combine(download, "." + id + ".ndmpair");
    private static DownloadRequest Pair(PairServer s, string name = "reel.mp4", long? videoSize = null, long? audioSize = null) => new(s.Url("/v.mp4"), name, ExpectedSize: videoSize, Audio: new PairAudio(s.Url("/audio.m4a"), "audio/mp4", audioSize));
    private static (PairServer Server, string Dir, (string Video, string Audio) Files, byte[] V, byte[] A) Setup(string name, double seconds = 6)
    {
        var dir = V2100ClipTests.Work(name); var files = Media(dir, seconds); var server = new PairServer();
        var v = File.ReadAllBytes(files.Video); var a = File.ReadAllBytes(files.Audio); server.Add("/v.mp4", v); server.Add("/audio.m4a", a);
        return (server, dir, files, v, a);
    }
    private static ToolManager Real(string state) => V2100ClipTests.Tools(state);
    private static void Clean(string dir) { try { Directory.Delete(dir, true); } catch (IOException) { } }

    // ------------------------------------------------------------------ tests
    /// <summary>One job, both tracks fetched, joined by the real ffmpeg: the output has a picture AND a sound and the right length; both halves are gone afterwards, nothing else is left in the folder.</summary>
    public static async Task JoinHasBothStreams((string Download, string State) p)
    {
        var (server, dir, files, v, a) = Setup("pair-join");
        try
        {
            using var _ = server; server.Plans["/audio.m4a"] = new() { ChunkDelayMs = 20 }; using var m = Manager(p, Real(p.State));
            var job = await m.AddAsync(Pair(server, "reel.mp4", v.Length, a.Length));
            Check(job.IsPair, "the job is marked as a pair");
            var stages = new HashSet<string>();
            await Wait(() => { var j = Job(m, job.Id); stages.Add(j.Status + "/" + j.PairStage); return Ended(m, job.Id); }, "the pair never ended");
            var done = Job(m, job.Id); Check(done.Status == "Completed", "completed: " + done.Status + " " + done.Error);
            Check(done.FileName == "reel.mp4" && File.Exists(done.FilePath) && Path.GetDirectoryName(done.FilePath) == p.Download, "one named file in the folder: " + done.FilePath);
            var s = Streams(done.FilePath); Check(s.Video && s.Audio, "the output has BOTH a picture and a sound: video=" + s.Video + " audio=" + s.Audio);
            Check(Math.Abs(s.Duration - 6.0) < 0.25, "the duration is the clip's length: " + s.Duration);
            Check(done.TotalBytes == new FileInfo(done.FilePath).Length, "the size is the joined file's: " + done.TotalBytes);
            Check(!Directory.Exists(PairDir(p.Download, job.Id)), "the halves were deleted after the join");
            Check(Directory.GetFileSystemEntries(p.Download).Select(Path.GetFileName).Where(n => !n!.StartsWith('.') || n.Contains("ndm")).SequenceEqual(new[] { "reel.mp4" }), "nothing else is left in the folder: " + string.Join(",", Directory.GetFileSystemEntries(p.Download).Select(Path.GetFileName)));
            Check(server.Gets("/v.mp4") >= 1 && server.Gets("/audio.m4a") >= 1, "both files were fetched");
            Check(stages.Any(x => x.EndsWith("/0")) && stages.Any(x => x.StartsWith("Downloading/1")) && stages.Contains("Processing/2"), "the job showed the stages picture, sound, joining: " + string.Join(" ", stages));
            Check(done.Url == server.Url("/v.mp4"), "the shown address stays the video's: " + done.Url);
        }
        finally { Clean(dir); }
    }

    /// <summary>The video half is paused part-way and the manager is restarted; the job goes on, the finished half is not fetched twice, and the same for the sound half.</summary>
    public static async Task PauseAndRestartAtEachStage((string Download, string State) p)
    {
        var (server, dir, files, v, a) = Setup("pair-restart");
        try
        {
            using var _ = server; server.Plans["/v.mp4"] = new() { ChunkDelayMs = 12 }; server.Plans["/audio.m4a"] = new() { ChunkDelayMs = 12 };
            string id;
            using (var m = Manager(p, Real(p.State)))
            {
                var job = await m.AddAsync(Pair(server, "slow.mp4", v.Length, a.Length)); id = job.Id;
                await Wait(() => Job(m, id).DownloadedBytes > 100_000, "the picture never started");
                m.Pause(id); await Wait(() => Job(m, id).Status == "Paused", "pause mid-picture");
                Check(Job(m, id).PairStage == 0 && !File.Exists(Path.Combine(p.Download, "slow.mp4")), "paused in the picture stage, nothing published");
            }
            using (var m = Manager(p, Real(p.State)))
            {
                var j = Job(m, id); Check(j.IsPair && j.Status == "Paused" && j.PairStage == 0, "after a restart the pair is paused in the picture stage: " + j.Status + "/" + j.PairStage);
                m.Resume(id);
                await Wait(() => Job(m, id).PairStage == 1 && Job(m, id).Status == "Downloading" && Job(m, id).DownloadedBytes > 20_000, "the sound stage never started");
                Check(Directory.GetFiles(PairDir(p.Download, id), "video.*").Length == 1, "the video half is kept in the pair folder");
                m.Pause(id); await Wait(() => Job(m, id).Status == "Paused", "pause mid-sound");
            }
            int videoGets = server.Gets("/v.mp4");
            using (var m = Manager(p, Real(p.State)))
            {
                var j = Job(m, id); Check(j.Status == "Paused" && j.PairStage == 1, "after a restart the pair is paused in the sound stage: " + j.Status + "/" + j.PairStage);
                Check(Directory.GetFiles(PairDir(p.Download, id), "video.*").Length == 1, "the finished video half survived the restart");
                m.Resume(id); await Wait(() => Ended(m, id), "no end");
                var done = Job(m, id); Check(done.Status == "Completed", "completed: " + done.Error);
                Check(server.Gets("/v.mp4") == videoGets, "the finished video half was not fetched again: " + videoGets + " -> " + server.Gets("/v.mp4"));
                var s = Streams(done.FilePath); Check(s.Video && s.Audio && Math.Abs(s.Duration - 6) < 0.25, "joined with both streams");
                Check(!Directory.Exists(PairDir(p.Download, id)), "halves deleted");
            }
        }
        finally { Clean(dir); }
    }

    /// <summary>A failed sound half fails the job plainly; the video half is kept; a retry fetches only the sound.</summary>
    public static async Task FailedSoundKeepsTheVideoHalf((string Download, string State) p)
    {
        var (server, dir, files, v, a) = Setup("pair-fail-audio");
        try
        {
            using var _ = server; server.Plans["/audio.m4a"] = new() { Fail = true };
            using var m = Manager(p, Real(p.State));
            var job = await m.AddAsync(Pair(server, "half.mp4", v.Length, a.Length));
            await Wait(() => Ended(m, job.Id), "no end");
            var f = Job(m, job.Id); Check(f.Status == "Failed" && f.PairStage == 1, "the job fails in the sound stage: " + f.Status + "/" + f.PairStage + " " + f.Error);
            Check(!string.IsNullOrEmpty(f.Error) && !f.Error.Contains("canceled", StringComparison.OrdinalIgnoreCase), "plain failure text: " + f.Error);
            Check(Directory.GetFiles(PairDir(p.Download, job.Id), "video.*").Length == 1, "the video half is kept");
            Check(!File.Exists(Path.Combine(p.Download, "half.mp4")), "nothing was published");
            int videoGets = server.Gets("/v.mp4"); server.Plans.Clear();
            m.Resume(job.Id); await Wait(() => Ended(m, job.Id), "no end after retry");
            var done = Job(m, job.Id); Check(done.Status == "Completed", "the retry completes: " + done.Error);
            Check(server.Gets("/v.mp4") == videoGets, "the retry did not fetch the video again");
            var s = Streams(done.FilePath); Check(s.Video && s.Audio, "joined output has both streams");
        }
        finally { Clean(dir); }
    }

    /// <summary>A failed picture half (no half finished yet) fails plainly and a retry starts it again.</summary>
    public static async Task FailedPictureThenRetry((string Download, string State) p)
    {
        var (server, dir, files, v, a) = Setup("pair-fail-video");
        try
        {
            using var _ = server; server.Plans["/v.mp4"] = new() { Fail = true };
            using var m = Manager(p, Real(p.State));
            var job = await m.AddAsync(Pair(server, "nopic.mp4", v.Length, a.Length));
            await Wait(() => Ended(m, job.Id), "no end");
            Check(Job(m, job.Id).Status == "Failed" && Job(m, job.Id).PairStage == 0, "fails in the picture stage");
            Check(server.Gets("/audio.m4a") == 0, "the sound is not fetched while the picture failed");
            server.Plans.Clear(); m.Resume(job.Id); await Wait(() => Ended(m, job.Id), "no end after retry");
            Check(Job(m, job.Id).Status == "Completed", "retry completes: " + Job(m, job.Id).Error);
        }
        finally { Clean(dir); }
    }

    /// <summary>The join fails (the helper tool is not there, then the sound is not a media file): both halves stay, the job names the join, and Resume retries only the join.</summary>
    public static async Task FailedJoinKeepsBothHalvesAndRetries((string Download, string State) p)
    {
        var (server, dir, files, v, a) = Setup("pair-fail-join");
        try
        {
            using var _ = server;
            string id;
            var noTools = new ToolManager(Path.Combine(p.State, "none"), bundleDirectory: Path.Combine(dir, "no-tools"));
            using (var m = Manager(p, noTools))
            {
                var job = await m.AddAsync(Pair(server, "nojoin.mp4", v.Length, a.Length)); id = job.Id;
                await Wait(() => Ended(m, id), "no end");
                var f = Job(m, id); Check(f.Status == "Failed" && f.ErrorCode is DownloadManager.PairToolCode or DownloadManager.PairJoinCode, "fails at the join: " + f.Status + " " + f.ErrorCode + " " + f.Error);
                Check(Directory.GetFiles(PairDir(p.Download, id)).Length == 2, "both halves are kept: " + string.Join(",", Directory.GetFiles(PairDir(p.Download, id)).Select(Path.GetFileName)));
                Check(!File.Exists(Path.Combine(p.Download, "nojoin.mp4")) && !Directory.GetFiles(p.Download).Any(), "no output was published: " + string.Join(",", Directory.GetFiles(p.Download)));
            }
            int gets = server.Hits.Count;
            using (var m = Manager(p, Real(p.State)))
            {
                Check(Job(m, id).Status == "Failed" && Job(m, id).PairStage == 2, "after a restart it is still failed at the join stage");
                m.Resume(id); await Wait(() => Ended(m, id), "no end after retry");
                var done = Job(m, id); Check(done.Status == "Completed", "the retry joins: " + done.Error);
                Check(server.Hits.Count == gets, "the retry fetched nothing: only the join ran");
                var s = Streams(done.FilePath); Check(s.Video && s.Audio && Math.Abs(s.Duration - 6) < 0.25, "joined output has both streams");
                Check(!Directory.Exists(PairDir(p.Download, id)), "halves deleted only now");
            }
            // a sound track that is not media: the real tool refuses, the halves stay
            var bad = new byte[200_000]; new Random(3).NextBytes(bad); server.Add("/bad.m4a", bad);
            var p2 = (Download: Path.Combine(dir, "d2"), State: Path.Combine(dir, "s2"));
            using (var m = Manager(p2, Real(p2.State)))
            {
                var job = await m.AddAsync(new DownloadRequest(server.Url("/v.mp4"), "junk.mp4", Audio: new PairAudio(server.Url("/bad.m4a"))));
                await Wait(() => Ended(m, job.Id), "no end (bad sound)");
                var f = Job(m, job.Id); Check(f.Status == "Failed" && f.ErrorCode == DownloadManager.PairJoinCode, "a sound that cannot be joined fails with the join code: " + f.ErrorCode + " " + f.Error);
                Check(Directory.GetFiles(PairDir(p2.Download, job.Id)).Length == 2 && !File.Exists(Path.Combine(p2.Download, "junk.mp4")), "both halves kept, nothing published");
            }
        }
        finally { Clean(dir); }
    }

    /// <summary>Cancel while the helper tool is joining (a stand-in tool that hangs): Pause is ignored in Processing by design, Remove stops the tool and leaves nothing behind;
    /// closing the program in the middle of a join keeps both halves, and after a restart Resume runs only the join with the real tool.</summary>
    public static async Task CancelDuringJoin((string Download, string State) p)
    {
        var (server, dir, files, v, a) = Setup("pair-cancel-join");
        var log = FakeTool.NewLog(p.State);
        try
        {
            using var _ = server; string id;
            Environment.SetEnvironmentVariable(FakeFfmpeg.ModeVariable, "hang");
            var fake = await FakeTool.Install(p.State);
            using (var m = Manager(p, fake))
            {
                var job = await m.AddAsync(Pair(server, "hang.mp4", v.Length, a.Length));
                await Wait(() => Job(m, job.Id).Status == "Processing" && Job(m, job.Id).PairStage == 2, "the join never started");
                await Wait(() => FakeFfmpeg.ReadLog(log).Count > 0, "the tool never started");
                m.Pause(job.Id); await Task.Delay(100);
                Check(Job(m, job.Id).Status == "Processing", "Pause does not interrupt the join: " + Job(m, job.Id).Status);
                m.Remove(job.Id, deleteFile: false);
                await Wait(() => !Directory.Exists(PairDir(p.Download, job.Id)), "Remove clears the pair folder", 20);
                Check(!m.Jobs.Any() && Directory.GetFileSystemEntries(p.Download).Length == 0, "nothing is left after Remove during the join: " + string.Join(",", Directory.GetFileSystemEntries(p.Download)));
            }
            using (var m = Manager(p, fake))
            {
                var job = await m.AddAsync(Pair(server, "close.mp4", v.Length, a.Length)); id = job.Id;
                await Wait(() => Job(m, id).Status == "Processing" && Job(m, id).PairStage == 2 && FakeFfmpeg.ReadLog(log).Count > 1, "the second join never started");
            } // the manager is closed in the middle of the join
            Environment.SetEnvironmentVariable(FakeFfmpeg.ModeVariable, null);
            using (var m = Manager(p, Real(p.State)))
            {
                var j = Job(m, id); Check(j.Status != "Completed" && j.PairStage == 2, "restart: not finished, still at the join: " + j.Status + "/" + j.PairStage);
                Check(Directory.GetFiles(PairDir(p.Download, id)).Length == 2 && !File.Exists(Path.Combine(p.Download, "close.mp4")), "both halves kept, nothing published");
                int gets = server.Hits.Count;
                if (j.Status != "Queued" && j.Status != "Downloading" && j.Status != "Processing") m.Resume(id);
                await Wait(() => Ended(m, id), "no end");
                var done = Job(m, id); Check(done.Status == "Completed" && server.Hits.Count == gets, "resumed: only the join ran: " + done.Error);
                var s = Streams(done.FilePath); Check(s.Video && s.Audio, "joined output has both streams");
            }
        }
        finally { Environment.SetEnvironmentVariable(FakeFfmpeg.ModeVariable, null); Clean(dir); }
    }

    /// <summary>A half whose server goes silent: the stall check applies to the pair (plain failure text, parts kept) and a recovered host finishes it.</summary>
    public static async Task StallOnAHalf((string Download, string State) p)
    {
        var (server, dir, files, v, a) = Setup("pair-stall");
        try
        {
            using var _ = server; server.Plans["/audio.m4a"] = new() { StallAfter = 5000 };
            using var m = new DownloadManager(p.Download, p.State, new DownloadOptions { Tools = Real(p.State), MaxSegments = 1, MinimumSegmentSize = 65536, RetryCount = 0, AllowLoopbackPair = true, RequestTimeout = TimeSpan.FromSeconds(1), StallBackoff = new[] { 50, 50 }.Select(x => TimeSpan.FromMilliseconds(x)).ToArray() });
            var job = await m.AddAsync(Pair(server, "stall.mp4", v.Length, a.Length));
            await Wait(() => Ended(m, job.Id), "no end");
            var f = Job(m, job.Id); Check(f.Status == "Failed" && f.ErrorCode == DownloadManager.StalledCode && !f.Error!.Contains("canceled", StringComparison.OrdinalIgnoreCase), "the silent sound half fails plainly: " + f.ErrorCode + " " + f.Error);
            Check(Directory.GetFiles(PairDir(p.Download, job.Id), "video.*").Length == 1, "the video half is kept");
            server.Plans.Clear(); m.Resume(job.Id); await Wait(() => Ended(m, job.Id), "no end after recovery");
            Check(Job(m, job.Id).Status == "Completed", "the recovered host finishes the pair: " + Job(m, job.Id).Error);
        }
        finally { Clean(dir); }
    }

    /// <summary>Remove during each stage leaves nothing behind; Start over and Redownload of a finished pair work from the picture again; Change link and mirrors are refused for a pair.</summary>
    public static async Task RemoveStartOverAndRefusals((string Download, string State) p)
    {
        var (server, dir, files, v, a) = Setup("pair-misc");
        try
        {
            using var _ = server; server.Plans["/audio.m4a"] = new() { ChunkDelayMs = 20 };
            using var m = Manager(p, Real(p.State));
            var job = await m.AddAsync(Pair(server, "misc.mp4", v.Length, a.Length));
            Check(!m.SelectMirror(job.Id, server.Url("/v.mp4")), "selecting the original address of a pair is refused from the first moment");
            Check(!m.SelectMirror(job.Id, server.Url("/audio.m4a")), "and the sound address is refused too");
            await Wait(() => Job(m, job.Id).PairStage == 1 && Job(m, job.Id).DownloadedBytes > 20_000, "sound stage");
            // refusals while the pair runs
            var check = await m.CheckLinkAsync(job.Id, server.Url("/v.mp4") + "?x=1");
            Check(check.Verdict == LinkVerdict.Refused, "Change link is refused for a pair: " + check.Verdict + " " + check.Reason);
            Check(!m.SelectMirror(job.Id, server.Url("/v.mp4")), "a mirror cannot be selected for a pair");
            var mirror = await m.AddMirrorAsync(job.Id, server.Url("/v.mp4") + "?m=1"); Check(!mirror.Added, "a mirror cannot be added to a pair: " + mirror.Reason);
            m.Remove(job.Id, deleteFile: false);
            await Wait(() => !Directory.Exists(PairDir(p.Download, job.Id)), "the pair folder is removed with the job", 20);
            Check(!m.Jobs.Any(j => j.Id == job.Id) && Directory.GetFileSystemEntries(p.Download).Length == 0, "nothing is left after Remove: " + string.Join(",", Directory.GetFileSystemEntries(p.Download)));
            // a finished pair, then Redownload
            server.Plans.Clear();
            var again = await m.AddAsync(Pair(server, "again.mp4", v.Length, a.Length));
            await Wait(() => Ended(m, again.Id), "no end"); Check(Job(m, again.Id).Status == "Completed", "second pair completes: " + Job(m, again.Id).Error);
            var offers = Job(m, again.Id); Check(offers.IsPair, "still marked as a pair when finished");
            int before = server.Gets("/audio.m4a"); m.Redownload(again.Id); await Wait(() => Ended(m, again.Id) && server.Gets("/audio.m4a") > before, "no end after Redownload");
            Check(Job(m, again.Id).Status == "Completed" && Streams(Job(m, again.Id).FilePath) is { Video: true, Audio: true }, "Redownload fetches both tracks again and joins them: " + Job(m, again.Id).Error);
        }
        finally { Clean(dir); }
    }

}
