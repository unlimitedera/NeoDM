// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Diagnostics;
using System.Security.Cryptography;
using NDM.Core;

namespace NDM.Tests;

/// <summary>2.1.0 stage S1 engine tests (stalled hosts, resume integrity) against the loopback <see cref="FaultServer"/>.</summary>
internal static partial class V2100Tests
{
    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    private static async Task Wait(Func<bool> condition, string message, int seconds = 40)
    {
        var clock = Stopwatch.StartNew();
        while (!condition()) { if (clock.Elapsed > TimeSpan.FromSeconds(seconds)) throw new TimeoutException(message); await Task.Delay(20); }
    }
    private static DownloadManager Manager((string Download, string State) p, int segments, double timeoutSeconds = 1, int retries = 0, params int[] backoffMs)
        => new(p.Download, p.State, new DownloadOptions
        {
            MaxSegments = segments, MinimumSegmentSize = 65536, RetryCount = retries, RequestTimeout = TimeSpan.FromSeconds(timeoutSeconds),
            StallBackoff = (backoffMs.Length > 0 ? backoffMs : new[] { 50, 50, 50, 50 }).Select(ms => TimeSpan.FromMilliseconds(ms)).ToArray(),
        });
    private static DownloadJob Job(DownloadManager m, string id) => m.Jobs.Single(j => j.Id == id);
    private static bool Ended(DownloadManager m, string id) => Job(m, id).Status is "Failed" or "Completed";
    private static string Hash(byte[] data) => Convert.ToHexString(SHA256.HashData(data));
    private static string HashFile(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
    private static string PartRoot(string folder, string id) => Path.Combine(folder, "." + id + ".ndmpart");

    /// <summary>Item 26: a host that sends fine and then goes silent on every connection. The job waits out the silence, tries again with growing pauses, keeps its parts and, when the host never recovers, fails with the plain sentence (never the raw cancellation text).</summary>
    public static async Task StallFailsPlainly((string Download, string State) p)
    {
        using var server = new FaultServer();
        server.Decide = (i, start) => new FaultPlan { StallAfter = i == 0 ? 300_000 : 1000 }; // after the first silence every answer stalls before the overlap check is done: no progress
        using var m = Manager(p, 1, 1, 0, 30, 60, 90);
        var job = await m.AddAsync(new(server.FileUrl, "stall.bin"));
        await Wait(() => Ended(m, job.Id), "The stalled job never ended");
        var j = Job(m, job.Id);
        Check(j.Status == "Failed", "A host that never recovers ends Failed: " + j.Status);
        Check(j.ErrorCode == DownloadManager.StalledCode && j.ErrorStatus == 1, "The failure names the silence and its length: " + j.ErrorCode + "/" + j.ErrorStatus);
        Check(j.Error == "The server stopped sending data for 1 second." && !j.Error.Contains("canceled", StringComparison.OrdinalIgnoreCase), "Plain text, not the raw cancellation: " + j.Error);
        Check(j.Attempts is { } a && a.Contains("trying again") && a.Contains("try 3 of 3"), "The attempts line records the automatic tries: " + j.Attempts);
        Check(j.DownloadedBytes >= 300_000 && Directory.Exists(PartRoot(p.Download, job.Id)), "The parts are kept: " + j.DownloadedBytes);
        Check(server.Gets.Count(r => r.Start is > 0) == 3, "One new request per automatic try after the first stall: " + string.Join(",", server.Gets.Select(r => r.Start)));
    }

    /// <summary>Item 26: the host recovers after two silences; the download finishes by itself, byte for byte, without using the ordinary retry budget (RetryCount 0).</summary>
    public static async Task StallRecovers((string Download, string State) p)
    {
        using var server = new FaultServer();
        server.Decide = (i, start) => i is 0 or 1 ? new FaultPlan { StallAfter = 200_000 } : null;
        using var m = Manager(p, 1);
        var job = await m.AddAsync(new(server.FileUrl, "recover.bin"));
        await Wait(() => Ended(m, job.Id), "No end");
        var j = Job(m, job.Id);
        Check(j.Status == "Completed", "Completed after the silences: " + j.Status + " " + j.Error);
        Check(HashFile(Path.Combine(p.Download, "recover.bin")) == Hash(server.Payload), "The file is exact");
        var starts = server.Gets.Where(r => r.Start is > 0).Select(r => r.Start!.Value).ToArray();
        Check(starts.Length >= 2 && starts.All(s => s > 0), "Resumed inside the file, not from zero: " + string.Join(" ; ", server.Gets.Select(r => r.Index + ":" + r.Start + "-" + r.End + " " + r.Status + " sent " + r.BodyBytes)));
    }

    /// <summary>Item 26: with many connections, repeated silences step the connection count down for the host and remember it; the idle connection rows say why.</summary>
    public static async Task StallStepsDownAndSaysWhy((string Download, string State) p)
    {
        using var server = new FaultServer(4 * 1024 * 1024);
        var clock = Stopwatch.StartNew(); // every connection goes silent for the first 3.5 s: two stalls in a row, then the host recovers
        server.Decide = (i, start) => clock.Elapsed < TimeSpan.FromSeconds(3.5) ? new FaultPlan { StallAfter = 80_000 } : null;
        using var m = Manager(p, 8, 1, 0, 1500, 1500, 1500, 1500);
        var job = await m.AddAsync(new(server.FileUrl, "many.bin"));
        string? reason = null;
        await Wait(() => { reason ??= Job(m, job.Id).Segments.FirstOrDefault(s => !s.IsActive && s.Reason == "stalled")?.Reason; return Ended(m, job.Id); }, "No end", 90);
        var j = Job(m, job.Id);
        Check(j.Status == "Completed", "Completed: " + j.Status + " " + j.Error + " " + j.Attempts);
        Check(reason == "stalled", "An idle connection reports why it stopped: " + reason);
        Check(j.ConnectionLimit < 8, "The connection count stepped down: " + j.ConnectionLimit + " " + j.Attempts);
        Check(j.Attempts is { } a && a.Contains("connections 8 to"), "The trail names the step: " + j.Attempts);
        var second = await m.AddAsync(new(server.FileUrl, "many-2.bin"));
        await Wait(() => Ended(m, second.Id), "Second job did not end");
        Check(Job(m, second.Id).ConnectionLimit < 8, "The host's lower count is remembered for the next download: " + Job(m, second.Id).ConnectionLimit);
    }

    /// <summary>Item 26: a slow host that keeps sending is not a stall; a dropped connection is not either (the ordinary retry applies).</summary>
    public static async Task SlowAndDroppedAreNotStalls((string Download, string State) p)
    {
        using var server = new FaultServer(400_000);
        server.Decide = (i, start) => i == 0 ? new FaultPlan { ThrottleAfter = 300_000, ThrottleBytesPerSecond = 40_000 } : null;
        using (var m = Manager(p, 1, 1))
        {
            var a = await m.AddAsync(new(server.FileUrl, "slow.bin"));
            await Wait(() => Ended(m, a.Id), "slow");
            Check(Job(m, a.Id).Status == "Completed" && Job(m, a.Id).Attempts?.Contains("No data") != true, "A throttled host that keeps sending is not a stall: " + Job(m, a.Id).Error + Job(m, a.Id).Attempts);
        }
        using var server2 = new FaultServer(400_000);
        server2.Decide = (i, start) => i == 0 ? new FaultPlan { DropAfter = 150_000 } : null;
        using var m2 = Manager(p, 1, 1, 2);
        var b = await m2.AddAsync(new(server2.FileUrl, "drop.bin"));
        await Wait(() => Ended(m2, b.Id), "drop");
        Check(Job(m2, b.Id).Status == "Completed" && HashFile(Path.Combine(p.Download, "drop.bin")) == Hash(server2.Payload), "A dropped connection resumes through the ordinary retry");
        Check(Job(m2, b.Id).Attempts?.Contains("No data") != true, "A drop is not reported as silence");
    }

    private static async Task<(DownloadManager M, string Id)> FailedAt(FaultServer server, (string Download, string State) p, string name, long at, long? flip = null)
    {
        server.Decide = (i, start) => i == 0 ? new FaultPlan { DropAfter = at, FlipAt = flip } : null;
        var m = Manager(p, 1, 2, 0);
        var job = await m.AddAsync(new(server.FileUrl, name));
        await Wait(() => Ended(m, job.Id), "first run");
        Check(Job(m, job.Id).Status == "Failed" && Job(m, job.Id).DownloadedBytes == at, "The first run stops with the parts kept at " + at + ": " + Job(m, job.Id).Status + " " + Job(m, job.Id).DownloadedBytes);
        server.Decide = null;
        return (m, job.Id);
    }

    /// <summary>Item 31: an unchanged file resumes after comparing the last 64 KB with the server; the request starts 64 KB early and carries If-Range with the stored validator.</summary>
    public static async Task ResumeChecksOverlap((string Download, string State) p)
    {
        using var server = new FaultServer();
        var (m, id) = await FailedAt(server, p, "resume.bin", 1_200_000);
        using (m)
        {
            m.Resume(id);
            await Wait(() => Ended(m, id), "resume");
            Check(Job(m, id).Status == "Completed" && HashFile(Path.Combine(p.Download, "resume.bin")) == Hash(server.Payload), "Resume finishes the exact file");
            var resumed = server.Gets.Where(r => r.Start is > 0).ToArray();
            Check(resumed.Length == 1 && resumed[0].Start == 1_200_000 - DownloadManager.OverlapBytes, "The resume request starts 64 KB before the saved end: " + string.Join(",", resumed.Select(r => r.Start)));
            Check(resumed[0].IfRange == "\"v1\"", "If-Range carries the stored ETag: " + resumed[0].IfRange);
            Check(Job(m, id).NoticeCode is null, "No mismatch note when the bytes match");
        }
    }

    /// <summary>Item 31: one flipped byte inside the overlap: the part is fetched again from its start, with a plain note; the final file is exact.</summary>
    public static async Task FlippedByteRefetchesPart((string Download, string State) p)
    {
        using var server = new FaultServer();
        var (m, id) = await FailedAt(server, p, "flip.bin", 1_200_000, 1_199_900);
        using (m)
        {
            m.Resume(id);
            await Wait(() => Ended(m, id), "resume");
            var j = Job(m, id);
            Check(j.Status == "Completed" && HashFile(Path.Combine(p.Download, "flip.bin")) == Hash(server.Payload), "The corrupt part was replaced: " + j.Status + " " + j.Error);
            Check(j.NoticeCode == "part-mismatch" && j.NoticeNumber == 1 && j.Notice == "Part 1 did not match the server, fetching it again.", "Plain details line: " + j.Notice);
            Check(server.Gets.Any(r => r.Start == 0 && r.End == server.Payload.Length - 1 && r.Index > 1), "The part was fetched again from its start");
        }
    }

    /// <summary>Item 31: a flipped byte in one part leaves the other parts alone (two connections, only the damaged part starts over).</summary>
    public static async Task OnlyDamagedPartIsFetchedAgain((string Download, string State) p)
    {
        using var server = new FaultServer(2 * 1024 * 1024);
        var drops = 0;
        server.Decide = (i, start) => Interlocked.Increment(ref drops) <= 2 ? new FaultPlan { DropAfter = 600_000, FlipAt = start == 0 ? 590_000 : null } : null;
        using var m = Manager(p, 2, 2, 0);
        var job = await m.AddAsync(new(server.FileUrl, "two.bin"));
        await Wait(() => Ended(m, job.Id), "first run");
        Check(Job(m, job.Id).Status == "Failed", "First run fails: " + Job(m, job.Id).Status);
        server.Decide = null;
        var seenBefore = server.Gets.Count();
        m.Resume(job.Id);
        await Wait(() => Ended(m, job.Id), "resume");
        var j = Job(m, job.Id);
        Check(j.Status == "Completed" && HashFile(Path.Combine(p.Download, "two.bin")) == Hash(server.Payload), "Exact file after the repair: " + j.Status + " " + j.Error);
        Check(j.NoticeCode == "part-mismatch", "The damaged part is named");
        var after = server.Gets.Skip(seenBefore).ToArray();
        Check(after.Any(r => r.Start == 0) && after.Any(r => r.Start is > 1_048_576 and < 1_048_576 + 600_000), "Part 1 starts over and part 2 continues inside: " + string.Join(",", after.Select(r => r.Start)));
    }

    /// <summary>Item 31: the ETag changed while the job was stopped: with bytes on disk nothing restarts silently; the job stops with the plain code, the parts stay, and only an explicit StartOver replaces them.</summary>
    public static async Task ChangedEtagAsksBeforeRestart((string Download, string State) p)
    {
        using var server = new FaultServer();
        var (m, id) = await FailedAt(server, p, "changed.bin", 1_200_000);
        using (m)
        {
            var before = server.Gets.Count();
            server.ETag = "\"v2\"";
            m.Resume(id);
            await Wait(() => Ended(m, id), "second run");
            var j = Job(m, id);
            Check(j.Status == "Failed" && j.ErrorCode == DownloadManager.FileChangedCode, "Stops and asks: " + j.Status + " " + j.ErrorCode);
            Check(j.DownloadedBytes == 1_200_000 && Directory.Exists(PartRoot(p.Download, id)), "The parts are kept: " + j.DownloadedBytes);
            Check(server.Gets.Count() - before == 1, "Only the probe was sent, no body was fetched: " + (server.Gets.Count() - before));
            m.StartOver(id);
            await Wait(() => Ended(m, id), "after start over");
            Check(Job(m, id).Status == "Completed" && HashFile(Path.Combine(p.Download, "changed.bin")) == Hash(server.Payload), "After the user agrees the file downloads from byte 0");
        }
    }

    /// <summary>Item 31: a 200 where a partial answer was asked for (the file changed between the probe and the request) stops the job with bytes on disk instead of restarting it.</summary>
    public static async Task Plain200InsteadOf206Asks((string Download, string State) p)
    {
        using var server = new FaultServer();
        var (m, id) = await FailedAt(server, p, "plain200.bin", 1_000_000);
        using (m)
        {
            server.Decide = (i, start) => start > 0 ? new FaultPlan { Ignore206 = true } : null;
            m.Resume(id);
            await Wait(() => Ended(m, id), "second run");
            var j = Job(m, id);
            Check(j.Status == "Failed" && j.ErrorCode == DownloadManager.FileChangedCode, "A 200 for a ranged request means changed: " + j.Status + " " + j.ErrorCode + " " + j.Error);
            Check(j.DownloadedBytes == 1_000_000, "Nothing was thrown away: " + j.DownloadedBytes);
            Check(server.Gets.Count(r => r.Start > 0 && r.Status == 200) == 1, "The 200 was not retried: " + string.Join(" ; ", server.Gets.Select(r => r.Index + ":" + r.Start + "-" + r.End + " " + r.Status + " sent " + r.BodyBytes)));
        }
    }

    /// <summary>The fixture server itself: a plain answer, a ranged answer and an If-Range miss.</summary>
    public static async Task FaultServerSelfCheck()
    {
        using var server = new FaultServer(100_000);
        using var http = new HttpClient();
        var whole = await http.GetByteArrayAsync(server.FileUrl);
        Check(whole.AsSpan().SequenceEqual(server.Payload), "Whole file");
        var ranged = new HttpRequestMessage(HttpMethod.Get, server.FileUrl); ranged.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(10, 19);
        var r1 = await http.SendAsync(ranged);
        Check((int)r1.StatusCode == 206 && (await r1.Content.ReadAsByteArrayAsync()).Length == 10, "206 slice");
        var miss = new HttpRequestMessage(HttpMethod.Get, server.FileUrl); miss.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(10, 19); miss.Headers.TryAddWithoutValidation("If-Range", "\"other\"");
        Check((int)(await http.SendAsync(miss)).StatusCode == 200, "If-Range miss answers 200");
    }
}
