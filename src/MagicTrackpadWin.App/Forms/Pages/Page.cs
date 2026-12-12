using MagicTrackpadWin.App.Forms.Ui;
using MagicTrackpadWin.Core.Config;

namespace MagicTrackpadWin.App.Forms.Pages;

/// <summary>画面を作り直しても残しておきたい、見る所の選び方。</summary>
internal sealed class PageMemory
{
    /// <summary>「ジェスチャ」の「本数で分ける」で選んでいる指の本数。</summary>
    public int Fingers { get; set; } = 3;

    /// <summary>「ジェスチャ」の「一覧」で選んでいる操作。「3本指で動かす」は、ドラッグで表す。</summary>
    public GestureKind Kind { get; set; } = GestureKind.ThreeFingerDrag;

    /// <summary>「細かい判定の調整」を開いている場所の名前。</summary>
    public HashSet<string> OpenTuning { get; } = [];

    /// <summary>「すべての項目」で開いている分類。</summary>
    public SettingSection? Section { get; set; }
}

/// <summary>窓の右側に出す画面。項目を切り替えるたびに作る。</summary>
internal abstract class Page : Control
{
    protected Page(IShell shell)
    {
        Shell = shell;
        Kit = new PageKit(shell);
        SetStyle(ControlStyles.Selectable, false);
        BackColor = UiStyle.Face;
        Main = new Sheet(shell.Style);
        Controls.Add(Main);
    }

    /// <summary>中身の面。ホイールと PageUp・PageDown で動く。</summary>
    public Sheet Main { get; }

    protected IShell Shell { get; }

    protected PageKit Kit { get; }

    protected AppHost Host => Shell.Host;

    /// <summary>設定か担当が変わったので、映し直す。</summary>
    public virtual void Sync() => Main.Sync();

    /// <summary>状態やログを映し直す（1秒に1〜2回呼ばれる）。</summary>
    public virtual void ShowStatus()
    {
    }

    /// <summary>触れている指を映し直す（1秒に20回呼ばれる）。</summary>
    public virtual void ShowTouch()
    {
    }

    /// <summary>面を置く。面が何枚もある画面が上書きする（画面を作っている途中にも呼ばれる）。</summary>
    protected virtual void Place(Rectangle area) => Main.Bounds = area;

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        Place(ClientRectangle);
    }
}
