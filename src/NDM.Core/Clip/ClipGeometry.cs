// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Globalization;
using System.Text;

namespace NDM.Core;

/// <summary>A rectangle in source pixels (whole numbers, even size).</summary>
public readonly record struct ClipRect(int X, int Y, int W, int H);

/// <summary>Where the picture goes: the part of the source that is kept, the size it is written at and, for blurred bars, where the whole picture sits on the canvas.</summary>
public sealed record ClipLayout(int CropW, int CropH, int OutW, int OutH, int FitW, int FitH, bool Bars);

/// <summary>Shapes, sizes and the crop frame. Pure arithmetic with no process or window in it, so the window and the engine agree.</summary>
public static class ClipGeometry
{
    /// <summary>The ratio of a shape as width and height, or null for Original.</summary>
    public static (double W, double H)? Ratio(ClipSpec s) => s.Shape switch
    {
        ClipShape.Vertical916 => (9, 16), ClipShape.Square11 => (1, 1), ClipShape.Portrait45 => (4, 5), ClipShape.Wide169 => (16, 9),
        ClipShape.Custom => (s.CustomW, s.CustomH), _ => null
    };

    /// <summary>Largest size the shape is written at (the long and short side of the ready-made shapes; a custom shape is limited to 1920 on its long side).</summary>
    public static (int W, int H) Target(ClipSpec s) => s.Shape switch
    {
        ClipShape.Vertical916 => (1080, 1920), ClipShape.Square11 => (1080, 1080), ClipShape.Portrait45 => (1080, 1350), ClipShape.Wide169 => (1920, 1080),
        ClipShape.Custom => s.CustomW >= s.CustomH ? (1920, Even(1920 * s.CustomH / s.CustomW)) : (Even(1920 * s.CustomW / s.CustomH), 1920),
        _ => (0, 0)
    };

    public static int Even(double v) => Math.Max(2, (int)Math.Floor(v / 2) * 2);

    /// <summary>The biggest frame of ratio w:h that fits in the source, even numbers.</summary>
    public static (int W, int H) BiggestFrame(int srcW, int srcH, double w, double h)
    {
        if (srcW <= 0 || srcH <= 0) throw new ArgumentOutOfRangeException(nameof(srcW));
        double fw = srcW, fh = srcW * h / w;
        if (fh > srcH) { fh = srcH; fw = srcH * w / h; }
        return (Math.Min(srcW, Even(fw)), Math.Min(srcH, Even(fh)));
    }

    /// <summary>Everything the engine needs for one spec on one source size. Never writes a picture bigger than the source's own pixels:
    /// a crop is only scaled down, a blurred-bars canvas is never bigger than the smallest canvas that holds the picture at its own size.</summary>
    public static ClipLayout Layout(ClipSpec s, int srcW, int srcH)
    {
        if (srcW <= 0 || srcH <= 0) throw new ArgumentOutOfRangeException(nameof(srcW));
        if (Ratio(s) is not { } r || !s.IsPicture) { int ow = Even(srcW), oh = Even(srcH); return new(ow, oh, ow, oh, ow, oh, false); }
        var (tw, th) = Target(s);
        if (s.Fit == ClipFit.BlurBars)
        {
            // smallest canvas of the shape that holds the whole picture at its own size
            double cw, ch;
            if ((double)srcW / srcH > r.W / r.H) { cw = srcW; ch = srcW * r.H / r.W; } else { ch = srcH; cw = srcH * r.W / r.H; }
            double k = Math.Min(1, Math.Min(tw / cw, th / ch));
            int ow = Even(cw * k), oh = Even(ch * k);
            double f = Math.Min((double)ow / srcW, (double)oh / srcH); f = Math.Min(f, 1);
            return new(Even(srcW), Even(srcH), ow, oh, Math.Min(ow, Even(srcW * f)), Math.Min(oh, Even(srcH * f)), true);
        }
        var (bw, bh) = BiggestFrame(srcW, srcH, r.W, r.H);
        int cwid = Even(bw * s.Zoom), chei = Even(bh * s.Zoom);
        if (cwid >= tw && chei >= th) return new(cwid, chei, tw, th, tw, th, false); // big enough: the shape's own size (the ratio is off by a rounding step at most)
        double down = Math.Min(1, Math.Min((double)tw / cwid, (double)th / chei));
        int w = Even(cwid * down), h = Even(chei * down);
        return new(cwid, chei, w, h, w, h, false);
    }

    /// <summary>Where the crop frame sits for a position (0 to 1 along the free space) on a source.</summary>
    public static ClipRect FrameAt(ClipLayout layout, int srcW, int srcH, double fx, double fy)
    {
        int x = (int)Math.Round(Math.Clamp(fx, 0, 1) * (srcW - layout.CropW)), y = (int)Math.Round(Math.Clamp(fy, 0, 1) * (srcH - layout.CropH));
        x = Math.Clamp(x & ~1, 0, srcW - layout.CropW); y = Math.Clamp(y & ~1, 0, srcH - layout.CropH);
        return new(x, y, layout.CropW, layout.CropH);
    }

    /// <summary>The position of the frame at a time (seconds from the start of the clip): straight line between keyframes, held before the first and after the last.</summary>
    public static (double X, double Y) PositionAt(ClipSpec s, double t)
    {
        var k = s.Keyframes;
        if (k.Count == 0) return (s.CropX, s.CropY);
        if (t <= k[0].Time) return (k[0].X, k[0].Y);
        for (int i = 1; i < k.Count; i++)
            if (t <= k[i].Time) { double a = (t - k[i - 1].Time) / (k[i].Time - k[i - 1].Time); return (k[i - 1].X + (k[i].X - k[i - 1].X) * a, k[i - 1].Y + (k[i].Y - k[i - 1].Y) * a); }
        return (k[^1].X, k[^1].Y);
    }

    private static string N(double v) => v.ToString("0.######", CultureInfo.InvariantCulture);

    /// <summary>An ffmpeg expression of the clip time t (seconds from the start of the cut) that gives the frame's left or top edge in source pixels.</summary>
    public static string EdgeExpression(ClipSpec s, bool horizontal, int free)
    {
        var k = s.Keyframes;
        double V(double fx, double fy) => Math.Round((horizontal ? fx : fy) * free / 2) * 2;
        if (k.Count == 0) return N(V(s.CropX, s.CropY));
        if (k.Count == 1) return N(V(k[0].X, k[0].Y));
        var sb = new StringBuilder();
        double Of(int i) => V(k[i].X, k[i].Y);
        // before the first keyframe the frame waits; each span is a straight line; after the last it stays
        for (int i = 1; i < k.Count; i++)
        {
            double t0 = k[i - 1].Time, t1 = k[i].Time, a = Of(i - 1), b = Of(i);
            string line = i == 1 ? $"if(lt(t,{N(t0)}),{N(a)}," : "";
            sb.Append(line);
            sb.Append($"if(lt(t,{N(t1)}),{N(a)}+({N(b - a)})*(t-{N(t0)})/{N(t1 - t0)},");
        }
        sb.Append(N(Of(k.Count - 1)));
        sb.Append(')', k.Count - 1 + 1);
        return sb.ToString();
    }
}
