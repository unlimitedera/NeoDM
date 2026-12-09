// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NDM.App.Localization;
using NDM.Core;

namespace NDM.App;

/// <summary>What the clip window needs to know about the video. <see cref="Source"/> is what will be downloaded (its size, codecs and length decide the shapes and the forced Exact mode);
/// <see cref="Preview"/> is a small muxed picture for the player (null when there is none: still pictures are shown instead).</summary>
public sealed record ClipWindowInput(string Title, ClipSource Source, ClipSource? Preview, Func<CancellationToken, Task<ClipSource?>>? RefreshPreview, ClipEngine Engine, string WorkFolder, string WebFolder, bool AudioOnlySource = false, ClipSpec? Initial = null, int PreviewHeight = 0,
    IReadOnlyList<QuickSubtitleTrack>? Tracks = null, Func<string, bool, CancellationToken, Task<string?>>? FetchCaptions = null, AppSettings? Settings = null, Action? SaveSettings = null, string? LastTrack = null, string? BrowserLanguage = null, Action<string>? RememberTrack = null);

/// <summary>"Download only a part": a player, a filmstrip with start and end handles, a crop frame for a shape, and the cut and output choices.
/// The result is a <see cref="ClipSpec"/>; the window runs nothing but the preview and the pictures of the filmstrip.</summary>
public sealed partial class ClipWindow : Window
{
    private readonly ClipWindowInput input;
    private readonly CancellationTokenSource cts = new();
    private readonly DispatcherTimer stillTimer = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private readonly bool hasPicture;
    private ClipRelay? relay;
    private string framesFolder = "";
    private bool playing, loadingTexts, stillMode, bound;
    private int refreshes;
    private double lastPlayerTime;
    private string? lastStillKey;

    public ClipTimelineModel Timeline { get; }
    public ClipCropModel? Crop { get; }
    /// <summary>The chosen part. Set when the person pressed "Use this part".</summary>
    public ClipSpec? Result { get; private set; }
    /// <summary>Finishes when the page and the filmstrip have been started (for tests).</summary>
    public Task ReadyTask { get; private set; } = Task.CompletedTask;
    public Task FilmstripTask { get; private set; } = Task.CompletedTask;
    public ClipTimelineBar TimelineBar => Bar;
    public ClipStage PreviewStage => Stage;
    public ClipRelay? Relay => relay;
    public bool IsPlaying => playing;
    public bool ShowsStill => stillMode;

    public ClipWindow(ClipWindowInput input)
    {
        this.input = input;
        double duration = input.Source.Duration > 0 ? input.Source.Duration : input.Preview?.Duration ?? 0;
        if (duration < ClipSpec.MinLength) throw new ArgumentException("duration", nameof(input));
        hasPicture = !input.AudioOnlySource && input.Source.Width >= 2 && input.Source.Height >= 2;
        var initial = input.Initial;
        Timeline = new ClipTimelineModel(duration, initial?.Start, initial?.End) { Fps = input.Source.Fps > 0 ? Math.Min(input.Source.Fps, 120) : input.Preview?.Fps > 0 ? Math.Min(input.Preview.Fps, 120) : 30 };
        if (hasPicture) Crop = new ClipCropModel(input.Source.Width, input.Source.Height);
        InitializeComponent(); WindowPlacements.Track(this, "Clip");
        foreach (var k in ClipSpec.Mp3Bitrates) BitrateBox.Items.Add(k + " kb/s");
        BitrateBox.SelectedIndex = Array.IndexOf(ClipSpec.Mp3Bitrates, 192);
        Bar.Bind(Timeline, 24);
        Timeline.Changed += OnTimelineChanged;
        if (Crop is not null) Crop.Changed += OnCropChanged;
        stillTimer.Tick += async (_, _) => { stillTimer.Stop(); await ShowStillAsync(); };
        RestoreInitial(initial); InitCaptions();
        ShapePanel.Visibility = hasPicture ? Visibility.Visible : Visibility.Collapsed;
        if (input.AudioOnlySource) { OutMp4.IsEnabled = false; OutMp4.IsChecked = false; OutMp3.IsChecked = true; Pick(OutMp3, OutMp4, OutMp3, OutM4a, OutOgg); }
        Loaded += (_, _) => ReadyTask = StartAsync();
        Closed += (_, _) => Cleanup();
        RefreshAll();
    }

    // ---------------------------------------------------------------- start
    private static string AccentHex(FrameworkElement e) => e.TryFindResource("AccentBrush") is SolidColorBrush b ? $"#{b.Color.R:X2}{b.Color.G:X2}{b.Color.B:X2}" : "#3B82F6";

    private async Task StartAsync()
    {
        SubLine.Text = input.Preview is not null ? Loc.T("clip.sub.preview", input.Title, ClipTime.Format(Timeline.Duration)) : Loc.T("clip.sub.nopreview", input.Title, ClipTime.Format(Timeline.Duration));
        if (input.AudioOnlySource) { Stage.Visibility = Visibility.Collapsed; StageMessage.Text = Loc.T("clip.stage.audio_only"); StageMessage.Visibility = Visibility.Visible; (Stage.Parent as FrameworkElement)!.Height = 70; FilmstripTask = Task.CompletedTask; return; }
        framesFolder = Path.Combine(input.WorkFolder, "frames-" + Guid.NewGuid().ToString("N")[..8]);
        bool ok = await Stage.InitializeAsync(input.WebFolder, AccentHex(this));
        if (cts.IsCancellationRequested) return;
        if (!ok) { StageMessage.Text = Loc.T("clip.stage.unavailable"); StageMessage.Visibility = Visibility.Visible; Stage.Visibility = Visibility.Collapsed; }
        else
        {
            Stage.Meta += OnPlayerMeta; Stage.Time += OnPlayerTime; Stage.Dragged += (dx, dy) => Crop?.Drag(dx, dy); Stage.Corner += (c, x, y) => Crop?.ResizeCorner(c, x, y);
            Stage.PlayerError += () => _ = OnPlayerErrorAsync(); Stage.Playing += () => { playing = true; UpdatePlayIcon(); };
            Stage.Ended += () => { playing = false; UpdatePlayIcon(); };
            WireCaptionStage();
            Stage.SetSize(input.Source.Width > 0 ? input.Source.Width : 16, input.Source.Height > 0 ? input.Source.Height : 9);
            if (Crop is not null) PushCrop();
            Stage.SetHint(hasPicture && Crop is { Active: true } ? Loc.T("clip.hint.drag") : "");
            if (input.Preview is not null) UsePreview(input.Preview); else { stillMode = true; await ShowStillAsync(); }
        }
        FilmstripTask = MakeFilmstripAsync();
    }

    private void UsePreview(ClipSource preview)
    {
        relay?.Dispose(); relay = null;
        string url = preview.VideoLocation;
        if (ClipRelay.NeedsRelay(preview.Headers))
        {
            relay = new ClipRelay(preview.VideoLocation, preview.Headers, proxy: preview.Proxy); relay.Expired += () => Dispatcher.BeginInvoke(new Action(() => _ = OnPlayerErrorAsync()));
            url = relay.Url;
        }
        stillMode = false; bound = true;
        Stage.SetSource(url);
        if (input.PreviewHeight > 0) Stage.SetBadge(Loc.T("clip.badge.preview", input.PreviewHeight));
    }

    private async Task OnPlayerErrorAsync()
    {
        if (cts.IsCancellationRequested) return;
        // the relay and the page both notice an expired link: one new link is enough for both
        if (refreshing || DateTime.UtcNow - lastRefresh < TimeSpan.FromSeconds(4)) return;
        if (input.RefreshPreview is not null && refreshes < 3)
        {
            refreshes++; refreshing = true; FrameStatus.Text = Loc.T("clip.status.relink");
            ClipSource? fresh = null;
            try { fresh = await input.RefreshPreview(cts.Token); } catch (Exception ex) when (ex is not OperationCanceledException) { }
            finally { refreshing = false; lastRefresh = DateTime.UtcNow; }
            if (fresh is not null && !cts.IsCancellationRequested)
            {
                double at = lastPlayerTime; bool was = playing;
                if (relay is not null && ClipRelay.NeedsRelay(fresh.Headers)) { relay.Update(fresh.VideoLocation, fresh.Headers); Stage.SetSource(relay.Url); }
                else UsePreview(fresh);
                lastResume = (at, was); FrameStatus.Text = ""; return;
            }
        }
        stillMode = true; Stage.SetBadge(""); FrameStatus.Text = Loc.T("clip.status.preview_failed"); await ShowStillAsync();
    }
    private (double At, bool Play)? lastResume;
    private bool refreshing; private DateTime lastRefresh = DateTime.MinValue;

    // ---------------------------------------------------------------- the player
    private void OnPlayerMeta(double duration, int w, int h)
    {
        if (lastResume is { } r) { Stage.Seek(r.At); if (r.Play) Stage.Play(); lastResume = null; }
        else Stage.Seek(Timeline.Playhead);
        PushCrop();
    }
    private void OnPlayerTime(double time, bool paused)
    {
        if (cts.IsCancellationRequested || stillMode) return;
        lastPlayerTime = time; playing = !paused; UpdatePlayIcon();
        if (paused || Bar.IsMouseCaptured) return; // a paused player follows the playhead (the buttons and the strip seek it); only a playing one moves the playhead
        var jump = Timeline.PlaybackTick(time);
        if (jump is { } to) Stage.Seek(to);
        if (Crop is not null) Crop.PlayTime = Timeline.Playhead - Timeline.Start;
        if (subMode == ClipSubtitleMode.Burn && !capTimer.IsEnabled && CaptionTextNow() != lastCapText) ScheduleCaption();
    }
    private void UpdatePlayIcon()
    {
        var key = playing ? "IconPaused" : "IconResume";
        if (TryFindResource(key) is Geometry g) NavIcon.SetData(PlayButton, g);
        var tip = Loc.T(playing ? "clip.tip.pause" : "clip.tip.play"); PlayButton.ToolTip = tip; System.Windows.Automation.AutomationProperties.SetName(PlayButton, tip);
    }

    private async Task ShowStillAsync()
    {
        if (cts.IsCancellationRequested || !Stage.IsReady || input.AudioOnlySource) return;
        var loc = (input.Preview ?? input.Source).VideoLocation; var src = input.Preview ?? input.Source; var t = Math.Round(Timeline.Playhead, 1);
        var key = t.ToString("0.0", CultureInfo.InvariantCulture); if (key == lastStillKey) return;
        try
        {
            Directory.CreateDirectory(framesFolder); var file = Path.Combine(framesFolder, "still.jpg");
            await input.Engine.ExtractFrameAsync(src, loc, Math.Min(t, Math.Max(0, Timeline.Duration - 0.2)), 480, file, framesFolder, cts.Token);
            if (cts.IsCancellationRequested) return;
            lastStillKey = key; Stage.SetStill("data:image/jpeg;base64," + Convert.ToBase64String(await File.ReadAllBytesAsync(file, cts.Token)));
        }
        catch (Exception ex) when (ex is ClipException or IOException or OperationCanceledException or ToolException) { }
    }

    private async Task MakeFilmstripAsync()
    {
        const int count = 24; var src = input.Preview ?? input.Source; int done = 0, good = 0;
        try
        {
            Directory.CreateDirectory(framesFolder);
            using var gate = new SemaphoreSlim(3);
            var tasks = Enumerable.Range(0, count).Select(async i =>
            {
                await gate.WaitAsync(cts.Token);
                try
                {
                    var file = Path.Combine(framesFolder, $"f{i:00}.jpg");
                    await input.Engine.ExtractFrameAsync(src, src.VideoLocation, Math.Min((i + 0.5) / count * Timeline.Duration, Math.Max(0, Timeline.Duration - 0.2)), 54, file, framesFolder, cts.Token);
                    var bytes = await File.ReadAllBytesAsync(file, cts.Token);
                    await Dispatcher.InvokeAsync(() =>
                    {
                        var bmp = new BitmapImage(); bmp.BeginInit(); bmp.CacheOption = BitmapCacheOption.OnLoad; bmp.StreamSource = new MemoryStream(bytes); bmp.EndInit(); bmp.Freeze();
                        Bar.SetFrame(i, bmp); good++;
                    });
                }
                catch (Exception ex) when (ex is ClipException or IOException or ToolException) { }
                finally { gate.Release(); int n = Interlocked.Increment(ref done); if (!cts.IsCancellationRequested) _ = Dispatcher.BeginInvoke(new Action(() => FrameStatus.Text = n < count ? Loc.T("clip.status.frames", n, count) : good == 0 ? Loc.T("clip.status.no_frames") : "")); }
            }).ToArray();
            await Task.WhenAll(tasks);
        }
        catch (OperationCanceledException) { }
    }

    // ---------------------------------------------------------------- reactions
    private void OnTimelineChanged()
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(new Action(OnTimelineChanged)); return; }
        if (loadingTexts) return;
        RefreshTexts(); RefreshPlan(); UpdateSubsTexts(); if (subMode == ClipSubtitleMode.Burn && CaptionTextNow() != lastCapText) ScheduleCaption();
        if (Timeline.Looping) Stage.SetLoop(Timeline.Start, Timeline.End);
    }
    private void OnCropChanged()
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(new Action(OnCropChanged)); return; }
        PushCrop(); RefreshCropTexts(); RefreshPlan();
    }
    private void PushCrop()
    {
        if (Crop is null || !Stage.IsReady) return;
        var f = Crop.Frame; Stage.SetCrop(f.X, f.Y, f.W, f.H, Crop.Active && BuildOutput() == ClipOutput.Video && Fit() == ClipFit.Crop); // blurred bars keep the whole picture: no frame
        if (subMode == ClipSubtitleMode.Burn) { PushCaption(); ScheduleCaption(); }
    }

    private void RefreshAll() { RefreshTexts(); RefreshCropTexts(); RefreshPlan(); UpdatePlayIcon(); }
    private void RefreshTexts()
    {
        loadingTexts = true;
        try
        {
            if (!StartBox.IsKeyboardFocused) StartBox.Text = ClipTime.Format(Timeline.Start);
            if (!EndBox.IsKeyboardFocused) EndBox.Text = ClipTime.Format(Timeline.End);
            LengthText.Text = Loc.T("clip.text.length", ClipTime.Format(Timeline.Length));
            TimeText.Text = ClipTime.Format(Timeline.Playhead) + " / " + ClipTime.Format(Timeline.Duration);
            PreviewButton.Content = Loc.T(Timeline.Looping ? "clip.btn.stop_preview" : "clip.btn.preview_range");
        }
        finally { loadingTexts = false; }
    }
    private void RefreshCropTexts()
    {
        if (Crop is null) return;
        bool active = Crop.Active && BuildOutput() == ClipOutput.Video;
        CropTools.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        CustomRow.Visibility = Crop.Shape == ClipShape.Custom ? Visibility.Visible : Visibility.Collapsed;
        bool crop = Fit() == ClipFit.Crop; SmallerButton.IsEnabled = BiggerButton.IsEnabled = CenterButton.IsEnabled = FollowCheck.IsEnabled = crop;
        AddKeyButton.Visibility = RemoveKeyButton.Visibility = KeyCount.Visibility = Crop.Follow && crop ? Visibility.Visible : Visibility.Collapsed;
        KeyCount.Text = Loc.T("clip.text.keys", Crop.Keyframes.Count);
        Stage.SetHint(subMode == ClipSubtitleMode.Burn ? Loc.T("clip.tip.subs_drag") : active && crop ? Loc.T("clip.hint.drag") : "");
        RefreshAutoFollow();
    }

    private ClipFit Fit() => FitBlur.IsChecked == true ? ClipFit.BlurBars : ClipFit.Crop;
    private ClipOutput BuildOutput() => OutMp3.IsChecked == true ? ClipOutput.Mp3 : OutM4a.IsChecked == true ? ClipOutput.M4a : OutOgg.IsChecked == true ? ClipOutput.OggCopy : ClipOutput.Video;
    private ClipCutMode BuildCut() => CutExact.IsChecked == true ? ClipCutMode.Exact : ClipCutMode.Quick;

    /// <summary>The spec for what is on the screen now.</summary>
    public ClipSpec BuildSpec()
    {
        var kbps = BitrateBox.SelectedIndex >= 0 ? ClipSpec.Mp3Bitrates[BitrateBox.SelectedIndex] : 192;
        var basis = new ClipSpec { Start = Timeline.Start, End = Timeline.End, Cut = BuildCut(), Output = BuildOutput(), Mp3Kbps = kbps, TitleTag = TitleTagCheck.IsChecked == true, SourceWidth = input.Source.Width, SourceHeight = input.Source.Height, Subtitles = BuildSubtitles() };
        if (Crop is null || BuildOutput() != ClipOutput.Video) return basis;
        var spec = Crop.Apply(basis, Fit());
        spec.Keyframes.RemoveAll(k => k.Time > spec.Length);
        return spec;
    }

    private ClipPlan? plan;
    /// <summary>Works out what the choices mean (forced Exact, output size, estimate, name) and says so.</summary>
    public void RefreshPlan()
    {
        if (!IsLoaded && !bound && false) return;
        try { RefreshPlanCore(); } finally { RefreshAutoFollow(); }
    }
    private void RefreshPlanCore()
    {
        UpdateSubsPanel();
        var spec = BuildSpec(); PlanError.Text = ""; ForcedNote.Visibility = Visibility.Collapsed; plan = null;
        int w = input.Source.Width, h = input.Source.Height;
        try
        {
            if (spec.Problem(Timeline.Duration) is { } p) { PlanError.Text = Loc.T("clip.err." + p); OkButton.IsEnabled = false; return; }
            plan = ClipPlanner.Plan(spec, input.Source, w, h);
        }
        catch (ClipException ex) { PlanError.Text = Loc.T("clip.err." + ex.Code); OkButton.IsEnabled = false; CutNote.Text = ""; SizeNote.Text = ""; return; }
        catch (ArgumentException) { OkButton.IsEnabled = false; return; }
        OkButton.IsEnabled = true;
        bool forced = plan.ForcedBy is not null && plan.Cut != spec.Cut;
        CutQuick.IsEnabled = plan.ForcedBy is null || plan.Cut == ClipCutMode.Quick; CutExact.IsEnabled = true;
        if (forced) { CutExact.IsChecked = true; CutQuick.IsChecked = false; CutQuick.IsEnabled = false; }
        else if (plan.ForcedBy is "shape" or "codec" or "subs") { CutQuick.IsEnabled = false; }
        bool audio = spec.Output != ClipOutput.Video;
        CutLabel.Visibility = CutQuick.Visibility = CutExact.Visibility = spec.Output == ClipOutput.OggCopy || spec.Output == ClipOutput.Mp3 ? Visibility.Collapsed : Visibility.Visible;
        Mp3Row.Visibility = spec.Output == ClipOutput.Mp3 ? Visibility.Visible : Visibility.Collapsed;
        var forcedKey = plan.ForcedBy switch { "shape" => spec.Fit == ClipFit.BlurBars ? "clip.note.forced_blur" : "clip.note.forced_shape", "codec" => "clip.note.forced_codec", "subs" => "clip.note.forced_subs", "audio" => "clip.note.forced_audio", _ => null };
        if (forcedKey is not null && spec.Output != ClipOutput.Mp3) { ForcedNote.Text = Loc.T(forcedKey); ForcedNote.Visibility = Visibility.Visible; }
        var est = ClipPlanner.EstimateSeconds(spec, input.Source, plan);
        CutNote.Text = spec.Output switch
        {
            ClipOutput.Mp3 => Loc.T("clip.note.mp3"), ClipOutput.OggCopy => Loc.T("clip.note.ogg"),
            _ => plan.Cut == ClipCutMode.Quick ? Loc.T(audio ? "clip.note.quick_audio" : "clip.note.quick") : Loc.T("clip.note.exact") + (est is { } e ? " " + Loc.T("clip.note.estimate", Span(e * 0.6), Span(Math.Max(e * 2, e * 0.6 + 10))) : "")
        };
        SizeNote.Text = plan.Layout is { } l && !audio ? Loc.T("clip.text.size", l.OutW, l.OutH) : Loc.T("clip.text.audio_out");
        var stem = ClipNaming.WithRange(string.IsNullOrWhiteSpace(input.Title) ? "video" : input.Title, spec);
        NameNote.Text = Loc.T("clip.text.name", stem + "." + plan.Extension);
        System.Windows.Automation.AutomationProperties.SetHelpText(OkButton, ForcedNote.Text);
    }
    private static string Span(double seconds) => seconds < 90 ? Loc.T("clip.est.sec", Math.Max(5, (int)(Math.Round(seconds / 5) * 5))) : Loc.T("clip.est.min", (int)Math.Max(2, Math.Round(seconds / 60)));
    public ClipPlan? CurrentPlan => plan;
    public string ForcedText => ForcedNote.Visibility == Visibility.Visible ? ForcedNote.Text : "";
    public string SizeText => SizeNote.Text;
    public string NameText => NameNote.Text;

    // ---------------------------------------------------------------- buttons
    private static void Pick(ToggleButton picked, params ToggleButton[] group) { foreach (var b in group) b.IsChecked = ReferenceEquals(b, picked); }
    private void Shape_Click(object sender, RoutedEventArgs e) => SetShape((ToggleButton)sender);
    public void SetShape(string tag) => SetShape(new[] { ShapeOriginal, Shape916, Shape11, Shape45, Shape169, ShapeCustom }.Single(b => (string)b.Tag == tag));
    private void SetShape(ToggleButton chip)
    {
        Pick(chip, ShapeOriginal, Shape916, Shape11, Shape45, Shape169, ShapeCustom);
        if (Crop is null) return;
        var shape = Enum.Parse<ClipShape>((string)chip.Tag);
        if (shape == ClipShape.Custom) { ReadCustom(out var cw, out var ch); Crop.SetShape(shape, cw, ch); } else Crop.SetShape(shape);
        RefreshCropTexts(); PushCrop(); RefreshPlan();
    }
    private bool ReadCustom(out double w, out double h)
    {
        bool ok = double.TryParse(CustomWBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out w) && double.TryParse(CustomHBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out h);
        h = double.TryParse(CustomHBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var hh) ? hh : 2; if (!ok) w = double.TryParse(CustomWBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var ww) ? ww : 3;
        ok = ok && w >= 1 && h >= 1 && w <= 100 && h <= 100 && w / h <= 10 && h / w <= 10; w = Math.Clamp(w, 1, 100); h = Math.Clamp(h, 1, 100); return ok;
    }
    private void Custom_Changed(object sender, TextChangedEventArgs e)
    {
        if (Crop is null || !IsLoaded && CustomError is null) return;
        bool ok = ReadCustom(out var w, out var h); CustomError.Text = ok ? "" : Loc.T("clip.err.ratio");
        if (ok && Crop.Shape == ClipShape.Custom) { Crop.SetShape(ClipShape.Custom, w, h); }
    }
    private void Fit_Click(object sender, RoutedEventArgs e) { Pick((ToggleButton)sender, FitCrop, FitBlur); RefreshCropTexts(); PushCrop(); RefreshPlan(); }
    private void Output_Click(object sender, RoutedEventArgs e) { Pick((ToggleButton)sender, OutMp4, OutMp3, OutM4a, OutOgg); RefreshCropTexts(); PushCrop(); RefreshPlan(); }
    public void SetOutput(string tag) { var b = new[] { OutMp4, OutMp3, OutM4a, OutOgg }.Single(x => (string)x.Tag == tag); Pick(b, OutMp4, OutMp3, OutM4a, OutOgg); RefreshCropTexts(); PushCrop(); RefreshPlan(); }
    private void Cut_Click(object sender, RoutedEventArgs e) { Pick((ToggleButton)sender, CutQuick, CutExact); RefreshPlan(); }
    public void SetCut(bool exact) { Pick(exact ? CutExact : CutQuick, CutQuick, CutExact); RefreshPlan(); }
    private void Bitrate_Changed(object sender, SelectionChangedEventArgs e) { if (IsLoaded || plan is not null) RefreshPlan(); }
    private void TitleTag_Changed(object sender, RoutedEventArgs e) { if (IsLoaded || plan is not null) RefreshPlan(); }

    private void Bar_UserChanged(string kind)
    {
        if (kind == "start") Timeline.SetPlayhead(Timeline.Start); else if (kind == "end") Timeline.SetPlayhead(Timeline.End);
        if (Crop is not null) Crop.PlayTime = Timeline.Playhead - Timeline.Start;
        PushCrop(); SeekPlayer();
    }
    private void Bar_DragEnded() { if (stillMode || input.Preview is null) { lastStillKey = null; stillTimer.Stop(); stillTimer.Start(); } }
    private void SeekPlayer() { if (Stage.IsReady && !stillMode) Stage.Seek(Timeline.Playhead); else { lastStillKey = null; stillTimer.Stop(); stillTimer.Start(); } }

    private void Back_Click(object sender, RoutedEventArgs e) { Timeline.Nudge(-5); AfterJump(); }
    private void Forward_Click(object sender, RoutedEventArgs e) { Timeline.Nudge(5); AfterJump(); }
    private void PrevFrame_Click(object sender, RoutedEventArgs e) { Stage.Pause(); Timeline.StepFrame(-1); AfterJump(); }
    private void NextFrame_Click(object sender, RoutedEventArgs e) { Stage.Pause(); Timeline.StepFrame(1); AfterJump(); }
    private void AfterJump() { if (Crop is not null) Crop.PlayTime = Timeline.Playhead - Timeline.Start; PushCrop(); SeekPlayer(); }
    private void Play_Click(object sender, RoutedEventArgs e)
    {
        if (stillMode || !Stage.IsReady) return;
        if (playing) Stage.Pause(); else { if (Timeline.Playhead >= Timeline.Duration - 0.1) { Timeline.SetPlayhead(Timeline.Start); Stage.Seek(Timeline.Start); } Stage.Play(); }
    }
    private void SetStart_Click(object sender, RoutedEventArgs e) { if (!Timeline.SetStartHere()) TimeError.Text = Loc.T("clip.err.start_after"); else TimeError.Text = ""; }
    private void SetEnd_Click(object sender, RoutedEventArgs e) { if (!Timeline.SetEndHere()) TimeError.Text = Loc.T("clip.err.end_before"); else TimeError.Text = ""; }
    private void PreviewRange_Click(object sender, RoutedEventArgs e) => TogglePreview();
    public void TogglePreview()
    {
        if (Timeline.Looping) { Timeline.EndPreview(); Stage.SetLoop(null, 0); Stage.Pause(); return; }
        Timeline.BeginPreview(); Stage.SetLoop(Timeline.Start, Timeline.End); Stage.Seek(Timeline.Start); if (!stillMode) Stage.Play();
    }

    private void Typed_KeyDown(object sender, System.Windows.Input.KeyEventArgs e) { if (e.Key == System.Windows.Input.Key.Enter) { CommitTyped(); e.Handled = true; } }
    private void Typed_Commit(object sender, System.Windows.Input.KeyboardFocusChangedEventArgs e) => CommitTyped();
    public bool CommitTyped(string? start = null, string? end = null)
    {
        if (loadingTexts) return true;
        if (start is not null) StartBox.Text = start; if (end is not null) EndBox.Text = end;
        if (StartBox.Text == ClipTime.Format(Timeline.Start) && EndBox.Text == ClipTime.Format(Timeline.End)) { TimeError.Text = ""; return true; }
        if (Timeline.TryApplyTyped(StartBox.Text, EndBox.Text, out var err)) { TimeError.Text = ""; RefreshTexts(); if (Timeline.Looping) Stage.SetLoop(Timeline.Start, Timeline.End); return true; }
        TimeError.Text = Loc.T(err!); return false;
    }

    private void Smaller_Click(object sender, RoutedEventArgs e) => Crop?.Step(-1);
    private void Bigger_Click(object sender, RoutedEventArgs e) => Crop?.Step(1);
    private void Center_Click(object sender, RoutedEventArgs e) => Crop?.Center();
    private void ResetFrame_Click(object sender, RoutedEventArgs e) { Crop?.Reset(); FollowCheck.IsChecked = false; }
    private void Follow_Changed(object sender, RoutedEventArgs e) { if (Crop is null) return; Crop.SetFollow(FollowCheck.IsChecked == true); if (Crop.Follow) { Crop.PlayTime = Timeline.Playhead - Timeline.Start; Crop.AddKeyframeHere(); } RefreshCropTexts(); }
    private void AddKey_Click(object sender, RoutedEventArgs e) { if (Crop is null) return; Crop.PlayTime = Timeline.Playhead - Timeline.Start; Crop.AddKeyframeHere(); }
    private void RemoveKey_Click(object sender, RoutedEventArgs e) { if (Crop is null) return; Crop.PlayTime = Timeline.Playhead - Timeline.Start; Crop.RemoveKeyframeHere(); }

    private void RestoreInitial(ClipSpec? s)
    {
        if (s is null) return;
        Pick(s.Cut == ClipCutMode.Exact ? CutExact : CutQuick, CutQuick, CutExact);
        Pick(s.Output switch { ClipOutput.Mp3 => OutMp3, ClipOutput.M4a => OutM4a, ClipOutput.OggCopy => OutOgg, _ => OutMp4 }, OutMp4, OutMp3, OutM4a, OutOgg);
        BitrateBox.SelectedIndex = Math.Max(0, Array.IndexOf(ClipSpec.Mp3Bitrates, s.Mp3Kbps)); TitleTagCheck.IsChecked = s.TitleTag;
        if (Crop is not null && s.Shape != ClipShape.Original)
        {
            CustomWBox.Text = s.CustomW.ToString("0.##", CultureInfo.InvariantCulture); CustomHBox.Text = s.CustomH.ToString("0.##", CultureInfo.InvariantCulture);
            var chip = new[] { ShapeOriginal, Shape916, Shape11, Shape45, Shape169, ShapeCustom }.Single(b => (string)b.Tag == s.Shape.ToString());
            Pick(chip, ShapeOriginal, Shape916, Shape11, Shape45, Shape169, ShapeCustom); Pick(s.Fit == ClipFit.BlurBars ? FitBlur : FitCrop, FitCrop, FitBlur);
            Crop.SetShape(s.Shape, s.CustomW, s.CustomH); Crop.RestoreFrom(s);
            if (s.Keyframes.Count > 0) { FollowCheck.IsChecked = true; }
        }
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (!CommitTyped()) return;
        RefreshPlan(); if (!OkButton.IsEnabled) return;
        Result = BuildSpec(); RememberCaptionChoices(); try { DialogResult = true; } catch (InvalidOperationException) { Close(); }
    }
    private void Cancel_Click(object sender, RoutedEventArgs e) { try { DialogResult = false; } catch (InvalidOperationException) { Close(); } }

    private void Cleanup()
    {
        try { cts.Cancel(); } catch (ObjectDisposedException) { }
        stillTimer.Stop(); capTimer.Stop();
        try { relay?.Dispose(); } catch (ObjectDisposedException) { }
        relay = null; Stage.Release();
        try { if (framesFolder.Length > 0 && Directory.Exists(framesFolder)) Directory.Delete(framesFolder, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
