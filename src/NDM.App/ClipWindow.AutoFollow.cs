// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.IO;
using System.Windows;
using NDM.App.Localization;
using NDM.Core;

namespace NDM.App;

/// <summary>2.1.0 (item 38): "Auto-follow the main person". Samples the chosen part with the bundled ffmpeg, finds the main face in each picture with the bundled model
/// (or, when no face is seen, the biggest moving area: shown as 'follows movement'), smooths the path and writes ordinary keyframes the person can move or delete.
/// Only with Exact cut, a shape other than Original and the crop fit; everything runs on this computer.</summary>
public sealed partial class ClipWindow
{
    private CancellationTokenSource? followCts;
    /// <summary>Finishes when the last auto-follow run ended (for tests).</summary>
    public Task AutoFollowTask { get; private set; } = Task.CompletedTask;
    public bool AutoFollowRunning => followCts is not null;

    /// <summary>Why auto-follow cannot run now (a plain sentence), or null when it can.</summary>
    private string? AutoFollowBlock()
    {
        if (Crop is null || !hasPicture) return Loc.T("clip.auto.limit_picture");
        if (!Crop.Active) return Loc.T("clip.auto.limit_shape");
        if (Fit() != ClipFit.Crop) return Loc.T("clip.auto.limit_fit");
        if (BuildCut() != ClipCutMode.Exact) return Loc.T("clip.auto.limit_exact");
        return null;
    }

    /// <summary>Called whenever the crop tools are refreshed: the button is usable only when auto-follow can run; otherwise the plain limit is shown.</summary>
    private void RefreshAutoFollow()
    {
        if (AutoFollowButton is null) return;
        bool running = followCts is not null; var block = AutoFollowBlock();
        AutoFollowButton.IsEnabled = !running && block is null;
        AutoFollowBusy.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
        if (running) return;
        if (block is not null) { AutoFollowNote.Text = block; AutoFollowNote.Visibility = Visibility.Visible; }
        else if (AutoFollowNote.Tag is not "result") AutoFollowNote.Visibility = Visibility.Collapsed;
    }

    private void AutoFollow_Click(object sender, RoutedEventArgs e) => AutoFollowTask = RunAutoFollowAsync();
    private void AutoFollowCancel_Click(object sender, RoutedEventArgs e) => followCts?.Cancel();

    private async Task RunAutoFollowAsync()
    {
        if (Crop is null || followCts is not null || AutoFollowBlock() is not null) return;
        var src = input.Preview ?? input.Source; var location = src.VideoLocation;
        double start = Timeline.Start, length = Timeline.End - Timeline.Start;
        var (frameW, frameH) = Crop.Size;
        var work = Path.Combine(input.WorkFolder, "follow-" + Guid.NewGuid().ToString("N")[..8]);
        followCts = CancellationTokenSource.CreateLinkedTokenSource(cts.Token);
        var token = followCts.Token;
        AutoFollowProgress.Value = 0; AutoFollowNote.Tag = "result"; AutoFollowNote.Text = Loc.T("clip.auto.working"); AutoFollowNote.Visibility = Visibility.Visible;
        RefreshAutoFollow();
        // Progress<T> posts to the context that was current when it was made; when there is none it runs on a pool thread, so the bar is always set through the dispatcher.
        var progress = new Progress<double>(p => Dispatcher.BeginInvoke(new Action(() => AutoFollowProgress.Value = Math.Clamp(p, 0, 1))));
        try
        {
            int w = src.Width >= 2 ? src.Width : input.Source.Width, h = src.Height >= 2 ? src.Height : input.Source.Height;
            var result = await Task.Run(() => AutoFollow.RunAsync(input.Engine, src, location, start, length, w, h, frameW, frameH, work, progress, token), token);
            if (token.IsCancellationRequested) throw new OperationCanceledException(token);
            if (result.Keyframes.Count == 0) { AutoFollowNote.Text = Loc.T("clip.auto.none"); return; }
            FollowCheck.IsChecked = true; // turns keyframes on (adds one at the playhead, replaced next)
            Crop.ReplaceKeyframes(result.Keyframes);
            AutoFollowNote.Text = Loc.T(result.Kind == "face" ? "clip.auto.done_face" : "clip.auto.done_motion", result.Keyframes.Count);
            RefreshCropTexts(); RefreshPlan();
        }
        catch (OperationCanceledException) { if (!cts.IsCancellationRequested) AutoFollowNote.Text = Loc.T("clip.auto.cancelled"); }
        catch (Exception ex) when (ex is ClipException or IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            AutoFollowNote.Text = Loc.T("clip.auto.failed");
        }
        finally
        {
            try { if (Directory.Exists(work)) Directory.Delete(work, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            followCts?.Dispose(); followCts = null;
            if (!cts.IsCancellationRequested) RefreshAutoFollow();
        }
    }
}
