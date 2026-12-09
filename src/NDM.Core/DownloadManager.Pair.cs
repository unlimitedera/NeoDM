// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using NDM.Protocol;

namespace NDM.Core;

/// <summary>2.1.0 (item 42): a video-only file and its sound track (a Facebook reel's DASH pair) as ONE job. Each half is an ordinary transfer through the same
/// engine (parts, several connections, the stall and resume checks, Processing), run one after the other: the video first, then the sound. A finished half is
/// kept in a hidden <c>.&lt;id&gt;.ndmpair</c> folder next to the destination, so a failed or paused second half never costs the first one. The last step joins
/// both with the same helper-tool join the stream downloads use (<see cref="FfmpegCommands.MuxTracks"/>, stream copy, faststart) and only after a good join are the
/// two halves deleted. Change link, Refresh link and mirrors are not offered for a pair.</summary>
public sealed partial class DownloadManager
{
    /// <summary>Error code: the two halves were downloaded but could not be joined (helper tool missing or its result refused). Both halves are kept; Resume tries the join again.</summary>
    public const string PairJoinCode = "pair-join";
    /// <summary>Error code: the helper tool that joins the halves is not available.</summary>
    public const string PairToolCode = "pair-tool";
    internal const string PairFolderSuffix = ".ndmpair";

    private sealed class PairJoinException : Exception
    {
        public PairJoinException(string message, bool toolMissing) : base(message) { ToolMissing = toolMissing; }
        public bool ToolMissing { get; }
    }

    private string PairFolder(Work w)
    {
        var dir = Path.GetDirectoryName(w.Job.FilePath);
        return Path.Combine(string.IsNullOrEmpty(dir) ? downloads : dir, "." + w.Job.Id + PairFolderSuffix);
    }

    private void DeletePairFolder(Work w)
    {
        if (w.Request.Audio is null && w.PairVideoFile is null) return;
        var folder = PairFolder(w);
        for (int attempt = 0; attempt < 5; attempt++)
        {
            if (TryDeleteTree(folder)) return;
            Thread.Sleep(40 * (attempt + 1));
        }
        RememberPending(new[] { folder });
    }

    /// <summary>The video half, then the sound half, then the join. The stage is saved, so a restart or a retry goes on where it stopped.</summary>
    private async Task RunPairAsync(Work w, CancellationToken token)
    {
        int stage; lock (gate) stage = w.PairStage;
        if (stage == 0)
        {
            await RunPlainAsync(w, token).ConfigureAwait(false); // PublishAsync keeps the finished half and moves the job to the sound half
            lock (gate) stage = w.PairStage;
            if (stage == 0) throw new IOException("The video part of the download did not finish.");
        }
        if (stage == 1)
        {
            lock (gate)
            {
                token.ThrowIfCancellationRequested();
                if (w.Removed || w.Job.Status is not ("Downloading" or "Processing")) throw new OperationCanceledException(token);
                w.Job.Status = "Downloading"; w.Job.ProcessedBytes = 0; w.Job.RemainingTime = null;
                w.HasSpeedSample = false; w.SampleAt = System.Diagnostics.Stopwatch.GetTimestamp(); w.SampleBytes = w.Job.DownloadedBytes;
            }
            Notify();
            await RunPlainAsync(w, token).ConfigureAwait(false);
            lock (gate) stage = w.PairStage;
            if (stage != 2) throw new IOException("The sound part of the download did not finish.");
        }
        await JoinPairAsync(w, token).ConfigureAwait(false);
    }

    /// <summary>Called by PublishAsync instead of placing the file: the joined half goes into the pair folder and the job moves on to the next stage.</summary>
    private async Task KeepPairHalfAsync(Work w, string staging, CancellationToken token)
    {
        string folder = PairFolder(w);
        Directory.CreateDirectory(folder);
        try { var a = File.GetAttributes(folder); if ((a & FileAttributes.Hidden) == 0) File.SetAttributes(folder, a | FileAttributes.Hidden); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException) { }
        var head = ReadHead(staging, 64);
        lock (gate)
        {
            token.ThrowIfCancellationRequested();
            if (w.Removed || w.Job.Status != "Processing") throw new OperationCanceledException(token);
            bool video = w.PairStage == 0;
            var target = Path.Combine(folder, (video ? "video" : "audio") + PairExtension(head, video));
            if (File.Exists(target)) File.Delete(target);
            File.Move(staging, target);
            if (video) { w.PairVideoFile = target; w.PairStage = 1; }
            else { w.PairAudioFile = target; w.PairStage = 2; }
            w.Job.PairStage = w.PairStage;
            try { SaveLocked(); } catch (Exception ex) { LastPersistenceError = ex.Message; }
        }
        await DeletePartialRetryAsync(w).ConfigureAwait(false); // the half is safe in the pair folder: the parts of this half go now
        lock (gate)
        {
            // Fresh transfer state for the next half; the address becomes the sound track's (the shown address stays the video's).
            w.PartsRoot = null; w.Segments.Clear(); w.Total = 0; w.ETag = null; w.Modified = null; w.ResolvedUrl = null; w.FtpLength = null;
            if (w.PairStage == 1 && w.Request.Audio is { } audio)
            {
                w.PairVideo ??= new PairVideoInfo(w.Request.Url, w.Request.ExpectedSize, w.Request.ExpectedMime);
                w.Request = w.Request with { Url = audio.Url, ExpectedSize = audio.Size, ExpectedMime = audio.Mime };
            }
            SetPairProgressLocked(w);
            UpdateProgressLocked(w);
            try { SaveLocked(); } catch (Exception ex) { LastPersistenceError = ex.Message; }
        }
    }

    /// <summary>The extension a finished half gets from its first bytes (WebM, ADTS AAC, MP3, else ISO media).</summary>
    private static string PairExtension(byte[] head, bool video)
    {
        if (head.Length >= 4 && head[0] == 0x1A && head[1] == 0x45 && head[2] == 0xDF && head[3] == 0xA3) return ".webm";
        if (!video && head.Length >= 2 && head[0] == 0xFF && (head[1] & 0xF6) == 0xF0) return ".aac";
        if (!video && head.Length >= 3 && (head[0] == 'I' && head[1] == 'D' && head[2] == '3' || head[0] == 0xFF && (head[1] & 0xE0) == 0xE0)) return ".mp3";
        return video ? ".mp4" : ".m4a";
    }

    /// <summary>Combined progress of a pair: before the sound half the total also counts the sound's announced size; during it the finished video counts as done.</summary>
    private void SetPairProgressLocked(Work w)
    {
        if (w.Request.Audio is null) { w.PairBase = w.PairRest = 0; return; }
        long videoBytes = w.PairVideoFile is { } v && File.Exists(v) ? new FileInfo(v).Length : 0;
        long audioBytes = w.PairAudioFile is { } a && File.Exists(a) ? new FileInfo(a).Length : 0;
        switch (w.PairStage)
        {
            case 0: w.PairBase = 0; w.PairRest = w.Request.Audio.Size ?? 0; break;
            case 1: w.PairBase = videoBytes; w.PairRest = 0; break;
            default: w.PairBase = videoBytes + audioBytes; w.PairRest = 0; break;
        }
    }

    /// <summary>The Processing step of a pair: the helper tool copies the picture of the video half and the sound of the sound half into one file (no re-encoding),
    /// in the pair folder on the destination volume; the result is renamed into place under a free name, and only then are the halves deleted.</summary>
    private async Task JoinPairAsync(Work w, CancellationToken token)
    {
        string video, audio, folder, stem, targetDir;
        lock (gate)
        {
            token.ThrowIfCancellationRequested();
            if (w.Removed || w.Job.Status is not ("Downloading" or "Processing")) throw new OperationCanceledException(token);
            video = w.PairVideoFile ?? ""; audio = w.PairAudioFile ?? ""; folder = PairFolder(w);
            stem = Path.GetFileNameWithoutExtension(w.Job.FileName); targetDir = Path.GetDirectoryName(w.Job.FilePath) ?? downloads;
            w.Job.Status = "Processing"; w.Job.ProcessedBytes = 0; w.Job.SpeedBytesPerSecond = 0; w.Job.RemainingTime = null;
            try { SaveLocked(); } catch (Exception ex) { LastPersistenceError = ex.Message; }
        }
        Notify();
        if (!File.Exists(video) || !File.Exists(audio))
        {
            // A half went missing on disk: go back to the stage that makes it again (the other half is kept when it is still there).
            lock (gate) { RewindPairLocked(w, keepVideo: File.Exists(video)); try { SaveLocked(); } catch (Exception ex) { LastPersistenceError = ex.Message; } }
            throw new IOException("A saved part of the download is missing. Resume the download to fetch it again.");
        }
        if (!tools.IsAvailable) throw new PairJoinException("The helper tool that joins the picture and the sound is not available.", toolMissing: true);
        var vExt = Path.GetExtension(video).ToLowerInvariant(); var aExt = Path.GetExtension(audio).ToLowerInvariant();
        string outExt = vExt == ".webm" && aExt == ".webm" ? ".webm" : vExt == ".webm" || aExt == ".webm" ? ".mkv" : ".mp4";
        var output = Path.Combine(folder, "joined" + outExt);
        try { if (File.Exists(output)) File.Delete(output); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        ToolRunResult result;
        try { result = await tools.RunAsync(FfmpegCommands.MuxTracks(video, audio, output, aExt == ".aac"), options.ToolTimeout, token, folder).ConfigureAwait(false); }
        catch (ToolException ex) { throw new PairJoinException("The picture and the sound could not be joined: " + ex.Message, ex.Code == ToolException.NotInstalled); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { throw new PairJoinException("The picture and the sound could not be joined: " + ex.Message, false); }
        if (result.TimedOut || result.ExitCode != 0 || !File.Exists(output) || new FileInfo(output).Length == 0)
        {
            try { if (File.Exists(output)) File.Delete(output); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            throw new PairJoinException("The picture and the sound could not be joined.", false);
        }
        lock (gate)
        {
            token.ThrowIfCancellationRequested();
            if (w.Removed || w.Job.Status != "Processing") throw new OperationCanceledException(token);
            Directory.CreateDirectory(targetDir);
            for (var collision = 0; ; collision++)
            {
                if (collision >= 10000) throw new IOException("Unable to reserve a destination filename.");
                var name = AvailableName(DownloadFileNames.Sanitize(stem + outExt), w, targetDir);
                try { PlaceLocked(w, output, name, targetDir); w.Job.FileName = name; w.Job.FilePath = Path.Combine(targetDir, name); break; }
                catch (IOException) when (File.Exists(Path.Combine(targetDir, name))) { }
            }
            var length = new FileInfo(w.Job.FilePath).Length;
            w.Total = length; w.Job.TotalBytes = w.Job.DownloadedBytes = length; w.PairBase = w.PairRest = 0;
            if (w.PairVideo is { } original) w.Request = w.Request with { Url = original.Url, ExpectedSize = original.ExpectedSize, ExpectedMime = original.ExpectedMime };
            w.Job.Status = "Completed"; w.Job.Error = null; ClearErrorCode(w.Job); w.Job.ProcessedBytes = 0;
            w.Request = w.Request with { Cookie = null };
            SaveLocked();
        }
        DeletePairFolder(w); // only after a good join
        lock (gate) { w.PairVideoFile = w.PairAudioFile = null; try { SaveLocked(); } catch (Exception ex) { LastPersistenceError = ex.Message; } }
    }

    /// <summary>Back to the video half (or to the sound half when the video half is kept), with the video's address and type.</summary>
    private void RewindPairLocked(Work w, bool keepVideo)
    {
        if (w.Request.Audio is not { } audio) return;
        if (!keepVideo)
        {
            if (w.PairVideo is { } original) w.Request = w.Request with { Url = original.Url, ExpectedSize = original.ExpectedSize, ExpectedMime = original.ExpectedMime };
            w.PairStage = 0; w.PairVideoFile = null; w.PairAudioFile = null;
        }
        else { w.Request = w.Request with { Url = audio.Url, ExpectedSize = audio.Size, ExpectedMime = audio.Mime }; w.PairStage = 1; w.PairAudioFile = null; }
        w.Job.PairStage = w.PairStage;
        w.Segments.Clear(); w.Total = 0; w.ETag = null; w.Modified = null; w.ResolvedUrl = null;
        SetPairProgressLocked(w); UpdateProgressLocked(w);
    }

    /// <summary>Redownload and Start over of a pair: both halves go and the job starts again with the video.</summary>
    private void ResetPairLocked(Work w)
    {
        if (w.Request.Audio is null) return;
        DeletePairFolderQuick(w);
        RewindPairLocked(w, keepVideo: false);
    }

    private void DeletePairFolderQuick(Work w) { if (!TryDeleteTree(PairFolder(w))) RememberPending(new[] { PairFolder(w) }); }

    /// <summary>Restore of a saved pair: the stage is checked against the halves on disk (a missing half sends the job back to the stage that makes it).</summary>
    private void RestorePairLocked(Work w, SavedWork r)
    {
        if (w.Request.Audio is null) return;
        w.PairVideo = r.PairVideoUrl is { Length: > 0 } vu ? new PairVideoInfo(vu, r.PairVideoSize, r.PairVideoMime) : null;
        var main = w.PairVideo?.Url ?? w.Request.Url;
        var audio = PairAudioLink.Check(w.Request.Audio, main, options.AllowLoopbackPair);
        if (audio is null)
        {
            // A damaged sound field: the job becomes a plain download of the video.
            w.Request = w.Request with { Audio = null, Url = main, ExpectedSize = w.PairVideo?.ExpectedSize ?? w.Request.ExpectedSize, ExpectedMime = w.PairVideo?.ExpectedMime ?? w.Request.ExpectedMime };
            w.Job.IsPair = false; w.Job.Url = main; return;
        }
        w.Request = w.Request with { Audio = audio };
        w.PairStage = Math.Clamp(r.PairStage, 0, 2);
        w.PairVideoFile = SavedPairFile(w, r.PairVideoFile); w.PairAudioFile = SavedPairFile(w, r.PairAudioFile);
        if (w.Job.Status != "Completed")
        {
            if (w.PairStage >= 1 && w.PairVideoFile is null) { RewindPairLocked(w, keepVideo: false); w.Segments.Clear(); }
            else if (w.PairStage == 2 && w.PairAudioFile is null) RewindPairLocked(w, keepVideo: true);
        }
        w.Job.IsPair = true; w.Job.PairStage = w.PairStage; w.Job.Url = main;
        SetPairProgressLocked(w);
    }

    /// <summary>A saved half is used only when it sits in this job's own pair folder and still exists.</summary>
    private string? SavedPairFile(Work w, string? path)
    {
        if (string.IsNullOrEmpty(path) || !Path.IsPathFullyQualified(path)) return null;
        try
        {
            var full = Path.GetFullPath(path);
            return string.Equals(Path.GetDirectoryName(full), Path.GetFullPath(PairFolder(w)), StringComparison.OrdinalIgnoreCase) && File.Exists(full) ? full : null;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { return null; }
    }

    private sealed record PairVideoInfo(string Url, long? ExpectedSize, string? ExpectedMime);
}
