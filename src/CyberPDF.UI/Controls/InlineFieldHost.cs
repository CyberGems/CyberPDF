using CyberPDF.UI.Theming;

namespace CyberPDF.UI.Controls;

/// <summary>
/// Rounded themed container wrapping an inline <see cref="UndoableTextBox"/>
/// (such as the status-bar page jump or custom zoom fields) with live
/// focus (<see cref="Theme.Accent"/>) and validation (<see cref="Theme.DangerHover"/>)
/// border states matching <see cref="ExtractPagesDialog"/>.
/// </summary>
public sealed class InlineFieldHost : Panel
{
    private float _scale = 1f;
    private bool _isValid = true;
    private Func<string, bool>? _validator;

    public InlineFieldHost(UndoableTextBox input)
    {
        ArgumentNullException.ThrowIfNull(input);
        Input = input;
        Visible = false;
        BackColor = Theme.Surface;
        DoubleBuffered = true;
        SetStyle(
            ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.UserPaint
            | ControlStyles.ResizeRedraw,
            true);

        input.BorderStyle = BorderStyle.None;
        input.BackColor = Theme.Canvas;
        input.ForeColor = Theme.Text;
        input.TextChanged += (_, _) => Revalidate();
        input.GotFocus += (_, _) => Invalidate();
        input.LostFocus += (_, _) => Invalidate();

        Controls.Add(input);
        SizeChanged += (_, _) => LayoutInput();
    }

    public UndoableTextBox Input { get; }

    public Func<string, bool>? Validator
    {
        get => _validator;
        set
        {
            _validator = value;
            Revalidate();
        }
    }

    public bool IsValid => _isValid;

    public float ScaleFactor
    {
        get => _scale;
        set
        {
            var clamped = Math.Max(0.5f, value);
            if (Math.Abs(_scale - clamped) <= 0.001f)
            {
                return;
            }
            _scale = clamped;
            LayoutInput();
            Invalidate();
        }
    }

    public void Revalidate()
    {
        var nextValid = _validator is null || _validator(Input.Text);
        if (_isValid != nextValid)
        {
            _isValid = nextValid;
        }
        Invalidate();
    }

    public void RefreshTheme()
    {
        BackColor = Theme.Surface;
        Input.BackColor = Theme.Canvas;
        Input.ForeColor = Theme.Text;
        Invalidate();
    }

    public void LayoutInput()
    {
        var padX = Math.Max(4, (int)Math.Round(6 * _scale));
        var boxH = Math.Max(14, Input.PreferredHeight);
        var innerW = Math.Max(16, Width - padX * 2);
        var top = Math.Max(1, (Height - boxH) / 2);
        Input.Bounds = new Rectangle(padX, top, innerW, boxH);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        ThemePainter.PrepareHighQuality(g);
        g.Clear(Theme.Surface);

        if (Width <= 2 || Height <= 2)
        {
            return;
        }

        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        var radius = Math.Max(4, (int)Math.Round(6 * _scale));
        var hasText = !string.IsNullOrWhiteSpace(Input.Text);
        var isInvalid = !_isValid && hasText;
        var borderColor = isInvalid
            ? Theme.DangerHover
            : Input.Focused
                ? Theme.Accent
                : Theme.BorderStrong;
        var borderWidth = (Input.Focused || isInvalid) ? 1.5f : 1f;

        ThemePainter.FillRounded(g, rect, radius, Theme.Canvas);
        ThemePainter.DrawRounded(g, rect, radius, borderColor, borderWidth);
    }
}
