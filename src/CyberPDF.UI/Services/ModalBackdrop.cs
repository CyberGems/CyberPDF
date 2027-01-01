using CyberPDF.UI.Theming;

namespace CyberPDF.UI.Services;

/// <summary>
/// Dims the owner window behind a modal dialog, matching the suite modal veil:
/// the background drops in contrast while the dialog stays crisp. The veil is a
/// borderless layered window owned by the main window, cloaked until the paired
/// dialog finishes painting so both appear and disappear on the same DWM frame.
/// </summary>
internal static class ModalBackdrop
{
    internal const double DarkDimOpacity = 0.52;
    internal const double LightDimOpacity = 0.36;

    private static readonly Dictionary<Form, BackdropForm> ActiveBackdrops = [];

    internal static DialogResult ShowDialog(Form owner, Form dialog, bool closeOnBackdropClick = false)
    {
        using var backdrop = (BackdropForm)CreateBackdrop(owner);
        backdrop.StartCloaked = true;
        if (closeOnBackdropClick)
        {
            backdrop.CloseOnClick = true;
            backdrop.OnBackdropClicked = () =>
            {
                if (!dialog.IsDisposed && dialog.Visible)
                {
                    dialog.BeginInvoke(() =>
                    {
                        if (!dialog.IsDisposed)
                        {
                            dialog.Close();
                        }
                    });
                }
            };
        }
        ActiveBackdrops[dialog] = backdrop;

        EventHandler shownFallback = (_, _) =>
        {
            if (!backdrop.IsDisposed && backdrop.IsCloaked)
            {
                backdrop.Uncloak();
            }
        };

        FormClosingEventHandler closingSync = (_, e) =>
        {
            if (e.Cancel)
            {
                return;
            }
            if (dialog.IsHandleCreated && !dialog.IsDisposed)
            {
                DwmWindow.TrySetCloaked(dialog.Handle, true);
            }
            if (!backdrop.IsDisposed)
            {
                backdrop.Cloak();
                if (backdrop.Visible)
                {
                    backdrop.Hide();
                }
            }
        };

        dialog.Shown += shownFallback;
        dialog.FormClosing += closingSync;
        backdrop.Show(owner);
        try
        {
            return dialog.ShowDialog(owner);
        }
        finally
        {
            dialog.Shown -= shownFallback;
            dialog.FormClosing -= closingSync;
            ActiveBackdrops.Remove(dialog);
            backdrop.Close();
        }
    }

    /// <summary>
    /// Reveals a cloaked modal dialog and its paired backdrop veil together on
    /// the same DWM frame so neither leads the other.
    /// </summary>
    /// <summary>
    /// Temporarily clears the veil so live appearance changes can be seen on
    /// the owner window behind the settings dialog. The veil returns on its own
    /// after a short preview window.
    /// </summary>
    internal static void Peek(Form dialog, int durationMs = 1200)
    {
        if (!ActiveBackdrops.TryGetValue(dialog, out var backdrop) || backdrop.IsDisposed)
        {
            return;
        }
        backdrop.Peek(durationMs);
    }

    /// <summary>
    /// Clears the veil on pointer down and keeps it clear until the caller
    /// releases the hold, with no idle timeout while the pointer stays down.
    /// </summary>
    internal static void HoldPeek(Form dialog)
    {
        if (!ActiveBackdrops.TryGetValue(dialog, out var backdrop) || backdrop.IsDisposed)
        {
            return;
        }
        backdrop.HoldPeek();
    }

    /// <summary>
    /// Ends a pointer hold and restores the veil after the release linger so
    /// the final appearance value stays visible.
    /// </summary>
    internal static void ReleasePeek(Form dialog, int delayMs = 120)
    {
        if (!ActiveBackdrops.TryGetValue(dialog, out var backdrop) || backdrop.IsDisposed)
        {
            return;
        }
        backdrop.ReleasePeek(delayMs);
    }

    internal static void RevealWithDialog(Form dialog)
    {
        if (ActiveBackdrops.TryGetValue(dialog, out var backdrop)
            && !backdrop.IsDisposed
            && backdrop.IsHandleCreated)
        {
            backdrop.Uncloak();
        }
        if (dialog.IsHandleCreated && !dialog.IsDisposed)
        {
            DwmWindow.TrySetCloaked(dialog.Handle, false);
        }
    }

    internal static Form CreateBackdrop(Form owner)
    {
        var backdrop = new BackdropForm(owner)
        {
            Owner = owner,
            StartPosition = FormStartPosition.Manual,
            Bounds = owner.Bounds,
            Opacity = Theme.IsDark ? DarkDimOpacity : LightDimOpacity,
        };
        return backdrop;
    }

    internal sealed class BackdropForm : Form
    {
        private const int WmMouseActivate = 0x0021;
        private const int WmSetCursor = 0x0020;
        private const int WmLButtonDown = 0x0201;
        private const int WmRButtonDown = 0x0204;
        private const int MaNoActivate = 3;

        private readonly Form _owner;
        private readonly System.Windows.Forms.Timer _peekTimer = new();
        private bool _cloaked;
        private bool _holdingPeek;
        private double _restoreOpacity;

        public BackdropForm(Form owner)
        {
            _owner = owner;
            _restoreOpacity = Theme.IsDark ? DarkDimOpacity : LightDimOpacity;
            _peekTimer.Tick += (_, _) =>
            {
                _peekTimer.Stop();
                _holdingPeek = false;
                RestoreDim();
            };
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            MinimizeBox = false;
            MaximizeBox = false;
            ControlBox = false;
            BackColor = Color.Black;
            Cursor = Cursors.Default;
            owner.Move += FollowOwner;
            owner.Resize += FollowOwner;
        }

        internal bool StartCloaked { get; set; }

        internal bool CloseOnClick { get; set; }

        internal Action? OnBackdropClicked { get; set; }

        internal bool IsCloaked => _cloaked;

        internal void Peek(int durationMs)
        {
            if (IsDisposed || _holdingPeek)
            {
                return;
            }
            HideDim();
            _peekTimer.Stop();
            _peekTimer.Interval = Math.Max(1, durationMs);
            _peekTimer.Start();
        }

        internal void HoldPeek()
        {
            if (IsDisposed)
            {
                return;
            }
            _peekTimer.Stop();
            HideDim();
            _holdingPeek = true;
        }

        internal void ReleasePeek(int delayMs)
        {
            if (IsDisposed)
            {
                return;
            }
            _holdingPeek = false;
            _peekTimer.Stop();
            if (delayMs <= 0)
            {
                RestoreDim();
                return;
            }
            _peekTimer.Interval = Math.Max(1, delayMs);
            _peekTimer.Start();
        }

        internal void RestoreDim()
        {
            _holdingPeek = false;
            _peekTimer.Stop();
            if (!IsDisposed)
            {
                Opacity = _restoreOpacity;
            }
        }

        private void HideDim()
        {
            if (Opacity > 0)
            {
                _restoreOpacity = Opacity;
            }
            Opacity = 0;
        }

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE
                cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DwmWindow.TrySetTransitionsForcedDisabled(Handle, disabled: true);
            if (StartCloaked)
            {
                _cloaked = DwmWindow.TrySetCloaked(Handle, true);
            }
        }

        internal void Cloak()
        {
            if (IsHandleCreated && !IsDisposed)
            {
                _cloaked = DwmWindow.TrySetCloaked(Handle, true);
            }
        }

        internal void Uncloak()
        {
            if (_cloaked && IsHandleCreated && !IsDisposed)
            {
                DwmWindow.TrySetCloaked(Handle, false);
            }
            _cloaked = false;
        }

        protected override void WndProc(ref Message m)
        {
            if (CloseOnClick && m.Msg == WmSetCursor)
            {
                var mouseMsg = (int)((m.LParam.ToInt64() >> 16) & 0xFFFF);
                if (mouseMsg is WmLButtonDown or WmRButtonDown)
                {
                    OnBackdropClicked?.Invoke();
                    m.Result = (IntPtr)1;
                    return;
                }
            }
            if (CloseOnClick && m.Msg is WmLButtonDown or WmRButtonDown)
            {
                OnBackdropClicked?.Invoke();
                return;
            }
            if (m.Msg == WmMouseActivate)
            {
                m.Result = (IntPtr)MaNoActivate;
                return;
            }
            base.WndProc(ref m);
        }

        private void FollowOwner(object? sender, EventArgs e)
        {
            if (!IsDisposed && !_owner.IsDisposed && _owner.Visible)
            {
                Bounds = _owner.Bounds;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _peekTimer.Stop();
                _peekTimer.Dispose();
                Uncloak();
                _owner.Move -= FollowOwner;
                _owner.Resize -= FollowOwner;
            }
            base.Dispose(disposing);
        }
    }
}
