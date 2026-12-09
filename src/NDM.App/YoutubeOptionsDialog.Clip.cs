// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.IO;
using System.Windows;
using NDM.App.Localization;
using NDM.Core;

namespace NDM.App;

/// <summary>"Download only a part of the video": the tick box, the "Choose the part" button and the sentence that says what was chosen. The player and the handles live in <see cref="ClipWindow"/>.</summary>
public partial class YoutubeOptionsDialog
{
    private ClipSpec? clipSpec;
    private bool clipBusy;
    private ClipSource? clipSource;
    private string? clipSourceFormat;

    /// <summary>The part the person chose, or null (no tick, or nothing chosen yet).</summary>
    public ClipSpec? ChosenClip => ClipCheck.IsChecked == true ? clipSpec : null;
    /// <summary>Test seam: asks for the direct addresses of a format (default: the helper).</summary>
    public Func<string, string, string, CancellationToken, Task<ClipSource>>? ClipResolver { get; set; }
    /// <summary>Test seam: shows the clip window and gives its result (default: the real window).</summary>
    public Func<ClipWindowInput, ClipSpec?>? ClipWindowFactory { get; set; }
    public Task ClipTask { get; private set; } = Task.CompletedTask;
    public string ClipSummaryText => ClipSummary.Text;
    public string ClipNoteText => ClipNote.Text;

    private void UpdateClipAvailability()
    {
        if (ClipCheck is null) return;
        bool videoOnly = picker?.Type == PickerType.VideoOnly;
        ClipCheck.IsEnabled = metadata is not null && !videoOnly && !expired && !clipBusy;
        ClipCheck.ToolTip = videoOnly ? Loc.T("clip.tip.no_video_only") : null;
        if (videoOnly && ClipCheck.IsChecked == true) ClipCheck.IsChecked = false;
    }

    private void Clip_Toggled(object sender, RoutedEventArgs e)
    {
        if (ClipDetail is null) return;
        bool on = ClipCheck.IsChecked == true; ClipDetail.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (!on) { ClipNote.Text = ""; return; }
        ClipNote.Text = "";
        RefreshClipSummary();
        if (clipSpec is null && metadata is not null && picker?.Result is not null) ClipTask = ChooseClipAsync();
    }
    private void ClipChoose_Click(object sender, RoutedEventArgs e) => ClipTask = ChooseClipAsync();

    private void RefreshClipSummary()
    {
        if (clipSpec is not { } c) { ClipSummary.Text = ""; return; }
        var what = c.Output switch { ClipOutput.Mp3 => Loc.T("clip.out.mp3"), ClipOutput.M4a => Loc.T("clip.out.m4a"), ClipOutput.OggCopy => Loc.T("clip.out.ogg"), _ => Loc.T("clip.out.mp4") };
        var cut = Loc.T(c.Cut == ClipCutMode.Exact || c.Reshapes ? "clip.sum.exact" : "clip.sum.quick");
        if (c.Subtitles is { IsOn: true } subs) what += ", " + Loc.T(subs.Mode == ClipSubtitleMode.Burn ? "clip.sum.subs_burn" : "clip.sum.subs_soft", subs.Language);
        ClipSummary.Text = Loc.T("clip.text.summary", ClipTime.Format(c.Start), ClipTime.Format(c.End), ClipTime.Format(c.Length), what + ", " + cut);
    }

    /// <summary>Asks the site for the direct links, then opens the clip window. Nothing is downloaded here.</summary>
    public async Task ChooseClipAsync()
    {
        if (clipBusy || metadata is null || picker?.Result is not { } picked || expired) return;
        clipBusy = true; ClipChooseButton.IsEnabled = false; ClipCheck.IsEnabled = false; Error.Text = "";
        try
        {
            ClipNote.Text = Loc.T("clip.text.resolving");
            var format = YoutubeService.FormatArgument(picked.Selection with { Mp3 = false });
            var title = metadata.Title; var token = cancel.Token;
            Func<string, string, string, CancellationToken, Task<ClipSource>> resolve = ClipResolver ?? ((u, f, t, ct) => service.ResolveClipSourceAsync(u, f, t, ct));
            var wanted = YoutubeService.PickPreviewFormat(metadata);
            ClipSource source;
            if (clipSource is not null && clipSourceFormat == format) source = clipSource;
            else { try { source = await resolve(seed.Url, format, title, token); } catch (Exception ex) when (ex is not OperationCanceledException) { ClipNote.Text = Loc.T("clip.err.resolve", Describe(ex)); if (clipSpec is null) ClipCheck.IsChecked = false; return; } clipSource = source; clipSourceFormat = format; }
            ClipSource? preview = null; int previewHeight = 0;
            if (picked.Primary.Video && wanted is { } w)
            {
                try { preview = await resolve(seed.Url, w.Format.Id, title, token); previewHeight = w.Format.Height; } catch (Exception ex) when (ex is not OperationCanceledException) { preview = null; }
            }
            if (token.IsCancellationRequested) return;
            // the picture size and codecs of the real download come from the format list when the helper left them out
            var primary = picked.Primary;
            source = new ClipSource { VideoLocation = source.VideoLocation, AudioLocation = source.AudioLocation, Headers = source.Headers, Proxy = source.Proxy, Duration = source.Duration, Title = title,
                Width = source.Width, Height = source.Height > 0 ? source.Height : primary.Height, Fps = source.Fps > 0 ? source.Fps : primary.Fps,
                VideoCodec = source.VideoCodec ?? primary.VideoCodec, AudioCodec = source.AudioCodec ?? picked.Audio?.AudioCodec ?? primary.AudioCodec };
            ClipNote.Text = "";
            Func<CancellationToken, Task<ClipSource?>>? refresh = preview is null || wanted is not { } pw ? null : async ct => { try { return await resolve(seed.Url, pw.Format.Id, title, ct); } catch (Exception ex) when (ex is not OperationCanceledException) { return null; } };
            var tracks = SubtitleTracks.Build(lastListing, WindowsLanguage);
            var captionUrl = seed.Url; var captionRoot = Path.Combine(Path.GetTempPath(), "NeoDM-clip", "captions-" + Guid.NewGuid().ToString("N")[..8]);
            Func<string, bool, CancellationToken, Task<string?>> fetchCaptions = (code, auto, ct) => service.FetchCaptionFileAsync(captionUrl, code, auto, Path.Combine(captionRoot, code + (auto ? "-auto" : "")), muxer, ct);
            var input = new ClipWindowInput(title, source, preview, refresh, new ClipEngine(muxer), Path.Combine(Path.GetTempPath(), "NeoDM-clip"), Path.Combine(App.StateDirectory, "clip-player"), !picked.Primary.Video, clipSpec, previewHeight,
                tracks, fetchCaptions, settings, () => settings?.Save(App.StateDirectory), settings?.ClipCaptionLanguage, WindowsLanguage, last => { if (settings is not null) settings.ClipCaptionLanguage = last; });
            ClipSpec? result;
            if (ClipWindowFactory is { } factory) result = factory(input);
            else { var window = new ClipWindow(input) { Owner = this }; result = window.ShowDialog() == true ? window.Result : null; }
            if (result is not null) { clipSpec = result; ClipNote.Text = ""; }
            else if (clipSpec is null) ClipCheck.IsChecked = false;
            RefreshClipSummary();
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { ClipNote.Text = Loc.T("clip.err.resolve", Describe(ex)); if (clipSpec is null) ClipCheck.IsChecked = false; }
        finally { clipBusy = false; ClipChooseButton.IsEnabled = true; UpdateClipAvailability(); }
    }
}
