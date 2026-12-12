using MagicTrackpadWin.App.Forms.Pages;
using MagicTrackpadWin.App.Forms.Ui;
using MagicTrackpadWin.Core.Config;
using MagicTrackpadWin.Platform.SystemIntegration;

namespace MagicTrackpadWin.App.Forms;

/// <summary>
/// アプリの窓。左に項目、右に選んだ項目の画面を出す。
/// 画面は設定の写しを持たず、いつも <see cref="AppHost.Settings"/> を読む。変えたらすぐに反映する。
/// </summary>
internal sealed class MainForm : Form, IShell, IMessageFilter
{
    private const int TouchIntervalMs = 50;
    private const int StatusIntervalMs = 700;
    private const int WmLeftDown = 0x0201, WmRightDown = 0x0204;

    private readonly AppHost _host;
    private readonly System.Windows.Forms.Timer _touchTimer = new() { Interval = TouchIntervalMs };
    private readonly System.Windows.Forms.Timer _statusTimer = new() { Interval = StatusIntervalMs };
    private readonly PageMemory _memory = new();
    private UiStyle _style;
    private SidePanel _side;
    private ChangeBand _band;
    private Page _page;
    private WindowPage _current = WindowPage.Gestures;
    private (bool Sharing, WindowsTouchpadState Windows) _owners;

    /// <summary>この画面で変えて、まだ戻せる回数。</summary>
    private int _steps;

    /// <summary>この窓から設定を変えている途中か（メニューなど、ほかからの変更と分けるため）。</summary>
    private bool _changing;

    /// <summary>最後に設定を変えた部品。「元に戻す」を押したあと、キーボードの選択をここへ返す。</summary>
    private Control? _changed;

    public MainForm(AppHost host, WindowsAppearance appearance)
    {
        _host = host;
        _style = new UiStyle(DeviceDpi, appearance);
        SuspendLayout(); // 大きさや拡大のしかたを決めるたびに OnLayout が呼ばれるので、中身がそろうまで待たせる
        Text = "MagicTrackpadWin";
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = UiStyle.Face;
        _owners = (host.SharingWithWindows, host.WindowsTouchpad);
        Dress();
        SetFirstSize();
        ResumeLayout(true);

        _host.SettingsChanged += OnSettingsChanged;
        _touchTimer.Tick += (_, _) => _side.ShowTouch();
        _touchTimer.Tick += (_, _) => _page.ShowTouch();
        _statusTimer.Tick += (_, _) => ShowStatus();
        _touchTimer.Start();
        _statusTimer.Start();
        Application.AddMessageFilter(this);
    }

    AppHost IShell.Host => _host;

    UiStyle IShell.Style => _style;

    /// <summary>画面を開く。</summary>
    /// <param name="section">「すべての項目」で開く分類。決めなければ、前に開いていたもの。</param>
    public void Open(WindowPage page, SettingSection? section = null)
    {
        _memory.Section = section ?? _memory.Section;
        _current = page;
        ShowPage();
    }

    /// <summary>起動オプションの名前（「全般」「スワイプ」など）で画面を開く。知らない名前なら何もしない。</summary>
    public void Open(string name)
    {
        if (SettingSections.Find(name) is { } found)
        {
            Open(found.Page, found.Section);
        }
    }

    /// <summary>窓を前に出す。最小化していれば元に戻す。</summary>
    public void BringUp()
    {
        if (WindowState == FormWindowState.Minimized)
        {
            WindowState = FormWindowState.Normal;
        }

        Show();
        Activate();
    }

    /// <summary>Windows の見た目の設定（アクセント色など）が変わったら渡す。</summary>
    public void SetAppearance(WindowsAppearance appearance)
    {
        if (!_style.Matches(DeviceDpi, appearance))
        {
            var old = _style;
            _style = new UiStyle(DeviceDpi, appearance) { ShowRing = old.ShowRing };
            Dress();
            old.Dispose();
        }
    }

    void IShell.Open(WindowPage page) => Open(page);

    void IShell.Change(Action<AppSettings> change)
    {
        var from = ActiveControl;
        if (Run(() => _host.Change(change)))
        {
            _changed = from;
            _steps++;
            Tell("変更を反映しました", "元に戻す");
        }
    }

    void IShell.ChangeLook(Action<AppSettings> change) => Run(() => _host.Change(change, undoable: false));

    void IShell.Say(string text, bool warning) => Tell(text, warning: warning);

    void IShell.Turn() => HideBand();

    /// <summary>マウスで押したら、キーボードで選んだ印を消す。</summary>
    bool IMessageFilter.PreFilterMessage(ref Message m)
    {
        if (m.Msg is WmLeftDown or WmRightDown)
        {
            ShowRing(false);
        }

        return false;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if ((keyData & Keys.KeyCode) == Keys.Tab)
        {
            ShowRing(true);
        }

        switch (keyData)
        {
            case Keys.Control | Keys.Tab:
                Step(1);
                return true;
            case Keys.Control | Keys.Shift | Keys.Tab:
                Step(-1);
                return true;
            case Keys.PageDown or Keys.PageUp when ActiveControl is not ListBox:
                _page.Main.ScrollPage(down: keyData == Keys.PageDown);
                return true;
            default:
                return base.ProcessCmdKey(ref msg, keyData);
        }
    }

    /// <summary>捨てている途中は、ハンドルを作り直さない（理由は <see cref="Sheet"/> の同じ所）。</summary>
    protected override void CreateHandle()
    {
        if (!Disposing)
        {
            base.CreateHandle();
        }
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        int side = _style.Px(SidePanel.PanelWidth), width = ClientSize.Width - side;
        int band = _band.Wanted ? _band.HeightFor(width) : 0;
        _side.SetBounds(0, 0, side, ClientSize.Height);
        _page.SetBounds(side, 0, width, ClientSize.Height - band);
        _band.SetBounds(side, ClientSize.Height - band, width, band);
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        _host.CheckWindowsSettings(); // Windows の設定を変えて戻ってきたときに、すぐ映す
        ShowStatus();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (e is HandledMouseEventArgs { Handled: false } wheel)
        {
            wheel.Handled = true;
            _page.Main.Wheel(e.Delta); // 左の欄の上で回したときや、選んでいる部品から届いたとき
        }
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        // 窓ができるまでは、アプリを起動したときの拡大率しか分からない。そのあと変わっていたら、ここで合わせ直す。
        if (DeviceDpi != _style.Dpi)
        {
            SetAppearance(_style.Appearance);
            SetFirstSize();
            if (StartPosition == FormStartPosition.CenterScreen)
            {
                CenterToScreen();
            }
        }
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        MinimumSize = new Size((int)(760 * e.DeviceDpiNew / 96.0), (int)(540 * e.DeviceDpiNew / 96.0));
        BeginInvoke(() => SetAppearance(_style.Appearance)); // 中の部品にも新しい拡大率が届いてから作り直す
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _touchTimer.Dispose();
        _statusTimer.Dispose();
        _host.SettingsChanged -= OnSettingsChanged;
        base.OnFormClosed(e);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            Application.RemoveMessageFilter(this);
            _style.Dispose();
        }
    }

    /// <summary>いまの見た目の設定で、中身をすべて作り直す。</summary>
    [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(_side), nameof(_band), nameof(_page))]
    private void Dress()
    {
        var old = Controls.Cast<Control>().ToList();
        SuspendLayout();
        Font = _style.Font();
        Icon = AppIcons.Window(DeviceDpi);
        _steps = 0;
        _side = new SidePanel(_host, _style, () => _current, page => Open(page)) { TabIndex = 0 };
        _band = new ChangeBand(_style, Undo) { TabIndex = 2 };
        _page = CreatePage();
        Controls.Clear();
        Controls.AddRange([_side, _page, _band]);
        ResumeLayout(true);
        old.ForEach(c => c.Dispose());
        _page.Sync();
    }

    /// <summary>はじめの大きさにする。画面に入らないときは縮める。</summary>
    private void SetFirstSize()
    {
        MinimumSize = new Size(_style.Px(760), _style.Px(540));
        var room = Screen.FromPoint(Cursor.Position).WorkingArea.Size;
        ClientSize = new Size(Math.Min(_style.Px(998), room.Width), Math.Min(_style.Px(711), room.Height - _style.Px(40)));
    }

    private void ShowRing(bool on)
    {
        if (_style.ShowRing != on)
        {
            _style.ShowRing = on;
            Invalidate(true);
        }
    }

    private void ShowPage()
    {
        var old = _page;
        bool inside = old.ContainsFocus || _band.ContainsFocus;
        HideBand();
        SuspendLayout();
        _page = CreatePage();
        Controls.Add(_page);
        Controls.Remove(old);
        ResumeLayout(true);
        old.Dispose();
        _page.Sync();
        _side.Sync();
        if (inside)
        {
            SelectFirst(); // 消えた画面の中を選んでいたら、新しい画面の先頭へ
        }
    }

    private Page CreatePage()
    {
        Page page = _current switch
        {
            WindowPage.Gestures => new GesturesPage(this, _memory),
            WindowPage.Apps => new AppsPage(this, _memory),
            WindowPage.General => new GeneralPage(this),
            WindowPage.Diagnostics => new DiagnosticsPage(this),
            _ => new AllSettingsPage(this, _memory),
        };
        page.TabIndex = 1;
        return page;
    }

    private void Step(int by)
    {
        int count = Enum.GetValues<WindowPage>().Length;
        Open((WindowPage)(((int)_current + by + count) % count));
    }

    /// <summary>状態・ログ・担当を映し直す。</summary>
    private void ShowStatus()
    {
        var owners = (_host.SharingWithWindows, _host.WindowsTouchpad);
        if (owners != _owners)
        {
            _owners = owners;
            _page.Sync();
        }

        _page.ShowStatus();
    }

    /// <summary>設定を変える（戻す）処理を行って、画面に映す。変わったら true。</summary>
    private bool Run(Func<bool> change)
    {
        _changing = true;
        bool changed = Dialogs.ChangeOrWarn(_host, change);
        _changing = false;
        if (!changed)
        {
            _page.Sync(); // 変わらなかったときは、部品の表示をいまの設定に戻す
        }

        return changed;
    }

    private void Undo()
    {
        if (!Run(_host.UndoChange))
        {
            return;
        }

        _steps--;
        if (_steps > 0)
        {
            Tell("1つ前の状態に戻しました", "さらに元に戻す");
        }
        else
        {
            HideBand();
        }
    }

    private void OnSettingsChanged()
    {
        if (!_changing)
        {
            HideBand(); // メニューのスイッチなどで変わった。この画面の「元に戻す」では、別の変更を戻してしまう。
        }

        _page.Sync();
    }

    /// <summary>帯で知らせる。帯の分だけ画面が低くなるので、いま操作した部品が隠れたら、見える所まで動かす。</summary>
    private void Tell(string text, string? undo = null, bool warning = false)
    {
        _band.Tell(text, undo, warning);
        if (ActiveControl is { } part)
        {
            _page.Main.Reveal(part);
        }
    }

    private void HideBand()
    {
        _steps = 0;
        if (_band.ContainsFocus)
        {
            if (_changed is { IsDisposed: false, CanFocus: true })
            {
                _changed.Focus();
            }
            else
            {
                SelectFirst();
            }
        }

        _band.Wanted = false;
    }

    /// <summary>画面のいちばん上の部品を選ぶ。</summary>
    private void SelectFirst() => _page.SelectNextControl(null, forward: true, tabStopOnly: true, nested: true, wrap: false);
}
