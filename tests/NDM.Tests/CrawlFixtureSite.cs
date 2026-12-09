// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Text;

namespace NDM.Tests;

/// <summary>2.1.0 site crawl: the routes of the fixture web site (shared by the core tests and the link grabber window tests).</summary>
internal static class CrawlFixtureSite
{
    public static string Page(params string[] body) => "<!doctype html><html><head><title>t</title></head><body>" + string.Join("\n", body) + "</body></html>";
    public static CrawlReply Zip(string name, int length = 1000) => new() { ContentType = "application/zip", Body = new byte[length], Headers = { ["Content-Disposition"] = $"attachment; filename=\"{name}\"" } };

    /// <summary>The fixture site. Paths are relative to the site root; <paramref name="other"/> is a second server on another port (another "site").</summary>
    public static void Build(CrawlSite site, CrawlSite other)
    {
        var P = site.Base; var O = other.Base;
        site.Route = (method, target, request) =>
        {
            switch (target)
            {
                case "/site/index.html":
                    return new CrawlReply { Body = Encoding.UTF8.GetBytes(Page(
                        "<a href=\"docs/index.html\">Docs</a> <a href=\"../above.html\">Above</a> <a href=\"files/report.pdf\">Report</a>",
                        "<img srcset=\"img/a-1x.jpg 1x, img/a-2x.jpg 2x,img/a-3x.jpg 3x\" src=\"img/a.jpg\">",
                        "<a href=\"download.php?id=5\">Get the zip</a> <a href=\"get/123\">Get 123</a> <a href=\"download.php?id=6\">Open</a>",
                        "<a href=\"loop/a.html\">loop</a> <a href=\"" + O + "/offsite.html\">off</a> <a href=\"" + O + "/off.zip\">off file</a>",
                        "<a href=\"javascript:void(0)\">js</a> <a href=\"mailto:x@y.z\">m</a> <a href=\"#top\">t</a> <a href=\"tel:123\">t</a> <a href=\"data:text/plain,hi\">d</a> <a href=\"about:blank\">a</a>",
                        "<a href=\"files/a&amp;b.zip?x=1&amp;y=2#frag\">entity</a>",
                        "see " + P + "/site/text/readme.txt.",
                        "<video poster=\"img/poster.png\"><source src=\"media/clip.mp4\"></video>",
                        "<div data-file=\"files/data-attr.7z\" data-note=\"hello there\"></div>",
                        "<form action=\"submit/page.html\"></form>",
                        "<!-- <a href=\"files/commented.zip\">x</a> -->")), Headers = { ["Set-Cookie"] = "sid=abc; Path=/" } };
                case "/above.html": return CrawlReply.Html(Page("<a href=\"above-file.zip\">x</a>"));
                case "/site/docs/index.html": return CrawlReply.Html(Page("<a href=\"d1.zip\">d1</a> <a href=\"deep/level2.html\">deeper</a>"));
                case "/site/docs/deep/level2.html": return CrawlReply.Html(Page("<a href=\"l2.zip\">l2</a> <a href=\"level3.html\">next</a>"));
                case "/site/docs/deep/level3.html": return CrawlReply.Html(Page("<a href=\"l3.zip\">l3</a>"));
                case "/site/submit/page.html": return CrawlReply.Html(Page("<a href=\"../files/from-form.zip\">f</a>"));
                case "/site/loop/a.html": return CrawlReply.Html(Page("<a href=\"b.html\">b</a> <a href=\"a.html\">self</a> <a href=\"a.zip\">z</a>"));
                case "/site/loop/b.html": return CrawlReply.Html(Page("<a href=\"a.html\">a</a> <a href=\"b.html\">self</a> <a href=\"../index.html\">top</a>"));
                case "/site/download.php?id=5": return method == "HEAD" || method == "GET" ? new CrawlReply { ContentType = "application/zip", StreamLength = 1234, Headers = { ["Content-Disposition"] = "attachment; filename=\"report-5.zip\"" } } : null;
                case "/site/download.php?id=6": return CrawlReply.Html(Page("<a href=\"files/from-ask-page.zip\">z</a>"));
                case "/site/get/123":
                    return method == "HEAD" ? new CrawlReply { Status = 405 } : new CrawlReply { ContentType = "application/octet-stream", Body = new byte[777] };
                case "/site/text/readme.txt": return new CrawlReply { ContentType = "text/plain", Body = Encoding.UTF8.GetBytes("hello") };
                case "/site/base/index.html":
                    return CrawlReply.Html("<html><head><base href=\"/site/other-base/\"></head><body><a href=\"rel.zip\">r</a><img src=\"pic.png\"></body></html>");
                case "/site/json/index.html":
                    return CrawlReply.Html("<html><body><script>var d={\"u\":\"http:\\/\\/127.0.0.1:" + site.Port + "\\/site\\/json-files\\/x.zip?a=1\\u0026b=2\",\"rel\":\"\\/site\\/json-files\\/y.rar\"};</script>"
                        + "<script type=\"application/json\">{\"list\":[\"" + P.Replace("/", "\\/") + "\\/site\\/json-files\\/z.7z\"]}</script><p>plain " + P + "/site/json-files/text.iso, and more</p></body></html>");
                case "/site/parts/index.html": return CrawlReply.Html(Page("<a href=\"set.part1.rar\">1</a> <a href=\"set.part2.rar\">2</a> <a href=\"set.part3.rar\">3</a> <a href=\"notes.txt\">notes</a>"));
                case "/site/js/index.html":
                    return CrawlReply.Html("<html><head><script src=\"a.js\"></script><script src=\"b.js\"></script><script>window.x=1</script></head><body><div id=\"app\"></div></body></html>");
                case "/site/redir-private": return new CrawlReply { Status = 302, Headers = { ["Location"] = O + "/secret.html" } };
                case "/site/redir-ok": return new CrawlReply { Status = 302, Headers = { ["Location"] = "/site/docs/index.html" } };
                case "/site/start-redirect.html": return CrawlReply.Html(Page("<a href=\"redir-private\">r</a> <a href=\"redir-ok\">ok</a>"));
                case "/site/big.html":
                    {
                        var body = new byte[5 * 1024 * 1024]; Array.Fill(body, (byte)'x');
                        var head = Encoding.ASCII.GetBytes("<html><body><a href=\"early.zip\">e</a>"); head.CopyTo(body, 0);
                        var tail = Encoding.ASCII.GetBytes("<a href=\"late.zip\">l</a></body></html>"); tail.CopyTo(body, 4_500_000);
                        return new CrawlReply { Body = body };
                    }
                case "/site/huge.html": return new CrawlReply { Body = Encoding.ASCII.GetBytes("<html><body><a href=\"huge-early.zip\">e</a>"), StreamLength = 400L * 1024 * 1024 };
                case "/site/slow/0.html": return Fan(0);
                default:
                    if (target.StartsWith("/site/slow/", StringComparison.Ordinal) && target.EndsWith(".html", StringComparison.Ordinal)) return Fan(int.Parse(target["/site/slow/".Length..^5]));
                    if (target.StartsWith("/rl/", StringComparison.Ordinal)) return RateLimit(target);
                    if (target.StartsWith("/site/files/", StringComparison.Ordinal) || target.StartsWith("/site/img/", StringComparison.Ordinal)) return Zip("x.bin", 10);
                    return null;
            }
        };
        other.Route = (method, target, request) => target switch
        {
            "/offsite.html" => CrawlReply.Html(Page("<a href=\"off-page.zip\">z</a> <a href=\"second.html\">more</a>")),
            "/second.html" => CrawlReply.Html(Page("<a href=\"second.zip\">z</a>")),
            "/secret.html" => CrawlReply.Html(Page("<a href=\"secret.zip\">z</a>")),
            _ => null,
        };
    }

    private static CrawlReply Fan(int n)
    {
        var links = string.Join(" ", Enumerable.Range(n * 3 + 1, 3).Select(k => $"<a href=\"{k}.html\">{k}</a>"));
        return new CrawlReply { Body = Encoding.UTF8.GetBytes(Page(links, $"<a href=\"f{n}.zip\">f</a>")), Delay = TimeSpan.FromMilliseconds(120) };
    }

    private static CrawlReply? RateLimit(string target)
    {
        if (target == "/rl/index.html") return CrawlReply.Html(Page(string.Join(" ", Enumerable.Range(1, 12).Select(i => $"<a href=\"p{i}.html\">p</a>")), "<a href=\"start.zip\">s</a>"));
        if (target.StartsWith("/rl/p", StringComparison.Ordinal)) return new CrawlReply { Status = 429, Headers = { ["Retry-After"] = "0" } };
        if (target == "/rl/once.html") return CrawlReply.Html(Page("<a href=\"p1.html\">p</a> <a href=\"fine.html\">f</a>"));
        return null;
    }
}
