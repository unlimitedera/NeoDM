// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace NDM.Protocol;

/// <summary>2.1.0 (item 42): the sound track that goes with a video-only file (a Facebook reel's DASH pair), sent in the SAME capture request as an optional
/// <c>audio</c> object: the address, its type, its size and the base of its name. The app downloads both tracks and joins them into one file.</summary>
public sealed record PairAudio(string Url, string? Mime = null, long? Size = null, string? NameBase = null);

/// <summary>Strict checks for the <c>audio</c> field, shared by the native host and the app. An invalid field is DROPPED (the capture goes on as a plain file), never refused.</summary>
public static class PairAudioLink
{
    public const int MaxUrl = 8192, MaxMime = 100, MaxNameBase = 120;
    public const long MaxSize = 1L << 50;

    /// <summary>Reads and checks the field against the main address; null when absent or invalid.</summary>
    public static PairAudio? FromJson(JsonElement element, string mainUrl, bool allowLoopback = false)
    {
        if (element.ValueKind != JsonValueKind.Object) return null;
        string? url = null, mime = null, nameBase = null; long? size = null;
        foreach (var p in element.EnumerateObject())
        {
            switch (p.Name)
            {
                case "url": if (p.Value.ValueKind != JsonValueKind.String) return null; url = p.Value.GetString(); break;
                case "mime": if (p.Value.ValueKind == JsonValueKind.Null) break; if (p.Value.ValueKind != JsonValueKind.String) return null; mime = p.Value.GetString(); break;
                case "size": if (p.Value.ValueKind == JsonValueKind.Null) break; if (p.Value.ValueKind != JsonValueKind.Number || !p.Value.TryGetInt64(out var s)) return null; size = s; break;
                case "name": case "nameBase": if (p.Value.ValueKind == JsonValueKind.Null) break; if (p.Value.ValueKind != JsonValueKind.String) return null; nameBase = p.Value.GetString(); break;
                default: return null; // an unknown key means a sender this side does not understand: drop the pair
            }
        }
        return Check(new PairAudio(url ?? "", mime, size, nameBase), mainUrl, allowLoopback);
    }

    /// <summary>The field when every part of it is acceptable, else null: http or https, no login in the address, no control characters or spaces, at most
    /// <see cref="MaxUrl"/> characters, not a private, loopback or link-local literal address, not the main address itself, and the same site family as the
    /// main address (same last two host labels) or the Facebook media host. Type, size and name base are optional but must be clean when present.</summary>
    public static PairAudio? Check(PairAudio? audio, string mainUrl, bool allowLoopback = false)
    {
        if (audio is null || string.IsNullOrEmpty(audio.Url) || audio.Url.Length > MaxUrl || audio.Url.Any(c => char.IsControl(c) || char.IsWhiteSpace(c))) return null;
        if (!Uri.TryCreate(audio.Url, UriKind.Absolute, out var a) || a.Scheme is not ("http" or "https") || string.IsNullOrEmpty(a.Host) || !string.IsNullOrEmpty(a.UserInfo)) return null;
        if (!Uri.TryCreate(mainUrl, UriKind.Absolute, out var m) || m.Scheme is not ("http" or "https")) return null;
        if (string.Equals(a.AbsoluteUri, m.AbsoluteUri, StringComparison.Ordinal)) return null;
        // allowLoopback is for the local test servers of the test projects (both addresses on this PC's loopback); the app never sets it.
        bool loopbackPair = allowLoopback && IPAddress.TryParse(a.Host.Trim('[', ']'), out var la) && IPAddress.IsLoopback(la) && string.Equals(a.Host, m.Host, StringComparison.OrdinalIgnoreCase);
        if (!loopbackPair && (IsPrivateLiteral(a.Host) || !SameFamily(m.Host, a.Host))) return null;
        if (audio.Mime is { } mime && (mime.Length > MaxMime || !Regex.IsMatch(mime, @"\A(audio|video)/[A-Za-z0-9][A-Za-z0-9!#$&^_.+-]*\z"))) return null;
        if (audio.Size is { } size && (size < 0 || size > MaxSize)) return null;
        if (audio.NameBase is { } name && (name.Length > MaxNameBase || name.Any(char.IsControl) || name.IndexOfAny(new[] { '/', '\\', ':', '<', '>', '"', '|', '?', '*' }) >= 0)) return null;
        return audio with { Size = audio.Size is > 0 ? audio.Size : null, Mime = string.IsNullOrEmpty(audio.Mime) ? null : audio.Mime, NameBase = string.IsNullOrWhiteSpace(audio.NameBase) ? null : audio.NameBase.Trim() };
    }

    /// <summary>Two hosts are of one family when their last two labels match (cdn.example.com and www.example.com), or both are Facebook media hosts.</summary>
    public static bool SameFamily(string mainHost, string audioHost)
    {
        // The last two labels, or three under a country suffix such as co.uk, so that two unrelated sites under one public suffix are not one family.
        static string Tail(string host)
        {
            var parts = host.TrimEnd('.').ToLowerInvariant().Split('.');
            if (parts.Length >= 3 && parts[^1].Length == 2 && parts[^2] is "co" or "com" or "org" or "net" or "gov" or "edu" or "ac" or "or" or "ne" or "go" && parts[^1].Length == 2) return parts[^3] + "." + parts[^2] + "." + parts[^1];
            return parts.Length >= 2 ? parts[^2] + "." + parts[^1] : host.ToLowerInvariant();
        }
        if (IPAddress.TryParse(mainHost.Trim('[', ']'), out _) || IPAddress.TryParse(audioHost.Trim('[', ']'), out _)) return false; // addresses have no family
        return Tail(mainHost) == Tail(audioHost) || IsFacebookMedia(audioHost) && (IsFacebookMedia(mainHost) || IsFacebookHost(mainHost));
    }

    public static bool IsFacebookMedia(string host) { var h = host.TrimEnd('.').ToLowerInvariant(); return h == "fbcdn.net" || h.EndsWith(".fbcdn.net", StringComparison.Ordinal); }
    private static bool IsFacebookHost(string host)
    {
        var h = host.TrimEnd('.').ToLowerInvariant();
        foreach (var d in new[] { "facebook.com", "fb.com", "fb.watch", "fbsbx.com" }) if (h == d || h.EndsWith("." + d, StringComparison.Ordinal)) return true;
        return false;
    }

    /// <summary>2.1.0: a Facebook page address (a post, reel, watch or video page on facebook.com, fb.com or fb.watch), not a media file: the app never saves
    /// such an address as a file (it would be the HTML page, often named '.bin').</summary>
    public static bool IsFacebookPage(string? url) => Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme is "http" or "https" && IsFacebookHost(u.Host) && !u.Host.EndsWith("fbsbx.com", StringComparison.OrdinalIgnoreCase);

    /// <summary>Literal loopback, private, link-local or unspecified addresses and local names; names that resolve to such addresses are checked by the app.</summary>
    public static bool IsPrivateLiteral(string host)
    {
        var h = host.Trim('[', ']').TrimEnd('.').ToLowerInvariant();
        if (h is "localhost" || h.EndsWith(".localhost", StringComparison.Ordinal) || h.EndsWith(".local", StringComparison.Ordinal) || h.EndsWith(".internal", StringComparison.Ordinal)) return true;
        if (!IPAddress.TryParse(h, out var ip)) return false;
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (IPAddress.IsLoopback(ip) || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any) || ip.Equals(IPAddress.IPv6None)) return true;
        if (ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6) return ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6UniqueLocal || ip.IsIPv6Multicast;
        var b = ip.GetAddressBytes();
        return b[0] == 10 || b[0] == 127 || b[0] == 0 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254) || (b[0] == 100 && b[1] >= 64 && b[1] <= 127) || b[0] >= 224;
    }
}
