// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
namespace NDM.Core;

public sealed partial class DownloadManager
{
    private async Task RunYoutubeAsync(Work w, CancellationToken token)
    {
        // A helper restart may reuse its partial files, but byte-range resume is not promised.
        lock (gate) { w.Job.IsYoutube = true; w.Job.YoutubePhase = "reading"; w.Job.ResumeSupported = null; w.Job.DownloadedBytes = 0; w.Job.TotalBytes = 0; }
        EnsureWorkRoot(w); var folder = PartDirectory(w);
        var selection = w.Request.Youtube!;
        string? videoTitle = null; var extras = new YoutubeDownloadExtras();
        var source = await Youtube.DownloadAsync(w.Request.Url, selection, folder, tools, w.SpeedLimit, (done, total) =>
        {
            lock (gate)
            {
                if (w.Removed || token.IsCancellationRequested) return;
                w.Job.DownloadedBytes = done; w.Job.TotalBytes = total > 0 ? Math.Max(done, total) : 0; w.Total = w.Job.TotalBytes;
            }
        }, token, sample =>
        {
            lock (gate)
            {
                if (w.Removed || token.IsCancellationRequested) return;
                w.Job.DownloadedBytes = sample.Downloaded; w.Job.TotalBytes = w.Total = sample.Total;
                if (sample.Phase is "merging" or "converting" or "finalizing" && w.Job.YoutubePhase != sample.Phase)
                {
                    w.SampleAt = System.Diagnostics.Stopwatch.GetTimestamp(); w.SampleBytes = sample.Downloaded;
                    w.HasSpeedSample = false; w.Job.SpeedBytesPerSecond = 0;
                }
                w.Job.YoutubePhase = sample.Phase;
                w.Job.TotalBytesEstimated = sample.Estimated || selection.AudioId is not null || selection.Mp3 || selection.Preset is not null;
                w.Job.SegmentsDone = sample.FragmentsDone; w.Job.SegmentsTotal = sample.FragmentsTotal;
            }
        }, metadata => videoTitle = metadata.Title, extras).ConfigureAwait(false);
        lock (gate)
        {
            token.ThrowIfCancellationRequested();
            if (w.Removed || w.Job.Status != "Downloading") throw new OperationCanceledException(token);
            var target = Path.GetDirectoryName(w.Job.FilePath) ?? downloads;
            Directory.CreateDirectory(target);
            var stem = w.Request.AutoName && !string.IsNullOrWhiteSpace(videoTitle) ? DownloadFileNames.Sanitize(videoTitle) : StreamNaming.Stem(w.Job.FileName);
            if (selection.Clip is { } clip && w.Request.AutoName) stem = ClipNaming.WithRange(stem, clip);
            var name = stem + (selection.Subtitles is { Only: true } only ? "." + new string(only.Choices[0].Code.Where(char.IsLetterOrDigit).ToArray()) : "") + Path.GetExtension(source);
            var result = PlaceUniqueLocked(w, source, name, target);
            var companions = new List<string>();
            foreach (var sub in extras.Separate)
            {
                try { var dest = PlaceUniqueLocked(w, sub.Path, SubtitleRules.SeparateName(Path.GetFileName(result), sub.Language, selection.Subtitles?.Format ?? SubtitleFormat.Srt), target); companions.Add(dest); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { extras.Warn("youtube.subtitles_failed"); }
            }
            w.Job.AdditionalFiles = companions.ToArray(); w.Job.StreamNote = extras.Warning;
            w.Job.FileName = Path.GetFileName(result); w.Job.FilePath = result;
            w.Total = w.Job.TotalBytes = w.Job.DownloadedBytes = new FileInfo(result).Length;
            DeletePartial(w);
            w.Job.YoutubePhase = null; w.Job.TotalBytesEstimated = false; w.Job.Status = "Completed"; w.Job.Error = null; ClearErrorCode(w.Job); SaveLocked();
        }
    }
}
