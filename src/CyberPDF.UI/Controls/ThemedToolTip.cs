using CyberPDF.UI.Theming;

namespace CyberPDF.UI.Controls;

/// <summary>
/// Lightweight themed tooltip shared by every control in the window.
/// </summary>
/// <remarks>
/// The native WinForms tooltip paints an unstyled system popup that ignores the
/// palette, so the suite owns its own: a small window that draws the label and,
/// when there is one, the shortcut on the same line as a chip.
///
/// Guidance: a tooltip is contextual help, not decoration. Attach one to an
/// icon-only control, to a control with a shortcut that is not visible
/// elsewhere, or to a value that can be truncated. Do not repeat the visible
/// label of a text button and never use a tooltip as the only accessible name.
/// </remarks>
public sealed class ThemedToolTip : IDisposable
{
    private const int ShowDelayMs = 320;

    private readonly System.Windows.Forms.Timer _delay = new() { Interval = ShowDelayMs };
    private readonly Dictionary<Control, Entry> _entries = new();
    private readonly TooltipWindow _window;
    private readonly DisabledHoverFilter _disabledFilter;

    private Control? _pending;
    private (Control Owner, Rectangle ClientBounds, string Text, string? Shortcut)? _pendingRegion;

    public ThemedToolTip()
    {
        _window = new TooltipWindow();
        _delay.Tick += (_, _) =>
        {
            _delay.Stop();
            if (_pending is not null && _pending.IsHandleCreated && _pending.Visible)
            {
                Show(_pending);
            }
            else if (_pendingRegion is { } region
                && region.Owner.IsHandleCreated
                && region.Owner.Visible)
            {
                _window.ShowAtRect(region.Owner, region.ClientBounds, region.Text, region.Shortcut);
            }
        };
        _disabledFilter = new DisabledHoverFilter(this);
        Application.AddMessageFilter(_disabledFilter);
    }

    private sealed class Entry
    {
        public required Func<string> Text { get; init; }

        public Func<string?>? Shortcut { get; init; }
    }

    /// <summary>
    /// Attaches a tooltip. The functions run when the tip is about to show, so
    /// localized text and state-dependent labels stay correct after a language
    /// or window-state change without re-attaching anything.
    /// </summary>
    public void Attach(Control control, Func<string> text, Func<string?>? shortcut = null)
    {
        ArgumentNullException.ThrowIfNull(control);
        ArgumentNullException.ThrowIfNull(text);
        _entries[control] = new Entry { Text = text, Shortcut = shortcut };
        control.MouseEnter += OnMouseEnter;
        control.MouseLeave += OnMouseLeave;
        control.MouseDown += OnMouseDown;
        control.HandleDestroyed += OnHandleDestroyed;
    }

    private void OnMouseEnter(object? sender, EventArgs e)
    {
        if (sender is not Control control)
        {
            return;
        }
        _pendingRegion = null;
        _pending = control;
        _delay.Stop();
        _delay.Start();
    }

    private void OnMouseLeave(object? sender, EventArgs e)
    {
        if (ReferenceEquals(sender, _pending))
        {
            _pending = null;
            _delay.Stop();
        }
        _pendingRegion = null;
        Hide();
    }

    private void OnMouseDown(object? sender, MouseEventArgs e)
    {
        // A click means the user already knows what the control does; leaving the
        // tip floating over the result would only hide it.
        _pending = null;
        _pendingRegion = null;
        _delay.Stop();
        Hide();
    }

    /// <summary>
    /// Schedules a themed tooltip anchored to a sub-region of an owner-drawn control.
    /// </summary>
    internal void ScheduleRegion(Control owner, Rectangle clientBounds, string text, string? shortcut = null)
    {
        ArgumentNullException.ThrowIfNull(owner);
        if (string.IsNullOrWhiteSpace(text))
        {
            Dismiss();
            return;
        }

        if (_pendingRegion is { } current
            && ReferenceEquals(current.Owner, owner)
            && current.ClientBounds == clientBounds
            && string.Equals(current.Text, text, StringComparison.Ordinal)
            && string.Equals(current.Shortcut, shortcut, StringComparison.Ordinal))
        {
            return;
        }

        _pending = null;
        _pendingRegion = (owner, clientBounds, text, shortcut);
        Hide();
        _delay.Stop();
        _delay.Start();
    }

    /// <summary>Cancels any pending region or control tooltip and hides the popup.</summary>
    internal void Dismiss()
    {
        _pending = null;
        _pendingRegion = null;
        _delay.Stop();
        Hide();
    }

    /// <summary>Immediately displays the pending region tooltip, for tests.</summary>
    internal void ShowPendingRegionForTest()
    {
        _delay.Stop();
        if (_pendingRegion is { } region && region.Owner.IsHandleCreated && region.Owner.Visible)
        {
            _window.ShowAtRect(region.Owner, region.ClientBounds, region.Text, region.Shortcut);
        }
    }

    internal bool IsVisibleForTest => _window.IsActuallyVisible;

    internal IntPtr WindowHandleForTest => _window.IsHandleCreated ? _window.Handle : IntPtr.Zero;

    internal string CurrentTextForTest => _window.CurrentText;

    internal int WindowWidthForTest => _window.Width;

    internal int WindowHeightForTest => _window.Height;

    internal Rectangle WindowBoundsForTest => _window.Bounds;

    internal void DrawForTest(Graphics graphics, Point location)
    {
        ArgumentNullException.ThrowIfNull(graphics);
        using var surface = new Bitmap(
            Math.Max(1, _window.Width),
            Math.Max(1, _window.Height),
            System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var surfaceGraphics = Graphics.FromImage(surface))
        {
            surfaceGraphics.Clear(Color.Transparent);
            _window.PaintInto(surfaceGraphics);
        }
        graphics.DrawImageUnscaled(surface, location);
    }

    /// <summary>
    /// Displays or repositions a live region tooltip immediately without the
    /// hover delay, used for interactive drag readouts such as the zoom slider.
    /// </summary>
    internal void ShowImmediateRegion(
        Control owner,
        Rectangle clientBounds,
        string text,
        string? shortcut = null,
        bool preferAbove = false)
    {
        ArgumentNullException.ThrowIfNull(owner);
        _pending = null;
        _pendingRegion = null;
        _delay.Stop();
        if (string.IsNullOrWhiteSpace(text) || !owner.IsHandleCreated || !owner.Visible)
        {
            Hide();
            return;
        }
        _window.ShowAtRect(owner, clientBounds, text, shortcut, preferAbove);
    }

    private void OnHandleDestroyed(object? sender, EventArgs e) => Hide();

    private void Show(Control control)
    {
        if (!_entries.TryGetValue(control, out var entry))
        {
            return;
        }

        var text = entry.Text();
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        _window.Show(control, text, entry.Shortcut?.Invoke());
    }

    /// <summary>
    /// Hides a visible tip so the next hover resolves its text in the new
    /// language. Entries already read their text lazily; only an open popup
    /// keeps the old one.
    /// </summary>
    public void RefreshLocalization() => Hide();

    private void Hide() => _window.HideNoActivate();

    private void HandleDisabledHover(Control? hit)
    {
        if (hit is not null)
        {
            if (!ReferenceEquals(_pending, hit))
            {
                _pending = hit;
                Hide();
                _delay.Stop();
                _delay.Start();
            }
            return;
        }

        if (_pending is { Enabled: false })
        {
            _pending = null;
            _delay.Stop();
            Hide();
        }
    }

    /// <summary>Number of attached controls, for diagnostics.</summary>
    public int Count => _entries.Count;

    /// <summary>Shows a tip immediately, used by the visual verification pass.</summary>
    public void ShowNow(Control control) => Show(control);

    /// <summary>Saves the tip as painted, so its theme can be checked.</summary>
    public void CaptureTo(string path)
    {
        Theme.Apply(Theme.CurrentTheme);
        using var bitmap = new Bitmap(Math.Max(1, _window.Width), Math.Max(1, _window.Height));
        using (var graphics = Graphics.FromImage(bitmap))
        {
            // Paint into a bitmap through the real OnPaint path. The popup is
            // WS_EX_NOACTIVATE, and DrawToBitmap returns an empty surface for it,
            // so the tip has to be rendered by asking it to paint itself.
            _window.PaintInto(graphics);
        }
        bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
        Console.Error.WriteLine($"SHELL: tooltip shot {path} ({bitmap.Width}x{bitmap.Height})");
    }

    public void Dispose()
    {
        Application.RemoveMessageFilter(_disabledFilter);
        _delay.Stop();
        _delay.Dispose();
        foreach (var control in _entries.Keys)
        {
            control.MouseEnter -= OnMouseEnter;
            control.MouseLeave -= OnMouseLeave;
            control.MouseDown -= OnMouseDown;
            control.HandleDestroyed -= OnHandleDestroyed;
        }
        _entries.Clear();
        _window.Dispose();
    }

    /// <summary>
    /// WinForms skips MouseEnter/MouseLeave for disabled controls, sending
    /// WM_MOUSEMOVE to their enabled parent instead. Forwarding hover on disabled
    /// buttons lets users read what an action does and see its shortcut chip.
    /// </summary>
    private sealed class DisabledHoverFilter : IMessageFilter
    {
        private const int WmMouseMove = 0x0200;
        private const int WmLButtonDown = 0x0201;
        private const int WmRButtonDown = 0x0204;

        private readonly ThemedToolTip _owner;

        public DisabledHoverFilter(ThemedToolTip owner) => _owner = owner;

        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg is WmLButtonDown or WmRButtonDown)
            {
                if (_owner._pending is { Enabled: false })
                {
                    _owner._pending = null;
                    _owner._delay.Stop();
                    _owner.Hide();
                }
                return false;
            }

            if (m.Msg != WmMouseMove)
            {
                return false;
            }

            var form = Control.FromHandle(m.HWnd)?.FindForm();
            if (form is null || form.IsDisposed || !form.Visible)
            {
                return false;
            }

            var cursor = Cursor.Position;
            Control? hit = null;
            foreach (var control in _owner._entries.Keys)
            {
                if (control.Enabled || !control.Visible || !control.IsHandleCreated || control.FindForm() != form)
                {
                    continue;
                }

                var bounds = control.RectangleToScreen(control.ClientRectangle);
                if (bounds.Contains(cursor))
                {
                    hit = control;
                    break;
                }
            }

            _owner.HandleDisabledHover(hit);
            return false;
        }
    }

    /// <summary>
    /// The popup itself. A borderless topmost window that never takes focus, so
    /// hovering a button does not steal it from the page.
    /// </summary>
    private sealed class TooltipWindow : Form
    {
        private const int CsDropShadow = 0x00020000;
        private Font? _textFont;
        private Font? _chipFont;
        private float _fontScale;
        private string _text = string.Empty;
        private string? _shortcut;
        private float _scale = 1f;
        private Size _textSize;
        private Size _chipSize;
        private bool _wrap;
        private bool _usesDwmRounding;
        private bool _paintingForCapture;

        public TooltipWindow()
        {
            EnsureFonts(1f);

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = true;
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.UserPaint,
                true);
        }

        private int S(int px) => Math.Max(1, (int)Math.Round(px * _scale));

        private static Font CreateScaledFont(string family, float pointSize, FontStyle style, float scale)
            => new(family, Math.Max(1f, pointSize * 96f / 72f * scale), style, GraphicsUnit.Pixel);

        private void EnsureFonts(float scale)
        {
            if (_textFont is not null && _chipFont is not null && Math.Abs(_fontScale - scale) < 0.001f)
            {
                return;
            }

            _textFont?.Dispose();
            _chipFont?.Dispose();
            try
            {
                _textFont = CreateScaledFont("Segoe UI Semibold", 8.75f, FontStyle.Regular, scale);
            }
            catch
            {
                _textFont = CreateScaledFont("Segoe UI", 8.75f, FontStyle.Bold, scale);
            }
            try
            {
                _chipFont = CreateScaledFont("Consolas", 7.75f, FontStyle.Bold, scale);
            }
            catch
            {
                _chipFont = CreateScaledFont("Segoe UI", 7.75f, FontStyle.Bold, scale);
            }
            _fontScale = scale;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _textFont?.Dispose();
                _chipFont?.Dispose();
                _textFont = null;
                _chipFont = null;
            }
            base.Dispose(disposing);
        }

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                var parameters = base.CreateParams;
                // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_TRANSPARENT:
                // topmost without activating or intercepting pointer hover/leave events.
                parameters.ExStyle |= 0x08000000 | 0x00000080 | 0x00000008 | 0x00000020;
                // Windows 11 DWMWCP_ROUND provides a native DWM shadow. Skipping
                // CS_DROPSHADOW there avoids spawning a legacy SysShadow HWND that
                // can cause edge artifacts or transient deactivation on menus.
                if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
                {
                    parameters.ClassStyle |= CsDropShadow;
                }
                return parameters;
            }
        }

        public string CurrentText => _text;

        public bool IsActuallyVisible => IsHandleCreated && IsWindowVisible(Handle);

        public void Show(Control anchor, string text, string? shortcut)
            => ShowAtRect(anchor, new Rectangle(Point.Empty, anchor.Size), text, shortcut);

        public void ShowAtRect(
            Control anchor,
            Rectangle clientBounds,
            string text,
            string? shortcut,
            bool preferAbove = false)
        {
            _text = text;
            _shortcut = shortcut;

            var anchorCenter = anchor.PointToScreen(new Point(clientBounds.Left + clientBounds.Width / 2, clientBounds.Bottom));
            var fallbackScale = anchor.DeviceDpi > 0 ? anchor.DeviceDpi / 96f : 1f;
            _scale = TrayMenuChrome.ResolveMonitorScale(anchorCenter, fallbackScale);
            EnsureFonts(_scale);
            var textFont = _textFont!;
            var chipFont = _chipFont!;

            var padX = S(10);
            var padY = S(6);
            var chipGap = S(8);
            var chipPadX = S(6);
            var chipPadY = S(2);
            var maxWidth = S(320);
            var anchorGap = S(6);
            var cornerRadius = S(8);

            if (!IsHandleCreated)
            {
                CreateHandle();
            }

            using var measureFormat = new StringFormat(StringFormat.GenericTypographic)
            {
                FormatFlags = StringFormatFlags.MeasureTrailingSpaces,
            };
            using var g = CreateGraphics();
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;

            var singleLineRaw = g.MeasureString(text, textFont, int.MaxValue, measureFormat);
            _chipSize = shortcut is null
                ? Size.Empty
                : Size.Ceiling(g.MeasureString(shortcut, chipFont, int.MaxValue, measureFormat));

            var chipTotalWidth = shortcut is null ? 0 : _chipSize.Width + chipPadX * 2 + chipGap;
            var chipHeight = shortcut is null ? 0 : _chipSize.Height + chipPadY * 2;
            var maxTextWidth = Math.Max(S(60), maxWidth - padX * 2 - chipTotalWidth);

            _wrap = singleLineRaw.Width > maxTextWidth || text.Contains('\n');
            if (_wrap)
            {
                using var wrapFormat = new StringFormat(StringFormat.GenericTypographic)
                {
                    Trimming = StringTrimming.Word,
                };
                var wrapped = g.MeasureString(text, textFont, new SizeF(maxTextWidth, 1000f), wrapFormat);
                _textSize = Size.Ceiling(wrapped);
            }
            else
            {
                _textSize = Size.Ceiling(singleLineRaw);
            }

            var width = Math.Min(maxWidth, _textSize.Width + padX * 2 + chipTotalWidth);
            var height = Math.Max(_textSize.Height, chipHeight) + padY * 2;

            var screen = Screen.FromControl(anchor).WorkingArea;
            var x = Math.Clamp(
                anchorCenter.X - width / 2,
                screen.Left + S(4),
                Math.Max(screen.Left + S(4), screen.Right - width - S(4)));

            int y;
            if (preferAbove)
            {
                y = anchor.PointToScreen(clientBounds.Location).Y - height - anchorGap;
                if (y < screen.Top + S(4))
                {
                    y = anchorCenter.Y + anchorGap;
                }
            }
            else
            {
                y = anchorCenter.Y + anchorGap;
                if (y + height > screen.Bottom - S(4))
                {
                    // No room below: show above the control instead of clipping it.
                    y = anchor.PointToScreen(clientBounds.Location).Y - height - anchorGap;
                }
            }

            BackColor = Theme.TooltipSurface;

            // During live drag updates of the same size on Windows 11, reposition
            // directly without re-applying DWM attributes on every pointer pixel.
            if (IsActuallyVisible && Width == width && Height == height && _usesDwmRounding)
            {
                SetWindowPos(Handle, HwndTopmost, x, y, width, height, SwpNoActivate);
                Invalidate();
                return;
            }

            // Size and position first (hidden), apply DWM rounding and border
            // color before first show, then reveal strictly with SWP_NOACTIVATE.
            SetWindowPos(Handle, HwndTopmost, x, y, width, height, SwpNoActivate);
            _usesDwmRounding = TrayMenuChrome.ApplyWindowRounding(this, cornerRadius, Theme.TooltipBorder);
            SetWindowPos(Handle, HwndTopmost, 0, 0, 0, 0, SwpNoActivate | SwpShowWindow | SwpNoMove | SwpNoSize);
            Invalidate();
        }

        public void HideNoActivate()
        {
            if (IsHandleCreated)
            {
                SetWindowPos(
                    Handle,
                    IntPtr.Zero,
                    0,
                    0,
                    0,
                    0,
                    SwpNoSize | SwpNoMove | SwpNoZOrder | SwpNoActivate | SwpHideWindow);
            }
        }

        /// <summary>Runs OnPaint against an arbitrary surface, for verification.</summary>
        public void PaintInto(Graphics graphics)
        {
            _paintingForCapture = true;
            try
            {
                using var args = new PaintEventArgs(graphics, new Rectangle(Point.Empty, ClientSize));
                OnPaint(args);
            }
            finally
            {
                _paintingForCapture = false;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            ThemePainter.PrepareHighQuality(g);
            // Keep grayscale anti-aliasing for text so CaptureTo (32-bit surface)
            // and live display render identically without ClearType fringes.
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;

            var padX = S(10);
            var chipGap = S(8);
            var chipPadX = S(6);
            var chipPadY = S(2);
            var radius = S(8);
            var chipRadius = S(4);

            if (_usesDwmRounding && !_paintingForCapture)
            {
                // On Windows 11, DWM owns the rounded clip, shadow, and crisp 1px
                // outer border (DWMWA_BORDER_COLOR), so fill the full client rect
                // with zero transparent corner clear or fighting GDI+ stroke.
                var fullRect = new Rectangle(0, 0, Math.Max(1, Width), Math.Max(1, Height));
                using var bgBrush = new System.Drawing.Drawing2D.LinearGradientBrush(
                    fullRect,
                    Theme.TooltipSurfaceTop,
                    Theme.TooltipSurface,
                    System.Drawing.Drawing2D.LinearGradientMode.Vertical);
                g.FillRectangle(bgBrush, fullRect);
                using var specPen = new Pen(Theme.TooltipSpecularity, 1f);
                g.DrawLine(specPen, 0, 0, Math.Max(0, Width - 1), 0);
            }
            else
            {
                g.Clear(_paintingForCapture ? Color.Transparent : Theme.TooltipSurface);
                var bounds = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
                using var path = ThemePainter.RoundedRect(bounds, radius);
                using (var bgBrush = new System.Drawing.Drawing2D.LinearGradientBrush(
                    bounds,
                    Theme.TooltipSurfaceTop,
                    Theme.TooltipSurface,
                    System.Drawing.Drawing2D.LinearGradientMode.Vertical))
                {
                    g.FillPath(bgBrush, path);
                }

                var state = g.Save();
                g.SetClip(path, System.Drawing.Drawing2D.CombineMode.Intersect);
                if (Width > radius * 2 + 2)
                {
                    using var specPen = new Pen(Theme.TooltipSpecularity, 1f);
                    g.DrawLine(specPen, radius, 1, Width - radius, 1);
                }
                g.Restore(state);

                using var borderPen = new Pen(Theme.TooltipBorder, 1f);
                g.DrawPath(borderPen, path);
            }

            using var textBrush = new SolidBrush(Theme.Text);
            using var textFormat = new StringFormat(StringFormat.GenericTypographic)
            {
                Alignment = StringAlignment.Near,
                LineAlignment = StringAlignment.Center,
                FormatFlags = _wrap ? 0 : StringFormatFlags.NoWrap,
            };
            var textRect = new RectangleF(padX, 0, Math.Max(1, _textSize.Width + S(2)), Height);
            g.DrawString(_text, _textFont!, textBrush, textRect, textFormat);

            if (_shortcut is null)
            {
                return;
            }

            var chipW = _chipSize.Width + chipPadX * 2;
            var chipH = _chipSize.Height + chipPadY * 2;
            var chipRect = new Rectangle(
                Math.Max(padX + _textSize.Width + chipGap, Width - padX - chipW),
                Math.Max(0, (Height - chipH) / 2),
                chipW,
                chipH);

            ThemePainter.FillRounded(g, chipRect, chipRadius, Theme.TooltipChipFill);
            ThemePainter.DrawRounded(g, chipRect, chipRadius, Theme.TooltipChipBorder, 1f);
            using var chipBrush = new SolidBrush(Theme.TooltipChipText);
            using var chipFormat = new StringFormat(StringFormat.GenericTypographic)
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center,
                FormatFlags = StringFormatFlags.NoWrap,
            };
            g.DrawString(_shortcut, _chipFont!, chipBrush, chipRect, chipFormat);
        }

        protected override void WndProc(ref Message m)
        {
            const int WmMouseActivate = 0x0021;
            const int MaNoActivate = 3;
            const int WmNcHitTest = 0x0084;
            const int HtTransparent = -1;

            if (m.Msg == WmMouseActivate)
            {
                m.Result = new IntPtr(MaNoActivate);
                return;
            }
            if (m.Msg == WmNcHitTest)
            {
                m.Result = new IntPtr(HtTransparent);
                return;
            }
            base.WndProc(ref m);
        }

        private const uint SwpNoSize = 0x0001;
        private const uint SwpNoMove = 0x0002;
        private const uint SwpNoZOrder = 0x0004;
        private const uint SwpNoActivate = 0x0010;
        private const uint SwpShowWindow = 0x0040;
        private const uint SwpHideWindow = 0x0080;
        private static readonly IntPtr HwndTopmost = new(-1);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetWindowPos(
            IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
        private static extern bool IsWindowVisible(IntPtr hWnd);
    }
}
