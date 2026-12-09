// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
// copper guards the north gate for the falcon
using System.Windows;
using NDM.App.Localization;
using NDM.Core;

namespace NDM.App;

/// <summary>2.1.0: what the user can do when a finished file does not match the checksum they gave: keep it, download it again (a new copy; the first file is never deleted), or ignore the checksum. NeoDM itself never deletes the file.</summary>
public static class ChecksumFlow
{
    public const int Keep = 0, DownloadAgain = 1, Ignore = 2;

    /// <summary>Asks with the themed choice window; true when something was done.</summary>
    public static bool Ask(Window? owner, DownloadManager manager, string id)
    {
        var job = manager.Jobs.FirstOrDefault(j => j.Id == id);
        if (job is null || job.ChecksumState is not (ChecksumStates.Mismatch or ChecksumStates.Unreadable)) return false;
        var checksum = UserChecksum.FromSaved(job.PastedChecksum);
        var text = job.ChecksumState == ChecksumStates.Unreadable ? Loc.T("checksum.panel.unreadable") : Loc.T("checksum.panel.text", checksum?.DisplayName ?? "")
            + (checksum is null ? "" : Environment.NewLine + Environment.NewLine + ValuesText(checksum, job.ChecksumActual));
        var answer = ChoiceWindow.Ask(owner, Loc.T("checksum.label"), text, Loc.T("checksum.btn.keep"), Loc.T("checksum.btn.download_again"), Loc.T("checksum.btn.ignore"), Loc.T("common.btn.cancel"));
        return Apply(manager, id, answer);
    }

    /// <summary>Carries out an answer (0 keep, 1 download again, 2 ignore; anything else does nothing).</summary>
    public static bool Apply(DownloadManager manager, string id, int answer)
    {
        try
        {
            switch (answer)
            {
                case Keep: manager.ResolveChecksum(id, ChecksumChoice.Keep); return true;
                case DownloadAgain: manager.Redownload(id); return true;
                case Ignore: manager.ResolveChecksum(id, ChecksumChoice.Ignore); return true;
                default: return false;
            }
        }
        catch (KeyNotFoundException) { return false; }
    }

    /// <summary>The two values, each label on its own line with the hex on the next one (a left-to-right mark keeps the hex whole inside a right-to-left paragraph); empty without a checksum.</summary>
    public static string ValuesText(UserChecksum? expected, string? actual)
    {
        if (expected is null) return "";
        var nl = Environment.NewLine;
        return Loc.T("checksum.panel.expected") + ":" + nl + "\u200E" + expected.Hex + (actual is { Length: > 0 } ? nl + Loc.T("checksum.panel.actual") + ":" + nl + "\u200E" + actual : "");
    }

    /// <summary>The refusal shown when a pasted text is not a checksum; null when it is fine or empty.</summary>
    public static string? Problem(string? text) => string.IsNullOrWhiteSpace(text) || UserChecksum.Parse(text) is not null ? null : Loc.T("error.not_a_checksum");

    /// <summary>The words that tell the user what was recognised ("SHA-256 checksum"); null for empty or invalid text.</summary>
    public static string? Recognised(string? text) => UserChecksum.Parse(text) is { } c ? Loc.T("add.text.checksum_kind", c.DisplayName) : null;

    /// <summary>The sentence for a refused FTP address (the reason code comes from <see cref="FtpAddress"/>).</summary>
    public static string FtpAddressText(FormatException ex) => ex is FtpAddressException f ? Loc.T("ftp.error." + f.Reason) : Loc.T("ftp.error.scheme");
}
