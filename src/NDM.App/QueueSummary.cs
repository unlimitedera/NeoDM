// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Globalization;
using NDM.App.Localization;

namespace NDM.App;

/// <summary>2.1.0: what a queue adds up to: how many downloads are finished, the bytes saved against the bytes known, and how many have no known size yet. Pure numbers; the sidebar row
/// shows the short form and the queue's tab window the full form.</summary>
public readonly record struct QueueSummary(int Count, int Done, long KnownTotal, long DoneBytes, int Unknown, bool Estimated, bool Paused)
{
    /// <summary>One download as the summary sees it: its state, its size (0 = unknown), what is saved and whether the size is only an estimate.</summary>
    public readonly record struct Item(string Status, long Total, long Downloaded, bool Estimated = false);

    public static QueueSummary Of(IEnumerable<Item> items, bool paused = false)
    {
        int count = 0, done = 0, unknown = 0; long total = 0, bytes = 0; bool estimated = false;
        foreach (var item in items)
        {
            count++;
            if (item.Status == "Completed")
            {
                done++;
                var size = Math.Max(item.Total, item.Downloaded);
                total += size; bytes += size; // a finished download always has its size, even when it was unknown on the way
            }
            else if (item.Total > 0) { total += item.Total; bytes += Math.Clamp(item.Downloaded, 0, item.Total); estimated |= item.Estimated; }
            else unknown++; // no size yet: it counts as a download but not in the byte totals
        }
        return new QueueSummary(count, done, total, bytes, unknown, estimated, paused);
    }

    public bool IsEmpty => Count == 0;
    /// <summary>The total is only an approximation: some downloads have no known size, or a size that is an estimate.</summary>
    public bool About => (Unknown > 0 || Estimated) && Done < Count;

    /// <summary>Whole percent of the queue: by bytes when any size is known, otherwise by finished downloads. 100 only when every download is finished.</summary>
    public int Percent
    {
        get
        {
            if (Count == 0) return 0;
            if (Done == Count) return 100;
            double fraction;
            if (KnownTotal > 0)
            {
                // a download without a size yet is counted at the average size of the others, so the percent stays an honest approximation (marked "about")
                var known = Count - Unknown; var estimate = KnownTotal + (known > 0 ? (double)KnownTotal / known * Unknown : 0);
                fraction = DoneBytes / estimate;
            }
            else fraction = (double)Done / Count;
            return Math.Clamp((int)Math.Floor(fraction * 100 + 0.5), 0, 99);
        }
    }

    /// <summary>"3 / 10 · 42%" (or "about 42%") for the sidebar row; empty for an empty queue.</summary>
    public string ShortText() => IsEmpty ? "" : Loc.T(About ? "queue.sum.short_about" : "queue.sum.short", Done, Count, Percent);

    /// <summary>"3 of 10 done · 4.2 GB of 9.9 GB · 42%" for the queue window (sizes are formatted by <paramref name="size"/>).</summary>
    public string FullText(Func<long, string>? size = null)
    {
        if (IsEmpty) return Loc.T("queue.sum.empty");
        size ??= bytes => DownloadRow.FormatBytes(bytes);
        var parts = new List<string> { Loc.T("queue.sum.done", Done, Count) };
        if (KnownTotal > 0)
            parts.Add(Unknown > 0 && Done < Count ? Loc.T("queue.sum.bytes_unknown", size(DoneBytes), size(KnownTotal), Unknown.ToString(CultureInfo.CurrentCulture)) : Loc.T("queue.sum.bytes", size(DoneBytes), size(KnownTotal)));
        parts.Add(Loc.T(About ? "queue.sum.percent_about" : "queue.sum.percent", Percent));
        if (Paused) parts.Add(Loc.T("queue.paused"));
        return string.Join(" · ", parts);
    }
}
