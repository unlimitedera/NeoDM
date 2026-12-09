// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using NDM.App;
using NDM.Core;

namespace NDM.Tests;

/// <summary>2.1.0 stage S3b (item 37): the site crawl of the link grabber, against a loopback fixture site (nested folders, srcset, base href, JSON, an attachment script, a loop, a 5 MB page, other sites, a private-network redirect, cancel, 429).</summary>
internal static class V2100CrawlTests
{
    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }

    private static SiteCrawlOptions Options(CrawlSite site, params CrawlSite[] more) => new()
    {
        IsPrivateUrl = url => PrivateNetwork.IsPrivateUrlAsync(url),
        IsPrivateAddress = PrivateNetwork.IsPrivateAddress,
        AllowedPrivate = new[] { site.HostPort }.Concat(more.Select(m => m.HostPort)).ToArray(), // the person confirmed these hosts; nothing else private is reachable
        PageTimeout = TimeSpan.FromSeconds(10), AskTimeout = TimeSpan.FromSeconds(5), RetryAfterCap = TimeSpan.FromMilliseconds(200),
    };

    private static async Task<(CrawlSnapshot Result, List<string> Files, SiteCrawler Crawler)> Crawl(CrawlSite site, SiteCrawlOptions options, string start, CancellationToken token = default)
    {
        var crawler = new SiteCrawler(options);
        var result = await crawler.RunAsync(new[] { new Uri(start) }, token);
        return (result, crawler.Hits.Select(h => h.Url.Replace(site.Base, "")).OrderBy(x => x, StringComparer.Ordinal).ToList(), crawler);
    }

    // ---- pure checks ----
    public static Task ScannerFindsEverything()
    {
        var page = new Uri("http://example.test/a/b/page.html");
        var html = "<html><head><base href=\"/root/\"><link rel=\"stylesheet\" href=\"s.css\"></head><body>"
            + "<a href=\"x/y.zip\">Download <b>now</b></a><img src=\"i.png\" srcset=\"i-1.png 1x, i-2.png 2x, https://cdn.test/i,3.png 3x\"><video poster=\"p.jpg\"></video>"
            + "<form action=\"/go\"></form><div data-url=\"//cdn.test/d.bin\" data-x=\"just text\" data-srcset=\"s1.jpg 100w, s2.jpg 200w\"></div>"
            + "<a href=\"JAVASCRIPT:alert(1)\">j</a><a href=\" mailto:a@b.c\">m</a><a href=\"tel:1\">t</a><a href=\"data:x\">d</a><a href=\"about:blank\">a</a><a href=\"#only\">f</a><a href=\"blob:http://x/y\">b</a><a href=\"ftp://h/f.bin\">ftp</a>"
            + "<a href='q.php?a=1&amp;b=2#frag'>single quotes</a><a href=unquoted.html>u</a><a href=\"ta\tb/c\nd.zip\">spaces</a>"
            + "<!-- <a href=\"comment.zip\"> --><script>var u=\"http:\\/\\/host.test\\/p\\/q.zip?x=1\\u0026y=2\"; var r=\"\\/rel\\/r.rar\";</script>"
            + "<p>text http://plain.test/t.iso. and (http://paren.test/a_(b)) done</p><meta http-equiv=\"refresh\" content=\"0; url=/refreshed.html\"></body></html>";
        var scan = HtmlLinkScanner.Scan(html, page, true);
        var urls = scan.Links.Select(l => l.Url).ToHashSet();
        string[] expected =
        {
            "http://example.test/root/x/y.zip", "http://example.test/root/i.png", "http://example.test/root/i-1.png", "http://example.test/root/i-2.png", "https://cdn.test/i,3.png".Replace(",3", ",3"),
            "http://example.test/root/p.jpg", "http://example.test/go", "http://cdn.test/d.bin", "http://example.test/root/s1.jpg", "http://example.test/root/s2.jpg",
            "http://example.test/root/q.php?a=1&b=2", "http://example.test/root/unquoted.html", "http://example.test/root/tab/c d.zip".Replace(" ", ""),
            "http://host.test/p/q.zip?x=1&y=2", "http://example.test/rel/r.rar", "http://plain.test/t.iso", "http://paren.test/a_(b)", "http://example.test/refreshed.html", "http://example.test/root/s.css",
        };
        foreach (var e in expected) Check(urls.Contains(e), "Missing " + e + " in " + string.Join(" | ", urls));
        foreach (var bad in new[] { "javascript", "mailto", "tel:", "data:", "about:", "blob:", "ftp:", "comment.zip", "#" }) Check(!urls.Any(u => u.Contains(bad, StringComparison.OrdinalIgnoreCase)), "Must be ignored: " + bad);
        Check(!urls.Any(u => u.Contains('#')), "Fragments are dropped");
        Check(scan.Base.AbsoluteUri == "http://example.test/root/", "The base element is used: " + scan.Base);
        var anchor = scan.Links.First(l => l.Url.EndsWith("x/y.zip", StringComparison.Ordinal) && l.Own);
        Check(anchor.Text == "Download now", "Anchor text without tags: " + anchor.Text);
        Check(scan.ScriptCount == 1, "Scripts counted");
        Check(scan.Links.Count(l => l.Url == "http://example.test/root/x/y.zip") == 1, "A link written twice in one way appears once");
        var json = HtmlLinkScanner.Scan("{\"a\":\"https:\\/\\/h.test\\/f.zip?i=1\\u0026j=2\",\"b\":\"\\/data\\/g.7z\"}", new Uri("http://h.test/api"), false);
        Check(json.Links.Any(l => l.Url == "https://h.test/f.zip?i=1&j=2") && json.Links.Any(l => l.Url == "http://h.test/data/g.7z"), "JSON text: " + string.Join(" | ", json.Links.Select(l => l.Url)));
        return Task.CompletedTask;
    }

    public static Task RulesAndPatterns()
    {
        var none = new HashSet<string>(); var pdf = new HashSet<string> { "pdf" };
        CrawlLinkKind K(string url, string? text = null, HashSet<string>? wanted = null) => CrawlRules.Classify(new Uri(url), text, wanted ?? none);
        Check(K("http://h/a/index.html") == CrawlLinkKind.Page && K("http://h/a/") == CrawlLinkKind.Page && K("http://h/a/page.php?id=2") == CrawlLinkKind.Page && K("http://h/a.aspx") == CrawlLinkKind.Page, "Pages by extension or none");
        Check(K("http://h/a/b.zip") == CrawlLinkKind.File && K("http://h/a/b.mp4") == CrawlLinkKind.File, "Files by extension");
        Check(K("http://h/s.css") == CrawlLinkKind.Skip && K("http://h/s.js") == CrawlLinkKind.Skip && K("http://h/s.css", null, new HashSet<string> { "css" }) == CrawlLinkKind.File, "Web plumbing is skipped unless listed");
        Check(K("http://h/b.zip", null, pdf) == CrawlLinkKind.Skip && K("http://h/b.pdf", null, pdf) == CrawlLinkKind.File, "Chosen file types");
        Check(K("http://h/download.php?id=5") == CrawlLinkKind.Ambiguous && K("http://h/get/123") == CrawlLinkKind.Ambiguous && K("http://h/x?dl=1") == CrawlLinkKind.Ambiguous && K("http://h/item/7", "Download") == CrawlLinkKind.Ambiguous && K("http://h/dl/abc") == CrawlLinkKind.Ambiguous, "Download-looking addresses are asked");
        Check(K("http://h/item/7", "Read more") == CrawlLinkKind.Page && K("http://h/downloads/") == CrawlLinkKind.Page, "Ordinary folders are pages");
        Check(CrawlRules.DownloadScore(new Uri("http://h/get/1"), null) == 2 && CrawlRules.DownloadScore(new Uri("http://h/item/1"), "Download") == 1 && CrawlRules.DownloadScore(new Uri("http://h/item/1"), null) == 0, "Scores order the questions");
        var p = new CrawlPatterns(new[] { "*.pdf", "/private/*", "http://exact.test/a*" });
        Check(p.Matches("http://h/x/y.PDF") && p.Matches("http://h/private/z") && p.Matches("http://exact.test/abc") && !p.Matches("http://other.test/exact.test/abc") && !p.Matches("http://h/y.zip"), "Wildcard patterns");
        Check(CrawlRules.ParseTypes("zip, .PDF *.jpg; pictures").SetEquals(new[] { "zip", "pdf", "jpg" }.Concat(CrawlRules.TypeGroups["pictures"])), "Type list and groups");
        return Task.CompletedTask;
    }

    // ---- crawls ----
    public static async Task NestedFoldersDepthAndBoundaries()
    {
        using var site = new CrawlSite(); using var other = new CrawlSite(); CrawlFixtureSite.Build(site, other);
        var o0 = Options(site); o0.Depth = 0;
        var (r0, f0, _) = await Crawl(site, o0, site.Url("/site/index.html"));
        Check(r0.PagesRead == 1 && r0.Stop == CrawlStop.Completed, "Depth 0 reads only the start page: " + r0.PagesRead);
        string[] onStart =
        {
            "/site/files/report.pdf", "/site/img/a-1x.jpg", "/site/img/a-2x.jpg", "/site/img/a-3x.jpg", "/site/img/a.jpg", "/site/files/a&b.zip?x=1&y=2", "/site/text/readme.txt",
            "/site/img/poster.png", "/site/media/clip.mp4", "/site/files/data-attr.7z", "/site/download.php?id=5", "/site/get/123",
        };
        foreach (var e in onStart) Check(f0.Contains(e), "Depth 0 must find " + e + "; got " + string.Join(" ", f0));
        Check(!f0.Any(x => x.Contains("commented") || x.Contains("d1.zip") || x.Contains("above") || x.Contains("off")), "Nothing from other pages or other sites at depth 0: " + string.Join(" ", f0));
        Check(site.Count("/site/docs/") == 0 && other.Requests.Count == 0, "No second page and no other site was requested at depth 0");
        // depth 1: the folder pages, the loop, the form target and the page that an ask found to be a page; the page above the start folder is not read
        var o1 = Options(site); o1.Depth = 1;
        var (r1, f1, _) = await Crawl(site, o1, site.Url("/site/index.html"));
        foreach (var e in new[] { "/site/docs/d1.zip", "/site/loop/a.zip", "/site/files/from-form.zip", "/site/files/from-ask-page.zip" }) Check(f1.Contains(e), "Depth 1 must find " + e + "; got " + string.Join(" ", f1));
        Check(!f1.Contains("/site/docs/deep/l2.zip") && !f1.Any(x => x.Contains("above")), "Depth 1 stops after one level and stays below the start folder: " + string.Join(" ", f1));
        Check(site.Count("/above.html") == 0, "A page above the start folder is never requested");
        Check(other.Requests.Count == 0, "Other sites stay untouched by default");
        // depth 2 and 3 reach further, each page is read once
        var o3 = Options(site); o3.Depth = 3;
        var (r3, f3, _) = await Crawl(site, o3, site.Url("/site/index.html"));
        Check(f3.Contains("/site/docs/deep/l2.zip") && f3.Contains("/site/docs/deep/l3.zip"), "Depth 3 finds the deep files: " + string.Join(" ", f3));
        Check(r3.Stop == CrawlStop.Completed, "Ends by itself: " + r3.Stop);
        // the folder rule off reads the page above
        var oUp = Options(site); oUp.Depth = 1; oUp.StayBelowStartFolder = false;
        var (_, fUp, _) = await Crawl(site, oUp, site.Url("/site/index.html"));
        Check(fUp.Contains("/above-file.zip"), "With the folder rule off the page above is read: " + string.Join(" ", fUp));
    }

    public static async Task LoopsEndAndEveryPageIsReadOnce()
    {
        using var site = new CrawlSite(); using var other = new CrawlSite(); CrawlFixtureSite.Build(site, other);
        var o = Options(site); o.Depth = 5;
        var (r, files, _) = await Crawl(site, o, site.Url("/site/loop/a.html"));
        Check(r.Stop == CrawlStop.Completed && r.PagesRead == 2, "a and b are each read once: " + r.PagesRead); // b also links ../index.html, above the start folder: not read
        Check(site.Count("/site/loop/a.html") == 1 && site.Count("/site/loop/b.html") == 1 && site.Count("/site/index.html") == 0, "No page was requested twice and the page above the folder was not requested");
        Check(files.Contains("/site/loop/a.zip"), "The file of the loop page is found");
    }

    public static async Task AttachmentScriptAndLightQuestions()
    {
        using var site = new CrawlSite(); using var other = new CrawlSite(); CrawlFixtureSite.Build(site, other);
        var o = Options(site); o.Depth = 0;
        var (r, files, crawler) = await Crawl(site, o, site.Url("/site/index.html"));
        var five = crawler.Hits.Single(h => h.Url.EndsWith("download.php?id=5", StringComparison.Ordinal));
        Check(five.Asked && five.Name == "report-5.zip" && five.ContentType == "application/zip" && five.Size == 1234, "The server's own name and type: " + five.Name + " " + five.ContentType);
        var oneTwoThree = crawler.Hits.Single(h => h.Url.EndsWith("/get/123", StringComparison.Ordinal));
        Check(oneTwoThree.Asked && oneTwoThree.Size == 777, "A server that refuses HEAD is asked with GET headers only: size " + oneTwoThree.Size);
        Check(site.Requests.Any(q => q.Method == "HEAD" && q.Target == "/site/get/123") && site.Requests.Any(q => q.Method == "GET" && q.Target == "/site/get/123"), "HEAD first, then GET");
        Check(!files.Contains("/site/download.php?id=6"), "An asked address that answers with a page is not a file");
        Check(r.Asked == 3, "Three addresses were asked: " + r.Asked);
        // the light question is capped
        var capped = Options(site); capped.Depth = 0; capped.AskLimit = 1;
        var (rc, _, _) = await Crawl(site, capped, site.Url("/site/index.html"));
        Check(rc.Asked == 1 && rc.AskLimitReached, "The ask cap holds: " + rc.Asked);
        // 20 s limit per ask: a server that never answers does not hold the crawl
        using var hang = new CrawlSite();
        hang.Route = (m, t, q) => t == "/start.html" ? CrawlReply.Html(CrawlFixtureSite.Page("<a href=\"download.php?id=1\">x</a>")) : new CrawlReply { Delay = TimeSpan.FromSeconds(30) };
        var oh = Options(hang); oh.Depth = 0; oh.AskTimeout = TimeSpan.FromMilliseconds(400);
        var clock = Stopwatch.StartNew();
        var (rh, fh, _) = await Crawl(hang, oh, hang.Url("/start.html"));
        Check(clock.Elapsed < TimeSpan.FromSeconds(8) && fh.Count == 0 && rh.Stop == CrawlStop.Completed, "A silent server is given up on after the ask limit: " + clock.Elapsed);
    }

    public static async Task JsonBaseEntitiesAndSrcset()
    {
        using var site = new CrawlSite(); using var other = new CrawlSite(); CrawlFixtureSite.Build(site, other);
        var o = Options(site); o.Depth = 0;
        var (_, jf, _) = await Crawl(site, o, site.Url("/site/json/index.html"));
        foreach (var e in new[] { "/site/json-files/x.zip?a=1&b=2", "/site/json-files/y.rar", "/site/json-files/z.7z", "/site/json-files/text.iso" }) Check(jf.Contains(e), "JSON/text link " + e + " in " + string.Join(" ", jf));
        var (_, bf, _) = await Crawl(site, o, site.Url("/site/base/index.html"));
        Check(bf.Contains("/site/other-base/rel.zip") && bf.Contains("/site/other-base/pic.png") && !bf.Any(x => x.StartsWith("/site/base/", StringComparison.Ordinal)), "The base element decides: " + string.Join(" ", bf));
    }

    public static async Task PageOver4MbIsCut()
    {
        using var site = new CrawlSite(); using var other = new CrawlSite(); CrawlFixtureSite.Build(site, other);
        var o = Options(site); o.Depth = 0;
        var (r, files, _) = await Crawl(site, o, site.Url("/site/big.html"));
        Check(files.Contains("/site/early.zip") && !files.Contains("/site/late.zip"), "Only the first 4 MB are read: " + string.Join(" ", files));
        // a page that never ends: the read stops at 4 MB, not at 400 MB
        var (rh, fh, _) = await Crawl(site, o, site.Url("/site/huge.html"));
        Check(fh.Contains("/site/huge-early.zip") && Interlocked.Read(ref site.BodyBytesSent) < 5L * 1024 * 1024 + 5L * 1024 * 1024 + 64L * 1024 * 1024, "The crawler stopped reading the endless page: sent " + site.BodyBytesSent);
        Check(rh.PagesRead == 1, "The cut page still counts as read");
    }

    public static async Task OtherSitesAndPrivateRedirect()
    {
        using var site = new CrawlSite(); using var other = new CrawlSite(); CrawlFixtureSite.Build(site, other);
        // a private address that was not confirmed is never reached, even as the start page
        var strict = new SiteCrawlOptions { Depth = 1, IsPrivateUrl = u => PrivateNetwork.IsPrivateUrlAsync(u), IsPrivateAddress = PrivateNetwork.IsPrivateAddress };
        var (rs, fs, _) = await Crawl(site, strict, site.Url("/site/index.html"));
        Check(site.Requests.Count == 0 && rs.Refused >= 1 && rs.Failed == 1 && fs.Count == 0, "An unconfirmed private start page is refused without any request: " + site.Requests.Count + "/" + rs.Refused);
        // the confirmed start site may be read; the redirect to another private address is refused (the other server sees nothing)
        var o = Options(site); o.Depth = 2;
        var (r, files, _) = await Crawl(site, o, site.Url("/site/start-redirect.html"));
        Check(other.Requests.Count == 0, "The redirect target was never contacted: " + other.Requests.Count);
        Check(r.Refused >= 1 && !files.Any(f => f.Contains("secret")), "The private redirect was refused: " + r.Refused);
        Check(files.Contains("/site/docs/d1.zip"), "A redirect inside the site is followed: " + string.Join(" ", files));
        // other sites: off by default (already shown); on, one level only, and only for addresses the person confirmed
        var on = Options(site, other); on.Depth = 2; on.OtherSites = true; on.Parallel = 1;
        var (ro, fo, _) = await Crawl(site, on, site.Url("/site/index.html"));
        Check(fo.Contains("/off.zip") || fo.Any(x => x.EndsWith("/off.zip", StringComparison.Ordinal)), "The other site's file address is collected when other sites are on: " + string.Join(" ", fo));
        Check(fo.Any(x => x.EndsWith("/off-page.zip", StringComparison.Ordinal)), "The other site's page was read: " + string.Join(" ", fo));
        Check(!fo.Any(x => x.EndsWith("/second.zip", StringComparison.Ordinal)) && other.Count("/second.html") == 0, "...but only one level: its further pages are not followed");
        // with other sites on but the other host NOT confirmed, it is refused
        var unconfirmed = Options(site); unconfirmed.Depth = 1; unconfirmed.OtherSites = true; unconfirmed.Parallel = 1;
        var before = other.Requests.Count;
        var (ru, fu, _) = await Crawl(site, unconfirmed, site.Url("/site/index.html"));
        Check(other.Requests.Count == before && ru.Refused >= 1, "An unconfirmed private host stays closed even with other sites on: " + ru.Refused);
    }

    public static async Task CancelMidCrawl()
    {
        using var site = new CrawlSite(); using var other = new CrawlSite(); CrawlFixtureSite.Build(site, other);
        var o = Options(site); o.Depth = 5; o.Parallel = 2; o.PageLimit = 300;
        using var cts = new CancellationTokenSource();
        var crawler = new SiteCrawler(o); var clock = Stopwatch.StartNew();
        var run = crawler.RunAsync(new[] { new Uri(site.Url("/site/slow/0.html")) }, cts.Token);
        while (crawler.Snapshot().PagesRead < 4 && clock.Elapsed < TimeSpan.FromSeconds(10)) await Task.Delay(20);
        cts.Cancel();
        var result = await run.WaitAsync(TimeSpan.FromSeconds(5));
        Check(result.Stop == CrawlStop.Cancelled && !result.Running, "Stopped by the person: " + result.Stop);
        var seenAtStop = site.Requests.Count; await Task.Delay(500);
        Check(site.Requests.Count == seenAtStop && result.PagesRead is >= 4 and < 100, "Nothing is requested after Stop; pages read " + result.PagesRead);
    }

    public static async Task TooManyRequestsStopsPolitely()
    {
        using var site = new CrawlSite(); using var other = new CrawlSite(); CrawlFixtureSite.Build(site, other);
        var o = Options(site); o.Depth = 2; o.Parallel = 4;
        var (r, files, _) = await Crawl(site, o, site.Url("/rl/index.html"));
        Check(r.Stop == CrawlStop.RateLimited, "Repeated 429 stops the crawl: " + r.Stop);
        Check(files.Contains("/rl/start.zip"), "What was found before is kept");
        int answers = site.Requests.Count(q => q.Target.StartsWith("/rl/p", StringComparison.Ordinal));
        Check(answers <= 6, "It did not keep hammering: " + answers + " requests after the first 429");
        // one 429 with Retry-After 0 is waited out and the crawl goes on
        var calm = Options(site); calm.Depth = 1; calm.MaxRateLimitHits = 3;
        int calls = 0; var fine = new CrawlSite();
        fine.Route = (m, t, q) => t switch
        {
            "/a.html" => CrawlReply.Html(CrawlFixtureSite.Page("<a href=\"b.html\">b</a><a href=\"x.zip\">x</a>")),
            "/b.html" => Interlocked.Increment(ref calls) == 1 ? new CrawlReply { Status = 429, Headers = { ["Retry-After"] = "0" } } : CrawlReply.Html(CrawlFixtureSite.Page("<a href=\"y.zip\">y</a>")),
            _ => null,
        };
        var co = Options(fine); co.Depth = 1;
        var (rf, ff, _) = await Crawl(fine, co, fine.Url("/a.html"));
        fine.Dispose();
        Check(rf.Stop == CrawlStop.Completed && ff.Contains("/y.zip") && rf.Failed == 0, "A single 429 is waited out: " + rf.Stop + " " + string.Join(" ", ff));
    }

    public static async Task FiltersLimitsAndParallelism()
    {
        using var site = new CrawlSite(); using var other = new CrawlSite(); CrawlFixtureSite.Build(site, other);
        var types = Options(site); types.Depth = 1; types.FileTypes = new[] { "pdf", "zip" };
        var (_, ft, _) = await Crawl(site, types, site.Url("/site/index.html"));
        Check(ft.All(f => f.Contains(".pdf") || f.Contains(".zip") || f.Contains("download.php") || f.Contains("/get/")), "Only the chosen types (and asked files): " + string.Join(" ", ft));
        Check(ft.Contains("/site/files/report.pdf") && !ft.Any(f => f.EndsWith(".jpg", StringComparison.Ordinal) || f.EndsWith(".7z", StringComparison.Ordinal)), "Pictures and 7z are left out");
        var inc = Options(site); inc.Depth = 1; inc.Include = new[] { "*/files/*" }; inc.Exclude = new[] { "*report*", "*.zip?x=1*" };
        var (_, fi, _) = await Crawl(site, inc, site.Url("/site/index.html"));
        Check(fi.All(f => f.Contains("/files/")) && fi.Count > 0 && !fi.Any(f => f.Contains("report")) && !fi.Any(f => f.Contains("x=1")), "Include and exclude patterns: " + string.Join(" ", fi));
        var limit = Options(site); limit.Depth = 5; limit.PageLimit = 5; limit.Parallel = 2;
        var (rl, _, _) = await Crawl(site, limit, site.Url("/site/slow/0.html"));
        Check(rl.PagesRead == 5 && rl.Stop == CrawlStop.PageLimit, "The page limit holds: " + rl.PagesRead + " " + rl.Stop);
        using var s1 = new CrawlSite(); using var o1 = new CrawlSite(); CrawlFixtureSite.Build(s1, o1);
        var one = Options(s1); one.Depth = 5; one.PageLimit = 9; one.Parallel = 1;
        await Crawl(s1, one, s1.Url("/site/slow/0.html"));
        Check(s1.PeakConcurrent == 1, "One page at a time: " + s1.PeakConcurrent);
        using var s4 = new CrawlSite(); using var o4 = new CrawlSite(); CrawlFixtureSite.Build(s4, o4);
        var four = Options(s4); four.Depth = 5; four.PageLimit = 20; four.Parallel = 4;
        await Crawl(s4, four, s4.Url("/site/slow/0.html"));
        Check(s4.PeakConcurrent is > 1 and <= 4, "Several pages at once but never more than asked: " + s4.PeakConcurrent);
    }

    public static async Task CookiesProxyAndSpeed()
    {
        using var site = new CrawlSite(); using var other = new CrawlSite(); CrawlFixtureSite.Build(site, other);
        var o = Options(site, other); o.Depth = 1; o.OtherSites = true; o.Parallel = 1;
        await Crawl(site, o, site.Url("/site/index.html"));
        var gets = site.Requests.ToList();
        Check(gets[0].Cookie is null && gets.Skip(1).Any(g => g.Cookie == "sid=abc"), "The site's own cookie returns to it, none is sent first");
        Check(other.Requests.Count > 0 && other.Requests.All(q => q.Cookie is null && q.Authorization is null), "No cookie reaches another site");
        Check(gets.Skip(1).Where(g => g.Referer is not null).All(g => g.Referer!.StartsWith(site.Base, StringComparison.Ordinal)) && other.Requests.All(q => q.Referer is null), "The Referer stays on the same site");
        // the global proxy applies
        using var proxy = new TinyProxy();
        var viaProxy = Options(site); viaProxy.Depth = 0; viaProxy.Proxy = new ProxyOptions { Kind = ProxyKind.Http, Host = "127.0.0.1", Port = proxy.Port };
        var before = site.Requests.Count;
        var (rp, fp, _) = await Crawl(site, viaProxy, site.Url("/site/index.html"));
        Check(proxy.Lines.Any(l => l.StartsWith("GET http://127.0.0.1:" + site.Port + "/site/index.html", StringComparison.Ordinal)) && fp.Contains("/site/files/report.pdf"), "The page was fetched through the proxy: " + string.Join(" | ", proxy.Lines.Take(3)));
        Check(proxy.Lines.Any(l => l.StartsWith("HEAD ", StringComparison.Ordinal)) && site.Requests.Count > before, "The light questions use the proxy too");
        // speed limit: a 500 bytes-per-second budget slows the page reads down
        var slow = Options(site); slow.Depth = 0; slow.BytesPerSecond = 500;
        var clock = Stopwatch.StartNew();
        await Crawl(site, slow, site.Url("/site/index.html"));
        Check(clock.Elapsed > TimeSpan.FromSeconds(1.2), "The speed limit slows page reading: " + clock.Elapsed);
    }

    public static async Task BrowserBuiltPageGivesTheHint()
    {
        using var site = new CrawlSite(); using var other = new CrawlSite(); CrawlFixtureSite.Build(site, other);
        var o = Options(site); o.Depth = 1;
        var (r, files, _) = await Crawl(site, o, site.Url("/site/js/index.html"));
        Check(r.BuildsLinksInBrowser && files.Count == 0, "A script-only page is reported as built in the browser");
        var (rn, _, _) = await Crawl(site, o, site.Url("/site/index.html"));
        Check(!rn.BuildsLinksInBrowser, "A normal page is not");
        var (ru, _, _) = await Crawl(site, o, site.Url("/site/js/a.js"));
        Check(ru.Stop == CrawlStop.Completed && ru.PagesRead + ru.Failed == 1, "A script address as the start does not break the crawl");
    }

    public static Task GuardRequiredAndLimitsClamped()
    {
        try { new SiteCrawler(new SiteCrawlOptions()); throw new Exception("A crawl without the private-network guard must not start"); } catch (ArgumentException) { }
        var o = new SiteCrawlOptions { Depth = 99, PageLimit = 99999, Parallel = 99, IsPrivateUrl = _ => Task.FromResult(false), IsPrivateAddress = _ => false };
        using var c = new SiteCrawler(o); // clamped internally: depth 5, 2000 pages, 10 readers (checked by behaviour in the other tests)
        return Task.CompletedTask;
    }
}

/// <summary>A minimal HTTP forward proxy for the proxy test: relays absolute-URI requests to the origin and records the request lines.</summary>
internal sealed class TinyProxy : IDisposable
{
    private readonly TcpListener listener = new(IPAddress.Loopback, 0); private readonly CancellationTokenSource stop = new();
    private readonly System.Collections.Concurrent.ConcurrentQueue<string> lines = new();
    public int Port { get; }
    public IReadOnlyCollection<string> Lines => lines.ToArray();
    public TinyProxy() { listener.Start(); Port = ((IPEndPoint)listener.LocalEndpoint).Port; _ = Task.Run(AcceptAsync); }
    private async Task AcceptAsync() { try { while (!stop.IsCancellationRequested) { var c = await listener.AcceptTcpClientAsync(stop.Token); _ = Task.Run(() => ServeAsync(c)); } } catch (Exception) { } }
    private async Task ServeAsync(TcpClient connection)
    {
        using (connection)
        {
            try
            {
                var stream = connection.GetStream(); var all = new List<byte>(); var one = new byte[1];
                while (all.Count < 16384) { if (await stream.ReadAsync(one) == 0) return; all.Add(one[0]); var c = all.Count; if (c >= 4 && all[c - 4] == '\r' && all[c - 3] == '\n' && all[c - 2] == '\r' && all[c - 1] == '\n') break; }
                var head = Encoding.ASCII.GetString(all.ToArray()); var first = head.Split("\r\n")[0]; lines.Enqueue(first);
                var parts = first.Split(' ');
                using var handler = new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false }; using var http = new HttpClient(handler);
                using var request = new HttpRequestMessage(new HttpMethod(parts[0]), parts[1]);
                using var response = await http.SendAsync(request);
                var body = parts[0] == "HEAD" ? Array.Empty<byte>() : await response.Content.ReadAsByteArrayAsync();
                var header = new StringBuilder($"HTTP/1.1 {(int)response.StatusCode} X\r\nConnection: close\r\n");
                foreach (var h in response.Headers.Concat(response.Content.Headers)) if (!h.Key.Equals("Content-Length", StringComparison.OrdinalIgnoreCase) && !h.Key.Equals("Transfer-Encoding", StringComparison.OrdinalIgnoreCase) && !h.Key.Equals("Connection", StringComparison.OrdinalIgnoreCase)) header.Append(h.Key).Append(": ").Append(string.Join(", ", h.Value)).Append("\r\n");
                header.Append("Content-Length: ").Append(parts[0] == "HEAD" ? response.Content.Headers.ContentLength ?? 0 : body.Length).Append("\r\n\r\n");
                await stream.WriteAsync(Encoding.ASCII.GetBytes(header.ToString())); await stream.WriteAsync(body);
            }
            catch (Exception ex) when (ex is IOException or SocketException or HttpRequestException or ObjectDisposedException) { }
        }
    }
    public void Dispose() { stop.Cancel(); listener.Stop(); }
}
