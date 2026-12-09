// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Windows;
using System.Windows.Controls;
using NDM.App.Localization;
using NDM.Core;

namespace NDM.App;

/// <summary>2.1.0: the Change link window. The person pastes a new address for a download that already has saved parts; NeoDM checks it is the same file (<see cref="DownloadManager.CheckLinkAsync"/>)
/// and either goes on with the saved parts, asks for a confirmation when it cannot be proven, or refuses and says why. Nothing is touched before the check passes.</summary>
public partial class ChangeLinkWindow : Window
{
    /// <summary>Tests replace the real window: (owner, manager, job id) returns whether the link was changed.</summary>
    public static Func<Window?, DownloadManager, string, Task<bool>>? Override { get; set; }
    private readonly DownloadManager _manager; private readonly string _id;
    private bool _checking, _filling;
    public bool Applied { get; private set; }
    public LinkCheck? LastCheck { get; private set; }
    /// <summary>The Referer typed by the person, or null to keep the old one.</summary>
    private string? RefererText => string.IsNullOrWhiteSpace(Referer.Text) ? null : Referer.Text.Trim();

    public ChangeLinkWindow(DownloadManager manager, string id, string? initialAddress = null)
    {
        _manager = manager; _id = id;
        InitializeComponent();
        var job = manager.Jobs.FirstOrDefault(j => j.Id == id) ?? throw new ArgumentException(nameof(id));
        _filling = true;
        Address.Text = initialAddress ?? job.Url; Referer.Text = job.Referer ?? "";
        if (job.LinkHistory.Count > 0) { foreach (var h in job.LinkHistory) History.Items.Add(h); HistoryPanel.Visibility = Visibility.Visible; }
        _filling = false;
        Loaded += (_, _) => { Address.Focus(); Address.SelectAll(); };
    }

    /// <summary>Opens the window for a download. False when the link was not changed.</summary>
    public static async Task<bool> OpenAsync(Window? owner, DownloadManager manager, string id, string? initialAddress = null)
    {
        if (Override is { } answer) return await answer(owner, manager, id);
        if (Dialogs.TestMode) return false;
        ChangeLinkWindow window;
        try { window = new ChangeLinkWindow(manager, id, initialAddress); } catch (ArgumentException) { return false; }
        PromptWindows.Prepare(window, owner);
        window.ShowDialog();
        return window.Applied;
    }

    private void Address_TextChanged(object sender, TextChangedEventArgs e) { if (!_filling) ClearResult(); }
    private void History_SelectionChanged(object sender, SelectionChangedEventArgs e) { if (History.SelectedItem is string url) { Address.Text = url; ClearResult(); } }
    private void ClearResult() { LastCheck = null; StateText.Text = ""; Lines.Children.Clear(); AnywayButton.Visibility = Visibility.Collapsed; }
    private void Close_Click(object sender, RoutedEventArgs e) { try { DialogResult = Applied; } catch (InvalidOperationException) { Close(); } }
    private async void Check_Click(object sender, RoutedEventArgs e) => await CheckAsync();
    private async void Anyway_Click(object sender, RoutedEventArgs e) => await ContinueAnywayAsync();

    /// <summary>Checks the typed address; the same file continues at once, an unproven one waits for <see cref="ContinueAnywayAsync"/>, a refused one shows its reason.</summary>
    public async Task<LinkCheck?> CheckAsync()
    {
        if (_checking) return LastCheck;
        _checking = true; CheckButton.IsEnabled = false; ClearResult(); StateText.Foreground = (System.Windows.Media.Brush)FindResource("MutedBrush"); StateText.Text = Loc.T("changelink.state.checking");
        LinkCheck check;
        try { check = await _manager.CheckLinkAsync(_id, Address.Text, RefererText); }
        catch (KeyNotFoundException) { check = new LinkCheck { Verdict = LinkVerdict.Refused, Reason = LinkReasons.Kind, JobId = _id }; }
        finally { _checking = false; CheckButton.IsEnabled = true; }
        LastCheck = check; Show(check);
        if (check.Verdict == LinkVerdict.Same) await ApplyAsync(check, confirmed: false);
        else if (check.Verdict == LinkVerdict.Unproven) AnywayButton.Visibility = Visibility.Visible;
        return check;
    }

    /// <summary>The person read the warnings and wants the unproven address anyway.</summary>
    public async Task ContinueAnywayAsync()
    {
        if (LastCheck is { Verdict: LinkVerdict.Unproven } check) await ApplyAsync(check, confirmed: true);
    }

    private async Task ApplyAsync(LinkCheck check, bool confirmed)
    {
        CheckButton.IsEnabled = AnywayButton.IsEnabled = false;
        try { await _manager.ApplyLinkAsync(_id, check, confirmed); Applied = true; }
        catch (InvalidOperationException) { Show(new LinkCheck { Verdict = LinkVerdict.Refused, Reason = LinkReasons.Changed, JobId = _id }); CheckButton.IsEnabled = true; return; }
        catch (KeyNotFoundException) { CheckButton.IsEnabled = true; return; }
        StateText.Foreground = (System.Windows.Media.Brush)FindResource("AccentBrush"); StateText.Text = Loc.T("changelink.done"); AnywayButton.Visibility = Visibility.Collapsed;
        try { DialogResult = true; } catch (InvalidOperationException) { }
    }

    private void Show(LinkCheck check)
    {
        Lines.Children.Clear();
        var text = ChangeLinkTexts.For(check);
        StateText.Text = text.Headline;
        StateText.Foreground = (System.Windows.Media.Brush)FindResource(check.Verdict == LinkVerdict.Refused ? "ErrorBrush" : check.Verdict == LinkVerdict.Unproven ? "WarningBrush" : "AccentBrush");
        foreach (var line in text.Lines)
            Lines.Children.Add(new TextBlock { Text = line, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0), Foreground = (System.Windows.Media.Brush)FindResource("MutedBrush") });
    }
}

/// <summary>The words of a link check, in the user's language.</summary>
public static class ChangeLinkTexts
{
    public sealed record Text(string Headline, IReadOnlyList<string> Lines);

    public static Text For(LinkCheck check)
    {
        var lines = new List<string>();
        switch (check.Verdict)
        {
            case LinkVerdict.Same:
                return new Text(Loc.T(check.NothingSaved ? "changelink.state.same_empty" : "changelink.state.same"), lines);
            case LinkVerdict.Unproven:
                foreach (var w in check.Warnings)
                    lines.Add(w switch
                    {
                        LinkWarnings.NoProof => Loc.T("changelink.warn.no_proof"),
                        LinkWarnings.Validator => Loc.T("changelink.warn.validator"),
                        LinkWarnings.Name => Loc.T("changelink.warn.name", check.NewName ?? "?", check.OldName ?? "?"),
                        _ => w
                    });
                lines.Add(check.SamplesChecked > 0 ? Loc.T("changelink.warn.checked") : Loc.T("changelink.warn.unchecked"));
                lines.Add(Loc.T("changelink.warn.risk"));
                return new Text(Loc.T("changelink.state.unproven"), lines);
            default:
                lines.Add(Refusal(check));
                return new Text(Loc.T("changelink.state.refused"), lines);
        }
    }

    public static string Refusal(LinkCheck check) => check.Reason switch
    {
        LinkReasons.Size => Loc.T("changelink.refuse.size", DownloadRow.FormatBytes(check.NewSize), DownloadRow.FormatBytes(check.OldSize)),
        LinkReasons.Ranges => Loc.T("changelink.refuse.ranges"),
        LinkReasons.Http => Loc.T("changelink.refuse.http", check.HttpStatus?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "?"),
        LinkReasons.Content => Loc.T("changelink.refuse.content"),
        LinkReasons.Checksum => Loc.T("changelink.refuse.checksum"),
        LinkReasons.Invalid => Loc.T("changelink.refuse.invalid"),
        LinkReasons.Kind => Loc.T("changelink.refuse.kind"),
        LinkReasons.SameAddress => Loc.T("changelink.refuse.same_address"),
        LinkReasons.Changed => Loc.T("changelink.refuse.changed"),
        _ => Loc.T("changelink.refuse.unreachable"),
    };
}
