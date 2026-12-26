using CyberPDF.Common.I18n;
using CyberPDF.Common.Shell;
using CyberPDF.UI.Theming;
using System.Windows.Forms;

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

    /// <summary>
    /// Optional shortcut printed at the right edge of the row. The name follows
    /// the WPF menu property so the shared shortcut guard can read it.
    /// </summary>
    public string? InputGestureText { get; init; }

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
    internal const int TrayMinimumWidth = TrayMenuMetrics.CardWidth;
    internal const int TrayRowWidth = TrayMenuMetrics.RowWidth;

    private readonly bool _tray;

    public ThemedContextMenu(bool tray = false)
    {
        _tray = tray;
        Renderer = new ThemedRenderer(tray);
        BackColor = Theme.TraySurface;
        ForeColor = Theme.Text;
        Font = new Font("Segoe UI", tray ? 11.5f : 9f, FontStyle.Regular, GraphicsUnit.Point);
        ShowImageMargin = true;
        ShowCheckMargin = false;
        Padding = tray ? new Padding(TrayMenuMetrics.CardPadding) : new Padding(6);
        DropShadowEnabled = true;
        if (tray)
        {
            // ToolStrip does not stretch fixed-size rows to its MinimumSize.
            // Fix the card width and give every row an explicit width below,
            // otherwise labels are clipped to the 32px default item size.
            AutoSize = false;
            Width = TrayMinimumWidth;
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
        if (tray)
        {
            // AutoSize is off so the card width stays fixed, but nothing then
            // sizes the height: without this the flyout opens as a 4px sliver.
            var rowsHeight = menu.Items.Cast<ToolStripItem>().Sum(item => item.Height);
            menu.Height = rowsHeight + menu.Padding.Top + menu.Padding.Bottom + 2;
        }
        else
        {
            menu.ApplyNonTrayMetrics();
        }
        return menu;
    }

    protected override void OnOpening(System.ComponentModel.CancelEventArgs e)
    {
        base.OnOpening(e);
        if (!_tray)
        {
            ApplyNonTrayMetrics();
        }
    }

    private void ApplyNonTrayMetrics()
    {
        if (_tray)
        {
            return;
        }

        var hasShortcut = Items.Cast<ToolStripItem>()
            .Any(i => i.Tag is MenuItemVisual { InputGestureText.Length: > 0 });
        if (!hasShortcut)
        {
            return;
        }

        var scale = DeviceDpi > 0 ? DeviceDpi / 96f : 1f;
        const TextFormatFlags measureFlags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
        using var g = IsHandleCreated ? CreateGraphics() : null;

        int MeasureWidth(string text, Font f)
            => g is not null
                ? TextRenderer.MeasureText(g, text, f, Size.Empty, measureFlags).Width
                : TextRenderer.MeasureText(text, f, Size.Empty, measureFlags).Width;

        var maxNeeded = 0;
        var lineHeight = g is not null
            ? TextRenderer.MeasureText(g, "Ag", Font, Size.Empty, measureFlags).Height
            : TextRenderer.MeasureText("Ag", Font, Size.Empty, measureFlags).Height;

        foreach (ToolStripItem candidate in Items)
        {
            if (candidate is not ToolStripMenuItem menuItem || string.IsNullOrEmpty(menuItem.Text))
            {
                continue;
            }
            var labelWidth = MeasureWidth(menuItem.Text, menuItem.Font);
            var gesture = (menuItem.Tag as MenuItemVisual)?.InputGestureText;
            var gestureWidth = string.IsNullOrEmpty(gesture) ? 0 : MeasureWidth(gesture, menuItem.Font);
            var needed = labelWidth + (gestureWidth > 0
                ? gestureWidth + (int)Math.Round(96 * scale)
                : (int)Math.Round(76 * scale));
            if (needed > maxNeeded)
            {
                maxNeeded = needed;
            }
        }

        if (maxNeeded <= 0)
        {
            return;
        }

        var rowHeight = Math.Max((int)Math.Round(26 * scale), lineHeight + (int)Math.Round(10 * scale));
        foreach (ToolStripItem candidate in Items)
        {
            if (candidate is ToolStripMenuItem menuItem && !string.IsNullOrEmpty(menuItem.Text))
            {
                menuItem.AutoSize = false;
                menuItem.Width = maxNeeded;
                menuItem.Height = rowHeight;
            }
        }

        // WinForms may keep a cached card width when items widen during OnOpening;
        // update MinimumSize and force a layout so shortcuts and chevrons stay inside.
        var cardWidth = maxNeeded + Padding.Horizontal;
        MinimumSize = new Size(cardWidth, 0);
        if (Width < cardWidth)
        {
            Width = cardWidth;
        }
        PerformLayout();
    }

    /// <summary>
    /// Shows the menu anchored at a screen point and keeps the whole card
    /// inside the anchor's monitor. The size is corrected after the menu is
    /// realized: a not-yet-shown ContextMenuStrip reports a bogus 4px height,
    /// so pre-Show clamping alone would still let near-edge menus spill onto
    /// the next monitor.
    /// </summary>
    public void ShowClamped(Point anchor)
    {
        Show(anchor);
        var area = Screen.FromPoint(anchor).WorkingArea;
        var x = Math.Clamp(Location.X, area.Left, Math.Max(area.Left, area.Right - Width));
        var y = Math.Clamp(Location.Y, area.Top, Math.Max(area.Top, area.Bottom - Height));
        if (x != Location.X || y != Location.Y)
        {
            // Repositioning an open drop-down synchronously inside the handler
            // that opened it deadlocks the message loop, so the move is queued.
            BeginInvoke(new Action(() =>
            {
                if (!IsDisposed && Visible)
                {
                    Location = new Point(x, y);
                }
            }));
        }
    }

    /// <summary>Re-applies the palette to an open tray flyout and its submenus.</summary>
    internal static void ApplyTrayTheme(ToolStripDropDownMenu menu)
    {
        menu.BackColor = Theme.TraySurface;
        menu.ForeColor = Theme.Text;
        foreach (ToolStripItem item in menu.Items)
        {
            // CyberWall paints the Exit icon in the danger color but keeps the
            // label in normal ink; the same rule applies to this flyout.
            item.ForeColor = item.Enabled ? Theme.Text : Theme.TextMuted;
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
        var itemList = items as IReadOnlyList<ContextMenuItem> ?? items.ToList();
        var uniformNonTrayWidth = 0;
        if (!tray && itemList.Any(i => !string.IsNullOrEmpty(i.InputGestureText)))
        {
            const TextFormatFlags measureFlags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
            foreach (var candidate in itemList)
            {
                if (string.IsNullOrEmpty(candidate.Text))
                {
                    continue;
                }
                var labelWidth = TextRenderer.MeasureText(candidate.Text, font, Size.Empty, measureFlags).Width;
                var gestureWidth = string.IsNullOrEmpty(candidate.InputGestureText)
                    ? 0
                    : TextRenderer.MeasureText(candidate.InputGestureText, font, Size.Empty, measureFlags).Width;
                var needed = labelWidth + (gestureWidth > 0 ? gestureWidth + 64 : 52);
                if (needed > uniformNonTrayWidth)
                {
                    uniformNonTrayWidth = needed;
                }
            }
        }

        foreach (var item in itemList)
        {
            if (item.Action is null && item.Children is null && string.IsNullOrEmpty(item.Text))
            {
                var separator = new ToolStripSeparator();
                if (tray)
                {
                    separator.AutoSize = false;
                    separator.Width = TrayRowWidth;
                    separator.Height = 9;
                }
                target.Add(separator);
                continue;
            }

            var entry = new ToolStripMenuItem(item.Text)
            {
                Enabled = item.Enabled,
                ForeColor = item.Enabled ? Theme.Text : Theme.TextMuted,
                Tag = new MenuItemVisual(item.Icon, item.SwatchColor, item.Kind, item.StatusActive, item.Danger, item.InputGestureText),
            };
            if (!tray && uniformNonTrayWidth > 0)
            {
                entry.AutoSize = false;
                entry.Width = uniformNonTrayWidth;
                entry.Height = Math.Max(24, TextRenderer.MeasureText("Ag", font).Height + 8);
            }
            if (tray)
            {
                entry.AutoSize = false;
                entry.Width = TrayRowWidth;
                entry.Height = item.Kind switch
                {
                    MenuRowKind.Header => 40,
                    MenuRowKind.Status => 42,
                    _ => 34,
                };
                entry.Font = new Font(
                    font.FontFamily,
                    item.Kind switch
                    {
                        MenuRowKind.Header => 13f,
                        MenuRowKind.Status => 11f,
                        _ => 11.5f,
                    },
                    FontStyle.Bold,
                    GraphicsUnit.Point);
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
                        subMenu.AutoSize = false;
                        subMenu.Width = TrayMinimumWidth;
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
        bool Danger = false,
        string? InputGestureText = null);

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
                // CyberWall changes only the row background on hover; it does
                // not add an accent outline around each row.
                var fill = e.Item.Pressed ? Theme.Pressed : Theme.Hover;
                var rowRadius = _tray ? 8 : 6;
                ThemePainter.FillRounded(g, bounds, rowRadius, fill);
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

            if (!_tray && e.Item is ToolStripMenuItem { HasDropDownItems: true })
            {
                var arrowSize = Math.Clamp(e.Item.Height - 14, 10, 14);
                var arrowRect = new Rectangle(
                    Math.Max(0, e.Item.Width - arrowSize - 8),
                    Math.Max(0, (e.Item.Height - arrowSize) / 2),
                    arrowSize,
                    arrowSize);
                var arrowInk = highlighted ? Theme.Accent : Theme.TextMuted;
                Icons.Draw(g, IconKind.ChevronRight, arrowRect, arrowInk, 1.5f);
            }
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            // The card rows own their typography; only commands use the native
            // text rectangle, which already accounts for the icon margin.
            if (e.Item.Tag is MenuItemVisual { Kind: MenuRowKind.Command } visual)
            {
                // CyberWall keeps the Exit label in normal ink and colors only
                // its icon, so danger no longer changes the text color.
                e.TextColor = e.Item.Enabled ? Theme.Text : Theme.TextMuted;
                if (_tray)
                {
                    var hasSubMenu = e.Item is ToolStripMenuItem { HasDropDownItems: true };
                    var rect = e.TextRectangle;
                    e.TextRectangle = new Rectangle(
                        TrayMenuMetrics.CommandTextX,
                        rect.Y,
                        TrayMenuMetrics.CommandTextWidth(hasSubMenu),
                        rect.Height);
                    base.OnRenderItemText(e);
                    return;
                }

                const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
                var cmdRect = e.TextRectangle;
                var itemFont = e.Item.Font;
                var isSubMenu = e.Item is ToolStripMenuItem { HasDropDownItems: true };
                if (!string.IsNullOrEmpty(visual.InputGestureText))
                {
                    var gesture = visual.InputGestureText;
                    var gestureWidth = TextRenderer.MeasureText(
                        e.Graphics,
                        gesture,
                        itemFont,
                        Size.Empty,
                        flags).Width;
                    var gap = 12;
                    var rightLimit = e.Item.Width - 10;
                    var gestureRect = new Rectangle(rightLimit - gestureWidth, cmdRect.Y, gestureWidth, cmdRect.Height);
                    var labelRect = new Rectangle(cmdRect.X, cmdRect.Y, Math.Max(0, gestureRect.Left - cmdRect.X - gap), cmdRect.Height);
                    TextRenderer.DrawText(e.Graphics, e.Item.Text ?? string.Empty, itemFont, labelRect, e.TextColor, flags | TextFormatFlags.EndEllipsis);
                    TextRenderer.DrawText(
                        e.Graphics,
                        gesture,
                        itemFont,
                        gestureRect,
                        Theme.TextMuted,
                        flags);
                    return;
                }

                var arrowReserve = isSubMenu ? Math.Clamp(e.Item.Height - 14, 10, 14) + 14 : 10;
                var plainLabelRect = new Rectangle(
                    cmdRect.X,
                    cmdRect.Y,
                    Math.Max(0, e.Item.Width - arrowReserve - cmdRect.X),
                    cmdRect.Height);
                TextRenderer.DrawText(e.Graphics, e.Item.Text ?? string.Empty, itemFont, plainLabelRect, e.TextColor, flags | TextFormatFlags.EndEllipsis);
            }
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            if (!_tray && e.Item is ToolStripMenuItem { HasDropDownItems: true })
            {
                return;
            }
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
            // CyberWall's card uses a plain light border and a drop shadow,
            // not an accent halo. DropShadowEnabled supplies the shadow.
            ThemePainter.DrawRounded(g, bounds, CardRadius, Theme.BorderStrong, _tray ? 1.5f : 1f);
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
        {
            // No separate margin strip: the whole menu shares one card surface.
        }

        private void DrawRowIcon(Graphics g, MenuItemVisual visual, int height, bool highlighted, bool enabled)
        {
            // CyberWall's menu rows use a 15px glyph with a 10px leading gap.
            var iconSize = _tray ? 15 : Math.Clamp(height - 10, 12, 16);
            var tileSize = _tray ? 19 : iconSize + 4;
            var tile = new Rectangle(
                _tray ? 10 : 6,
                Math.Max(0, (height - tileSize) / 2),
                tileSize,
                tileSize);
            if ((visual.Icon != IconKind.None || visual.SwatchColor is not null) && highlighted)
            {
                ThemePainter.FillRounded(g, tile, _tray ? 6 : 4, Theme.Hover);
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
                Icons.Draw(g, visual.Icon, iconRect, ink, _tray ? 1.4f : 1.45f);
            }
        }

        private static void DrawHeader(Graphics g, string text, Font baseFont, int height, bool tray)
        {
            // CyberWall's header: bordered logo tile, bold app name and a
            // small bordered badge instead of plain muted version text.
            var tileSize = tray ? 26 : 20;
            var tileInset = tray ? 7 : 5;
            var tile = new Rectangle(tray ? 10 : 6, Math.Max(0, (height - tileSize) / 2), tileSize, tileSize);
            ThemePainter.FillRounded(g, tile, tray ? 7 : 5, Theme.SurfaceAlt);
            ThemePainter.DrawRounded(g, tile, tray ? 7 : 5, Theme.Border, 1f);
            Icons.Draw(g, IconKind.Gem, Rectangle.Inflate(tile, -tileInset, -tileInset), Theme.Accent, tray ? 1.8f : 1.6f);

            var (name, version) = TrayMenuText.SplitVersionHeader(text);
            using var nameFont = new Font(baseFont.FontFamily, tray ? 13f : 9.5f, FontStyle.Bold, GraphicsUnit.Point);
            var nameWidth = TextRenderer.MeasureText(g, name, nameFont, Size.Empty, TextFlags).Width + 2;
            var textX = tile.Right + (tray ? 10 : 8);
            TextRenderer.DrawText(g, name, nameFont, new Rectangle(textX, 0, nameWidth, height), Theme.Text, TextFlags);
            if (version.Length > 0)
            {
                using var versionFont = tray
                    ? new Font(baseFont.FontFamily, 9.5f, FontStyle.Bold, GraphicsUnit.Point)
                    : null;
                var font = versionFont ?? baseFont;
                var badgeWidth = TextRenderer.MeasureText(g, version, font, Size.Empty, TextFlags).Width + (tray ? 12 : 10);
                var badgeHeight = tray ? 18 : Math.Max(10, height - 8);
                var badge = new Rectangle(
                    textX + nameWidth + (tray ? 8 : 4),
                    Math.Max(0, (height - badgeHeight) / 2),
                    badgeWidth,
                    badgeHeight);
                ThemePainter.FillRounded(g, badge, tray ? 5 : 4, Theme.SurfaceAlt);
                ThemePainter.DrawRounded(g, badge, tray ? 5 : 4, Theme.Border, 1f);
                TextRenderer.DrawText(g, version, font, badge, Theme.Accent, TextFlags);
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
            if (tray)
            {
                // CyberWall places the status inside its own bordered card.
                var card = new Rectangle(8, 2, Math.Max(0, width - 16), Math.Max(0, height - 4));
                ThemePainter.FillRounded(g, card, 8, Theme.SurfaceAlt);
                ThemePainter.DrawRounded(g, card, 8, Theme.Border, 1f);

                const int diameter = 8;
                var x = card.X + 12;
                var dot = new Rectangle(x, Math.Max(0, (card.Height - diameter) / 2 + card.Y), diameter, diameter);
                using var brush = new SolidBrush(active ? Theme.Accent : Theme.TextMuted);
                g.FillEllipse(brush, dot);

                using var font = new Font(baseFont.FontFamily, 11f, FontStyle.Bold, GraphicsUnit.Point);
                var textX = dot.Right + 10;
                TextRenderer.DrawText(
                    g, text, font,
                    new Rectangle(textX, card.Y, Math.Max(0, card.Right - textX - 12), card.Height),
                    Theme.Text, TextFlags | TextFormatFlags.EndEllipsis);
                return;
            }

            var legacyDiameter = 8;
            var legacyX = 12;
            var legacyDot = new Rectangle(legacyX, Math.Max(0, (height - legacyDiameter) / 2), legacyDiameter, legacyDiameter);
            var ink = active ? Theme.Accent : Theme.TextMuted;
            using var legacyBrush = new SolidBrush(ink);
            g.FillEllipse(legacyBrush, legacyDot);
            var legacyTextX = legacyX + 18;
            TextRenderer.DrawText(
                g, text, baseFont,
                new Rectangle(legacyTextX, 0, Math.Max(0, width - legacyTextX - 10), height),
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
