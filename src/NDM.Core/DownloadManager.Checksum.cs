// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Security.Cryptography;

namespace NDM.Core;

/// <summary>What the user decides when the finished file does not match the pasted checksum. The file is never deleted by NeoDM itself.</summary>
public enum ChecksumChoice { Keep, Ignore }

public sealed partial class DownloadManager
{
    /// <summary>Test seam: awaited after each block read by the checksum check (null in the app: the file is read at disk speed).</summary>
    public Func<int, CancellationToken, Task>? ChecksumPace { get; set; }

    /// <summary>The error text shown when a pasted text is not a checksum.</summary>
    public const string NotAChecksum = "This is not a checksum.";

    /// <summary>2.1.0: sets, changes or clears (null or blank) the checksum of a download. A finished download is checked at once in the background; a running one is checked after Processing.
    /// Throws <see cref="ArgumentException"/> with <see cref="NotAChecksum"/> for text that is not a checksum.</summary>
    public void SetChecksum(string id, string? text)
    {
        UserChecksum? parsed = null;
        if (!string.IsNullOrWhiteSpace(text)) parsed = UserChecksum.Parse(text) ?? throw new ArgumentException(NotAChecksum, nameof(text));
        Work w; bool start;
        lock (gate)
        {
            ThrowIfDisposed();
            w = Find(id);
            CancelChecksumLocked(w);
            w.Request = w.Request with { Checksum = parsed?.ToString() };
            w.Job.PastedChecksum = parsed?.ToString(); ResetChecksumStateLocked(w.Job);
            start = parsed is not null && w.Job.Status == "Completed";
            SaveLocked();
        }
        if (start) StartChecksumCheck(w);
        Notify();
    }

    /// <summary>The user's answer to a mismatch (or an unreadable file): Keep leaves the file and the note that it does not match; Ignore forgets the pasted checksum. Download again is <see cref="Redownload"/>.</summary>
    public void ResolveChecksum(string id, ChecksumChoice choice)
    {
        lock (gate)
        {
            ThrowIfDisposed();
            var w = Find(id);
            if (w.Job.ChecksumState is not (ChecksumStates.Mismatch or ChecksumStates.Unreadable or ChecksumStates.Kept)) return;
            if (choice == ChecksumChoice.Keep) { if (w.Job.ChecksumState == ChecksumStates.Mismatch) w.Job.ChecksumState = ChecksumStates.Kept; }
            else { w.Request = w.Request with { Checksum = null }; w.Job.PastedChecksum = null; ResetChecksumStateLocked(w.Job); }
            SaveLocked();
        }
        Notify();
    }

    /// <summary>Starts the check of a pasted checksum again (for example after the file was replaced).</summary>
    public void RecheckChecksum(string id)
    {
        Work w;
        lock (gate) { ThrowIfDisposed(); w = Find(id); if (w.Job.Status != "Completed" || w.Request.Checksum is null) return; CancelChecksumLocked(w); ResetChecksumStateLocked(w.Job); }
        StartChecksumCheck(w);
    }

    private static void ResetChecksumStateLocked(DownloadJob job) { job.ChecksumState = ChecksumStates.None; job.ChecksumCheckedBytes = 0; job.ChecksumTotalBytes = 0; job.ChecksumActual = null; }

    private void CancelChecksumLocked(Work w) { try { w.ChecksumCts?.Cancel(); } catch (ObjectDisposedException) { } }

    /// <summary>Reads the finished file in the background and compares it with the pasted checksum. Takes no download slot and touches no part or connection.</summary>
    private void StartChecksumCheck(Work w)
    {
        UserChecksum? expected; CancellationToken token;
        lock (gate)
        {
            if (disposed || w.Removed || w.Job.Status != "Completed" || w.ChecksumTask is { IsCompleted: false }) return;
            expected = UserChecksum.FromSaved(w.Request.Checksum);
            if (expected is null) return;
            w.ChecksumCts?.Dispose(); w.ChecksumCts = new CancellationTokenSource(); token = w.ChecksumCts.Token;
            w.Job.ChecksumState = ChecksumStates.Checking; w.Job.ChecksumCheckedBytes = 0; w.Job.ChecksumActual = null;
            long length = 0; try { length = new FileInfo(w.Job.FilePath).Length; } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { }
            w.Job.ChecksumTotalBytes = length;
            var path = w.Job.FilePath;
            w.ChecksumTask = Task.Run(() => VerifyChecksumAsync(w, expected, path, token));
        }
        Notify();
    }

    private async Task VerifyChecksumAsync(Work w, UserChecksum expected, string path, CancellationToken token)
    {
        string state; string? actual = null;
        try
        {
            using var hasher = IncrementalHash.CreateHash(expected.HashName);
            await using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
            lock (gate) w.Job.ChecksumTotalBytes = input.Length;
            var buffer = new byte[1 << 20]; long lastNotify = 0;
            while (true)
            {
                var read = await input.ReadAsync(buffer, token).ConfigureAwait(false);
                if (read == 0) break;
                hasher.AppendData(buffer, 0, read);
                if (ChecksumPace is { } pace) await pace(read, token).ConfigureAwait(false);
                long now; lock (gate) now = w.Job.ChecksumCheckedBytes += read;
                if (now - lastNotify >= 8L << 20) { lastNotify = now; Notify(); }
            }
            actual = Convert.ToHexString(hasher.GetHashAndReset()).ToLowerInvariant();
            state = string.Equals(actual, expected.Hex, StringComparison.Ordinal) ? ChecksumStates.Ok : ChecksumStates.Mismatch;
        }
        catch (OperationCanceledException) { return; } // removed, replaced or the app is closing: the next start checks again
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { state = ChecksumStates.Unreadable; }
        lock (gate)
        {
            if (w.Removed || disposed && token.IsCancellationRequested) return;
            w.Job.ChecksumState = state; w.Job.ChecksumActual = state == ChecksumStates.Mismatch ? actual : null;
            try { SaveLocked(); } catch (Exception ex) { LastPersistenceError = ex.Message; }
        }
        Notify();
    }

    /// <summary>After a restart: a finished download that still has a pasted checksum and no result is checked again.</summary>
    private void ResumeChecksumChecks()
    {
        Work[] pending;
        lock (gate) pending = jobs.Where(w => w.Job.Status == "Completed" && w.Request.Checksum is not null && w.Job.ChecksumState is ChecksumStates.None or ChecksumStates.Checking).ToArray();
        foreach (var w in pending) StartChecksumCheck(w);
    }
}
