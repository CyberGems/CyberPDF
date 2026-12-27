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
        bool danger = false,
        bool heartAccent = false)
        : this(text, action, icon, enabled, swatchColor, children, MenuRowKind.Command, false, danger, heartAccent)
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
        bool danger = false,
        bool heartAccent = false)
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
        HeartAccent = heartAccent;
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

    internal bool HeartAccent { get; }

    /// <summary>A separator row.</summary>
    public static ContextMenuItem Separator() => new(string.Empty, null);

    /// <summary>An uppercase, non-interactive group caption.</summary>
    public static ContextMenuItem Section(string text) => new(text, null, IconKind.None, false, null, null, MenuRowKind.Section, false);

    /// <summary>A read-only status line with a state dot.</summary>
    public static ContextMenuItem Status(string text, bool active) => new(text, null, IconKind.None, false, null, null, MenuRowKind.Status, active);

    /// <summary>The version header; normally opens the About dialog.</summary>
    public static ContextMenuItem Header(string text, Action? action = null) => new(text, action, IconKind.Gem, true, null, null, MenuRowKind.Header, false);

    /// <summary>A destructive command, painted with the theme's danger ink.</summary>
    public static ContextMenuItem DangerItem(string text, Action? action, IconKind icon, bool enabled = true)
        => new(text, action, icon, enabled, null, null, MenuRowKind.Command, false, true);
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
        ShowImageMargin = tray;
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
            ApplyNonTrayMetrics(menu);
        }
        return menu;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (!_tray)
        {
            ApplyMenuRounding(this);
        }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (!_tray && IsHandleCreated)
        {
            ApplyMenuRounding(this);
        }
    }

    protected override void OnOpening(System.ComponentModel.CancelEventArgs e)
    {
        base.OnOpening(e);
        if (!_tray)
        {
            ApplyNonTrayMetrics(this);
        }
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        if (!_tray)
        {
            ApplyNonTrayMetrics(this);
            ApplyMenuRounding(this);
        }
    }

    private static void ApplyMenuRounding(ToolStripDropDownMenu menu)
    {
        var scale = menu.DeviceDpi > 0 ? menu.DeviceDpi / 96f : 1f;
        TrayMenuChrome.ApplyWindowRounding(menu, Math.Max(6, (int)Math.Round(10 * scale)));
    }

    internal static void ApplyNonTrayMetrics(ToolStripDropDownMenu menu)
    {
        var scale = menu.DeviceDpi > 0 ? menu.DeviceDpi / 96f : 1f;
        const TextFormatFlags measureFlags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
        using var g = menu.IsHandleCreated ? menu.CreateGraphics() : null;

        int MeasureWidth(string text, Font f)
            => g is not null
                ? TextRenderer.MeasureText(g, text, f, Size.Empty, measureFlags).Width
                : TextRenderer.MeasureText(text, f, Size.Empty, measureFlags).Width;

        var maxNeeded = 0;
        var lineHeight = g is not null
            ? TextRenderer.MeasureText(g, "Ag", menu.Font, Size.Empty, measureFlags).Height
            : TextRenderer.MeasureText("Ag", menu.Font, Size.Empty, measureFlags).Height;

        var textStart = (int)Math.Round(36 * scale);
        var rightPad = (int)Math.Round(12 * scale);
        var gestureGap = (int)Math.Round(22 * scale);
        var chevronReserve = (int)Math.Round(24 * scale);

        foreach (ToolStripItem candidate in menu.Items)
        {
            if (candidate is not ToolStripMenuItem menuItem || string.IsNullOrEmpty(menuItem.Text))
            {
                continue;
            }
            var labelWidth = MeasureWidth(menuItem.Text, menuItem.Font);
            var gesture = (menuItem.Tag as MenuItemVisual)?.InputGestureText;
            var gestureWidth = string.IsNullOrEmpty(gesture) ? 0 : MeasureWidth(gesture, menuItem.Font);
            var trailing = gestureWidth > 0
                ? gestureGap + gestureWidth + rightPad
                : menuItem.HasDropDownItems
                    ? chevronReserve + rightPad
                    : rightPad + (int)Math.Round(6 * scale);
            var needed = textStart + labelWidth + trailing;
            if (needed > maxNeeded)
            {
                maxNeeded = needed;
            }
        }

        if (maxNeeded <= 0)
        {
            return;
        }

        var rowHeight = Math.Max((int)Math.Round(32 * scale), lineHeight + (int)Math.Round(12 * scale));
        var separatorHeight = Math.Max(7, (int)Math.Round(9 * scale));
        var padH = menu.Padding.Horizontal;
        var targetItemWidth = Math.Max(maxNeeded, menu.Width - padH);
        var changed = false;
        foreach (ToolStripItem candidate in menu.Items)
        {
            if (candidate is ToolStripMenuItem menuItem && !string.IsNullOrEmpty(menuItem.Text))
            {
                if (menuItem.AutoSize || menuItem.Width != targetItemWidth || menuItem.Height != rowHeight)
                {
                    menuItem.AutoSize = false;
                    menuItem.Width = targetItemWidth;
                    menuItem.Height = rowHeight;
                    changed = true;
                }
            }
            else if (candidate is ToolStripSeparator sep)
            {
                if (sep.AutoSize || sep.Width != targetItemWidth || sep.Height != separatorHeight)
                {
                    sep.AutoSize = false;
                    sep.Width = targetItemWidth;
                    sep.Height = separatorHeight;
                    changed = true;
                }
            }
        }

        var cardWidth = targetItemWidth + padH;
        if (menu.MinimumSize.Width != cardWidth)
        {
            menu.MinimumSize = new Size(cardWidth, 0);
            changed = true;
        }
        if (menu.Width != cardWidth)
        {
            menu.Width = cardWidth;
            changed = true;
        }
        if (changed)
        {
            menu.PerformLayout();
        }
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
        foreach (var item in items)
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
                Tag = new MenuItemVisual(item.Icon, item.SwatchColor, item.Kind, item.StatusActive, item.Danger, item.InputGestureText, item.HeartAccent),
            };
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
                var subMenu = entry.DropDown as ToolStripDropDownMenu;
                if (subMenu is not null)
                {
                    subMenu.Renderer = renderer;
                    subMenu.BackColor = Theme.TraySurface;
                    subMenu.ForeColor = Theme.Text;
                    subMenu.Font = font;
                    subMenu.ShowImageMargin = tray;
                    subMenu.ShowCheckMargin = false;
                    subMenu.Padding = tray ? new Padding(10) : new Padding(6);
                    subMenu.DropShadowEnabled = true;
                    if (tray)
                    {
                        subMenu.AutoSize = false;
                        subMenu.Width = TrayMinimumWidth;
                        subMenu.MinimumSize = new Size(TrayMinimumWidth, 0);
                    }
                    else
                    {
                        subMenu.HandleCreated += (_, _) => ApplyMenuRounding(subMenu);
                        subMenu.Resize += (_, _) =>
                        {
                            if (subMenu.IsHandleCreated)
                            {
                                ApplyMenuRounding(subMenu);
                            }
                        };
                        subMenu.Opening += (_, _) => ApplyNonTrayMetrics(subMenu);
                        subMenu.Opened += (_, _) =>
                        {
                            ApplyNonTrayMetrics(subMenu);
                            ApplyMenuRounding(subMenu);
                        };
                    }
                }
                PopulateItems(entry.DropDownItems, children, renderer, font, tray);
                if (!tray && subMenu is not null)
                {
                    ApplyNonTrayMetrics(subMenu);
                }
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
        string? InputGestureText = null,
        bool HeartAccent = false);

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

        private static float GetScale(ToolStrip? strip)
            => strip is { DeviceDpi: > 0 } s ? s.DeviceDpi / 96f : 1f;

        private static int S(int px, float scale) => (int)Math.Round(px * scale);

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            var g = e.Graphics;
            ThemePainter.PrepareHighQuality(g);
            var scale = _tray ? 1f : GetScale(e.ToolStrip);
            var inset = _tray ? 3 : S(2, scale);
            var vInset = _tray ? 2 : S(1, scale);
            var bounds = new Rectangle(
                inset,
                vInset,
                Math.Max(0, e.Item.Width - inset * 2),
                Math.Max(0, e.Item.Height - vInset * 2));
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
                var fill = visual?.Danger == true
                    ? (e.Item.Pressed ? Theme.TrayDangerRowPressed : Theme.TrayDangerRowHover)
                    : (e.Item.Pressed ? Theme.TrayRowPressed : Theme.TrayRowHover);
                var rowRadius = _tray ? 8 : S(8, scale);
                ThemePainter.FillRounded(g, bounds, rowRadius, fill);
            }

            if (visual?.Kind is MenuRowKind.Header)
            {
                DrawHeader(g, e.Item.Text ?? string.Empty, e.Item.Font, e.Item.Height, _tray);
                return;
            }

            if (visual is not null)
            {
                DrawRowIcon(g, visual, e.Item.Height, highlighted, e.Item.Enabled, scale);
            }

            if (!_tray && e.Item is ToolStripMenuItem { HasDropDownItems: true })
            {
                var arrowSize = S(11, scale);
                var arrowRect = new Rectangle(
                    Math.Max(0, e.Item.Width - arrowSize - S(10, scale)),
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
                var scale = GetScale(e.ToolStrip);
                var textX = S(36, scale);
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
                    var gap = S(16, scale);
                    var rightLimit = e.Item.Width - S(10, scale);
                    var gestureRect = new Rectangle(rightLimit - gestureWidth, 0, gestureWidth, e.Item.Height);
                    var labelRect = new Rectangle(textX, 0, Math.Max(0, gestureRect.Left - textX - gap), e.Item.Height);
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

                var arrowReserve = isSubMenu ? S(11, scale) + S(18, scale) : S(10, scale);
                var plainLabelRect = new Rectangle(
                    textX,
                    0,
                    Math.Max(0, e.Item.Width - arrowReserve - textX),
                    e.Item.Height);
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
            var inset = _tray ? 18 : S(10, GetScale(e.ToolStrip));
            TrayMenuChrome.DrawGradientDivider(e.Graphics, inset, Math.Max(inset, e.Item.Width - inset), y);
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            var g = e.Graphics;
            ThemePainter.PrepareHighQuality(g);
            g.Clear(Theme.TraySurface);
            if (_tray)
            {
                var bounds = new Rectangle(0, 0, Math.Max(0, e.AffectedBounds.Width - 1), Math.Max(0, e.AffectedBounds.Height - 1));
                ThemePainter.FillRounded(g, bounds, CardRadius, Theme.TraySurface);
            }
            else
            {
                TrayMenuChrome.DrawCardFrame(g, e.ToolStrip.Width, e.ToolStrip.Height, S(10, GetScale(e.ToolStrip)));
            }
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            if (!_tray)
            {
                // DrawCardFrame paints the rounded frame, glow, and border in OnRenderToolStripBackground.
                return;
            }
            var g = e.Graphics;
            ThemePainter.PrepareHighQuality(g);
            var width = Math.Max(0, e.ToolStrip.Width - 1);
            var height = Math.Max(0, e.ToolStrip.Height - 1);
            if (width < 2 || height < 2)
            {
                return;
            }
            var bounds = new Rectangle(0, 0, width, height);
            ThemePainter.DrawRounded(g, bounds, CardRadius, Theme.BorderStrong, 1.5f);
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
        {
            // No separate margin strip: the whole menu shares one card surface.
        }

        private void DrawRowIcon(Graphics g, MenuItemVisual visual, int height, bool highlighted, bool enabled, float scale)
        {
            var iconSize = _tray ? 15 : S(15, scale);
            var iconRect = new Rectangle(
                _tray ? 10 : S(10, scale),
                Math.Max(0, (height - iconSize) / 2),
                iconSize,
                iconSize);

            if (visual.SwatchColor is { } swatch)
            {
                var diameter = _tray ? 12 : S(10, scale);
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
                    : visual.HeartAccent ? Theme.DonateHeart
                    : (visual.Icon == IconKind.Check && enabled) ? Theme.Accent
                    : (highlighted && enabled) ? Theme.Accent
                    : enabled ? Theme.TextMuted
                    : Color.FromArgb(128, Theme.TextMuted);
                Icons.Draw(g, visual.Icon, iconRect, ink, 1.45f);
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
    private static TextBoxBase? _activeField;

    /// <summary>
    /// Returns true while the shared text-field context menu is open for <paramref name="field"/>,
    /// so inline editors can avoid collapsing on <c>LostFocus</c> during right-click edits.
    /// </summary>
    public static bool IsOpenFor(TextBoxBase field) => ReferenceEquals(_activeField, field);

    /// <summary>
    /// Returns true for standard editing/navigation keys that a focused
    /// <see cref="TextBoxBase"/> must receive instead of window-level shortcuts.
    /// </summary>
    public static bool IsTextEditingKey(Keys keyCode, bool control)
        => (control && keyCode is Keys.C or Keys.A or Keys.X or Keys.V or Keys.Z or Keys.Y)
           || keyCode is Keys.Home or Keys.End or Keys.Up or Keys.Down or Keys.Left or Keys.Right;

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

        _activeField = field;
        menu.Closed += (_, _) =>
        {
            if (ReferenceEquals(_activeField, field))
            {
                _activeField = null;
            }
        };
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
