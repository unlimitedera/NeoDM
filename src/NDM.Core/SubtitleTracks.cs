// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Text.Json;

namespace NDM.Core;

/// <summary>One subtitle track offered to the person: by the video's makers (written) or made by the site (Auto). Original = the automatic track in the language the video is spoken in.</summary>
public sealed record QuickSubtitleTrack(string Code, string Name, bool Auto, bool Original = false);

/// <summary>2.1.0, item 36: builds the short list of subtitle tracks for the video ribbon and the clip window, and picks the language to start with. Shared by the browser lookup and the clip window.</summary>
public static class SubtitleTracks
{
    public const int MaxTracks = 400, MaxCode = 24;
    /// <summary>Codes the list accepts: plain language tags (en, pt-BR, en-orig, zh-Hans). Anything else is left out.</summary>
    public static bool OddCode(string? code) => code is null || code.Length > MaxCode || !SubtitleRequest.SafeCode(code) || code.Equals("live_chat", StringComparison.OrdinalIgnoreCase);
    private static string Primary(string code) => code.Split('-', '_')[0].ToLowerInvariant();
    private static bool IsOrig(string code) => code.EndsWith("-orig", StringComparison.OrdinalIgnoreCase);

    /// <summary>Written tracks first (by name), then the automatic ones that matter: the original-language one, English, and the person's language. A language is listed once: a written track beats an automatic one.</summary>
    public static IReadOnlyList<QuickSubtitleTrack> Build(SubtitleListing listing, string? browserLanguage = null)
    {
        var result = new List<QuickSubtitleTrack>();
        var seenCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var l in listing.Manual.Where(l => !OddCode(l.Code)).OrderBy(l => l.Name, StringComparer.OrdinalIgnoreCase).ThenBy(l => l.Code, StringComparer.OrdinalIgnoreCase))
            if (seenCodes.Add(l.Code) && result.Count < MaxTracks) result.Add(new(l.Code, CleanName(l.Name, l.Code), false));
        var writtenLanguages = result.Select(t => Primary(t.Code)).ToHashSet();
        var autos = listing.Automatic.Where(l => !OddCode(l.Code)).GroupBy(l => l.Code, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
        string? original = listing.OriginalLanguage is { } o && !OddCode(o) ? Primary(o) : null;
        var browser = !string.IsNullOrWhiteSpace(browserLanguage) && SubtitleRequest.SafeCode(browserLanguage.Trim()) ? Primary(browserLanguage.Trim()) : null;
        var picks = new List<(SubtitleLanguage L, bool Orig)>();
        foreach (var l in autos.Where(l => IsOrig(l.Code))) picks.Add((l, true));
        if (original is not null) foreach (var l in autos.Where(l => !IsOrig(l.Code) && l.Code.Equals(original, StringComparison.OrdinalIgnoreCase))) picks.Add((l, true));
        foreach (var l in autos.Where(l => l.Code.Equals("en", StringComparison.OrdinalIgnoreCase))) picks.Add((l, false));
        if (browser is not null) foreach (var l in autos.Where(l => Primary(l.Code) == browser && !IsOrig(l.Code))) picks.Add((l, false));
        var autoLanguages = new HashSet<string>();
        foreach (var (l, orig) in picks)
        {
            var key = Primary(l.Code);
            if (writtenLanguages.Contains(key) || !autoLanguages.Add(key) || result.Count >= MaxTracks) continue;
            result.Add(new(l.Code, CleanName(l.Name, l.Code), true, orig));
        }
        return result;
    }
    private static string CleanName(string? name, string code) { var n = new string((name ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim(); if (n.Length == 0) n = SubtitleRules.LanguageName(code); return n.Length > 80 ? n[..80] : n; }

    /// <summary>The track to start with: the one picked last time, else the person's language (written first), else English, else the first. -1 for an empty list. <paramref name="last"/> is "en" or "en|auto".</summary>
    public static int DefaultIndex(IReadOnlyList<QuickSubtitleTrack> tracks, string? last, string? browserLanguage)
    {
        if (tracks.Count == 0) return -1;
        if (!string.IsNullOrWhiteSpace(last))
        {
            var parts = last.Split('|'); bool auto = parts.Length > 1 && parts[1] == "auto";
            var hit = Find(tracks, t => t.Code.Equals(parts[0], StringComparison.OrdinalIgnoreCase) && t.Auto == auto); if (hit >= 0) return hit;
        }
        int ByLanguage(string tag)
        {
            var primary = Primary(tag);
            foreach (var wantAuto in new[] { false, true })
            {
                var exact = Find(tracks, t => t.Auto == wantAuto && t.Code.Equals(tag, StringComparison.OrdinalIgnoreCase)); if (exact >= 0) return exact;
                var plain = Find(tracks, t => t.Auto == wantAuto && !t.Original && Primary(t.Code) == primary); if (plain >= 0) return plain;
                var any = Find(tracks, t => t.Auto == wantAuto && Primary(t.Code) == primary); if (any >= 0) return any;
            }
            return -1;
        }
        if (!string.IsNullOrWhiteSpace(browserLanguage) && SubtitleRequest.SafeCode(browserLanguage.Trim())) { var b = ByLanguage(browserLanguage.Trim()); if (b >= 0) return b; }
        var en = ByLanguage("en"); return en >= 0 ? en : 0;
    }
    private static int Find(IReadOnlyList<QuickSubtitleTrack> tracks, Func<QuickSubtitleTrack, bool> test) { for (int i = 0; i < tracks.Count; i++) if (test(tracks[i])) return i; return -1; }

    public static string Remember(QuickSubtitleTrack track) => track.Code + (track.Auto ? "|auto" : "");
}

/// <summary>The optional choice that rides with a YouTube page-link handoff: "with" (video and subtitles) or "only" (just the subtitle file), the language and the file format.
/// A value that fails the checks is dropped (the handoff goes on without it), never refused.</summary>
public sealed record QuickSubtitleChoice(bool Only, string Language, bool Auto, SubtitleFormat Format)
{
    public static QuickSubtitleChoice? FromJson(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Object) return null;
        string? mode = null, lang = null, fmt = null; bool auto = false;
        foreach (var p in e.EnumerateObject())
        {
            switch (p.Name)
            {
                case "mode" when p.Value.ValueKind == JsonValueKind.String: mode = p.Value.GetString(); break;
                case "lang" when p.Value.ValueKind == JsonValueKind.String: lang = p.Value.GetString(); break;
                case "fmt" when p.Value.ValueKind == JsonValueKind.String: fmt = p.Value.GetString(); break;
                case "auto": if (p.Value.ValueKind is JsonValueKind.True or JsonValueKind.False) auto = p.Value.GetBoolean(); else return null; break;
                default: return null;
            }
        }
        return Make(mode, lang, auto, fmt);
    }
    public static QuickSubtitleChoice? Make(string? mode, string? lang, bool auto, string? fmt)
    {
        if (mode is not ("with" or "only") || SubtitleTracks.OddCode(lang) || fmt is not ("srt" or "vtt")) return null;
        return new(mode == "only", lang!, auto, fmt == "vtt" ? SubtitleFormat.Vtt : SubtitleFormat.Srt);
    }
}

/// <summary>What the lookup for the video ribbon answers: the tracks of a video. Cached for a few minutes; one lookup at a time per video.</summary>
public sealed class QuickSubtitleLookup
{
    public static readonly TimeSpan CacheTime = TimeSpan.FromMinutes(10);
    private readonly Func<string, CancellationToken, Task<SubtitleListing>> lister; private readonly Func<DateTimeOffset> clock;
    private readonly Dictionary<string, (DateTimeOffset At, SubtitleListing Listing)> cache = new(); private readonly Dictionary<string, Task<SubtitleListing>> running = new(); private readonly object gate = new();
    public QuickSubtitleLookup(Func<string, CancellationToken, Task<SubtitleListing>> lister, Func<DateTimeOffset>? clock = null) { this.lister = lister; this.clock = clock ?? (() => DateTimeOffset.UtcNow); }

    /// <summary>The tracks, or null when the lookup is still running after <paramref name="wait"/> (it goes on and the next ask finds the answer).</summary>
    public async Task<IReadOnlyList<QuickSubtitleTrack>?> TracksAsync(string pageUrl, string? browserLanguage, TimeSpan wait, CancellationToken cancellation)
    {
        var key = YoutubeUrls.Canonical(pageUrl); Task<SubtitleListing> task;
        lock (gate)
        {
            if (cache.TryGetValue(key, out var hit) && clock() - hit.At < CacheTime) return SubtitleTracks.Build(hit.Listing, browserLanguage);
            if (!running.TryGetValue(key, out task!))
            {
                task = running[key] = Task.Run(async () =>
                {
                    try
                    {
                        var l = await lister(key, CancellationToken.None).ConfigureAwait(false);
                        lock (gate) { cache[key] = (clock(), l); if (cache.Count > 50) foreach (var old in cache.OrderBy(c => c.Value.At).Take(10).Select(c => c.Key).ToList()) cache.Remove(old); }
                        return l;
                    }
                    finally { lock (gate) running.Remove(key); }
                });
            }
        }
        var done = await Task.WhenAny(task, Task.Delay(wait, cancellation)).ConfigureAwait(false);
        cancellation.ThrowIfCancellationRequested();
        if (done != task) return null;
        try { return SubtitleTracks.Build(await task.ConfigureAwait(false), browserLanguage); } catch (Exception ex) when (ex is not OperationCanceledException) { return Array.Empty<QuickSubtitleTrack>(); }
    }
}
