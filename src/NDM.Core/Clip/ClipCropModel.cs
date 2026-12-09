// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
namespace NDM.Core;

/// <summary>The start, end and playhead of the clip window and the rules between them. No window in it, so the rules are tested alone.</summary>
public sealed class ClipTimelineModel
{
    public double Duration { get; }
    public double Fps { get; set; } = 30;
    public double Start { get; private set; }
    public double End { get; private set; }
    public double Playhead { get; private set; }
    /// <summary>"Preview range": playing stays inside Start and End and goes back to Start at End.</summary>
    public bool Looping { get; private set; }
    public event Action? Changed;

    public ClipTimelineModel(double duration, double? start = null, double? end = null)
    {
        if (!double.IsFinite(duration) || duration < ClipSpec.MinLength) throw new ArgumentOutOfRangeException(nameof(duration));
        Duration = duration; Start = Math.Clamp(start ?? 0, 0, duration - ClipSpec.MinLength); End = Math.Clamp(end ?? duration, Start + ClipSpec.MinLength, duration); Playhead = Start;
    }
    private void Raise() => Changed?.Invoke();
    public double Length => End - Start;

    /// <summary>Moves the start handle. It cannot pass the end handle or go below zero.</summary>
    public void SetStart(double t) { if (!double.IsFinite(t)) return; Start = Math.Clamp(t, 0, End - ClipSpec.MinLength); if (Playhead < Start) Playhead = Start; Raise(); }
    public void SetEnd(double t) { if (!double.IsFinite(t)) return; End = Math.Clamp(t, Start + ClipSpec.MinLength, Duration); if (Playhead > End) Playhead = End; Raise(); }
    public void SetPlayhead(double t) { if (!double.IsFinite(t)) return; Playhead = Math.Clamp(t, 0, Duration); Raise(); }

    /// <summary>"Set start": the start becomes the playhead. Refused (false) when the playhead is at or after the end.</summary>
    public bool SetStartHere() { if (Playhead > End - ClipSpec.MinLength) return false; Start = Math.Max(0, Playhead); Raise(); return true; }
    public bool SetEndHere() { if (Playhead < Start + ClipSpec.MinLength) return false; End = Math.Min(Duration, Playhead); Raise(); return true; }

    public void Nudge(double seconds) => SetPlayhead(Playhead + seconds);
    /// <summary>One picture forwards or back.</summary>
    public void StepFrame(int direction) => SetPlayhead(Math.Round((Playhead + Math.Sign(direction) / (Fps > 0 ? Fps : 30)) * (Fps > 0 ? Fps : 30)) / (Fps > 0 ? Fps : 30));

    /// <summary>Reads both typed boxes. Nothing changes unless both are good; the error is a localisation key.</summary>
    public bool TryApplyTyped(string? startText, string? endText, out string? error)
    {
        error = null;
        if (!ClipTime.TryParse(startText, out var s)) { error = "clip.err.start_text"; return false; }
        if (!ClipTime.TryParse(endText, out var e)) { error = "clip.err.end_text"; return false; }
        if (s < 0 || s >= Duration) { error = "clip.err.start_range"; return false; }
        if (e > Duration + 0.5) { error = "clip.err.end_range"; return false; }
        e = Math.Min(e, Duration);
        if (e <= s) { error = "clip.err.order"; return false; }
        if (e - s < ClipSpec.MinLength) { error = "clip.err.short"; return false; }
        Start = s; End = e; Playhead = Math.Clamp(Playhead, s, e); Raise(); return true;
    }

    public void BeginPreview() { Looping = true; Playhead = Start; Raise(); }
    public void EndPreview() { Looping = false; Raise(); }

    /// <summary>The player reports its time; the answer is where it must jump to (the start), or null to go on. Outside the range while previewing always goes back inside.</summary>
    public double? PlaybackTick(double time)
    {
        Playhead = Looping ? Math.Clamp(time, Start, End) : Math.Clamp(time, 0, Duration);
        if (Looping && (time >= End || time < Start - 0.25)) { Playhead = Start; Raise(); return Start; }
        Raise(); return null;
    }

    /// <summary>The spec for the part chosen so far (shape fields are added by the caller).</summary>
    public (double Start, double End) Range => (Start, End);
}

/// <summary>The crop frame over the picture: which shape, how big, where, and the keyframed move. Works in fractions of the source picture (0 to 1), so the page, the window and the engine agree.</summary>
public sealed class ClipCropModel
{
    public const double MinZoom = 0.2;
    public int SourceWidth { get; }
    public int SourceHeight { get; }
    public ClipShape Shape { get; private set; } = ClipShape.Original;
    public double CustomW { get; private set; } = 1;
    public double CustomH { get; private set; } = 1;
    public double Zoom { get; private set; } = 1;
    public double X { get; private set; } = 0.5;
    public double Y { get; private set; } = 0.5;
    public bool Follow { get; private set; }
    public List<ClipKeyframe> Keyframes { get; } = new();
    /// <summary>The playhead in seconds from the start of the clip; used by keyframes.</summary>
    public double PlayTime { get; set; }
    public event Action? Changed;

    public ClipCropModel(int width, int height) { if (width < 2 || height < 2) throw new ArgumentOutOfRangeException(nameof(width)); SourceWidth = width; SourceHeight = height; }
    private void Raise() => Changed?.Invoke();
    public bool Active => Shape != ClipShape.Original;

    private ClipSpec Probe => new() { Start = 0, End = 1, Shape = Shape, CustomW = CustomW, CustomH = CustomH, Zoom = Zoom };
    /// <summary>The frame as fractions of the source: width and height.</summary>
    public (double W, double H) Size
    {
        get
        {
            if (!Active) return (1, 1);
            var l = ClipGeometry.Layout(Probe, SourceWidth, SourceHeight); return ((double)l.CropW / SourceWidth, (double)l.CropH / SourceHeight);
        }
    }
    /// <summary>The frame now (at the playhead when it follows keyframes) as fractions of the source: x, y, width, height.</summary>
    public (double X, double Y, double W, double H) Frame
    {
        get
        {
            var (w, h) = Size; double px = X, py = Y;
            if (Follow && Keyframes.Count > 0) { var spec = new ClipSpec { CropX = X, CropY = Y, Keyframes = Keyframes }; (px, py) = ClipGeometry.PositionAt(spec, PlayTime); }
            return (px * (1 - w), py * (1 - h), w, h);
        }
    }

    public void SetShape(ClipShape shape, double customW = 1, double customH = 1)
    {
        Shape = shape; CustomW = shape == ClipShape.Custom ? Math.Clamp(customW, 1, 100) : 1; CustomH = shape == ClipShape.Custom ? Math.Clamp(customH, 1, 100) : 1;
        if (shape == ClipShape.Original) { Follow = false; Keyframes.Clear(); }
        Zoom = Math.Clamp(Zoom, MinZoom, 1); Raise();
    }
    public void SetFollow(bool on) { Follow = on && Active; if (!Follow) Keyframes.Clear(); Raise(); }

    /// <summary>Moves the frame by a share of the source (positive = right and down). It stays inside the picture. With keyframes the move belongs to the playhead's keyframe.</summary>
    public void Drag(double dx, double dy)
    {
        if (!Active) return;
        var f = Frame; double nx = Math.Clamp(f.X + dx, 0, 1 - f.W), ny = Math.Clamp(f.Y + dy, 0, 1 - f.H);
        double fx = f.W >= 1 ? 0.5 : nx / (1 - f.W), fy = f.H >= 1 ? 0.5 : ny / (1 - f.H);
        if (Follow) SetKeyframeAt(PlayTime, fx, fy); else { X = fx; Y = fy; }
        Raise();
    }

    /// <summary>Resizes from one corner (0 top-left, 1 top-right, 2 bottom-left, 3 bottom-right) to a pointer place (fractions of the source). The opposite corner stays, the ratio stays.</summary>
    public void ResizeCorner(int corner, double px, double py)
    {
        if (!Active) return;
        var f = Frame; double ax = corner is 0 or 2 ? f.X + f.W : f.X, ay = corner is 0 or 1 ? f.Y + f.H : f.Y; // the fixed corner
        var (bw, _) = ClipGeometry.BiggestFrame(SourceWidth, SourceHeight, ClipGeometry.Ratio(Probe)!.Value.W, ClipGeometry.Ratio(Probe)!.Value.H);
        double bigW = (double)bw / SourceWidth;
        double newW = Math.Abs(px - ax); double ratio = f.W > 0 ? f.H / f.W : 1; double byY = Math.Abs(py - ay) / Math.Max(1e-9, ratio);
        newW = Math.Max(newW, 0) * 0.5 + byY * 0.5; // follow both directions of the pointer
        double zoom = Math.Clamp(newW / bigW, MinZoom, 1);
        // keep the fixed corner where it is
        Zoom = zoom; var n = Size;
        double nx = corner is 0 or 2 ? ax - n.W : ax, ny = corner is 0 or 1 ? ay - n.H : ay;
        nx = Math.Clamp(nx, 0, 1 - n.W); ny = Math.Clamp(ny, 0, 1 - n.H);
        double fx = n.W >= 1 ? 0.5 : nx / (1 - n.W), fy = n.H >= 1 ? 0.5 : ny / (1 - n.H);
        if (Follow && Keyframes.Count > 0) SetKeyframeAt(PlayTime, fx, fy); else { X = fx; Y = fy; }
        Raise();
    }

    /// <summary>One step bigger or smaller (keeps the middle of the frame in place).</summary>
    public void Step(int direction)
    {
        if (!Active) return;
        var f = Frame; double cx = f.X + f.W / 2, cy = f.Y + f.H / 2;
        Zoom = Math.Clamp(Math.Round((Zoom + 0.1 * Math.Sign(direction)) * 10) / 10, MinZoom, 1);
        var n = Size; double nx = Math.Clamp(cx - n.W / 2, 0, 1 - n.W), ny = Math.Clamp(cy - n.H / 2, 0, 1 - n.H);
        double fx = n.W >= 1 ? 0.5 : nx / (1 - n.W), fy = n.H >= 1 ? 0.5 : ny / (1 - n.H);
        if (Follow && Keyframes.Count > 0) SetKeyframeAt(PlayTime, fx, fy); else { X = fx; Y = fy; }
        Raise();
    }

    public void Center() { if (Follow && Keyframes.Count > 0) SetKeyframeAt(PlayTime, 0.5, 0.5); else { X = 0.5; Y = 0.5; } Raise(); }
    public void Reset() { Zoom = 1; X = 0.5; Y = 0.5; Keyframes.Clear(); Raise(); }

    public const double KeyframeMerge = 0.05;
    /// <summary>Adds a keyframe at a time, or moves the one that is already there (within 50 ms).</summary>
    public void SetKeyframeAt(double time, double x, double y)
    {
        if (!Follow) return;
        time = Math.Max(0, time); x = Math.Clamp(x, 0, 1); y = Math.Clamp(y, 0, 1);
        int near = Keyframes.FindIndex(k => Math.Abs(k.Time - time) <= KeyframeMerge);
        if (near >= 0) Keyframes[near] = new ClipKeyframe(Keyframes[near].Time, x, y);
        else { Keyframes.Add(new ClipKeyframe(time, x, y)); Keyframes.Sort((a, b) => a.Time.CompareTo(b.Time)); if (Keyframes.Count > ClipSpec.MaxKeyframes) Keyframes.RemoveAt(Keyframes.Count - 1); }
    }
    public void AddKeyframeHere() { if (!Follow) return; var f = Frame; var (w, h) = Size; SetKeyframeAt(PlayTime, w >= 1 ? 0.5 : f.X / (1 - w), h >= 1 ? 0.5 : f.Y / (1 - h)); Raise(); }
    /// <summary>2.1.0 (item 38): puts a whole set of keyframes (from auto-follow) in place of the current ones; they are ordinary keyframes afterwards.</summary>
    public void ReplaceKeyframes(IEnumerable<ClipKeyframe> keys)
    {
        if (!Active) return;
        Follow = true; Keyframes.Clear();
        foreach (var k in keys.OrderBy(k => k.Time).Take(ClipSpec.MaxKeyframes)) Keyframes.Add(new ClipKeyframe(Math.Max(0, k.Time), Math.Clamp(k.X, 0, 1), Math.Clamp(k.Y, 0, 1)));
        Raise();
    }
    public bool RemoveKeyframeHere() { int i = Keyframes.FindIndex(k => Math.Abs(k.Time - PlayTime) <= KeyframeMerge); if (i < 0) return false; Keyframes.RemoveAt(i); Raise(); return true; }

    /// <summary>Takes the frame back from a saved spec (the shape is set first by the caller).</summary>
    public void RestoreFrom(ClipSpec spec)
    {
        Zoom = Math.Clamp(spec.Zoom, MinZoom, 1); X = Math.Clamp(spec.CropX, 0, 1); Y = Math.Clamp(spec.CropY, 0, 1);
        Follow = Active && spec.Keyframes.Count > 0; Keyframes.Clear(); if (Follow) Keyframes.AddRange(spec.Keyframes); Raise();
    }

    /// <summary>The crop part of a spec.</summary>
    public ClipSpec Apply(ClipSpec spec, ClipFit fit) => new()
    {
        Start = spec.Start, End = spec.End, Cut = spec.Cut, Output = spec.Output, Mp3Kbps = spec.Mp3Kbps, TitleTag = spec.TitleTag,
        Shape = Shape, CustomW = CustomW, CustomH = CustomH, Fit = fit, Zoom = Zoom, CropX = X, CropY = Y, Keyframes = Follow ? Keyframes.ToList() : new(), SourceWidth = SourceWidth, SourceHeight = SourceHeight, Subtitles = spec.Subtitles
    };
}
