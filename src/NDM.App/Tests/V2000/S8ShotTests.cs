// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using NDM.App;
using NDM.App.Localization;
using NDM.Core;
using NDM.Protocol;
using NDM.Tests;

/// <summary>2.1.0 stage S8, item 38 in the clip window (button states, progress, cancel, result, plain limits, the keyframes it writes) and the screenshots of the new
/// windows of items 38, 39, 41 and 42 in light, dark and Arabic (artifacts/s8-shots).</summary>
internal static partial class V2000Tests
{
    private static string S8ShotFolder() { var f = Environment.GetEnvironmentVariable("NEODM_S8_SHOTS") ?? @"F:\NDM\artifacts\s8-shots"; Directory.CreateDirectory(f); return f; }
    private static void S8Shot(FrameworkElement element, string name)
    {
        element.UpdateLayout(); Pump(150);
        var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap(Math.Max(1, (int)Math.Ceiling(element.ActualWidth)), Math.Max(1, (int)Math.Ceiling(element.ActualHeight)), 96, 96, PixelFormats.Pbgra32); bmp.Render(element);
        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder(); enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
        using var file = File.Create(Path.Combine(S8ShotFolder(), name + ".png")); enc.Save(file);
    }

    private static string S8FaceVideo(string scratch, bool face, double seconds = 8)
    {
        var f = Path.Combine(scratch, face ? "s8-face.mp4" : "s8-block.mp4"); if (File.Exists(f)) return f; var raw = Path.Combine(scratch, "s8-raw.gray");
        FollowFixtures.WriteMovingRaw(raw, 640, 360, seconds, face ? 0.25 : 0.2, face ? 0.75 : 0.8, face ? 0.45 : 0.5, 0.30, face);
        S4Run("-f", "rawvideo", "-pix_fmt", "gray", "-s", "640x360", "-r", "25", "-i", raw, "-c:v", "libx264", "-preset", "veryfast", "-crf", "16", "-g", "25", "-pix_fmt", "yuv420p", "-movflags", "+faststart", f);
        File.Delete(raw); return f;
    }

    private static ClipWindow S8ClipWindow(string scratch, string video, double seconds = 8)
        => S4Window(scratch, new ClipSource { VideoLocation = video, Duration = seconds, Width = 640, Height = 360, Fps = 25, VideoCodec = "h264", Title = "Sample video" }, null);

    private static void S8AutoFollowWindow(string scratch)
    {
        var face = S8FaceVideo(scratch, true); var w = S8ClipWindow(scratch, face);
        try
        {
            Await(w.ReadyTask, 40); Pump(300);
            var button = (Button)w.FindName("AutoFollowButton")!; var note = (TextBlock)w.FindName("AutoFollowNote")!; var busy = (FrameworkElement)w.FindName("AutoFollowBusy")!; var progress = (ProgressBar)w.FindName("AutoFollowProgress")!;
            Check(!button.IsEnabled && note.Visibility == Visibility.Visible && note.Text == Loc.T("clip.auto.limit_shape"), "Original: the button is off and says why in plain words: " + note.Text);
            Check(!string.IsNullOrWhiteSpace(button.ToolTip as string) && System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(button)!.GetName().Length > 3, "the button has a tooltip and a name: " + button.Content);
            w.SetShape("Vertical916"); Pump(300);
            Check(button.IsEnabled && note.Visibility == Visibility.Collapsed && w.CurrentPlan!.Cut == ClipCutMode.Exact, "9:16 (which needs Exact cut) enables the button");
            ((ToggleButton)w.FindName("FitBlur")!).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Pump(200);
            Check(!button.IsEnabled && note.Text == Loc.T("clip.auto.limit_fit"), "'Fit with blurred bars' has nothing to follow: " + note.Text);
            ((ToggleButton)w.FindName("FitCrop")!).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Pump(200); Check(button.IsEnabled, "back to Crop: enabled again");
            w.SetOutput("Mp3"); Pump(200); Check(!button.IsVisible, "sound only: the crop tools, and the auto-follow button with them, are gone"); w.SetOutput("Video"); Pump(200); Check(button.IsVisible && button.IsEnabled, "Mp4 again: the button is back and usable");
            S8Shot(w, "autofollow-1-ready-" + S8Tag());
            // cancel in the middle
            S4bUi(() => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent))); Pump(100);
            Check(w.AutoFollowRunning && busy.Visibility == Visibility.Visible && !button.IsEnabled && note.Text == Loc.T("clip.auto.working"), "running: progress shown, the button off: " + note.Text);
            S4Wait(() => progress.Value > 0.05 || !w.AutoFollowRunning, "some progress", 20); S8Shot(w, "autofollow-2-running-" + S8Tag());
            ((Button)w.FindName("AutoFollowCancel")!).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Await(w.AutoFollowTask, 20); Pump(200);
            if (note.Text == Loc.T("clip.auto.cancelled")) Check(w.BuildSpec().Keyframes.Count == 0 && busy.Visibility == Visibility.Collapsed && button.IsEnabled, "cancelled: nothing was written, the button is back");
            else Check(w.BuildSpec().Keyframes.Count >= 3, "(the run was faster than the cancel) the result was written: " + note.Text);
            var followDirs = Directory.Exists(Path.Combine(scratch, "s4-work")) ? Directory.GetDirectories(Path.Combine(scratch, "s4-work"), "follow-*") : Array.Empty<string>(); Check(followDirs.Length == 0, "the work folder is clean after a cancel: " + string.Join(",", followDirs));
            // a full run on the face video
            S4bUi(() => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent))); Await(w.AutoFollowTask, 60); Pump(300);
            var spec = w.BuildSpec(); var count = spec.Keyframes.Count;
            Check(count >= 3 && count <= ClipSpec.MaxKeyframes && ((CheckBox)w.FindName("FollowCheck")!).IsChecked == true, "keyframes are on and written: " + count);
            Check(note.Text == Loc.T("clip.auto.done_face", count) && note.Text.Contains(count.ToString()), "the result line names the face and the count: " + note.Text);
            Check(spec.Keyframes[^1].X - spec.Keyframes[0].X > 0.4 && spec.Problem(spec.End) is null, $"the frame follows the face to the right: {spec.Keyframes[0].X:0.00} to {spec.Keyframes[^1].X:0.00}");
            Check(button.IsEnabled && busy.Visibility == Visibility.Collapsed, "the button is back after the run");
            S8Shot(w, "autofollow-3-result-" + S8Tag());
            // the keyframes are ordinary: one can be deleted, the spec follows
            w.Crop!.PlayTime = w.Crop.Keyframes[1].Time; Check(w.Crop.RemoveKeyframeHere() && w.BuildSpec().Keyframes.Count == count - 1, "a keyframe can be deleted by hand");
            // the second run replaces them, it does not pile up
            S4bUi(() => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent))); Await(w.AutoFollowTask, 60); Pump(200); Check(w.BuildSpec().Keyframes.Count == count, "a second run replaces the keyframes: " + w.BuildSpec().Keyframes.Count);
        }
        finally { w.Close(); }
        // a video without a face: movement; a still video: nothing
        var block = S8FaceVideo(scratch, false); var w2 = S8ClipWindow(scratch, block);
        try
        {
            Await(w2.ReadyTask, 40); w2.SetShape("Vertical916"); Pump(300); var note = (TextBlock)w2.FindName("AutoFollowNote")!;
            S4bUi(() => ((Button)w2.FindName("AutoFollowButton")!).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent))); Await(w2.AutoFollowTask, 60); Pump(300);
            Check(note.Text == Loc.T("clip.auto.done_motion", w2.BuildSpec().Keyframes.Count) && note.Text != Loc.T("clip.auto.done_face", w2.BuildSpec().Keyframes.Count) && w2.BuildSpec().Keyframes.Count >= 3, "no face: the result says it followed movement: " + note.Text);
            S8Shot(w2, "autofollow-4-motion-" + S8Tag());
        }
        finally { w2.Close(); }
        var still = Path.Combine(scratch, "s8-still.mp4"); S4Run("-f", "lavfi", "-i", "color=c=0x606060:size=640x360:rate=25:duration=6", "-c:v", "libx264", "-pix_fmt", "yuv420p", still);
        var w3 = S8ClipWindow(scratch, still, 6);
        try
        {
            Await(w3.ReadyTask, 40); w3.SetShape("Square11"); Pump(300); var note = (TextBlock)w3.FindName("AutoFollowNote")!;
            S4bUi(() => ((Button)w3.FindName("AutoFollowButton")!).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent))); Await(w3.AutoFollowTask, 60); Pump(300);
            Check(note.Text == Loc.T("clip.auto.none") && w3.BuildSpec().Keyframes.Count == 0, "nothing to follow: a plain sentence and no keyframes: " + note.Text);
            S8Shot(w3, "autofollow-5-none-" + S8Tag());
        }
        finally { w3.Close(); }
    }
    private static string S8Tag() => (Application.Current.Resources.MergedDictionaries[0].Source?.ToString().Contains("Dark") == true ? "dark" : "light") + "-" + Loc.Language.ToLowerInvariant();

    // ------------------------------------------------------------------ screenshots
    private static void S8Shots(string scratch)
    {
        var oldClock = ListDates.Clock; ListDates.Clock = () => Local(2026, 12, 7, 14, 40);
        try
        {
            foreach (var (theme, lang) in new[] { ("Light", "en"), ("Dark", "en"), ("Light", "ar") })
            {
                UseTheme(theme); Loc.SetLanguage(lang); var tag = S8Tag();
                // the list: columns, header menu, grouped
                var (dir, state, files) = S8Dirs(scratch, "shots-" + tag); WriteQueue(state, S8Specs(files)); var manager = S8Manager(files, state); var settings = new AppSettings { DownloadDirectory = files, ShowServerColumn = false };
                var w = S8Window(manager, settings, state, null, 1560, 640); w.FlowDirection = Loc.FlowDirection;
                try
                {
                    foreach (var key in new[] { "added", "completed", "duration", "avgspeed", "queue", "category", "folder", "site", "checksum", "source" }) w.SetColumnShown(key, true);
                    Pump(400); S8Click(w, "CompletedSort"); S8Click(w, "CompletedSort"); Pump(300); S8Shot(w, "list-columns-" + tag);
                    var menu = S8Grid(w).ColumnHeaderContextMenu!; var header = S8Header(w, "FileName")!; menu.PlacementTarget = header; menu.Placement = PlacementMode.Bottom; menu.IsOpen = true; Pump(400);
                    var host = (FrameworkElement)menu; S8Shot(host, "list-header-menu-" + tag); menu.IsOpen = false; Pump(100);
                    w.SetGroupByDay(true); Pump(500); S8Shot(w, "list-grouped-" + tag);
                    var notice = (TextBlock)w.FindName("Notice")!; notice.Text = Loc.T("capture.facebook_page"); Pump(200); S8Shot(w, "list-refusal-message-" + tag);
                }
                finally { w.Close(); Pump(100); manager.Dispose(); }
                // the pair dialog
                var s = new AppSettings { DownloadDirectory = Path.Combine(scratch, "s8-shot-dl") }; Directory.CreateDirectory(s.DownloadDirectory);
                var d = new DownloadOptionsDialog("https://video-a.fbcdn.net/v.mp4", "Saddaqt funny cat clip.mp4", "https://www.facebook.com/", null, s.DownloadDirectory, "video/mp4", null, n => Path.Combine(s.DownloadDirectory, n), 10_485_760, default) { ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = 20, Top = 20, FlowDirection = Loc.FlowDirection };
                d.Show(); Pump(200); d.ShowPair(new PairAudio("https://video-a.fbcdn.net/a.mp4", "audio/mp4", 2_097_152, "Saddaqt funny cat clip")); Pump(300); S8Shot(d, "pair-dialog-" + tag); d.Close();
                // the caption panel, simple and with More options
                var (host2, p, _, _) = S8Panel(scratch, null, "shot"); host2.FlowDirection = Loc.FlowDirection; host2.Height = 760;
                try { S8Click(p.LookChips[1]); Pump(300); S8Shot(host2, "caption-simple-" + tag); p.MoreOptions.IsExpanded = true; host2.Height = 1100; Pump(400); S8Shot(host2, "caption-more-options-" + tag); }
                finally { host2.Close(); }
                // the clip window's auto-follow states
                var face = S8FaceVideo(scratch, true); var cw = S8ClipWindow(scratch, face); cw.FlowDirection = Loc.FlowDirection;
                try { Await(cw.ReadyTask, 40); Pump(300); S8Shot(cw, "autofollow-limit-" + tag); cw.SetShape("Vertical916"); Pump(300); S8Shot(cw, "autofollow-ready-" + tag); S4bUi(() => ((Button)cw.FindName("AutoFollowButton")!).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent))); Await(cw.AutoFollowTask, 60); Pump(400); S8Shot(cw, "autofollow-result-" + tag); }
                finally { cw.Close(); }
            }
        }
        finally { ListDates.Clock = oldClock; UseTheme("Light"); Loc.SetLanguage("en"); }
        // the longest column titles: German and Russian
        foreach (var lang in new[] { "de", "ru" })
        {
            Loc.SetLanguage(lang); var (dir, state, files) = S8Dirs(scratch, "shots-" + lang); WriteQueue(state, S8Specs(files)); var manager = S8Manager(files, state); var w = S8Window(manager, new AppSettings { DownloadDirectory = files }, state, null, 1700, 520);
            try { foreach (var key in new[] { "added", "completed", "duration", "avgspeed", "queue", "category", "folder", "site", "checksum", "source" }) w.SetColumnShown(key, true); Pump(400); S8Click(w, "AverageSpeedSort"); Pump(200); S8Shot(w, "list-columns-light-" + lang); }
            finally { w.Close(); Pump(100); manager.Dispose(); Loc.SetLanguage("en"); }
        }
    }
}
