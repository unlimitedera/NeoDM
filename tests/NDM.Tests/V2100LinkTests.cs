// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Security.Cryptography;
using NDM.Core;

namespace NDM.Tests;

/// <summary>2.1.0 stage S2 (item 29): changing the link of an existing HTTP download. Every case runs against loopback fixture servers (two or more hosts serving the same, a bigger, a range-less
/// or a tampered file).</summary>
internal static partial class V2100Tests
{
    private static string PartsFingerprint(string downloadFolder, string id)
    {
        var root = PartRoot(downloadFolder, id);
        if (!Directory.Exists(root)) return "none";
        return string.Join("|", Directory.GetFiles(root, "*", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal).Select(f => Path.GetRelativePath(root, f) + ":" + new FileInfo(f).Length + ":" + HashFile(f)));
    }

    /// <summary>Same file on another host: checked as the same, the saved parts are kept, the new host is asked only from the saved offset (less the 64 KB overlap), the final hash matches, the old address is in the history and can be switched back to; the history survives a restart.</summary>
    public static async Task ChangeLinkSameFileResumes((string Download, string State) p)
    {
        using var a = new FaultServer(); using var b = new FaultServer();
        var (m, id) = await FailedAt(a, p, "file.bin", 1_200_000);
        var oldUrl = a.FileUrl;
        using (m)
        {
            var parts = PartsFingerprint(p.Download, id);
            var check = await m.CheckLinkAsync(id, b.FileUrl);
            Check(check.Verdict == LinkVerdict.Same && check.ValidatorMatched && check.SamplesChecked >= 1 && check.Warnings.Count == 0, "Same file: verdict " + check.Verdict + " " + check.Reason + " samples " + check.SamplesChecked + " warnings " + string.Join(",", check.Warnings));
            Check(PartsFingerprint(p.Download, id) == parts && Job(m, id).Url == oldUrl, "A check changes nothing");
            await m.ApplyLinkAsync(id, check);
            await Wait(() => Ended(m, id), "resume on the new host");
            var j = Job(m, id);
            Check(j.Status == "Completed" && HashFile(Path.Combine(p.Download, "file.bin")) == Hash(a.Payload), "The file is complete and exact: " + j.Status + " " + j.Error);
            Check(j.Url == b.FileUrl && j.LinkHistory.SequenceEqual(new[] { oldUrl }), "The job has the new address and the old one in its history: " + string.Join(",", j.LinkHistory));
            Check(!b.Gets.Any(r => r.Start == 0 && r.End == b.Payload.Length - 1) && b.Gets.Any(r => r.Start == 1_200_000 - DownloadManager.OverlapBytes), "The new host was asked from the saved end (less the overlap), not from 0: " + string.Join(";", b.Gets.Select(r => r.Start + "-" + r.End)));
            Check(a.Gets.Count() <= 3, "The old host was not asked for the rest");
        }
        // history is saved with the job
        using var again = Manager(p, 1, 2, 0);
        Check(Job(again, id).LinkHistory.SequenceEqual(new[] { oldUrl }), "The link history survives a restart");
    }

    /// <summary>Switching back to an earlier address goes through the same check and puts the current address into the history.</summary>
    public static async Task ChangeLinkSwitchBack((string Download, string State) p)
    {
        using var a = new FaultServer(); using var b = new FaultServer();
        var (m, id) = await FailedAt(a, p, "file.bin", 900_000);
        using (m)
        {
            await m.ApplyLinkAsync(id, await m.CheckLinkAsync(id, b.FileUrl), resume: false);
            Check(Job(m, id).Url == b.FileUrl && Job(m, id).Status == "Paused", "Changed and paused (no resume asked)");
            var back = await m.CheckLinkAsync(id, a.FileUrl);
            Check(back.Verdict == LinkVerdict.Same, "The old address checks as the same file: " + back.Verdict + " " + back.Reason);
            await m.ApplyLinkAsync(id, back, resume: false);
            Check(Job(m, id).Url == a.FileUrl && Job(m, id).LinkHistory.SequenceEqual(new[] { b.FileUrl }), "Switched back; the other address is the history now: " + string.Join(",", Job(m, id).LinkHistory));
            m.Resume(id); await Wait(() => Ended(m, id), "finish");
            Check(HashFile(Path.Combine(p.Download, "file.bin")) == Hash(a.Payload), "The exact file after switching back");
        }
    }

    /// <summary>A different size or a host without byte ranges is refused with a reason, and no part, address or state is touched.</summary>
    public static async Task ChangeLinkRefusesSizeAndRanges((string Download, string State) p)
    {
        using var a = new FaultServer(); using var bigger = new FaultServer(3 * 1024 * 1024 + 4096); using var noRanges = new FaultServer { NoRanges = true };
        var (m, id) = await FailedAt(a, p, "refuse.bin", 1_000_000);
        using (m)
        {
            var parts = PartsFingerprint(p.Download, id); var url = Job(m, id).Url;
            var size = await m.CheckLinkAsync(id, bigger.FileUrl);
            Check(size.Verdict == LinkVerdict.Refused && size.Reason == LinkReasons.Size && size.OldSize == a.Payload.Length && size.NewSize == bigger.Payload.Length, "Different size is refused: " + size.Verdict + " " + size.Reason);
            var ranges = await m.CheckLinkAsync(id, noRanges.FileUrl);
            Check(ranges.Verdict == LinkVerdict.Refused && ranges.Reason == LinkReasons.Ranges, "No byte ranges is refused: " + ranges.Verdict + " " + ranges.Reason);
            var bad = await m.CheckLinkAsync(id, "ftp://example.invalid/x.bin");
            Check(bad.Verdict == LinkVerdict.Refused && bad.Reason == LinkReasons.Invalid, "Only http and https: " + bad.Reason);
            var same = await m.CheckLinkAsync(id, url);
            Check(same.Verdict == LinkVerdict.Refused && same.Reason == LinkReasons.SameAddress, "The same address is not a change: " + same.Reason);
            var missing = await m.CheckLinkAsync(id, a.BaseUrl + "/gone.bin");
            Check(missing.Verdict == LinkVerdict.Refused && missing.Reason == LinkReasons.Http && missing.HttpStatus == 404, "A 404 is refused with the status: " + missing.Reason + " " + missing.HttpStatus);
            var threw = false; try { await m.ApplyLinkAsync(id, size); } catch (InvalidOperationException) { threw = true; }
            Check(threw, "A refused check cannot be applied");
            Check(PartsFingerprint(p.Download, id) == parts && Job(m, id).Url == url && Job(m, id).LinkHistory.Count == 0 && Job(m, id).DownloadedBytes == 1_000_000, "Parts, address and progress are untouched after every refusal");
        }
    }

    /// <summary>Same size, different bytes: caught by comparing the saved parts with the new host; a difference beyond the saved bytes is caught by a published checksum and otherwise only warned about (needs a confirmation).</summary>
    public static async Task ChangeLinkWrongContent((string Download, string State) p)
    {
        using var a = new FaultServer(); a.DigestBase64 = Convert.ToBase64String(SHA256.HashData(a.Payload));
        using var inSaved = new FaultServer(); inSaved.Payload[1_190_000] ^= 0x55; inSaved.ETag = "\"other1\"";
        using var beyond = new FaultServer(); beyond.Payload[2_500_000] ^= 0x55; beyond.ETag = "\"other2\"";
        using var beyondSigned = new FaultServer(); beyondSigned.Payload[2_500_000] ^= 0x55; beyondSigned.ETag = "\"other3\""; beyondSigned.DigestBase64 = Convert.ToBase64String(SHA256.HashData(beyondSigned.Payload));
        using var sameSigned = new FaultServer(); sameSigned.ETag = "\"other4\""; sameSigned.DigestBase64 = a.DigestBase64;
        var (m, id) = await FailedAt(a, p, "file.bin", 1_200_000);
        using (m)
        {
            var parts = PartsFingerprint(p.Download, id);
            var sampled = await m.CheckLinkAsync(id, inSaved.FileUrl);
            Check(sampled.Verdict == LinkVerdict.Refused && sampled.Reason == LinkReasons.Content, "Different bytes in the saved range are refused: " + sampled.Verdict + " " + sampled.Reason);
            var signed = await m.CheckLinkAsync(id, beyondSigned.FileUrl);
            Check(signed.Verdict == LinkVerdict.Refused && signed.Reason == LinkReasons.Checksum, "A published checksum that differs is refused: " + signed.Verdict + " " + signed.Reason);
            var warned = await m.CheckLinkAsync(id, beyond.FileUrl);
            Check(warned.Verdict == LinkVerdict.Unproven && warned.Warnings.Contains(LinkWarnings.NoProof) && warned.SamplesChecked >= 1 && !warned.ChecksumMatched && !warned.ValidatorMatched, "Beyond the saved bytes with no checksum: warned, not proven: " + warned.Verdict + " " + string.Join(",", warned.Warnings));
            var threw = false; try { await m.ApplyLinkAsync(id, warned); } catch (InvalidOperationException) { threw = true; }
            Check(threw && Job(m, id).Url == a.FileUrl, "An unproven check is not applied without a confirmation");
            Check(PartsFingerprint(p.Download, id) == parts, "No refusal or warning touched a part");
            var proven = await m.CheckLinkAsync(id, sameSigned.FileUrl);
            Check(proven.Verdict == LinkVerdict.Same && proven.ChecksumMatched && !proven.ValidatorMatched, "A matching published checksum proves the file even when the ETag differs: " + proven.Verdict + " " + proven.Reason + " " + string.Join(",", proven.Warnings));
            await m.ApplyLinkAsync(id, proven);
            await Wait(() => Ended(m, id), "finish on the signed host");
            Check(Job(m, id).Status == "Completed" && HashFile(Path.Combine(p.Download, "file.bin")) == Hash(a.Payload), "Resumed on top of the old parts: exact file");
        }
    }

    /// <summary>A confirmed unproven address is used (the person decided); a different file name warns even when the ETag matches.</summary>
    public static async Task ChangeLinkConfirmAndNameWarning((string Download, string State) p)
    {
        using var a = new FaultServer(); using var b = new FaultServer(); b.ETag = "\"unrelated\"";
        var (m, id) = await FailedAt(a, p, "movie.bin", 800_000);
        using (m)
        {
            var check = await m.CheckLinkAsync(id, b.FileUrl);
            Check(check.Verdict == LinkVerdict.Unproven && check.Warnings.Contains(LinkWarnings.NoProof) && check.Warnings.Contains(LinkWarnings.Validator) && check.Warnings.Contains(LinkWarnings.Name), "Different ETag and different name: all three warnings: " + string.Join(",", check.Warnings));
            await m.ApplyLinkAsync(id, check, confirmed: true);
            await Wait(() => Ended(m, id), "finish after confirmation");
            Check(Job(m, id).Status == "Completed" && Job(m, id).Url == b.FileUrl && HashFile(Path.Combine(p.Download, "movie.bin")) == Hash(a.Payload), "The confirmed address was used and the file is exact: " + Job(m, id).Status + " " + Job(m, id).Error);
        }
        using var c = new FaultServer();
        Directory.CreateDirectory(p.Download + "2"); Directory.CreateDirectory(p.State + "2");
        var (m2, id2) = await FailedAt(c, (p.Download + "2", p.State + "2"), "report.zip", 500_000);
        using (m2)
        {
            using var d = new FaultServer();
            var named = await m2.CheckLinkAsync(id2, d.FileUrl);
            Check(named.Verdict == LinkVerdict.Unproven && named.ValidatorMatched && named.Warnings.SequenceEqual(new[] { LinkWarnings.Name }), "Same ETag but another name and kind of file: still asks: " + named.Verdict + " " + string.Join(",", named.Warnings));
        }
    }

    /// <summary>A running download is stopped by the change, keeps its parts and goes on from the new address.</summary>
    public static async Task ChangeLinkWhileRunning((string Download, string State) p)
    {
        using var a = new FaultServer(); using var b = new FaultServer();
        a.Decide = (i, start) => new FaultPlan { ThrottleAfter = 400_000, ThrottleBytesPerSecond = 60_000 };
        using var m = Manager(p, 1, 5, 0);
        var job = await m.AddAsync(new(a.FileUrl, "file.bin"));
        await Wait(() => Job(m, job.Id).DownloadedBytes >= 450_000, "some bytes saved");
        var check = await m.CheckLinkAsync(job.Id, b.FileUrl);
        Check(check.Verdict == LinkVerdict.Same && check.SamplesChecked >= 1, "A running download is checked against what is saved so far: " + check.Verdict + " " + check.Reason);
        await m.ApplyLinkAsync(job.Id, check);
        await Wait(() => Ended(m, job.Id), "finish on the new host");
        Check(Job(m, job.Id).Status == "Completed" && HashFile(Path.Combine(p.Download, "file.bin")) == Hash(a.Payload), "Exact file after a change while running: " + Job(m, job.Id).Status + " " + Job(m, job.Id).Error);
        Check(!b.Gets.Any(r => r.Start == 0 && r.End == b.Payload.Length - 1), "The new host never sent the file from the start");
    }

    /// <summary>A finished download has no address to change.</summary>
    public static async Task ChangeLinkKindsAndEmpty((string Download, string State) p)
    {
        using var a = new FaultServer(); using var b = new FaultServer();
        using var m = Manager(p, 1, 5, 0);
        var done = await m.AddAsync(new(a.FileUrl, "done.bin"));
        await Wait(() => Ended(m, done.Id), "complete");
        var finished = await m.CheckLinkAsync(done.Id, b.FileUrl);
        Check(finished.Verdict == LinkVerdict.Refused && finished.Reason == LinkReasons.Kind, "A finished download has no address to change: " + finished.Reason);
    }
}
