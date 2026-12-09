// Copyright (c) 2026 unlimitedera. MIT License. https://github.com/unlimitedera/NeoDM. Keep this notice; see NOTICE.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using NDM.App.Localization;
using NDM.Core;

namespace NDM.App;

/// <summary>A colour choice: ready swatches, the colour now, and a small picker (red, green, blue and a hex box). The value is always #RRGGBB.</summary>
public sealed class CaptionColorField : StackPanel
{
    private static readonly string[] Swatches = { "#FFFFFF", "#FFE600", "#000000", "#FF3B30", "#FF9500", "#34C759", "#00C7FF", "#0A84FF", "#AF52DE", "#FF2D92" };
    private readonly Border current = new() { Width = 22, Height = 22, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly Popup popup = new() { StaysOpen = false, AllowsTransparency = true, Placement = PlacementMode.Bottom };
    private readonly Slider[] rgb = { new() { Minimum = 0, Maximum = 255, Width = 150 }, new() { Minimum = 0, Maximum = 255, Width = 150 }, new() { Minimum = 0, Maximum = 255, Width = 150 } };
    private readonly TextBox hex = new() { Width = 78, FlowDirection = FlowDirection.LeftToRight, MaxLength = 7 };
    private bool syncing;
    private string value = "#FFFFFF";
    public event Action? Changed;
    public Button MoreButton { get; } = new();
    public IReadOnlyList<Button> SwatchButtons { get; }

    public string Value
    {
        get => value;
        set { var v = Normalize(value) ?? this.value; if (v == this.value && current.Background is not null) return; this.value = v; Paint(); }
    }
    public static string? Normalize(string? text)
    {
        if (text is null) return null; var t = text.Trim(); if (t.Length == 6) t = "#" + t;
        return t.Length == 7 && t[0] == '#' && t.Skip(1).All(Uri.IsHexDigit) ? t.ToUpperInvariant() : null;
    }

    public CaptionColorField(string automationName)
    {
        Orientation = Orientation.Horizontal; FlowDirection = FlowDirection.LeftToRight;
        current.SetResourceReference(Border.BorderBrushProperty, "BorderBrush"); System.Windows.Automation.AutomationProperties.SetName(this, automationName);
        Children.Add(current);
        var list = new List<Button>();
        foreach (var hexValue in Swatches)
        {
            var b = new Button { Width = 20, Height = 20, Margin = new Thickness(0, 0, 4, 0), Padding = new Thickness(0), Tag = hexValue, Cursor = System.Windows.Input.Cursors.Hand, BorderThickness = new Thickness(1), Background = Brush(hexValue), ToolTip = hexValue, Template = SwatchTemplate() };
            b.SetResourceReference(Control.BorderBrushProperty, "BorderBrush"); System.Windows.Automation.AutomationProperties.SetName(b, automationName + " " + hexValue);
            b.Click += (_, _) => Set((string)b.Tag); list.Add(b); Children.Add(b);
        }
        SwatchButtons = list;
        MoreButton.Content = "..."; MoreButton.MinWidth = 30; MoreButton.Padding = new Thickness(6, 1, 6, 1); MoreButton.ToolTip = Loc.T("clip.cap.more_colors"); System.Windows.Automation.AutomationProperties.SetName(MoreButton, Loc.T("clip.cap.more_colors"));
        MoreButton.Click += (_, _) => { SyncPicker(); popup.IsOpen = !popup.IsOpen; };
        Children.Add(MoreButton);
        popup.PlacementTarget = MoreButton;
        var inner = new StackPanel { Margin = new Thickness(10) };
        string[] names = { "R", "G", "B" }; Brush[] tints = { Brushes.IndianRed, Brushes.SeaGreen, Brushes.SteelBlue };
        for (int i = 0; i < 3; i++)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
            row.Children.Add(new TextBlock { Text = names[i], Width = 16, VerticalAlignment = VerticalAlignment.Center, Foreground = tints[i] }); row.Children.Add(rgb[i]); inner.Children.Add(row);
            rgb[i].ValueChanged += (_, _) => { if (!syncing) Set(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"#{(int)rgb[0].Value:X2}{(int)rgb[1].Value:X2}{(int)rgb[2].Value:X2}")); };
            System.Windows.Automation.AutomationProperties.SetName(rgb[i], automationName + " " + names[i]);
        }
        hex.TextChanged += (_, _) => { if (!syncing && Normalize(hex.Text) is { } v) Set(v); };
        System.Windows.Automation.AutomationProperties.SetName(hex, automationName + " hex");
        inner.Children.Add(hex);
        var frame = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Child = inner };
        frame.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush"); frame.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
        popup.Child = frame; Paint();
    }
    private static ControlTemplate SwatchTemplate()
    {
        var border = new FrameworkElementFactory(typeof(Border)); border.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
        border.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        border.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        return new ControlTemplate(typeof(Button)) { VisualTree = border };
    }
    private static SolidColorBrush Brush(string hex) { var c = (Color)ColorConverter.ConvertFromString(hex); var b = new SolidColorBrush(c); b.Freeze(); return b; }
    private void Set(string v) { if (Normalize(v) is not { } n || n == value) return; value = n; Paint(); Changed?.Invoke(); }
    private void Paint() { current.Background = Brush(value); current.ToolTip = value; if (popup.IsOpen) SyncPicker(); }
    private void SyncPicker()
    {
        syncing = true;
        try { var c = (Color)ColorConverter.ConvertFromString(value); rgb[0].Value = c.R; rgb[1].Value = c.G; rgb[2].Value = c.B; hex.Text = value; }
        finally { syncing = false; }
    }
}

/// <summary>The caption styling panel of the clip window. 2.1.0 (item 39): SIMPLE by default: big look tiles (the ready-made looks plus Clean, Bold yellow and Boxed),
/// six named fonts each shown in its own face with 'More fonts...' for the fonts of this PC, one Size slider, one colour row and three on/off chips (Outline, Shadow, Box)
/// with good default looks. Every fine control sits under a collapsed 'More options' with short labels and tooltips. It only edits a <see cref="CaptionStyle"/>; the window
/// draws the result with the same renderer the export uses (the style model and the ASS writer are unchanged).
/// Rules: Reset puts back the look that was picked last (the first look when none was picked); picking a look never changes the saved styles; a value the person changed
/// under 'More options' is kept when another look is picked, every other value follows the look.</summary>
public sealed class CaptionStylePanel : StackPanel
{
    private CaptionStyle style = new();
    private bool loading;
    private readonly AppSettings? settings;
    private readonly Action? saveSettings;
    public event Action? StyleChanged;
    public CaptionStyle Style => style;
    /// <summary>The look the panel started from or that was picked last; Reset returns to it.</summary>
    public string CurrentLook { get; private set; } = CaptionStyle.PresetWhiteOutline;

    // controls (public so the tests can drive them like a person would)
    public ComboBox FontBox { get; } = new() { MinWidth = 220, IsEditable = false };
    public CheckBox BoldBox { get; } = new();
    public CheckBox ItalicBox { get; } = new();
    public CheckBox UpperBox { get; } = new();
    public CheckBox BoxOnBox { get; } = new();
    public Slider SizeSlider { get; } = new();
    public Slider OutlineSlider { get; } = new();
    public Slider ShadowBlurSlider { get; } = new();
    public Slider ShadowDistanceSlider { get; } = new();
    public Slider ShadowAngleSlider { get; } = new();
    public Slider ShadowOpacitySlider { get; } = new();
    public Slider BoxOpacitySlider { get; } = new();
    public Slider BoxRoundSlider { get; } = new();
    public Slider BoxPaddingSlider { get; } = new();
    public Slider LineWidthSlider { get; } = new();
    public Slider LetterSlider { get; } = new();
    public Slider LineSpaceSlider { get; } = new();
    public CaptionColorField TextColor { get; } = new(Loc.T("clip.cap.text_color"));
    public CaptionColorField OutlineColor { get; } = new(Loc.T("clip.cap.outline_color"));
    public CaptionColorField ShadowColor { get; } = new(Loc.T("clip.cap.shadow_color"));
    public CaptionColorField BoxColor { get; } = new(Loc.T("clip.cap.box_color"));
    public ComboBox MineBox { get; } = new() { MinWidth = 150 };
    public Button SaveButton { get; } = new();
    public Button ResetButton { get; } = new();
    public Button DeleteButton { get; } = new();
    public Button CenterButton { get; } = new();
    /// <summary>2.1.0: the simple controls: look tiles, font tiles, 'More fonts...', the three style chips and the 'More options' section.</summary>
    public IReadOnlyList<ToggleButton> LookChips { get; private set; } = Array.Empty<ToggleButton>();
    public IReadOnlyList<ToggleButton> FontTiles { get; private set; } = Array.Empty<ToggleButton>();
    public Button MoreFontsButton { get; } = new();
    public ToggleButton OutlineChip { get; } = new();
    public ToggleButton ShadowChip { get; } = new();
    public ToggleButton BoxChip { get; } = new();
    public Expander MoreOptions { get; } = new() { IsExpanded = false };
    private readonly Dictionary<Slider, TextBlock> readouts = new();
    private readonly StackPanel boxRows = new(), moreFontsRow = new() { Visibility = Visibility.Collapsed };
    /// <summary>The 'More options' values the person changed by hand (kept when another look is picked; cleared by Reset).</summary>
    private readonly HashSet<string> touched = new(StringComparer.Ordinal);
    private double outlineOn = 3, shadowDistanceOn = 3, shadowBlurOn = 2;
    /// <summary>Test seam: asks for the name of a style to save (default: a small window).</summary>
    public Func<string?>? NamePrompt { get; set; }

    /// <summary>Every look the panel offers: the five of the style model and three more simple ones, made of the same style values.</summary>
    public static readonly string[] LookNames = { CaptionStyle.PresetWhiteOutline, "clean", "bold_yellow", "boxed", CaptionStyle.PresetYellow, CaptionStyle.PresetDarkBox, CaptionStyle.PresetBlackBox, CaptionStyle.PresetGlow };
    public static CaptionStyle Look(string name) => name switch
    {
        "clean" => new CaptionStyle { Bold = false, OutlineWidth = 0, ShadowOpacity = 0.55, ShadowBlur = 3, ShadowDistance = 2 },
        "bold_yellow" => new CaptionStyle { TextColor = "#FFE600", Bold = true, Uppercase = true, Size = 7.5, OutlineWidth = 5 },
        "boxed" => new CaptionStyle { TextColor = "#111111", OutlineWidth = 0, ShadowDistance = 0, ShadowBlur = 0, BoxOn = true, BoxColor = "#FFFFFF", BoxOpacity = 0.95, BoxPadding = 12, BoxRound = 0.35 },
        _ => CaptionStyle.Preset(name)
    };

    public CaptionStylePanel(AppSettings? settings, Action? saveSettings, CaptionStyle? start)
    {
        this.settings = settings; this.saveSettings = saveSettings; style = (start ?? settings?.CaptionLast ?? new CaptionStyle()).Normalized();
        CurrentLook = LookNames.FirstOrDefault(n => style.SameAs(Look(n))) ?? CaptionStyle.PresetWhiteOutline;
        Build(); Load(style);
    }

    private TextBlock Label(string key, Thickness? margin = null) { var t = new TextBlock { Text = Loc.T(key), Margin = margin ?? new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center }; return t; }
    private static TextBlock Heading(string key) { var t = new TextBlock { Text = Loc.T(key), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 4) }; return t; }
    private static TextBlock SubHeading(string key) { var t = new TextBlock { Text = Loc.T(key), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 2) }; t.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); return t; }
    private StackPanel Row(params UIElement[] items) { var p = new WrapPanel { Margin = new Thickness(0, 2, 0, 2) }; foreach (var i in items) p.Children.Add(i); var host = new StackPanel(); host.Children.Add(p); return host; }
    private static void Tip(FrameworkElement e, string key) { e.ToolTip = Loc.T(key); }

    private Grid SliderRow(string key, Slider slider, double min, double max, double step, string format, string? tipKey = null, string? touchKey = null)
    {
        slider.Minimum = min; slider.Maximum = max; slider.TickFrequency = step; slider.IsSnapToTickEnabled = false; slider.SmallChange = step; slider.LargeChange = step * 5; slider.MinWidth = 160; slider.FlowDirection = FlowDirection.LeftToRight;
        System.Windows.Automation.AutomationProperties.SetName(slider, Loc.T(key));
        var readout = new TextBlock { Width = 44, TextAlignment = TextAlignment.Right, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, FlowDirection = FlowDirection.LeftToRight }; readout.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        readouts[slider] = readout;
        slider.ValueChanged += (_, _) => { readout.Text = slider.Value.ToString(format, System.Globalization.CultureInfo.InvariantCulture); if (!loading) { if (touchKey is not null) touched.Add(touchKey); Edited(); } };
        var grid = new Grid { Margin = new Thickness(0, 2, 0, 2) }; grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) }); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var label = Label(key); label.TextWrapping = TextWrapping.Wrap; grid.Children.Add(label); Grid.SetColumn(slider, 1); grid.Children.Add(slider); Grid.SetColumn(readout, 2); grid.Children.Add(readout);
        if (tipKey is not null) { label.ToolTip = Loc.T(tipKey); slider.ToolTip = Loc.T(tipKey); }
        return grid;
    }

    /// <summary>A look tile: a small dark picture with 'Aa' drawn in the look's colours, box and edge, and the look's name under it.</summary>
    private ToggleButton LookTile(string name)
    {
        var look = Look(name).Normalized();
        var sample = new TextBlock { Text = "Aa", FontSize = 22, FontWeight = look.Bold ? FontWeights.Bold : FontWeights.Normal, FontStyle = look.Italic ? FontStyles.Italic : FontStyles.Normal, Foreground = BrushOf(look.TextColor), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FlowDirection = FlowDirection.LeftToRight };
        if (look.OutlineWidth > 0) sample.Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = ColorOf(look.OutlineColor), ShadowDepth = 0, BlurRadius = Math.Min(6, 1 + look.OutlineWidth), Opacity = 1 };
        else if (look.ShadowOpacity > 0 && (look.ShadowDistance > 0 || look.ShadowBlur > 0)) sample.Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = ColorOf(look.ShadowColor), ShadowDepth = Math.Min(4, look.ShadowDistance / 2), BlurRadius = Math.Min(12, look.ShadowBlur * 1.5), Opacity = look.ShadowOpacity };
        var word = new Border { Child = sample, Padding = new Thickness(6, 0, 6, 0), CornerRadius = new CornerRadius(look.BoxRound * 8), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        if (look.BoxOn) { var b = BrushOf(look.BoxColor).Clone(); b.Opacity = look.BoxOpacity; word.Background = b; }
        var picture = new Border { Width = 92, Height = 52, CornerRadius = new CornerRadius(6), Child = word, Background = new LinearGradientBrush(Color.FromRgb(0x3A, 0x4A, 0x5C), Color.FromRgb(0x1C, 0x24, 0x2E), 90) };
        var caption = new TextBlock { Text = Loc.T("clip.cap.look." + name), TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 96, Margin = new Thickness(0, 4, 0, 0), FontSize = 11.5 };
        var stack = new StackPanel(); stack.Children.Add(picture); stack.Children.Add(caption);
        var tile = new ToggleButton { Content = stack, Tag = name, Padding = new Thickness(4), Margin = new Thickness(0, 0, 6, 6) };
        tile.SetResourceReference(FrameworkElement.StyleProperty, "ChoiceChip");
        tile.ToolTip = Loc.T("clip.cap.look." + name) + " - " + Loc.T("clip.cap.look_tip");
        System.Windows.Automation.AutomationProperties.SetName(tile, Loc.T("clip.cap.look." + name));
        tile.Click += (_, _) => PickLook(name);
        return tile;
    }

    private static Color ColorOf(string hex) { try { return (Color)ColorConverter.ConvertFromString(hex); } catch (FormatException) { return Colors.White; } }
    private static SolidColorBrush BrushOf(string hex) => new(ColorOf(hex));

    /// <summary>The WPF family of a font: a bundled font is read from the app's font folder, any other by its name.</summary>
    public static FontFamily FamilyOf(string family)
    {
        if (CaptionFonts.IsBundled(family) && CaptionFonts.Folder is { } folder)
        {
            try { return new FontFamily(new Uri(System.IO.Path.TrimEndingDirectorySeparator(folder) + System.IO.Path.DirectorySeparatorChar), "./#" + family); }
            catch (Exception ex) when (ex is UriFormatException or ArgumentException) { }
        }
        return new FontFamily(family);
    }

    private ToggleButton StyleChip(ToggleButton chip, string labelKey, string tipKey)
    {
        chip.Content = Loc.T(labelKey); chip.SetResourceReference(FrameworkElement.StyleProperty, "ChoiceChip"); Tip(chip, tipKey);
        System.Windows.Automation.AutomationProperties.SetName(chip, Loc.T(labelKey));
        chip.Click += (_, _) => { if (!loading) ChipChanged(chip); };
        return chip;
    }

    private void Build()
    {
        Children.Add(new TextBlock { Text = Loc.T("clip.cap.title"), FontWeight = FontWeights.SemiBold, FontSize = 15, Margin = new Thickness(0, 10, 0, 2) });
        // looks: big tiles
        Children.Add(Heading("clip.cap.looks"));
        var tiles = new WrapPanel(); var list = new List<ToggleButton>();
        foreach (var name in LookNames) { var tile = LookTile(name); list.Add(tile); tiles.Children.Add(tile); }
        LookChips = list; Children.Add(tiles);
        ResetButton.Content = Loc.T("clip.cap.reset"); ResetButton.ToolTip = Loc.T("clip.cap.reset_tip"); ResetButton.Margin = new Thickness(0, 0, 6, 0); ResetButton.Click += (_, _) => ResetToLook();

        // font: six named fonts in their own face, then 'More fonts...'
        Children.Add(Heading("clip.cap.font"));
        var fontRow = new WrapPanel(); var fontTiles = new List<ToggleButton>();
        foreach (var f in CaptionFonts.Families)
        {
            var text = new TextBlock { Text = f.Family, FontFamily = FamilyOf(f.Family), FontSize = 15, FlowDirection = FlowDirection.LeftToRight };
            var tile = new ToggleButton { Content = text, Tag = f.Family, Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 6, 6), ToolTip = f.Family + " (" + f.Note + ")" };
            tile.SetResourceReference(FrameworkElement.StyleProperty, "ChoiceChip");
            System.Windows.Automation.AutomationProperties.SetName(tile, f.Family);
            tile.Click += (_, _) => { if (!loading) { FontBox.SelectedItem = f.Family; } MarkFont(); };
            fontTiles.Add(tile); fontRow.Children.Add(tile);
        }
        FontTiles = fontTiles;
        MoreFontsButton.Content = Loc.T("clip.cap.more_fonts"); Tip(MoreFontsButton, "clip.cap.more_fonts_tip"); MoreFontsButton.Padding = new Thickness(10, 3, 10, 3); MoreFontsButton.Margin = new Thickness(0, 0, 6, 6); MoreFontsButton.VerticalAlignment = VerticalAlignment.Center;
        MoreFontsButton.Click += (_, _) => { moreFontsRow.Visibility = Visibility.Visible; FontBox.Focus(); FontBox.IsDropDownOpen = true; };
        fontRow.Children.Add(MoreFontsButton);
        Children.Add(fontRow);
        FontBox.SelectionChanged += (_, _) => { if (!loading && FontBox.SelectedItem is string) Edited(); MarkFont(); };
        FontBox.ToolTip = Loc.T("clip.cap.more_fonts_tip"); System.Windows.Automation.AutomationProperties.SetName(FontBox, Loc.T("clip.cap.font"));
        foreach (var f in FontNames()) FontBox.Items.Add(f);
        moreFontsRow.Children.Add(FontBox); moreFontsRow.Margin = new Thickness(0, 0, 0, 6);
        Children.Add(moreFontsRow);

        // one size slider, one colour row, three style chips
        Children.Add(SliderRow("clip.cap.size", SizeSlider, 2, 16, 0.1, "0.0", "clip.cap.tip.size"));
        Children.Add(Row(Label("clip.cap.text_color"), TextColor));
        TextColor.Changed += () => { if (!loading) Edited(); };
        var chipRow = new WrapPanel { Margin = new Thickness(0, 4, 0, 2) };
        chipRow.Children.Add(Label("clip.cap.style_row"));
        chipRow.Children.Add(StyleChip(OutlineChip, "clip.cap.outline", "clip.cap.tip.outline_chip"));
        chipRow.Children.Add(StyleChip(ShadowChip, "clip.cap.shadow", "clip.cap.tip.shadow_chip"));
        chipRow.Children.Add(StyleChip(BoxChip, "clip.cap.chip.box", "clip.cap.tip.box_chip"));
        Children.Add(chipRow);

        // my styles, reset, centre
        MineBox.ToolTip = Loc.T("clip.cap.mine"); System.Windows.Automation.AutomationProperties.SetName(MineBox, Loc.T("clip.cap.mine"));
        MineBox.SelectionChanged += (_, _) => { if (!loading && MineBox.SelectedItem is SavedCaptionStyle saved) { touched.Clear(); Apply(saved.Style); } };
        MineBox.DisplayMemberPath = nameof(SavedCaptionStyle.Name);
        SaveButton.Content = Loc.T("clip.cap.save"); SaveButton.ToolTip = Loc.T("clip.cap.save_tip"); SaveButton.Margin = new Thickness(8, 0, 6, 0); SaveButton.Click += (_, _) => SaveCurrent();
        DeleteButton.Content = Loc.T("clip.cap.delete"); DeleteButton.ToolTip = Loc.T("clip.cap.delete_tip"); DeleteButton.Click += (_, _) => DeleteSelected();
        foreach (var b in new[] { SaveButton, ResetButton, DeleteButton }) { if (b == SaveButton) b.ClearValue(FrameworkElement.StyleProperty); b.Padding = new Thickness(10, 3, 10, 3); }
        CenterButton.Content = Loc.T("clip.btn.center"); CenterButton.ToolTip = Loc.T("clip.cap.center_tip"); CenterButton.Padding = new Thickness(10, 3, 10, 3); CenterButton.Margin = new Thickness(0, 0, 6, 0);
        var mineRow = new WrapPanel { Margin = new Thickness(0, 6, 0, 2) }; mineRow.Children.Add(ResetButton); mineRow.Children.Add(CenterButton); mineRow.Children.Add(Label("clip.cap.mine", new Thickness(8, 0, 8, 0))); mineRow.Children.Add(MineBox); mineRow.Children.Add(SaveButton); mineRow.Children.Add(DeleteButton);
        Children.Add(mineRow);

        // everything else: collapsed
        var more = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
        BoldBox.Content = Loc.T("clip.cap.bold"); ItalicBox.Content = Loc.T("clip.cap.italic"); UpperBox.Content = Loc.T("clip.cap.upper");
        Tip(BoldBox, "clip.cap.tip.bold"); Tip(ItalicBox, "clip.cap.tip.italic"); Tip(UpperBox, "clip.cap.tip.upper");
        foreach (var (c, key) in new[] { (BoldBox, "bold"), (ItalicBox, "italic"), (UpperBox, "upper") }) { c.Margin = new Thickness(0, 0, 12, 0); c.VerticalAlignment = VerticalAlignment.Center; c.SetResourceReference(Control.ForegroundProperty, "InkBrush"); c.Checked += (_, _) => { if (!loading) { touched.Add(key); Edited(); } }; c.Unchecked += (_, _) => { if (!loading) { touched.Add(key); Edited(); } }; }
        more.Children.Add(Row(BoldBox, ItalicBox, UpperBox));
        more.Children.Add(SubHeading("clip.cap.outline"));
        more.Children.Add(Row(Label("clip.cap.outline_color"), OutlineColor)); OutlineColor.Changed += () => { if (!loading) { touched.Add("outline_color"); Edited(); } };
        more.Children.Add(SliderRow("clip.cap.outline_width", OutlineSlider, 0, 12, 0.5, "0.0", "clip.cap.tip.outline_width", "outline_width"));
        more.Children.Add(SubHeading("clip.cap.shadow"));
        more.Children.Add(Row(Label("clip.cap.shadow_color"), ShadowColor)); ShadowColor.Changed += () => { if (!loading) { touched.Add("shadow_color"); Edited(); } };
        more.Children.Add(SliderRow("clip.cap.shadow_opacity", ShadowOpacitySlider, 0, 1, 0.05, "0.00", "clip.cap.tip.shadow_opacity", "shadow_opacity"));
        more.Children.Add(SliderRow("clip.cap.shadow_blur", ShadowBlurSlider, 0, 12, 0.5, "0.0", "clip.cap.tip.shadow_blur", "shadow_blur"));
        more.Children.Add(SliderRow("clip.cap.shadow_distance", ShadowDistanceSlider, 0, 24, 0.5, "0.0", "clip.cap.tip.shadow_distance", "shadow_distance"));
        more.Children.Add(SliderRow("clip.cap.shadow_angle", ShadowAngleSlider, 0, 360, 5, "0", "clip.cap.tip.shadow_angle", "shadow_angle"));
        more.Children.Add(SubHeading("clip.cap.box"));
        BoxOnBox.Content = Loc.T("clip.cap.box_on"); BoxOnBox.SetResourceReference(Control.ForegroundProperty, "InkBrush"); BoxOnBox.Checked += (_, _) => { if (!loading) Edited(); }; BoxOnBox.Unchecked += (_, _) => { if (!loading) Edited(); };
        more.Children.Add(BoxOnBox);
        boxRows.Children.Add(Row(Label("clip.cap.box_color"), BoxColor)); BoxColor.Changed += () => { if (!loading) { touched.Add("box_color"); Edited(); } };
        boxRows.Children.Add(SliderRow("clip.cap.box_opacity", BoxOpacitySlider, 0, 1, 0.05, "0.00", "clip.cap.tip.box_opacity", "box_opacity"));
        boxRows.Children.Add(SliderRow("clip.cap.box_round", BoxRoundSlider, 0, 1, 0.05, "0.00", "clip.cap.tip.box_round", "box_round"));
        boxRows.Children.Add(SliderRow("clip.cap.box_padding", BoxPaddingSlider, 0, 40, 1, "0", "clip.cap.tip.box_padding", "box_padding"));
        more.Children.Add(boxRows);
        more.Children.Add(SubHeading("clip.cap.layout"));
        more.Children.Add(SliderRow("clip.cap.line_width", LineWidthSlider, 30, 100, 1, "0", "clip.cap.tip.line_width", "line_width"));
        more.Children.Add(SliderRow("clip.cap.letter_spacing", LetterSlider, -3, 20, 0.5, "0.0", "clip.cap.tip.letter_spacing", "letter_spacing"));
        more.Children.Add(SliderRow("clip.cap.line_spacing", LineSpaceSlider, 0.7, 2, 0.05, "0.00", "clip.cap.tip.line_spacing", "line_spacing"));
        MoreOptions.Header = Loc.T("add.expander.more_options"); MoreOptions.Content = more; MoreOptions.Margin = new Thickness(0, 8, 0, 0);
        System.Windows.Automation.AutomationProperties.SetName(MoreOptions, Loc.T("add.expander.more_options"));
        Children.Add(MoreOptions);
    }

    private static IEnumerable<string> FontNames()
    {
        var names = new List<string>(CaptionFonts.Families.Select(f => f.Family));
        try
        {
            var english = System.Windows.Markup.XmlLanguage.GetLanguage("en-us");
            foreach (var family in Fonts.SystemFontFamilies)
            {
                var name = family.FamilyNames.TryGetValue(english, out var n) ? n : family.Source;
                if (name.Length is > 0 and <= 64 && !name.StartsWith('@') && !names.Contains(name, StringComparer.OrdinalIgnoreCase) && new CaptionStyle { Font = name }.Normalized().Font == name) names.Add(name);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.IO.IOException) { }
        var bundled = CaptionFonts.Families.Length;
        return names.Take(bundled).Concat(names.Skip(bundled).OrderBy(x => x, StringComparer.OrdinalIgnoreCase));
    }

    public void ReloadSaved()
    {
        loading = true; try { MineBox.ItemsSource = null; MineBox.ItemsSource = settings?.CaptionStyles.ToList(); } finally { loading = false; }
        DeleteButton.IsEnabled = MineBox.SelectedItem is not null; MineBox.IsEnabled = settings?.CaptionStyles.Count > 0;
    }

    /// <summary>Shows a style in every control without telling anyone (the controls change, <see cref="StyleChanged"/> is raised once by the caller).</summary>
    private void Load(CaptionStyle s)
    {
        loading = true;
        try
        {
            s = s.Normalized(); style = s;
            if (!FontBox.Items.Contains(s.Font)) FontBox.Items.Insert(CaptionFonts.Families.Length, s.Font);
            FontBox.SelectedItem = s.Font; BoldBox.IsChecked = s.Bold; ItalicBox.IsChecked = s.Italic; UpperBox.IsChecked = s.Uppercase; SizeSlider.Value = s.Size; TextColor.Value = s.TextColor;
            OutlineColor.Value = s.OutlineColor; OutlineSlider.Value = s.OutlineWidth; ShadowColor.Value = s.ShadowColor; ShadowOpacitySlider.Value = s.ShadowOpacity; ShadowBlurSlider.Value = s.ShadowBlur; ShadowDistanceSlider.Value = s.ShadowDistance; ShadowAngleSlider.Value = s.ShadowAngle;
            BoxOnBox.IsChecked = s.BoxOn; BoxColor.Value = s.BoxColor; BoxOpacitySlider.Value = s.BoxOpacity; BoxRoundSlider.Value = s.BoxRound; BoxPaddingSlider.Value = s.BoxPadding;
            LineWidthSlider.Value = s.LineWidth; LetterSlider.Value = s.LetterSpacing; LineSpaceSlider.Value = s.LineSpacing;
            foreach (var kv in readouts) kv.Value.Text = kv.Key.Value.ToString(kv.Key.Maximum <= 1 ? "0.00" : kv.Key.Maximum <= 16 ? "0.0" : "0", System.Globalization.CultureInfo.InvariantCulture);
            boxRows.IsEnabled = s.BoxOn; boxRows.Opacity = s.BoxOn ? 1 : 0.5;
            RememberOnValues(s); MarkLook(); MarkFont(); MarkChips();
        }
        finally { loading = false; }
        ReloadSaved();
    }

    /// <summary>Puts a whole style into the panel (a saved style, or a style from the window) and tells the window.</summary>
    public void Apply(CaptionStyle s) { Load(s); StyleChanged?.Invoke(); }

    /// <summary>Picks a ready-made look: its values replace the current ones, except the font the person chose and the 'More options' values they changed by hand. The saved styles are not touched.</summary>
    public void PickLook(string name)
    {
        if (!LookNames.Contains(name)) return;
        var current = style; var look = Look(name);
        var merged = look.With(b =>
        {
            b = b.Font(current.Font);
            if (touched.Contains("bold")) b = b.Bold(current.Bold);
            if (touched.Contains("italic")) b = b.Italic(current.Italic);
            if (touched.Contains("upper")) b = b.Uppercase(current.Uppercase);
            if (touched.Contains("outline_color")) b = b.OutlineColor(current.OutlineColor);
            if (touched.Contains("outline_width")) b = b.OutlineWidth(current.OutlineWidth);
            if (touched.Contains("shadow_color")) b = b.ShadowColor(current.ShadowColor);
            if (touched.Contains("shadow_opacity")) b = b.ShadowOpacity(current.ShadowOpacity);
            if (touched.Contains("shadow_blur")) b = b.ShadowBlur(current.ShadowBlur);
            if (touched.Contains("shadow_distance")) b = b.ShadowDistance(current.ShadowDistance);
            if (touched.Contains("shadow_angle")) b = b.ShadowAngle(current.ShadowAngle);
            if (touched.Contains("box_color")) b = b.BoxColor(current.BoxColor);
            if (touched.Contains("box_opacity")) b = b.BoxOpacity(current.BoxOpacity);
            if (touched.Contains("box_round")) b = b.BoxRound(current.BoxRound);
            if (touched.Contains("box_padding")) b = b.BoxPadding(current.BoxPadding);
            if (touched.Contains("line_width")) b = b.LineWidth(current.LineWidth);
            if (touched.Contains("letter_spacing")) b = b.LetterSpacing(current.LetterSpacing);
            if (touched.Contains("line_spacing")) b = b.LineSpacing(current.LineSpacing);
            return b;
        });
        CurrentLook = name;
        Apply(merged);
    }

    /// <summary>Reset: exactly the look picked last (with its own font), and the hand-changed 'More options' values are forgotten.</summary>
    public void ResetToLook() { touched.Clear(); Apply(Look(CurrentLook)); }

    /// <summary>The three on/off chips: Outline and Shadow switch the edge and the shadow on with the last width used (or a good default) and off by setting them to zero; Box is the background box.</summary>
    private void ChipChanged(ToggleButton chip)
    {
        bool on = chip.IsChecked == true;
        loading = true;
        try
        {
            if (chip == OutlineChip)
            {
                if (on) OutlineSlider.Value = outlineOn > 0 ? outlineOn : 3;
                else { if (OutlineSlider.Value > 0) outlineOn = OutlineSlider.Value; OutlineSlider.Value = 0; }
            }
            else if (chip == ShadowChip)
            {
                if (on) { ShadowDistanceSlider.Value = shadowDistanceOn > 0 ? shadowDistanceOn : 3; ShadowBlurSlider.Value = shadowBlurOn > 0 ? shadowBlurOn : 2; if (ShadowOpacitySlider.Value <= 0.05) ShadowOpacitySlider.Value = 0.6; }
                else { if (ShadowDistanceSlider.Value > 0) shadowDistanceOn = ShadowDistanceSlider.Value; if (ShadowBlurSlider.Value > 0) shadowBlurOn = ShadowBlurSlider.Value; ShadowDistanceSlider.Value = 0; ShadowBlurSlider.Value = 0; }
            }
            else if (chip == BoxChip) BoxOnBox.IsChecked = on;
        }
        finally { loading = false; }
        Edited();
    }

    private static bool HasShadow(CaptionStyle s) => s.ShadowOpacity > 0 && (s.ShadowDistance > 0 || s.ShadowBlur > 0);
    private void RememberOnValues(CaptionStyle s)
    {
        if (s.OutlineWidth > 0) outlineOn = s.OutlineWidth;
        if (s.ShadowDistance > 0) shadowDistanceOn = s.ShadowDistance;
        if (s.ShadowBlur > 0) shadowBlurOn = s.ShadowBlur;
    }
    private void MarkChips()
    {
        bool was = loading; loading = true;
        try { OutlineChip.IsChecked = style.OutlineWidth > 0; ShadowChip.IsChecked = HasShadow(style); BoxChip.IsChecked = style.BoxOn; }
        finally { loading = was; }
    }
    private void MarkFont() { foreach (var tile in FontTiles) tile.IsChecked = string.Equals((string)tile.Tag, style.Font, StringComparison.OrdinalIgnoreCase); }

    private void Edited()
    {
        style = new CaptionStyle
        {
            Font = FontBox.SelectedItem as string ?? CaptionStyle.DefaultFont, Bold = BoldBox.IsChecked == true, Italic = ItalicBox.IsChecked == true, Uppercase = UpperBox.IsChecked == true, Size = SizeSlider.Value, TextColor = TextColor.Value,
            OutlineColor = OutlineColor.Value, OutlineWidth = OutlineSlider.Value, ShadowColor = ShadowColor.Value, ShadowOpacity = ShadowOpacitySlider.Value, ShadowBlur = ShadowBlurSlider.Value, ShadowDistance = ShadowDistanceSlider.Value, ShadowAngle = ShadowAngleSlider.Value,
            BoxOn = BoxOnBox.IsChecked == true, BoxColor = BoxColor.Value, BoxOpacity = BoxOpacitySlider.Value, BoxRound = BoxRoundSlider.Value, BoxPadding = BoxPaddingSlider.Value, LineWidth = LineWidthSlider.Value, LetterSpacing = LetterSlider.Value, LineSpacing = LineSpaceSlider.Value
        }.Normalized();
        boxRows.IsEnabled = style.BoxOn; boxRows.Opacity = style.BoxOn ? 1 : 0.5;
        RememberOnValues(style); MarkLook(); MarkFont(); MarkChips(); StyleChanged?.Invoke();
    }

    /// <summary>The tile of the look the style is based on stays marked while the person fine-tunes it.</summary>
    private void MarkLook() { foreach (var chip in LookChips) chip.IsChecked = (string)chip.Tag == CurrentLook; }

    private void SaveCurrent()
    {
        if (settings is null) return;
        var name = (NamePrompt ?? PromptForName)()?.Trim(); if (string.IsNullOrEmpty(name) || name.Length > SavedCaptionStyle.MaxName) return;
        var list = settings.CaptionStyles.Where(s => !s.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
        if (list.Count >= SavedCaptionStyle.MaxStyles) list.RemoveAt(0);
        list.Add(new SavedCaptionStyle { Name = name, Style = style }); settings.CaptionStyles = SavedCaptionStyle.Clean(list); saveSettings?.Invoke(); ReloadSaved();
        loading = true; try { MineBox.SelectedItem = settings.CaptionStyles.FirstOrDefault(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase)); } finally { loading = false; }
        DeleteButton.IsEnabled = MineBox.SelectedItem is not null;
    }
    private void DeleteSelected()
    {
        if (settings is null || MineBox.SelectedItem is not SavedCaptionStyle sel) return;
        settings.CaptionStyles = SavedCaptionStyle.Clean(settings.CaptionStyles.Where(s => s.Name != sel.Name)); saveSettings?.Invoke(); ReloadSaved();
    }
    private string? PromptForName()
    {
        var window = new TextPromptWindow(Loc.T("clip.cap.save"), Loc.T("clip.cap.save_name"), "", t => string.IsNullOrWhiteSpace(t) || t.Trim().Length > SavedCaptionStyle.MaxName ? Loc.T("clip.cap.save_name_bad") : null) { Owner = Window.GetWindow(this) };
        return window.ShowDialog() == true ? window.Value : null;
    }
}
