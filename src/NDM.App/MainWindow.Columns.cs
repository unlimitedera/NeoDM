// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Threading;
using NDM.App.Localization;

namespace NDM.App;

/// <summary>2.1.0 (item 41): customizable columns of the download list. Right-click a column title to show or hide columns, drag a title to move it,
/// drag its edge to resize it, Reset puts the default layout back; the layout, the sort and 'group by day' are saved in settings (and so in the settings backup).
/// Hidden columns are taken out of the grid, so the default layout is exactly the one before 2.1.0. Sorting uses real values (dates as times, sizes as bytes),
/// keeps the selection, puts empty values last in both directions and breaks ties by Added (newest first). The same list serves every sidebar view
/// (all, categories, queues), so the columns are the same everywhere.</summary>
public partial class MainWindow
{
    private sealed record ColumnInfo(string Key, string SortProperty, string HeaderKey, double DefaultWidth);
    private static readonly ColumnInfo[] ColumnCatalog =
    {
        new("check", "", "", 34), new("name", "FileName", "main.btn.filename", 205), new("size", "TotalBytes", "common.btn.size", 68), new("status", "Status", "common.text.status", 112),
        new("progress", "Progress", "common.btn.progress", 90), new("remaining", "RemainingSort", "main.btn.remaining", 76), new("speed", "Speed", "main.btn.speed", 72),
        new("server", "ServerSort", "main.col.server", 150), new("package", "Package", "main.col.package", 110),
        new("added", "AddedSort", "list.col.added", 160), new("completed", "CompletedSort", "list.col.completed", 160), new("duration", "DurationSort", "list.col.duration", 85),
        new("avgspeed", "AverageSpeedSort", "list.col.avgspeed", 125), new("queue", "QueueSort", "list.col.queue", 105), new("category", "CategorySort", "list.col.category", 105),
        new("folder", "FolderSort", "list.col.folder", 190), new("site", "SiteSort", "list.col.site", 135), new("checksum", "ChecksumSort", "list.col.checksum", 125),
        new("source", "SourceSort", "list.col.source", 85),
    };
    /// <summary>Columns that are never hidden (the selection box and the name, which fills the free width).</summary>
    private static readonly HashSet<string> FixedColumns = new(StringComparer.Ordinal) { "check", "name" };
    private readonly Dictionary<string, GridViewColumn> _columnByKey = new(StringComparer.Ordinal);
    private readonly Dictionary<GridViewColumn, string> _keyByColumn = new();
    private string[] _defaultColumnOrder = Array.Empty<string>();
    private bool _columnsBusy;
    private DispatcherTimer? _columnSave;
    private string? _sortProperty; private ListSortDirection _sortDirection;
    private GridView ListGrid => (GridView)DownloadList.View;
    private static ColumnInfo InfoOf(string key) => ColumnCatalog.First(c => c.Key == key);

    private void InitListColumns()
    {
        // The XAML columns, in their order, are the default layout.
        string[] xamlKeys = { "check", "name", "size", "status", "progress", "remaining", "speed", "server", "package" };
        for (int i = 0; i < ListGrid.Columns.Count && i < xamlKeys.Length; i++) Register(xamlKeys[i], ListGrid.Columns[i]);
        _defaultColumnOrder = xamlKeys;
        VirtualizingPanel.SetIsVirtualizingWhenGrouping(DownloadList, true);
        ListGrid.ColumnHeaderContextMenu = new ContextMenu();
        ListGrid.ColumnHeaderContextMenu.Opened += (_, _) => FillColumnMenu(ListGrid.ColumnHeaderContextMenu);
        ApplyColumnLayout(_settings.ListColumns);
        ListGrid.Columns.CollectionChanged += ColumnsMoved;
        _columnSave = new DispatcherTimer(TimeSpan.FromMilliseconds(800), DispatcherPriority.Background, (_, _) => { _columnSave!.Stop(); SaveColumnLayout(); }, Dispatcher);
        Closed += (_, _) => { if (_columnSave.IsEnabled) { _columnSave.Stop(); SaveColumnLayout(); } };
        if (ListColumnState.ValidKey(_settings.ListSortKey) && _settings.ListSortKey is not ("check" or ""))
            ApplySort(InfoOf(_settings.ListSortKey).SortProperty, _settings.ListSortDescending ? ListSortDirection.Descending : ListSortDirection.Ascending, remember: false);
        GroupByDayChip.IsChecked = _settings.ListGroupByDay;
        ApplyGroupByDay(_settings.ListGroupByDay);
        UpdateSortHeaders();
        _layoutBaseline = LayoutSignature(CurrentSavedLayout());
    }

    private void Register(string key, GridViewColumn column)
    {
        _columnByKey[key] = column; _keyByColumn[column] = key;
        DependencyPropertyDescriptor.FromProperty(GridViewColumn.WidthProperty, typeof(GridViewColumn)).AddValueChanged(column, (_, _) => { if (!_columnsBusy && key is not ("name" or "package")) _columnSave?.Start(); });
    }

    /// <summary>The column of a key, made on first use for the 2.1.0 columns (plain text cells with a tooltip; dates show the full date and time in the tooltip).</summary>
    private GridViewColumn ColumnOf(string key)
    {
        if (_columnByKey.TryGetValue(key, out var existing)) return existing;
        var info = InfoOf(key);
        var (text, tip, ltr) = key switch
        {
            "added" => (nameof(DownloadRow.AddedText), nameof(DownloadRow.AddedTip), false),
            "completed" => (nameof(DownloadRow.CompletedText), nameof(DownloadRow.CompletedTip), false),
            "duration" => (nameof(DownloadRow.DurationText), null, false),
            "avgspeed" => (nameof(DownloadRow.AverageSpeedText), null, false),
            "queue" => (nameof(DownloadRow.QueueName), null, false),
            "category" => (nameof(DownloadRow.CategoryName), null, false),
            "folder" => (nameof(DownloadRow.SaveFolder), nameof(DownloadRow.SaveFolder), true),
            "site" => (nameof(DownloadRow.SiteText), nameof(DownloadRow.SiteText), true),
            "checksum" => (nameof(DownloadRow.ChecksumResultText), null, false),
            _ => (nameof(DownloadRow.SourceTypeText), null, false),
        };
        var cell = new FrameworkElementFactory(typeof(TextBlock));
        cell.SetBinding(TextBlock.TextProperty, new Binding(text) { Mode = BindingMode.OneWay });
        cell.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
        if (tip is not null) cell.SetBinding(FrameworkElement.ToolTipProperty, new Binding(tip) { Mode = BindingMode.OneWay, TargetNullValue = null });
        if (ltr) cell.SetValue(FrameworkElement.FlowDirectionProperty, FlowDirection.LeftToRight);
        var header = new GridViewColumnHeader { Content = Loc.T(info.HeaderKey), Tag = info.SortProperty };
        header.Click += Sort_Click;
        var column = new GridViewColumn { Header = header, Width = DefaultWidthOf(info), CellTemplate = new DataTemplate { VisualTree = cell } };
        Register(key, column);
        return column;
    }

    /// <summary>The width a column starts with: the listed one, or wider when the title in the chosen language (with room for the sort arrow) needs it. Only the columns added in 2.1.0 are measured.</summary>
    private double DefaultWidthOf(ColumnInfo info)
    {
        if (info.HeaderKey.Length == 0 || info.Key is "name" or "size" or "status" or "progress" or "remaining" or "speed" or "server" or "package" or "check") return info.DefaultWidth;
        try
        {
            var text = new System.Windows.Media.FormattedText(Loc.T(info.HeaderKey) + " ↓", Loc.Culture, FlowDirection.LeftToRight, new System.Windows.Media.Typeface(FontFamily, FontStyle, FontWeight, FontStretch), FontSize, System.Windows.Media.Brushes.Black, System.Windows.Media.VisualTreeHelper.GetDpi(this).PixelsPerDip);
            return Math.Max(info.DefaultWidth, Math.Ceiling(text.Width) + 40);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { return info.DefaultWidth; }
    }

    private bool IsShown(string key) => key == "server" ? _settings.ShowServerColumn : _columnByKey.TryGetValue(key, out var c) && ListGrid.Columns.Contains(c);

    /// <summary>Puts the saved layout on the grid. An empty list is the default layout. Columns added by a later version and missing from the list keep their default state.</summary>
    private void ApplyColumnLayout(IReadOnlyList<ListColumnState> saved)
    {
        _columnsBusy = true;
        try
        {
            var order = new List<(string Key, bool Visible, double Width)>();
            foreach (var s in saved) order.Add((s.Key, s.Visible || FixedColumns.Contains(s.Key), s.Width));
            foreach (var key in _defaultColumnOrder) if (!order.Any(o => o.Key == key)) order.Insert(Math.Min(order.Count, Array.IndexOf(_defaultColumnOrder, key)), (key, true, 0));
            var wanted = new List<GridViewColumn>();
            foreach (var (key, visible, width) in order)
            {
                // Server and Package stay in the grid: their width says whether they show (Options > Appearance, and packages present).
                bool keep = visible || key is "server" or "package";
                if (!keep) continue;
                var column = ColumnOf(key);
                if (width > 0 && key is not ("name" or "package" or "check")) column.Width = width;
                else if (width <= 0 && key is not ("name" or "package" or "server" or "check")) column.Width = DefaultWidthOf(InfoOf(key));
                wanted.Add(column);
            }
            for (int i = ListGrid.Columns.Count - 1; i >= 0; i--) if (!wanted.Contains(ListGrid.Columns[i])) ListGrid.Columns.RemoveAt(i);
            for (int i = 0; i < wanted.Count; i++)
            {
                int at = ListGrid.Columns.IndexOf(wanted[i]);
                if (at < 0) ListGrid.Columns.Insert(i, wanted[i]);
                else if (at != i) ListGrid.Columns.Move(at, i);
            }
        }
        finally { _columnsBusy = false; }
        FixFillColumn();
        UpdateSortHeaders();
        UpdatePackageColumn();
    }

    /// <summary>The name column fills the free width wherever it was dragged to.</summary>
    private void FixFillColumn()
    {
        if (_columnByKey.TryGetValue("name", out var name)) ListViewFill.SetFillColumn(DownloadList, ListGrid.Columns.IndexOf(name));
        ListViewFill.Apply(DownloadList);
    }

    private void ColumnsMoved(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_columnsBusy) return;
        FixFillColumn();
        SaveColumnLayout();
    }

    private string _layoutBaseline = "";
    private static string LayoutSignature(IEnumerable<ListColumnState> list) => string.Join("|", list.Select(c => $"{c.Key}:{(c.Visible ? 1 : 0)}:{c.Width:0}"));

    /// <summary>The layout as it would be saved: the columns in the grid in their order with their widths, then the hidden ones.</summary>
    private List<ListColumnState> CurrentSavedLayout()
    {
        var list = new List<ListColumnState>();
        var previous = _settings.ListColumns.ToDictionary(c => c.Key);
        foreach (var column in ListGrid.Columns)
        {
            if (!_keyByColumn.TryGetValue(column, out var key)) continue;
            double width = key is "name" or "package" or "check" ? 0 : key == "server" && column.Width <= 0 ? previous.GetValueOrDefault(key)?.Width ?? 0 : column.Width;
            list.Add(new ListColumnState { Key = key, Visible = key != "server" || _settings.ShowServerColumn, Width = double.IsFinite(width) ? width : 0 });
        }
        foreach (var info in ColumnCatalog)
            if (!list.Any(c => c.Key == info.Key)) list.Add(new ListColumnState { Key = info.Key, Visible = false, Width = previous.GetValueOrDefault(info.Key)?.Width ?? 0 });
        return ListColumnState.Clean(list);
    }

    /// <summary>Writes the order, the shown state and the widths into settings and saves them, but only when they differ from what was last saved or loaded: the window itself moves some widths
    /// (the Server and Package columns open and close, the name column fills the space), and that is not a choice of the person, so it never writes the settings file.</summary>
    private void SaveColumnLayout()
    {
        var cleaned = CurrentSavedLayout(); var signature = LayoutSignature(cleaned);
        if (signature == _layoutBaseline) return;
        _layoutBaseline = signature; _settings.ListColumns = cleaned;
        SaveSettingsQuietly();
    }

    private void SaveSettingsQuietly()
    {
        try { _saveSettings(); } catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { }
    }

    /// <summary>The header menu: one tick per column (name and selection box are always shown), Group by day, Reset columns.</summary>
    private void FillColumnMenu(ContextMenu menu)
    {
        menu.Items.Clear(); menu.FlowDirection = Loc.FlowDirection;
        foreach (var info in ColumnCatalog)
        {
            if (FixedColumns.Contains(info.Key) || info.Key == "package") continue;
            var item = new MenuItem { Header = Loc.T(info.HeaderKey).Replace("_", "__"), IsCheckable = true, IsChecked = IsShown(info.Key), StaysOpenOnClick = true, Tag = info.Key };
            item.Click += (_, _) => SetColumnShown((string)item.Tag, item.IsChecked);
            menu.Items.Add(item);
        }
        menu.Items.Add(new Separator());
        var group = new MenuItem { Header = Loc.T("list.menu.group_by_day"), IsCheckable = true, IsChecked = _settings.ListGroupByDay };
        group.Click += (_, _) => { GroupByDayChip.IsChecked = group.IsChecked; SetGroupByDay(group.IsChecked); };
        menu.Items.Add(group);
        var reset = new MenuItem { Header = Loc.T("list.menu.reset_columns") };
        reset.Click += (_, _) => ResetColumns();
        menu.Items.Add(reset);
    }

    /// <summary>Shows or hides one column (Server goes through the Options switch it already had).</summary>
    public void SetColumnShown(string key, bool shown)
    {
        if (!ListColumnState.ValidKey(key) || FixedColumns.Contains(key) || key == "package") return;
        if (key == "server") { _settings.ShowServerColumn = shown; UpdatePackageColumn(); SaveColumnLayout(); return; }
        var current = BuildCurrentState();
        var entry = current.First(c => c.Key == key); entry.Visible = shown;
        if (shown)
        {
            // A newly shown column goes at the end of the shown ones, before the hidden ones.
            current.Remove(entry); int lastShown = current.FindLastIndex(c => c.Visible); current.Insert(lastShown + 1, entry);
        }
        ApplyColumnLayout(current);
        SaveColumnLayout();
        if (!shown && _sortProperty == InfoOf(key).SortProperty) UpdateSortHeaders();
    }

    private List<ListColumnState> BuildCurrentState()
    {
        var list = new List<ListColumnState>();
        foreach (var column in ListGrid.Columns) if (_keyByColumn.TryGetValue(column, out var key)) list.Add(new ListColumnState { Key = key, Visible = true, Width = key is "name" or "package" or "check" || column.Width <= 0 ? 0 : column.Width });
        foreach (var info in ColumnCatalog) if (!list.Any(c => c.Key == info.Key)) list.Add(new ListColumnState { Key = info.Key, Visible = false, Width = _columnByKey.TryGetValue(info.Key, out var c) && c.Width > 0 ? c.Width : 0 });
        return list;
    }

    public IReadOnlyList<string> ShownColumnKeys => ListGrid.Columns.Where(c => _keyByColumn.ContainsKey(c)).Select(c => _keyByColumn[c]).Where(k => k != "server" || _settings.ShowServerColumn).Where(k => k != "package" || ListGrid.Columns.Any(c => _keyByColumn.GetValueOrDefault(c) == "package" && c.Width > 0)).ToArray();

    /// <summary>Reset: the default columns, order and widths (Server follows its Options switch, which Reset leaves alone); sort and grouping are kept.</summary>
    public void ResetColumns()
    {
        foreach (var info in ColumnCatalog) if (_columnByKey.TryGetValue(info.Key, out var c) && info.Key is not ("name" or "package" or "server" or "check")) { _columnsBusy = true; c.Width = DefaultWidthOf(info); _columnsBusy = false; }
        _settings.ListColumns = new();
        ApplyColumnLayout(_settings.ListColumns);
        _layoutBaseline = LayoutSignature(CurrentSavedLayout());
        SaveSettingsQuietly();
    }

    // ---------- sorting ----------
    private string HeaderKeyOfProperty(string property) => ColumnCatalog.FirstOrDefault(c => c.SortProperty == property)?.HeaderKey ?? "";

    /// <summary>Column titles carry the sort arrow, so they are set here from the language files instead of through a binding.</summary>
    private void UpdateSortHeaders()
    {
        foreach (var column in ListGrid.Columns.Concat(_columnByKey.Values).Distinct())
        {
            if (column.Header is not GridViewColumnHeader { Tag: string property } header || HeaderKeyOfProperty(property) is not { Length: > 0 } key) continue;
            header.Content = Loc.T(key) + (property == _sortProperty ? (_sortDirection == ListSortDirection.Ascending ? " ↑" : " ↓") : "");
        }
    }

    private void Sort_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not GridViewColumnHeader { Tag: string property }) return;
        var direction = _sortProperty == property && _sortDirection == ListSortDirection.Ascending ? ListSortDirection.Descending : ListSortDirection.Ascending;
        ApplySort(property, direction, remember: true);
    }

    /// <summary>Sorts the list by a row property; ties go by Added, newest first. The selection is kept and the choice remembered.</summary>
    private void ApplySort(string property, ListSortDirection direction, bool remember)
    {
        var view = CollectionViewSource.GetDefaultView(Rows);
        var selectedId = Selected?.Id;
        DownloadRow.SortDescending = direction == ListSortDirection.Descending; // the sort keys put empty values last for this direction
        using (view.DeferRefresh())
        {
            view.SortDescriptions.Clear(); view.SortDescriptions.Add(new SortDescription(property, direction));
            if (property != nameof(DownloadRow.AddedSort)) view.SortDescriptions.Add(new SortDescription(nameof(DownloadRow.AddedTieSort), ListSortDirection.Descending));
        }
        _queueSorted = false;
        _sortProperty = property; _sortDirection = direction;
        UpdateSortHeaders();
        if (selectedId is not null) DownloadList.SelectedItem = Rows.FirstOrDefault(r => r.Id == selectedId);
        if (remember && ColumnCatalog.FirstOrDefault(c => c.SortProperty == property) is { } info)
        {
            _settings.ListSortKey = info.Key; _settings.ListSortDescending = direction == ListSortDirection.Descending;
            SaveSettingsQuietly();
        }
    }

    // ---------- group by day ----------
    private void GroupByDay_Click(object sender, RoutedEventArgs e) => SetGroupByDay(GroupByDayChip.IsChecked == true);

    public void SetGroupByDay(bool on)
    {
        _settings.ListGroupByDay = on;
        ApplyGroupByDay(on);
        SaveSettingsQuietly();
    }

    private void ApplyGroupByDay(bool on)
    {
        var view = CollectionViewSource.GetDefaultView(Rows);
        var selectedId = Selected?.Id;
        view.GroupDescriptions.Clear();
        DownloadList.GroupStyle.Clear();
        if (on)
        {
            var header = new FrameworkElementFactory(typeof(TextBlock));
            header.SetBinding(TextBlock.TextProperty, new Binding("Name") { Converter = new DayGroupNameConverter() });
            header.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
            header.SetValue(FrameworkElement.MarginProperty, new Thickness(8, 8, 8, 3));
            header.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            DownloadList.GroupStyle.Add(new GroupStyle { HeaderTemplate = new DataTemplate { VisualTree = header } });
            var group = new PropertyGroupDescription(nameof(DownloadRow.DayGroup));
            group.SortDescriptions.Add(new SortDescription("Name", ListSortDirection.Ascending));
            view.GroupDescriptions.Add(group);
        }
        if (selectedId is not null) DownloadList.SelectedItem = Rows.FirstOrDefault(r => r.Id == selectedId);
    }

    /// <summary>Queue and category names for the two columns that show them (only filled while one of them is shown or sorted, to keep large lists cheap).</summary>
    private void FillRowNames()
    {
        bool queue = IsShown("queue") || _sortProperty == nameof(DownloadRow.QueueSort), category = IsShown("category") || _sortProperty == nameof(DownloadRow.CategorySort);
        if (!queue && !category) return;
        var names = queue ? _manager.Queues.ToDictionary(q => q.Id, QueueName) : null;
        foreach (var row in Rows)
        {
            if (queue) row.QueueName = row.IsTorrent ? "" : names!.GetValueOrDefault(row.QueueId) ?? "";
            if (category) row.CategoryName = row.IsTorrent ? "" : CategoryTree.NameOf(CategoryOf(row));
        }
    }
}

/// <summary>Group header text of the 'group by day' view.</summary>
public sealed class DayGroupNameConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => ListDates.GroupName(value is int g ? g : 2);
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}
