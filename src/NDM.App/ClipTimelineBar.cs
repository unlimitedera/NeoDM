// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using NDM.Core;

namespace NDM.App;

/// <summary>The strip of pictures under the player with the start and end handles (the outside is dimmed) and the playhead. It always runs left to right, like the time it shows.
/// All numbers live in <see cref="ClipTimelineModel"/>; this control draws them and turns the mouse and keys into model calls.</summary>
public sealed class ClipTimelineBar : Control
{
    public const double Margin = 10, StripHeight = 46, Grip = 9;
    private ClipTimelineModel? model;
    private ImageSource?[] frames = Array.Empty<ImageSource?>();
    private enum Drag { None, Start, End, Playhead }
    private Drag drag;
    public static readonly DependencyProperty FrameCountProperty = DependencyProperty.Register(nameof(FrameCount), typeof(int), typeof(ClipTimelineBar), new PropertyMetadata(0));
    public int FrameCount { get => (int)GetValue(FrameCountProperty); private set => SetValue(FrameCountProperty, value); }
    /// <summary>Raised when the person moved a handle or the playhead; the argument says which ("start", "end", "playhead").</summary>
    public event Action<string>? UserChanged;
    /// <summary>Raised when a drag ends (a good time to refresh a still picture).</summary>
    public event Action? DragEnded;

    public ClipTimelineBar()
    {
        Focusable = true; FlowDirection = FlowDirection.LeftToRight; Height = StripHeight + 8 + 22; MinWidth = 160; Cursor = Cursors.Arrow;
        FocusVisualStyle = null; SnapsToDevicePixels = true;
    }

    public void Bind(ClipTimelineModel timeline, int frameCount)
    {
        if (model is not null) model.Changed -= Redraw;
        model = timeline; model.Changed += Redraw; frames = new ImageSource?[Math.Max(1, frameCount)]; FrameCount = frames.Length; InvalidateVisual();
    }
    private void Redraw() { if (Dispatcher.CheckAccess()) InvalidateVisual(); else Dispatcher.BeginInvoke(new Action(InvalidateVisual)); }
    public void SetFrame(int index, ImageSource image) { if (index >= 0 && index < frames.Length) { frames[index] = image; Redraw(); } }
    public int LoadedFrames => frames.Count(f => f is not null);

    public double TrackLeft => Margin;
    public double TrackWidth => Math.Max(10, ActualWidth - 2 * Margin);
    public double XOf(double time) => TrackLeft + (model is null || model.Duration <= 0 ? 0 : time / model.Duration) * TrackWidth;
    public double TimeOf(double x) => model is null ? 0 : Math.Clamp((x - TrackLeft) / TrackWidth, 0, 1) * model.Duration;

    private Brush Res(string key, Brush fallback) => TryFindResource(key) as Brush ?? fallback;

    protected override Size MeasureOverride(Size available) => new(double.IsInfinity(available.Width) ? 400 : available.Width, Height);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, top = 4;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, ActualHeight));
        if (model is null) return;
        var accent = Res("AccentBrush", Brushes.DodgerBlue); var muted = Res("MutedBrush", Brushes.Gray); var surface = Res("SurfaceBrush", Brushes.DimGray); var border = Res("BorderBrush", Brushes.Gray);
        var strip = new Rect(TrackLeft, top, TrackWidth, StripHeight);
        dc.PushClip(new RectangleGeometry(strip, 4, 4));
        dc.DrawRectangle(surface, null, strip);
        for (int i = 0; i < frames.Length; i++)
        {
            var tile = new Rect(strip.Left + strip.Width * i / frames.Length, top, strip.Width / frames.Length + 0.5, StripHeight);
            if (frames[i] is { } image) { dc.PushClip(new RectangleGeometry(tile)); double sc = Math.Max(tile.Width / image.Width, tile.Height / image.Height); double iw = image.Width * sc, ih = image.Height * sc; dc.DrawImage(image, new Rect(tile.Left + (tile.Width - iw) / 2, tile.Top + (tile.Height - ih) / 2, iw, ih)); dc.Pop(); }
        }
        double sx = XOf(model.Start), ex = XOf(model.End);
        var dim = new SolidColorBrush(Color.FromArgb(165, 0, 0, 0)); dim.Freeze();
        dc.DrawRectangle(dim, null, new Rect(strip.Left, top, Math.Max(0, sx - strip.Left), StripHeight));
        dc.DrawRectangle(dim, null, new Rect(ex, top, Math.Max(0, strip.Right - ex), StripHeight));
        dc.Pop();
        dc.DrawRoundedRectangle(null, new Pen(border, 1), strip, 4, 4);
        // the chosen range: an accent frame and a grip at each end
        dc.DrawRectangle(null, new Pen(accent, 2.5), new Rect(sx, top - 1, Math.Max(1, ex - sx), StripHeight + 2));
        foreach (var gx in new[] { sx, ex })
        {
            var grip = new Rect(gx - Grip / 2, top - 3, Grip, StripHeight + 6);
            dc.DrawRoundedRectangle(accent, null, grip, 3, 3);
            var white = new Pen(Brushes.White, 1.4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            dc.DrawLine(white, new Point(gx - 1.5, top + 12), new Point(gx - 1.5, top + StripHeight - 10)); dc.DrawLine(white, new Point(gx + 1.5, top + 12), new Point(gx + 1.5, top + StripHeight - 10));
        }
        // playhead
        double px = XOf(model.Playhead);
        dc.DrawLine(new Pen(Brushes.Black, 4) { Brush = new SolidColorBrush(Color.FromArgb(120, 0, 0, 0)) }, new Point(px, top - 4), new Point(px, top + StripHeight + 4));
        dc.DrawLine(new Pen(Brushes.White, 2), new Point(px, top - 4), new Point(px, top + StripHeight + 4));
        var tri = new StreamGeometry(); using (var c = tri.Open()) { c.BeginFigure(new Point(px - 5, top - 5), true, true); c.LineTo(new Point(px + 5, top - 5), true, false); c.LineTo(new Point(px, top + 2), true, false); }
        dc.DrawGeometry(Brushes.White, null, tri);
        // times under the strip
        double ty = top + StripHeight + 6;
        void Label(string text, double x, bool leftEdge, bool rightEdge, Brush? brush = null)
        {
            var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(FontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 11, brush ?? muted, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            double lx = leftEdge ? x : rightEdge ? x - ft.Width : x - ft.Width / 2; dc.DrawText(ft, new Point(Math.Clamp(lx, 0, Math.Max(0, w - ft.Width)), ty));
        }
        // The two end times of the whole video are left out when the start or end label would sit on top of them (a part that starts at 0 or ends at the end).
        bool wide = ex - sx > 120, leftFree = sx - strip.Left > 44, rightFree = strip.Right - ex > 44;
        if (!wide) { leftFree &= (sx + ex) / 2 - strip.Left > 100; rightFree &= strip.Right - (sx + ex) / 2 > 100; }
        if (leftFree) Label(ClipTime.Format(0), strip.Left, true, false); if (rightFree) Label(ClipTime.Format(model.Duration), strip.Right, false, true);
        var ink = Res("InkBrush", Brushes.White);
        if (wide) { Label(ClipTime.Format(model.Start), sx, false, false, ink); Label(ClipTime.Format(model.End), ex, false, false, ink); }
        else Label(ClipTime.Format(model.Start) + " - " + ClipTime.Format(model.End), (sx + ex) / 2, false, false, ink);
    }

    private Drag HitTest(double x)
    {
        if (model is null) return Drag.None;
        double sx = XOf(model.Start), ex = XOf(model.End), px = XOf(model.Playhead);
        double ds = Math.Abs(x - sx), de = Math.Abs(x - ex), dp = Math.Abs(x - px);
        if (ds <= Grip && de <= Grip) return x < (sx + ex) / 2 ? Drag.Start : Drag.End;
        if (ds <= Grip) return Drag.Start;
        if (de <= Grip) return Drag.End;
        return Drag.Playhead;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (model is null) return;
        var x = e.GetPosition(this).X;
        if (drag == Drag.None) { Cursor = HitTest(x) is Drag.Start or Drag.End ? Cursors.SizeWE : Cursors.Hand; return; }
        Apply(drag, TimeOf(x));
    }
    private void Apply(Drag what, double time)
    {
        if (model is null) return;
        switch (what)
        {
            case Drag.Start: model.SetStart(time); UserChanged?.Invoke("start"); break;
            case Drag.End: model.SetEnd(time); UserChanged?.Invoke("end"); break;
            case Drag.Playhead: model.SetPlayhead(time); UserChanged?.Invoke("playhead"); break;
        }
    }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (model is null) return;
        Focus(); var x = e.GetPosition(this).X; drag = HitTest(x); CaptureMouse(); Apply(drag, TimeOf(x)); e.Handled = true;
    }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (drag == Drag.None) return;
        drag = Drag.None; ReleaseMouseCapture(); DragEnded?.Invoke(); e.Handled = true;
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (model is null) return;
        double step = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? 5 : 1;
        switch (e.Key)
        {
            case Key.Left: model.Nudge(-step); UserChanged?.Invoke("playhead"); DragEnded?.Invoke(); e.Handled = true; break;
            case Key.Right: model.Nudge(step); UserChanged?.Invoke("playhead"); DragEnded?.Invoke(); e.Handled = true; break;
            case Key.Home: model.SetPlayhead(model.Start); UserChanged?.Invoke("playhead"); DragEnded?.Invoke(); e.Handled = true; break;
            case Key.End: model.SetPlayhead(model.End); UserChanged?.Invoke("playhead"); DragEnded?.Invoke(); e.Handled = true; break;
        }
    }
    /// <summary>For tests: the same call a mouse drag makes.</summary>
    public void DragTo(string handle, double time) => Apply(handle switch { "start" => Drag.Start, "end" => Drag.End, _ => Drag.Playhead }, time);
}
