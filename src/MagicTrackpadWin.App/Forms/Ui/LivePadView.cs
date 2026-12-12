using MagicTrackpadWin.Core.Input;
using MagicTrackpadWin.Core.Ui;

namespace MagicTrackpadWin.App.Forms.Ui;

/// <summary>いま触れている指を映す板。指を離したあとは、最後に触れていた場所を薄く残す。</summary>
internal sealed class LivePadView : Control, IPart
{
    /// <summary>板の大きさ（mm。トラックパッドの実物と同じ比率）。</summary>
    private const float PlateWidth = 160;
    private const float PlateHeight = 115;

    private static readonly Color Edge = UiStyle.Hex("#BCC3CB");

    private readonly UiStyle _style;
    private readonly LivePad _pad = new();
    private bool _active = true;

    /// <param name="width">板の幅（拡大率100%のとき）。</param>
    public LivePadView(UiStyle style, double width)
    {
        _style = style;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        Extent = new Size(style.Px(width), HeightFor(style.Px(width)));
        AccessibleName = "トラックパッドに触れている指";
        AccessibleRole = AccessibleRole.Graphic;
    }

    public Size Extent { get; }

    public Size Outset => Size.Empty;

    /// <summary>いま触れている指の数。</summary>
    public int Fingers => _pad.Fingers;

    /// <summary>幅に対する高さ。</summary>
    public static int HeightFor(int width) => (int)MathF.Round(width * PlateHeight / PlateWidth);

    public void Sync()
    {
    }

    /// <summary>届いたデータを映す。</summary>
    /// <param name="active">ジェスチャが働いているか。止まっている間は、指を灰色で映す。</param>
    public void Show(TouchFrame? frame, bool active)
    {
        if (_pad.Update(frame) || active != _active)
        {
            _active = active;
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.Smooth().ScaleTransform(Width / PlateWidth, Width / PlateWidth);
        TrackpadPlate.Draw(g, new RectangleF(0.8f, 0.8f, PlateWidth - 1.6f, PlateHeight - 1.6f), 11, Edge, 1.6f);
        var color = _active ? _style.Accent : GestureFigure.Gray;
        using var glow = new SolidBrush(Color.FromArgb(41, color)); // 不透明度 .16
        using var dot = new SolidBrush(Color.FromArgb(_pad.Touching ? 230 : 89, color)); // 触れている間 .9、離したあと .35
        foreach (var p in _pad.Points)
        {
            if (_pad.Touching)
            {
                g.FillCircle(glow, (float)p.X, (float)p.Y, 13);
            }

            g.FillCircle(dot, (float)p.X, (float)p.Y, 7.5f);
        }
    }
}
