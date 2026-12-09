// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using NDM.Core;

namespace NDM.Tests;

/// <summary>2.1.0 stage S8, item 41 (core part): the finish time and the first start of a download are stamped, saved and restored; queue files from before 2.1.0 load,
/// and old finished jobs take the file's last-write time.</summary>
internal static class V2100DatesTests
{
    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    private static async Task Wait(Func<bool> condition, string message, int seconds = 30)
    {
        var clock = Stopwatch.StartNew();
        while (!condition()) { if (clock.Elapsed > TimeSpan.FromSeconds(seconds)) throw new TimeoutException(message); await Task.Delay(10); }
    }
    private static DownloadManager Manager((string Download, string State) p) => new(p.Download, p.State, new DownloadOptions { MaxSegments = 2, MinimumSegmentSize = 65536, RetryCount = 0 });

    public static async Task CompletedAtIsStampedSavedAndRestored((string Download, string State) p)
    {
        using var server = new FaultServer();
        string id; DateTimeOffset added, started, completed;
        var before = DateTimeOffset.UtcNow;
        using (var m = Manager(p))
        {
            var job = await m.AddAsync(new(server.FileUrl, "dates.bin")); id = job.Id;
            Check(job.CompletedAt is null, "a new download has no finish time");
            await Wait(() => m.Jobs.Single(j => j.Id == id).Status is "Completed" or "Failed", "no end");
            var j = m.Jobs.Single(x => x.Id == id); Check(j.Status == "Completed", "completed: " + j.Error);
            Check(j.AddedAt is { } && j.StartedAt is { } && j.CompletedAt is { }, "added, started and completed are all stamped");
            added = j.AddedAt!.Value; started = j.StartedAt!.Value; completed = j.CompletedAt!.Value;
            Check(added >= before.AddSeconds(-1) && started >= added && completed >= started && completed <= DateTimeOffset.UtcNow.AddSeconds(1), $"the three times are in order and real: {added:O} {started:O} {completed:O}");
        }
        using (var m = Manager(p))
        {
            var j = m.Jobs.Single(x => x.Id == id);
            Check(j.Status == "Completed" && j.AddedAt == added && j.StartedAt == started && j.CompletedAt == completed, $"restored unchanged after a restart: {j.AddedAt:O} {j.StartedAt:O} {j.CompletedAt:O}");
            // pausing, failing or a second load never moves the finish time
            await Task.Delay(30);
        }
        using (var m = Manager(p)) Check(m.Jobs.Single(x => x.Id == id).CompletedAt == completed, "a second restart keeps the same finish time");
        // the saved file carries both new fields
        var text = File.ReadAllText(Path.Combine(p.State, "queue.json"));
        Check(text.Contains("\"CompletedAt\"") && text.Contains("\"StartedAt\""), "queue.json has CompletedAt and StartedAt");
    }

    /// <summary>A job that is not finished has no finish time, and a failed one keeps none; a retry that finishes stamps it then.</summary>
    public static async Task UnfinishedJobsHaveNoFinishTime((string Download, string State) p)
    {
        using var server = new FaultServer();
        server.Decide = (i, start) => new FaultPlan { StallAfter = i == 0 ? 100_000 : 1000 };
        using var m = new DownloadManager(p.Download, p.State, new DownloadOptions { MaxSegments = 1, MinimumSegmentSize = 65536, RetryCount = 0, RequestTimeout = TimeSpan.FromSeconds(1), StallBackoff = new[] { TimeSpan.FromMilliseconds(30) } });
        var job = await m.AddAsync(new(server.FileUrl, "stuck.bin"));
        await Wait(() => m.Jobs.Single(j => j.Id == job.Id).Status is "Failed" or "Completed", "no end");
        var f = m.Jobs.Single(j => j.Id == job.Id);
        Check(f.Status == "Failed" && f.CompletedAt is null && f.StartedAt is not null, "failed: started but never completed: " + f.Status);
        server.Decide = null; m.Resume(job.Id);
        await Wait(() => m.Jobs.Single(j => j.Id == job.Id).Status is "Failed" or "Completed", "no end after retry");
        var d = m.Jobs.Single(j => j.Id == job.Id); Check(d.Status == "Completed" && d.CompletedAt is { } c && c >= d.StartedAt, "the retry stamps the finish time: " + d.Error);
    }

    /// <summary>Queue files from before 2.1.0 have neither field: they load without errors; a finished job takes the file's last-write time, a finished job whose file is gone stays empty, unfinished jobs stay empty.</summary>
    public static async Task OldQueueFilesLoad((string Download, string State) p)
    {
        using var server = new FaultServer(); using var serverB = new FaultServer(); using var serverC = new FaultServer();
        string finished, gone;
        using (var m = Manager(p))
        {
            var a = await m.AddAsync(new(server.FileUrl, "old-finished.bin")); var b = await m.AddAsync(new(serverB.FileUrl, "old-gone.bin"));
            await Wait(() => m.Jobs.All(j => j.Status is "Completed" or "Failed"), "no end: " + string.Join(",", m.Jobs.Select(j => j.Status)));
            Check(m.Jobs.All(j => j.Status == "Completed"), "both complete: " + string.Join(" | ", m.Jobs.Select(j => j.Status + " " + j.Error))); finished = a.Id; gone = b.Id;
            var c = await m.AddPausedAsync(new(serverC.FileUrl, "old-paused.bin")); // paused, never ran
        }
        // strip the new fields as an old version would have written the file, give the file a known date, delete the other file
        var path = Path.Combine(p.State, "queue.json"); var array = JsonNode.Parse(File.ReadAllText(path))!.AsArray();
        foreach (var node in array) { node!.AsObject().Remove("CompletedAt"); node.AsObject().Remove("StartedAt"); node.AsObject().Remove("PairStage"); }
        File.WriteAllText(path, array.ToJsonString());
        var known = new DateTime(2025, 3, 14, 9, 26, 53, DateTimeKind.Utc); File.SetLastWriteTimeUtc(Path.Combine(p.Download, "old-finished.bin"), known);
        File.Delete(Path.Combine(p.Download, "old-gone.bin"));
        using (var m = Manager(p))
        {
            Check(m.Jobs.Count == 3, "all three old entries load: " + m.Jobs.Count);
            var f = m.Jobs.Single(j => j.Id == finished); Check(f.Status == "Completed" && f.CompletedAt == new DateTimeOffset(known), "the finished job takes the file's modified time: " + f.CompletedAt);
            Check(f.StartedAt is null && f.AddedAt is not null, "the start time stays unknown, the added time is kept");
            var g = m.Jobs.Single(j => j.Id == gone); Check(g.Status == "Completed" && g.CompletedAt is null, "the finished job whose file is gone has no finish time: " + g.CompletedAt);
            var q = m.Jobs.Single(j => j.Status == "Paused"); Check(q.CompletedAt is null && q.StartedAt is null, "an unfinished job has neither");
        }
        // after that load the filled time is saved, and a later change of the file's date does not move it
        File.SetLastWriteTimeUtc(Path.Combine(p.Download, "old-finished.bin"), known.AddDays(40));
        using (var m = Manager(p)) Check(m.Jobs.Single(j => j.Id == finished).CompletedAt == new DateTimeOffset(known), "the time found from the file is now saved and stays: " + m.Jobs.Single(j => j.Id == finished).CompletedAt);
    }
}
