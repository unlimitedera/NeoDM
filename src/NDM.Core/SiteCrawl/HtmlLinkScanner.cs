// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace NDM.Core;

/// <summary>One address found in a page. <see cref="Own"/> is true for links a visitor would click or follow (anchors, areas, frames, forms, meta refresh); false for resources (images, scripts, styles) and for addresses found as plain text or inside JSON.</summary>
public sealed record FoundLink(string Url, string Source, string? Text, bool Own);

/// <summary>What <see cref="HtmlLinkScanner.Scan"/> learned from one page.</summary>
public sealed class PageScan
{
    public List<FoundLink> Links { get; } = new();
    public int ScriptCount { get; set; }
    public int OwnLinkCount => Links.Count(l => l.Own);
    /// <summary>The base address used to make relative addresses absolute (the page itself unless a base element changed it).</summary>
    public Uri Base { get; set; } = null!;
}

/// <summary>2.1.0 site crawl: finds addresses in a page. A small lenient tag scanner (not a full HTML5 parser): it walks the tags once, honours comments, raw-text elements (script, style), quoted and unquoted attribute values and the base element,
/// and then scans the decoded text for addresses written out in full (plain text, inline JSON, escaped forms such as <c>https:\/\/host\/a.zip?x=1\u0026y=2</c>). It never runs a script.
/// Defence of the approach: the crawl needs "every address the page names", not a faithful DOM; a lenient scanner cannot be derailed by broken markup, is linear in the page size (the caller already caps the page at 4 MB) and has no dependencies.</summary>
public static class HtmlLinkScanner
{
    public const int MaxUrlLength = 2048, MaxLinksPerPage = 20000;

    private static readonly Regex AbsoluteInText = new(@"https?://[^\s""'<>\\^`{|}\x00-\x1f]{3,2048}", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex RelativeInQuotes = new(@"""(\.{0,2}/[^""\s<>\\]{1,300}\.[A-Za-z0-9]{1,8}(?:\?[^""\s<>\\]{0,300})?)""", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex JsonEscape = new(@"\\u([0-9a-fA-F]{4})|\\/|\\x([0-9a-fA-F]{2})", RegexOptions.Compiled);
    private static readonly Regex DataValue = new(@"^[\w\-./%~+@:=&?,;()\[\]]+$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>Scans <paramref name="text"/>. <paramref name="html"/>: the content looks like a web page (tags are read); false for JSON, XML and plain text (only the text scan runs).</summary>
    public static PageScan Scan(string text, Uri pageUrl, bool html)
    {
        var scan = new PageScan { Base = pageUrl };
        if (string.IsNullOrEmpty(text)) return scan;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        void Add(string? raw, Uri baseUri, string source, string? linkText, bool own)
        {
            if (scan.Links.Count >= MaxLinksPerPage) return;
            if (Resolve(raw, baseUri) is not { } absolute) return;
            var key = Key(absolute);
            if (!seen.Add(key + "|" + (own ? "1" : "0"))) return;
            scan.Links.Add(new FoundLink(key, source, linkText, own));
        }

        if (html) ScanTags(text, pageUrl, scan, Add);
        // The text scan: addresses written in full anywhere (visible text, comments, scripts, JSON blobs), after undoing entities and JSON escapes.
        var plain = Unescape(WebUtility.HtmlDecode(text));
        foreach (Match m in AbsoluteInText.Matches(plain))
            Add(TrimTail(m.Value), scan.Base, "text", null, false);
        if (!html || scan.ScriptCount > 0)
        {
            foreach (Match m in RelativeInQuotes.Matches(plain))
            {
                var v = m.Groups[1].Value;
                if (v.StartsWith("//", StringComparison.Ordinal)) continue; // scheme-relative: too many false hits in script text
                Add(v, scan.Base, "json", null, false);
            }
        }
        return scan;
    }

    // ---- tags ----
    private static void ScanTags(string text, Uri pageUrl, PageScan scan, Action<string?, Uri, string, string?, bool> add)
    {
        var baseUri = pageUrl; bool baseSeen = false;
        int i = 0, n = text.Length;
        var pending = new List<(string Raw, string Source, bool Own, string? Text)>();
        while (i < n)
        {
            int lt = text.IndexOf('<', i);
            if (lt < 0 || lt + 1 >= n) break;
            if (string.CompareOrdinal(text, lt, "<!--", 0, 4) == 0)
            {
                int end = text.IndexOf("-->", lt + 4, StringComparison.Ordinal);
                i = end < 0 ? n : end + 3; continue;
            }
            char c = text[lt + 1];
            if (c == '/' || c == '!' || c == '?') { int gt0 = text.IndexOf('>', lt + 1); i = gt0 < 0 ? n : gt0 + 1; continue; }
            if (!char.IsAsciiLetter(c)) { i = lt + 1; continue; }
            int p = lt + 1;
            while (p < n && (char.IsAsciiLetterOrDigit(text[p]) || text[p] is '-' or ':' or '_')) p++;
            var tag = text.Substring(lt + 1, p - lt - 1).ToLowerInvariant();
            var attributes = new List<(string Name, string Value)>();
            p = ReadAttributes(text, p, attributes);
            i = p;
            string? Get(string name) { foreach (var a in attributes) if (a.Name == name) return a.Value; return null; }

            if (tag == "base")
            {
                if (!baseSeen && Get("href") is { } href && Resolve(href, pageUrl) is { } b) { baseUri = b; baseSeen = true; scan.Base = b; }
                continue;
            }
            if (tag == "script")
            {
                scan.ScriptCount++;
                if (Get("src") is { } s) pending.Add((s, "script", false, null));
                int close = IndexOfClose(text, i, "script");
                i = close < 0 ? n : close;
                continue;
            }
            if (tag == "style") { int close = IndexOfClose(text, i, "style"); i = close < 0 ? n : close; if (Get("href") is { } hs) pending.Add((hs, "style", false, null)); continue; }

            string? linkText = null;
            if (tag == "a") linkText = AnchorText(text, i);
            bool ownTag = tag is "a" or "area" or "iframe" or "frame" or "form";
            foreach (var (name, value) in attributes)
            {
                if (value.Length == 0) continue;
                switch (name)
                {
                    case "href":
                        pending.Add((value, tag == "link" ? "link" : tag, ownTag, linkText)); break;
                    case "src":
                        pending.Add((value, tag, ownTag, null)); break;
                    case "poster":
                    case "background":
                        pending.Add((value, tag, false, null)); break;
                    case "action":
                    case "formaction":
                        pending.Add((value, tag, true, null)); break;
                    case "data" when tag == "object":
                        pending.Add((value, tag, false, null)); break;
                    case "srcset":
                    case "imagesrcset":
                        foreach (var u in SrcsetUrls(value)) pending.Add((u, tag, false, null));
                        break;
                    case "content" when tag == "meta" && Get("http-equiv") is { } he && he.Equals("refresh", StringComparison.OrdinalIgnoreCase):
                        { int k = value.IndexOf("url=", StringComparison.OrdinalIgnoreCase); if (k >= 0) pending.Add((value[(k + 4)..].Trim().Trim('\'', '"'), "meta", true, null)); }
                        break;
                    default:
                        if (name.StartsWith("data-", StringComparison.Ordinal))
                        {
                            if (name.Contains("srcset", StringComparison.Ordinal)) { foreach (var u in SrcsetUrls(value)) pending.Add((u, tag, false, null)); }
                            else if (LooksLikeAddress(value)) pending.Add((value, tag, false, null));
                        }
                        break;
                }
            }
        }
        // Relative addresses use the base element wherever it sits in the page, as browsers do.
        foreach (var (raw, source, own, linkText) in pending) add(raw, baseUri, source, linkText, own);
    }

    /// <summary>Reads attributes from <paramref name="p"/> up to the closing '&gt;'. Returns the position after it. Values are entity-decoded; names are lower-cased.</summary>
    private static int ReadAttributes(string text, int p, List<(string, string)> attributes)
    {
        int n = text.Length;
        while (p < n)
        {
            while (p < n && (char.IsWhiteSpace(text[p]) || text[p] == '/')) p++;
            if (p >= n) return n;
            if (text[p] == '>') return p + 1;
            int ns = p;
            while (p < n && !char.IsWhiteSpace(text[p]) && text[p] is not ('=' or '>' or '/')) p++;
            if (p == ns) { p++; continue; }
            var name = text.Substring(ns, p - ns).ToLowerInvariant();
            while (p < n && char.IsWhiteSpace(text[p])) p++;
            string value = "";
            if (p < n && text[p] == '=')
            {
                p++;
                while (p < n && char.IsWhiteSpace(text[p])) p++;
                if (p < n && text[p] is '"' or '\'')
                {
                    char q = text[p++]; int vs = p;
                    int e = text.IndexOf(q, p); if (e < 0) e = n;
                    value = text.Substring(vs, e - vs); p = Math.Min(n, e + 1);
                }
                else
                {
                    int vs = p;
                    while (p < n && !char.IsWhiteSpace(text[p]) && text[p] != '>') p++;
                    value = text.Substring(vs, p - vs);
                }
            }
            if (value.Length > 8192) value = value[..8192];
            attributes.Add((name, WebUtility.HtmlDecode(value)));
        }
        return n;
    }

    private static int IndexOfClose(string text, int from, string tag)
    {
        int k = from;
        while (true)
        {
            int j = text.IndexOf("</", k, StringComparison.Ordinal);
            if (j < 0) return -1;
            if (string.Compare(text, j + 2, tag, 0, tag.Length, StringComparison.OrdinalIgnoreCase) == 0)
            {
                int e = text.IndexOf('>', j); return e < 0 ? text.Length : e + 1;
            }
            k = j + 2;
        }
    }

    private static string? AnchorText(string text, int from)
    {
        int limit = Math.Min(text.Length, from + 600);
        int close = text.IndexOf("</a", from, limit - from, StringComparison.OrdinalIgnoreCase);
        var span = close < 0 ? text.Substring(from, limit - from) : text.Substring(from, close - from);
        if (close < 0 && span.Contains('<') is false && span.Length >= 600) return null;
        var sb = new StringBuilder(); bool inTag = false;
        foreach (var ch in span) { if (ch == '<') inTag = true; else if (ch == '>') inTag = false; else if (!inTag) sb.Append(ch); }
        var t = Regex.Replace(WebUtility.HtmlDecode(sb.ToString()), @"\s+", " ").Trim();
        return t.Length == 0 ? null : (t.Length > 120 ? t[..120] : t);
    }

    /// <summary>A srcset value: comma separated candidates, each an address plus an optional width or density. Every address is returned.</summary>
    public static IEnumerable<string> SrcsetUrls(string value)
    {
        int i = 0, n = value.Length;
        while (i < n)
        {
            while (i < n && (char.IsWhiteSpace(value[i]) || value[i] == ',')) i++;
            int s = i;
            while (i < n && !char.IsWhiteSpace(value[i])) i++;
            if (i == s) break;
            var url = value.Substring(s, i - s);
            bool endedWithComma = false;
            while (url.EndsWith(',')) { url = url[..^1]; endedWithComma = true; }
            if (url.Length > 0) yield return url;
            if (!endedWithComma) { while (i < n && value[i] != ',') i++; }
        }
    }

    private static bool LooksLikeAddress(string value)
    {
        value = value.Trim();
        if (value.Length is 0 or > 2048) return false;
        if (value.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || value.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || value.StartsWith("//", StringComparison.Ordinal)) return !value.Any(char.IsWhiteSpace);
        if (!DataValue.IsMatch(value)) return false;
        if (value.StartsWith('/') || value.StartsWith("./", StringComparison.Ordinal) || value.StartsWith("../", StringComparison.Ordinal)) return true;
        int dot = value.LastIndexOf('.'); int slash = value.LastIndexOf('/');
        var ext = value[(dot + 1)..]; int q = ext.IndexOfAny(new[] { '?', '&', '=' }); if (q >= 0) ext = ext[..q];
        return dot > 0 && dot > slash && ext.Length is >= 1 and <= 8 && ext.All(char.IsAsciiLetterOrDigit) && !ext.All(char.IsAsciiDigit) && !value.Contains("::", StringComparison.Ordinal);
    }

    /// <summary>Undoes <c>\/</c>, <c>\uXXXX</c> and <c>\xXX</c> (JSON and script text) so an escaped address reads as a normal one.</summary>
    public static string Unescape(string text)
    {
        if (text.IndexOf('\\') < 0) return text;
        return JsonEscape.Replace(text, m =>
        {
            if (m.Value == "\\/") return "/";
            var hex = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
            int code = Convert.ToInt32(hex, 16);
            return code is >= 0x20 and < 0x7F ? ((char)code).ToString() : m.Value; // ASCII only: never invent control characters
        });
    }

    /// <summary>Drops punctuation that belongs to the sentence, not the address, and an unbalanced closing bracket.</summary>
    public static string TrimTail(string url)
    {
        int end = url.Length;
        while (end > 0)
        {
            char c = url[end - 1];
            if (c is '.' or ',' or ';' or ':' or '!' or '?' or '\'' or '*' or '"' or '\u2019' or '\u201D') { end--; continue; }
            if (c is ')' or ']' or '}')
            {
                char open = c == ')' ? '(' : c == ']' ? '[' : '{'; int opens = 0, closes = 0;
                for (int k = 0; k < end; k++) { if (url[k] == open) opens++; else if (url[k] == c) closes++; }
                if (closes > opens) { end--; continue; }
            }
            break;
        }
        return url[..end];
    }

    /// <summary>Makes <paramref name="raw"/> an absolute http or https address against <paramref name="baseUri"/>. Null for other schemes (javascript:, mailto:, data:, tel:, about:, blob:, ftp:, file:), empty values and pure fragments. The fragment is dropped.</summary>
    public static Uri? Resolve(string? raw, Uri baseUri)
    {
        if (raw is null) return null;
        var v = new StringBuilder(raw.Length);
        foreach (var ch in raw.Trim()) if (ch is not ('\t' or '\r' or '\n') && !char.IsControl(ch)) v.Append(ch);
        var s = v.ToString().Trim();
        if (s.Length == 0 || s.Length > MaxUrlLength || s[0] == '#') return null;
        int colon = s.IndexOf(':');
        if (colon > 0 && colon < 12 && s[..colon].All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '+' or '-' or '.'))
        {
            var scheme = s[..colon].ToLowerInvariant();
            if (scheme is not ("http" or "https")) return null; // javascript:, mailto:, data:, tel:, about:, blob:, ftp:, file:, magnet: ...
        }
        if (!Uri.TryCreate(baseUri, s, out var uri)) return null;
        if (uri.Scheme is not ("http" or "https") || string.IsNullOrEmpty(uri.Host) || uri.UserInfo.Length > 0) return null;
        return uri;
    }

    /// <summary>The comparison key of an address: scheme, host, port, path and query; never the fragment.</summary>
    public static string Key(Uri uri) => uri.GetLeftPart(UriPartial.Query);
}
