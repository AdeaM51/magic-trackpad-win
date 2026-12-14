# アーキテクチャ

## 全体の流れ

タッチデータの受け取り方は2通り。DeviceSupervisor が検索時に PTP の入口を優先し、なければ旧方式を試す。旧方式でつながったあとに PTP の入口が現れたら、接続し直して PTP に切り替える（入口の追加通知ですぐ、それ以外は10秒ごとに確かめる。時期は Core の `PtpUpgradeChecker` が決める）。

```
（主）PTP ドライバー経由 … MagicTrackpad2ForWindows v2.3 を入れた環境（README の手順どおりなら、こちら）
[Magic Trackpad] --Bluetooth または USB--> [PTP ドライバー] --Precision Touchpad (0x0D/0x05, ID 0x05, 112byte, 指5枠)-->
  Platform/Devices/PtpRawInputReceiver   … 専用スレッドのメッセージ専用ウィンドウで Raw Input（RIDEV_INPUTSINK | RIDEV_DEVNOTIFY）
        │ WM_INPUT の RAWHID
  Platform/Hid/PtpHidParser              … RIDI_PREPARSEDDATA と HidP_GetUsageValue/GetUsages で指ごとの値を取り出す
        │ PtpRawReport（接触ID/X/Y/幅/高さ/圧力/Tip/Confidence ×5、接触数、ボタン）
  Core/Input/PtpFrameAssembler           … mm 換算・ハイブリッド方式（6本以上で複数レポート）の結合・Confidence=0 の除外 → TouchFrame
        │ TouchFrame

（予備）旧方式 … 独自用途コレクションにタッチレポートが届く環境向け（Windows 標準のドライバーでは、届かないことを確かめている）
[Magic Trackpad] --Bluetooth HID--> [Windows HID クラス] --COL02 (0xFF00, 105byte)-->
  Platform/Devices/AppleTrackpadDevice   … 共有モードで ReadFile、マルチタッチ有効化（HidD_SetFeature F1 02 01）
        │ byte[] レポート（読み取りスレッド）
  Core/Input/AppleTrackpadReportParser   … 0x31 レポート → TouchFrame（指ごとの mm 座標・接触・ボタン）
        │ TouchFrame

（共通）
        │ TouchFrame
  Platform/Engine/EngineHost             … 専用スレッドのキュー（混雑時は古いフレームを捨てる）。8ms タイマー
        │
  Core/Config/GestureCoordination        … PTP 経由のときは Windows 担当の機能をオフにした「実効設定」を Engine/Router に渡す
        │
  Core/Gestures/GestureEngine            … 状態機械 → GestureEvent（PointerMoved / Scrolled / Tapped / Swiped / Pinch* など）
        │
  Core/Actions/ActionRouter              … 設定・アプリ別プロファイルを解決し、入力やズーム方式へ振り分け
        ├─ IInputInjector  = Platform/Input/SendInputInjector（マウス・ホイール・キー）
        ├─ IPointerHold    = Platform/Input/PointerHold（端をなぞってスクロールする間、Windows が動かすポインタを止める）
        └─ IZoomBackend    = Core: CtrlWheel / CtrlPlusMinus / CustomKeys / MagnifierKeys
                             Platform: ScreenMagnification（Magnification API）/ TouchPinch（合成ポインタ）
```

接続の監視は別系統:

```
  Platform/SystemIntegration/SystemMessageWindow … WM_DEVICECHANGE（HID 追加/削除）、WM_INPUT（トラックパッドの通常マウス入力、ほかのマウスの動き）
  Microsoft.Win32.SystemEvents.PowerModeChanged    … スリープ/復帰
        │ イベント
  Platform/Devices/DeviceSupervisor                … 専用スレッド。イベントを Core の状態機械に渡し、返ったコマンドを実行
        │
  Core/Connection/ConnectionStateMachine           … 副作用なしの状態遷移（テスト済み）
```

## Windows との役割分担（PTP 経由のとき）

PTP ドライバー経由では Windows 自身もトラックパッドを Precision Touchpad として処理するため、同じ操作を本アプリが出すと二重に動く。
そこで、Windows のタッチパッド設定でオンの操作は Windows に任せ、オフの操作だけを本アプリが受け持つ。担当は設定に保存せず、そのつど決める（設定の v3 から）。

| 操作 | 担当 |
|---|---|
| ポインタ移動、押し込みクリック | いつも Windows |
| 1〜4本指タップ、タップしてドラッグ、2本指スクロール（慣性含む）、2本指ピンチ、3/4本指スワイプ | Windows の設定でオンなら Windows、オフなら本アプリ |
| 右端で縦スクロール | Windows の「シングルフィンガー スクロール」が「右側」のときだけ Windows、ほかは本アプリ |
| 下端で横スクロール、3本指ドラッグ、3本指ピンチ、2本指で払う、2本指ダブルタップ | いつも本アプリ（Windows に同じ機能がない） |

README ですすめている Windows の設定（3本指のスワイプとタップ、4本指のタップを「なし」にする）では、この3つも本アプリが受け持つ。

- 担当を決めるのは Core の `GestureCatalog.Owner(操作, PTP か, Windows の設定)`（Core/Config/GestureRoles.cs）。Windows の設定は Platform/SystemIntegration/WindowsTouchpadSettings が読む。読めないときは、二重に動かないよう Windows とみなす（右端で縦スクロールだけは、新しい機能で値がないことが多いので、本アプリとみなす）。PTP 以外（旧方式）では、すべて本アプリ。
- 反映: `GestureCoordination.Apply(settings, precisionTouchpad, windows)` が保存済み設定の複製を作り、Windows が受け持つ操作をオフにした「実効設定」を Engine と Router に渡す。保存済みの設定と画面の値は変わらない。
- AppHost が、接続済みになったとき・設定を変えたとき・Windows の設定が変わったとき（3秒ごとと、窓を前に出したときに読み直す）に作り直す。
- 画面の「ジェスチャ」は、操作ごとに「本アプリの行」と「Windows の行」の両方を作っておき、いまの担当で出し分ける（App/Forms/Pages/GestureRows.cs）。二重に動く組み合わせの注意の文は、Core の `GestureCatalog.Hint` が作る。
- 分担中はポインタ担当を常に「本アプリ」にする（本アプリが出すポインタ移動・ボタンは 3本指ドラッグだけのため。Windows の通常マウス入力を検出して止める自動判定が、ドラッグを妨げないように）。
- Windows のタッチパッド設定（HKCU\Software\Microsoft\Windows\CurrentVersion\PrecisionTouchPad）は、読むだけで書き換えない（変更は Windows の設定画面で行ってもらう）。

## 層の責務

| 層 | プロジェクト | 責務 | 依存 |
|---|---|---|---|
| ハードウェア入力取得 | Platform/Hid, Platform/Devices | HID 列挙・オープン・読み取り・有効化、接続監視 | Core |
| ジェスチャ認識・状態機械 | Core/Gestures, Core/Connection | タッチ → ジェスチャ、接続状態遷移 | なし |
| ズーム／入力送出 | Core/Actions（計算）、Platform/Input, Platform/Zoom（実行） | ジェスチャ → OS 入力 | Core |
| 設定管理 | Core/Config | モデル、JSON、範囲補正、移行、アプリ別の解決、「元に戻す」の履歴、画面に並べる項目の一覧 | なし |
| 画面のための計算 | Core/Ui, Core/Connection/AppStatus | 利用者に見せる状態と文言、アイコンの寸法、色、文の折り返し、触れている指の映し方 | なし |
| UI | App | トレイ（アイコンとメニュー）、窓（設定と診断）、組み立て（AppHost） | Core, Platform |

## 画面（App）

| 場所 | 中身 |
|---|---|
| TrayApplicationContext | 常駐の本体。トレイのアイコン、通知、窓を開くこと、起動オプション（`--open`・`--exit-after`） |
| Forms/Tray | 右クリックのメニュー |
| Forms/MainForm | 窓は1つだけ。左の欄（SidePanel: 触れている指・状態・項目）、右の画面、下の帯（ChangeBand: 反映の知らせと［元に戻す］） |
| Forms/Pages | 右の画面。「ジェスチャ」「アプリ別」「全般」「診断とログ」「すべての項目」 |
| Forms/Ui | 自分で描く部品（スイッチ・選択肢・スライダー・入力欄など）、色と文字（UiStyle・UiText）、アイコンの絵（IconArt） |

- 画面は設定の写しを持たない。いつも `AppHost.Settings` を読み、変えるときは `AppHost.Change` を通す（保存と反映まで、その場で済む。保存に失敗したら元のまま）。
- 「すべての項目」と「細かい判定の調整」の行は、AppSettings の属性（名前・説明・範囲）から Core の `SettingField` を通して自動で作る。項目を足しても、画面のコードは要らない。
- 状態（接続中・一時停止中・未接続・指の動きが届いていない）は Core の `AppStatusTracker` が1か所で決め、トレイの絵・メニュー・窓が同じ結果を使う。

## スレッド

| スレッド | 内容 |
|---|---|
| UI（STA） | WinForms、トレイ、メッセージウィンドウ（デバイス通知・Raw Input）。電源通知 |
| DeviceSupervisor | 接続イベントの逐次処理（列挙・オープン・有効化） |
| PtpRawInput | PTP の Raw Input 受信用のメッセージ専用ウィンドウとメッセージループ。WM_INPUT → HidP 解析 → PtpFrameAssembler → EngineHost へ。WM_INPUT_DEVICE_CHANGE で追加・取り外しを検知 |
| HID 読み取り（Task、旧方式のみ） | `FileStream.ReadAsync` で 1 レポートずつ受信 → 解析 → EngineHost へ |
| GestureEngine（EngineHost） | ジェスチャ認識・入力送出・慣性・ズームのタイマー（timeBeginPeriod(1)、8ms） |
| PointerHold | 低レベルマウスフック（WH_MOUSE_LL）を付けるためのメッセージループ。端スクロールを初めて使ったときに作り、フックは端に触れている間だけ付ける |

GestureEngine / ActionRouter / ズーム方式は EngineHost のスレッドからのみ呼ばれるため、ロックを持たない。
設定の変更も `EngineHost.Invoke` 経由でこのスレッドに渡す。
ポインタを止めるかどうか（Core の `PointerHoldLease`）だけは、エンジン・フック・UI の3つのスレッドから触るので、ロックを持つ。

## ジェスチャ判定

座標は mm（左上原点、右・手前が正）。主な状態:

- **Pointer（1本指）**: 前フレームからの移動量 × 8px/mm × 速度 × 加速倍率（20mm/s 以下は等倍、220mm/s 以上で最大 1+加速）。
- **EdgeWait（1本指。端スクロールがオンの端に触れた直後）**: 開始しきい値を超えて動くまで待つ。端に沿う向きがもう一方の 1.2 倍を超えていれば EdgeScroll。離れる向きが 1.7 倍以上なら、3mm 動いた所で Pointer。その間のななめなら、しきい値からさらに 3mm 動くまで待って、大きいほうの向きで決める（どちらの 3mm も、指を下ろす間に、接触の中心がそのくらいずれることがあるため）。端へ近づいた分は、離れる動きに数えない（少し内側に触れて、端まで滑らせてからなぞることがあるため。右下の角だけは、もう一方の端に沿った動きと区別できないので数える）。押し込んだら Pointer（ドラッグ）。前のフレームから触れていた指（中央から来た指）では入らない。1本指タップの直後（`TapDragWindowMs` の間）も入らないが、Windows も本アプリも「タップしてドラッグ」を使っていなければ、`GestureCoordination` がこの時間を 0 にするので、すぐに入る。
- **EdgeScroll（1本指）**: 片方の軸だけを送り、端から外れても続ける。2本目が触れたら、そこで終わる。途中で押し込んでも続ける（力が入っただけのことが多く、ポインタを放すと、押したまま動いてドラッグになるため）。動き方は、端ごとに選ぶ。
  - なぞった分だけ動く（`Follow`）: 端に沿う向きの移動量 × 40 ホイール単位/mm × 速度。慣性は Scroll と同じ計算。
  - オートスクロール（`Auto`）: 触れた場所からの距離 x（遊びの 2mm を引いた mm）で、1秒あたりの量を 7.2 × 速度 × x²（上限 9,600 ホイール単位）と決め、前に送ってから経った時間の分を送る。止めた指でも進むように、フレームと Tick の両方から同じ処理を呼ぶ（1回に進める時間は 50ms まで）。位置が 100ms 届かなければ止める。向きは指を動かした側で、`NaturalScrolling` は使わない。慣性は付けない。
  - この2つの間は `PointerHoldChanged` を出し、ルーターが Tick ごとに「止める」を呼び直す。止めるのは 250ms の期限つきなので、処理が止まってもポインタは自動で動きだす。ほかのマウスが動いたら、その接触の間は止めない。触れたまま動かない指では、0.5 秒で放す。
- **Undecided（2本以上が置かれた直後）**: 基準の重心と「広がり」（重心からの平均距離）を記録し、次のどれかが成立するまで待つ。
  - ピンチ: |広がりの変化| ≥ しきい値 かつ |広がりの変化| ≥ 移動量 × 優勢比（既定 0.5）
  - スクロール（2本指）: 移動量 ≥ 開始しきい値 かつ |広がりの変化| < 移動量 × 優勢比
  - スワイプ（3/4本指）: 移動量 ≥ スワイプ距離 かつ 同上
  - 片方の指を固定したピンチ（広がりの変化 ≒ 重心の移動）はスクロールにならず、ピンチになる。
- **Scroll**: 重心の移動量 × 20 ホイール単位/mm × 速度。軸固定は開始時の向き（2倍以上の差）で決める。離した瞬間の速度（直近100ms）が最低速度以上なら慣性スクロール（v·e^(−摩擦·t) を積分）。
- **FastSwipeWatch**: 2本指スクロールを Windows に任せていて、「2本指で払う」がオンのときだけ入る。何も出力せずに重心の動きだけを追い、指を離した時点で、払ったかどうか（横向き・距離・速さ・時間）を判定する。
- **Pinch**: 広がりを指数平滑化（なめらかさ）し、ln(今回/前回) を PinchUpdated として送る。判定までの変化はデッドゾーンとして捨てる。
- **Suppressed**: 多指ジェスチャのあと指が減った状態。全指が離れるまで何もしない（ポインタが飛ぶのを防ぐ）。
- **タップ**: 最初の接触から全指が離れるまで、最大本数・最大移動量・時間を記録。閾値内ならタップ。
  タップしてドラッグ、2本指ダブルタップが有効なときは、判定のため Tapped を少し保留する（Tick で期限切れを送出）。
- **物理クリック**: レポートのボタンビットの変化。押した瞬間の指の本数でボタンを決め、離すまで同じボタンを保持。押下中は最も動いた指でドラッグ。
- **安全策**: 指が触れたまま一定時間フレームが来なければ、空フレームを入れて全解除。切断・一時停止時は `Reset()` でボタン解放・ピンチ終了。

## ズーム方式の共通化

段階的な方式（ホイール1ノッチ、キー1回、拡大鏡1段）は `StepZoomBackend` + `ZoomStepAccumulator` で共通化。
ln 倍率を「指の間隔2倍あたりのステップ数」で段数に換算し、端数は持ち越し、1秒あたりの上限を超える分は次の Tick に回す（滞留は最大3段）。
連続的な方式（画面全体ズーム、合成タッチ、高解像度ホイール）は ln 倍率をそのまま使う。

## 接続状態機械

```
Stopped --Start--> Searching --DeviceFound--> Opening --OpenSucceeded--> Initializing --Init(成功/失敗)--> Active
   ^                  |  ^                        |                                                      |
   |              NotFound |                    OpenFailed                                    ReadFailed / DeviceRemoved
  Stop                 v  | RetryElapsed / DeviceArrived                                                  v
 (どこからでも)      WaitingRetry <-----------------------------------------------------------------------+
                         ^
 Suspended <--SystemSuspending (どこからでも)     SystemResumed --> WaitingRetry（復帰待ち時間後に再検索）
 Active --ModeLost--> Initializing（読み取りは継続したまま再有効化）
```

- PTP 経由のとき: Scan = `GetRawInputDeviceList` で 0x0D/0x05 かつ Apple の VID/PID の入口を探す（状態機械に渡すパスは `rawinput:` + デバイス名）。Open = 解析器の準備、EnableMultitouch = 不要なので即成功、StartReading = 受信の転送を開始。取り外しは WM_INPUT_DEVICE_CHANGE（GIDC_REMOVAL）→ ReadFailed。ModeLost の判定は行わない。
- 再試行間隔: 失敗回数に応じて 1, 2, 4, 8… 秒（上限は設定）。切断直後は 1 秒。OS のデバイス追加通知で即時再検索。
- マルチタッチ有効化に失敗しても Active に進む（既に有効な場合や、他のコレクションで送れている場合があるため）。［レポートをコピー］の中身に「未確認」と出る。
- ModeLost: トラックパッドの通常マウス入力（Raw Input）が 2 秒以内にあり、タッチレポートが 2 秒以上ない場合。10 秒に 1 回、接続ごとに最大 5 回まで。

## エラーハンドリングの方針
- 入力送出・ズームの例外は ActionRouter で捕まえてログに残し、ジェスチャ処理は止めない。
- EngineHost で予期しない例外が起きたら、状態をリセットして続行。
- マウスフックを付けられないときは、ログに残して端スクロールは続ける（ポインタも一緒に動く）。次に触れたときに、また付けてみる。
- HID の読み取りエラーは ReadFailed として状態機械へ（自動再接続）。
- 設定ファイルの破損は退避して既定値で起動、利用者に通知。
- 設定を保存できなかったら、日本語で知らせて元の値のままにする。
- UI の例外は日本語のメッセージボックスで通知し、動作を継続。
