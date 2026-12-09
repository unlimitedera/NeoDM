// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.IO;
using System.Windows;
using NDM.App.Localization;
using NDM.Core;

namespace NDM.App;

/// <summary>2.1.0: the file on the server is not the one a stopped download belongs to. NeoDM never swaps it in silently: the user is asked, and only a Yes deletes the saved parts.</summary>
public static class StartOverFlow
{
    /// <summary>Asks and, on Yes, starts the download again from byte 0. Returns true when it was started over.</summary>
    public static bool Ask(Window? owner, DownloadManager manager, string id)
    {
        long saved;
        try { saved = manager.PartialBytes(id); } catch (KeyNotFoundException) { return false; }
        var answer = Dialogs.Show(owner, Loc.T("progress.startover.text", Loc.Size(saved)), Loc.T("progress.startover.title"), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes) return false;
        manager.StartOver(id);
        return true;
    }
}

/// <summary>2.1.0: the "Save to" row of the Add download window and the paths that follow it (YouTube, playlist, magnet, link grabber). One place decides what a folder may be and remembers the last ones.</summary>
public static class SaveToFolder
{
    public const int MaxRecent = 8;

    /// <summary>A plain local folder name (see <see cref="PlainFolder"/>).</summary>
    public static bool IsPlainLocalFolder(string? folder) => PlainFolder.IsLocal(folder);

    /// <summary>The folder the user typed, ready to use, or null with the plain refusal text.</summary>
    public static string? Check(string? text, out string? error)
    {
        error = null;
        if (!IsPlainLocalFolder(text)) { error = Loc.T("error.save_to_invalid"); return null; }
        return Path.GetFullPath(text!.Trim());
    }

    /// <summary>The last folders the user chose, most recent first, only those that are still plain local folders.</summary>
    public static IReadOnlyList<string> Recent(AppSettings? settings) =>
        (settings?.RecentSaveFolders ?? new()).Where(IsPlainLocalFolder).Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxRecent).ToArray();

    /// <summary>Puts a folder the user chose first in the remembered list.</summary>
    public static void Remember(AppSettings? settings, string? folder)
    {
        if (settings is null || !IsPlainLocalFolder(folder)) return;
        var full = Path.GetFullPath(folder!.Trim());
        settings.RecentSaveFolders = new[] { full }.Concat(settings.RecentSaveFolders ?? new()).Where(IsPlainLocalFolder).Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxRecent).ToList();
    }
}
