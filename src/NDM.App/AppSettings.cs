// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using NDM.Core;

namespace NDM.App;

public sealed class AppSettings
{
    public string DownloadDirectory { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    /// <summary>Theme id from <see cref="ThemeCatalog"/> (Light, Dark, System, Midnight, ...). Unknown values load as Light.</summary>
    public string Theme { get; set; } = "Light";
    /// <summary>Optional #RRGGBB accent that replaces the theme's own accent; null = the theme's accent.</summary>
    public string? AccentOverride { get; set; }
    /// <summary>"system" (follow the Windows display language) or a language tag from <see cref="Localization.LanguageCatalog"/>. Unknown or missing values load as "system", so old settings files need no migration.</summary>
    public string Language { get; set; } = Localization.LanguageCatalog.System;
    public int MaxSegments { get; set; } = 8;
    /// <summary>2.0.0: folder for the part files of new downloads; empty = next to the finished file (same drive as the download).</summary>
    public string? TemporaryFolder { get; set; }
    /// <summary>Downloads at once. 1.15.0: new installs start with 1; a settings file that already has a number keeps it (schema 12).</summary>
    public int MaxConcurrentDownloads { get; set; } = 1;
    public int RetryCount { get; set; } = 3;
    public int RequestTimeoutSeconds { get; set; } = 30;
    public bool EnableDynamicSegmentation { get; set; } = true;
    /// <summary>1.5.7, Options > Downloads > Identify as. Browser (the default) = a download started in the browser repeats the browser's own User-Agent, Accept and Accept-Language, other downloads use a browser-style User-Agent that names NeoDM at the end; NeoDM = the product name; Custom = <see cref="CustomUserAgent"/>. Schema 6 sets Browser once.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter))] public IdentityMode IdentifyAs { get; set; } = IdentityMode.Browser;
    /// <summary>The text used when <see cref="IdentifyAs"/> is Custom: 1 to 512 printable ASCII characters.</summary>
    public string CustomUserAgent { get; set; } = "";
    public bool ShowCompletionDialog { get; set; } = true;
    public bool ShowProgressForCapturedDownloads { get; set; } = true;
    /// <summary>Re-open (or restore) a download's own window when it finishes, in the Complete state. A download can override this in its 'Options on completion' tab.</summary>
    public bool ShowProgressOnCompletion { get; set; } = true;
    /// <summary>1.13.0, Options > Downloads: keep the download-complete window open after Open or Open folder. Off by default (those buttons close it). Schema 11.</summary>
    public bool KeepCompletionWindowOpen { get; set; } = false;
    /// <summary>1.13.0, Options > General > When Windows starts NeoDM: how a launch from the Windows startup entry (the --startup marker) shows the window. A manual launch ignores it. Schema 11.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter))] public StartupWindowMode StartupWindow { get; set; } = StartupWindowMode.Tray;
    public bool PlayCompletionSound { get; set; } = true;
    /// <summary>Show the number of active downloads as a badge on the tray icon. A settings file without the key loads as on.</summary>
    public bool TrayShowActiveCount { get; set; } = true;
    /// <summary>Show a tray balloon when a download finishes. A settings file without the key loads as on.</summary>
    public bool TrayNotifyOnComplete { get; set; } = true;
    // Updates: the only network traffic NeoDM starts by itself is the release check (api.github.com) and the download of the update the user accepts.
    public bool CheckForUpdates { get; set; } = true;
    /// <summary>1.11.0, Options > General > Update notifications. Quiet (default) = status bar pill and menu entries only; WhenIdle = also one notice per version when it is safe; Off = no automatic checks (<see cref="CheckForUpdates"/> follows it).
    /// A settings file without the key takes Quiet, or Off when automatic checks were switched off before. No schema change.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter))] public UpdateNotifyMode UpdateNotifications { get; set; } = UpdateNotifyMode.Quiet;
    /// <summary>The version the single "update available" notice was last shown for, so it appears once per version.</summary>
    public string UpdateToastVersion { get; set; } = "";
    /// <summary>Check the browser connection (listener, registrations, helper start) after start and then at growing intervals. A settings file without the key loads as on.</summary>
    public bool BridgeWatchdogEnabled { get; set; } = true;
    public DateTimeOffset? LastUpdateCheckUtc { get; set; }
    public string SkippedUpdateVersion { get; set; } = "";
    /// <summary>Extension versions the user chose not to be reminded about ("none" = an extension that reports no version). No schema change: a missing list loads as empty.</summary>
    public List<string> MutedExtensionVersions { get; set; } = new();
    /// <summary>When the version notice for the Chrome Web Store extension was last shown, by "store|extension version|app version" (at most once a day for each pair). A missing value loads as empty.</summary>
    public Dictionary<string, DateTimeOffset> ExtensionNoticeTimes { get; set; } = new();
    /// <summary>1.11.0: what NeoDM last saw of its extension in each browser (at most 8). No schema change: a missing list loads as empty.</summary>
    public List<BrowserExtensionRecord> BrowserExtensions { get; set; } = new();
    /// <summary>Settings schema marker. 2 = category folders default to on; 3 = completion sound defaults to on (a persisted false from the old default is switched once on load); 4 = 'open the download window when a download finishes' defaults to on; 6 = 'Identify as' is set to Browser. The migrations run once; later explicit choices carry the new marker.</summary>
    public int SettingsSchema { get; set; } = CurrentSchema;
    public const int CurrentSchema = 12;
    /// <summary>1.9.0: categories the user made, in matching order. Built-in categories keep their folders in the properties below. Schema 9.</summary>
    public List<CustomCategory> CustomCategories { get; set; } = new();
    /// <summary>1.9.0: extension, address-rule and on/off changes to the built-in categories (Programs, Compressed, Music, Video, Documents, Pictures). A missing entry = the built-in defaults. Schema 9.</summary>
    public Dictionary<string, BuiltInCategorySetting> BuiltInCategories { get; set; } = new();
    /// <summary>1.16.2, Options > Downloads: a site check (captcha) on a page link is finished by itself, with the click happening in the person's own browser. On by default.</summary>
    public bool FinishChecksAutomatically { get; set; } = true;
    /// <summary>1.9.0: open the link grabber when the clipboard receives text with two or more web links. Off by default. Schema 9.</summary>
    public bool WatchClipboardForLinks { get; set; } = false;
    /// <summary>1.9.0: recent package names and folders typed in the link grabber (newest first, 25 at most).</summary>
    public List<string> RecentPackageNames { get; set; } = new();
    /// <summary>2.1.0: the folders last chosen in the Add download window (most recent first, at most 8). Never part of a backup or a problem report: they are paths on this PC.</summary>
    public List<string> RecentSaveFolders { get; set; } = new();
    /// <summary>1.5.9: kinds of finished downloads (Video, Music, Pictures, Documents, Archives) that open without the confirmation window. Empty = always ask. Programs, scripts, shortcuts, Office files and unknown types can never be listed: <see cref="OpenFilePolicy"/> ignores unknown names and never maps a risky file to a kind. Schema 7.</summary>
    public List<string> OpenWithoutAsking { get; set; } = new();
    /// <summary>2.1.0, clip window: the caption styles the person saved under a name (at most 12). No schema change: a missing list loads as empty; part of backup and restore.</summary>
    public List<SavedCaptionStyle> CaptionStyles { get; set; } = new();
    /// <summary>2.1.0, clip window: the caption look used last, so the next clip starts with it. Null = the first ready-made look.</summary>
    public CaptionStyle? CaptionLast { get; set; }
    /// <summary>2.1.0, clip window: the subtitle language picked last ("en" or "en|auto"), so the next clip starts with it.</summary>
    public string? ClipCaptionLanguage { get; set; }

    /// <summary>1.6.0, Options > Downloads: pieces of a streaming download (HLS, DASH) fetched at the same time, 1 to 16. Schema 8.</summary>
    public int StreamConnections { get; set; } = 8;
    /// <summary>1.11.0, Options > Downloads and the Playlist dialog: how many videos of one YouTube playlist download at the same time, 1 to 4 (default 1).</summary>
    public int PlaylistVideosAtOnce { get; set; } = 1;
    /// <summary>1.6.0: use ffmpeg.exe found in PATH when the pinned video tool is not installed. Off by default; the PATH program cannot be checked against a fingerprint. Schema 8.</summary>
    public bool UseFfmpegFromPath { get; set; } = false;
    public bool EnableCategoryFolders { get; set; } = true;
    /// <summary>Write the Mark of the Web (Zone.Identifier) on finished downloads so Windows treats the files as coming from the internet. Schema 5 turns it on once.</summary>
    public bool MarkDownloadedFiles { get; set; } = true;
    /// <summary>Set when settings.json could not be used (for example too large); the file is moved aside, never overwritten.</summary>
    public static string? LoadProblem { get; private set; }
    public string ProgramsFolder { get; set; } = "Programs";
    public string CompressedFolder { get; set; } = "Compressed";
    public string MusicFolder { get; set; } = "Music";
    public string VideoFolder { get; set; } = "Video";
    public string DocumentsFolder { get; set; } = "Documents";
    /// <summary>1.10.0: folder of the Pictures built-in category (a new sixth built-in). Schema 10.</summary>
    public string PicturesFolder { get; set; } = "Pictures";
    /// <summary>1.10.0: the All downloads entry of the sidebar shows its category list. Remembered between runs. Schema 10.</summary>
    public bool CategoryTreeExpanded { get; set; } = true;
    /// <summary>1.16.0: the Queues section of the sidebar is open or closed; null until the user chooses (then it is open when more than one queue exists).</summary>
    public bool? QueuesSectionExpanded { get; set; }
    /// <summary>2.1.0: which queue nodes of the sidebar are open (queue id to open or closed), remembered per queue. A queue without an entry is open.</summary>
    public Dictionary<string, bool> QueueNodesOpen { get; set; } = new();
    /// <summary>1.11.0, View > Show selection checkboxes: the leading checkbox column and bulk action bar of the download list. A settings file without the key loads as on.</summary>
    public bool ShowSelectionCheckboxes { get; set; } = true;
    /// <summary>1.10.0, Options > Appearance: a soft single-colour sweep runs over the bars of downloads that are receiving data. Windows animation settings override it. Schema 10 switches it on for existing users.</summary>
    public bool AnimateProgressBars { get; set; } = true;
    /// <summary>2.0.0: show the optional Server column (country and answer time) in the download list.</summary>
    public bool ShowServerColumn { get; set; }
    /// <summary>2.1.0 (item 41): the download list's columns in display order (key, shown, width in pixels; 0 = the default width). Empty = the default layout.
    /// The Server column's shown state stays in <see cref="ShowServerColumn"/>. Part of the settings backup.</summary>
    public List<ListColumnState> ListColumns { get; set; } = new();
    /// <summary>2.1.0: the remembered sort of the download list (a column key, empty = no sort) and its direction.</summary>
    public string ListSortKey { get; set; } = "";
    public bool ListSortDescending { get; set; }
    /// <summary>2.1.0: the download list is grouped by day (Today, Yesterday, Earlier).</summary>
    public bool ListGroupByDay { get; set; }
    /// <summary>2.0.0: the first-run setup was shown (or skipped). A settings file from an older version loads as done, so only a new install sees it.</summary>
    public bool SetupDone { get; set; }
    /// <summary>1.15.0, Options > Downloads: ask what to do when a download is added to the queue while the running downloads already fill every slot. On by default. Schema 12.</summary>
    public bool AskWhenQueueBusy { get; set; } = true;
    /// <summary>2.0.0, Options > Downloads: pausing a running download pauses its queue (default on); off = the next waiting download starts at once, as before.</summary>
    public bool PausePausesQueue { get; set; } = true;
    /// <summary>1.15.0: the remembered answer of the busy-queue prompt, "wait" or "now"; Used only while <see cref="AskWhenQueueBusy"/> is off. Schema 12.</summary>
    public string BusyQueueAction { get; set; } = "wait";
    /// <summary>1.15.0, Options > Appearance: downloads that open a progress window open as tabs of one shared window. Off by default. Schema 12.</summary>
    public bool ShowDownloadsAsTabs { get; set; } = false;
    /// <summary>1.15.0: the remembered answer when a tab of a running download is closed, "cancel" or "hide"; empty = ask each time. Reset in Options > Appearance. Schema 12.</summary>
    public string TabCloseChoice { get; set; } = "";
    /// <summary>2.0.0, Options > Appearance: a finished tab closes by itself after <see cref="AutoCloseTabSeconds"/> seconds. Failed tabs stay. Off by default.</summary>
    public bool AutoCloseFinishedTabs { get; set; } = false;
    public const int AutoCloseSecondsDefault = 30, AutoCloseSecondsMin = 5, AutoCloseSecondsMax = 3600, TabsOfferAfter = 3;
    public int AutoCloseTabSeconds { get; set; } = AutoCloseSecondsDefault;
    /// <summary>2.0.0: how many downloads were started so far, and the count at which the question 'Show downloads as tabs?' comes (-1 = never again).</summary>
    public int DownloadsStarted { get; set; } = 0;
    public int TabsOfferAt { get; set; } = TabsOfferAfter;
    // 'When all downloads finish'. CompletionAction is the remembered choice; SessionCompletionAction is what is live in this run.
    [JsonConverter(typeof(JsonStringEnumConverter))] public CompletionActionKind CompletionAction { get; set; } = CompletionActionKind.None;
    public bool CompletionRemember { get; set; } = false;
    public bool CompletionForceClose { get; set; } = false;
    public bool CompletionIgnoreScheduled { get; set; } = false;
    public bool RunProgramEnabled { get; set; } = false;
    public string RunProgramPath { get; set; } = "";
    public string RunProgramArguments { get; set; } = "";
    // Torrents. Defaults keep seeding forever; "stop at ratio" is an explicit opt-in. Empty folder = general rules.
    public string TorrentDownloadDirectory { get; set; } = "";
    public int TorrentListenPort { get; set; } = 6881;
    public bool TorrentEnableDht { get; set; } = true;
    /// <summary>1.11.0: add a few well-known open trackers to a magnet link while its metadata is searched for (and keep them for a torrent that is not private).
    /// A settings file without the key loads as on.</summary>
    public bool TorrentUseExtraTrackers { get; set; } = true;
    /// <summary>1.11.0: the extra tracker addresses, at most 20 valid udp, http or https addresses. A settings file without the key loads the default list.</summary>
    public List<string> TorrentExtraTrackers { get; set; } = NDM.Torrent.TrackerList.Defaults.ToList();
    public bool TorrentEnablePex { get; set; } = true;
    public bool TorrentEnableLsd { get; set; } = true;
    public bool TorrentEnablePortForwarding { get; set; } = true;
    [JsonConverter(typeof(JsonStringEnumConverter))] public TorrentEncryptionMode TorrentEncryption { get; set; } = TorrentEncryptionMode.Enabled;
    public int TorrentMaxConnections { get; set; } = 150;
    public int TorrentMaxDownloadKiB { get; set; } = 0;
    public int TorrentMaxUploadKiB { get; set; } = 0;
    public bool TorrentStopSeedingAtRatio { get; set; } = false;
    public double TorrentSeedRatioLimit { get; set; } = 1.0;
    // Proxy. The password is never stored in clear text: ProxyPasswordProtected is a Windows DPAPI (current user) blob.
    [JsonConverter(typeof(JsonStringEnumConverter))] public ProxyKind ProxyType { get; set; } = ProxyKind.None;
    public string ProxyHost { get; set; } = "";
    public int ProxyPort { get; set; } = 8080;
    public string ProxyUsername { get; set; } = "";
    public string ProxyPasswordProtected { get; set; } = "";
    public bool ProxyResolveHostsThroughProxy { get; set; } = true;
    public bool ProxyForDownloads { get; set; } = true;
    public bool ProxyForPeers { get; set; } = true;
    public bool ProxyForTrackers { get; set; } = true;
    // 1.13.2: the proxy is used per purpose. A proxy set up before this version keeps working for file downloads only (the new switches default off).
    public bool ProxyForTorrents { get; set; } = false;
    public bool ProxyForYoutube { get; set; } = false;
    public bool ProxyForApp { get; set; } = false;
    [JsonIgnore] public CompletionActionKind SessionCompletionAction { get; set; } = CompletionActionKind.None;
    [JsonExtensionData] public Dictionary<string, JsonElement>? AdditionalSettings { get; set; }

    public static AppSettings Load(string directory)
    {
        try
        {
            LoadProblem = null;
            var file = Path.Combine(directory, "settings.json");
            string text;
            try { text = FileLimits.ReadAllTextCapped(file, FileLimits.MaxSettingsBytes, "settings.json"); }
            catch (InvalidDataException ex)
            {
                // Too large to be real settings: keep it (moved next to the original) so nothing is lost, and start from defaults.
                LoadProblem = ex.Message;
                try { File.Move(file, Path.Combine(directory, "settings.oversized-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss") + ".json"), false); } catch (Exception move) when (move is IOException or UnauthorizedAccessException) { }
                return new();
            }
            using var document = JsonDocument.Parse(text);
            if (document.RootElement.ValueKind != JsonValueKind.Object) return new();
            var settings = new AppSettings { SettingsSchema = 0 }; bool hadConcurrent = false, hadSetup = false; // a file without the marker predates schema 2
            var properties = typeof(AppSettings).GetProperties().Where(p => p.Name != nameof(AdditionalSettings)).ToDictionary(p => p.Name);
            foreach (var field in document.RootElement.EnumerateObject())
            {
                if (field.Name == nameof(MaxConcurrentDownloads)) hadConcurrent = true;
                if (field.Name == nameof(SetupDone)) hadSetup = true;
                if (!properties.TryGetValue(field.Name, out var property))
                {
                    (settings.AdditionalSettings ??= new())[field.Name] = field.Value.Clone();
                    continue;
                }
                try { property.SetValue(settings, field.Value.Deserialize(property.PropertyType, EnumNames)); }
                catch (Exception ex) when (ex is JsonException or ArgumentException or InvalidOperationException) { }
            }
            if (!hadSetup) settings.SetupDone = true; // a file that exists belongs to someone who already uses NeoDM
            if (settings.SettingsSchema < 2) settings.EnableCategoryFolders = true; // one-time switch; explicit choices saved afterwards carry schema 2
            if (settings.SettingsSchema < 3) settings.PlayCompletionSound = true; // one-time: the old default was off
            if (settings.SettingsSchema < 4) settings.ShowProgressOnCompletion = true; // one-time: the option did not exist before
            if (settings.SettingsSchema < 5) settings.MarkDownloadedFiles = true; // one-time: the option did not exist before
            if (settings.SettingsSchema < 6) { settings.IdentifyAs = IdentityMode.Browser; settings.CustomUserAgent = settings.CustomUserAgent ?? ""; } // one-time: the option did not exist before
            if (settings.SettingsSchema < 7) settings.OpenWithoutAsking = new(); // one-time: the option did not exist before, every kind asks
            if (settings.SettingsSchema < 8) { settings.StreamConnections = 8; settings.UseFfmpegFromPath = false; } // one-time: the options did not exist before
            if (settings.SettingsSchema < 9) { settings.CustomCategories = new(); settings.BuiltInCategories = new(); settings.WatchClipboardForLinks = false; } // one-time: the options did not exist before; the five folder settings are kept as they were
            if (settings.SettingsSchema < 10) { settings.AnimateProgressBars = true; settings.CategoryTreeExpanded = true; CategoryRules.RenameCollidingCustom(settings); } // one-time: the options did not exist before; a custom category that is named like the new Pictures built-in is kept under another name
            if (settings.SettingsSchema < 11) { settings.KeepCompletionWindowOpen = false; settings.StartupWindow = StartupWindowMode.Tray; } // one-time: the options did not exist before
            if (settings.SettingsSchema < 12) { if (!hadConcurrent) settings.MaxConcurrentDownloads = 3; settings.AskWhenQueueBusy = true; settings.BusyQueueAction = "wait"; settings.ShowDownloadsAsTabs = false; settings.TabCloseChoice = ""; } // one-time: an older file without the number keeps the old default 3; new installs start at 1
            if (settings.BusyQueueAction is not ("wait" or "now")) settings.BusyQueueAction = "wait";
            if (settings.TabCloseChoice is not ("" or "cancel" or "hide")) settings.TabCloseChoice = "";
            settings.AutoCloseTabSeconds = Math.Clamp(settings.AutoCloseTabSeconds, AutoCloseSecondsMin, AutoCloseSecondsMax);
            if (settings.DownloadsStarted < 0) settings.DownloadsStarted = 0;
            if (settings.TabsOfferAt < -1) settings.TabsOfferAt = TabsOfferAfter;
            if (!Enum.IsDefined(settings.StartupWindow)) settings.StartupWindow = StartupWindowMode.Tray;
            // One-time: the option did not exist before, so a file without it keeps its old automatic-check choice. An old switch that is off always means Off.
            if (!Enum.IsDefined(settings.UpdateNotifications)) settings.UpdateNotifications = UpdateNotifyMode.Quiet;
            if (!settings.CheckForUpdates) settings.UpdateNotifications = UpdateNotifyMode.Off;
            settings.CheckForUpdates = settings.UpdateNotifications != UpdateNotifyMode.Off;
            settings.UpdateToastVersion = (settings.UpdateToastVersion ?? "").Length is > 0 and <= 24 ? settings.UpdateToastVersion! : "";
            settings.PicturesFolder ??= "Pictures";
            settings.OpenWithoutAsking = OpenFilePolicy.Normalize(settings.OpenWithoutAsking);
            settings.CaptionStyles = SavedCaptionStyle.Clean(settings.CaptionStyles); settings.CaptionLast = settings.CaptionLast?.Normalized(); settings.ClipCaptionLanguage = settings.ClipCaptionLanguage is { Length: > 0 and <= 30 } l && SubtitleRequest.SafeCode(l.Split('|')[0]) ? l : null;
            settings.SettingsSchema = CurrentSchema;
            settings.ListColumns = ListColumnState.Clean(settings.ListColumns); settings.ListSortKey = ListColumnState.ValidKey(settings.ListSortKey) ? settings.ListSortKey : "";
            CategoryRules.Normalize(settings);
            settings.RecentSaveFolders = (settings.RecentSaveFolders ?? new()).Where(PlainFolder.IsLocal).Distinct(StringComparer.OrdinalIgnoreCase).Take(8).ToList();
            settings.RecentPackageNames = (settings.RecentPackageNames ?? new()).Where(n => n is { Length: > 0 and <= 120 }).Distinct(StringComparer.OrdinalIgnoreCase).Take(25).ToList();
            if (string.IsNullOrWhiteSpace(settings.DownloadDirectory) || !Path.IsPathFullyQualified(settings.DownloadDirectory)) settings.DownloadDirectory = new AppSettings().DownloadDirectory;
            else if (string.Equals(Path.GetFileName(settings.DownloadDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)), "New Download Manager", StringComparison.OrdinalIgnoreCase)) settings.DownloadDirectory = new AppSettings().DownloadDirectory;
            settings.Theme = ThemeCatalog.Normalize(settings.Theme);
            settings.AccentOverride = ThemeCatalog.NormalizeAccent(settings.AccentOverride);
            settings.Language = Localization.LanguageCatalog.NormalizeSetting(settings.Language);
            if (!Enum.IsDefined(settings.IdentifyAs)) settings.IdentifyAs = IdentityMode.Browser;
            settings.CustomUserAgent = (settings.CustomUserAgent ?? "").Trim();
            if (settings.CustomUserAgent.Length > 0 && !RequestIdentity.IsHeaderValue(settings.CustomUserAgent, RequestIdentity.MaxUserAgent)) settings.CustomUserAgent = "";
            if (settings.IdentifyAs == IdentityMode.Custom && settings.CustomUserAgent.Length == 0) settings.IdentifyAs = IdentityMode.Browser;
            settings.MaxSegments = Bound(settings.MaxSegments, 1, 64, 8);
            settings.TemporaryFolder = string.IsNullOrWhiteSpace(settings.TemporaryFolder) || !Path.IsPathFullyQualified(settings.TemporaryFolder.Trim()) ? null : settings.TemporaryFolder.Trim();
            settings.MaxConcurrentDownloads = Bound(settings.MaxConcurrentDownloads, 1, 16, 3);
            settings.RetryCount = Bound(settings.RetryCount, 0, 8, 3);
            settings.StreamConnections = Bound(settings.StreamConnections, 1, 16, 8);
            settings.PlaylistVideosAtOnce = Bound(settings.PlaylistVideosAtOnce, 1, 4, 1);
            settings.RequestTimeoutSeconds = Bound(settings.RequestTimeoutSeconds, 1, 300, 30);
            settings.TorrentListenPort = Bound(settings.TorrentListenPort, 1, 65535, 6881);
            settings.TorrentMaxConnections = Bound(settings.TorrentMaxConnections, 1, 10000, 150);
            settings.TorrentExtraTrackers = settings.TorrentExtraTrackers is null ? NDM.Torrent.TrackerList.Defaults.ToList() : NDM.Torrent.TrackerList.Parse(string.Join("\n", settings.TorrentExtraTrackers.Take(100))).Valid;
            settings.TorrentMaxDownloadKiB = Bound(settings.TorrentMaxDownloadKiB, 0, 2_000_000, 0);
            settings.TorrentMaxUploadKiB = Bound(settings.TorrentMaxUploadKiB, 0, 2_000_000, 0);
            if (!double.IsFinite(settings.TorrentSeedRatioLimit) || settings.TorrentSeedRatioLimit < 0.1 || settings.TorrentSeedRatioLimit > 1000) settings.TorrentSeedRatioLimit = 1.0;
            if (!Enum.IsDefined(settings.TorrentEncryption)) settings.TorrentEncryption = TorrentEncryptionMode.Enabled;
            if (!Enum.IsDefined(settings.ProxyType)) settings.ProxyType = ProxyKind.None;
            settings.ProxyHost = (settings.ProxyHost ?? "").Trim(); settings.ProxyUsername ??= ""; settings.ProxyPasswordProtected ??= "";
            settings.ProxyPort = Bound(settings.ProxyPort, 1, 65535, 8080);
            settings.TorrentDownloadDirectory = (settings.TorrentDownloadDirectory ?? "").Trim();
            if (settings.TorrentDownloadDirectory.Length > 0 && !Path.IsPathFullyQualified(settings.TorrentDownloadDirectory)) settings.TorrentDownloadDirectory = "";
            if (!Enum.IsDefined(settings.CompletionAction)) settings.CompletionAction = CompletionActionKind.None;
            settings.RunProgramPath ??= ""; settings.RunProgramArguments ??= ""; settings.SkippedUpdateVersion ??= "";
            settings.MutedExtensionVersions = (settings.MutedExtensionVersions ?? new()).Where(v => v is { Length: <= 24 }).Distinct().Take(50).ToList();
            settings.ExtensionNoticeTimes = (settings.ExtensionNoticeTimes ?? new()).Where(e => e.Key is { Length: <= 120 }).OrderByDescending(e => e.Value).Take(20).ToDictionary(e => e.Key, e => e.Value);
            settings.BrowserExtensions = BrowserExtensionRecord.Sanitize(settings.BrowserExtensions);
            settings.SessionCompletionAction = settings.CompletionRemember ? settings.CompletionAction : CompletionActionKind.None;
            return settings;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException or NotSupportedException) { return new(); }
    }
    private static readonly JsonSerializerOptions EnumNames = new() { Converters = { new JsonStringEnumConverter() } };
    private static int Bound(int value, int min, int max, int fallback) => value >= min && value <= max ? value : fallback;
    public AppSettings Copy() { var copy = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(this))!; copy.SessionCompletionAction = SessionCompletionAction; return copy; }
    // Update the shared instance only after durable persistence succeeds.
    public void CopyFrom(AppSettings source)
    {
        DownloadDirectory = source.DownloadDirectory; Theme = source.Theme; AccentOverride = source.AccentOverride; Language = source.Language;
        MaxSegments = source.MaxSegments; TemporaryFolder = source.TemporaryFolder; MaxConcurrentDownloads = source.MaxConcurrentDownloads; AskWhenQueueBusy = source.AskWhenQueueBusy; PausePausesQueue = source.PausePausesQueue; BusyQueueAction = source.BusyQueueAction; ShowDownloadsAsTabs = source.ShowDownloadsAsTabs; TabCloseChoice = source.TabCloseChoice; AutoCloseFinishedTabs = source.AutoCloseFinishedTabs; AutoCloseTabSeconds = source.AutoCloseTabSeconds; DownloadsStarted = source.DownloadsStarted; TabsOfferAt = source.TabsOfferAt;
        RetryCount = source.RetryCount; RequestTimeoutSeconds = source.RequestTimeoutSeconds; StreamConnections = source.StreamConnections; PlaylistVideosAtOnce = source.PlaylistVideosAtOnce; UseFfmpegFromPath = source.UseFfmpegFromPath;
        EnableDynamicSegmentation = source.EnableDynamicSegmentation; IdentifyAs = source.IdentifyAs; CustomUserAgent = source.CustomUserAgent;
        ShowCompletionDialog = source.ShowCompletionDialog; ShowProgressForCapturedDownloads = source.ShowProgressForCapturedDownloads; ShowProgressOnCompletion = source.ShowProgressOnCompletion; KeepCompletionWindowOpen = source.KeepCompletionWindowOpen; StartupWindow = source.StartupWindow; PlayCompletionSound = source.PlayCompletionSound; TrayShowActiveCount = source.TrayShowActiveCount; TrayNotifyOnComplete = source.TrayNotifyOnComplete;
        EnableCategoryFolders = source.EnableCategoryFolders; MarkDownloadedFiles = source.MarkDownloadedFiles; SettingsSchema = source.SettingsSchema;
        ProgramsFolder = source.ProgramsFolder; CompressedFolder = source.CompressedFolder;
        CustomCategories = source.CustomCategories.Select(c => c.Clone()).ToList(); BuiltInCategories = source.BuiltInCategories.ToDictionary(e => e.Key, e => e.Value.Clone());
        WatchClipboardForLinks = source.WatchClipboardForLinks; RecentPackageNames = source.RecentPackageNames.ToList(); RecentSaveFolders = source.RecentSaveFolders.ToList();
        FinishChecksAutomatically = source.FinishChecksAutomatically;
        MusicFolder = source.MusicFolder; VideoFolder = source.VideoFolder; DocumentsFolder = source.DocumentsFolder; PicturesFolder = source.PicturesFolder; ShowServerColumn = source.ShowServerColumn; ListColumns = ListColumnState.Clean(source.ListColumns); ListSortKey = ListColumnState.ValidKey(source.ListSortKey) ? source.ListSortKey : ""; ListSortDescending = source.ListSortDescending; ListGroupByDay = source.ListGroupByDay; SetupDone = source.SetupDone; CategoryTreeExpanded = source.CategoryTreeExpanded; QueuesSectionExpanded = source.QueuesSectionExpanded; ShowSelectionCheckboxes = source.ShowSelectionCheckboxes; AnimateProgressBars = source.AnimateProgressBars;
        CompletionAction = source.CompletionAction; CompletionRemember = source.CompletionRemember;
        CompletionForceClose = source.CompletionForceClose; CompletionIgnoreScheduled = source.CompletionIgnoreScheduled;
        RunProgramEnabled = source.RunProgramEnabled; RunProgramPath = source.RunProgramPath; RunProgramArguments = source.RunProgramArguments;
        TorrentDownloadDirectory = source.TorrentDownloadDirectory; TorrentListenPort = source.TorrentListenPort;
        TorrentUseExtraTrackers = source.TorrentUseExtraTrackers; TorrentExtraTrackers = source.TorrentExtraTrackers.ToList();
        TorrentEnableDht = source.TorrentEnableDht; TorrentEnablePex = source.TorrentEnablePex; TorrentEnableLsd = source.TorrentEnableLsd;
        TorrentEnablePortForwarding = source.TorrentEnablePortForwarding; TorrentEncryption = source.TorrentEncryption;
        TorrentMaxConnections = source.TorrentMaxConnections; TorrentMaxDownloadKiB = source.TorrentMaxDownloadKiB; TorrentMaxUploadKiB = source.TorrentMaxUploadKiB;
        TorrentStopSeedingAtRatio = source.TorrentStopSeedingAtRatio; TorrentSeedRatioLimit = source.TorrentSeedRatioLimit;
        ProxyType = source.ProxyType; ProxyHost = source.ProxyHost; ProxyPort = source.ProxyPort; ProxyUsername = source.ProxyUsername;
        ProxyPasswordProtected = source.ProxyPasswordProtected; ProxyResolveHostsThroughProxy = source.ProxyResolveHostsThroughProxy;
        ProxyForDownloads = source.ProxyForDownloads; ProxyForTorrents = source.ProxyForTorrents; ProxyForYoutube = source.ProxyForYoutube; ProxyForApp = source.ProxyForApp; ProxyForPeers = source.ProxyForPeers; ProxyForTrackers = source.ProxyForTrackers;
        CheckForUpdates = source.CheckForUpdates; UpdateNotifications = source.UpdateNotifications; UpdateToastVersion = source.UpdateToastVersion; BridgeWatchdogEnabled = source.BridgeWatchdogEnabled; LastUpdateCheckUtc = source.LastUpdateCheckUtc; SkippedUpdateVersion = source.SkippedUpdateVersion;
        MutedExtensionVersions = source.MutedExtensionVersions.ToList();
        OpenWithoutAsking = OpenFilePolicy.Normalize(source.OpenWithoutAsking);
        CaptionStyles = SavedCaptionStyle.Clean(source.CaptionStyles); CaptionLast = source.CaptionLast?.Normalized(); ClipCaptionLanguage = source.ClipCaptionLanguage;
        ExtensionNoticeTimes = new Dictionary<string, DateTimeOffset>(source.ExtensionNoticeTimes);
        BrowserExtensions = source.BrowserExtensions.Select(r => new BrowserExtensionRecord { Browser = r.Browser, Version = r.Version, LastSeen = r.LastSeen, Channel = r.Channel, NoticedKey = r.NoticedKey }).ToList();
        SessionCompletionAction = source.SessionCompletionAction;
        AdditionalSettings = source.AdditionalSettings;
    }
    /// <summary>Stores the password protected for the current Windows user; an empty value clears it. Never writes clear text.</summary>
    public void SetProxyPassword(string? password) => ProxyPasswordProtected = string.IsNullOrEmpty(password) ? "" : ProxySecret.Protect(password);
    public bool HasProxyPassword => ProxyPasswordProtected.Length > 0;
    /// <summary>The configured proxy (with the decrypted password, kept in memory only), or null when none is set.
    /// A password that cannot be decrypted (other user/machine) is treated as absent rather than an error.</summary>
    public ProxyPolicy ProxyPolicy() => new(BuildProxy(), new ProxyScope(ProxyForDownloads, ProxyForTorrents, ProxyForYoutube, ProxyForApp));
    /// <summary>The proxy a request of this purpose may use (null = direct). The only way application code gets a proxy.</summary>
    public ProxyOptions? ProxyFor(ProxyPurpose purpose) => ProxyPolicy().For(purpose);
    /// <summary>Settings and tests only; code that sends a request must call <see cref="ProxyFor"/> (the Security suite enforces this).</summary>
    public ProxyOptions? BuildProxy()
    {
        if (ProxyType == ProxyKind.None || string.IsNullOrWhiteSpace(ProxyHost)) return null;
        var proxy = new ProxyOptions
        {
            Kind = ProxyType, Host = ProxyHost.Trim(), Port = ProxyPort,
            Username = ProxyUsername.Length > 0 ? ProxyUsername : null,
            Password = ProxyUsername.Length > 0 ? ProxySecret.TryUnprotect(ProxyPasswordProtected) : null,
            ResolveHostsThroughProxy = ProxyResolveHostsThroughProxy
        };
        return proxy.IsEnabled ? proxy : null;
    }
    public void Save(string directory)
    {
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "settings.json");
        string temporary = Path.Combine(directory, ".settings-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, this, new JsonSerializerOptions { WriteIndented = true });
                stream.Flush(true);
            }
            if (File.Exists(path)) File.Replace(temporary, path, null);
            else File.Move(temporary, path);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}

public enum TorrentEncryptionMode { Disabled, Enabled, Required }

/// <summary>2.1.0 (item 41): one column of the download list as saved in settings: its key, whether it is shown and its width (0 = default).</summary>
public sealed class ListColumnState
{
    /// <summary>Every column key the list knows, in the default order. "check" and "name" are always shown.</summary>
    public static readonly string[] Keys = { "check", "name", "size", "status", "progress", "remaining", "speed", "server", "package", "added", "completed", "duration", "avgspeed", "queue", "category", "folder", "site", "checksum", "source" };
    public string Key { get; set; } = "";
    public bool Visible { get; set; }
    public double Width { get; set; }
    public static bool ValidKey(string? key) => key is not null && Array.IndexOf(Keys, key) >= 0;
    /// <summary>Drops unknown and repeated keys and impossible widths; an empty or damaged list means the default layout.</summary>
    public static List<ListColumnState> Clean(List<ListColumnState>? list)
    {
        var result = new List<ListColumnState>(); var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var c in list ?? new())
        {
            if (c is null || !ValidKey(c.Key) || !seen.Add(c.Key)) continue;
            double width = double.IsFinite(c.Width) && c.Width >= 24 && c.Width <= 2000 ? Math.Round(c.Width) : 0;
            result.Add(new ListColumnState { Key = c.Key, Visible = c.Visible || c.Key is "check" or "name", Width = width });
        }
        return result;
    }
}

/// <summary>Windows DPAPI (CurrentUser) wrapper: secrets are readable only by the same Windows account on the same machine.</summary>
public static class ProxySecret
{
    private static readonly byte[] Entropy = System.Text.Encoding.UTF8.GetBytes("NeoDM.Proxy.v1");
    public static string Protect(string plain) =>
        Convert.ToBase64String(System.Security.Cryptography.ProtectedData.Protect(System.Text.Encoding.UTF8.GetBytes(plain), Entropy, System.Security.Cryptography.DataProtectionScope.CurrentUser));
    public static string? TryUnprotect(string? protectedText)
    {
        if (string.IsNullOrEmpty(protectedText)) return null;
        try { return System.Text.Encoding.UTF8.GetString(System.Security.Cryptography.ProtectedData.Unprotect(Convert.FromBase64String(protectedText), Entropy, System.Security.Cryptography.DataProtectionScope.CurrentUser)); }
        catch (Exception ex) when (ex is FormatException or System.Security.Cryptography.CryptographicException) { return null; }
    }
}
