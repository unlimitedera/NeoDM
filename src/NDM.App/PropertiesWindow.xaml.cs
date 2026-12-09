// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Windows;
using System.Windows.Threading;
using NDM.App.Localization;
using NDM.Core;
namespace NDM.App;

public sealed record PropertyField(string Label, string Value);

/// <summary>Read-only details of one HTTP download: address, referer, size, save path, status and added date.</summary>
public partial class PropertiesWindow : Window
{
    private readonly string _url;
    private readonly DownloadManager? _manager;
    private readonly string _id;
    private string _shown = "";
    /// <summary>With a manager the window also lets the user set, change or clear the checksum of the download (2.1.0); without one it is read-only.</summary>
    public PropertiesWindow(DownloadRow row, DownloadManager? manager = null)
    {
        _url = row.Url; _manager = manager; _id = row.Id;
        InitializeComponent(); WindowPlacements.Track(this, "Properties");
        Title2.Text = row.FileName;
        Fields.ItemsSource = Build(row);
        if (manager is not null && !row.IsTorrent && !row.IsYoutube && !row.IsStream)
        {
            ChecksumEdit.Visibility = Visibility.Visible;
            ChecksumInput.Text = row.PastedChecksum is null ? "" : row.ChecksumFieldText.Replace(": ", ":");
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            timer.Tick += (_, _) => RefreshFields();
            timer.Start(); Closed += (_, _) => timer.Stop();
        }
    }
    /// <summary>The text field of the checksum row, for tests.</summary>
    public string ChecksumMessageText => ChecksumMessage.Text;
    private void RefreshFields()
    {
        var job = _manager?.Jobs.FirstOrDefault(j => j.Id == _id); if (job is null) return;
        var fields = Build(new DownloadRow(job)); var signature = string.Join("|", fields.Select(f => f.Value));
        if (signature != _shown) { _shown = signature; Fields.ItemsSource = fields; }
    }
    private void SetChecksum_Click(object sender, RoutedEventArgs e)
    {
        if (_manager is null) return;
        var text = ChecksumInput.Text;
        try
        {
            _manager.SetChecksum(_id, text);
            ChecksumMessage.Text = string.IsNullOrWhiteSpace(text) ? Loc.T("props.checksum.help") : ChecksumFlow.Recognised(text) ?? "";
            ChecksumMessage.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "MutedBrush");
            RefreshFields();
        }
        catch (ArgumentException)
        {
            ChecksumMessage.Text = Loc.T("error.not_a_checksum");
            ChecksumMessage.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "ErrorBrush");
        }
        catch (KeyNotFoundException) { Close(); }
    }
    public static IReadOnlyList<PropertyField> Build(DownloadRow row)
    {
        string size = row.TotalBytes > 0 ? Loc.T("complete.size_exact", DownloadRow.FormatBytes(row.TotalBytes), row.TotalBytes) : row.IsComplete ? DownloadRow.FormatBytes(row.DownloadedBytes) : Loc.T("row.unknown");
        var list = new List<PropertyField>
        {
            new(Loc.T("props.field.address"), Loc.Iso(row.Url)),
            new(Loc.T("props.field.referer"), string.IsNullOrWhiteSpace(row.Referer) ? Loc.T("props.none") : Loc.Iso(row.Referer!)),
            new(Loc.T("common.btn.size"), size),
            new(Loc.T("progress.text.downloaded"), Loc.T("props.downloaded_value", DownloadRow.FormatBytes(row.DownloadedBytes), row.Percent)),
            new(Loc.T("props.field.save_path"), Loc.Iso(row.FilePath)),
            new(Loc.T("common.text.status"), row.StatusText + (string.IsNullOrWhiteSpace(row.Error) ? "" : ": " + ErrorMessages.Describe(row.Error))),
            new(Loc.T("props.field.added"), row.AddedAt is { } added ? Loc.DateTime(added, "f") : Loc.T("props.added_unknown"))
        };
        if (row.ScheduledAt is { } at) list.Add(new(Loc.T("status.scheduled"), Loc.DateTime(at, "f")));
        if (row.ServerDate is { } serverDate) list.Add(new(Loc.T("props.field.server_date"), Loc.DateTime(serverDate, "f")));
        if (row.HasChecksum) list.Add(new(Loc.T("props.field.checksum_state"), (row.ChecksumText ?? Loc.T("props.checksum.waiting")) + "  (" + row.ChecksumFieldText + ")"));
        return list;
    }
    private void CopyAddress_Click(object sender, RoutedEventArgs e)
    {
        SafeClipboard.TrySetText(_url);
    }
    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
