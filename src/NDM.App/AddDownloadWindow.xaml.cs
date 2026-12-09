// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.IO;
using System.Windows;
using NDM.App.Localization;
using NDM.Core;
using NDM.Torrent;
using Microsoft.Win32;
namespace NDM.App;
public partial class AddDownloadWindow : Window
{
    public DownloadRequest? Request { get; private set; }
    public DateTimeOffset? ScheduledAt { get; private set; }
    public long? SpeedLimit { get; private set; }
    /// <summary>2.1.0: the folder the user chose in "Save to"; null while it is left automatic (the category folder for the file type decides). Also handed to the YouTube, playlist and magnet windows.</summary>
    public string? TargetFolder { get; private set; }
    private readonly AppSettings? _settings;
    private bool _saveEdited, _programmatic;
    private string _lastAutomatic = "";
    /// <summary>The folder NeoDM would pick by itself for the address and file name typed so far (shown until the user changes it).</summary>
    public string AutomaticFolder
    {
        get
        {
            if (_settings is null) return "";
            try
            {
                var uri = new Uri(UrlInput.Text.Trim());
                var name = NameInput.Text.Trim() is { Length: > 0 } typed ? typed : FileNameResolver.Resolve(uri, null, null, null).Name;
                return CategoryHelper.GetDownloadPath(name, _settings, uri.AbsoluteUri);
            }
            catch (Exception ex) when (ex is UriFormatException or ArgumentException or IOException or InvalidOperationException) { return _settings.DownloadDirectory; }
        }
    }
    private void ShowAutomaticFolder()
    {
        if (_saveEdited || SaveToBox is null) return;
        _programmatic = true;
        try { _lastAutomatic = AutomaticFolder; SaveToBox.Text = _lastAutomatic; } finally { _programmatic = false; }
    }
    private void SaveTo_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) { if (!_programmatic) _saveEdited = !string.Equals(SaveToBox.Text, _lastAutomatic, StringComparison.OrdinalIgnoreCase); } // the editable box may report its first text late: only a text that differs from the automatic one counts as a choice
    /// <summary>2.1.0: the optional checksum field under More options: says what was recognised, or that the text is not a checksum.</summary>
    private void ChecksumInput_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        var text = ChecksumInput.Text;
        if (string.IsNullOrWhiteSpace(text)) { ChecksumNote.Text = Loc.T("add.text.checksum_help"); ChecksumNote.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "MutedBrush"); return; }
        if (ChecksumFlow.Recognised(text) is { } kind) { ChecksumNote.Text = kind; ChecksumNote.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "AccentBrush"); }
        else { ChecksumNote.Text = Loc.T("error.not_a_checksum"); ChecksumNote.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "ErrorBrush"); }
    }
    private void NameInput_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) => ShowAutomaticFolder();
    private void SaveToBrowse_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = Loc.T("add.picker.save_to"), Multiselect = false };
        try { if (SaveToFolder.IsPlainLocalFolder(SaveToBox.Text) && Directory.Exists(SaveToBox.Text.Trim())) dialog.InitialDirectory = SaveToBox.Text.Trim(); } catch (ArgumentException) { }
        if (dialog.ShowDialog(this) == true) { _saveEdited = true; SaveToBox.Text = dialog.FolderName; }
    }
    /// <summary>Set instead of <see cref="Request"/> when the user entered a magnet link; the torrent file-selection dialog takes over.</summary>
    public string? MagnetUri { get; private set; }
    /// <summary>Set instead of <see cref="Request"/> when the address is a YouTube playlist (1.11.0): the Playlist dialog takes over.</summary>
    public string? PlaylistUrl { get; private set; }
    /// <summary>Asks "this video or the whole playlist" for a watch address with a list; tests replace it. 0 = video, 1 = playlist, -1 = cancelled.</summary>
    public Func<int>? VideoOrPlaylistAnswer { get; set; }
    private void UrlInput_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        ShowAutomaticFolder();
        var note = YoutubeRouting.Note(UrlInput.Text);
        YoutubeNote.Visibility = note is null ? Visibility.Collapsed : Visibility.Visible;
        if (note is { } n) { YoutubeNote.Text = n.Text; YoutubeNote.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, n.IsProblem ? "ErrorBrush" : "AccentBrush"); }
    }
    // Shared by the real Add flow and focused tests; a requested limit is set before starting.
    public async Task<DownloadJob> AddToAsync(DownloadManager manager, DownloadRequest? request = null)
    {
        if (Request is null) throw new InvalidOperationException(Loc.T("add.error.validate_first"));
        var job = await manager.AddScheduledAsync(request ?? Request, SpeedLimit.HasValue ? DateTimeOffset.UtcNow.AddYears(1) : ScheduledAt);
        if (SpeedLimit.HasValue)
        {
            try { manager.SetSpeedLimit(job.Id, SpeedLimit); manager.Schedule(job.Id, ScheduledAt ?? DateTimeOffset.UtcNow); }
            catch { manager.Pause(job.Id); throw new InvalidOperationException(Loc.T("add.error.paused_options")); }
        }
        return manager.Jobs.First(j => j.Id == job.Id);
    }
    public AddDownloadWindow(string initialUrl, AppSettings? settings = null)
    {
        _settings = settings;
        InitializeComponent(); WindowPlacements.Track(this, "Add"); UrlInput.Text = initialUrl;
        SaveToBox.ItemsSource = SaveToFolder.Recent(settings);
        SaveToBox.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent, new System.Windows.Controls.TextChangedEventHandler(SaveTo_TextChanged));
        if (settings is null) SaveToRow.Visibility = Visibility.Collapsed;
        ShowAutomaticFolder();
        Loaded += (_, _) => { UrlInput.Focus(); UrlInput.SelectAll(); };
    }
    private void Accept_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string url = UrlInput.Text.Trim();
            string? folder = null;
            if (_saveEdited && SaveToBox.Text.Trim() is { Length: > 0 } typedFolder && !typedFolder.Equals(AutomaticFolder, StringComparison.OrdinalIgnoreCase))
                folder = SaveToFolder.Check(typedFolder, out var folderError) ?? throw new UserMessageException(folderError!);
            TargetFolder = folder;
            if (url.StartsWith("magnet:", StringComparison.OrdinalIgnoreCase))
            {
                TorrentValidator.ParseMagnet(url);
                MagnetUri = url; Request = null; SaveToFolder.Remember(_settings, folder);
                try { DialogResult = true; } catch (InvalidOperationException) { Close(); }
                return;
            }
            if (FtpAddress.IsFtpScheme(url))
            {
                try { FtpAddress.Parse(url); }
                catch (FormatException ex) { throw new UserMessageException(ChecksumFlow.FtpAddressText(ex)); }
            }
            else NativeBridge.ValidateUrl(url);
            string? checksum = null;
            if (!string.IsNullOrWhiteSpace(ChecksumInput.Text))
            {
                checksum = UserChecksum.Parse(ChecksumInput.Text)?.ToString();
                if (checksum is null) { MoreOptions.IsExpanded = true; ChecksumInput.Focus(); throw new UserMessageException(Loc.T("error.not_a_checksum")); }
            }
            if (YoutubeUrls.IsHost(url))
            {
                var plan = YoutubeRouting.Plan(url);
                if (plan.Action == YoutubeAction.Refused) throw new UserMessageException(plan.Message ?? Loc.T("youtube.url_invalid"));
                var action = plan.Action;
                if (action == YoutubeAction.AskVideoOrPlaylist)
                {
                    var answer = (VideoOrPlaylistAnswer ?? (() => MainWindow.AskVideoOrPlaylist(this)))();
                    if (answer < 0) return;
                    action = answer == 0 ? YoutubeAction.OpenVideo : YoutubeAction.OpenPlaylist;
                }
                if (action == YoutubeAction.OpenPlaylist)
                {
                    PlaylistUrl = plan.PlaylistUrl; Request = null; SaveToFolder.Remember(_settings, folder);
                    ScheduledAt = ScheduleEnabled.IsChecked == true ? ScheduleInput.Require() : null;
                    DialogResult = true; return;
                }
                try { url = YoutubeUrls.Canonical(url); }
                catch (ArgumentException) { throw new UserMessageException(Loc.T("youtube.url_invalid")); }
            }
            string name = NameInput.Text.Trim();
            if (name.Length > 0 && (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name is "." or ".." || name.EndsWith('.') || name.EndsWith(' ')))
                throw new UserMessageException(Loc.T("error.file_name_invalid"));
            ScheduledAt = ScheduleEnabled.IsChecked == true ? ScheduleInput.Require() : null;
            SpeedLimit = DownloadDialogValidation.ParseSpeed(SpeedInput.Text);
            Request = new DownloadRequest(url, name.Length == 0 ? null : name, TargetDirectory: folder, Checksum: checksum);
            SaveToFolder.Remember(_settings, folder);
            DialogResult = true;
        }
        catch (TorrentRejectedException ex) { ValidationError.Text = ErrorMessages.Describe(ex.Message); UpdateLayout(); ValidationError.BringIntoView(); }
        catch (FormatException ex) { ValidationError.Text = ErrorMessages.Describe(ex); UpdateLayout(); ValidationError.BringIntoView(); }
    }
}
