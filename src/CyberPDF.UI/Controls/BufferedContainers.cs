namespace CyberPDF.UI.Controls;

/// <summary>
/// Double-buffered container panels that clip their child controls so chrome
/// strips and toolbars repaint cleanly without background-erase flicker.
/// </summary>
internal sealed class BufferedPanel : Panel
{
    private const int WsClipChildren = 0x02000000;

    public BufferedPanel()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw
            | ControlStyles.UserPaint,
            true);
        UpdateStyles();
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.Style |= WsClipChildren;
            return cp;
        }
    }
}

/// <summary>
/// Double-buffered <see cref="FlowLayoutPanel"/> with <c>WS_CLIPCHILDREN</c> so
/// toolbar and search pill layouts never flash erased rectangles on resize or restore.
/// </summary>
internal sealed class BufferedFlowLayoutPanel : FlowLayoutPanel
{
    private const int WsClipChildren = 0x02000000;

    public BufferedFlowLayoutPanel()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw
            | ControlStyles.UserPaint,
            true);
        UpdateStyles();
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.Style |= WsClipChildren;
            return cp;
        }
    }
}
