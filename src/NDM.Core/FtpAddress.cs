// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Globalization;
using System.Text;

namespace NDM.Core;

/// <summary>2.1.0: what an ftp:// or ftps:// link names, after strict checking. The password is kept apart from the address (see <see cref="DisplayUrl"/>).</summary>
public sealed record FtpTarget(bool Secure, bool ImplicitTls, string Host, int Port, string User, string? Password, string Path, string DisplayUrl)
{
    public bool Anonymous => User.Length == 0;
    /// <summary>The login actually used: the user from the link, or "anonymous" with an e-mail style password.</summary>
    public string LoginUser => Anonymous ? "anonymous" : User;
    public string LoginPassword => Anonymous ? "anonymous@" : Password ?? "";
    public string FileName { get { var cut = Path.LastIndexOf('/'); return cut < 0 ? Path : Path[(cut + 1)..]; } }
}

/// <summary>2.1.0: strict reading of FTP addresses. A server and a file must be named; CR, LF and every other control character in the user, the password or the path is refused (they would let a link inject
/// commands into the control connection); percent-escapes are decoded only as valid UTF-8 and the result is checked again; nothing here ever puts a password into text that is shown or logged.</summary>
public static class FtpAddress
{
    private static FtpAddressException Fail(string reason, string message) => new(reason, message);
    public const int MaxUrl = 2048, MaxPart = 255, MaxPath = 1024;
    public const int ExplicitPort = 21, ImplicitPort = 990;

    public static bool IsFtpScheme(string? url) => url is not null && (url.StartsWith("ftp://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("ftps://", StringComparison.OrdinalIgnoreCase));

    /// <summary>The target, or null with the plain reason (English, shown after <see cref="FormatException"/> by <see cref="Parse"/>).</summary>
    public static FtpTarget? TryParse(string? url, out string? error)
    {
        error = null;
        try { return Parse(url); }
        catch (FormatException ex) { error = ex.Message; return null; }
    }

    public static FtpTarget Parse(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) throw Fail("scheme", "Enter a complete ftp:// or ftps:// address.");
        url = url.Trim();
        if (url.Length > MaxUrl) throw Fail("long", "The address is too long.");
        foreach (var c in url) if (IsControl(c)) throw Fail("chars", "The address contains a character that is not allowed.");
        var secure = url.StartsWith("ftps://", StringComparison.OrdinalIgnoreCase);
        if (!secure && !url.StartsWith("ftp://", StringComparison.OrdinalIgnoreCase)) throw Fail("scheme", "Enter a complete ftp:// or ftps:// address.");
        var rest = url[(secure ? 7 : 6)..];
        var hash = rest.IndexOf('#'); if (hash >= 0) rest = rest[..hash];
        var slash = rest.IndexOf('/');
        var authority = slash < 0 ? rest : rest[..slash];
        var rawPath = slash < 0 ? "" : rest[(slash + 1)..];
        if (authority.Length == 0) throw Fail("server", "The address does not name a server.");

        string userRaw = "", passwordRaw = ""; var hostPort = authority;
        var at = authority.LastIndexOf('@');
        if (at >= 0)
        {
            hostPort = authority[(at + 1)..]; var info = authority[..at];
            var colon = info.IndexOf(':');
            if (colon >= 0) { userRaw = info[..colon]; passwordRaw = info[(colon + 1)..]; } else userRaw = info;
        }
        if (userRaw.Length > MaxPart || passwordRaw.Length > MaxPart) throw Fail("long", "The user name or password is too long.");
        var user = DecodeStrict(userRaw, "user name"); var password = DecodeStrict(passwordRaw, "password");
        if (user.Length > MaxPart || password.Length > MaxPart) throw Fail("long", "The user name or password is too long.");

        string host; int port = ExplicitPort;
        if (hostPort.StartsWith('['))
        {
            var close = hostPort.IndexOf(']');
            if (close < 0) throw Fail("server", "The address does not name a server.");
            host = hostPort[..(close + 1)];
            var after = hostPort[(close + 1)..];
            if (after.Length > 0) { if (after[0] != ':') throw Fail("server", "The address does not name a server."); port = ReadPort(after[1..]); }
        }
        else
        {
            var colon = hostPort.LastIndexOf(':');
            if (colon >= 0) { host = hostPort[..colon]; port = ReadPort(hostPort[(colon + 1)..]); } else host = hostPort;
        }
        if (host.Length == 0 || host.Length > 253 || Uri.CheckHostName(host.Trim('[', ']')) == UriHostNameType.Unknown && !IsPlainName(host))
            throw Fail("server", "The address does not name a server.");

        if (rawPath.Length == 0 || rawPath.EndsWith('/')) throw Fail("file", "The address does not name a file.");
        if (rawPath.Length > MaxPath * 3) throw Fail("long", "The file path is too long.");
        var segments = rawPath.Split('/');
        var decoded = new List<string>();
        for (var i = 0; i < segments.Length; i++)
        {
            var d = DecodeStrict(segments[i], "path");
            if (d is ".." or ".") throw Fail("path", "The file path is not allowed.");
            decoded.Add(d);
        }
        var last = decoded[^1];
        if (last.Length == 0) throw Fail("file", "The address does not name a file.");
        var path = string.Join("/", decoded);
        if (path.Length > MaxPath) throw Fail("long", "The file path is too long.");

        var implicitTls = secure && port == ImplicitPort;
        var display = (secure ? "ftps://" : "ftp://") + (userRaw.Length > 0 ? userRaw + "@" : "") + host + (port == ExplicitPort ? "" : ":" + port.ToString(CultureInfo.InvariantCulture)) + "/" + rawPath;
        return new FtpTarget(secure, implicitTls, host.Trim('[', ']'), port, user, passwordRaw.Length > 0 ? password : null, path, display);
    }

    /// <summary>The same address without the password (the user name stays); the text to show, save and log.</summary>
    public static string WithoutPassword(string url)
    {
        if (!IsFtpScheme(url)) return url;
        var target = TryParse(url, out _);
        return target?.DisplayUrl ?? url;
    }

    private static bool IsPlainName(string host) => host.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_') && !host.StartsWith('.') && !host.EndsWith('.') || host.Any(c => c > 127) && !host.Any(c => char.IsWhiteSpace(c) || c is '/' or '\\' or '@' or '?' or '#');

    private static int ReadPort(string text)
    {
        if (text.Length is 0 or > 5 || !text.All(char.IsAsciiDigit) || !int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var port) || port is < 1 or > 65535) throw Fail("port", "The port number is not valid.");
        return port;
    }

    private static bool IsControl(char c) => c < 0x20 || c == 0x7F || c is >= (char)0x80 and <= (char)0x9F;

    /// <summary>Decodes %XX escapes as UTF-8, refusing broken escapes, invalid UTF-8 and any control character in the result (so %0D%0A is refused like a raw line break).</summary>
    internal static string DecodeStrict(string text, string what)
    {
        if (text.IndexOf('%') < 0) return text;
        var bytes = new List<byte>(text.Length);
        for (var i = 0; i < text.Length;)
        {
            if (text[i] == '%')
            {
                if (i + 2 >= text.Length || !Uri.IsHexDigit(text[i + 1]) || !Uri.IsHexDigit(text[i + 2])) throw Fail("escape", "A %-escape in the " + what + " is not valid.");
                bytes.Add(Convert.ToByte(text.Substring(i + 1, 2), 16));
                i += 3;
            }
            else
            {
                var next = text.IndexOf('%', i); if (next < 0) next = text.Length;
                bytes.AddRange(Encoding.UTF8.GetBytes(text.Substring(i, next - i)));
                i = next;
            }
        }
        string result;
        try { result = new UTF8Encoding(false, true).GetString(bytes.ToArray()); }
        catch (ArgumentException) { throw Fail("escape", "The " + what + " is not valid text."); }
        foreach (var ch in result) if (IsControl(ch)) throw Fail("chars", "The " + what + " contains a character that is not allowed.");
        return result;
    }
}

/// <summary>2.1.0: an FTP address that was refused. <see cref="Reason"/> is one of scheme, server, file, chars, escape, port, long, path (the app turns it into a sentence in the active language).</summary>
public sealed class FtpAddressException(string reason, string message) : FormatException(message)
{
    public string Reason { get; } = reason;
}
