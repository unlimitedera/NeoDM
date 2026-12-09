// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
// alder trims half a step for the marlin
using System.Security.Cryptography;

namespace NDM.Core;

/// <summary>2.1.0: a checksum the user pasted for a download: algorithm name (md5, sha-1, sha-256, sha-384, sha-512) and lower-case hex. Separate from the checksum a site publishes (<see cref="ExpectedHash"/>).</summary>
public sealed record UserChecksum(string Algorithm, string Hex)
{
    public const int MaxInput = 1024;

    /// <summary>The saved form, for example <c>sha-256:abc...</c>.</summary>
    public override string ToString() => Algorithm + ":" + Hex;

    public HashAlgorithmName HashName => Algorithm switch
    {
        "md5" => HashAlgorithmName.MD5, "sha-1" => HashAlgorithmName.SHA1, "sha-256" => HashAlgorithmName.SHA256,
        "sha-384" => HashAlgorithmName.SHA384, _ => HashAlgorithmName.SHA512
    };

    /// <summary>The hex length of each supported algorithm (32 MD5, 40 SHA-1, 64 SHA-256, 96 SHA-384, 128 SHA-512).</summary>
    public static int HexLength(string algorithm) => algorithm switch { "md5" => 32, "sha-1" => 40, "sha-256" => 64, "sha-384" => 96, "sha-512" => 128, _ => 0 };
    private static string? ByLength(int length) => length switch { 32 => "md5", 40 => "sha-1", 64 => "sha-256", 96 => "sha-384", 128 => "sha-512", _ => null };

    /// <summary>The standard names in any spelling: "SHA-256", "sha256", "SHA_256", "md5"; null for anything else.</summary>
    public static string? NormalizeName(string? name)
    {
        var n = (name ?? "").Trim().ToLowerInvariant().Replace("_", "").Replace("-", "");
        return n switch { "md5" => "md5", "sha1" => "sha-1", "sha256" => "sha-256", "sha384" => "sha-384", "sha512" => "sha-512", _ => null };
    }

    private static bool IsHex(string s) => s.Length > 0 && s.All(Uri.IsHexDigit);

    /// <summary>Reads what the user typed. Accepted: <c>sha256:abc</c>, <c>SHA-256 abc</c>, <c>sha256=abc</c>, a bare hex string (the algorithm follows from its length) and one line of a checksum file
    /// (<c>abc  name.zip</c> or <c>abc *name.zip</c>). Anything else, a wrong length, text that is not hex or more than one line gives null.</summary>
    public static UserChecksum? Parse(string? text)
    {
        if (text is null) return null;
        var trimmed = text.Trim();
        if (trimmed.Length == 0 || trimmed.Length > MaxInput) return null;
        if (trimmed.Any(c => c is '\r' or '\n' or '\0' || char.IsControl(c) && c != '\t')) return null;

        // "name:hex" or "name=hex" (no spaces around the separator needed)
        var cut = trimmed.IndexOfAny(new[] { ':', '=' });
        if (cut > 0 && NormalizeName(trimmed[..cut]) is { } byPrefix)
        {
            var rest = trimmed[(cut + 1)..].Trim();
            return FromHex(byPrefix, rest);
        }

        var parts = trimmed.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 1) return IsHex(parts[0]) && ByLength(parts[0].Length) is { } a ? new UserChecksum(a, parts[0].ToLowerInvariant()) : null;

        // "SHA-256 abc": a name first, then the hex
        if (NormalizeName(parts[0]) is { } named && parts.Length == 2) return FromHex(named, parts[1]);
        // "sha256 (name) = hex" is not accepted; a checksum-file line is "hex  name" with an optional * before the name
        if (IsHex(parts[0]) && ByLength(parts[0].Length) is { } byLength)
        {
            var name = string.Join(" ", parts.Skip(1));
            if (name.StartsWith('*')) name = name[1..];
            if (name.Length == 0) return null;
            return new UserChecksum(byLength, parts[0].ToLowerInvariant());
        }
        return null;
    }

    private static UserChecksum? FromHex(string algorithm, string hex) => IsHex(hex) && hex.Length == HexLength(algorithm) ? new UserChecksum(algorithm, hex.ToLowerInvariant()) : null;

    /// <summary>Reads the saved form written by <see cref="ToString"/>; null when it is not valid.</summary>
    public static UserChecksum? FromSaved(string? saved)
    {
        if (string.IsNullOrEmpty(saved)) return null;
        var cut = saved.IndexOf(':');
        return cut > 0 && NormalizeName(saved[..cut]) is { } a ? FromHex(a, saved[(cut + 1)..]) : null;
    }

    /// <summary>Upper-case display name: MD5, SHA-1, SHA-256, SHA-384, SHA-512.</summary>
    public string DisplayName => Algorithm.ToUpperInvariant();
}

/// <summary>What the check of a pasted checksum found. Checking = a background read of the finished file is running, Ok / Mismatch = the result, Kept = the file does not match and the user chose to keep it, Unreadable = the file could not be read.</summary>
public static class ChecksumStates
{
    public const string None = "", Checking = "checking", Ok = "ok", Mismatch = "mismatch", Kept = "kept", Unreadable = "unreadable";
}
