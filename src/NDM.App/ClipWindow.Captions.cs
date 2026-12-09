// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using NDM.App.Localization;
using NDM.Core;

namespace NDM.App;

/// <summary>"Subtitles" in the clip window (2.1.0): Off, burned into the picture, or kept as a track; the language from the video's own list; the caption styling panel; and the live picture of the words,
/// which is drawn by the same renderer the export uses and shown over the visible frame. The words can be dragged; they snap to the centre lines and never leave the frame.</summary>
public sealed partial class ClipWindow
{
    private readonly DispatcherTimer capTimer = new() { Interval = TimeSpan.FromMilliseconds(130) };
    private ClipSubtitleMode subMode = ClipSubtitleMode.Off;
    private CaptionStylePanel? stylePanel;
    private double capX = 0.5, capY = 0.5;
    private List<CaptionCue> cues = new();
    private string? cuesKey;
    private int capRenderCount, capLoadCount;
    private string lastCapText = "";
    private CancellationTokenSource? capCts;
    private bool capDragging;

    /// <summary>The styling panel (null when the video has no picture).</summary>
    public CaptionStylePanel? CaptionPanel => stylePanel;
    public ClipSubtitleMode SubtitleMode => subMode;
    public (double X, double Y) CaptionPosition => (capX, capY);
    /// <summary>Finishes when the latest see-through caption picture has been made and sent to the player (for tests).</summary>
    public Task CaptionRenderTask { get; private set; } = Task.CompletedTask;
    public Task CaptionLoadTask { get; private set; } = Task.CompletedTask;
    /// <summary>The last caption picture file made for the window (for tests).</summary>
    public string? LastCaptionPicture { get; private set; }
    public int CaptionRenders => capRenderCount;
    /// <summary>Why the last picture of the words could not be made (null when it could). The clip itself is not affected.</summary>
    public string? CaptionProblem { get; private set; }
    public IReadOnlyList<CaptionCue> LoadedCues => cues;
    public string SubtitleNote => SubsNote.Text;
    public ComboBox LanguageBox => SubsLanguage;
    public bool SubtitleSectionVisible => SubsPanel.Visibility == Visibility.Visible;
    public bool StylePanelVisible => SubsDetail.Visibility == Visibility.Visible && subMode == ClipSubtitleMode.Burn;

    private void InitCaptions()
    {
        capTimer.Tick += (_, _) => { capTimer.Stop(); CaptionRenderTask = RenderCaptionAsync(); };
        var tracks = input.Tracks ?? Array.Empty<QuickSubtitleTrack>();
        foreach (var t in tracks) SubsLanguage.Items.Add(new TrackItem(t));
        if (tracks.Count > 0) SubsLanguage.SelectedIndex = Math.Max(0, SubtitleTracks.DefaultIndex(tracks, input.Initial?.Subtitles is { IsOn: true } s0 ? s0.Language + (s0.Auto ? "|auto" : "") : input.LastTrack, input.BrowserLanguage ?? System.Globalization.CultureInfo.CurrentUICulture.Name));
        if (hasPicture)
        {
            var start = input.Initial?.Subtitles?.Style ?? input.Settings?.CaptionLast;
            stylePanel = new CaptionStylePanel(input.Settings, input.SaveSettings, start);
            stylePanel.StyleChanged += () => { UpdateSubsTexts(); ScheduleCaption(); RefreshPlan(); };
            stylePanel.CenterButton.Click += (_, _) => SetCaptionPosition(0.5, 0.5);
            StyleHost.Content = stylePanel;
        }
        if (input.Initial?.Subtitles is { IsOn: true } init)
        {
            capX = init.X; capY = init.Y; subMode = init.Mode; SubsMkv.IsChecked = init.Mkv;
            Pick(init.Mode == ClipSubtitleMode.Burn ? SubsBurn : SubsSoft, SubsOff, SubsBurn, SubsSoft);
        }
        UpdateSubsPanel();
        if (subMode != ClipSubtitleMode.Off) CaptionLoadTask = LoadCuesAsync();
    }

    private sealed class TrackItem
    {
        public QuickSubtitleTrack Track { get; }
        public TrackItem(QuickSubtitleTrack track) { Track = track; }
        public override string ToString() => Track.Name + " (" + Track.Code + ")" + (Track.Auto ? "  -  " + Loc.T("clip.subs.auto") : "");
    }
    private QuickSubtitleTrack? SelectedTrack => (SubsLanguage.SelectedItem as TrackItem)?.Track;

    /// <summary>Shows or hides the section: only a picture output has subtitles, and only when the video has a picture.</summary>
    private void UpdateSubsPanel()
    {
        if (SubsPanel is null) return;
        bool available = hasPicture && BuildOutput() == ClipOutput.Video;
        SubsPanel.Visibility = available ? Visibility.Visible : Visibility.Collapsed;
        bool hasTracks = SubsLanguage.Items.Count > 0;
        SubsDetail.Visibility = available && subMode != ClipSubtitleMode.Off ? Visibility.Visible : Visibility.Collapsed;
        SubsMkv.Visibility = subMode == ClipSubtitleMode.Soft ? Visibility.Visible : Visibility.Collapsed;
        StyleHost.Visibility = subMode == ClipSubtitleMode.Burn ? Visibility.Visible : Visibility.Collapsed;
        SubsLanguage.IsEnabled = hasTracks;
        if (!available) Stage.SetCaption(false, (0, 0, 1, 1), 0.5, 0.5, 0, 0, null);
        UpdateSubsTexts();
    }

    private void UpdateSubsTexts()
    {
        if (SubsNote is null) return;
        if (subMode == ClipSubtitleMode.Off) { SubsNote.Text = ""; return; }
        if (SubsLanguage.Items.Count == 0) { SubsNote.Text = Loc.T("clip.subs.no_tracks"); return; }
        if (cuesKey is null) { SubsNote.Text = capLoadCount > 0 ? Loc.T("clip.subs.loading") : ""; return; }
        if (cues.Count == 0) { SubsNote.Text = Loc.T("clip.subs.no_text"); return; }
        var inRange = CaptionCue.Window(cues, Timeline.Start, Timeline.End).Count;
        SubsNote.Text = inRange == 0 ? Loc.T("clip.subs.none_in_range") : Loc.T(subMode == ClipSubtitleMode.Burn ? "clip.subs.count_burn" : "clip.subs.count_soft", inRange);
    }

    private void Subs_Click(object sender, RoutedEventArgs e) => SetSubtitleMode((string)((ToggleButton)sender).Tag);
    /// <summary>Off, Burn or Soft (the chips of the window).</summary>
    public void SetSubtitleMode(string tag)
    {
        subMode = Enum.Parse<ClipSubtitleMode>(tag); Pick(subMode switch { ClipSubtitleMode.Burn => SubsBurn, ClipSubtitleMode.Soft => SubsSoft, _ => SubsOff }, SubsOff, SubsBurn, SubsSoft);
        UpdateSubsPanel();
        if (subMode != ClipSubtitleMode.Off && cuesKey != CuesKeyNow()) CaptionLoadTask = LoadCuesAsync();
        PushCaption(); ScheduleCaption(); RefreshPlan();
    }
    private void SubsLanguage_Changed(object sender, SelectionChangedEventArgs e) { if (SelectedTrack is null) return; cuesKey = null; if (subMode != ClipSubtitleMode.Off) CaptionLoadTask = LoadCuesAsync(); RefreshPlan(); }
    private void SubsMkv_Changed(object sender, RoutedEventArgs e) => RefreshPlan();
    private string? CuesKeyNow() => SelectedTrack is { } t ? t.Code + "|" + t.Auto : null;

    /// <summary>Gets the words of the chosen language (the window asks the video site once per language) and reads the cues.</summary>
    public async Task LoadCuesAsync()
    {
        var track = SelectedTrack; if (track is null) { UpdateSubsTexts(); return; }
        var key = CuesKeyNow(); int mine = ++capLoadCount; cues = new(); cuesKey = null; UpdateSubsTexts();
        string? file = null;
        try { if (input.FetchCaptions is { } fetch) file = await fetch(track.Code, track.Auto, cts.Token); }
        catch (Exception ex) when (ex is not OperationCanceledException) { file = null; }
        if (cts.IsCancellationRequested || mine != capLoadCount) return;
        try { if (file is not null && File.Exists(file) && new FileInfo(file).Length <= SubtitleRules.MaxSeparateBytes * 4) cues = CaptionCue.Parse(SubtitleRules.DecodeText(await File.ReadAllBytesAsync(file, cts.Token))); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { cues = new(); }
        cuesKey = key; UpdateSubsTexts(); ScheduleCaption(); RefreshPlan();
    }

    /// <summary>The words shown in the picture now: the caption on the screen at the playhead, else the next one inside the part, else a sample sentence.</summary>
    private string CaptionTextNow()
    {
        var t = Timeline.Playhead;
        var hit = cues.FirstOrDefault(c => c.Start <= t && t < c.End) ?? cues.Where(c => c.End > Timeline.Start && c.Start < Timeline.End && c.Start >= t).OrderBy(c => c.Start).FirstOrDefault() ?? cues.Where(c => c.End > Timeline.Start && c.Start < Timeline.End).OrderBy(c => c.Start).FirstOrDefault();
        return hit?.Text ?? Loc.T("clip.subs.sample");
    }

    private ClipSubtitles? BuildSubtitles()
    {
        if (subMode == ClipSubtitleMode.Off || !hasPicture || BuildOutput() != ClipOutput.Video || SelectedTrack is not { } track || stylePanel is null) return null;
        return new ClipSubtitles { Mode = subMode, Language = track.Code, Auto = track.Auto, Style = stylePanel.Style, X = capX, Y = capY, Mkv = subMode == ClipSubtitleMode.Soft && SubsMkv.IsChecked == true };
    }
    /// <summary>The caption choices the person made are kept for next time: the look, and the language.</summary>
    private void RememberCaptionChoices()
    {
        if (subMode == ClipSubtitleMode.Off) return;
        if (input.Settings is { } settings && stylePanel is not null) { settings.CaptionLast = stylePanel.Style; try { input.SaveSettings?.Invoke(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }
        if (SelectedTrack is { } t) input.RememberTrack?.Invoke(SubtitleTracks.Remember(t));
    }

    // ---------------------------------------------------------------- the picture of the words
    private void WireCaptionStage()
    {
        Stage.CaptionDragged += OnCaptionDrag; Stage.CaptionDragEnded += OnCaptionDragEnded; Stage.CaptionReset += () => SetCaptionPosition(0.5, 0.5);
        PushCaption(); ScheduleCaption();
    }

    private void ScheduleCaption() { capTimer.Stop(); if (subMode == ClipSubtitleMode.Burn && hasPicture) capTimer.Start(); else Stage.SetCaption(false, (0, 0, 1, 1), capX, capY, 0, 0, null); }

    /// <summary>The visible picture (the crop frame, or the whole picture) as fractions of what the player shows, and the size the finished picture will have.</summary>
    private ((double X, double Y, double W, double H) Frame, int OutW, int OutH) CaptionGeometry()
    {
        int sw = input.Source.Width, sh = input.Source.Height; var spec = new ClipSpec { Shape = Crop?.Shape ?? ClipShape.Original, CustomW = Crop?.CustomW ?? 1, CustomH = Crop?.CustomH ?? 1, Fit = Fit(), Zoom = Crop?.Zoom ?? 1 };
        var layout = ClipGeometry.Layout(spec, Math.Max(2, sw), Math.Max(2, sh));
        if (Crop is { Active: true } && Fit() == ClipFit.Crop) return (Crop.Frame, layout.OutW, layout.OutH);
        if (Crop is { Active: true } && Fit() == ClipFit.BlurBars)
        {
            double canvas = (double)layout.OutW / layout.OutH, picture = (double)sw / sh; double fw = 1, fh = 1;
            if (canvas > picture) fw = picture / canvas; else fh = canvas / picture; // the shaped canvas, shown as large as fits inside the player's picture
            return ((0.5 - fw / 2, 0.5 - fh / 2, fw, fh), layout.OutW, layout.OutH);
        }
        return ((0, 0, 1, 1), layout.OutW, layout.OutH);
    }

    private (double W, double H) BlockFraction(string text, int outW, int outH)
    {
        var block = CaptionAss.Layout(text, stylePanel!.Style, outW, outH);
        return (block.Width / outW, block.Height / outH);
    }

    private void PushCaption(string? dataUri = null)
    {
        if (!Stage.IsReady) return;
        if (subMode != ClipSubtitleMode.Burn || !hasPicture || stylePanel is null) { Stage.SetCaption(false, (0, 0, 1, 1), capX, capY, 0, 0, null); return; }
        var (frame, ow, oh) = CaptionGeometry(); var (bw, bh) = BlockFraction(lastCapText.Length > 0 ? lastCapText : CaptionTextNow(), ow, oh);
        Stage.SetCaption(true, frame, capX, capY, bw, bh, dataUri);
    }

    private async Task RenderCaptionAsync()
    {
        if (subMode != ClipSubtitleMode.Burn || !hasPicture || stylePanel is null || !IsLoaded && !Stage.IsReady) return;
        capCts?.Cancel(); var mine = capCts = CancellationTokenSource.CreateLinkedTokenSource(cts.Token);
        try
        {
            var text = CaptionTextNow(); lastCapText = text; var spec = BuildSpec();
            if (spec.Subtitles is null) return;
            var folder = Path.Combine(input.WorkFolder, "caption-" + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(folder); var png = Path.Combine(folder, "caption.png");
            try
            {
                int srcW = input.Source.Width, srcH = input.Source.Height; if (srcW < 2 || srcH < 2) return;
                await input.Engine.RenderCaptionOverlayAsync(spec, input.Source, srcW, srcH, text, 540, png, folder, mine.Token);
                if (mine.IsCancellationRequested) return;
                var bytes = await File.ReadAllBytesAsync(png, mine.Token); LastCaptionPicture = png; capRenderCount++;
                PushCaption("data:image/png;base64," + Convert.ToBase64String(bytes));
                try { File.Copy(png, Path.Combine(input.WorkFolder, "caption-last.png"), true); } catch (IOException) { }
            }
            finally { try { Directory.Delete(folder, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }
        }
        catch (OperationCanceledException) { }
        catch (ClipException ex) { CaptionProblem = ex.Message; Stage.SetCaption(false, (0, 0, 1, 1), capX, capY, 0, 0, null); }
    }

    // ---------------------------------------------------------------- moving the words
    /// <summary>Sets where the middle of the words sits in the visible picture (0 to 1 each way). The position is pulled onto the centre lines when it is near them and kept inside the frame.</summary>
    public (double X, double Y, bool SnapX, bool SnapY) SetCaptionPosition(double x, double y, bool dragging = false)
    {
        var (frame, ow, oh) = CaptionGeometry(); var (bw, bh) = hasPicture && stylePanel is not null ? BlockFraction(lastCapText.Length > 0 ? lastCapText : CaptionTextNow(), ow, oh) : (0, 0);
        var (kx, ky) = CaptionPlacement.Keep(x, y, bw * ow, bh * oh, ow, oh);
        var (sx, sy) = CaptionPlacement.Snap(kx, ky, out var snapX, out var snapY); capX = sx; capY = sy;
        if (dragging) Stage.SetCaptionGuides(true, snapX, snapY);
        PushCaption(); ScheduleCaption(); RefreshPlan();
        return (capX, capY, snapX, snapY);
    }
    private void OnCaptionDrag(double x, double y) { capDragging = true; SetCaptionPosition(x, y, true); }
    private void OnCaptionDragEnded() { capDragging = false; Stage.SetCaptionGuides(false, false, false); ScheduleCaption(); }
    /// <summary>For tests: the same call the player makes while the words are dragged.</summary>
    public (double X, double Y, bool SnapX, bool SnapY) DragCaptionTo(double x, double y) { capDragging = true; return SetCaptionPosition(x, y, true); }
    public void EndCaptionDrag() => OnCaptionDragEnded();
    /// <summary>The size of the caption block as fractions of the visible picture (for tests).</summary>
    public (double W, double H) CaptionBlockSize() { var (_, ow, oh) = CaptionGeometry(); return BlockFraction(CaptionTextNow(), ow, oh); }
}
