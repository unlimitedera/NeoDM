// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Security.Cryptography;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace NDM.Core;

/// <summary>Owns a persistent queue; one manager may own a state directory at a time.</summary>
public sealed partial class DownloadManager : IDisposable
{
    // juniper answers the long way round for the lantern.
    private readonly object gate = new();
    private readonly string downloads, state, queuePath, queuesPath;
    private readonly DownloadOptions options;
    private int maxConcurrent;
    /// <summary>1.15.0: downloads that run at the same time (1 to 16). Changed at run time by Options and by the busy-queue prompt; a raise starts waiting jobs at once.</summary>
    public int MaxConcurrentDownloads
    {
        get => Volatile.Read(ref maxConcurrent);
        set { if (value is < 1 or > 16) throw new ArgumentOutOfRangeException(nameof(value)); Volatile.Write(ref maxConcurrent, value); Tick(null); }
    }
    /// <summary>Downloads that currently hold a slot.</summary>
    public int RunningCount { get { lock (gate) return activeJobs.Count; } }
    private readonly Func<DownloadPathContext, string>? pathResolver;
    private readonly HttpClient client;
    private readonly FileStream ownership;
    private readonly List<Work> jobs = new();
    private readonly HashSet<Work> activeJobs = new();
    private readonly Timer timer;
    private readonly ToolManager tools;
    public YoutubeService Youtube { get; }
    private bool disposed;
    /// <summary>What worked for a site earlier in this session (memory only, never saved): the request shape that was accepted, a lower connection count, a refused HEAD.</summary>
    private readonly ConcurrentDictionary<string, HostMemory> hosts = new(StringComparer.OrdinalIgnoreCase);
    private DateTimeOffset lastSave = DateTimeOffset.MinValue;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    public event Action? Changed;
    public string? LastPersistenceError { get; private set; }
    public IReadOnlyList<DownloadJob> Jobs { get { lock (gate) return jobs.Select(SnapshotLocked).ToArray(); } }

    public DownloadManager(string downloadDirectory, string stateDirectory)
        : this(downloadDirectory, stateDirectory, new DownloadOptions()) { }

    public DownloadManager(string downloadDirectory, string stateDirectory, DownloadOptions options)
        : this(downloadDirectory, stateDirectory, options, (Func<DownloadPathContext, string>?)null) { }

    public DownloadManager(string downloadDirectory, string stateDirectory, DownloadOptions options, Func<string, string>? pathResolver)
        : this(downloadDirectory, stateDirectory, options, pathResolver is null ? (Func<DownloadPathContext, string>?)null : context => pathResolver(context.FileName)) { }

    /// <summary>The resolver receives the file name, the address and the referrer (1.9.0), so custom category rules can match them.</summary>
    public DownloadManager(string downloadDirectory, string stateDirectory, DownloadOptions options, Func<DownloadPathContext, string>? pathResolver)
    {
        options.Validate();
        this.options = options; maxConcurrent = options.MaxConcurrentDownloads; TemporaryFolder = options.TemporaryFolder;
        this.pathResolver = pathResolver;
        downloads = Path.GetFullPath(downloadDirectory);
        state = Path.GetFullPath(stateDirectory);
        Directory.CreateDirectory(downloads);
        Directory.CreateDirectory(state);
        tools = options.Tools ?? new ToolManager(state, proxy: options.AppProxy);
        Youtube = options.Youtube ?? new YoutubeService(state, runProxy: options.YoutubeProxy, toolProxy: options.AppProxy);
        queuePath = Path.Combine(state, "queue.json");
        ownership = new FileStream(Path.Combine(state, "queue.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        var handler = new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.None,
            AllowAutoRedirect = false,
            MaxConnectionsPerServer = 16 * Math.Max(options.MaxSegments, options.StreamConnections),
            ConnectTimeout = options.RequestTimeout,
            UseCookies = false,
            ResponseHeaderEncodingSelector = (_, _) => System.Text.Encoding.Latin1 // raw bytes; FileNameResolver re-decodes UTF-8 file names
        };
        ProxyHttp.Apply(handler, options.Proxy);
        if (handler.ConnectCallback is null) handler.ConnectCallback = ConnectRecordingAsync; // 2.0.0: remembers which address each host name connected to (the Server row)
        client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        queuesPath = Path.Combine(state, "queues.json");
        try { LoadQueues(); Restore(); }
        catch { ownership.Dispose(); client.Dispose(); throw; }
        timer = new Timer(Tick, null, TimeSpan.Zero, TimeSpan.FromMilliseconds(200));
        ResumeChecksumChecks();
    }

    public Task<DownloadJob> AddAsync(DownloadRequest request) => AddScheduledAsync(request, null);
    public Task<DownloadJob> AddPausedAsync(DownloadRequest request, DateTimeOffset? scheduledAt = null) => AddScheduledAsync(request, scheduledAt, true);
    public Task<DownloadJob> AddScheduledAsync(DownloadRequest request, DateTimeOffset? scheduledAt, bool startPaused = false)
    {
        ValidateRequest(request);
        if (request.Youtube is not null) request = request with { Url = YoutubeUrls.Canonical(request.Url) };
        DownloadJob result;
        lock (gate)
        {
            ThrowIfDisposed();
            var work = CreateWorkLocked(request, scheduledAt, startPaused);
            jobs.Add(work);
            try { SaveLocked(); }
            catch { jobs.Remove(work); throw; }
            result = SnapshotLocked(work);
        }
        Notify(); Tick(null);
        return Task.FromResult(result);
    }

    /// <summary>1.9.0: adds many downloads in the given order with one save of the queue (the link grabber adds up to thousands). A request that cannot be added (bad address, folder that cannot be written) is reported by its index and the others still go in.
    /// With <paramref name="startPaused"/> the jobs wait until resumed; otherwise they queue and start in order within the connection limit.</summary>
    public Task<AddManyResult> AddManyAsync(IReadOnlyList<DownloadRequest> requests, bool startPaused = false)
    {
        var added = new List<DownloadJob>(); var failed = new List<(int Index, string Error)>(); var created = new List<Work>();
        lock (gate)
        {
            ThrowIfDisposed();
            for (int i = 0; i < requests.Count; i++)
            {
                try
                {
                    var request = requests[i];
                    ValidateRequest(request);
                    if (request.Youtube is not null) request = request with { Url = YoutubeUrls.Canonical(request.Url) };
                    var work = CreateWorkLocked(request, null, startPaused);
                    jobs.Add(work); created.Add(work);
                }
                catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or UriFormatException or NotSupportedException) { failed.Add((i, ex.Message)); }
            }
            try { if (created.Count > 0) SaveLocked(); }
            catch { foreach (var w in created) jobs.Remove(w); throw; }
            added.AddRange(created.Select(SnapshotLocked));
        }
        if (created.Count > 0) { Notify(); Tick(null); }
        return Task.FromResult(new AddManyResult(added, failed));
    }

    private Work CreateWorkLocked(DownloadRequest request, DateTimeOffset? scheduledAt, bool startPaused)
    {
            var ftp = FtpAddress.IsFtpScheme(request.Url);
            // 2.1.0: a sound track goes only with a plain HTTP(S) file and only when it passes the same strict check as in the host and the bridge; otherwise it is dropped.
            if (request.Audio is not null) request = request with { Audio = ftp || request.Youtube is not null || request.StreamKind != StreamKind.None ? null : NDM.Protocol.PairAudioLink.Check(request.Audio, request.Url, options.AllowLoopbackPair) };
            if (request.Audio is not null) request = request with { AutoName = false };
            // 2.1.0: an FTP password in the link is kept apart from the address (the job's address, the list and the queue file never hold it).
            if (ftp) { var target = FtpAddress.Parse(request.Url); request = request with { Url = target.DisplayUrl, Password = request.Password ?? target.Password, AutoName = false }; }
            // Provisional name from the URL; the real one is settled from the server's answer when the transfer starts.
            var streamJob = request.StreamKind != StreamKind.None;
            var candidate = request.Youtube is not null ? request.FileName ?? "YouTube video.mkv" : streamJob ? StreamNaming.Provisional(request) : request.FileName ?? (ftp ? FtpAddress.Parse(request.Url).FileName : FileNameResolver.Resolve(new Uri(request.Url), null, null, null).Name);
            if (streamJob || request.Youtube is not null) request = request with { AutoName = (request.Youtube?.Preset is not null || request.Youtube?.Clip is not null) && request.FileName is null }; // a preset job without a name takes the video title when it finishes
            else if (request.FileName is null && !request.AutoName) request = request with { AutoName = true };
            string name, targetDir;
            if (request.TargetDirectory is { } custom)
            {
                // The folder the user chose is used verbatim: created if missing, proven writable now so a bad folder fails here and not at the end.
                targetDir = EnsureWritableFolder(custom);
                request = request with { TargetDirectory = targetDir };
                name = AvailableName(DownloadFileNames.Sanitize(candidate), null, targetDir);
            }
            else
            {
                name = AvailableName(DownloadFileNames.Sanitize(candidate));
                targetDir = pathResolver?.Invoke(new DownloadPathContext(name, request.Url, request.Referer)) ?? downloads;
            }
            var work = new Work
            {
                NameWasOpen = request.AutoName,
                Request = request,
                Job = new DownloadJob
                {
                    IsYoutube = request.Youtube is not null, Id = Guid.NewGuid().ToString("N"), Url = request.Url, FileName = name,
                    FilePath = Path.Combine(targetDir, name), ScheduledAt = scheduledAt,
                    Referer = request.Referer, PageUrl = request.PageUrl, Package = request.Package, AddedAt = DateTimeOffset.UtcNow, Stream = request.StreamKind,
                    Status = startPaused ? "Paused" : scheduledAt > DateTimeOffset.UtcNow ? "Scheduled" : "Queued",
                    QueueId = ResolveQueueLocked(request.QueueId), PastedChecksum = request.Checksum, IsPair = request.Audio is not null
                }
            };
            if (request.Audio is not null) { work.NameWasOpen = false; SetPairProgressLocked(work); }
        return work;
    }

    public void Pause(string id)
    {
        lock (gate)
        {
            ThrowIfDisposed();
            var w = Find(id);
            if (w.Job.Status is "Completed" or "Processing") return; // 2.0.0: Processing deletes each part as it is copied, so it is not interrupted by Pause (Remove still cancels it)
            bool wasRunning = w.Job.Status is "Downloading" or "Connecting";
            w.Job.Status = "Paused"; w.Job.SpeedBytesPerSecond = 0;
            w.Cancellation?.Cancel();
            OnUserPausedLocked(w, wasRunning);
            SaveLocked();
        }
        Notify();
    }

    public void Resume(string id)
    {
        lock (gate)
        {
            ThrowIfDisposed();
            var w = Find(id);
            if (w.Job.Status is "Completed" or "Downloading" or "Processing") return;
            w.Job.Error = null; ClearErrorCode(w.Job);
            w.Job.Status = w.Job.ScheduledAt > DateTimeOffset.UtcNow ? "Scheduled" : "Queued";
            OnUserResumedLocked(w);
            SaveLocked();
        }
        Notify(); Tick(null);
    }

    /// <summary>2.1.0: the user agreed to start over after the file on the server changed (<see cref="FileChangedCode"/>): the saved parts are deleted and the job is queued again from byte 0. Never called by the engine itself.</summary>
    public void StartOver(string id)
    {
        lock (gate)
        {
            ThrowIfDisposed();
            var w = Find(id);
            if (w.Job.Status is not ("Failed" or "Paused")) return;
            ResetParts(w); ResetPairLocked(w);
            w.Job.Error = null; ClearErrorCode(w.Job); w.Job.NoticeCode = null; w.Job.Notice = null; w.Job.NoticeNumber = 0;
            w.Job.Status = w.Job.ScheduledAt > DateTimeOffset.UtcNow ? "Scheduled" : "Queued";
            OnUserResumedLocked(w);
            SaveLocked();
        }
        Notify(); Tick(null);
    }

    /// <summary>1.11.0 'Add to queue' for a paused, stopped or failed job: the job becomes Queued (or Scheduled when its time is still ahead) and starts when a queue slot is free, honouring the concurrency limit. Same meaning as 'Add to queue' in the capture dialogs. Returns false when the job is not in a state that can be queued.</summary>
    public bool Enqueue(string id)
    {
        lock (gate)
        {
            ThrowIfDisposed();
            var w = Find(id);
            if (w.Job.Status is not ("Paused" or "Failed" or "Canceled")) return false;
            w.Job.Error = null; ClearErrorCode(w.Job); w.StartNow = false;
            w.Job.Status = w.Job.ScheduledAt > DateTimeOffset.UtcNow ? "Scheduled" : "Queued";
            OnUserResumedLocked(w);
            SaveLocked();
        }
        Notify(); Tick(null);
        return true;
    }

    /// <summary>1.11.0 'Resume now': starts the job at once, also when the queue is full (the user asked for this one explicitly) and also when it was scheduled for later.</summary>
    public void ResumeNow(string id)
    {
        lock (gate)
        {
            ThrowIfDisposed();
            var w = Find(id);
            if (w.Job.Status is "Completed" or "Downloading" or "Processing") return;
            w.Job.Error = null; ClearErrorCode(w.Job); w.Job.ScheduledAt = null; w.StartNow = true;
            w.Job.Status = "Queued";
            OnUserResumedLocked(w);
            SaveLocked();
        }
        Notify(); Tick(null);
    }

    private static void ClearErrorCode(DownloadJob job) { job.ErrorStatus = null; job.ErrorCode = null; job.ErrorReceivedBytes = job.ErrorExpectedBytes = null; job.ErrorRedirected = false; }

    public void Schedule(string id, DateTimeOffset scheduledAt)
    {
        lock (gate)
        {
            ThrowIfDisposed();
            var w = Find(id);
            if (w.Job.Status == "Completed") return;
            w.Cancellation?.Cancel();
            w.Job.ScheduledAt = scheduledAt;
            w.Job.Status = scheduledAt > DateTimeOffset.UtcNow ? "Scheduled" : "Queued";
            SaveLocked();
        }
        Notify(); Tick(null);
    }

    public void SetSpeedLimit(string id, long? bytesPerSecond)
    {
        if (bytesPerSecond is <= 0) throw new ArgumentOutOfRangeException(nameof(bytesPerSecond));
        lock (gate)
        {
            ThrowIfDisposed();
            var w = Find(id);
            lock (w.RateGate) { w.SpeedLimit = bytesPerSecond; w.NextWriteAt = Stopwatch.GetTimestamp(); w.RateVersion++; }
            SaveLocked();
        }
    }

    public void Remove(string id) => Remove(id, deleteFile: false);

    /// <summary>Removes the job and its partial data. With <paramref name="deleteFile"/> also deletes the job's own saved file
    /// (exactly <c>FilePath</c>, never a directory or anything else). A missing or locked file never blocks the removal; it is reported.</summary>
    public RemoveResult Remove(string id, bool deleteFile)
    {
        Work w; string path;
        lock (gate)
        {
            ThrowIfDisposed(); w = Find(id); w.Removed = true; CancelChecksumLocked(w);
            path = w.Job.FilePath;
            w.Cancellation?.Cancel(); jobs.Remove(w);
            ForgetInQueueLocked(w); // 2.0.0: a removed download can no longer hold its queue or wait first in line
            SaveLocked();
            if (w.Runner == null) { DeletePartial(w); if (w.Request.Audio is not null) DeletePairFolderQuick(w); }
        }
        Notify();
        if (!deleteFile) return new RemoveResult(true, FileDeleteOutcome.NotRequested, null);
        return new RemoveResult(true, DeleteOwnFile(path, out var problem), problem);
    }

    private static FileDeleteOutcome DeleteOwnFile(string path, out string? problem)
    {
        problem = null;
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path)) { problem = "The saved location is not a complete path."; return FileDeleteOutcome.Failed; }
            if (!File.Exists(path)) return FileDeleteOutcome.Missing;
            File.Delete(path);
            return FileDeleteOutcome.Deleted;
        }
        catch (IOException ex) { problem = "The file is in use or locked: " + ex.Message; return FileDeleteOutcome.Failed; }
        catch (UnauthorizedAccessException ex) { problem = "Access to the file was denied: " + ex.Message; return FileDeleteOutcome.Failed; }
    }

    /// <summary>Renames and/or moves a completed download's file and updates the job path (persisted). Never overwrites.</summary>
    public void MoveFile(string id, string newPath)
    {
        if (!Path.IsPathFullyQualified(newPath)) throw new ArgumentException("Choose a complete file path.", nameof(newPath));
        newPath = Path.GetFullPath(newPath);
        var name = Path.GetFileName(newPath);
        if (name.Length == 0 || DownloadFileNames.Sanitize(name) != name) throw new ArgumentException("Use a file name without invalid characters.", nameof(newPath));
        lock (gate)
        {
            ThrowIfDisposed();
            var w = Find(id);
            if (w.Job.Status != "Completed") throw new InvalidOperationException("Only a completed download can be moved or renamed.");
            var source = w.Job.FilePath;
            if (!File.Exists(source)) throw new FileNotFoundException("The file is no longer in its saved location.", source);
            if (string.Equals(Path.GetFullPath(source), newPath, StringComparison.OrdinalIgnoreCase)) return;
            if (File.Exists(newPath) || Directory.Exists(newPath)) throw new IOException("A file with that name already exists in the destination.");
            Directory.CreateDirectory(Path.GetDirectoryName(newPath)!);
            File.Move(source, newPath, false);
            w.Job.FilePath = newPath; w.Job.FileName = name;
            SaveLocked();
        }
        Notify();
    }

    /// <summary>Creates the folder when missing and proves it is writable (a temporary file is created and deleted). Returns the normalised full path;
    /// throws <see cref="ArgumentException"/> for a path that is not complete and <see cref="IOException"/> with a readable message otherwise.</summary>
    public static string EnsureWritableFolder(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Path.IsPathFullyQualified(folder)) throw new ArgumentException("Choose a complete folder path.", nameof(folder));
        var target = Path.GetFullPath(folder.Trim());
        if (target.Length > Path.GetPathRoot(target)!.Length) target = target.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        try
        {
            Directory.CreateDirectory(target);
            var probe = Path.Combine(target, ".neodm-write-test-" + Guid.NewGuid().ToString("N"));
            using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose)) { }
        }
        catch (UnauthorizedAccessException ex) { throw new IOException("NeoDM cannot write to that folder: " + ex.Message, ex); }
        catch (DirectoryNotFoundException ex) { throw new IOException("That folder or drive is not available: " + ex.Message, ex); }
        catch (IOException ex) { throw new IOException("That folder cannot be used: " + ex.Message, ex); }
        catch (NotSupportedException ex) { throw new IOException("That folder cannot be used: " + ex.Message, ex); }
        return target;
    }

    /// <summary>Changes the folder this download is saved to and returns the new full path (the job's file name is kept; a unique name is chosen if the
    /// folder already has one, nothing is ever overwritten). A completed job's finished file is moved (only that file). An unfinished job keeps its partial
    /// data in the state folder (<c>{id}.parts</c>, addressed by PartId), so no partial file has to move: the job's target is switched and the folder is
    /// checked now (created if missing, write test) so a bad destination fails here, with the job unchanged, and not at the end of the transfer.
    /// A running transfer keeps running and publishes into the new folder. Same folder = no-op.</summary>
    public string MoveTo(string id, string newDirectory)
    {
        if (string.IsNullOrWhiteSpace(newDirectory) || !Path.IsPathFullyQualified(newDirectory)) throw new ArgumentException("Choose a complete folder path.", nameof(newDirectory));
        var target = Path.GetFullPath(newDirectory);
        if (target.Length > Path.GetPathRoot(target)!.Length) target = target.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string result;
        lock (gate)
        {
            ThrowIfDisposed();
            var w = Find(id);
            var currentPath = w.Job.FilePath;
            var currentDir = Path.GetDirectoryName(Path.GetFullPath(currentPath)) ?? "";
            if (string.Equals(currentDir.TrimEnd(Path.DirectorySeparatorChar), target.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase)) return currentPath;
            bool done = w.Job.Status == "Completed";
            if (done && !File.Exists(currentPath)) throw new FileNotFoundException("The file is no longer in its saved location.", currentPath);
            EnsureWritableFolder(target);
            var stem = Path.GetFileNameWithoutExtension(w.Job.FileName); var extension = Path.GetExtension(w.Job.FileName);
            string? name = null;
            for (var i = 0; i < 10000 && name is null; i++)
            {
                var candidate = i == 0 ? w.Job.FileName : stem + " (" + i + ")" + extension; var full = Path.Combine(target, candidate);
                if (!File.Exists(full) && !Directory.Exists(full) && !jobs.Any(o => o != w && o.Job.FilePath.Equals(full, StringComparison.OrdinalIgnoreCase))) name = candidate;
            }
            if (name is null) throw new IOException("Unable to reserve a destination filename.");
            result = Path.Combine(target, name); var oldName = w.Job.FileName;
            if (done) File.Move(currentPath, result, false);
            w.Job.FilePath = result; w.Job.FileName = name;
            try { SaveLocked(); }
            catch { w.Job.FilePath = currentPath; w.Job.FileName = oldName; if (done) { try { File.Move(result, currentPath, false); } catch (IOException) { } } throw; }
        }
        Notify();
        return result;
    }

    /// <summary>Replaces the address of an unfinished job (expired links). Progress is kept when the new address serves the same content
    /// (same size and validators); otherwise the transfer restarts cleanly. The job ends up Paused; call <see cref="Resume"/>.</summary>
    public void UpdateUrl(string id, string newUrl)
    {
        lock (gate)
        {
            ThrowIfDisposed();
            var w = Find(id);
            if (w.Job.Status == "Completed") throw new InvalidOperationException("A completed download has no address to refresh.");
            if (w.Request.Audio is not null) throw new InvalidOperationException("A video with a separate sound track has two addresses; its address cannot be refreshed.");
            if (FtpAddress.IsFtpScheme(w.Request.Url) || FtpAddress.IsFtpScheme(newUrl)) throw new ArgumentException("The address of an FTP download cannot be refreshed, and an HTTP download cannot become an FTP one.");
            var updated = w.Request with { Url = newUrl };
            ValidateRequest(updated);
            if (updated.Youtube is not null) updated = updated with { Url = YoutubeUrls.Canonical(updated.Url) };
            newUrl = updated.Url;
            w.Job.Status = "Paused"; w.Job.SpeedBytesPerSecond = 0;
            w.Cancellation?.Cancel();
            w.Request = updated; w.Job.Url = newUrl; w.ResolvedUrl = null; w.Job.Error = null; ClearErrorCode(w.Job);
            SaveLocked();
        }
        Notify();
    }

    /// <summary>1.12.0: gives an unfinished job the address and the sign-in details a person produced in the NeoDM browser (cookies, User-Agent, page address). The same job continues (progress is
    /// kept when the new address serves the same content, as with <see cref="UpdateUrl"/>); no new job is created. The job ends up Paused; call <see cref="Resume"/>. The cookie is kept in memory and in
    /// the queue file only in its protected form, like every other captured cookie.</summary>
    public void RefreshFromBrowser(string id, BrowserGrab grab)
    {
        var clean = LoginBrowserLogic.Clean(grab) ?? throw new ArgumentException("The captured download cannot be used.", nameof(grab));
        lock (gate)
        {
            ThrowIfDisposed();
            var w = Find(id);
            if (w.Job.Status == "Completed") throw new InvalidOperationException("A completed download has nothing to refresh.");
            if (w.Request.Youtube is not null || w.Request.StreamKind != StreamKind.None || FtpAddress.IsFtpScheme(w.Request.Url) || w.Request.Audio is not null) throw new InvalidOperationException("Only a plain file download can take sign-in details from the browser.");
            var updated = w.Request with { Url = clean.Url, Cookie = clean.Cookie, Referer = clean.Referer ?? w.Request.Referer, UserAgent = clean.UserAgent ?? w.Request.UserAgent, Accept = clean.Accept ?? w.Request.Accept, AcceptLanguage = clean.AcceptLanguage ?? w.Request.AcceptLanguage };
            ValidateRequest(updated);
            w.Job.Status = "Paused"; w.Job.SpeedBytesPerSecond = 0;
            w.Cancellation?.Cancel();
            w.Request = updated; w.Job.Url = updated.Url; w.Job.Referer = updated.Referer; w.ResolvedUrl = null; w.Job.Error = null; ClearErrorCode(w.Job);
            SaveLocked();
        }
        Notify();
    }

    /// <summary>Starts a finished, failed or stopped job over from zero. A previously saved file is left untouched; the new copy gets a unique name.</summary>
    public void Redownload(string id)
    {
        Task? runner;
        lock (gate)
        {
            ThrowIfDisposed();
            var w = Find(id);
            runner = w.Runner;
            w.Job.Status = "Paused"; w.Job.SpeedBytesPerSecond = 0;
            w.Cancellation?.Cancel();
        }
        try { runner?.Wait(TimeSpan.FromSeconds(10)); } catch (AggregateException) { }
        lock (gate)
        {
            ThrowIfDisposed();
            var w = Find(id);
            CancelChecksumLocked(w); ResetChecksumStateLocked(w.Job);
            ResetParts(w); ResetPairLocked(w);
            w.Job.Error = null; ClearErrorCode(w.Job); w.Job.ScheduledAt = null; w.Job.Status = "Queued";
            SaveLocked();
        }
        Notify(); Tick(null);
    }

    private void Tick(object? ignored)
    {
        bool notify = false;
        lock (gate)
        {
            if (disposed) return;
            var now = DateTimeOffset.UtcNow;
            foreach (var w in jobs.Where(w => w.Runner != null))
            {
                var elapsed = Stopwatch.GetElapsedTime(w.SampleAt).TotalSeconds;
                if (elapsed >= 0.5)
                {
                    var sample = Math.Max(0, ((w.Job.Status == "Processing" ? w.Job.ProcessedBytes : w.Job.DownloadedBytes) - w.SampleBytes) / elapsed);
                    var alpha = 1 - Math.Exp(-elapsed / 2.0);
                    w.Job.SpeedBytesPerSecond = w.Job.Status is not ("Downloading" or "Processing") ? 0 :
                        !w.HasSpeedSample ? sample : w.Job.SpeedBytesPerSecond + alpha * (sample - w.Job.SpeedBytesPerSecond);
                    w.HasSpeedSample = true;
                    if (w.Request.StreamKind != StreamKind.None)
                    {
                        var rate = Math.Max(0, (w.Job.SegmentsDone - w.SegmentSample) / elapsed);
                        w.SegmentRate = !w.HasSegmentSample ? rate : w.SegmentRate + alpha * (rate - w.SegmentRate);
                        w.HasSegmentSample = true; w.SegmentSample = w.Job.SegmentsDone;
                        if (w.Job.Status != "Downloading") w.SegmentRate = 0;
                    }
                    w.SampleAt = Stopwatch.GetTimestamp(); w.SampleBytes = w.Job.Status == "Processing" ? w.Job.ProcessedBytes : w.Job.DownloadedBytes;
                    notify = true;
                }
            }
            var active = activeJobs.Count;
            foreach (var w in StartOrderLocked())
            {
                if (w.Runner != null || w.Job.Status is not ("Queued" or "Scheduled") || w.Job.ScheduledAt > now) continue;
                if (!w.StartNow && !QueueMayStartLocked(w)) continue; // 1.16.0: the queue's own limit, its schedule gate and the run-together rule
                w.StartNow = false;
                if (w.Request.PackageSlots is { } slots && w.Job.Package is { } package)
                {
                    // A playlist package runs a few videos at a time and waits between starts so the site is not hit with a burst.
                    if (activeJobs.Count(a => a.Job.Package == package && a.Request.PackageSlots is not null) >= slots) continue;
                    var stamp = Stopwatch.GetTimestamp();
                    if (packageNextStart.TryGetValue(package, out var notBefore) && stamp < notBefore) continue;
                    packageNextStart[package] = stamp + (long)(PackageStartDelay.TotalSeconds * Stopwatch.Frequency);
                }
                w.Job.Status = "Downloading"; w.Job.Error = null; ClearErrorCode(w.Job);
                w.Cancellation = new CancellationTokenSource();
                w.SampleAt = Stopwatch.GetTimestamp(); w.SampleBytes = w.Job.DownloadedBytes;
                w.HasSpeedSample = false; w.Job.SpeedBytesPerSecond = 0; w.Job.ResumeSupported = null;
                lock (w.RateGate) { w.NextWriteAt = Stopwatch.GetTimestamp(); w.RateVersion++; }
                activeJobs.Add(w);
                var token = w.Cancellation.Token;
                w.Runner = Task.Run(() => RunAsync(w, token));
                active++; notify = true;
            }
            if (now - lastSave >= TimeSpan.FromSeconds(1))
            {
                try { SaveLocked(); }
                catch (Exception ex) { LastPersistenceError = ex.Message; }
            }
        }
        if (notify) Notify();
    }

    private readonly Dictionary<string, long> packageNextStart = new();
    /// <summary>1.11.0: pause between two starts of videos of the same playlist package (default 3 seconds).</summary>
    public TimeSpan PackageStartDelay { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary>1.11.0: after a rate-limit answer the rest of the playlist package waits (paused) instead of hammering the site; the user resumes it.</summary>
    private void PausePackageLocked(Work failed)
    {
        if (failed.Job.Package is not { } package || failed.Request.PackageSlots is null) return;
        foreach (var other in jobs.Where(o => o != failed && o.Job.Package == package && o.Request.PackageSlots is not null && o.Job.Status is "Queued" or "Scheduled")) other.Job.Status = "Paused";
    }

    private async Task RunAsync(Work w, CancellationToken token)
    {
        try
        {
            if (w.Request.Youtube is not null) { await RunYoutubeAsync(w, token).ConfigureAwait(false); return; }
            if (w.Request.StreamKind != StreamKind.None && await RunStreamAsync(w, token).ConfigureAwait(false)) return; // false = the stream turned out to be one plain file: carry on below
            if (w.Request.Audio is not null) { await RunPairAsync(w, token).ConfigureAwait(false); return; } // 2.1.0: a video-only file and its sound, joined into one file
            await RunPlainAsync(w, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            lock (gate)
            {
                if (!w.Removed && w.Job.Status is "Downloading" or "Processing")
                {
                    w.Job.Status = "Failed"; w.Job.Error = ex.Message; if (ex is not WrongContentException { DetectedStream: not StreamKind.None }) w.Request = w.Request with { Cookie = null }; // a playlist that came back instead of a file keeps its cookie in memory (never saved: a Failed job is stored without it) so "Download as stream" can send it again
                    if (ex is StalledException stalledEx) { w.Job.ErrorCode = stalledEx.NoAnswer ? NoAnswerCode : StalledCode; w.Job.ErrorStatus = stalledEx.Seconds; }
                    if (ex is FileChangedException) w.Job.ErrorCode = FileChangedCode;
                    if (ex is PairJoinException pairJoin) w.Job.ErrorCode = pairJoin.ToolMissing ? PairToolCode : PairJoinCode;
                    if (ex is FtpException ftpFailure) w.Job.ErrorCode = ftpFailure.Code;
                    if (ex is ChecksumMismatchException) { w.Job.ErrorCode = ChecksumCode; RejectUsedMirrors(w); ResetParts(w); }
                    if (ex is InsufficientDiskSpaceException space) { w.Job.ErrorCode = DiskSpaceCode; w.Job.ErrorExpectedBytes = space.NeededBytes; w.Job.ErrorReceivedBytes = space.FreeBytes; }
                    if (ex is HttpRequestException { StatusCode: { } failedStatus })
                    {
                        w.Job.ErrorCode = CompatibilityLadder.HttpStatusError; w.Job.ErrorStatus = (int)failedStatus;
                        if (w.Job.Attempts is { Length: > 0 } trail) w.Job.Error = ex.Message.TrimEnd('.') + ". " + trail;
                    }
                    if (ex is WrongContentException wrong) { w.Job.ErrorCode = ContentGuard.WrongContent; w.Job.ErrorReceivedBytes = wrong.ReceivedBytes; w.Job.ErrorExpectedBytes = wrong.ExpectedBytes; w.Job.ErrorRedirected = wrong.Redirected; w.Job.StreamDetected = wrong.DetectedStream != StreamKind.None; w.Job.DetectedStream = wrong.DetectedStream; if (w.Request.StreamKind == StreamKind.None) ResetParts(w); }
                    else if (ex is YoutubeException youtube) { w.Job.ErrorCode = youtube.Code; if (youtube.Code == "youtube.rate") PausePackageLocked(w); }
                    else if (ex is StreamException stream) { w.Job.ErrorCode = stream.Code; w.Job.ErrorSegment = stream.Segment; }
                    else if (ex is StreamSegmentMissingException missing) { w.Job.ErrorCode = StreamCodes.SegmentMissing; w.Job.ErrorSegment = missing.Segment; w.Job.ErrorStatus = missing.Status; }
                }
            }
        }
        finally
        {
            bool removed, finished = false;
            lock (gate)
            {
                if (w.Job.Status is "Downloading" or "Processing") w.Job.Status = "Paused";
                if (!w.Removed && w.Job.Status != "Completed") ReconcileParts(w);
                w.Job.SpeedBytesPerSecond = 0; w.Job.ProcessedBytes = 0;
                w.AttemptCts = null; w.Cancellation?.Dispose(); w.Cancellation = null; w.Runner = null; activeJobs.Remove(w);
                removed = w.Removed;
                if (!removed && w.Job.Status == "Completed" && !disposed) { try { OnSlotFreedByCompletionLocked(w); } catch (IOException ex) { LastPersistenceError = ex.Message; } }
                finished = !removed && w.Job.Status == "Completed" && w.Request.Checksum is not null;
                try { SaveLocked(); } catch (Exception ex) { LastPersistenceError = ex.Message; }
            }
            if (finished) StartChecksumCheck(w); // 2.1.0: a pasted checksum is checked in the background after Processing
            if (removed) DeletePairFolder(w); // 2.1.0: the halves of a removed pair
            if (removed) await DeletePartialRetryAsync(w).ConfigureAwait(false); // 2.0.0: handles may still be closing; retry, and remember what could not be removed for the next start
            Notify();
        }
    }

    /// <summary>One plain file transfer (HTTP or FTP): probe, parts, the stall and retry rules, then Processing. 2.1.0: also each half of a video+audio pair.</summary>
    private async Task RunPlainAsync(Work w, CancellationToken token)
    {
        var memory = MemoryOf(w.Request.Url);
        lock (gate)
        {
            w.Ladder = new LadderState(memory.Working ?? default);
            w.Trail.Clear(); w.Job.Attempts = null; w.BadThisRun.Clear(); w.ActiveUrl = null; w.SwitchRequested = false;
            w.ConnLimit = Math.Min(w.ConnLimit > 0 ? w.ConnLimit : options.MaxSegments, memory.MaxConnections ?? int.MaxValue);
        }
        var stall = new StallState();
        lock (gate) { w.Job.NoticeCode = null; w.Job.Notice = null; w.Job.NoticeNumber = 0; }
        foreach (var seg in w.Segments) seg.Reason = null;
        for (var attempt = 0; ; attempt++)
        {
            using var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(token); // 2.0.0: a switch of source stops this attempt only
            var attemptToken = attemptCts.Token;
            lock (gate) w.AttemptCts = attemptCts;
            try
            {
                token.ThrowIfCancellationRequested();
                Probe probe;
                lock (gate) { w.Probing = true; w.Job.ResumeSupported = null; }
                try { probe = IsFtp(w) ? await FtpProbeAsync(w, attemptToken).ConfigureAwait(false) : await ProbeOrSavedAsync(w, attemptToken).ConfigureAwait(false); }
                finally { lock (gate) w.Probing = false; }
                lock (gate) w.Job.ResumeSupported = probe.Ranges;
                if (probe.Description is not null) SettleName(w, probe.Description, null);
                if (probe.Open is not null)
                {
                    // The first answer is already the whole file (the server ignores Range, or a plain request was the one that worked): it is the single connection.
                    using (probe.Open) { ResetParts(w); await DownloadStreamingAsync(w, attemptToken, probe.Open).ConfigureAwait(false); }
                }
                else if (probe.Ranges)
                {
                    PrepareSegments(w, probe);
                    try { await DownloadSegmentsAsync(w, probe, attemptToken).ConfigureAwait(false); }
                    catch (RangeRejectedException) when (probe.SourceUrl is null)
                    {
                        lock (gate) w.Job.ResumeSupported = false;
                        ResetParts(w);
                        await DownloadStreamingAsync(w, token).ConfigureAwait(false);
                    }
                }
                else { ResetParts(w); await DownloadStreamingAsync(w, token).ConfigureAwait(false); }
                token.ThrowIfCancellationRequested();
                lock (gate) { w.AttemptCts = null; w.SwitchRequested = false; } // from here on the pieces are joined: no more switching
                await PublishAsync(w, token).ConfigureAwait(false);
                break;
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested && TakeSwitch(w)) { attempt--; } // the user picked another source: go on from the saved parts
            catch (Exception ex) when (!token.IsCancellationRequested && FailOver(w, ex)) { attempt--; } // the source failed: Automatic tries the next one without using up a retry
            catch (StalledException stalled) when (!token.IsCancellationRequested && w.Request.StreamKind == StreamKind.None && NoteStall(w, stall, stalled, memory))
            {
                attempt--; // a silent host is waited out on its own schedule and does not use up the ordinary retries
                await Task.Delay(stall.Delay, token).ConfigureAwait(false);
            }
            catch (Exception ex) when (!token.IsCancellationRequested && IsRetryable(ex) && attempt < options.RetryCount && w.Request.StreamKind == StreamKind.None)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(Math.Min(4000, 250 * (1 << attempt))), token).ConfigureAwait(false);
            }
        }
    }

    private static ExpectedContent ExpectedFor(Work w) => new(w.Request.ExpectedSize, w.Request.ExpectedMime, w.NameWasOpen || w.Request.Audio is not null ? null : w.Job.FileName); // an open (automatic) name carries no information about the content; 2.1.0: neither does the final name of a pair (each half has its own type)

    private static string? AnnouncedName(HttpResponseMessage response) => FileNameResolver.FromContentDisposition(RawHeader(response, "Content-Disposition"));

    /// <summary>Refuses a reply that is a web page (or far smaller than the size the browser reported) when a file was asked for.</summary>
    private static void GuardHeaders(Work w, HttpResponseMessage response)
    {
        long? declared = response.Content.Headers.ContentRange?.Length ?? response.Content.Headers.ContentLength;
        if (ContentGuard.CheckHeaders(ExpectedFor(w), RawHeader(response, "Content-Type"), declared, AnnouncedName(response)) is { } wrong) throw wrong;
    }

    private static void GuardHead(Work w, ReadOnlySpan<byte> head, long? length, HttpResponseMessage response)
    {
        if (w.Request.StreamKind == StreamKind.None && ContentGuard.CheckStream(head, length) is { } stream) throw stream;
        if (ContentGuard.CheckHead(ExpectedFor(w), head, length, AnnouncedName(response)) is { } wrong) throw wrong;
    }

    // A refusal in the 400s (except "timed out" and "slow down") will not change by asking again the same way; the compatibility ladder already tried other shapes.
    private static bool IsRetryable(Exception ex) => ex is HttpRequestException { StatusCode: { } status } ? (int)status is >= 500 or 408 or 429
        : ex is (IOException and not InsufficientDiskSpaceException and not ChecksumMismatchException and not FileChangedException and not FtpException { Fatal: true }) or HttpRequestException or OperationCanceledException;

    private HttpRequestMessage Request(Work w, RequestVariant variant = default) => BuildMessage(HttpMethod.Get, w.Request, variant);

    /// <summary>The request every transfer starts from: the identity (browser's own or the engine's default), Accept-Language, Referer and Cookie of the job.</summary>
    private HttpRequestMessage BuildMessage(HttpMethod method, DownloadRequest request, RequestVariant variant)
    {
        var message = new HttpRequestMessage(method, request.Url);
        message.Headers.AcceptEncoding.ParseAdd("identity");
        message.Headers.TryAddWithoutValidation("User-Agent", RequestIdentity.UserAgentFor(options.Identity, options.CustomUserAgent, request.UserAgent, variant.BrowserIdentity));
        message.Headers.TryAddWithoutValidation("Accept", request.Accept ?? RequestIdentity.DefaultAccept);
        message.Headers.TryAddWithoutValidation("Accept-Language", request.AcceptLanguage ?? options.AcceptLanguage ?? RequestIdentity.DefaultAcceptLanguage());
        switch (variant.Referer)
        {
            case RefererMode.Original when request.Referer != null: message.Headers.Referrer = new Uri(request.Referer); break;
            case RefererMode.SiteRoot: message.Headers.Referrer = new Uri(new Uri(request.Url).GetLeftPart(UriPartial.Authority) + "/"); break;
        }
        if (request.Cookie != null) message.Headers.Add("Cookie", request.Cookie);
        return message;
    }

    private HostMemory MemoryOf(string url) => hosts.GetOrAdd(new Uri(url).Authority, _ => new HostMemory());

    private void AddTrail(Work w, string text)
    {
        lock (gate) { w.Trail.Add(text); w.Job.Attempts = string.Join(", ", w.Trail); }
    }

    /// <summary>Sends the first request of a transfer (the ranged probe, or a plain GET) and, while the answer is a refusal that a different request shape often cures,
    /// tries the next shape of the compatibility ladder: without Range, browser identity, the site's root as referer, no referer. At most
    /// <see cref="CompatibilityLadder.MaxAttempts"/> attempts for a job run, a short pause between them (Retry-After honoured up to ten seconds). The shape that worked is
    /// remembered for the job and, in memory, for the site. The address and the route of the connection are never changed.</summary>
    private async Task<(HttpResponseMessage Response, RequestVariant Variant)> SendFirstAsync(Work w, bool withRange, CancellationToken token)
    {
        var memory = MemoryOf(w.Request.Url);
        var url = new Uri(w.Request.Url);
        RequestVariant variant; LadderState ladder;
        lock (gate) { ladder = w.Ladder; variant = ladder.Current; }
        if (!withRange && !variant.NoRange) variant = variant with { NoRange = true };
        var mentioned = variant; string? forced = null;
        var baseline = default(RequestVariant) with { NoRange = !withRange };
        var remembered = variant != baseline && ladder.Used == 0 ? variant : (RequestVariant?)null; // started from what worked for this site earlier
        while (true)
        {
            int number; lock (gate) number = ++ladder.Used;
            using var request = Request(w, variant);
            if (!variant.NoRange) request.Headers.Range = new RangeHeaderValue(0, 0);
            var response = await SendAsync(request, token, ExpectedFor(w)).ConfigureAwait(false);
            var change = forced ?? CompatibilityLadder.Describe(number == 1 ? baseline : mentioned, variant); forced = null;
            AddTrail(w, CompatibilityLadder.Label(number, change, ((int)response.StatusCode).ToString(System.Globalization.CultureInfo.InvariantCulture)));
            mentioned = variant;
            var challenge = response.Headers.WwwAuthenticate.Count > 0;
            RequestVariant? next = null;
            if (CompatibilityLadder.IsLadderStatus(response.StatusCode, challenge) && number < CompatibilityLadder.MaxAttempts)
            {
                // What worked for the site earlier does not any more: forget it and climb from the plain request.
                if (remembered is not null && variant == remembered) { memory.Working = null; lock (gate) ladder.Current = baseline; remembered = null; next = baseline; forced = "plain request"; }
                else next = CompatibilityLadder.Next(variant, options.Identity, w.Request.Referer, url);
            }
            if (next is null)
            {
                lock (gate) ladder.Current = variant; // a repeat of this first request (transient-error retry) starts from the shape reached, it does not climb again
                // Only a shape that was reached by a refusal (or already remembered) is kept; a plain success remembers nothing.
                if (response.IsSuccessStatusCode && variant != baseline) memory.Working = variant;
                return (response, variant);
            }
            var delay = CompatibilityLadder.Delay(response.StatusCode, response.Headers.RetryAfter, DateTimeOffset.UtcNow, options.LadderPause, options.MaxRetryAfter);
            response.Dispose();
            variant = next.Value;
            await Task.Delay(delay, token).ConfigureAwait(false);
        }
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token, ExpectedContent? expected = null)
    {
        var current = request;
        try
        {
            for (var hop = 0; ; hop++)
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(options.RequestTimeout);
                var clock = Stopwatch.StartNew();
                HttpResponseMessage response;
                try { response = await client.SendAsync(current, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (timeout.IsCancellationRequested && !token.IsCancellationRequested) { throw new StalledException(WaitSeconds(), true); }
                latencies.AddOrUpdate(response, (int)Math.Min(int.MaxValue, clock.ElapsedMilliseconds));
                if (response.StatusCode is not (HttpStatusCode.MovedPermanently or HttpStatusCode.Redirect or HttpStatusCode.SeeOther or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect) || response.Headers.Location == null)
                    return response;
                var next = new Uri(current.RequestUri!, response.Headers.Location);
                response.Dispose();
                if (hop >= 9 || next.Scheme is not ("http" or "https")) throw new HttpRequestException("Invalid redirect or redirect limit exceeded.");
                RedirectRules.EnsureNotDowngrade(current.RequestUri!, next);
                if (expected is not null && ContentGuard.CheckRedirect(expected, request.RequestUri!, current.RequestUri!, next) is { } toPage) throw toPage; // a file was asked for and the site sends the browser to one of its own pages
                var redirected = new HttpRequestMessage(request.Method, next);
                var crossOrigin = !RedirectRules.SameOrigin(next, request.RequestUri!);
                foreach (var header in request.Headers)
                {
                    // Cookies captured by Chrome belong to the original origin only. The page address (Referer) is not handed to another origin either, but the page's origin is: that is what a
                    // browser sends across origins by default (strict-origin-when-cross-origin), and download hosts behind a signed redirect often refuse a request with no Referer at all (1.12.0).
                    if (crossOrigin && header.Key.Equals("Cookie", StringComparison.OrdinalIgnoreCase)) continue;
                    if (crossOrigin && header.Key.Equals("Referer", StringComparison.OrdinalIgnoreCase))
                    {
                        if (request.Headers.Referrer is { IsAbsoluteUri: true } page && (page.Scheme == "http" || page.Scheme == "https") && !(page.Scheme == "https" && next.Scheme == "http"))
                            redirected.Headers.Referrer = new Uri(page.GetLeftPart(UriPartial.Authority) + "/");
                        continue;
                    }
                    redirected.Headers.TryAddWithoutValidation(header.Key, header.Value);
                }
                if (current != request) current.Dispose();
                current = redirected;
            }
        }
        finally { if (current != request) current.Dispose(); }
    }

    private async Task<Probe> ProbeAsync(Work w, CancellationToken token)
    {
        var (response, _) = await SendFirstAsync(w, true, token).ConfigureAwait(false);
        if (response.IsSuccessStatusCode) RecordServer(w, response);
        var keep = false;
        try
        {
            if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable) return new Probe(false, 0, null, null, response.RequestMessage?.RequestUri?.AbsoluteUri ?? w.Request.Url, Describe(response, Array.Empty<byte>()));
            response.EnsureSuccessStatusCode();
            GuardHeaders(w, response);
            // A plain GET answered 200 (it had no Range, or the server ignores Range): that answer is the whole file and becomes the single connection; nothing is requested a second time.
            if (response.StatusCode == HttpStatusCode.OK)
            {
                keep = true;
                return new Probe(false, response.Content.Headers.ContentLength ?? 0, null, null, response.RequestMessage?.RequestUri?.AbsoluteUri ?? w.Request.Url, Describe(response, Array.Empty<byte>()), response);
            }
            return await ReadProbeAsync(w, response, token).ConfigureAwait(false);
        }
        finally { if (!keep) response.Dispose(); }
    }

    private async Task<Probe> ReadProbeAsync(Work w, HttpResponseMessage response, CancellationToken token)
    {
        var range = response.Content.Headers.ContentRange;
        var etag = response.Headers.ETag is { IsWeak: false } tag ? tag.ToString() : null;
        var modified = response.Content.Headers.LastModified;
        // Use a conservative sixty-second Date/Last-Modified separation to avoid
        // clock skew (stricter than RFC 9110 8.8.2.2). Never use a weak ETag.
        if (etag == null && (response.Headers.ETag != null || response.Headers.Date == null ||
            modified == null || response.Headers.Date.Value - modified.Value < TimeSpan.FromSeconds(60))) modified = null;
        var length = range?.Length ?? response.Content.Headers.ContentLength ?? 0;
        byte? first = null;
        var valid = response.StatusCode == HttpStatusCode.PartialContent && range?.Unit == "bytes" &&
            range.From == 0 && range.To == 0 && range.Length > 0 &&
            (response.Content.Headers.ContentLength == null || response.Content.Headers.ContentLength == 1) &&
            response.Content.Headers.ContentEncoding.All(e => e.Equals("identity", StringComparison.OrdinalIgnoreCase)) &&
            (etag != null || modified != null);
        if (valid)
        {
            using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            var buffer = new byte[2];
            var count = await ReadAsync(stream, buffer.AsMemory(0, 1), token).ConfigureAwait(false);
            var extra = await ReadAsync(stream, buffer.AsMemory(1, 1), token).ConfigureAwait(false);
            valid = count == 1 && extra == 0; first = buffer[0];
        }
        return new Probe(valid, length, etag, modified, response.RequestMessage?.RequestUri?.AbsoluteUri ?? w.Request.Url, Describe(response, Array.Empty<byte>()), null, ExtrasOf(response, valid ? first : null));
    }

    private void PrepareSegments(Work w, Probe probe)
    {
        lock (gate)
        {
            var identityChanged = w.Total != probe.Length || w.ETag != probe.ETag || w.Modified != probe.Modified;
            // 2.1.0: another file than the one the saved parts belong to is never replaced silently: with bytes on disk the job stops and asks (the parts stay until the user agrees).
            if (identityChanged && (w.ETag is not null || w.Modified is not null) && w.Segments.Sum(x => x.Done) > 0 && ValidSegments(w)) throw new FileChangedException();
            if (identityChanged || (w.ResolvedUrl != null && w.ResolvedUrl != probe.ResolvedUrl) || !ValidSegments(w)) ResetParts(w);
            foreach (var each in w.Segments) { each.Verified = false; each.Reason = null; }
            if (w.Segments.Count == 0 && w.Segments.Sum(x => x.Done) == 0) w.PartsRoot = null;
            PreparePartsRoot(w);
            if (w.Segments.Count == 0)
            {
                var count = (int)Math.Min(LimitOf(w), Math.Max(1, probe.Length / options.MinimumSegmentSize));
                var size = probe.Length / count;
                for (var i = 0; i < count; i++) w.Segments.Add(new Segment { PartId = i, Start = i * size, Length = i == count - 1 ? probe.Length - i * size : size });
            }
            w.Total = probe.Length; w.ETag = probe.ETag; w.Modified = probe.Modified; w.ResolvedUrl = probe.ResolvedUrl;
            EnsureDiskSpace(w, probe.Length, w.Segments.Sum(x => x.Done), w.Segments.Max(x => x.Length));
            for (var i = 0; i < w.Segments.Count; i++)
            {
                var segment = w.Segments[i];
                var path = PartFile(w, segment.PartId!.Value);
                var length = File.Exists(path) ? new FileInfo(path).Length : 0;
                segment.Done = Math.Min(segment.Done, Math.Min(length, segment.Length));
                if (File.Exists(path)) { using var file = new FileStream(path, FileMode.Open, FileAccess.Write); file.SetLength(segment.Done); }
            }
            UpdateProgressLocked(w); SaveLocked();
        }
    }

    private static bool ValidSegments(Work w)
    {
        if (w.Segments.Count > MaximumShards || w.Segments.Any(s => s.PartId is null or < 0 or >= MaximumShards) ||
            w.Segments.Select(s => s.PartId).Distinct().Count() != w.Segments.Count) return false;
        long offset = 0;
        foreach (var s in w.Segments)
        {
            if (s.Start != offset || s.Length <= 0 || s.Done < 0 || s.Done > s.Length || s.Length > w.Total - offset) return false;
            offset += s.Length;
        }
        return w.Segments.Count > 0 && offset == w.Total;
    }

    /// <summary>2.1.0: one connection for one part. A part that is resumed inside is first compared with the server (the last up to 64 KB on disk against the same bytes from the server); when they differ
    /// the part is emptied and fetched from its start, with a plain note in the details. Other parts are untouched.</summary>
    private async Task SegmentAsync(Work w, Segment segment, Probe probe, CancellationToken token)
    {
        if (segment.Done == segment.Length) return;
        segment.Reason = null; // memory-only flags: no lock on the transfer's start-up path
        if (await SegmentOnceAsync(w, segment, probe, token).ConfigureAwait(false)) return;
        await SegmentOnceAsync(w, segment, probe, token).ConfigureAwait(false); // the part was emptied: this time it starts from byte 0 and there is nothing to compare
    }

    /// <summary>Longest stretch of the part on disk that is compared with the server before a resume goes on.</summary>
    public const int OverlapBytes = 64 * 1024;

    /// <summary>False when the bytes on disk did not match the server (the part is emptied and the caller asks again); true when the part was written to its end.</summary>
    private async Task<bool> SegmentOnceAsync(Work w, Segment segment, Probe probe, CancellationToken token)
    {
        if (probe.Ftp) return await FtpSegmentOnceAsync(w, segment, token).ConfigureAwait(false);
        var start = segment.Start + segment.Done;
        var end = segment.Start + segment.Length - 1;
        var overlap = segment.Done > 0 && !segment.Verified ? (int)Math.Min(OverlapBytes, segment.Done) : 0;
        var requested = start - overlap;
        var foreign = probe.SourceUrl is not null; // 2.0.0: a mirror: its size was checked, the validators of the original address do not apply
        using var request = foreign ? MirrorRequest(w, probe.SourceUrl!, CurrentVariant(w) with { NoRange = false }) : Request(w, CurrentVariant(w) with { NoRange = false });
        request.Headers.Range = new RangeHeaderValue(requested, end);
        // 2.1.0: every ranged request carries the validator the saved parts were made with (the probe's, which equals the saved one: a different one stopped the job before this point).
        if (!foreign) request.Headers.IfRange = probe.ETag != null ? new RangeConditionHeaderValue(probe.ETag) : new RangeConditionHeaderValue(probe.Modified!.Value);
        using var response = await SendAsync(request, token, ExpectedFor(w)).ConfigureAwait(false);
        if (response.StatusCode != HttpStatusCode.PartialContent)
        {
            // A whole-file answer to a request with If-Range means the file is not the one the parts belong to. With bytes on disk the job stops and asks; with nothing saved the old fallback applies.
            if (response.StatusCode == HttpStatusCode.OK && !foreign) { lock (gate) { segment.Reason = "changed"; if (w.Segments.Sum(x => x.Done) > 0) throw new FileChangedException(); } }
            if (response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable) { lock (gate) segment.Reason ??= "range"; throw new RangeRejectedException(); }
            // The first request worked, so a refusal now is most likely a limit on connections for this link: the coordinator lowers the number of connections and retries.
            if (CompatibilityLadder.IsConnectionLimitStatus(response.StatusCode)) throw new SegmentRefusedException(response.StatusCode, CompatibilityLadder.Delay(response.StatusCode, response.Headers.RetryAfter, DateTimeOffset.UtcNow, options.LadderPause, options.MaxRetryAfter));
            response.EnsureSuccessStatusCode();
        }
        var range = response.Content.Headers.ContentRange;
        if ((!foreign && response.RequestMessage?.RequestUri?.AbsoluteUri != probe.ResolvedUrl) || range?.Unit != "bytes" || range.From != requested || range.To != end || range.Length != probe.Length ||
            (response.Content.Headers.ContentLength != null && response.Content.Headers.ContentLength != end - requested + 1) ||
            response.Content.Headers.ContentEncoding.Any(e => !e.Equals("identity", StringComparison.OrdinalIgnoreCase)) ||
            (!foreign && (probe.ETag != null ? response.Headers.ETag?.ToString() != probe.ETag : response.Content.Headers.LastModified != probe.Modified)))
        {
            lock (gate) segment.Reason = "changed";
            throw new RangeRejectedException();
        }
        using var input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        return await PumpSegmentAsync(w, segment, input, overlap, true, token).ConfigureAwait(false);
    }

    /// <summary>2.1.0: writes one part from a stream that starts at the saved position less <paramref name="overlap"/> bytes: those bytes are compared with the part file first (a mismatch empties the part and returns false), the rest is written until the part is full. Shared by HTTP ranges and FTP.</summary>
    private async Task<bool> PumpSegmentAsync(Work w, Segment segment, Stream input, int overlap, bool checkTrailing, CancellationToken token)
    {
        var buffer = new byte[63488];
        if (overlap > 0)
        {
            var fresh = new byte[overlap]; var got = 0;
            while (got < overlap)
            {
                var n = await ReadAsync(input, fresh.AsMemory(got, overlap - got), token).ConfigureAwait(false);
                if (n == 0) throw new IOException("The server truncated a range response.");
                got += n;
            }
            var saved = new byte[overlap];
            await using (var check = new FileStream(PartFile(w, segment.PartId!.Value), FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1, FileOptions.Asynchronous))
            {
                check.Position = segment.Done - overlap;
                var read = 0;
                while (read < overlap) { var n = await check.ReadAsync(saved.AsMemory(read, overlap - read), token).ConfigureAwait(false); if (n == 0) break; read += n; }
                if (read < overlap) saved = Array.Empty<byte>();
            }
            if (!fresh.AsSpan().SequenceEqual(saved))
            {
                int number;
                lock (gate)
                {
                    number = w.Segments.IndexOf(segment) + 1;
                    segment.Done = 0; segment.Verified = true; segment.Reason = "mismatch"; UpdateProgressLocked(w);
                    w.Job.NoticeCode = "part-mismatch"; w.Job.NoticeNumber = number; w.Job.Notice = $"Part {number} did not match the server, fetching it again.";
                    AddTrail(w, $"Part {number} did not match the server, fetched again");
                }
                await using (var empty = new FileStream(PartFile(w, segment.PartId!.Value), FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read)) empty.SetLength(0);
                return false;
            }
        }
        segment.Verified = true;
        await using var output = new FileStream(PartFile(w, segment.PartId!.Value), FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read, 1, FileOptions.Asynchronous);
        output.SetLength(segment.Done); output.Position = segment.Done;
        long nextSpaceCheck = segment.Done + options.SpaceCheckIntervalBytes;
        while (segment.Done < segment.Length)
        {
            var read = await ReadAsync(input, buffer.AsMemory(0, (int)Math.Min(buffer.Length, segment.Length - segment.Done)), token).ConfigureAwait(false);
            if (read == 0) throw new IOException("The server truncated a range response.");
            await ThrottleAsync(w, read, token).ConfigureAwait(false);
            await output.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
            lock (gate) { segment.Done += read; UpdateProgressLocked(w); }
            if (segment.Done >= nextSpaceCheck)
            {
                nextSpaceCheck = segment.Done + options.SpaceCheckIntervalBytes;
                long done, largest; lock (gate) { done = w.Segments.Sum(x => x.Done); largest = w.Segments.Max(x => x.Length); }
                EnsureDiskSpace(w, w.Total, done, largest); // 2.0.0: a drive that fills up while the transfer runs stops it with the drive and the numbers
            }
        }
        if (checkTrailing && await ReadAsync(input, buffer.AsMemory(0, 1), token).ConfigureAwait(false) != 0) throw new RangeRejectedException();
        await output.FlushAsync(token).ConfigureAwait(false);
        return true;
    }

    private RequestVariant CurrentVariant(Work w) { lock (gate) return w.Ladder.Current; }

    /// <summary>Connections this job may use now: the engine's limit, lowered when the server refused parallel connections.</summary>
    private int LimitOf(Work w) => w.Request.StreamKind != StreamKind.None ? (w.StreamLimit > 0 ? w.StreamLimit : options.StreamConnections) : w.ConnLimit > 0 ? Math.Min(w.ConnLimit, options.MaxSegments) : options.MaxSegments;

    private async Task DownloadStreamingAsync(Work w, CancellationToken token, HttpResponseMessage? open = null)
    {
        lock (gate) w.Streaming = true;
        try { await DownloadStreamingBodyAsync(w, token, open).ConfigureAwait(false); }
        finally { lock (gate) { w.Streaming = false; foreach (var s in w.Segments) s.Active = false; } }
    }

    private async Task DownloadStreamingBodyAsync(Work w, CancellationToken token, HttpResponseMessage? open)
    {
        if (IsFtp(w)) { await FtpStreamAsync(w, token).ConfigureAwait(false); return; }
        // The first answer of the run is used as it is; otherwise a plain GET goes through the same compatibility ladder as the probe.
        var response = open ?? (await SendFirstAsync(w, false, token).ConfigureAwait(false)).Response;
        try { await StreamAsync(w, response, token).ConfigureAwait(false); }
        finally { if (open is null) response.Dispose(); }
    }

    private async Task StreamAsync(Work w, HttpResponseMessage response, CancellationToken token)
    {
        response.EnsureSuccessStatusCode();
        if (response.StatusCode == HttpStatusCode.PartialContent) throw new IOException("Unsolicited partial response to full download.");
        if (response.Content.Headers.ContentEncoding.Any(e => !e.Equals("identity", StringComparison.OrdinalIgnoreCase))) throw new IOException("Server ignored identity content encoding.");
        GuardHeaders(w, response);
        lock (gate) { if (w.Segments.Count == 0) w.PartsRoot = null; PreparePartsRoot(w); }
        var length = response.Content.Headers.ContentLength;
        EnsureDiskSpace(w, length, 0, length);
        var segment = new Segment { PartId = 0, Length = length ?? long.MaxValue, Active = true };
        long nextSpaceCheck = options.SpaceCheckIntervalBytes;
        lock (gate)
        {
            w.Segments = new List<Segment> { segment }; w.Total = length ?? 0;
            w.ETag = null; w.Modified = null; UpdateProgressLocked(w);
        }
        using var input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        await using var output = new FileStream(PartFile(w, 0), FileMode.Create, FileAccess.Write, FileShare.Read, 1, FileOptions.Asynchronous);
        var buffer = new byte[63488];
        bool first = true;
        while (true)
        {
            var read = await ReadAsync(input, buffer, token).ConfigureAwait(false);
            if (read == 0) break;
            if (first) { first = false; GuardHead(w, buffer.AsSpan(0, read), length, response); }
            if (length != null && read > length.Value - segment.Done) throw new IOException("Server exceeded declared content length.");
            await ThrottleAsync(w, read, token).ConfigureAwait(false);
            await output.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
            lock (gate) { segment.Done += read; UpdateProgressLocked(w); }
            if (segment.Done >= nextSpaceCheck) { nextSpaceCheck = segment.Done + options.SpaceCheckIntervalBytes; if (length == null) EnsureDiskSpace(w, null, segment.Done); else EnsureDiskSpace(w, length, segment.Done, length); } // no declared length: keep the free-space floor
        }
        if (length != null && segment.Done != length) throw new IOException("The server truncated the download.");
        await output.FlushAsync(token).ConfigureAwait(false);
        lock (gate) { w.Total = segment.Length = segment.Done; UpdateProgressLocked(w); }
    }

    /// <summary>Free space kept for streams without a declared length, and how often (bytes written) it is looked at.</summary>
    public const long UnknownLengthFloor = 100L * 1024 * 1024;

    private long? Free(string path)
    {
        try
        {
            if (options.FreeSpace is { } custom) return custom(path);
            var root = Path.GetPathRoot(Path.GetFullPath(path));
            if (string.IsNullOrEmpty(root) || root.StartsWith(@"\\", StringComparison.Ordinal)) return null; // network shares: unknown
            return new DriveInfo(root).AvailableFreeSpace;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or NotSupportedException) { return null; }
    }

    /// <summary>The error code of a job that stopped because a drive is short of space (2.0.0). The job keeps its parts; the user frees space and resumes.</summary>
    public const string DiskSpaceCode = "disk-space";
    /// <summary>2.0.0: the finished file did not match its published checksum (ErrorCode of the failed job).</summary>
    public const string ChecksumCode = "checksum";
    /// <summary>2.1.0: error codes of a job that stopped because the server went silent (ErrorStatus = seconds waited), did not answer a request, or serves a different file than the saved parts.</summary>
    public const string StalledCode = "stalled", NoAnswerCode = "no-answer", FileChangedCode = "file-changed";

    /// <summary>One drive that does not have the free space a download needs.</summary>
    public sealed record SpaceShortage(string Drive, long NeededBytes, long FreeBytes, bool IsTemporaryFolder);

    /// <summary>2.0.0: what a download of <paramref name="total"/> bytes needs on each drive, given where the parts go (the temporary folder, or next to the file) and where the file is joined (next to the file).
    /// Each part is deleted as soon as it is copied, so on one drive the need is the file plus the largest part; with the parts on another drive the file drive needs the file and the parts drive needs what is still to come.</summary>
    internal static Dictionary<string, (long Bytes, string Path)> SpaceNeeds(long total, long alreadyDownloaded, long largestPart, string partsPath, string joinPath)
    {
        var need = new Dictionary<string, (long Bytes, string Path)>(StringComparer.OrdinalIgnoreCase);
        void Add(string path, long bytes)
        {
            string root; try { root = Path.GetPathRoot(Path.GetFullPath(path)) ?? path; } catch (ArgumentException) { return; }
            need[root] = need.TryGetValue(root, out var e) ? (e.Bytes + bytes, e.Path) : (bytes, path);
        }
        Add(partsPath, Math.Max(0, total - alreadyDownloaded)); // the part files still to be written
        var sameDrive = string.Equals(Path.GetPathRoot(Path.GetFullPath(partsPath)), Path.GetPathRoot(Path.GetFullPath(joinPath)), StringComparison.OrdinalIgnoreCase);
        Add(joinPath, sameDrive ? Math.Min(total, largestPart) : total); // the joined file grows while the parts are deleted
        return need;
    }

    /// <summary>Drives that lack the space for a download of <paramref name="total"/> bytes saved in <paramref name="destinationFolder"/> (with the temporary folder when one is set); empty when it fits or the space is unknown.</summary>
    public IReadOnlyList<SpaceShortage> CheckSpace(long total, string destinationFolder, string? temporaryFolder = null, int segments = 0)
    {
        if (total <= 0) return Array.Empty<SpaceShortage>();
        var temp = temporaryFolder ?? TemporaryFolder;
        var join = Path.GetFullPath(destinationFolder);
        var parts = string.IsNullOrWhiteSpace(temp) ? join : Path.GetFullPath(temp);
        var count = segments > 0 ? segments : (int)Math.Min(options.MaxSegments, Math.Max(1, total / options.MinimumSegmentSize));
        var need = SpaceNeeds(total, 0, (total + count - 1) / count, parts, join);
        var list = new List<SpaceShortage>();
        var tempRoot = string.IsNullOrWhiteSpace(temp) ? null : Path.GetPathRoot(parts);
        foreach (var (root, (bytes, path)) in need)
        {
            if (bytes <= 0 || Free(path) is not { } free || free >= bytes) continue;
            list.Add(new SpaceShortage(root.TrimEnd('\\'), bytes, Math.Max(0, free), tempRoot is not null && string.Equals(root, tempRoot, StringComparison.OrdinalIgnoreCase) && !string.Equals(root, Path.GetPathRoot(join), StringComparison.OrdinalIgnoreCase)));
        }
        return list;
    }

    /// <summary>Free bytes of the drive that holds <paramref name="path"/>; null when unknown (a network share).</summary>
    public long? FreeBytes(string path) => Free(path);

    /// <summary>Fails the transfer early with a clear message when the declared size does not fit. Without a declared size a floor of free space is kept.</summary>
    private void EnsureDiskSpace(Work w, long? total, long alreadyDownloaded, long? joinCushion = null)
    {
        var parts = PartsSpacePath(w); var staging = StagingFile(w);
        Dictionary<string, (long Bytes, string Path)> need;
        if (total is { } known && known > 0)
        {
            var cushion = joinCushion ?? known; // streams join into a full second copy; a part-file download only needs room for the largest part
            need = SpaceNeeds(known, alreadyDownloaded, cushion, parts, staging);
        }
        else
        {
            need = new(StringComparer.OrdinalIgnoreCase);
            var root = Path.GetPathRoot(Path.GetFullPath(parts)) ?? parts;
            need[root] = (UnknownLengthFloor, parts);
        }
        foreach (var (root, (bytes, path)) in need)
        {
            if (bytes <= 0 || Free(path) is not { } free) continue;
            var required = bytes; // with an unknown length this is the free-space floor itself
            if (free < required) throw new InsufficientDiskSpaceException($"Not enough free disk space on {root.TrimEnd('\\')}: this download needs about {FormatSize(required)} and {FormatSize(Math.Max(0, free))} is free.", root.TrimEnd('\\'), required, Math.Max(0, free));
        }
    }
    private string PartsSpacePath(Work w) => w.PartsRoot ?? PlannedPartsRoot(w) ?? PartDirectory(w);
    private static string FormatSize(long bytes) => bytes >= 1L << 30 ? (bytes / (double)(1L << 30)).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " GB" : Math.Max(1, bytes >> 20) + " MB";

    private async Task<int> ReadAsync(Stream stream, Memory<byte> buffer, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(options.RequestTimeout);
        try { return await stream.ReadAsync(buffer, timeout.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !token.IsCancellationRequested) { throw new StalledException(WaitSeconds(), false); }
    }

    /// <summary>The no-data wait in whole seconds, for the failure text.</summary>
    private int WaitSeconds() => (int)Math.Max(1, Math.Round(options.RequestTimeout.TotalSeconds));

    private static readonly TimeSpan[] DefaultStallBackoff = { TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(60) };
    private sealed class StallState { public int Total, InARow; public long LastBytes = -1; public TimeSpan Delay; }

    /// <summary>2.1.0: the server went silent. True = try again after <c>state.Delay</c> (the parts are kept); false = give up with the plain message. The tries in a row start again whenever the bytes
    /// on disk grew since the last stall (a host that stalls now and then but keeps giving data is not a failure); from the second stall of a run the connections for this host step down.</summary>
    private bool NoteStall(Work w, StallState state, StalledException stalled, HostMemory memory)
    {
        var backoff = options.StallBackoff ?? DefaultStallBackoff;
        lock (gate)
        {
            var bytes = w.Segments.Sum(s => s.Done);
            state.InARow = bytes > state.LastBytes && state.LastBytes >= 0 ? 1 : state.InARow + 1;
            state.LastBytes = bytes; state.Total++;
            if (state.InARow > backoff.Count) return false;
            state.Delay = backoff[state.InARow - 1];
            var before = LimitOf(w);
            var steps = "";
            if (state.Total >= 2 && before > 1)
            {
                var after = CompatibilityLadder.ReduceConnections(before);
                w.ConnLimit = after; memory.MaxConnections = after; steps = $", connections {before} to {after}";
            }
            AddTrail(w, $"{(stalled.NoAnswer ? "No answer" : "No data")} for {stalled.Seconds} s, trying again in {(int)Math.Ceiling(state.Delay.TotalSeconds)} s (try {state.InARow} of {backoff.Count}){steps}");
        }
        return true;
    }

    private async Task ThrottleAsync(Work w, int bytes, CancellationToken token)
    {
        double target = 0;
        int version = -1;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            double seconds;
            lock (w.RateGate)
            {
                if (w.SpeedLimit == null) return;
                var now = Stopwatch.GetTimestamp();
                if (version != w.RateVersion)
                {
                    version = w.RateVersion;
                    target = w.NextWriteAt = Math.Max(w.NextWriteAt, now) + bytes * (double)Stopwatch.Frequency / w.SpeedLimit.Value;
                }
                seconds = (target - now) / Stopwatch.Frequency;
            }
            if (seconds <= 0) return;
            // Responsive to live rate changes, even at one byte/second.
            await Task.Delay(TimeSpan.FromSeconds(Math.Min(seconds, 0.25)), token).ConfigureAwait(false);
        }
    }

    /// <summary>2.0.0: the last step, called "Processing" in the app. The part files are copied one after another into one staging file next to the destination and each part is deleted as soon as it is copied,
    /// so the peak need on the file's drive is the file plus one part. The job shows percent, speed and time left while it runs; a cancel (Remove) cleans the staging file and what is left of the parts.</summary>
    private async Task PublishAsync(Work w, CancellationToken token)
    {
        var staging = StagingFile(w); EnsureWorkRoot(w);
        long all;
        lock (gate) all = w.Segments.Sum(s => s.Length);
        EnsureProcessingSpace(w, all);
        lock (gate)
        {
            if (w.Removed || w.Job.Status != "Downloading") throw new OperationCanceledException(token);
            w.Job.Status = "Processing"; w.Job.TotalBytes = all; w.Job.ProcessedBytes = 0; w.Job.SpeedBytesPerSecond = 0; w.Job.RemainingTime = null;
            w.HasSpeedSample = false; w.SampleAt = Stopwatch.GetTimestamp(); w.SampleBytes = 0;
            try { SaveLocked(); } catch (Exception ex) { LastPersistenceError = ex.Message; }
        }
        Notify();
        ExpectedHash? expected; lock (gate) expected = w.Expected;
        using var hasher = expected is not null && ExpectedHash.Name(expected.Algorithm) is { } hashName ? IncrementalHash.CreateHash(hashName) : null; // 2.0.0: checked while the parts are copied, no second read
        try
        {
            await using (var output = new FileStream(staging, FileMode.Create, FileAccess.Write, FileShare.None, 65536, FileOptions.Asynchronous))
            {
                var buffer = new byte[1 << 20];
                Segment[] order; lock (gate) order = w.Segments.ToArray();
                foreach (var s in order)
                {
                    if (s.Done != s.Length) throw new IOException("Incomplete segment cannot be published.");
                    var part = PartFile(w, s.PartId!.Value);
                    await using (var input = new FileStream(part, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan))
                    {
                        if (input.Length != s.Length) throw new IOException("Partial file length changed.");
                        while (true)
                        {
                            token.ThrowIfCancellationRequested();
                            var read = await input.ReadAsync(buffer, token).ConfigureAwait(false);
                            if (read == 0) break;
                            await ThrottleProcessingAsync(w, read, token).ConfigureAwait(false);
                            await output.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
                            hasher?.AppendData(buffer, 0, read);
                            lock (gate) w.Job.ProcessedBytes += read;
                        }
                    }
                    await output.FlushAsync(token).ConfigureAwait(false);
                    DeletePartFile(part); // the copy is safe in the staging file: give the space back now
                }
                await output.FlushAsync(token).ConfigureAwait(false);
                output.Flush(true);
            }
            if (hasher is not null && expected is not null)
            {
                if (!expected.Matches(hasher.GetHashAndReset())) throw new ChecksumMismatchException(expected.Algorithm);
                lock (gate) w.ChecksumVerified = true;
            }
            var stagedHead = ReadHead(staging);
            if (w.Request.StreamKind == StreamKind.None && ContentGuard.CheckStream(ReadHead(staging, 8192), new FileInfo(staging).Length) is { } streamPage) throw streamPage; // a playlist or manifest is never published as the file
            if (w.Request.AutoName || ExpectedFor(w).ExpectsFile)
            {
                if (ContentGuard.CheckHead(ExpectedFor(w), stagedHead, new FileInfo(staging).Length, null) is { } wrong) throw wrong; // never published under the requested name
            }
            if (w.Request.AutoName) SettleName(w, null, stagedHead);
            if (w.Request.Audio is not null) { await KeepPairHalfAsync(w, staging, token).ConfigureAwait(false); return; } // 2.1.0: a half of a pair waits in the pair folder for the join
            lock (gate)
            {
                token.ThrowIfCancellationRequested();
                if (w.Removed || w.Job.Status != "Processing") throw new OperationCanceledException(token);
                // Never overwrite a file that appeared after the name was reserved.
                var targetDir = Path.GetDirectoryName(w.Job.FilePath) ?? downloads;
                Directory.CreateDirectory(targetDir);
                for (var collision = 0; ; collision++)
                {
                    if (collision >= 10000) throw new IOException("Unable to reserve a destination filename.");
                    var name = AvailableName(w.Job.FileName, w, targetDir);
                    try { PlaceLocked(w, staging, name, targetDir); w.Job.FileName = name; w.Job.FilePath = Path.Combine(targetDir, name); break; }
                    catch (IOException) when (File.Exists(Path.Combine(targetDir, name))) { }
                }
                w.Job.Status = "Completed"; w.Job.Error = null; w.Job.ProcessedBytes = 0;
                w.MirrorUnverified = w.UsedMirror && !w.ChecksumVerified;
                w.Request = w.Request with { Cookie = null }; // the cookie is only needed while transferring
                SaveLocked();
            }
            await DeletePartialRetryAsync(w).ConfigureAwait(false);
        }
        finally { if (File.Exists(staging)) { try { File.Delete(staging); } catch (IOException) { RememberPending(new[] { WorkRootOf(w) }); } } }
    }

    private static void DeletePartFile(string path)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try { File.Delete(path); return; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Thread.Sleep(20 * (attempt + 1)); }
        }
    }

    /// <summary>The join needs the file's size on the file's drive (or the largest part when the parts are on the same drive and are deleted as they go).</summary>
    private void EnsureProcessingSpace(Work w, long total)
    {
        if (total <= 0) return;
        long largest; lock (gate) largest = w.Segments.Count == 0 ? total : w.Segments.Max(x => x.Length);
        var staging = StagingFile(w);
        var sameDrive = string.Equals(Path.GetPathRoot(Path.GetFullPath(PartDirectory(w))), Path.GetPathRoot(Path.GetFullPath(staging)), StringComparison.OrdinalIgnoreCase);
        var needed = sameDrive ? largest : total;
        if (Free(staging) is { } free && free < needed)
        {
            var root = (Path.GetPathRoot(Path.GetFullPath(staging)) ?? staging).TrimEnd('\\');
            throw new InsufficientDiskSpaceException($"Not enough free disk space on {root}: finishing this download needs about {FormatSize(needed)} and {FormatSize(Math.Max(0, free))} is free.", root, needed, Math.Max(0, free));
        }
    }

    /// <summary>Test seam: awaited after each block copied by the Processing step (null in the app: the join runs at disk speed).</summary>
    public Func<int, CancellationToken, Task>? ProcessingPace { get; set; }
    private Task ThrottleProcessingAsync(Work w, int bytes, CancellationToken token) => ProcessingPace is { } pace ? pace(bytes, token) : Task.CompletedTask;

    /// <summary>Moves a finished staging file into the folder under exactly this name (never overwrites) and marks it as downloaded from the internet.</summary>
    private void PlaceLocked(Work w, string staging, string name, string targetDir)
    {
        var full = Path.Combine(targetDir, name);
        File.Move(staging, full, false);
        if (options.MarkOfTheWeb) MarkOfTheWeb.TryApply(full, w.Request.Url, w.Request.Referer);
    }

    private void ResetParts(Work w)
    {
        lock (gate)
        {
            w.Job.SegmentsDone = 0; w.Job.SegmentsTotal = 0; w.Job.StreamNote = null; w.Job.AdditionalFiles = Array.Empty<string>();
            DeletePartial(w); w.PartsRoot = null; w.Segments.Clear(); w.Total = 0; w.ETag = null; w.Modified = null; w.ResolvedUrl = null;
            w.Job.TotalBytes = w.Job.DownloadedBytes = 0;
            w.Job.SpeedBytesPerSecond = 0; w.HasSpeedSample = false;
            w.SampleAt = Stopwatch.GetTimestamp(); w.SampleBytes = 0;
        }
    }
    private static void UpdateProgressLocked(Work w) { w.Job.TotalBytes = w.Total > 0 ? w.Total + w.PairBase + w.PairRest : 0; w.Job.DownloadedBytes = w.Segments.Sum(s => s.Done) + w.PairBase; } // 2.1.0: a pair shows one combined progress
    /// <summary>1.12.0: everything a transfer writes before the final rename (part files, the joined copy, stream pieces, the helper tool's temp) lives in one hidden work folder
    /// next to the file's destination, so a download to another drive never touches the system drive and the last step is a rename on the same volume. Only the small queue record stays in the state folder.</summary>
    internal const string WorkFolderSuffix = ".ndmpart";
    private string WorkRootOf(Work w)
    {
        // Lock-free fast path: part files are opened on the transfer hot path and must not wait for the coordinator's lock.
        var known = Volatile.Read(ref w.WorkRoot);
        if (known != null) return known;
        lock (gate)
        {
            if (w.WorkRoot == null)
            {
                var dir = Path.GetDirectoryName(w.Job.FilePath);
                w.WorkRoot = Path.Combine(string.IsNullOrEmpty(dir) ? downloads : dir, "." + w.Job.Id + WorkFolderSuffix);
            }
            return w.WorkRoot;
        }
    }
    private string EnsureWorkRoot(Work w)
    {
        var root = WorkRootOf(w);
        Directory.CreateDirectory(root);
        try { var a = File.GetAttributes(root); if ((a & FileAttributes.Hidden) == 0) File.SetAttributes(root, a | FileAttributes.Hidden); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException) { /* a share without attributes still works */ }
        return root;
    }
    /// <summary>Jobs started by an older version keep their part files in the state folder until they finish; everything else uses the work folder.</summary>
    private string PartDirectory(Work w)
    {
        if (w.WorkRoot == null && Volatile.Read(ref w.PartsRoot) == null)
        {
            var legacy = Path.Combine(state, w.Job.Id + ".parts");
            if (Directory.Exists(legacy)) return legacy;
        }
        return Path.Combine(Volatile.Read(ref w.PartsRoot) ?? WorkRootOf(w), "parts");
    }
    private string LegacyFolder(string id) => Path.Combine(state, id + ".parts");
    private string PartFile(Work w, int index) => Path.Combine(PartDirectory(w), index + ".part");
    private string StagingFile(Work w) => Path.Combine(WorkRootOf(w), "assemble.tmp");
    private string AvailableName(string name, Work? except = null, string? alsoDirectory = null)
    {
        var stem = Path.GetFileNameWithoutExtension(name); var extension = Path.GetExtension(name);
        for (var i = 0; i < 10000; i++)
        {
            var candidate = i == 0 ? name : stem + " (" + i + ")" + extension;
            if (!File.Exists(Path.Combine(downloads, candidate)) && !Directory.Exists(Path.Combine(downloads, candidate)) &&
                (alsoDirectory is null || (!File.Exists(Path.Combine(alsoDirectory, candidate)) && !Directory.Exists(Path.Combine(alsoDirectory, candidate)))) &&
                !jobs.Any(w => w != except && w.Job.FileName.Equals(candidate, StringComparison.OrdinalIgnoreCase))) return candidate;
        }
        throw new IOException("Unable to reserve a destination filename.");
    }
    private Work Find(string id) => jobs.FirstOrDefault(w => w.Job.Id == id) ?? throw new KeyNotFoundException(id);
    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(disposed, this);
    private static void ValidateRequest(DownloadRequest request)
    {
        if (FtpAddress.IsFtpScheme(request.Url))
        {
            try { FtpAddress.Parse(request.Url); } catch (FormatException ex) { throw new ArgumentException(ex.Message); }
            if (request.Youtube is not null || request.StreamKind != StreamKind.None || request.Subtitles is not null) throw new ArgumentException("An FTP address cannot be a stream or a YouTube video.");
            if (request.Password is { } pw && (pw.Length > FtpAddress.MaxPart || pw.Any(ch => ch < 0x20 || ch == 0x7F))) throw new ArgumentException("The FTP password is not allowed.");
        }
        else if (!Uri.TryCreate(request.Url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https")) throw new ArgumentException("Only absolute HTTP(S) and FTP(S) URLs are supported.");
        if (request.Checksum is not null && UserChecksum.FromSaved(request.Checksum) is null) throw new ArgumentException(NotAChecksum);
        if (request.Youtube is not null)
        {
            YoutubeUrls.Canonical(request.Url); request.Youtube.Validate();
            if (request.Cookie is not null || request.Referer is not null || request.StreamKind != StreamKind.None) throw new ArgumentException("YouTube jobs do not accept browser credentials or stream options.");
        }
        if (request.Subtitles is not null && (!request.Subtitles.IsValid || request.StreamKind == StreamKind.None || request.Youtube is not null)) throw new ArgumentException("Subtitles can only be requested for a stream or a YouTube selection.");
        if (request.Package != null && (request.Package.Length is 0 or > 120 || request.Package.Any(char.IsControl))) throw new ArgumentException("Invalid package name.");
        if (request.PackageSlots is { } slots && (slots is < 1 or > 4 || request.Package is null)) throw new ArgumentException("Invalid package concurrency.");
        if (request.Referer != null && (!Uri.TryCreate(request.Referer, UriKind.Absolute, out var referer) || referer.Scheme is not ("http" or "https"))) throw new ArgumentException("Invalid HTTP(S) referer.");
        if (request.PageUrl != null && !RefreshLink.ValidPage(request.PageUrl)) throw new ArgumentException("Invalid page address.");
        if (request.UserAgent != null && !RequestIdentity.IsHeaderValue(request.UserAgent, RequestIdentity.MaxUserAgent)) throw new ArgumentException("Invalid User-Agent.");
        if (request.Accept != null && !RequestIdentity.IsHeaderValue(request.Accept, RequestIdentity.MaxAccept)) throw new ArgumentException("Invalid Accept header.");
        if (request.AcceptLanguage != null && !RequestIdentity.IsHeaderValue(request.AcceptLanguage, RequestIdentity.MaxAcceptLanguage)) throw new ArgumentException("Invalid Accept-Language header.");
        if ((request.Cookie?.IndexOfAny(new[] { '\r', '\n' }) ?? -1) >= 0 || (request.Referer?.IndexOfAny(new[] { '\r', '\n' }) ?? -1) >= 0) throw new ArgumentException("Header values cannot contain newlines.");
    }
    private void SaveLocked()
    {
        var records = jobs.Select(w => new SavedWork
        {
            Id = w.Job.Id, Request = w.Request with { Cookie = null, Password = null }, PasswordProtected = w.Request.Password is { Length: > 0 } ftpPassword ? CookieVault.Protect(ftpPassword) : null, ChecksumState = w.Job.ChecksumState.Length == 0 ? null : w.Job.ChecksumState, ChecksumActual = w.Job.ChecksumActual, CookieProtected = w.Request.Cookie is { Length: > 0 } cookie && w.Job.Status is not ("Completed" or "Failed") ? CookieVault.Protect(cookie) : null,
            FileName = w.Job.FileName, Status = w.Job.Status,
            Total = w.Total, ETag = w.ETag, Modified = w.Modified, ResolvedUrl = w.ResolvedUrl, Segments = w.Segments,
            ScheduledAt = w.Job.ScheduledAt, Error = w.Job.Error, ErrorCode = w.Job.ErrorCode, ErrorReceivedBytes = w.Job.ErrorReceivedBytes, ErrorExpectedBytes = w.Job.ErrorExpectedBytes, ErrorRedirected = w.Job.ErrorRedirected, ErrorStatus = w.Job.ErrorStatus, Attempts = w.Job.Attempts, SpeedLimit = w.SpeedLimit,
            FilePath = w.Job.FilePath, AddedAt = w.Job.AddedAt, CompletedAt = w.Job.CompletedAt, StartedAt = w.Job.StartedAt,
            PairStage = w.PairStage, PairVideoUrl = w.PairVideo?.Url, PairVideoSize = w.PairVideo?.ExpectedSize, PairVideoMime = w.PairVideo?.ExpectedMime, PairVideoFile = w.PairVideoFile, PairAudioFile = w.PairAudioFile,
            StreamNote = w.Job.StreamNote, StreamSegments = w.Job.SegmentsTotal, StreamDone = w.Job.SegmentsDone, StreamDetected = w.Job.StreamDetected, DetectedStream = w.Job.DetectedStream, ErrorSegment = w.Job.ErrorSegment,
            AdditionalFiles = w.Job.AdditionalFiles.Count == 0 ? null : w.Job.AdditionalFiles.ToList(),
            WorkRoot = w.WorkRoot, PartsRoot = w.PartsRoot, QueueId = w.Job.QueueId,
            Mirrors = w.Mirrors.Count == 0 ? null : w.Mirrors.ToList(), LinkHistory = w.History.Count == 0 ? null : w.History.ToList(), MirrorChoice = w.MirrorChoice, ExpectedHash = w.Expected is null ? null : w.Expected.Algorithm + ":" + w.Expected.Hex, ExpectedTrusted = w.ExpectedTrusted,
            UsedMirrors = w.UsedMirrors.Count == 0 ? null : w.UsedMirrors.ToList(), MirrorUnverified = w.MirrorUnverified, ChecksumVerified = w.ChecksumVerified
        }).ToArray();
        var temporary = queuePath + ".tmp";
        using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        { JsonSerializer.Serialize(file, records, JsonOptions); file.Flush(true); }
        File.Move(temporary, queuePath, true);
        lastSave = DateTimeOffset.UtcNow; LastPersistenceError = null;
    }
    /// <summary>2.1.0: the last-write time of a finished file, used as the finish time of jobs saved before CompletedAt existed; null when the file is gone or unreadable.</summary>
    private static DateTimeOffset? FileTimeOf(string path)
    {
        try { return File.Exists(path) ? new DateTimeOffset(File.GetLastWriteTimeUtc(path), TimeSpan.Zero) : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return null; }
    }
    private void Restore()
    {
        if (!File.Exists(queuePath)) return;
        SavedWork[] records;
        try { records = JsonSerializer.Deserialize<SavedWork[]>(FileLimits.ReadAllTextCapped(queuePath, FileLimits.MaxQueueBytes, "queue.json")) ?? throw new JsonException("Empty queue."); }
        catch (JsonException ex) { throw new InvalidDataException("queue.json is corrupt; preserve or repair it before reopening the queue.", ex); }
        foreach (var r in records)
        {
            if (!Guid.TryParseExact(r.Id, "N", out _) || jobs.Any(w => w.Job.Id == r.Id) || r.Request == null || r.Total < 0 || r.Segments == null || r.Segments.Count > MaximumShards) throw new InvalidDataException("Invalid saved queue entry.");
            // Old queues used ordered index part files. Preserve those ids before any sort/split.
            if (r.Segments.All(s => s.PartId == null))
                for (var i = 0; i < r.Segments.Count; i++) r.Segments[i].PartId = i;
            // Cookie: the protected form wins; a plain cookie from an older queue.json is still accepted and is rewritten protected at the next save.
            var restoredCookie = CookieVault.TryUnprotect(r.CookieProtected) ?? r.Request.Cookie;
            r.Request = r.Request with { Cookie = string.IsNullOrEmpty(restoredCookie) ? null : restoredCookie, Password = CookieVault.TryUnprotect(r.PasswordProtected) };
            ValidateRequest(r.Request);
            if (r.Request.Youtube is not null) r.Request = r.Request with { Url = YoutubeUrls.Canonical(r.Request.Url) };
            var name = DownloadFileNames.Sanitize(r.FileName);
            // 1.16.0: a download of a scheduled queue stays queued across a restart, so a window that is open (or opens later) can start it.
            var status = r.Status is "Downloading" or "Processing" or "Queued" ? (QueueLocked(ResolveQueueLocked(r.QueueId)).Schedule is { Enabled: true } ? "Queued" : "Paused") : r.Status;
            if (status is not ("Paused" or "Scheduled" or "Queued" or "Completed" or "Failed")) status = "Paused";
            if (status is "Completed" or "Failed") r.Request = r.Request with { Cookie = null };
            var w = new Work
            {
                NameWasOpen = r.Request.AutoName, WorkRoot = SavedWorkRoot(r.WorkRoot), PartsRoot = SavedWorkRoot(r.PartsRoot),
                Request = r.Request, Total = r.Total, ETag = r.ETag, Modified = r.Modified,
                Segments = r.Segments, ResolvedUrl = r.ResolvedUrl, SpeedLimit = r.SpeedLimit is > 0 ? r.SpeedLimit : null,
                Job = new DownloadJob { IsYoutube = r.Request.Youtube is not null, Id = r.Id, Url = r.Request.Url, PageUrl = r.Request.PageUrl, Package = r.Request.Package, FileName = name, FilePath = SavedPath(r.FilePath, name) ?? Path.Combine(downloads, name), Status = status, ScheduledAt = r.ScheduledAt, Error = r.Error, ErrorCode = r.ErrorCode, ErrorReceivedBytes = r.ErrorReceivedBytes, ErrorExpectedBytes = r.ErrorExpectedBytes, ErrorRedirected = r.ErrorRedirected, ErrorStatus = r.ErrorStatus, Attempts = r.Attempts, Referer = r.Request.Referer, AddedAt = r.AddedAt, QueueId = ResolveQueueLocked(r.QueueId), PastedChecksum = UserChecksum.FromSaved(r.Request.Checksum)?.ToString(), ChecksumState = UserChecksum.FromSaved(r.Request.Checksum) is null || r.ChecksumState is not (ChecksumStates.Checking or ChecksumStates.Ok or ChecksumStates.Mismatch or ChecksumStates.Kept or ChecksumStates.Unreadable) ? "" : r.ChecksumState, ChecksumActual = r.ChecksumActual is { Length: <= 128 } actual && actual.All(Uri.IsHexDigit) ? actual : null,
                    Stream = r.Request.StreamKind, StreamNote = r.StreamNote, SegmentsTotal = r.StreamSegments, SegmentsDone = r.StreamDone, StreamDetected = r.StreamDetected, DetectedStream = r.DetectedStream, ErrorSegment = r.ErrorSegment,
                    AdditionalFiles = r.AdditionalFiles is { Count: > 0 } extra ? extra.Where(e => Path.IsPathFullyQualified(e)).ToArray() : Array.Empty<string>() }
            };
            if (r.LinkHistory is { Count: > 0 } history) w.History.AddRange(history.Where(h => Uri.TryCreate(h, UriKind.Absolute, out var hu) && hu.Scheme is "http" or "https" && h.Length <= RefreshLink.MaxAddress).Take(MaxLinkHistory));
            RestoreMirrors(w, r.Mirrors, r.MirrorChoice, r.ExpectedHash, r.ExpectedTrusted, r.UsedMirrors, r.MirrorUnverified, r.ChecksumVerified);
            RestorePairLocked(w, r); // 2.1.0: a video + sound pair goes on at its saved stage
            // 2.1.0: the finish time; the status setter stamped "now" above, so it is set here from the saved value, else (older queue files) from the file's last-write time.
            w.Job.StartedAt = r.StartedAt;
            w.Job.CompletedAt = status == "Completed" ? r.CompletedAt ?? FileTimeOf(w.Job.FilePath) : r.CompletedAt;
            if (status == "Completed") { w.Job.TotalBytes = w.Job.DownloadedBytes = r.Total; }
            else
            {
                if (r.Request.StreamKind != StreamKind.None || r.Request.Youtube is not null) { w.Job.TotalBytes = r.Total; w.Job.DownloadedBytes = 0; }
                else
                {
                    if (!ValidSegments(w)) { DeletePartial(w); w.PartsRoot = null; w.Segments.Clear(); w.Total = 0; }
                    if (r.Status == "Processing") ReconcileParts(w);
                    UpdateProgressLocked(w);
                }
            }
            jobs.Add(w);
        }
    }
    /// <summary>A saved path is trusted only when it is complete and still ends in the job's own file name.</summary>
    private static string? SavedWorkRoot(string? saved) => !string.IsNullOrWhiteSpace(saved) && Path.IsPathFullyQualified(saved) && saved.EndsWith(WorkFolderSuffix, StringComparison.Ordinal) ? saved : null;
    private static string? SavedPath(string? saved, string name) =>
        !string.IsNullOrWhiteSpace(saved) && Path.IsPathFullyQualified(saved) && Path.GetFileName(saved) == name ? saved : null;
    private void Notify()
    {
        var handlers = Changed;
        if (handlers == null) return;
        // Never run application callbacks on a transfer task: an observer may Dispose.
        ThreadPool.QueueUserWorkItem(_ =>
        {
            foreach (Action handler in handlers.GetInvocationList()) { try { handler(); } catch { /* Observers must not stop transfers. */ } }
        });
    }
    public void Dispose()
    {
        Task[] tasks;
        lock (gate)
        {
            if (disposed) return; disposed = true;
            timer.Dispose();
            tasks = activeJobs.Select(w => w.Runner!).Concat(jobs.Where(j => j.ChecksumTask is not null).Select(j => j.ChecksumTask!)).ToArray();
            foreach (var j in jobs) CancelChecksumLocked(j);
            foreach (var w in activeJobs)
            {
                if (w.Job.Status is "Downloading" or "Processing") w.Job.Status = QueueLocked(w.Job.QueueId).Schedule is { Enabled: true } ? "Queued" : "Paused"; // 1.16.0: a download of a scheduled queue that the app closed on waits for the next window
                w.Cancellation?.Cancel();
            }
        }
        Task.WhenAll(tasks).GetAwaiter().GetResult();
        try { lock (gate) SaveLocked(); }
        finally { client.Dispose(); ownership.Dispose(); }
    }

    private sealed record Probe(bool Ranges, long Length, string? ETag, DateTimeOffset? Modified, string ResolvedUrl, NameProbeResult? Description = null, HttpResponseMessage? Open = null, ProbeExtras? Extras = null, string? SourceUrl = null, bool Ftp = false);
    private sealed class SegmentRefusedException : IOException
    {
        public HttpStatusCode Status { get; }
        public TimeSpan Delay { get; }
        public SegmentRefusedException(HttpStatusCode status, TimeSpan delay) : base($"The server refused a connection ({(int)status}).") { Status = status; Delay = delay; }
        public HttpRequestException ToHttpException() => new($"Response status code does not indicate success: {(int)Status} ({Status}).", null, Status);
    }
    private sealed class LadderState
    {
        public RequestVariant Current; public int Used;
        public LadderState(RequestVariant start) { Current = start; }
    }
    private sealed class HostMemory { public volatile bool HeadRefused, RangeRefused; public RequestVariant? Working; public int? MaxConnections; }
    /// <summary>2.1.0: the server went silent for the no-data wait (or did not answer a request in time). Shown in plain words, never as a raw cancellation.</summary>
    internal sealed class StalledException : IOException
    {
        public int Seconds { get; }
        public bool NoAnswer { get; }
        public StalledException(int seconds, bool noAnswer) : base((noAnswer ? "The server did not answer for " : "The server stopped sending data for ") + seconds + (seconds == 1 ? " second." : " seconds.")) { Seconds = seconds; NoAnswer = noAnswer; }
    }
    /// <summary>2.1.0: the file on the server is not the one the saved parts belong to (changed validator, or a plain 200 where a partial answer was asked for). The parts are kept until the user agrees to start over.</summary>
    internal sealed class FileChangedException : IOException { public FileChangedException() : base("The file on the server has changed since this download started.") { } }
    private sealed class RangeRejectedException : IOException { public RangeRejectedException() : base("Server rejected or changed a byte range.") { } }
    private sealed class Work
    {
        public DownloadJob Job { get; set; } = new();
        public DownloadRequest Request { get; set; } = new("");
        public long Total { get; set; }
        public string? ETag { get; set; }
        public string? ResolvedUrl { get; set; }
        public DateTimeOffset? Modified { get; set; }
        public List<Segment> Segments { get; set; } = new();
        public long? SpeedLimit { get; set; }
        public object RateGate { get; } = new();
        public double NextWriteAt;
        public int RateVersion;
        public Task? Runner;
        public CancellationTokenSource? Cancellation;
        public bool Removed;
        /// <summary>The hidden work folder on the destination volume (see <see cref="WorkRootOf"/>); null until the transfer first needs it. Saved with the queue so a restart finds the parts.</summary>
        public string? WorkRoot;
        /// <summary>2.0.0: where the part files live when a temporary folder was set when the transfer started (null = inside <see cref="WorkRoot"/>). Saved with the queue.</summary>
        public string? PartsRoot;
        /// <summary>Set by <see cref="ResumeNow"/>: the next start ignores the concurrency limit once.</summary>
        public bool StartNow;
        public bool FromFirstInLine;
        /// <summary>The name was left open (taken from the address and the server's answer) when the job was added: it says nothing about the content.</summary>
        public bool NameWasOpen;
        public long SampleAt;
        public long SampleBytes;
        public bool HasSpeedSample, Probing, Streaming;
        // 2.0.0 mirrors: the sources of the file (saved), the user's choice (null = Automatic, saved), the checksum the finished file must match (saved), and per-run state (not saved).
        public List<MirrorSource> Mirrors = new();
        /// <summary>2.1.0: earlier addresses of the download (newest first), saved without cookies.</summary>
        public List<string> History = new();
        public string? MirrorChoice;
        public ExpectedHash? Expected; public bool ExpectedTrusted;
        public List<string> UsedMirrors = new();
        public bool UsedMirror, MirrorUnverified, ChecksumVerified, MetalinkTried, SwitchRequested;
        public string? ActiveUrl; public int? PrimaryConnectMs;
        public CancellationTokenSource? AttemptCts;
        /// <summary>2.1.0: the size an FTP server reported for the file (null = unknown); the background read of a pasted checksum and its cancel source.</summary>
        public long? FtpLength;
        public CancellationTokenSource? ChecksumCts; public Task? ChecksumTask;
        public readonly HashSet<string> BadThisRun = new();
        public LadderState Ladder = new(default);
        public readonly List<string> Trail = new();
        /// <summary>Connections this job may use at most; lowered when the server refuses parallel connections. 0 = the engine's limit.</summary>
        public int ConnLimit;
        // Streaming downloads (not saved): connections in use now, the lowered limit, and the smoothed rate of finished pieces.
        public int StreamActive, StreamLimit;
        public double SegmentRate; public int SegmentSample; public bool HasSegmentSample;
        public LadderState? StreamLadder;
        // 2.1.0 pair (video + sound): the stage (saved), the finished halves in the pair folder (saved), the video's own address and type while the sound half runs (saved), and the bytes the progress adds (memory).
        public int PairStage; public string? PairVideoFile, PairAudioFile; public PairVideoInfo? PairVideo; public long PairBase, PairRest;
    }
    private sealed class Segment
    {
        public int? PartId { get; set; }
        [System.Text.Json.Serialization.JsonIgnore]
        public bool Active { get; set; }
        public long Start { get; set; }
        public long Length { get; set; }
        public long Done { get; set; }
        /// <summary>2.1.0, memory only: why this connection is idle (stalled, dropped, refused, range, changed, mismatch); null = nothing to report.</summary>
        [System.Text.Json.Serialization.JsonIgnore]
        public string? Reason { get; set; }
        /// <summary>2.1.0, memory only: the bytes already on disk were compared with the server in this run (or were written in it).</summary>
        [System.Text.Json.Serialization.JsonIgnore]
        public bool Verified { get; set; }
    }
    private sealed class SavedWork
    {
        public string Id { get; set; } = "";
        public DownloadRequest? Request { get; set; }
        /// <summary>The job's cookie as a DPAPI blob; the Request in the file never carries it.</summary>
        public string? CookieProtected { get; set; }
        public string FileName { get; set; } = "";
        public string Status { get; set; } = "Paused";
        public long Total { get; set; }
        public string? ETag { get; set; }
        public string? ResolvedUrl { get; set; }
        public DateTimeOffset? Modified { get; set; }
        public List<Segment> Segments { get; set; } = new();
        public DateTimeOffset? ScheduledAt { get; set; }
        public string? Error { get; set; }
        public string? ErrorCode { get; set; }
        public long? ErrorReceivedBytes { get; set; }
        public long? ErrorExpectedBytes { get; set; }
        public bool ErrorRedirected { get; set; }
        public int? ErrorStatus { get; set; }
        public string? Attempts { get; set; }
        public long? SpeedLimit { get; set; }
        public string? FilePath { get; set; }
        public DateTimeOffset? CompletedAt { get; set; }
        public int PairStage { get; set; }
        public string? PairVideoUrl { get; set; }
        public long? PairVideoSize { get; set; }
        public string? PairVideoMime { get; set; }
        public string? PairVideoFile { get; set; }
        public string? PairAudioFile { get; set; }
        public DateTimeOffset? StartedAt { get; set; }
        public DateTimeOffset? AddedAt { get; set; }
        public string? StreamNote { get; set; }
        public int StreamSegments { get; set; }
        public int StreamDone { get; set; }
        public bool StreamDetected { get; set; }
        public StreamKind DetectedStream { get; set; }
        public int? ErrorSegment { get; set; }
        public List<string>? AdditionalFiles { get; set; }
        public string? WorkRoot { get; set; }
        public string? PartsRoot { get; set; }
        /// <summary>1.16.0: the queue the download belongs to; null in files from older versions (= Main queue).</summary>
        public string? QueueId { get; set; }
        /// <summary>2.0.0: other sources of the file (never with a cookie), the user's choice, the checksum the file must match, and what happened.</summary>
        public List<MirrorSource>? Mirrors { get; set; }
        public List<string>? LinkHistory { get; set; }
        public string? MirrorChoice { get; set; }
        public string? ExpectedHash { get; set; }
        public bool ExpectedTrusted { get; set; }
        public List<string>? UsedMirrors { get; set; }
        public bool MirrorUnverified { get; set; }
        public bool ChecksumVerified { get; set; }
        /// <summary>2.1.0: what the check of a pasted checksum found (the checksum itself is in the request), the checksum a mismatching file really has, and the FTP password in its protected form.</summary>
        public string? ChecksumState { get; set; }
        public string? ChecksumActual { get; set; }
        public string? PasswordProtected { get; set; }
    }
}
