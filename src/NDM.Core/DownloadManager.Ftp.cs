// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Diagnostics;
using System.Net;

namespace NDM.Core;

public sealed partial class DownloadManager
{
    private static bool IsFtp(Work w) => FtpAddress.IsFtpScheme(w.Request.Url);

    /// <summary>The checked target of a job, with the password kept apart from the address.</summary>
    private static FtpTarget FtpTargetOf(Work w)
    {
        FtpTarget target;
        try { target = FtpAddress.Parse(w.Request.Url); }
        catch (FormatException ex) { throw new FtpException("ftp-protocol", ex.Message, true); }
        return w.Request.Password is { } password ? target with { Password = password } : target;
    }

    private FtpSettings FtpSettingsOf() => new(options.RequestTimeout, options.FtpCertificateCheck);

    private Task<FtpSession> OpenFtpAsync(Work w, FtpTarget target, CancellationToken token) => FtpSession.OpenAsync(target, FtpSettingsOf(), token);

    /// <summary>The first look at an FTP file: size, date and whether the server restarts transfers at an offset. Several connections need both a size and REST.</summary>
    private async Task<Probe> FtpProbeAsync(Work w, CancellationToken token)
    {
        var target = FtpTargetOf(w);
        if (options.Proxy is { IsEnabled: true }) lock (gate) AddTrail(w, "FTP connects directly (the proxy is not used)");
        var clock = Stopwatch.StartNew();
        await using var session = await OpenFtpAsync(w, target, token).ConfigureAwait(false);
        var latency = (int)clock.ElapsedMilliseconds;
        var size = await session.SizeAsync(target.Path, token).ConfigureAwait(false);
        var modified = await session.ModifiedAsync(target.Path, token).ConfigureAwait(false);
        var rest = size is > 0 && await session.SupportsRestAsync(token).ConfigureAwait(false);
        lock (gate)
        {
            w.FtpLength = size;
            w.Job.ServerHost = target.Host; w.Job.ServerLatencyMs = latency; w.Job.ServerViaProxy = false; w.Job.ServerProxy = null; w.Job.ServerAddress = session.RemoteAddress?.ToString(); w.Job.ServerDate = modified;
        }
        return new Probe(rest, size ?? 0, null, modified, target.DisplayUrl, null, null, null, null, Ftp: true);
    }

    /// <summary>One connection for one part of an FTP file: its own login, REST to the part's saved position (less the overlap that is compared first), RETR, and the shared part writer.</summary>
    private async Task<bool> FtpSegmentOnceAsync(Work w, Segment segment, CancellationToken token)
    {
        var target = FtpTargetOf(w);
        var start = segment.Start + segment.Done;
        var overlap = segment.Done > 0 && !segment.Verified ? (int)Math.Min(OverlapBytes, segment.Done) : 0;
        try
        {
            await using var session = await OpenFtpAsync(w, target, token).ConfigureAwait(false);
            using var data = await session.RetrieveAsync(target.Path, start - overlap, token).ConfigureAwait(false);
            return await PumpSegmentAsync(w, segment, data, overlap, false, token).ConfigureAwait(false);
        }
        catch (FtpException busy) when (busy.Refusal && LimitOf(w) > 1)
        {
            throw new SegmentRefusedException(HttpStatusCode.TooManyRequests, options.LadderPause ?? TimeSpan.FromSeconds(1));
        }
        catch (FtpException resume) when (resume.Code == "ftp-resume") { lock (gate) segment.Reason = "range"; throw new RangeRejectedException(); }
    }

    /// <summary>A whole FTP file on one connection: the server cannot restart at an offset or does not tell the size. Written as one part, like a plain download that ignores ranges.</summary>
    private async Task FtpStreamAsync(Work w, CancellationToken token)
    {
        var target = FtpTargetOf(w);
        long? length; lock (gate) length = w.FtpLength;
        lock (gate) { if (w.Segments.Count == 0) w.PartsRoot = null; PreparePartsRoot(w); }
        EnsureDiskSpace(w, length, 0, length);
        var segment = new Segment { PartId = 0, Length = length ?? long.MaxValue, Active = true };
        long nextSpaceCheck = options.SpaceCheckIntervalBytes;
        lock (gate) { w.Segments = new List<Segment> { segment }; w.Total = length ?? 0; w.ETag = null; w.Modified = null; UpdateProgressLocked(w); }
        await using var session = await OpenFtpAsync(w, target, token).ConfigureAwait(false);
        using var data = await session.RetrieveAsync(target.Path, 0, token).ConfigureAwait(false);
        await using var output = new FileStream(PartFile(w, 0), FileMode.Create, FileAccess.Write, FileShare.Read, 1, FileOptions.Asynchronous);
        var buffer = new byte[63488];
        while (true)
        {
            var read = await ReadAsync(data, buffer, token).ConfigureAwait(false);
            if (read == 0) break;
            if (length != null && read > length.Value - segment.Done) throw new IOException("Server exceeded declared content length.");
            await ThrottleAsync(w, read, token).ConfigureAwait(false);
            await output.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
            lock (gate) { segment.Done += read; UpdateProgressLocked(w); }
            if (segment.Done >= nextSpaceCheck) { nextSpaceCheck = segment.Done + options.SpaceCheckIntervalBytes; if (length == null) EnsureDiskSpace(w, null, segment.Done); else EnsureDiskSpace(w, length, segment.Done, length); }
        }
        if (length != null && segment.Done != length) throw new IOException("The server truncated the download.");
        if (length == null)
        {
            // Without a size the closing answer is the only proof that the connection did not simply drop.
            var done = await session.FinishAsync(token).ConfigureAwait(false);
            if (done is not { Positive: true }) throw new IOException("The server ended the transfer early.");
        }
        await output.FlushAsync(token).ConfigureAwait(false);
        lock (gate) { w.Total = segment.Length = segment.Done; UpdateProgressLocked(w); }
    }

    /// <summary>The link check of an FTP address: reachable, the file's size and date; no byte of the file is read.</summary>
    private async Task<LinkCheckResult> CheckFtpAsync(DownloadRequest request, CancellationToken token)
    {
        FtpTarget target;
        try { target = FtpAddress.Parse(request.Url); } catch (FormatException) { return new(LinkAvailability.Unknown, null, null, null, null, false); }
        if (request.Password is { } password) target = target with { Password = password };
        try
        {
            await using var session = await FtpSession.OpenAsync(target, FtpSettingsOf(), token).ConfigureAwait(false);
            var size = await session.SizeAsync(target.Path, token).ConfigureAwait(false);
            var modified = await session.ModifiedAsync(target.Path, token).ConfigureAwait(false);
            return new(LinkAvailability.Online, size, null, target.FileName, null, false, modified);
        }
        catch (FtpException missing) when (missing.Code == "ftp-notfound") { return new(LinkAvailability.Offline, null, null, null, null, false); }
        catch (Exception ex) when (ex is IOException or StalledException || ex is OperationCanceledException && !token.IsCancellationRequested) { return new(LinkAvailability.Unknown, null, null, null, null, false); }
    }
}
