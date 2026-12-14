using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace MagicTrackpadWin.Core.Config;

// 設定項目の定義。
// ・[Range] は SettingsValidator が自動で範囲を補正するのに使う（新しい数値項目を足すときも付けるだけでよい）。
// ・[Category]/[DisplayName]/[Description] は、窓の「すべての項目」と「細かい判定の調整」の文になる（SettingField）。
// ・項目を追加・改名したら docs/CONFIGURATION.md も更新し、互換性が崩れる変更なら SchemaVersion を上げて SettingsMigrator に移行処理を書く。

/// <summary>アプリの全設定（%APPDATA%\MagicTrackpadWin\settings.json に保存）。</summary>
public sealed class AppSettings
{
    public const int CurrentSchemaVersion = 3;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public GeneralSettings General { get; set; } = new();

    public PointerSettings Pointer { get; set; } = new();
    public ScrollSettings Scroll { get; set; } = new();
    public EdgeScrollSettings EdgeScroll { get; set; } = new();
    public TapClickSettings TapClick { get; set; } = new();
    public PinchSettings Pinch { get; set; } = new();
    public SwipeSettings Swipe { get; set; } = new();
    public ThreeFingerDragSettings ThreeFingerDrag { get; set; } = new();
    public ClickFeelSettings ClickFeel { get; set; } = new();
    public PalmRejectionSettings PalmRejection { get; set; } = new();
    public ConnectionSettings Connection { get; set; } = new();
    public List<AppProfile> AppProfiles { get; set; } = new();

    public AppSettings Clone() => SettingsSerializer.Deserialize(SettingsSerializer.Serialize(this));
}

public sealed class GeneralSettings
{
    [Category("全般"), DisplayName("ジェスチャを使う"), Description("オフにすると、メニューの「一時停止」と同じ状態になります。")]
    public bool Enabled { get; set; } = true;

    [Category("全般"), DisplayName("PC の起動時に自動で始める"), Description("オフのままだと、PC を再起動したあとはジェスチャが止まったままになります。")]
    public bool StartWithWindows { get; set; }

    [Category("全般"), DisplayName("ポインタの担当"), Description("ポインタの移動と押し込みクリックを、このアプリと Windows のどちらが出すか。二重に動くときに変えます。")]
    public PointerOwnership PointerOwnership { get; set; } = PointerOwnership.Auto;

    [Category("全般"), DisplayName("接続が切れたとき・戻ったときに知らせる")]
    public bool ShowNotifications { get; set; } = true;

    [Category("全般"), DisplayName("ログの詳しさ"), Description("ログに残す詳しさ。不具合を調べるときは「デバッグ」か「詳細」にします。")]
    public LogLevelSetting LogLevel { get; set; } = LogLevelSetting.Info;

    [Category("全般"), DisplayName("「ジェスチャ」の見せ方")]
    public GesturesLayout GesturesLayout { get; set; } = GesturesLayout.ListAndDetail;

    public override string ToString() => "全般";
}

public sealed class PointerSettings
{
    [Category("ポインタ"), DisplayName("1本指でポインタを動かす"), Description("PTP ドライバーでつないでいる間は Windows が動かすため、使われません。")]
    public bool Enabled { get; set; } = true;

    [Category("ポインタ"), DisplayName("ポインタの速さ"), Description("1.0 が標準です。"), Range(0.1, 5.0)]
    public double Speed { get; set; } = 1.0;

    [Category("ポインタ"), DisplayName("加速"), Description("速く動かしたときに移動量を増やす度合い（0 で加速なし）。"), Range(0.0, 3.0)]
    public double Acceleration { get; set; } = 1.0;

    public override string ToString() => $"速度 {Speed:0.##}";
}

public sealed class ScrollSettings
{
    [Category("スクロール"), DisplayName("2本指スクロールを使う"), Description("Windows の2本指スクロールをオフにしている間に使います。")]
    public bool Enabled { get; set; } = true;

    [Category("スクロール"), DisplayName("スクロールの速さ"), Description("指を動かした量に対するスクロール量です。1.0 が標準です。"), Range(0.1, 5.0)]
    public double Speed { get; set; } = 1.0;

    [Category("スクロール"), DisplayName("速さの上限 (mm/秒)"), Description("指を速く動かしたときに、これより速い分はスクロールに反映しません（慣性の勢いも同じ上限で抑えます）。0 で制限なし。"), Range(0.0, 1500.0)]
    public double SpeedLimitMmPerSec { get; set; } = 400.0;

    [Category("スクロール"), DisplayName("ナチュラルスクロール"), Description("オン: 指の動きに合わせて内容が動く（Mac と同じ）。オフ: 従来のホイールと同じ向き。")]
    public bool NaturalScrolling { get; set; } = true;

    [Category("スクロール"), DisplayName("横スクロール"), Description("左右方向のスクロールを出します。")]
    public bool Horizontal { get; set; } = true;

    [Category("スクロール"), DisplayName("軸の固定"), Description("動き始めの向きが縦/横にはっきりしていれば、その軸だけにスクロールを固定します。")]
    public bool AxisLock { get; set; } = true;

    [Category("スクロール"), DisplayName("開始しきい値 (mm)"), Description("この距離以上動いたらスクロールと判定します（誤爆防止）。"), Range(0.3, 10.0)]
    public double StartThresholdMm { get; set; } = 1.5;

    [Category("スクロール"), DisplayName("慣性スクロール"), Description("指を離した後も勢いに応じてスクロールを続けます。")]
    public bool Inertia { get; set; } = true;

    [Category("スクロール"), DisplayName("慣性の減衰"), Description("大きいほど早く止まります（1秒あたりの減衰率）。"), Range(0.5, 20.0)]
    public double InertiaFriction { get; set; } = 3.5;

    [Category("スクロール"), DisplayName("慣性を始める最低の速さ (mm/秒)"), Description("指を離した瞬間の速さがこれ未満なら慣性を出しません。"), Range(5.0, 500.0)]
    public double InertiaMinVelocity { get; set; } = 40.0;

    [Category("スクロール"), DisplayName("ホイールの細かさ"), Description("「細かく」はなめらかですが、一部の古いアプリは、ノッチ単位でないと反応しません。")]
    public WheelResolution WheelResolution { get; set; } = WheelResolution.HighResolution;

    /// <summary>
    /// 既定の対象（スタート画面・検索・通知などの Windows のシェルの画面と、ホイールで正しく動かない Windows 標準アプリ）。
    /// 実機で確認（2026-11-30）: 電卓・Store・フォト・クロック・メディア プレーヤーは対象が必要。メモ帳・ターミナル・エクスプローラーは不要。
    /// </summary>
    public const string DefaultTouchScrollProcesses =
        "StartMenuExperienceHost, SearchHost, ShellExperienceHost, SystemSettings, CalculatorApp, WinStore.App, Photos, Time, Microsoft.Media.Player";

    [Category("スクロール"), DisplayName("合成タッチでスクロールするアプリ"), Description("ポインタの下の窓がこのアプリのときは、ホイールの代わりに合成タッチ（1本指でなぞる操作）でスクロールします。スタートメニューなど、ホイールが効かない Windows の画面向けです。実行ファイルの名前をカンマで区切って入れます（.exe は省略可）。空にすると、いつもホイールで送ります。"), TextFormat(TextFormat.AppNames)]
    public string TouchScrollProcesses { get; set; } = DefaultTouchScrollProcesses;

    [Category("スクロール"), DisplayName("合成タッチの移動量 (px/ノッチ)"), Description("合成タッチでスクロールするとき、ホイール1ノッチ分を何ピクセルなぞる動きにするか。大きいほど速く動きます。"), Range(5.0, 300.0)]
    public double TouchScrollPixelsPerNotch { get; set; } = 60.0;

    [Category("スクロール"), DisplayName("ノッチ単位で送るアプリ"), Description("ポインタの下の窓がこのアプリのときは、「ホイールの細かさ」に関係なく、ノッチ単位で送ります。細かい量を1ノッチとして扱ってしまい、飛びすぎるアプリ（Lightroom Classic など）向けです。実行ファイルの名前をカンマで区切って入れます（.exe は省略可）。"), TextFormat(TextFormat.AppNames)]
    public string NotchWheelProcesses { get; set; } = "Lightroom";

    [Category("スクロール"), DisplayName("ノッチ単位で送るアプリの速さ"), Description("「ノッチ単位で送るアプリ」でのスクロール量の倍率（1.0 で他のアプリと同じ）。小さいほどゆっくり送ります。"), Range(0.1, 2.0)]
    public double NotchWheelSpeed { get; set; } = 0.7;

    public override string ToString() => $"速度 {Speed:0.##}";
}

/// <summary>端スクロールの、1つの端の設定。</summary>
public sealed class EdgeStripSettings
{
    [DisplayName("使う"), Description("この端を1本指でなぞると、スクロールします。")]
    public bool Enabled { get; set; }

    [DisplayName("動き方"), Description("「離すまで進み続ける」は、マウスのホイールを押し込んだときの動き（オートスクロール）です。触れた場所から離すほど速く進み、戻すと止まります。")]
    public EdgeScrollMotion Motion { get; set; } = EdgeScrollMotion.Follow;

    [DisplayName("スクロールの速さ"), Description("大きいほど、同じ指の動きで速く進みます。1.0 が標準です。"), Range(0.1, 5.0)]
    public double Speed { get; set; } = 1.0;

    [DisplayName("端の幅 (mm)"), Description("端からこの幅の中で触れ始めたときだけ、スクロールにします。"), Range(3.0, 30.0)]
    public double WidthMm { get; set; } = 10.0;

    public override string ToString() => Enabled ? $"速度 {Speed:0.##}" : "使わない";
}

/// <summary>右端・下端を1本指でなぞるスクロール。</summary>
public sealed class EdgeScrollSettings
{
    [Category("端スクロール"), DisplayName("右端で縦スクロール")]
    public EdgeStripSettings Right { get; set; } = new();

    [Category("端スクロール"), DisplayName("下端で横スクロール")]
    public EdgeStripSettings Bottom { get; set; } = new();

    [Category("端スクロール（共通）"), DisplayName("ナチュラルスクロール"), Description("オン: 指の動きに合わせて内容が動く（Mac と同じ）。オフ: 従来のホイールと同じ向き。動き方が「なぞった分だけ動く」の端だけに効きます。")]
    public bool NaturalScrolling { get; set; } = true;

    [Category("端スクロール（共通）"), DisplayName("慣性スクロール"), Description("指を離した後も勢いに応じてスクロールを続けます。勢いの強さと速さの上限は、「スクロール」の設定と同じです。動き方が「なぞった分だけ動く」の端だけに効きます。")]
    public bool Inertia { get; set; } = true;

    [Category("端スクロール（共通）"), DisplayName("開始しきい値 (mm)"), Description("端に触れてからこの距離を動いたときに、端に沿っていればスクロールにします。端から離れる動きは、3mm 動くまで待ってからポインタ移動にします。ななめで決めにくいときは、この距離からさらに 3mm 動くまで待ちます。"), Range(0.3, 10.0)]
    public double StartThresholdMm { get; set; } = 1.5;

    public override string ToString() => $"右端 {Right} / 下端 {Bottom}";
}

/// <summary>1回で終わるジェスチャに割り当てる動作。KeyChord のときは Keys に "Ctrl+Shift+T" のように書く。</summary>
public sealed class ActionBinding
{
    public ActionBinding()
    {
    }

    public ActionBinding(ActionType type, string keys = "")
    {
        Type = type;
        Keys = keys;
    }

    [DisplayName("動作"), Description("このジェスチャで行う動作。")]
    public ActionType Type { get; set; } = ActionType.None;

    [DisplayName("キー"), Description("動作が「キー入力」のときに送るキー（例: Ctrl+W、Alt+←、Win+Tab）。"), TextFormat(TextFormat.Keys)]
    public string Keys { get; set; } = string.Empty;

    public override string ToString() =>
        Type == ActionType.KeyChord ? $"キー: {Keys}" : JapaneseEnumConverter.GetLabel(Type);
}

public sealed class TapClickSettings
{
    /// <summary>実効設定で自動的に決まる（保存値は使わない）。</summary>
    [Browsable(false)]
    public bool TapToClick { get; set; } = true;

    [Category("タップ"), DisplayName("タップの最大時間 (ms)"), Description("これより長く触れていたらタップとみなしません。"), Range(50, 600)]
    public int TapMaxDurationMs { get; set; } = 180;

    [Category("タップ"), DisplayName("タップ中の最大移動 (mm)"), Description("これより動いたらタップとみなしません。"), Range(0.5, 10.0)]
    public double TapMaxMovementMm { get; set; } = 2.0;

    [Category("タップ"), DisplayName("1本指タップ")]
    public ActionBinding OneFingerTap { get; set; } = new(ActionType.LeftClick);

    [Category("タップ"), DisplayName("2本指タップ")]
    public ActionBinding TwoFingerTap { get; set; } = new(ActionType.RightClick);

    [Category("タップ"), DisplayName("3本指タップ")]
    public ActionBinding ThreeFingerTap { get; set; } = new(ActionType.MiddleClick);

    [Category("タップ"), DisplayName("4本指タップ"), Description("最初は Win+W（ウィジェットを開く）です。")]
    public ActionBinding FourFingerTap { get; set; } = new(ActionType.KeyChord, "Win+W");

    [Category("タップ"), DisplayName("2本指ダブルタップ"), Description("Mac の「スマートズーム」にあたる操作です（例: ズームを100%に戻す）。「動作なし」以外にすると、2本指タップの右クリックが少し遅れます。")]
    public ActionBinding TwoFingerDoubleTap { get; set; } = new(ActionType.None);

    [Category("タップ"), DisplayName("ダブルタップの間隔 (ms)"), Range(100, 800)]
    public int DoubleTapWindowMs { get; set; } = 300;

    [Category("タップ"), DisplayName("タップしてドラッグ"), Description("Windows の同じ項目をオフにしている間に使います。")]
    public bool TapToDrag { get; set; } = true;

    [Category("タップ"), DisplayName("タップしてドラッグの受付時間 (ms)"), Range(100, 800)]
    public int TapDragWindowMs { get; set; } = 220;

    [Category("物理クリック"), DisplayName("1本指で押し込み"), Description("トラックパッドを押し込んだときのボタン（指の本数ごと）。")]
    public MouseButtonKind OneFingerClick { get; set; } = MouseButtonKind.Left;

    [Category("物理クリック"), DisplayName("2本指で押し込み")]
    public MouseButtonKind TwoFingerClick { get; set; } = MouseButtonKind.Right;

    [Category("物理クリック"), DisplayName("3本指で押し込み")]
    public MouseButtonKind ThreeFingerClick { get; set; } = MouseButtonKind.Middle;

    [Category("物理クリック"), DisplayName("右下隅の押し込みで右クリック"), Description("1本指で右下の領域を押し込んだら右クリックにします。")]
    public bool BottomRightCornerRightClick { get; set; }

    public override string ToString() => TapToClick ? "タップでクリック: オン" : "タップでクリック: オフ";
}

/// <summary>2本指/3本指ピンチ1種類ぶんの設定（アプリ別プロファイルでも同じ型を使う）。</summary>
public sealed class PinchGestureSettings
{
    [DisplayName("ピンチを使う"), Description("「アプリ別」で、そのアプリだけこのピンチを止めるときにオフにします。")]
    public bool Enabled { get; set; } = true;

    [DisplayName("ズームの方式")]
    public ZoomMode Mode { get; set; } = ZoomMode.CtrlWheel;

    [DisplayName("ズームの感度"), Description("指の開き具合に対するズームの量です。1.0 が標準です。"), Range(0.1, 5.0)]
    public double Sensitivity { get; set; } = 1.0;

    [DisplayName("開始しきい値 (mm)"), Description("指の広がりがこの量以上変わったらピンチと判定します（デッドゾーン・誤爆防止）。"), Range(0.5, 20.0)]
    public double ThresholdMm { get; set; } = 2.5;

    [DisplayName("方向を反転"), Description("ピンチアウトでズームアウトにします。")]
    public bool InvertDirection { get; set; }

    [DisplayName("指の広がり2倍あたりのステップ数"), Description("段階的な方式（ホイール/キー/拡大鏡）で、指の間隔が2倍になったときに送る回数。"), Range(0.5, 40.0)]
    public double StepsPerDoubling { get; set; } = 4.0;

    [DisplayName("ホイールの細かさ"), Description("Ctrl + ホイール方式のときの送り方。")]
    public WheelResolution WheelResolution { get; set; } = WheelResolution.Notch;

    [DisplayName("拡大のキー"), Description("方式が「任意のキー」のときに送るキー（例: Ctrl+Shift+↑）。"), TextFormat(TextFormat.Keys)]
    public string ZoomInKeys { get; set; } = "Ctrl+NumpadAdd";

    [DisplayName("縮小のキー"), Description("方式が「任意のキー」のときに送るキー。"), TextFormat(TextFormat.Keys)]
    public string ZoomOutKeys { get; set; } = "Ctrl+NumpadSubtract";

    [DisplayName("1秒あたりの最大ステップ数"), Description("段階的な方式で、送りすぎを防ぐ上限。"), Range(1, 120)]
    public int MaxStepsPerSecond { get; set; } = 25;

    [DisplayName("画面全体ズームの最大倍率"), Description("「画面全体ズーム」で拡大できる上限。"), Range(1.5, 16.0)]
    public double MaxMagnification { get; set; } = 8.0;

    [DisplayName("合成タッチの初期間隔 (px)"), Description("「タッチのピンチを合成」で、仮想の2本指をカーソルの左右にどれだけ離して置くか。"), Range(40, 600)]
    public int TouchSpreadPx { get; set; } = 150;

    public override string ToString() =>
        Enabled ? JapaneseEnumConverter.GetLabel(Mode) : "無効";
}

public sealed class PinchSettings
{
    [Category("ピンチ / ズーム"), DisplayName("2本指ピンチ")]
    public PinchGestureSettings TwoFinger { get; set; } = new()
    {
        Mode = ZoomMode.CtrlWheel,
        ThresholdMm = 2.5,
    };

    [Category("ピンチ / ズーム"), DisplayName("3本指ピンチ")]
    public PinchGestureSettings ThreeFinger { get; set; } = new()
    {
        Mode = ZoomMode.MagnifierKeys,
        ThresholdMm = 3.5,
        StepsPerDoubling = 2.0,
        MaxStepsPerSecond = 8,
    };

    [Category("ピンチ / ズーム（共通）"), DisplayName("なめらかさ"), Description("0 で即応、大きいほど揺れを抑えて滑らかに（0〜0.9）。"), Range(0.0, 0.9)]
    public double Smoothing { get; set; } = 0.3;

    [Category("ピンチ / ズーム（共通）"), DisplayName("ピンチ判定の優勢比"), Description("指の広がりの変化が、移動量に対してこの比率以上ならピンチ、未満ならスクロール/スワイプと判定します。"), Range(0.1, 3.0)]
    public double DominanceRatio { get; set; } = 0.5;

    [Category("ピンチ / ズーム（共通）"), DisplayName("最小の指間隔 (mm)"), Description("指どうしが近すぎるときの計算の暴れを防ぐ下限。"), Range(1.0, 20.0)]
    public double MinSpreadMm { get; set; } = 4.0;

    public override string ToString() => $"2本指: {TwoFinger} / 3本指: {ThreeFinger}";
}

public sealed class SwipeSettings
{
    /// <summary>実効設定で自動的に決まる（保存値は使わない）。</summary>
    [Browsable(false)]
    public bool Enabled { get; set; } = true;

    [Category("スワイプ"), DisplayName("判定距離 (mm)"), Description("この距離以上動いたらスワイプと判定します。"), Range(4.0, 60.0)]
    public double ThresholdMm { get; set; } = 12.0;

    [Category("2本指で払う"), DisplayName("2本指で払う操作を使う")]
    public bool TwoFingerFastSwipe { get; set; }

    [Category("2本指で払う"), DisplayName("最低の速さ (mm/秒)"), Description("これより速く動かしたときだけ、払ったと判定します。"), Range(50.0, 1000.0)]
    public double TwoFingerFastSwipeMinSpeed { get; set; } = 150.0;

    [Category("2本指で払う"), DisplayName("最低の距離 (mm)"), Description("これより長く動かしたときだけ、払ったと判定します。"), Range(5.0, 60.0)]
    public double TwoFingerFastSwipeMinDistanceMm { get; set; } = 15.0;

    [Category("2本指で払う"), DisplayName("最大の時間 (ms)"), Description("指を置いてから離すまでがこれより長いと、払ったとみなしません。"), Range(100, 1000)]
    public int TwoFingerFastSwipeMaxDurationMs { get; set; } = 350;

    [Category("2本指で払う"), DisplayName("左へ払う"), Description("既定は「進む」（Mac と同じ向き）。")]
    public ActionBinding TwoFingerLeft { get; set; } = new(ActionType.KeyChord, "Alt+Right");

    [Category("2本指で払う"), DisplayName("右へ払う"), Description("既定は「戻る」。")]
    public ActionBinding TwoFingerRight { get; set; } = new(ActionType.KeyChord, "Alt+Left");

    [Category("3本指スワイプ"), DisplayName("3本指スワイプを使う"), Description("3本指ドラッグを使っていない間に効きます。オフにしても、下の割り当ては残ります。")]
    public bool ThreeFingerEnabled { get; set; } = true;

    [Category("3本指スワイプ"), DisplayName("上")]
    public ActionBinding ThreeFingerUp { get; set; } = new(ActionType.KeyChord, "Win+Tab");

    [Category("3本指スワイプ"), DisplayName("下")]
    public ActionBinding ThreeFingerDown { get; set; } = new(ActionType.KeyChord, "Win+D");

    [Category("3本指スワイプ"), DisplayName("左"), Description("既定は「進む」（Mac のページ切り替えと同じ向き）。")]
    public ActionBinding ThreeFingerLeft { get; set; } = new(ActionType.KeyChord, "Alt+Right");

    [Category("3本指スワイプ"), DisplayName("右"), Description("既定は「戻る」。")]
    public ActionBinding ThreeFingerRight { get; set; } = new(ActionType.KeyChord, "Alt+Left");

    [Category("4本指スワイプ"), DisplayName("上")]
    public ActionBinding FourFingerUp { get; set; } = new(ActionType.KeyChord, "Win+Tab");

    [Category("4本指スワイプ"), DisplayName("下")]
    public ActionBinding FourFingerDown { get; set; } = new(ActionType.KeyChord, "Win+D");

    [Category("4本指スワイプ"), DisplayName("左"), Description("既定は「次の仮想デスクトップ」。")]
    public ActionBinding FourFingerLeft { get; set; } = new(ActionType.KeyChord, "Ctrl+Win+Right");

    [Category("4本指スワイプ"), DisplayName("右"), Description("既定は「前の仮想デスクトップ」。")]
    public ActionBinding FourFingerRight { get; set; } = new(ActionType.KeyChord, "Ctrl+Win+Left");

    public ActionBinding Get(int fingers, SwipeDirection direction) => (fingers, direction) switch
    {
        (2, SwipeDirection.Left) => TwoFingerLeft,
        (2, SwipeDirection.Right) => TwoFingerRight,
        (3, SwipeDirection.Up) => ThreeFingerUp,
        (3, SwipeDirection.Down) => ThreeFingerDown,
        (3, SwipeDirection.Left) => ThreeFingerLeft,
        (3, SwipeDirection.Right) => ThreeFingerRight,
        (4, SwipeDirection.Up) => FourFingerUp,
        (4, SwipeDirection.Down) => FourFingerDown,
        (4, SwipeDirection.Left) => FourFingerLeft,
        (4, SwipeDirection.Right) => FourFingerRight,
        _ => new ActionBinding(ActionType.None),
    };

    public override string ToString() => Enabled ? "有効" : "無効";
}

/// <summary>3本指ドラッグ（Mac のアクセシビリティ機能と同じ。3本指で動かすとボタンを押したまま移動）。</summary>
public sealed class ThreeFingerDragSettings
{
    [Category("3本指ドラッグ"), DisplayName("3本指ドラッグを使う")]
    public bool Enabled { get; set; } = true;

    [Category("3本指ドラッグ"), DisplayName("押すボタン")]
    public MouseButtonKind Button { get; set; } = MouseButtonKind.Left;

    [Category("3本指ドラッグ"), DisplayName("指を1本離したらドロップする"), Description("オフにすると、全部の指を離すまでドラッグを続けます（残りの指で動かせます）。")]
    public bool DropWhenFingerLifted { get; set; } = true;

    [Category("3本指ドラッグ"), DisplayName("開始しきい値 (mm)"), Description("3本指がこの距離以上動いたらドラッグを始めます。"), Range(0.5, 20.0)]
    public double StartThresholdMm { get; set; } = 2.0;

    [Category("3本指ドラッグ"), DisplayName("移動の速さ"), Description("ドラッグ中のポインタの動く量です（1.0 で指 1mm あたり 8 ピクセル）。"), Range(0.1, 5.0)]
    public double Speed { get; set; } = 1.5;

    [Category("3本指ドラッグ"), DisplayName("加速"), Description("指を速く動かしたときに移動量を増やす度合い（0 で加速なし）。"), Range(0.0, 3.0)]
    public double Acceleration { get; set; } = 1.0;

    public override string ToString() => Enabled ? "有効" : "無効";
}

[TypeConverter(typeof(JapaneseEnumConverter))]
public enum ClickStrength
{
    [System.ComponentModel.Description("軽い")] Light,
    [System.ComponentModel.Description("中くらい")] Medium,
    [System.ComponentModel.Description("硬い")] Firm,
}

/// <summary>
/// 押し込みクリックの感触（触覚フィードバック）。
/// トラックパッドへ送る HID レポートの形式は公開資料で確認できていないため、
/// 実際に送るバイト列は詳細項目に16進で設定する（空なら何も送らない）。
/// </summary>
public sealed class ClickFeelSettings
{
    [Category("クリックの感触"), DisplayName("サイレントクリック"), Description("クリックの音を小さくします。")]
    public bool SilentClicking { get; set; } = true;

    [Category("クリックの感触"), DisplayName("クリックの強さ"), Description("押し込むのに要る力と手応えです。")]
    public ClickStrength Strength { get; set; } = ClickStrength.Firm;

    [Category("詳細（送信する内容・16進）"), DisplayName("強さ: 軽い"), Description("例: F2 22 01。空なら何も送りません。"), TextFormat(TextFormat.Hex)]
    public string LightReportHex { get; set; } = string.Empty;

    [Category("詳細（送信する内容・16進）"), DisplayName("強さ: 中くらい"), TextFormat(TextFormat.Hex)]
    public string MediumReportHex { get; set; } = string.Empty;

    [Category("詳細（送信する内容・16進）"), DisplayName("強さ: 硬い"), TextFormat(TextFormat.Hex)]
    public string FirmReportHex { get; set; } = string.Empty;

    [Category("詳細（送信する内容・16進）"), DisplayName("サイレント: オン"), TextFormat(TextFormat.Hex)]
    public string SilentOnReportHex { get; set; } = string.Empty;

    [Category("詳細（送信する内容・16進）"), DisplayName("サイレント: オフ"), TextFormat(TextFormat.Hex)]
    public string SilentOffReportHex { get; set; } = string.Empty;

    public override string ToString() => $"{JapaneseEnumConverter.GetLabel(Strength)} / サイレント {(SilentClicking ? "オン" : "オフ")}";
}

public sealed class PalmRejectionSettings
{
    [Category("誤タッチ防止"), DisplayName("手のひら判定の接触サイズ"), Description("触れている大きさがこれ以上なら、手のひらとして無視します。0 で使いません。"), Range(0, 255)]
    public int MaxTouchMajor { get; set; }

    [Category("誤タッチ防止"), DisplayName("手前の端を無視 (mm)"), Description("手前側の端からこの範囲の接触を無視します（親指の置きっぱなし対策）。0 で無効。"), Range(0.0, 40.0)]
    public double IgnoreBottomEdgeMm { get; set; }

    [Category("誤タッチ防止"), DisplayName("左右の端を無視 (mm)"), Description("左右の端からこの範囲の接触を無視します。0 で無効。"), Range(0.0, 30.0)]
    public double IgnoreSideEdgeMm { get; set; }

    public override string ToString() => "誤タッチ防止";
}

public sealed class ConnectionSettings
{
    [Category("接続"), DisplayName("自動再接続"), Description("切断・スリープ復帰のあとに自動でつなぎ直します。")]
    public bool AutoReconnect { get; set; } = true;

    [Category("接続"), DisplayName("再試行の最大間隔 (秒)"), Description("見つからないときの再検索間隔の上限（失敗が続くと1秒から倍々に延ばします）。"), Range(2, 300)]
    public int RetryMaxIntervalSec { get; set; } = 15;

    [Category("接続"), DisplayName("スリープ復帰後の待ち時間 (ms)"), Description("Windows 復帰直後は Bluetooth が不安定なため、少し待ってから再初期化します。"), Range(0, 15000)]
    public int ResumeDelayMs { get; set; } = 2000;

    [Category("接続"), DisplayName("マルチタッチの自動再有効化"), Description("タッチデータが止まりデバイスが通常マウスに戻ったと判断したら、マルチタッチを有効にし直します。")]
    public bool ReenableOnModeLost { get; set; } = true;

    [Category("接続"), DisplayName("データが途絶えたら指を離したとみなす時間 (ms)"), Description("指が触れたままデータが届かなくなったとき、ボタンの押しっぱなしを防ぐために、離したことにするまでの時間です。"), Range(200, 5000)]
    public int StaleFrameTimeoutMs { get; set; } = 1500;

    [Category("詳細（通常は変更不要）"), DisplayName("レポートのヘッダ長 (バイト)"), Description("実機でタッチ位置がずれる場合の調整用。既定は 4（Linux 準拠）。"), Range(2, 16)]
    public int ReportHeaderBytes { get; set; } = 4;

    [Category("詳細（通常は変更不要）"), DisplayName("生データをログに記録"), Description("受信したレポートの16進ダンプをログに出します（調査用・ログが大きくなります）。")]
    public bool LogRawReports { get; set; }

    public override string ToString() => AutoReconnect ? "自動再接続: オン" : "自動再接続: オフ";
}

/// <summary>「アプリ別」の登録1件。決めたアプリを使っている間だけ、ピンチの動きを変える。</summary>
public sealed class AppProfile
{
    [Category("アプリ別"), DisplayName("名前")]
    public string Name { get; set; } = "新しいプロファイル";

    [Category("アプリ別"), DisplayName("使う")]
    public bool Enabled { get; set; } = true;

    [Category("アプリ別"), DisplayName("対象のアプリ"), Description("実行ファイルの名前。カンマで区切ると、複数入れられます（例: chrome.exe, msedge.exe）。"), TextFormat(TextFormat.AppNames)]
    public string ProcessNames { get; set; } = string.Empty;

    [Category("2本指ピンチ"), DisplayName("2本指ピンチを変える")]
    public bool OverrideTwoFingerPinch { get; set; }

    [Category("2本指ピンチ"), DisplayName("2本指ピンチの設定")]
    public PinchGestureSettings TwoFingerPinch { get; set; } = new();

    [Category("3本指ピンチ"), DisplayName("3本指ピンチを変える")]
    public bool OverrideThreeFingerPinch { get; set; }

    [Category("3本指ピンチ"), DisplayName("3本指ピンチの設定")]
    public PinchGestureSettings ThreeFingerPinch { get; set; } = new() { Mode = ZoomMode.MagnifierKeys, ThresholdMm = 3.5, StepsPerDoubling = 2.0, MaxStepsPerSecond = 8 };

    [JsonIgnore, Browsable(false)]
    public IReadOnlyList<string> ProcessNameList => ProfileResolver.SplitProcessNames(ProcessNames);

    public override string ToString() => string.IsNullOrWhiteSpace(Name) ? "(名前なし)" : Name;
}
