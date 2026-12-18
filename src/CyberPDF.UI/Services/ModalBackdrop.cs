using CyberPDF.UI.Theming;

namespace CyberPDF.UI.Services;

/// <summary>
/// Dims the owner window behind a modal dialog, matching the suite modal veil:
/// the background drops in contrast while the dialog stays crisp. The veil is a
/// borderless layered window owned by the main window, shown just before the
/// modal and closed with it. It never activates or takes input.
/// </summary>
internal static class ModalBackdrop
{
    internal const double DarkDimOpacity = 0.52;
    internal const double LightDimOpacity = 0.36;

    internal static DialogResult ShowDialog(Form owner, Form dialog)
    {
        using var backdrop = CreateBackdrop(owner);
        backdrop.Show(owner);
        try
        {
            return dialog.ShowDialog(owner);
        }
        finally
        {
            backdrop.Close();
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

    private sealed class BackdropForm : Form
    {
        private const int WmMouseActivate = 0x0021;
        private const int MaNoActivate = 3;

        private readonly Form _owner;

        public BackdropForm(Form owner)
        {
            _owner = owner;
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

        protected override void WndProc(ref Message m)
        {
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
                _owner.Move -= FollowOwner;
                _owner.Resize -= FollowOwner;
            }
            base.Dispose(disposing);
        }
    }
}
