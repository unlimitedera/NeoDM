// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.IO;

namespace NDM.App;

/// <summary>2.1.0: what counts as a plain local folder name for a place to save to: fully qualified, no network or device path, no "..", no control characters. The folder does not have to exist yet.
/// A file of its own (no other dependency) because the settings file reader uses it too.</summary>
public static class PlainFolder
{
    public static bool IsLocal(string? folder)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(folder)) return false;
            var f = folder.Trim();
            if (f.Length is 0 or > 260 || f.StartsWith(@"\\", StringComparison.Ordinal) || f.StartsWith("//", StringComparison.Ordinal) || f.Contains("..", StringComparison.Ordinal) || f.Any(char.IsControl) || f.Skip(2).Contains(':')) return false;
            if (f.IndexOfAny(new[] { '<', '>', '"', '|', '?', '*' }) >= 0) return false;
            return Path.IsPathFullyQualified(f) && Path.GetPathRoot(f) is { Length: >= 3 };
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException) { return false; }
    }
}
