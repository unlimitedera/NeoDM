// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Net;
using System.Net.Http.Headers;

namespace NDM.Core;

/// <summary>2.1.0: the answer of <see cref="DownloadManager.CheckLinkAsync"/>. Same = the new address serves the file the saved parts belong to; Unproven = nothing is wrong but it cannot be shown
/// (the person confirms); Refused = it is clearly not the same file or cannot be resumed (nothing was touched).</summary>
public enum LinkVerdict { Same, Unproven, Refused }

/// <summary>Why a new address was refused (<see cref="LinkCheck.Reason"/>).</summary>
public static class LinkReasons
{
    public const string Invalid = "invalid", Kind = "kind", SameAddress = "same-address", Size = "size", Ranges = "ranges", Unreachable = "unreachable", Http = "http", Content = "content", Checksum = "checksum", Changed = "changed";
}

/// <summary>What a check could not prove (<see cref="LinkCheck.Warnings"/>).</summary>
public static class LinkWarnings
{
    /// <summary>No published checksum and no matching ETag or Last-Modified: nothing shows that both addresses serve the same file.</summary>
    public const string NoProof = "no-proof";
    /// <summary>The new address gives the file another name (or another kind of file).</summary>
    public const string Name = "name";
    /// <summary>The server's validators (ETag or Last-Modified) differ from the saved ones.</summary>
    public const string Validator = "validator";
}

/// <summary>Result of checking a new address for an existing download. Nothing is changed by a check.</summary>
public sealed class LinkCheck
{
    public LinkVerdict Verdict { get; init; }
    /// <summary>For a refusal: one of <see cref="LinkReasons"/>.</summary>
    public string? Reason { get; init; }
    /// <summary>For <see cref="LinkReasons.Http"/>: the status the server answered with.</summary>
    public int? HttpStatus { get; init; }
    public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();
    public long OldSize { get; init; }
    public long NewSize { get; init; }
    public string? OldName { get; init; }
    public string? NewName { get; init; }
    /// <summary>How many stretches of the saved parts were compared with the same bytes from the new address (all equal when the verdict is not Refused).</summary>
    public int SamplesChecked { get; init; }
    public bool ChecksumMatched { get; init; }
    public bool ValidatorMatched { get; init; }
    /// <summary>No byte is saved yet, so nothing can be lost by changing the address.</summary>
    public bool NothingSaved { get; init; }
    public string JobId { get; init; } = "";
    public string Url { get; init; } = "";
    internal DownloadRequest? Request { get; init; }
    internal string? ETag { get; init; }
    internal DateTimeOffset? Modified { get; init; }
}

public sealed partial class DownloadManager
{
    /// <summary>Most earlier addresses a download remembers.</summary>
    public const int MaxLinkHistory = 10;
    private const int MaxLinkSamples = 3;

    /// <summary>Checks that <paramref name="newUrl"/> serves the same file as the saved parts of a plain HTTP download: same size, byte ranges that the engine can use, a similar file name, a matching
    /// published checksum or ETag/Last-Modified, and the last stretch of the saved parts compared with the same bytes from the new address. Cookie, Referer and the other request details of the old address
    /// are kept unless <paramref name="referer"/> is given. Nothing is changed and no part is touched.</summary>
    public async Task<LinkCheck> CheckLinkAsync(string id, string newUrl, string? referer = null, CancellationToken cancellation = default)
    {
        DownloadRequest updated; long oldTotal; string? oldETag; DateTimeOffset? oldModified; string oldName; ExpectedHash? oldHash; bool nothingSaved;
        (int Part, long At, int Count, string File, long Start)[] samples;
        Work probeWork;
        lock (gate)
        {
            ThrowIfDisposed();
            var w = Find(id);
            LinkCheck Refuse(string reason) => new() { Verdict = LinkVerdict.Refused, Reason = reason, JobId = id, Url = newUrl, OldSize = w.Total, OldName = w.Job.FileName };
            if (w.Job.Status is "Completed" or "Processing" || FtpAddress.IsFtpScheme(w.Request.Url) || w.Request.Youtube is not null || w.Request.StreamKind != StreamKind.None || w.Job.Stream != StreamKind.None || w.Request.Audio is not null) return Refuse(LinkReasons.Kind); // 2.1.0: a video + sound pair has two addresses
            newUrl = (newUrl ?? "").Trim();
            if (!Uri.TryCreate(newUrl, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") || newUrl.Length > RefreshLink.MaxAddress || newUrl.Any(char.IsControl)) return Refuse(LinkReasons.Invalid);
            updated = w.Request with { Url = newUrl, Referer = string.IsNullOrWhiteSpace(referer) ? w.Request.Referer : referer.Trim() };
            try { ValidateRequest(updated); } catch (ArgumentException) { return Refuse(LinkReasons.Invalid); }
            if (Uri.TryCreate(w.Request.Url, UriKind.Absolute, out var current) && current.AbsoluteUri == uri.AbsoluteUri) return Refuse(LinkReasons.SameAddress);
            oldTotal = w.Total; oldETag = w.ETag; oldModified = w.Modified; oldName = w.Job.FileName; oldHash = w.Expected;
            var saved = ValidSegments(w) ? w.Segments.Where(s => s.Done > 0 && s.PartId is not null).OrderByDescending(s => s.Done).Take(MaxLinkSamples).ToArray() : Array.Empty<Segment>();
            nothingSaved = w.Segments.Sum(s => s.Done) == 0;
            samples = saved.Select(s => { var n = (int)Math.Min(OverlapBytes, s.Done); return (s.PartId!.Value, s.Start + s.Done - n, n, PartFile(w, s.PartId!.Value), s.Start); }).ToArray();
            probeWork = new Work { Request = updated, Job = new DownloadJob { Id = "check-" + id, Url = newUrl, FileName = w.Job.FileName } };
        }
        LinkCheck Fail(string reason, int? status = null, long newSize = 0, string? newName = null, int checkedSamples = 0) =>
            new() { Verdict = LinkVerdict.Refused, Reason = reason, HttpStatus = status, JobId = id, Url = newUrl, OldSize = oldTotal, NewSize = newSize, OldName = oldName, NewName = newName, SamplesChecked = checkedSamples };

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        limit.CancelAfter(TimeSpan.FromTicks(options.RequestTimeout.Ticks * 4));
        Probe probe;
        try { probe = await ProbeAsync(probeWork, limit.Token).ConfigureAwait(false); }
        catch (HttpRequestException ex) { return ex.StatusCode is { } code ? Fail(LinkReasons.Http, (int)code) : Fail(LinkReasons.Unreachable); }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or OperationCanceledException && !cancellation.IsCancellationRequested) { return Fail(LinkReasons.Unreachable); }
        try
        {
            var newName = FileNameResolver.Resolve(new Uri(updated.Url), null, null, probe.Description).Name;
            if (oldTotal > 0 && probe.Length != oldTotal) return Fail(LinkReasons.Size, null, probe.Length, newName);
            if (!probe.Ranges) return Fail(LinkReasons.Ranges, null, probe.Length, newName);
            // A published checksum of the new address against the one the old address gave.
            var newDigest = probe.Extras is { } extras ? DigestHeader.Parse(extras.Digests, extras.Reprs) : null;
            if (newDigest is not null && probe.Extras?.FirstByte is { } first && DigestHeader.DescribesOnlyThisByte(newDigest, first)) newDigest = null;
            bool checksum = false;
            if (newDigest is not null && oldHash is not null && string.Equals(newDigest.Algorithm, oldHash.Algorithm, StringComparison.OrdinalIgnoreCase))
            {
                if (!string.Equals(newDigest.Hex, oldHash.Hex, StringComparison.OrdinalIgnoreCase)) return Fail(LinkReasons.Checksum, null, probe.Length, newName);
                checksum = true;
            }
            // The last stretch of what is saved, compared with the same bytes from the new address.
            var done = 0;
            foreach (var (part, at, count, file, start) in samples)
            {
                var onDisk = ReadSample(file, at - start, count);
                if (onDisk is null) continue; // the part file is shorter than the bookkeeping says: it is repaired by the normal resume, nothing to compare
                using var request = BuildMessage(HttpMethod.Get, updated, CurrentVariant(probeWork) with { NoRange = false });
                request.Headers.Range = new RangeHeaderValue(at, at + count - 1);
                using var response = await SendAsync(request, limit.Token).ConfigureAwait(false);
                if (response.StatusCode != HttpStatusCode.PartialContent)
                    return response.IsSuccessStatusCode ? Fail(LinkReasons.Ranges, null, probe.Length, newName, done) : Fail(LinkReasons.Http, (int)response.StatusCode, probe.Length, newName, done);
                var range = response.Content.Headers.ContentRange;
                if (range?.Unit != "bytes" || range.From != at || range.To != at + count - 1 || range.Length != oldTotal || response.Content.Headers.ContentEncoding.Any(e => !e.Equals("identity", StringComparison.OrdinalIgnoreCase)))
                    return Fail(LinkReasons.Ranges, null, probe.Length, newName, done);
                var fresh = new byte[count]; var got = 0;
                await using var body = await response.Content.ReadAsStreamAsync(limit.Token).ConfigureAwait(false);
                while (got < count) { var n = await ReadAsync(body, fresh.AsMemory(got, count - got), limit.Token).ConfigureAwait(false); if (n == 0) break; got += n; }
                if (got < count) return Fail(LinkReasons.Unreachable, null, probe.Length, newName, done);
                if (!fresh.AsSpan().SequenceEqual(onDisk)) return Fail(LinkReasons.Content, null, probe.Length, newName, done);
                done++;
            }
            bool validator = (probe.ETag is not null && probe.ETag == oldETag) || (probe.ETag is null && oldETag is null && probe.Modified is not null && probe.Modified == oldModified);
            var warnings = new List<string>();
            bool nameOk = SimilarNames(oldName, newName);
            if (!nameOk) warnings.Add(LinkWarnings.Name);
            if (!checksum && !validator && (oldETag is not null || oldModified is not null) && (probe.ETag != oldETag || probe.Modified != oldModified)) warnings.Add(LinkWarnings.Validator);
            if (!checksum && !validator && !nothingSaved) warnings.Add(LinkWarnings.NoProof);
            var verdict = nameOk && (checksum || validator || nothingSaved) ? LinkVerdict.Same : LinkVerdict.Unproven;
            if (verdict == LinkVerdict.Unproven && warnings.Count == 0) warnings.Add(LinkWarnings.NoProof);
            return new LinkCheck
            {
                Verdict = verdict, Warnings = warnings, JobId = id, Url = updated.Url, OldSize = oldTotal, NewSize = probe.Length, OldName = oldName, NewName = newName, SamplesChecked = done,
                ChecksumMatched = checksum, ValidatorMatched = validator, NothingSaved = nothingSaved, Request = updated, ETag = probe.ETag, Modified = probe.Modified
            };
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidOperationException or OperationCanceledException && !cancellation.IsCancellationRequested) { return Fail(LinkReasons.Unreachable); }
        finally { probe.Open?.Dispose(); }
    }

    private static byte[]? ReadSample(string file, long offsetInPart, int count)
    {
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            if (offsetInPart < 0 || stream.Length < offsetInPart + count) return null;
            stream.Position = offsetInPart;
            var bytes = new byte[count]; var read = 0;
            while (read < count) { var n = stream.Read(bytes, read, count - read); if (n == 0) return null; read += n; }
            return bytes;
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    /// <summary>True when the two file names are the same ignoring case, or have the same extension and mostly the same letters.</summary>
    public static bool SimilarNames(string? a, string? b)
    {
        if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b)) return true; // nothing to compare
        if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) return true;
        var ea = Path.GetExtension(a).TrimStart('.').ToLowerInvariant(); var eb = Path.GetExtension(b).TrimStart('.').ToLowerInvariant();
        if (ea != eb) return false;
        static string Plain(string s) => new(Path.GetFileNameWithoutExtension(s).Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
        string x = Plain(a), y = Plain(b);
        if (x.Length == 0 || y.Length == 0) return true;
        if (x.Contains(y, StringComparison.Ordinal) || y.Contains(x, StringComparison.Ordinal)) return true;
        var d = new int[x.Length + 1, y.Length + 1];
        for (var i = 0; i <= x.Length; i++) d[i, 0] = i;
        for (var j = 0; j <= y.Length; j++) d[0, j] = j;
        for (var i = 1; i <= x.Length; i++) for (var j = 1; j <= y.Length; j++) d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + (x[i - 1] == y[j - 1] ? 0 : 1));
        return 1.0 - (double)d[x.Length, y.Length] / Math.Max(x.Length, y.Length) >= 0.6;
    }

    /// <summary>Puts a checked address on the download: the same job and the same parts, the old address goes into the link history, the job ends up Paused and, with <paramref name="resume"/>, is resumed at once.
    /// An unproven check needs <paramref name="confirmed"/>. A refused check, a check of another download or one made before the size changed is not applied.</summary>
    public async Task ApplyLinkAsync(string id, LinkCheck check, bool confirmed = false, bool resume = true)
    {
        ArgumentNullException.ThrowIfNull(check);
        if (check.Verdict == LinkVerdict.Refused || check.Request is null || check.JobId != id) throw new InvalidOperationException("This address was not accepted.");
        if (check.Verdict == LinkVerdict.Unproven && !confirmed) throw new InvalidOperationException("This address needs to be confirmed first.");
        Task? runner;
        lock (gate)
        {
            ThrowIfDisposed();
            var w = Find(id);
            if (w.Job.Status is "Completed" or "Processing") throw new InvalidOperationException("A finished download has no address to change.");
            if (w.Request.Audio is not null) throw new InvalidOperationException("A video with a separate sound track has two addresses; its address cannot be changed.");
            if (w.Total != check.OldSize) throw new InvalidOperationException("The download changed since the address was checked.");
            w.Job.Status = "Paused"; w.Job.SpeedBytesPerSecond = 0;
            w.Cancellation?.Cancel();
            runner = w.Runner;
        }
        if (runner is not null) await Task.WhenAny(runner, Task.Delay(TimeSpan.FromSeconds(10))).ConfigureAwait(false);
        lock (gate)
        {
            ThrowIfDisposed();
            var w = Find(id);
            if (w.Total != check.OldSize) throw new InvalidOperationException("The download changed since the address was checked.");
            var old = w.Request.Url;
            w.Request = w.Request with { Url = check.Request.Url, Referer = check.Request.Referer };
            w.Job.Url = w.Request.Url; w.Job.Referer = w.Request.Referer; w.ResolvedUrl = null; w.ActiveUrl = null;
            w.ETag = check.ETag; w.Modified = check.Modified; // the saved identity becomes the one the checked address gave, so the resume does not take the move for a changed file
            w.Ladder = new LadderState(default);
            w.History.RemoveAll(h => string.Equals(h, w.Request.Url, StringComparison.Ordinal));
            if (!string.Equals(old, w.Request.Url, StringComparison.Ordinal)) { w.History.RemoveAll(h => string.Equals(h, old, StringComparison.Ordinal)); w.History.Insert(0, old); }
            if (w.History.Count > MaxLinkHistory) w.History.RemoveRange(MaxLinkHistory, w.History.Count - MaxLinkHistory);
            w.Job.Status = "Paused"; w.Job.SpeedBytesPerSecond = 0; w.Job.Error = null; ClearErrorCode(w.Job); w.Job.NoticeCode = null; w.Job.Notice = null; w.Job.NoticeNumber = 0;
            AddTrail(w, "Link changed");
            SaveLocked();
        }
        Notify();
        if (resume) Resume(id);
    }

    /// <summary>The earlier addresses of a download, newest first (without cookies); empty when the address never changed.</summary>
    public IReadOnlyList<string> LinkHistory(string id) { lock (gate) return Find(id).History.ToArray(); }
}
