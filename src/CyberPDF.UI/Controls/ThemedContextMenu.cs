using CyberPDF.Common.I18n;
using CyberPDF.Common.Shell;
using CyberPDF.UI.Theming;

namespace CyberPDF.UI.Controls;

internal enum MenuRowKind
{
    Command,
    Header,
    Section,
    Status,
}

/// <summary>One row in a themed context menu.</summary>
public sealed class ContextMenuItem
{
    public ContextMenuItem(
        string text,
        Action? action,
        IconKind icon = IconKind.None,
        bool enabled = true,
        Color? swatchColor = null,
        IReadOnlyList<ContextMenuItem>? children = null,
        bool danger = false)
        : this(text, action, icon, enabled, swatchColor, children, MenuRowKind.Command, false, danger)
    {
    }

    private ContextMenuItem(
        string text,
        Action? action,
        IconKind icon,
        bool enabled,
        Color? swatchColor,
        IReadOnlyList<ContextMenuItem>? children,
        MenuRowKind kind,
        bool statusActive,
        bool danger = false)
    {
        Text = text;
        Action = action;
        Icon = icon;
        Enabled = enabled;
        SwatchColor = swatchColor;
        Children = children;
        Kind = kind;
        StatusActive = statusActive;
        Danger = danger;
    }

    public string Text { get; }

    public Action? Action { get; }

    public IconKind Icon { get; }

    public bool Enabled { get; }

    public Color? SwatchColor { get; }

    public IReadOnlyList<ContextMenuItem>? Children { get; }

    internal MenuRowKind Kind { get; }

    internal bool StatusActive { get; }

    internal bool Danger { get; }

    /// <summary>A separator row.</summary>
    public static ContextMenuItem Separator() => new(string.Empty, null);

    /// <summary>An uppercase, non-interactive group caption.</summary>
    public static ContextMenuItem Section(string text) => new(text, null, IconKind.None, false, null, null, MenuRowKind.Section, false);

    /// <summary>A read-only status line with a state dot.</summary>
    public static ContextMenuItem Status(string text, bool active) => new(text, null, IconKind.None, false, null, null, MenuRowKind.Status, active);

    /// <summary>The version header; normally opens the About dialog.</summary>
    public static ContextMenuItem Header(string text, Action? action = null) => new(text, action, IconKind.Gem, true, null, null, MenuRowKind.Header, false);

    /// <summary>A destructive command, painted with the theme's danger ink.</summary>
    public static ContextMenuItem DangerItem(string text, Action? action, IconKind icon)
        => new(text, action, icon, true, null, null, MenuRowKind.Command, false, true);
}

/// <summary>
/// A context menu painted with the app's own palette. WinForms' native menu is
/// drawn by Windows and ignores the theme, which is why every surface in the
/// suite uses a custom one: the page (Copy, Select all) and every editable text
/// field (Undo, Redo, Cut, Copy, Paste, Select all, Delete).
/// </summary>
public sealed class ThemedContextMenu : ContextMenuStrip
{
    internal const int TrayMinimumWidth = 400;

    private readonly bool _tray;

    public ThemedContextMenu(bool tray = false)
    {
        _tray = tray;
        Renderer = new ThemedRenderer(tray);
        BackColor = Theme.TraySurface;
        ForeColor = Theme.Text;
        Font = new Font("Segoe UI", tray ? 10f : 9f, FontStyle.Regular, GraphicsUnit.Point);
        ShowImageMargin = true;
        ShowCheckMargin = false;
        Padding = tray ? new Padding(10) : new Padding(6);
        DropShadowEnabled = true;
        if (tray)
        {
            MinimumSize = new Size(TrayMinimumWidth, 0);
        }
    }

    /// <summary>
    /// Builds a menu from items. Disabled rows stay visible, which is what the
    /// suite expects: the user sees the action exists but cannot apply yet.
    /// </summary>
    public static ThemedContextMenu Create(params ContextMenuItem[] items)
        => CreateMenu(items, tray: false);

    /// <summary>
    /// Builds the tray flyout with its own card metrics. Text-field and button
    /// menus keep the compact <see cref="Create"/> rendering.
    /// </summary>
    public static ThemedContextMenu CreateTray(params ContextMenuItem[] items)
        => CreateMenu(items, tray: true);

    private static ThemedContextMenu CreateMenu(ContextMenuItem[] items, bool tray)
    {
        var menu = new ThemedContextMenu(tray);
        PopulateItems(menu.Items, items, (ThemedRenderer)menu.Renderer, menu.Font, tray);
        return menu;
    }

    /// <summary>Re-applies the palette to an open tray flyout and its submenus.</summary>
    internal static void ApplyTrayTheme(ToolStripDropDownMenu menu)
    {
        menu.BackColor = Theme.TraySurface;
        menu.ForeColor = Theme.Text;
        foreach (ToolStripItem item in menu.Items)
        {
            var danger = item.Tag is MenuItemVisual { Danger: true };
            item.ForeColor = danger ? Theme.DangerHover : item.Enabled ? Theme.Text : Theme.TextMuted;
            if (item is ToolStripMenuItem { DropDown: ToolStripDropDownMenu subMenu })
            {
                ApplyTrayTheme(subMenu);
            }
        }
        menu.Invalidate();
    }

    private static void PopulateItems(
        ToolStripItemCollection target,
        IEnumerable<ContextMenuItem> items,
        ThemedRenderer renderer,
        Font font,
        bool tray)
    {
        foreach (var item in items)
        {
            if (item.Action is null && item.Children is null && string.IsNullOrEmpty(item.Text))
            {
                var separator = new ToolStripSeparator();
                if (tray)
                {
                    separator.AutoSize = false;
                    separator.Height = 14;
                }
                target.Add(separator);
                continue;
            }

            var entry = new ToolStripMenuItem(item.Text)
            {
                Enabled = item.Enabled,
                ForeColor = item.Danger ? Theme.DangerHover : item.Enabled ? Theme.Text : Theme.TextMuted,
                Tag = new MenuItemVisual(item.Icon, item.SwatchColor, item.Kind, item.StatusActive, item.Danger),
            };
            if (tray)
            {
                entry.AutoSize = false;
                entry.Height = 34;
                entry.Font = new Font(font.FontFamily, 10f, FontStyle.Bold, GraphicsUnit.Point);
            }
            if (item.Action is { } action)
            {
                entry.Click += (_, _) => action();
            }
            if (item.Children is { Count: > 0 } children)
            {
                if (entry.DropDown is ToolStripDropDownMenu subMenu)
                {
                    subMenu.Renderer = renderer;
                    subMenu.BackColor = Theme.TraySurface;
                    subMenu.ForeColor = Theme.Text;
                    subMenu.Font = font;
                    subMenu.ShowImageMargin = true;
                    subMenu.ShowCheckMargin = false;
                    subMenu.Padding = tray ? new Padding(10) : new Padding(4);
                    subMenu.DropShadowEnabled = true;
                    if (tray)
                    {
                        subMenu.MinimumSize = new Size(TrayMinimumWidth, 0);
                    }
                }
                PopulateItems(entry.DropDownItems, children, renderer, font, tray);
            }
            target.Add(entry);
        }
    }

    internal sealed record MenuItemVisual(
        IconKind Icon,
        Color? SwatchColor,
        MenuRowKind Kind = MenuRowKind.Command,
        bool StatusActive = false,
        bool Danger = false);

    /// <summary>
    /// Renders every row and its vector icon with the theme palette instead of
    /// system colors, so the menu matches the app in all three themes.
    /// </summary>
    private sealed class ThemedRenderer : ToolStripProfessionalRenderer
    {
        private const TextFormatFlags TextFlags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;

        private readonly bool _tray;

        public ThemedRenderer(bool tray) : base(new ThemedColors())
        {
            RoundedEdges = false;
            _tray = tray;
        }

        private int CardRadius => _tray ? 14 : 10;

        private int GlowAlpha => _tray ? 70 : 40;

        private float GlowWidth => _tray ? 4f : 3f;

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            var g = e.Graphics;
            ThemePainter.PrepareHighQuality(g);
            var inset = _tray ? 3 : 2;
            var bounds = new Rectangle(
                inset,
                _tray ? 2 : 1,
                Math.Max(0, e.Item.Width - inset * 2),
                Math.Max(0, e.Item.Height - (_tray ? 4 : 2)));
            var visual = e.Item.Tag as MenuItemVisual;

            if (visual?.Kind is MenuRowKind.Section)
            {
                DrawSectionLabel(g, e.Item.Text ?? string.Empty, e.Item.Font, e.Item.Height, _tray);
                return;
            }
            if (visual?.Kind is MenuRowKind.Status)
            {
                DrawStatus(g, e.Item.Text ?? string.Empty, visual.StatusActive, e.Item.Font, e.Item.Width, e.Item.Height, _tray);
                return;
            }

            var highlighted = e.Item.Enabled && (e.Item.Pressed || e.Item.Selected);
            if (highlighted)
            {
                var fill = _tray && visual is { Danger: true }
                    ? Color.FromArgb(40, Theme.DangerHover)
                    : e.Item.Pressed ? Theme.Pressed : Theme.Hover;
                var rowRadius = _tray ? 8 : 6;
                ThemePainter.FillRounded(g, bounds, rowRadius, fill);
                ThemePainter.DrawRounded(g, bounds, rowRadius, Color.FromArgb(60, Theme.Accent), 1f);
            }

            if (visual?.Kind is MenuRowKind.Header)
            {
                DrawHeader(g, e.Item.Text ?? string.Empty, e.Item.Font, e.Item.Height, _tray);
                return;
            }

            if (visual is not null)
            {
                DrawRowIcon(g, visual, e.Item.Height, highlighted, e.Item.Enabled);
            }
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            // The card rows own their typography; only commands use the native
            // text rectangle, which already accounts for the icon margin.
            if (e.Item.Tag is MenuItemVisual { Kind: MenuRowKind.Command } visual)
            {
                e.TextColor = visual.Danger ? Theme.DangerHover : e.Item.Enabled ? Theme.Text : Theme.TextMuted;
                if (_tray)
                {
                    // WinForms' native margin is sized for the compact glyphs;
                    // shift the label past the larger tray icon tile ourselves.
                    const int textX = 38;
                    var reserved = e.Item is ToolStripMenuItem { HasDropDownItems: true } ? 24 : 12;
                    var rect = e.TextRectangle;
                    e.TextRectangle = new Rectangle(
                        textX, rect.Y,
                        Math.Max(0, e.Item.Width - textX - reserved), rect.Height);
                }
                base.OnRenderItemText(e);
            }
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            var highlighted = e.Item?.Selected == true || e.Item?.Pressed == true;
            e.ArrowColor = highlighted ? Theme.Accent : Theme.TextMuted;
            base.OnRenderArrow(e);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            var y = e.Item.Height / 2;
            var inset = _tray ? 18 : 12;
            using var pen = new Pen(Theme.Border);
            e.Graphics.DrawLine(pen, inset, y, Math.Max(inset, e.Item.Width - inset), y);
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            var g = e.Graphics;
            ThemePainter.PrepareHighQuality(g);
            var bounds = new Rectangle(0, 0, Math.Max(0, e.AffectedBounds.Width - 1), Math.Max(0, e.AffectedBounds.Height - 1));
            ThemePainter.FillRounded(g, bounds, CardRadius, Theme.TraySurface);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            var g = e.Graphics;
            ThemePainter.PrepareHighQuality(g);
            var width = Math.Max(0, e.ToolStrip.Width - 1);
            var height = Math.Max(0, e.ToolStrip.Height - 1);
            if (width < 2 || height < 2)
            {
                return;
            }
            var bounds = new Rectangle(0, 0, width, height);
            // Soft accent halo, then the card's own outline: the web menu uses
            // the same border/glow pair on its rounded card.
            var glowInset = _tray ? 2 : 1;
            ThemePainter.DrawRounded(
                g, Rectangle.Inflate(bounds, glowInset, glowInset), CardRadius + 1,
                Color.FromArgb(GlowAlpha, Theme.Accent), GlowWidth);
            ThemePainter.DrawRounded(g, bounds, CardRadius, Theme.BorderStrong);
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
        {
            // No separate margin strip: the whole menu shares one card surface.
        }

        private void DrawRowIcon(Graphics g, MenuItemVisual visual, int height, bool highlighted, bool enabled)
        {
            var iconSize = _tray ? Math.Clamp(height - 14, 14, 20) : Math.Clamp(height - 10, 12, 16);
            var tile = new Rectangle(
                _tray ? 8 : 6,
                Math.Max(0, (height - iconSize - 4) / 2),
                iconSize + 4,
                iconSize + 4);
            if ((visual.Icon != IconKind.None || visual.SwatchColor is not null) && highlighted)
            {
                ThemePainter.FillRounded(g, tile, _tray ? 6 : 4, Color.FromArgb(44, Theme.Accent));
            }
            var iconRect = Rectangle.Inflate(tile, -2, -2);

            if (visual.SwatchColor is { } swatch)
            {
                var diameter = _tray ? 12 : 10;
                var dotRect = new Rectangle(
                    iconRect.X + (iconRect.Width - diameter) / 2,
                    iconRect.Y + (iconRect.Height - diameter) / 2,
                    diameter,
                    diameter);
                using var dotBrush = new SolidBrush(Color.FromArgb(255, swatch.R, swatch.G, swatch.B));
                using var dotBorder = new Pen(Theme.BorderStrong, 1f);
                g.FillEllipse(dotBrush, dotRect);
                g.DrawEllipse(dotBorder, dotRect);
                if (visual.Icon == IconKind.Check)
                {
                    using var accentPen = new Pen(Theme.Accent, 1.5f);
                    g.DrawEllipse(accentPen, Rectangle.Inflate(dotRect, 2, 2));
                }
            }
            else if (visual.Icon != IconKind.None)
            {
                var ink = visual.Danger ? Theme.DangerHover
                    : highlighted ? Theme.Accent
                    : enabled ? Theme.Text : Theme.TextMuted;
                Icons.Draw(g, visual.Icon, iconRect, ink, _tray ? 1.7f : 1.45f);
            }
        }

        private static void DrawHeader(Graphics g, string text, Font baseFont, int height, bool tray)
        {
            var tileSize = tray ? 26 : 20;
            var tileInset = tray ? 7 : 5;
            var tile = new Rectangle(8, Math.Max(0, (height - tileSize) / 2), tileSize, tileSize);
            ThemePainter.FillRounded(g, tile, tray ? 7 : 5, Color.FromArgb(40, Theme.Accent));
            Icons.Draw(g, IconKind.Gem, Rectangle.Inflate(tile, -tileInset, -tileInset), Theme.Accent, tray ? 2f : 1.6f);

            var (name, version) = TrayMenuText.SplitVersionHeader(text);
            using var nameFont = new Font(baseFont.FontFamily, tray ? 12f : 9.5f, FontStyle.Bold, GraphicsUnit.Point);
            var nameWidth = TextRenderer.MeasureText(g, name, nameFont, Size.Empty, TextFlags).Width + 4;
            var textX = tile.Right + (tray ? 10 : 8);
            TextRenderer.DrawText(g, name, nameFont, new Rectangle(textX, 0, nameWidth, height), Theme.Text, TextFlags);
            if (version.Length > 0)
            {
                using var versionFont = tray
                    ? new Font(baseFont.FontFamily, 9.5f, FontStyle.Regular, GraphicsUnit.Point)
                    : null;
                TextRenderer.DrawText(
                    g, version, versionFont ?? baseFont,
                    new Rectangle(textX + nameWidth, 0, tray ? 180 : 160, height),
                    Theme.TextMuted, TextFlags);
            }
        }

        private static void DrawSectionLabel(Graphics g, string text, Font baseFont, int height, bool tray)
        {
            using var font = new Font(baseFont.FontFamily, tray ? 9.5f : 8.5f, FontStyle.Bold, GraphicsUnit.Point);
            var label = TrayMenuText.SectionLabel(text);
            var width = TextRenderer.MeasureText(g, label, font, Size.Empty, TextFlags).Width + 4;
            TextRenderer.DrawText(g, label, font, new Rectangle(tray ? 14 : 12, 0, width, height), Theme.Accent, TextFlags);
        }

        private static void DrawStatus(Graphics g, string text, bool active, Font baseFont, int width, int height, bool tray)
        {
            var diameter = tray ? 10 : 8;
            var x = tray ? 14 : 12;
            var dot = new Rectangle(x, Math.Max(0, (height - diameter) / 2), diameter, diameter);
            // The tray dot is the one status signal in the flyout: keep the
            // accent and its glow in both the visible and hidden states.
            var ink = tray || active ? Theme.Accent : Theme.TextMuted;
            using var glow = new SolidBrush(Color.FromArgb(tray ? 80 : 45, ink));
            g.FillEllipse(glow, Rectangle.Inflate(dot, tray ? 4 : 3, tray ? 4 : 3));
            using var brush = new SolidBrush(ink);
            g.FillEllipse(brush, dot);
            using var font = tray
                ? new Font(baseFont.FontFamily, 9.5f, FontStyle.Regular, GraphicsUnit.Point)
                : null;
            var textX = x + (tray ? 22 : 18);
            TextRenderer.DrawText(
                g, text, font ?? baseFont,
                new Rectangle(textX, 0, Math.Max(0, width - textX - (tray ? 12 : 10)), height),
                Theme.TextMuted, TextFlags | TextFormatFlags.EndEllipsis);
        }
    }

    private sealed class ThemedColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Theme.TraySurface;
        public override Color MenuBorder => Theme.BorderStrong;
        public override Color MenuItemBorder => Theme.Accent;
        public override Color MenuItemSelected => Theme.Hover;
        public override Color MenuItemSelectedGradientBegin => Theme.Hover;
        public override Color MenuItemSelectedGradientEnd => Theme.Hover;
        public override Color MenuItemPressedGradientBegin => Theme.Pressed;
        public override Color MenuItemPressedGradientEnd => Theme.Pressed;
        public override Color SeparatorDark => Theme.Border;
        public override Color SeparatorLight => Theme.Border;
        public override Color ImageMarginGradientBegin => Theme.TraySurface;
        public override Color ImageMarginGradientMiddle => Theme.TraySurface;
        public override Color ImageMarginGradientEnd => Theme.TraySurface;
    }
}

/// <summary>
/// The context menu for an editable text field: Undo, Redo, Cut, Copy, Paste,
/// Select all and Delete, each disabled when it cannot apply.
/// </summary>
public static class TextFieldContextMenu
{
    public static void Show(TextBoxBase field, Point screenLocation)
    {
        ArgumentNullException.ThrowIfNull(field);

        var hasSelection = field.SelectionLength > 0;
        var canPaste = Clipboard.ContainsText();
        var undoRedo = field as IUndoRedoField;
        var canUndo = undoRedo is not null ? undoRedo.CanUndo : field.CanUndo;
        var canRedo = undoRedo?.CanRedo == true;

        var menu = ThemedContextMenu.Create(
            new ContextMenuItem(
                Strings.Get("Undo"),
                () =>
                {
                    if (undoRedo is not null)
                    {
                        undoRedo.Undo();
                    }
                    else
                    {
                        field.Undo();
                    }
                },
                IconKind.Undo,
                canUndo && field.Enabled && !field.ReadOnly),
            new ContextMenuItem(
                Strings.Get("Redo"),
                () => undoRedo?.Redo(),
                IconKind.Redo,
                canRedo && field.Enabled && !field.ReadOnly),
            ContextMenuItem.Separator(),
            new ContextMenuItem(Strings.Get("Cut"), () => field.Cut(), IconKind.Cut, hasSelection && !field.ReadOnly),
            new ContextMenuItem(Strings.Get("Copy"), () => field.Copy(), IconKind.Copy, hasSelection),
            new ContextMenuItem(Strings.Get("Paste"), () => field.Paste(), IconKind.Paste, canPaste && !field.ReadOnly),
            ContextMenuItem.Separator(),
            new ContextMenuItem(Strings.Get("SelectAll"), () => field.SelectAll(), IconKind.SelectAll, field.TextLength > 0),
            new ContextMenuItem(Strings.Get("Delete"), () => field.SelectedText = string.Empty, IconKind.Delete, hasSelection && !field.ReadOnly));

        menu.Show(screenLocation);
    }
}

/// <summary>
/// Undo and Redo support for a text field. WinForms' <see cref="TextBox"/> has
/// an internal redo buffer without a public API, so <see cref="UndoableTextBox"/>
/// tracks snapshots directly and exposes both operations through this contract.
/// </summary>
public interface IUndoRedoField
{
    bool CanUndo { get; }

    bool CanRedo { get; }

    void Undo();

    void Redo();
}

/// <summary>
/// TextBox with full Undo/Redo history and the app's themed right-click menu.
/// </summary>
public sealed class UndoableTextBox : TextBox, IUndoRedoField
{
    private const int MaxHistory = 100;

    private readonly Stack<(string Text, int Caret)> _undoStack = new();
    private readonly Stack<(string Text, int Caret)> _redoStack = new();
    private string _lastText = string.Empty;
    private int _lastCaret;
    private bool _applyingHistory;
    private string _cueText = string.Empty;

    public string CueText
    {
        get => _cueText;
        set
        {
            _cueText = value ?? string.Empty;
            Invalidate();
        }
    }

    public UndoableTextBox()
    {
        // Suppress the native Windows context menu by assigning an empty strip
        // and opening the themed menu cleanly on mouse-up.
        ContextMenuStrip = new ContextMenuStrip();
        MouseUp += (_, e) =>
        {
            if (e.Button == MouseButtons.Right)
            {
                Focus();
                TextFieldContextMenu.Show(this, Cursor.Position);
            }
        };
    }

    public new bool CanUndo => _undoStack.Count > 0;

    public bool CanRedo => _redoStack.Count > 0;

    public new void Undo()
    {
        if (_undoStack.Count == 0)
        {
            return;
        }
        _redoStack.Push((Text, SelectionStart));
        ApplySnapshot(_undoStack.Pop());
    }

    public void Redo()
    {
        if (_redoStack.Count == 0)
        {
            return;
        }
        _undoStack.Push((Text, SelectionStart));
        ApplySnapshot(_redoStack.Pop());
    }

    public void ResetHistory(string initialText = "")
    {
        _undoStack.Clear();
        _redoStack.Clear();
        _applyingHistory = true;
        try
        {
            Text = initialText;
            _lastText = initialText;
            _lastCaret = initialText.Length;
        }
        finally
        {
            _applyingHistory = false;
        }
    }

    private void ApplySnapshot((string Text, int Caret) snapshot)
    {
        _applyingHistory = true;
        try
        {
            Text = snapshot.Text;
            SelectionStart = Math.Clamp(snapshot.Caret, 0, TextLength);
            SelectionLength = 0;
            _lastText = Text;
            _lastCaret = SelectionStart;
        }
        finally
        {
            _applyingHistory = false;
        }
    }

    protected override void OnTextChanged(EventArgs e)
    {
        if (!_applyingHistory && Text != _lastText)
        {
            _undoStack.Push((_lastText, _lastCaret));
            if (_undoStack.Count > MaxHistory)
            {
                var kept = _undoStack.Take(MaxHistory).Reverse().ToArray();
                _undoStack.Clear();
                foreach (var entry in kept)
                {
                    _undoStack.Push(entry);
                }
            }
            _redoStack.Clear();
            _lastText = Text;
            _lastCaret = SelectionStart;
        }
        base.OnTextChanged(e);
        if (TextLength == 0 && !string.IsNullOrEmpty(_cueText))
        {
            Invalidate();
        }
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        // Paint custom cue text cleanly on WM_PAINT without Windows native
        // EM_SETCUEBANNER flicker when tooltips or child buttons hover.
        if (m.Msg == 0x000F && TextLength == 0 && !string.IsNullOrEmpty(_cueText) && IsHandleCreated)
        {
            using var g = Graphics.FromHwnd(Handle);
            TextRenderer.DrawText(
                g,
                _cueText,
                Font,
                ClientRectangle,
                Theme.TextMuted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }
    }

    protected override bool ProcessCmdKey(ref Message m, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.Z))
        {
            Undo();
            return true;
        }
        if (keyData == (Keys.Control | Keys.Y))
        {
            Redo();
            return true;
        }
        return base.ProcessCmdKey(ref m, keyData);
    }
}
