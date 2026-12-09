// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Text.Json;
using NDM.Core;

namespace NDM.Tests;

/// <summary>2.1.0 stage S4b, item 36: the subtitle track list for the video ribbon and the clip window, the default language, the handoff field, the lookup cache and its time limit, VTT and "subtitles only".</summary>
internal static class V2100SubtitleTests
{
    private static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
    private static SubtitleLanguage L(string code, string name, bool auto = false) => new(code, name, auto);

    public static Task TrackListBuild()
    {
        var listing = new SubtitleListing(
            new[] { L("fr", "French"), L("de", "German"), L("en", "English"), L("pt-BR", "Portuguese (Brazil)") },
            new[] { L("en-orig", "English (Original)", true), L("en", "English", true), L("ar", "Arabic", true), L("de", "German", true), L("fr", "French", true), L("ja", "Japanese", true), L("es", "Spanish", true) }, "en");
        var tracks = SubtitleTracks.Build(listing, "ar");
        var text = string.Join(", ", tracks.Select(t => t.Code + (t.Auto ? "*" : "")));
        Check(tracks.Take(4).All(t => !t.Auto) && tracks.Skip(4).All(t => t.Auto), "written tracks first, automatic ones after: " + text);
        Check(tracks.Take(4).Select(t => t.Code).SequenceEqual(new[] { "en", "fr", "de", "pt-BR" }.OrderBy(c => listing.Manual.First(m => m.Code == c).Name, StringComparer.OrdinalIgnoreCase)), "written tracks are sorted by name: " + text);
        Check(!tracks.Any(t => t.Auto && t.Code is "en" or "de" or "fr"), "an automatic track of a language that has a written one is a duplicate and is left out: " + text);
        Check(tracks.Count(t => t.Auto) == 1 && tracks.Last().Code == "ar", "the person's language (Arabic) comes in as an automatic track, the rest of the many automatic ones are left out: " + text);
        var orig = SubtitleTracks.Build(new SubtitleListing(Array.Empty<SubtitleLanguage>(), new[] { L("en", "English", true), L("en-orig", "English (Original)", true), L("ru", "Russian", true), L("fr", "French", true) }, "ru"), "fr");
        Check(orig.All(t => t.Auto) && orig[0].Original && orig.Count(t => t.Code is "en" or "en-orig") == 1, "the original-language automatic track is listed once and marked, plain English does not repeat it: " + string.Join(", ", orig.Select(t => t.Code + (t.Original ? "(orig)" : ""))));
        Check(orig.Any(t => t.Code == "ru" && t.Original) && orig.Any(t => t.Code == "fr"), "the video's own language and the person's language are there");
        Check(SubtitleTracks.Build(SubtitleListing.Empty, "en").Count == 0, "no tracks, an empty list");
        // odd codes are refused
        var odd = SubtitleTracks.Build(new SubtitleListing(new[] { L("en;rm -rf", "x"), L("", "x"), L("live_chat", "Chat"), L(new string('a', 40), "long"), L("ok", "OK"), L("../etc", "path"), L("en", "English") }, new[] { L("e n", "space", true) }), "en");
        Check(odd.Select(t => t.Code).OrderBy(c => c).SequenceEqual(new[] { "en", "ok" }), "odd codes are left out: " + string.Join(",", odd.Select(t => t.Code)));
        var named = SubtitleTracks.Build(new SubtitleListing(new[] { L("xx", "  ba\u0001d  \n"), L("yy", "") }, Array.Empty<SubtitleLanguage>()), null);
        Check(named.All(t => t.Name.All(c => !char.IsControl(c)) && t.Name.Length > 0), "names are cleaned and never empty: " + string.Join("|", named.Select(t => t.Name)));
        // the same written code twice is one track
        Check(SubtitleTracks.Build(new SubtitleListing(new[] { L("en", "English"), L("EN", "English again") }, Array.Empty<SubtitleLanguage>()), null).Count == 1, "duplicate written codes are one track");
        // a huge list is capped
        Check(SubtitleTracks.Build(new SubtitleListing(Enumerable.Range(0, 1200).Select(i => L("c" + i, "N" + i)).ToList(), Array.Empty<SubtitleLanguage>()), null).Count == SubtitleTracks.MaxTracks, "the list is capped");
        // parse of the helper's own output keeps the original language
        var json = "{\"subtitles\":{\"en\":[{\"name\":\"English\"}]},\"automatic_captions\":{\"en-orig\":[{\"name\":\"English (Original)\"}],\"ar\":[{\"name\":\"Arabic\"}]},\"language\":\"en\"}";
        var parsed = SubtitleRules.ParseListing(json); Check(parsed.OriginalLanguage == "en" && parsed.Manual.Count == 1 && parsed.Automatic.Count == 2, "the helper's language field is read");
        Check(SubtitleRules.ParseListing("{\"language\":\"en;bad\"}").OriginalLanguage is null, "a bad language field is ignored");
        return Task.CompletedTask;
    }

    public static Task DefaultLanguageRules()
    {
        QuickSubtitleTrack T(string c, bool auto = false, bool orig = false) => new(c, c, auto, orig);
        var list = new[] { T("de"), T("en"), T("fr"), T("pt-BR"), T("ru", true, true), T("ar", true) };
        Check(SubtitleTracks.DefaultIndex(list, "fr", "de") == 2, "the language picked last time comes first");
        Check(SubtitleTracks.DefaultIndex(list, "ar|auto", "de") == 5, "the last pick can be an automatic track");
        Check(SubtitleTracks.DefaultIndex(list, "ar", "de") == 0, "a last pick that is not there (written ar) falls to the browser language");
        Check(SubtitleTracks.DefaultIndex(list, null, "de-AT") == 0, "then the browser language (de-AT finds de)");
        Check(SubtitleTracks.DefaultIndex(list, null, "pt") == 3, "a bare primary tag finds the regional track");
        Check(SubtitleTracks.DefaultIndex(list, null, "ar") == 5, "the browser language can be an automatic track when no written one exists");
        Check(SubtitleTracks.DefaultIndex(list, null, "ja") == 1, "then English");
        Check(SubtitleTracks.DefaultIndex(new[] { T("fr"), T("de") }, null, "ja") == 0, "then the first track");
        Check(SubtitleTracks.DefaultIndex(Array.Empty<QuickSubtitleTrack>(), "en", "en") == -1, "an empty list has no default");
        Check(SubtitleTracks.DefaultIndex(list, "en;bad", "x y") == 1, "a bad last pick and a bad browser language are ignored, English is found");
        Check(SubtitleTracks.DefaultIndex(new[] { T("en", true, true), T("fr") }, null, "en") == 0, "an English automatic track is used when it is the only English one");
        Check(SubtitleTracks.Remember(T("ar", true)) == "ar|auto" && SubtitleTracks.Remember(T("en")) == "en", "the pick is remembered with its kind");
        return Task.CompletedTask;
    }

    public static Task HandoffFieldIsValidatedAndDropped()
    {
        QuickSubtitleChoice? Parse(string json) { using var d = JsonDocument.Parse(json); return QuickSubtitleChoice.FromJson(d.RootElement); }
        var ok = Parse("{\"mode\":\"with\",\"lang\":\"en\",\"fmt\":\"vtt\",\"auto\":true}"); Check(ok is { Only: false, Language: "en", Auto: true, Format: SubtitleFormat.Vtt }, "a good choice is read");
        Check(Parse("{\"mode\":\"only\",\"lang\":\"pt-BR\",\"fmt\":\"srt\"}") is { Only: true, Auto: false, Format: SubtitleFormat.Srt }, "subtitles only, written track, SRT");
        foreach (var bad in new[] { "{\"mode\":\"video\",\"lang\":\"en\",\"fmt\":\"srt\"}", "{\"mode\":\"with\",\"lang\":\"en;x\",\"fmt\":\"srt\"}", "{\"mode\":\"with\",\"lang\":\"en\",\"fmt\":\"ass\"}", "{\"mode\":\"with\",\"fmt\":\"srt\"}", "{\"mode\":\"with\",\"lang\":\"en\",\"fmt\":\"srt\",\"extra\":1}",
            "{\"mode\":\"with\",\"lang\":\"en\",\"fmt\":\"srt\",\"auto\":\"yes\"}", "{\"mode\":1,\"lang\":\"en\",\"fmt\":\"srt\"}", "[1]", "\"x\"", "null", "{\"mode\":\"with\",\"lang\":\"" + new string('a', 40) + "\",\"fmt\":\"srt\"}" })
            Check(Parse(bad) is null, "an invalid choice is dropped: " + bad);
        Check(new SubtitleRequest(SubtitleMode.Separate, new[] { new SubtitleChoice("en") }, SubtitleFormat.Vtt, true).IsValid && !new SubtitleRequest(SubtitleMode.Embed, new[] { new SubtitleChoice("en") }, SubtitleFormat.Srt, true).IsValid, "subtitles only is always a separate file");
        Check(SubtitleRules.SeparateName("My video.mp4", "en", SubtitleFormat.Vtt) == "My video.en.vtt" && SubtitleRules.SeparateName("My video.mp4", "en") == "My video.en.srt", "the saved file name carries the format");
        var args = SubtitleRules.FetchArguments("https://www.youtube.com/watch?v=aqz-KE-bpKQ", "yt.exe", "out", new[] { "en" }, false, "ffmpeg.exe", SubtitleFormat.Vtt);
        Check(args[args.IndexOf("--convert-subs") + 1] == "vtt" && SubtitleRules.FetchArguments("https://www.youtube.com/watch?v=aqz-KE-bpKQ", "yt.exe", "out", new[] { "en" }, false, "ffmpeg.exe")[args.IndexOf("--convert-subs") + 1] == "srt", "the helper converts to the chosen format");
        var sel = new YoutubeSelection("18", Subtitles: new SubtitleRequest(SubtitleMode.Separate, new[] { new SubtitleChoice("en") }, SubtitleFormat.Vtt, true)); sel.Validate();
        Check(JsonSerializer.Deserialize<SubtitleRequest>(JsonSerializer.Serialize(new SubtitleRequest(SubtitleMode.Separate, new[] { new SubtitleChoice("en") })))!.Format == SubtitleFormat.Srt, "an older saved request reads as SRT");
        var old = JsonSerializer.Deserialize<SubtitleRequest>("{\"Mode\":1,\"Choices\":[{\"Code\":\"en\",\"Auto\":false}]}")!; Check(old.Format == SubtitleFormat.Srt && !old.Only && old.IsValid, "a request saved by an earlier version still works");
        return Task.CompletedTask;
    }

    public static async Task LookupCacheAndTimeout()
    {
        int calls = 0; var gate = new TaskCompletionSource<SubtitleListing>(); var now = DateTimeOffset.UtcNow;
        var lookup = new QuickSubtitleLookup((u, c) => { Interlocked.Increment(ref calls); return gate.Task; }, () => now);
        var url = "https://www.youtube.com/watch?v=aqz-KE-bpKQ";
        var slow = await lookup.TracksAsync(url, "en", TimeSpan.FromMilliseconds(150), CancellationToken.None);
        Check(slow is null, "a lookup that takes longer than the wait answers 'still working' (null) and does not fail");
        var again = lookup.TracksAsync(url + "&t=5", "en", TimeSpan.FromSeconds(5), CancellationToken.None); // same video: joins the lookup that runs
        gate.SetResult(new SubtitleListing(new[] { L("en", "English") }, Array.Empty<SubtitleLanguage>()));
        var got = await again; Check(got is { Count: 1 } && calls == 1, "the second ask joins the running lookup (one helper run): " + calls);
        Check((await lookup.TracksAsync(url, "en", TimeSpan.FromMilliseconds(10), CancellationToken.None))!.Count == 1 && calls == 1, "a finished answer is kept (cache hit, no new helper run)");
        now += TimeSpan.FromMinutes(11); var gate2 = new TaskCompletionSource<SubtitleListing>(); gate2.SetResult(new SubtitleListing(new[] { L("en", "English"), L("de", "German") }, Array.Empty<SubtitleLanguage>()));
        var lookup2 = new QuickSubtitleLookup((u, c) => { Interlocked.Increment(ref calls); return gate2.Task; }, () => now);
        Check((await lookup2.TracksAsync(url, "en", TimeSpan.FromSeconds(1), CancellationToken.None))!.Count == 2 && calls == 2, "a fresh lookup after the cache time asks again");
        now += QuickSubtitleLookup.CacheTime + TimeSpan.FromSeconds(1); int third = 0;
        var lookup3 = new QuickSubtitleLookup((u, c) => { third++; return Task.FromResult(SubtitleListing.Empty); }, () => now);
        await lookup3.TracksAsync(url, null, TimeSpan.FromSeconds(1), CancellationToken.None); now += QuickSubtitleLookup.CacheTime + TimeSpan.FromSeconds(1); await lookup3.TracksAsync(url, null, TimeSpan.FromSeconds(1), CancellationToken.None);
        Check(third == 2, "the answer is forgotten after a few minutes");
        var failing = new QuickSubtitleLookup((u, c) => throw new YoutubeException("youtube.metadata"));
        Check((await failing.TracksAsync(url, "en", TimeSpan.FromSeconds(2), CancellationToken.None))!.Count == 0, "a failed lookup is an empty list, not an error");
        try { await lookup.TracksAsync("https://example.com/x", "en", TimeSpan.FromSeconds(1), CancellationToken.None); throw new Exception("a page that is not a video was accepted"); } catch (ArgumentException) { }
        using var stop = new CancellationTokenSource(); var never = new QuickSubtitleLookup((u, c) => new TaskCompletionSource<SubtitleListing>().Task); stop.CancelAfter(100);
        try { await never.TracksAsync(url, "en", TimeSpan.FromSeconds(30), stop.Token); throw new Exception("not cancelled"); } catch (OperationCanceledException) { }
    }
}
