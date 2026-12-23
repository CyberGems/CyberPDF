using CyberPDF.Common.I18n;
using CyberPDF.UI.Services;
using CyberPDF.UI.Theming;

namespace CyberPDF.UI.Controls;

internal enum UpdateNoticePhase
{
    Available,
    Downloading,
    Ready,
    Installing,
    Error,
}

/// <summary>
/// Floating update notice for CyberPDF, following the suite pattern: installed
/// and available version badges, release notes, download progress and the
/// actions to download, install, skip or open the release page.
/// </summary>
internal sealed class UpdateNoticeWindow : Form
{
    private readonly Panel _header = new();
    private readonly Label _titleLabel = new();
    private readonly Panel _wordmarkPanel = new();
    private readonly ToolButton _closeButton = new();
    private readonly Panel _iconPanel = new();
    private readonly Panel _badgeRow = new();
    private readonly VersionBadge _installedBadge = new(false);
    private readonly Label _versionArrow = new();
    private readonly VersionBadge _availableBadge = new(true);
    private readonly Label _notesTitle = new();
    private readonly Panel _notesPanel = new();
    private readonly NotesView _notesView = new();
    private readonly UpdateProgressBar _progress = new();
    private readonly Label _statusLabel = new();
    private readonly ToolButton _releaseButton = new();
    private readonly ToolButton _skipButton = new();
    private readonly ToolButton _laterButton = new();
    private readonly KeyHintButton _primaryButton = new();
    private readonly KeyHintButton _cancelButton = new();

    private UpdateCheckResult? _update;
    private UpdateNoticePhase _phase = UpdateNoticePhase.Available;
    private bool _cancelling;

    public event EventHandler? DownloadRequested;
    public event EventHandler? InstallRequested;
    public event EventHandler? CancelDownloadRequested;
    public event EventHandler? SkipRequested;
    public event EventHandler? LaterRequested;
    public event EventHandler? ReleaseRequested;

    public UpdateNoticeWindow()
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96f, 96f);
        Font = new Font("Segoe UI", 9f, FontStyle.Regular, GraphicsUnit.Point);
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        DoubleBuffered = true;
        KeyPreview = true;
        // This is a standalone window with no title bar, so the window title and
        // the header wordmark are what identify it as CyberPDF to the task
        // switcher and to screen readers.
        Text = "CyberPDF · " + Strings.Get("UpdateAvailableHeadline");

        var scale = DeviceDpi <= 0 ? 1f : DeviceDpi / 96f;
        int S(int px) => (int)Math.Round(px * scale);
        ClientSize = new Size(S(480), S(540));

        _header.Bounds = new Rectangle(1, 1, ClientSize.Width - 2, S(40));
        _header.BackColor = Color.Transparent;
        _header.MouseDown += DragMouseDown;
        Controls.Add(_header);

        _iconPanel.Bounds = new Rectangle(S(18), S(10), S(24), S(24));
        _iconPanel.BackColor = Color.Transparent;
        _iconPanel.Paint += (_, e) => BrandIconPainter.Draw(e.Graphics, new Rectangle(0, 0, _iconPanel.Width, _iconPanel.Height));
        _header.Controls.Add(_iconPanel);

        _titleLabel.Bounds = new Rectangle(S(50), S(18), ClientSize.Width - S(100), S(21));
        _titleLabel.BackColor = Color.Transparent;
        _titleLabel.ForeColor = Theme.Text;
        _titleLabel.Font = new Font("Segoe UI", 11.5f, FontStyle.Bold, GraphicsUnit.Point);
        _titleLabel.TextAlign = ContentAlignment.MiddleLeft;
        _titleLabel.Text = Strings.Get("UpdateAvailableHeadline");
        _titleLabel.MouseDown += DragMouseDown;
        _header.Controls.Add(_titleLabel);

        _wordmarkPanel.Bounds = new Rectangle(S(50), S(4), ClientSize.Width - S(100), S(14));
        _wordmarkPanel.BackColor = Color.Transparent;
        _wordmarkPanel.AccessibleName = "CyberPDF";
        _wordmarkPanel.AccessibleRole = AccessibleRole.StaticText;
        _wordmarkPanel.MouseDown += DragMouseDown;
        _wordmarkPanel.Paint += (_, e) =>
        {
            var paintScale = DeviceDpi <= 0 ? 1f : DeviceDpi / 96f;
            BrandIconPainter.DrawWordmark(e.Graphics, 0, 0, _wordmarkPanel.Height, 11.5f * paintScale, GraphicsUnit.Pixel, Theme.Bg);
        };
        _header.Controls.Add(_wordmarkPanel);

        _closeButton.Icon = IconKind.Close;
        _closeButton.Bounds = new Rectangle(_header.Width - S(38), S(6), S(30), S(28));
        _closeButton.IsWindowChrome = true;
        _closeButton.IsDanger = true;
        _closeButton.CornerRadius = 6;
        _closeButton.AccessibleName = Strings.Get("UpdateLater");
        _closeButton.Click += (_, _) => LaterRequested?.Invoke(this, EventArgs.Empty);
        _header.Controls.Add(_closeButton);

        _badgeRow.Bounds = new Rectangle(S(18), S(50), ClientSize.Width - S(36), S(28));
        _badgeRow.BackColor = Color.Transparent;
        Controls.Add(_badgeRow);

        var badgeFont = new Font("Segoe UI", 8.25f, FontStyle.Bold, GraphicsUnit.Point);
        _installedBadge.Font = badgeFont;
        _installedBadge.Height = S(24);
        _versionArrow.Text = "→";
        _versionArrow.Font = new Font("Segoe UI", 9f, FontStyle.Regular, GraphicsUnit.Point);
        _versionArrow.ForeColor = Theme.TextMuted;
        _versionArrow.BackColor = Color.Transparent;
        _versionArrow.AutoSize = true;
        _availableBadge.Font = badgeFont;
        _availableBadge.Height = S(24);
        _badgeRow.Controls.Add(_installedBadge);
        _badgeRow.Controls.Add(_versionArrow);
        _badgeRow.Controls.Add(_availableBadge);

        _notesTitle.Bounds = new Rectangle(S(18), S(88), ClientSize.Width - S(36), S(20));
        _notesTitle.BackColor = Color.Transparent;
        _notesTitle.ForeColor = Theme.Text;
        _notesTitle.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold, GraphicsUnit.Point);
        _notesTitle.Text = Strings.Get("UpdateWhatsNew");
        Controls.Add(_notesTitle);

        _notesPanel.Bounds = new Rectangle(S(18), S(112), ClientSize.Width - S(36), S(238));
        _notesPanel.BackColor = Theme.SurfaceAlt;
        _notesPanel.Padding = new Padding(S(10));
        _notesPanel.Paint += (_, e) => ThemePainter.DrawRounded(e.Graphics, _notesPanel.ClientRectangle, S(8), Theme.Border);
        Controls.Add(_notesPanel);

        _notesView.Dock = DockStyle.Fill;
        _notesView.BackColor = Theme.SurfaceAlt;
        _notesView.Font = new Font("Segoe UI", 9f, FontStyle.Regular, GraphicsUnit.Point);
        _notesPanel.Controls.Add(_notesView);

        _progress.Bounds = new Rectangle(S(18), S(362), ClientSize.Width - S(36), S(6));
        _progress.Visible = false;
        Controls.Add(_progress);

        _statusLabel.Bounds = new Rectangle(S(18), S(374), ClientSize.Width - S(36), S(22));
        _statusLabel.BackColor = Color.Transparent;
        _statusLabel.ForeColor = Theme.TextMuted;
        _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
        Controls.Add(_statusLabel);

        _releaseButton.Text = Strings.Get("UpdateViewRelease");
        _releaseButton.Icon = IconKind.Open;
        _releaseButton.Bounds = new Rectangle(S(18), S(404), S(190), S(30));
        _releaseButton.CornerRadius = 6;
        _releaseButton.AccessibleName = Strings.Get("UpdateViewRelease");
        _releaseButton.Click += (_, _) => ReleaseRequested?.Invoke(this, EventArgs.Empty);
        Controls.Add(_releaseButton);

        _skipButton.Text = Strings.Get("UpdateSkip");
        _skipButton.Bounds = new Rectangle(S(18), S(486), S(150), S(34));
        _skipButton.ShowBorder = true;
        _skipButton.CornerRadius = 6;
        _skipButton.AccessibleName = Strings.Get("UpdateSkip");
        _skipButton.Click += (_, _) => SkipRequested?.Invoke(this, EventArgs.Empty);
        Controls.Add(_skipButton);

        _laterButton.Text = Strings.Get("UpdateLater");
        _laterButton.Bounds = new Rectangle(S(176), S(486), S(96), S(34));
        _laterButton.ShowBorder = true;
        _laterButton.CornerRadius = 6;
        _laterButton.AccessibleName = Strings.Get("UpdateLater");
        _laterButton.Click += (_, _) => LaterRequested?.Invoke(this, EventArgs.Empty);
        Controls.Add(_laterButton);

        _primaryButton.Bounds = new Rectangle(S(280), S(486), S(182), S(34));
        _primaryButton.KeyLabel = "↵";
        _primaryButton.Click += (_, _) => PrimaryRequested();
        Controls.Add(_primaryButton);

        _cancelButton.Text = Strings.Get("UpdateCancel");
        _cancelButton.Bounds = new Rectangle(S(322), S(486), S(140), S(34));
        _cancelButton.KeyLabel = "Esc";
        _cancelButton.Visible = false;
        _cancelButton.AccessibleName = Strings.Get("UpdateCancel");
        _cancelButton.Click += (_, _) => CancelDownloadRequested?.Invoke(this, EventArgs.Empty);
        Controls.Add(_cancelButton);

        Paint += (_, e) => ThemePainter.DrawRounded(e.Graphics, ClientRectangle, S(10), Theme.BorderStrong);
        Theme.Changed += OnThemeChanged;
    }

    private void OnThemeChanged()
    {
        if (IsDisposed)
        {
            return;
        }
        if (InvokeRequired)
        {
            BeginInvoke(OnThemeChanged);
            return;
        }
        _iconPanel.Invalidate();
        _wordmarkPanel.Invalidate();
        Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Theme.Changed -= OnThemeChanged;
        }
        base.Dispose(disposing);
    }

    public void Render(
        UpdateCheckResult update,
        UpdateNoticePhase phase,
        UpdateDownloadProgress progress,
        bool cancelling,
        string? errorMessage)
    {
        _update = update;
        _phase = phase;
        _cancelling = cancelling;

        _installedBadge.Text = "v" + update.CurrentVersion;
        _availableBadge.Text = "v" + update.LatestVersionLabel;
        PositionBadges();
        _installedBadge.AccessibleName = Strings.Format("InstalledVersion", update.CurrentVersion);
        _availableBadge.AccessibleName = Strings.Format("AvailableVersion", update.LatestVersionLabel);
        var highlights = ReleaseNotes.Highlights(update.Notes, Strings.Current);
        _notesView.AccessibleName = _notesTitle.Text;
        _notesView.SetNotes(highlights.Length == 0
            ? [Strings.Get("UpdateNotesUnavailable")]
            : highlights);

        _progress.Visible = phase is UpdateNoticePhase.Downloading or UpdateNoticePhase.Installing;
        _progress.Value = progress.Total is > 0
            ? Math.Clamp((double)progress.Downloaded / progress.Total.Value, 0, 1)
            : 0;
        _cancelButton.Visible = phase == UpdateNoticePhase.Downloading;
        _primaryButton.Visible = phase != UpdateNoticePhase.Downloading && phase != UpdateNoticePhase.Installing;
        _skipButton.Visible = phase == UpdateNoticePhase.Available;
        _laterButton.Visible = phase != UpdateNoticePhase.Installing;

        switch (phase)
        {
            case UpdateNoticePhase.Available:
                _statusLabel.ForeColor = Theme.TextMuted;
                _statusLabel.Text = update.IsPortable
                    ? Strings.Get("UpdatePortableHint")
                    : Strings.Get("UpdateAvailableHint");
                _primaryButton.Text = Strings.Get(update.IsPortable ? "UpdateDownloadPortable" : "UpdateDownload");
                _primaryButton.Icon = update.IsPortable ? IconKind.Open : IconKind.Save;
                _primaryButton.AccessibleName = _primaryButton.Text;
                break;
            case UpdateNoticePhase.Downloading:
                _statusLabel.ForeColor = Theme.TextMuted;
                var percent = progress.Total is > 0
                    ? (int)Math.Round((double)progress.Downloaded / progress.Total.Value * 100)
                    : 0;
                _statusLabel.Text = cancelling
                    ? Strings.Get("UpdateCancelling")
                    : Strings.Format("UpdateDownloading", percent);
                break;
            case UpdateNoticePhase.Ready:
                _statusLabel.ForeColor = Theme.Accent;
                _statusLabel.Text = Strings.Get("UpdateReady");
                _primaryButton.Text = Strings.Get("UpdateInstall");
                _primaryButton.Icon = IconKind.Check;
                _primaryButton.AccessibleName = _primaryButton.Text;
                break;
            case UpdateNoticePhase.Installing:
                _statusLabel.ForeColor = Theme.Accent;
                _statusLabel.Text = Strings.Get("UpdateInstalling");
                break;
            case UpdateNoticePhase.Error:
                _statusLabel.ForeColor = Theme.DangerText;
                _statusLabel.Text = errorMessage ?? Strings.Get("UpdateDownloadFailed");
                _primaryButton.Text = Strings.Get("UpdateRetry");
                _primaryButton.Icon = IconKind.Reload;
                _primaryButton.AccessibleName = _primaryButton.Text;
                break;
        }
    }

    /// <summary>
    /// Re-reads the labels set once in the constructor. Dynamic content is
    /// re-rendered by the owner through <see cref="Render"/>, which already has
    /// the current update state and the localized error text.
    /// </summary>
    public void RefreshLanguage()
    {
        Text = "CyberPDF · " + Strings.Get("UpdateAvailableHeadline");
        _titleLabel.Text = Strings.Get("UpdateAvailableHeadline");
        _closeButton.AccessibleName = Strings.Get("UpdateLater");
        _notesTitle.Text = Strings.Get("UpdateWhatsNew");
        _releaseButton.Text = Strings.Get("UpdateViewRelease");
        _releaseButton.AccessibleName = _releaseButton.Text;
        _skipButton.Text = Strings.Get("UpdateSkip");
        _skipButton.AccessibleName = _skipButton.Text;
        _laterButton.Text = Strings.Get("UpdateLater");
        _laterButton.AccessibleName = _laterButton.Text;
        _cancelButton.Text = Strings.Get("UpdateCancel");
        _cancelButton.AccessibleName = _cancelButton.Text;
    }

    /// <summary>Visible labels captured for the localization regression test.</summary>
    internal (string NotesTitle, string Status, string Primary) LocalizedTextForTest =>
        (_notesTitle.Text, _statusLabel.Text, _primaryButton.Text);

    /// <summary>App name exposed by the painted header wordmark, captured for tests.</summary>
    internal string WordmarkAccessibleNameForTest => _wordmarkPanel.AccessibleName ?? string.Empty;

    /// <summary>Scrolls the notes list, used by the <c>--update-notice</c> probe.</summary>
    internal void ScrollNotesForTest(int offset) => _notesView.ScrollBy(offset);

    public void Present(IWin32Window? owner, bool activate)
    {
        if (!Visible)
        {
            if (owner is null)
            {
                Show();
            }
            else
            {
                Show(owner);
            }
        }

        if (activate)
        {
            Activate();
            BringToFront();
        }
    }

    private void PrimaryRequested()
    {
        if (_update is null)
        {
            return;
        }

        if (_phase == UpdateNoticePhase.Ready)
        {
            InstallRequested?.Invoke(this, EventArgs.Empty);
            return;
        }

        DownloadRequested?.Invoke(this, EventArgs.Empty);
    }

    private void PositionBadges()
    {
        var scale = DeviceDpi <= 0 ? 1f : DeviceDpi / 96f;
        var gap = (int)Math.Round(8 * scale);
        var padding = (int)Math.Round(16 * scale);
        var installedWidth = TextRenderer.MeasureText(_installedBadge.Text, _installedBadge.Font).Width + padding;
        var availableWidth = TextRenderer.MeasureText(_availableBadge.Text, _availableBadge.Font).Width + padding;
        var arrowWidth = TextRenderer.MeasureText(_versionArrow.Text, _versionArrow.Font).Width;
        var total = installedWidth + gap + arrowWidth + gap + availableWidth;
        var x = Math.Max(0, (_badgeRow.Width - total) / 2);
        var y = Math.Max(0, (_badgeRow.Height - _installedBadge.Height) / 2);
        _installedBadge.Bounds = new Rectangle(x, y, installedWidth, _installedBadge.Height);
        _versionArrow.Bounds = new Rectangle(x + installedWidth + gap, (_badgeRow.Height - _versionArrow.Height) / 2, arrowWidth, _versionArrow.Height);
        _availableBadge.Bounds = new Rectangle(_versionArrow.Right + gap, y, availableWidth, _availableBadge.Height);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            LaterRequested?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
            return;
        }

        // The Enter badge on the primary button is a promise: Enter must run
        // the same action the button runs, and only in the phases that offer
        // it (Available, Ready and Error; hidden while downloading or
        // installing). KeyHintButton.OnKeyDown already fires the click when
        // the button itself has focus, so only the form-level path reaches here.
        if (e.KeyCode == Keys.Enter && _phase is not (UpdateNoticePhase.Downloading or UpdateNoticePhase.Installing) && ActiveControl is not KeyHintButton)
        {
            PrimaryRequested();
            e.Handled = true;
        }
        base.OnKeyDown(e);
    }

    private void DragMouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left)
        {
            return;
        }
        ReleaseCapture();
        SendMessage(Handle, 0x00A1, 2, IntPtr.Zero);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern IntPtr SendMessage(IntPtr hWnd, int message, IntPtr wParam, IntPtr lParam);

    private sealed class UpdateProgressBar : Panel
    {
        private double _value;

        public UpdateProgressBar()
        {
            BackColor = Color.Transparent;
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer,
                true);
        }

        public double Value
        {
            get => _value;
            set
            {
                _value = Math.Clamp(value, 0, 1);
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var rect = ClientRectangle;
            var radius = Math.Max(2, rect.Height / 2);
            ThemePainter.FillRounded(e.Graphics, rect, radius, Theme.SurfaceAlt);
            var fillWidth = (int)Math.Round(rect.Width * _value);
            if (fillWidth > 0)
            {
                ThemePainter.FillRounded(e.Graphics, new Rectangle(rect.X, rect.Y, fillWidth, rect.Height), radius, Theme.Accent);
            }
            ThemePainter.DrawRounded(e.Graphics, rect, radius, Theme.Border);
        }
    }
}
