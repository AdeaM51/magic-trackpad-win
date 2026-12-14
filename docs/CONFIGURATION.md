# 設定項目

保存先: `%APPDATA%\MagicTrackpadWin\settings.json`。

トレイのアイコンを左クリックすると開く窓（右クリックのメニューの「設定」でも同じ）で変える。変えるとすぐに保存・反映され、窓の下に出る［元に戻す］で1つずつ戻せる。

| 窓の左の項目 | 変えられるもの |
|---|---|
| ジェスチャ | 本アプリが受け持つ操作の動作と速さ。「細かい判定の調整」を開くと、しきい値なども変えられる |
| アプリ別 | 決めたアプリを使っている間だけの、ピンチの動き（`AppProfiles`） |
| 全般 | 起動と通知、一時停止、ポインタの担当、ログの詳しさ。［最初の状態に戻す］もここ |
| 診断とログ | 生データをログに残すか（`Connection.LogRawReports`） |
| すべての項目 | この文書の表にある項目すべて（「画面に出ない」と書いたものと `AppProfiles` を除く）。右上の選択肢で、分類を切り替える |

- 下の表の「画面の名前」は、「すべての項目」での名前。単位は入力欄の右に、説明は名前の下に出る。「ジェスチャ」などのふだん使う画面では、同じ項目を別の言い方で出している所がある。選んで決める項目の値は、最後の「選択肢の名前」を見る。
- 範囲外の値は読み込み時・保存時に自動で補正され、ログに警告が出る（画面で入れた値は、その前に範囲の中へ直る）。
- 形式のバージョンは `SchemaVersion`（現在 3。画面に出ない）。古い形式の設定ファイルは読み込み時に v3 へ移行される（保存するまでファイルは古い形式のまま）。

## ジェスチャの担当（v3 から自動。設定項目なし）
担当は保存しない。実行時に Windows のタッチパッド設定（HKCU\Software\Microsoft\Windows\CurrentVersion\PrecisionTouchPad）を**読むだけ**で決める（書き換えない）。

- PTP ドライバー経由の接続中: Windows 側で**オン**の操作は Windows、**オフ**の操作は本アプリが処理する。Windows に同じ機能がない操作（下端で横スクロール・2本指ダブルタップ・2本指で払う・3本指ドラッグ・3本指ピンチ）は常に本アプリ。ポインタ移動と押し込みクリックは常に Windows。Windows の設定を読めないときは、二重に動かないよう Windows とみなす。
- 右端で縦スクロールだけは、決まりが少し違う。Windows の「シングルフィンガー スクロール」が**「右側」のときだけ** Windows で、無効・左側のとき、項目がない Windows のとき、設定を読めないときは本アプリ。
- PTP 以外（旧方式）の接続中: Windows はタッチを処理しないため、すべて本アプリが処理する。
- 本アプリは Windows の設定を 3 秒ごと（と、窓を前に出したとき）に読み直し、変わっていれば担当を切り替える（ログに「Windows のタッチパッド設定の変更を検知しました」）。
- 本アプリが処理する操作をさせたくないときは、「ジェスチャ」の画面で「動作なし」を選ぶか、スイッチをオフにする。3本指で動かす操作は「使わない」を選ぶ。ファイルでの書き方は下の表の右の列。

| ジェスチャ | Windows 側の対応項目（設定 > Bluetooth とデバイス > タッチパッド） | 本アプリにさせないとき |
|---|---|---|
| 1本指タップ | タップ > 1 本の指でタップしてシングル クリックする | `TapClick.OneFingerTap.Type` = `None` |
| タップしてドラッグ | タップ > 2 回タップしてドラッグすると複数選択 | `TapClick.TapToDrag` = false |
| 右端で縦スクロール | スクロールとズーム > シングルフィンガー スクロール（新しい Windows だけ） | `EdgeScroll.Right.Enabled` = false（既定） |
| 下端で横スクロール | なし | `EdgeScroll.Bottom.Enabled` = false（既定） |
| 2本指タップ | タップ > 2 本の指でタップして右クリックする | `TapClick.TwoFingerTap.Type` = `None` |
| 2本指スクロール | スクロールとズーム > 2 本の指をドラッグしてスクロールする | `Scroll.Enabled` = false |
| 2本指ピンチ | スクロールとズーム > ピンチ操作によるズーム | `Pinch.TwoFinger.Mode` = `Disabled` |
| 2本指ダブルタップ | なし | `TapClick.TwoFingerDoubleTap.Type` = `None`（既定） |
| 2本指で払う | なし | `Swipe.TwoFingerFastSwipe` = false（既定） |
| 3本指タップ | 3 本指ジェスチャ > タップ | `TapClick.ThreeFingerTap.Type` = `None` |
| 3本指ドラッグ | なし | `ThreeFingerDrag.Enabled` = false |
| 3本指ピンチ | なし | `Pinch.ThreeFinger.Mode` = `Disabled` |
| 3本指スワイプ | 3 本指ジェスチャ > スワイプ | `Swipe.ThreeFingerEnabled` = false（または上下左右をすべて `None`） |
| 4本指タップ | 4 本指ジェスチャ > タップ | `TapClick.FourFingerTap.Type` = `None` |
| 4本指スワイプ | 4 本指ジェスチャ > スワイプ | `Swipe.FourFinger*` をすべて `None` |

- `TapClick.TapToClick` と `Swipe.Enabled` は実効設定で自動的に決まる（保存値は使わない。画面に出ない）。全体の `Pinch.TwoFinger.Enabled`・`Pinch.ThreeFinger.Enabled` も使わない（画面に出ない）。同じ名前の項目が効くのは、アプリ別の登録の中だけ（そのアプリだけピンチを止めるとき）。
- 移行: v1 → v2 で担当（`Roles`）を作り、v2 → v3 で `Roles` を削除する。`Off`（使わない）だったものは上の表の書き方に移す。3本指ドラッグの `Speed` は「ポインタ速度 × 旧 Speed」にし（既定値のままの 1.0 だった場合は新しい既定 1.5）、`Acceleration` はポインタの加速を引き継ぐ。移行前のファイルの控えは自動では作らない。

## General（全般）
| キー | 画面の名前 | 既定 | 説明 |
|---|---|---|---|
| Enabled | ジェスチャを使う | true | false でジェスチャ処理を停止（メニューの「一時停止」と同じ） |
| StartWithWindows | PC の起動時に自動で始める | false | サインイン時に自動起動（HKCU\...\Run）。メニューのスイッチでも変えられる。オンなのに登録がないか、登録先の exe がなくなっているときは、起動したときに登録し直す |
| PointerOwnership | ポインタの担当 | Auto | ポインタ移動と物理クリックをどちらが出すか（上の役割分担が効いている間は無視） |
| ShowNotifications | 接続が切れたとき・戻ったときに知らせる | true | false で、トレイの通知をすべて出さない |
| LogLevel | ログの詳しさ | Info | |
| GesturesLayout | 「ジェスチャ」の見せ方 | ListAndDetail | 「ジェスチャ」の画面の右上で選ぶ3つの見せ方。動きには関係しない（［最初の状態に戻す］でも変わらない） |

## Pointer（ポインタ）
PTP ドライバーでつないでいる間は、ポインタは Windows が動かすため、ここの値は使われない。

| キー | 画面の名前 | 既定 | 範囲 |
|---|---|---|---|
| Enabled | 1本指でポインタを動かす | true | |
| Speed | ポインタの速さ | 1.0 | 0.1〜5 |
| Acceleration | 加速 | 1.0 | 0〜3（0 で加速なし） |

## Scroll（スクロール）
| キー | 画面の名前 | 既定 | 範囲・説明 |
|---|---|---|---|
| Enabled | 2本指スクロールを使う | true | 本アプリが処理するときだけ意味がある |
| Speed | スクロールの速さ | 1.0 | 0.1〜5 |
| SpeedLimitMmPerSec | 速さの上限 | 400 | 0〜1500 mm/秒。指の速さがこれを超えた分はスクロールに反映しない（慣性の初速も同じ上限）。0 で制限なし |
| NaturalScrolling | ナチュラルスクロール | true | Mac と同じ向き |
| Horizontal | 横スクロール | true | |
| AxisLock | 軸の固定 | true | 動き始めの向きで縦/横に固定 |
| StartThresholdMm | 開始しきい値 | 1.5 | 0.3〜10 mm |
| Inertia | 慣性スクロール | true | |
| InertiaFriction | 慣性の減衰 | 3.5 | 0.5〜20（大きいほど早く止まる） |
| InertiaMinVelocity | 慣性を始める最低の速さ | 40 | 5〜500 mm/秒 |
| WheelResolution | ホイールの細かさ | HighResolution | |
| TouchScrollProcesses | 合成タッチでスクロールするアプリ | `StartMenuExperienceHost, SearchHost, ShellExperienceHost, SystemSettings, CalculatorApp, WinStore.App, Photos, Time, Microsoft.Media.Player` | 既定には、ホイールで正しく動かないと実機で確認した Windows 標準アプリ（電卓・Store・フォト・クロック・メディア プレーヤー）も含む。カーソルの直下のウィンドウ（設定アプリのように外枠が ApplicationFrameHost の場合は中身の SystemSettings）がこのプロセスのときは、ホイールの代わりに合成タッチ（1本指でなぞる操作）でスクロールする。スタート画面など、タッチパッドに触れている間はホイールが効かない Windows の画面向け。カンマ区切り・.exe 省略可・大文字小文字は区別しない。空欄で常にホイール。判定はスクロールの始まりに1回だけ行い、慣性が終わるまで同じ方式で送る |
| TouchScrollPixelsPerNotch | 合成タッチの移動量 | 60 | 5〜300 px/ノッチ。合成タッチのとき、ホイール1ノッチ（120）分を何ピクセルなぞる動きにするか |
| NotchWheelProcesses | ノッチ単位で送るアプリ | `Lightroom` | カーソルの下のウィンドウがこのプロセスのときは、WheelResolution に関係なく 120（1ノッチ）単位で送る。細かい量を1ノッチとして扱って飛びすぎるアプリ（Lightroom Classic）向け。カンマ区切り |
| NotchWheelSpeed | ノッチ単位で送るアプリの速さ | 0.7 | 0.1〜2.0。NotchWheelProcesses のアプリだけに掛けるスクロール量の倍率（小さいほどゆっくり） |

## EdgeScroll（端スクロール）
トラックパッドの右の端を1本指で上下になぞると縦に、下の端を左右になぞると横にスクロールする。なぞっている間、ポインタは動かない。`Right` と `Bottom` は、同じ4つの項目を持つ。

| キー | 画面の名前 | 既定 | 範囲・説明 |
|---|---|---|---|
| Right.Enabled / Bottom.Enabled | 右端で縦スクロール / 下端で横スクロール | false | |
| Right.Motion / Bottom.Motion | 動き方 | Follow | Follow（なぞった分だけ動く）か Auto（離すまで進み続ける）。右端と下端で別々に選べる |
| Right.Speed / Bottom.Speed | スクロールの速さ | 1.0 | 0.1〜5。`Follow` は、1.0 のとき 3mm なぞるとホイール1ノッチ。`Auto` は、下の表の速さに掛ける |
| Right.WidthMm / Bottom.WidthMm | 端の幅 | 10 | 3〜30 mm。端からこの幅の中で触れ始めたときだけ、スクロールにする（なぞり始めたあとは、外れても続く） |
| NaturalScrolling | ナチュラルスクロール | true | `Follow` の端に共通。Mac と同じ向き。`Auto` の端には効かない |
| Inertia | 慣性スクロール | true | `Follow` の端に共通。`Auto` の端には効かない。勢いの強さと速さの上限は、`Scroll` の `InertiaFriction`・`InertiaMinVelocity`・`SpeedLimitMmPerSec` と同じ |
| StartThresholdMm | 開始しきい値 | 1.5 | 0.3〜10 mm。この距離を動いたときに、端に沿っていればスクロール。端から離れる動きは、3mm 動いた所でポインタ移動にする。ななめなら、この距離からさらに 3mm 動くまで待って決める |

- `Auto`（オートスクロール）は、マウスのホイールを押し込んだときと同じ動き。触れた場所を起点に、指を動かした側へ進み続ける。起点から離すほど速く、起点に戻すと止まり、反対側へ動かすと逆に進む。指を離すと、その場で止まる。速さは次のとおり（速さ 1.0 のとき。起点から 2mm までは進まず、上限は1秒に80ノッチ）。

  | 起点から端に沿って動かした距離 | 5mm | 7mm | 12mm | 17mm | 22mm | 32mm |
  |---|---|---|---|---|---|---|
  | 1秒に進むホイールのノッチ数 | 約0.5 | 1.5 | 6 | 13.5 | 24 | 54 |

- 始まらないとき: 中央から端へ動かしたとき、押し込んでいるとき、2本以上の指で触れたとき、タップの直後（`TapClick.TapDragWindowMs` の間。Windows か本アプリで「タップしてドラッグ」を使っているときだけ）。
- なぞっている途中で押し込んでも、スクロールは続き、ポインタも動かない（クリックはそのまま届く）。
- 送るのはいつもホイール。`Scroll.TouchScrollProcesses` のアプリでも、合成タッチは使わない。`NotchWheelProcesses`・`NotchWheelSpeed` は、2本指と同じように効く。

## TapClick（タップ / クリック）
| キー | 画面の名前 | 既定 | 範囲・説明 |
|---|---|---|---|
| TapToClick | （画面に出ない） | true | 使わない |
| TapMaxDurationMs | タップの最大時間 | 180 | 50〜600 ミリ秒 |
| TapMaxMovementMm | タップ中の最大移動 | 2.0 | 0.5〜10 mm |
| OneFingerTap | 1本指タップ | LeftClick | 動作（下の ActionBinding） |
| TwoFingerTap | 2本指タップ | RightClick | 動作 |
| ThreeFingerTap | 3本指タップ | MiddleClick | 動作 |
| FourFingerTap | 4本指タップ | KeyChord `Win+W` | 動作（既定はウィジェットを開く） |
| TwoFingerDoubleTap | 2本指ダブルタップ | None | 動作。例: ZoomReset（スマートズーム相当）。割り当てると、2本指タップの右クリックが少し遅れる |
| DoubleTapWindowMs | ダブルタップの間隔 | 300 | 100〜800 ミリ秒 |
| TapToDrag | タップしてドラッグ | true | タップ直後に触れて動かすとドラッグ（本アプリが処理するときだけ。オンの間は1本指タップのクリックが受付時間ぶん遅れる） |
| TapDragWindowMs | タップしてドラッグの受付時間 | 220 | 100〜800 ミリ秒 |
| OneFingerClick | 1本指で押し込み | Left | 押すボタン |
| TwoFingerClick | 2本指で押し込み | Right | 押すボタン |
| ThreeFingerClick | 3本指で押し込み | Middle | 押すボタン |
| BottomRightCornerRightClick | 右下隅の押し込みで右クリック | false | |

押し込みの4項目は、PTP ドライバーでつないでいる間は使われない（Windows が処理する）。

## Pinch（ピンチ / ズーム）
`TwoFinger`（2本指ピンチ）と `ThreeFinger`（3本指ピンチ）は同じ構造（PinchGestureSettings）。「ジェスチャ」と「アプリ別」の「細かい判定の調整」には、選んでいる方式で効く項目だけが出る。

| キー | 画面の名前 | 2本指の既定 | 3本指の既定 | 範囲・説明 |
|---|---|---|---|---|
| Enabled | ピンチを使う | true | true | 「アプリ別」の登録だけで使う（全体の設定では画面に出ない） |
| Mode | ズームの方式 | CtrlWheel | MagnifierKeys | |
| Sensitivity | ズームの感度 | 1.0 | 1.0 | 0.1〜5 |
| ThresholdMm | 開始しきい値 | 2.5 | 3.5 | 0.5〜20 mm（指の広がりの変化。デッドゾーン） |
| InvertDirection | 方向を反転 | false | false | |
| StepsPerDoubling | 指の広がり2倍あたりのステップ数 | 4 | 2 | 0.5〜40 |
| WheelResolution | ホイールの細かさ | Notch | Notch | CtrlWheel のときのみ |
| ZoomInKeys | 拡大のキー | Ctrl+NumpadAdd | 同左 | CustomKeys のときのみ |
| ZoomOutKeys | 縮小のキー | Ctrl+NumpadSubtract | 同左 | CustomKeys のときのみ |
| MaxStepsPerSecond | 1秒あたりの最大ステップ数 | 25 | 8 | 1〜120 |
| MaxMagnification | 画面全体ズームの最大倍率 | 8 | 8 | 1.5〜16（ScreenMagnification のときのみ） |
| TouchSpreadPx | 合成タッチの初期間隔 | 150 | 150 | 40〜600 px（TouchPinch のときのみ） |

2本指と3本指に共通:

| キー | 画面の名前 | 既定 | 範囲・説明 |
|---|---|---|---|
| Smoothing | なめらかさ | 0.3 | 0〜0.9（大きいほど揺れを抑える） |
| DominanceRatio | ピンチ判定の優勢比 | 0.5 | 0.1〜3。指の広がりの変化が、移動量に対してこの比率以上ならピンチ |
| MinSpreadMm | 最小の指間隔 | 4 | 1〜20 mm |

## Swipe（スワイプ）
| キー | 画面の名前 | 既定 | 範囲・説明 |
|---|---|---|---|
| Enabled | （画面に出ない） | true | 使わない |
| ThresholdMm | 判定距離 | 12 | 4〜60 mm。3本指・4本指スワイプの判定 |
| TwoFingerFastSwipe | 2本指で払う操作を使う | false | |
| TwoFingerFastSwipeMinSpeed | 最低の速さ | 150 | 50〜1000 mm/秒 |
| TwoFingerFastSwipeMinDistanceMm | 最低の距離 | 15 | 5〜60 mm |
| TwoFingerFastSwipeMaxDurationMs | 最大の時間 | 350 | 100〜1000 ミリ秒 |
| TwoFingerLeft | 左へ払う | `Alt+Right` | 2本指。進む |
| TwoFingerRight | 右へ払う | `Alt+Left` | 2本指。戻る |
| ThreeFingerEnabled | 3本指スワイプを使う | true | 3本指ドラッグを使っていない間に効く（下の説明） |
| ThreeFingerUp | 上 | `Win+Tab` | 3本指。タスクビュー |
| ThreeFingerDown | 下 | `Win+D` | 3本指。デスクトップを表示 |
| ThreeFingerLeft | 左 | `Alt+Right` | 3本指。進む |
| ThreeFingerRight | 右 | `Alt+Left` | 3本指。戻る |
| FourFingerUp | 上 | `Win+Tab` | 4本指。タスクビュー |
| FourFingerDown | 下 | `Win+D` | 4本指。デスクトップを表示 |
| FourFingerLeft | 左 | `Ctrl+Win+Right` | 4本指。次のデスクトップ |
| FourFingerRight | 右 | `Ctrl+Win+Left` | 4本指。前のデスクトップ |

- 3本指で動かしたときの動きは、「ジェスチャ」の画面では「ドラッグ・スワイプ・使わない」の3択で、2つの項目の組み合わせで表す（Core の `ThreeFingerMoves`）。ドラッグ = `ThreeFingerDrag.Enabled` true（`Button` が `None` 以外）、スワイプ = ドラッグが false で `Swipe.ThreeFingerEnabled` true、使わない = どちらも false。選び直しても、ボタン・速さ・上下左右の割り当ては消えない。
- `ThreeFingerEnabled` がない設定ファイルは、true として読む。

## ThreeFingerDrag（3本指ドラッグ）
| キー | 画面の名前 | 既定 | 範囲・説明 |
|---|---|---|---|
| Enabled | 3本指ドラッグを使う | true | オンの間は3本指スワイプ無効（3本指ピンチは使える）。メニューのスイッチでも変えられる |
| Button | 押すボタン | Left | None にすると、ドラッグを使わないのと同じ |
| DropWhenFingerLifted | 指を1本離したらドロップする | true | false なら全指を離すまでドラッグ継続 |
| StartThresholdMm | 開始しきい値 | 2.0 | 0.5〜20 mm |
| Speed | 移動の速さ | 1.5 | 0.1〜5（1.0 で指 1mm あたり 8 ピクセル。v3 からポインタ速度は掛けない） |
| Acceleration | 加速 | 1.0 | 0〜3（指を速く動かしたときに移動量を増やす度合い。0 で加速なし） |

## ClickFeel（クリックの感触。現時点では効果なし）
| キー | 画面の名前 | 既定 | 説明 |
|---|---|---|---|
| SilentClicking | サイレントクリック | true | |
| Strength | クリックの強さ | Firm | |
| LightReportHex | 強さ: 軽い | 空 | この強さのときに送るフィーチャーレポート（16進、先頭はレポートID）。空なら送らない |
| MediumReportHex | 強さ: 中くらい | 空 | 同上 |
| FirmReportHex | 強さ: 硬い | 空 | 同上 |
| SilentOnReportHex | サイレント: オン | 空 | 同上 |
| SilentOffReportHex | サイレント: オフ | 空 | 同上 |

接続（マルチタッチ有効化の直後）と設定保存のたびに送信し、結果はログに出る。通信形式は未解明。

## PalmRejection（誤タッチ防止）
| キー | 画面の名前 | 既定 | 範囲・説明 |
|---|---|---|---|
| MaxTouchMajor | 手のひら判定の接触サイズ | 0（無効） | 0〜255。「すべての項目」の「誤タッチ防止」で、すぐ下に出る「いま触れている指の大きさ」を見ながら決める |
| IgnoreBottomEdgeMm | 手前の端を無視 | 0 | 0〜40 mm |
| IgnoreSideEdgeMm | 左右の端を無視 | 0 | 0〜30 mm |

端スクロールと両方使うときは、端スクロールを優先する。無視する範囲でも、端に沿ってなぞる動きだけはスクロールになり、タップなどは無視のまま。

## Connection（接続）
| キー | 画面の名前 | 既定 | 範囲・説明 |
|---|---|---|---|
| AutoReconnect | 自動再接続 | true | |
| RetryMaxIntervalSec | 再試行の最大間隔 | 15 | 2〜300 秒 |
| ResumeDelayMs | スリープ復帰後の待ち時間 | 2000 | 0〜15000 ミリ秒 |
| ReenableOnModeLost | マルチタッチの自動再有効化 | true | 通常マウスに戻ったら再有効化（旧方式の HID 直接読み取り時のみ。PTP 経由では使わない） |
| StaleFrameTimeoutMs | データが途絶えたら指を離したとみなす時間 | 1500 | 200〜5000 ミリ秒 |
| ReportHeaderBytes | レポートのヘッダ長 | 4 | 2〜16 バイト（旧方式の 0x31 レポート用。PTP 経由では使わない） |
| LogRawReports | 生データをログに記録 | false | 受信レポートの 16 進をログへ。「診断とログ」の「生データをログに残す」と同じ |

## AppProfiles（アプリ別）
```json
"AppProfiles": [
  {
    "Name": "Photoshop",
    "Enabled": true,
    "ProcessNames": "Photoshop.exe",
    "OverrideTwoFingerPinch": true,
    "TwoFingerPinch": { "Mode": "CustomKeys", "ZoomInKeys": "Ctrl+=", "ZoomOutKeys": "Ctrl+-", "StepsPerDoubling": 3 },
    "OverrideThreeFingerPinch": false
  }
]
```

| キー | 画面の名前 | 説明 |
|---|---|---|
| Name | 名前 | 箱の見出しになる |
| Enabled | 使う | false で、登録を残したまま止める |
| ProcessNames | 対象のアプリ | カンマ区切り（`.exe` 省略可、大文字小文字は区別しない） |
| OverrideTwoFingerPinch | 2本指ピンチを変える | true のときだけ `TwoFingerPinch` を使う |
| OverrideThreeFingerPinch | 3本指ピンチを変える | true のときだけ `ThreeFingerPinch` を使う |
| TwoFingerPinch・ThreeFingerPinch | （ズームの方式・ズームの感度など） | 中身は上の Pinch の表と同じ |

最初に一致した有効な登録を使う。［外す］は登録ごと消す（［元に戻す］で戻せる）。一時的に止めるだけなら「使う」をオフにする。

## ActionBinding（単発の動作）
`{ "Type": "KeyChord", "Keys": "Ctrl+Shift+T" }` の形。

| Type | 画面の名前 |
|---|---|
| None | 動作なし |
| LeftClick | 左クリック |
| RightClick | 右クリック |
| MiddleClick | 中クリック |
| DoubleClick | ダブルクリック |
| KeyChord | キー入力 |
| ZoomIn | アプリ内ズームイン（Ctrl + テンキー+） |
| ZoomOut | アプリ内ズームアウト（Ctrl + テンキー-） |
| ZoomReset | ズームを100%に戻す（Ctrl + 0） |
| MagnifierZoomIn | 拡大鏡で拡大（Win + +） |
| MagnifierZoomOut | 拡大鏡で縮小（Win + -） |
| MagnifierClose | 拡大鏡を閉じる（Win + Esc） |
| ScreenZoomReset | 画面全体のズームを解除 |

キー名: A〜Z, 0〜9, F1〜F24, Left/Right/Up/Down, Tab, Enter, Esc, Space, Backspace, Delete, Insert, Home, End, PageUp, PageDown, `=`(OemPlus), `-`(OemMinus), NumpadAdd, NumpadSubtract, Numpad0〜9, BrowserBack, BrowserForward, VolumeUp/Down/Mute, MediaPlayPause など。修飾: Ctrl, Shift, Alt, Win。
画面では `Alt+→`・`Ctrl+テンキー+` のように出し、その書き方でも入力できる（ファイルには上の名前で保存する）。

## 選択肢の名前
ファイルには左の英語名で保存する。

| 種類（使う項目） | 値 | 画面の名前 |
|---|---|---|
| ズームの方式（`Mode`） | CtrlWheel | Ctrl + ホイール（ブラウザ・Office など多くのアプリ） |
| | TouchPinch | タッチのピンチを合成（なめらか。タッチ対応アプリ向け） |
| | CtrlPlusMinus | Ctrl + + / -（キーボードのショートカット） |
| | MagnifierKeys | Windows 拡大鏡 |
| | ScreenMagnification | 画面全体ズーム（なめらか） |
| | CustomKeys | 任意のキー（キーは細かい調整で決める） |
| | Disabled | 動作なし |
| ホイールの細かさ（`WheelResolution`） | Notch | ノッチ単位（多くのアプリで確実に動く） |
| | HighResolution | 細かく（なめらか。対応アプリのみ） |
| 端スクロールの動き方（`Motion`） | Follow | なぞった分だけ動く |
| | Auto | 離すまで進み続ける（オートスクロール） |
| 押すボタン（`Button`・`*Click`） | None | なし |
| | Left | 左ボタン |
| | Right | 右ボタン |
| | Middle | 中ボタン |
| ポインタの担当（`PointerOwnership`） | Auto | 自動（トラックパッドがマウスとして動いていれば任せる） |
| | App | 常にこのアプリ |
| | Device | 常に Windows（標準のマウスの動き） |
| ログの詳しさ（`LogLevel`） | Trace | 詳細（トレース） |
| | Debug | デバッグ |
| | Info | 通常 |
| | Warning | 警告以上 |
| | Error | エラーのみ |
| 「ジェスチャ」の見せ方（`GesturesLayout`） | ByFingerCount | 本数で分ける |
| | ListAndDetail | 一覧 |
| | AllInOne | 1枚に全部 |
| クリックの強さ（`Strength`） | Light | 軽い |
| | Medium | 中くらい |
| | Firm | 硬い |
