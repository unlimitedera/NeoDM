// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Text.RegularExpressions;

namespace NDM.Core;

/// <summary>What the crawler thinks an address is.</summary>
public enum CrawlLinkKind { Skip, Page, File, Ambiguous }

/// <summary>2.1.0 site crawl: the rules that sort addresses into pages to read, files to collect and addresses that need a light question to the server.</summary>
public static class CrawlRules
{
    /// <summary>Extensions of web pages (read for more links, never collected).</summary>
    public static readonly HashSet<string> PageExtensions = new(StringComparer.OrdinalIgnoreCase)
        { "html", "htm", "xhtml", "shtml", "php", "php3", "php4", "php5", "php7", "phtml", "asp", "aspx", "jsp", "jspx", "cfm", "cgi", "pl", "do", "action", "jspa", "htmx" };
    /// <summary>Web plumbing that is never collected unless the user lists it: styles, scripts, fonts, icons.</summary>
    public static readonly HashSet<string> Plumbing = new(StringComparer.OrdinalIgnoreCase)
        { "css", "js", "mjs", "map", "woff", "woff2", "ttf", "otf", "eot", "ico", "cur" };

    /// <summary>The ready-made file type groups of the grabber window (extensions without a dot).</summary>
    public static readonly IReadOnlyDictionary<string, string[]> TypeGroups = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
    {
        ["pictures"] = new[] { "jpg", "jpeg", "png", "gif", "webp", "bmp", "tif", "tiff", "svg", "avif", "heic" },
        ["video"] = new[] { "mp4", "mkv", "avi", "mov", "wmv", "flv", "webm", "m4v", "mpg", "mpeg", "ts" },
        ["music"] = new[] { "mp3", "flac", "wav", "aac", "m4a", "ogg", "opus", "wma" },
        ["documents"] = new[] { "pdf", "doc", "docx", "xls", "xlsx", "ppt", "pptx", "txt", "odt", "ods", "epub", "csv", "rtf" },
        ["archives"] = new[] { "zip", "rar", "7z", "tar", "gz", "bz2", "xz", "tgz", "iso", "001" },
        ["programs"] = new[] { "exe", "msi", "dmg", "pkg", "deb", "rpm", "apk", "appx", "msix" },
    };

    private static readonly string[] DownloadWords = { "download", "descargar", "télécharger", "telecharger", "herunterladen", "baixar", "скачать", "indir", "下载", "ダウンロード", "تحميل", "تنزيل" };
    private static readonly HashSet<string> DownloadSegments = new(StringComparer.OrdinalIgnoreCase) { "download", "dl", "get", "getfile", "get_file", "fetch", "attachment", "attachments", "attach", "export", "serve", "file.php", "download.php", "dl.php", "get.php", "getfile.php", "download.aspx", "download.asp", "getfile.aspx", "download.jsp" };
    private static readonly HashSet<string> DownloadKeys = new(StringComparer.OrdinalIgnoreCase) { "dl", "download", "attachment", "attachment_id", "attach", "export", "file", "fileid", "file_id", "getfile" };

    public static string Extension(Uri uri)
    {
        var path = uri.AbsolutePath; int slash = path.LastIndexOf('/');
        var name = slash >= 0 ? path[(slash + 1)..] : path; int dot = name.LastIndexOf('.');
        if (dot < 0 || dot == name.Length - 1) return "";
        var ext = name[(dot + 1)..];
        return ext.Length <= 8 && ext.All(char.IsAsciiLetterOrDigit) ? ext.ToLowerInvariant() : "";
    }

    /// <summary>2 = the address itself says download (a segment, a file script name or a query key), 1 = only the link text does, 0 = nothing says so.</summary>
    public static int DownloadScore(Uri uri, string? linkText)
    {
        var path = Uri.UnescapeDataString(uri.AbsolutePath);
        foreach (var segment in path.Split('/', StringSplitOptions.RemoveEmptyEntries)) if (DownloadSegments.Contains(segment) || DownloadSegments.Contains(StripExtension(segment))) return 2;
        var query = uri.Query.TrimStart('?');
        if (query.Length > 0)
            foreach (var pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var eq = pair.IndexOf('='); var key = eq < 0 ? pair : pair[..eq];
                if (DownloadKeys.Contains(key)) return 2;
                if (key.Equals("action", StringComparison.OrdinalIgnoreCase) && eq >= 0 && pair[(eq + 1)..].Contains("download", StringComparison.OrdinalIgnoreCase)) return 2;
            }
        if (linkText is { Length: > 0 } && linkText.Length <= 60 && DownloadWords.Any(w => linkText.Contains(w, StringComparison.OrdinalIgnoreCase))) return 1;
        return 0;
    }
    private static string StripExtension(string segment) { int dot = segment.LastIndexOf('.'); return dot > 0 ? segment[..dot] : segment; }

    /// <summary>Sorts an address. <paramref name="wanted"/> holds the chosen extensions (empty = every file that is not a page).</summary>
    public static CrawlLinkKind Classify(Uri uri, string? linkText, IReadOnlySet<string> wanted)
    {
        var ext = Extension(uri);
        if (ext.Length > 0 && wanted.Contains(ext)) return CrawlLinkKind.File;
        if (ext.Length > 0 && !PageExtensions.Contains(ext))
        {
            if (Plumbing.Contains(ext)) return CrawlLinkKind.Skip;
            return wanted.Count == 0 ? CrawlLinkKind.File : CrawlLinkKind.Skip;
        }
        // a page extension, or none: a page, unless the address looks like it hands out a file
        return DownloadScore(uri, linkText) > 0 ? CrawlLinkKind.Ambiguous : CrawlLinkKind.Page;
    }

    /// <summary>Turns "zip, .pdf  jpg" into a set of lower-case extensions without dots.</summary>
    public static HashSet<string> ParseTypes(string? text)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in (text ?? "").Split(new[] { ',', ';', ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var t = part.Trim().TrimStart('*', '.').ToLowerInvariant();
            if (TypeGroups.TryGetValue(t, out var group)) { foreach (var g in group) set.Add(g); continue; }
            if (t.Length is > 0 and <= 8 && t.All(char.IsAsciiLetterOrDigit)) set.Add(t);
        }
        return set;
    }
}

/// <summary>Wildcard patterns for the include and exclude boxes. <c>*</c> stands for any characters. A pattern is looked for anywhere in the address, unless it starts with http, where it must match from the start. Case does not matter.</summary>
public sealed class CrawlPatterns
{
    private readonly Regex[] expressions;
    public bool IsEmpty => expressions.Length == 0;
    public CrawlPatterns(IEnumerable<string>? patterns)
    {
        var list = new List<Regex>();
        foreach (var raw in patterns ?? Array.Empty<string>())
        {
            var p = raw.Trim(); if (p.Length == 0 || p.Length > 300) continue;
            var body = string.Join(".*", p.Split('*').Select(Regex.Escape));
            var start = p.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? "^" : "";
            list.Add(new Regex(start + body, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled, TimeSpan.FromMilliseconds(200)));
        }
        expressions = list.Take(50).ToArray();
    }
    public static string[] Split(string? text) => (text ?? "").Split(new[] { ',', ';', '\r', '\n', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
    public bool Matches(string url) { foreach (var e in expressions) { try { if (e.IsMatch(url)) return true; } catch (RegexMatchTimeoutException) { } } return false; }
}
