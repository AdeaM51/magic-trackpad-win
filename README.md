<img src="docs/images/icon.png" width="88" alt="">

# MagicTrackpadWin

USB-C の Apple Magic Trackpad を、Windows 11 でもっと使いやすくする無料のアプリです。
**3本指ドラッグ**、**3本指ピンチのズーム**、**2本指で払う「戻る・進む」**、**端をなぞるスクロール** など、Windows だけではできない操作を足します。

[**ダウンロード**](https://github.com/AdeaM51/magic-trackpad-win/releases/latest) ・ [使い始める](#使い始める) ・ [困ったとき](#困ったとき) ・ [English](#english)

![設定の画面。左上の板に、いま触れている3本の指が映っている。右側で、3本指ドラッグの速さなどを変えられる](docs/images/gestures.png)

> [!IMPORTANT]
> **このアプリだけでは動きません。** 先に、別の方が公開している無料のドライバー [MagicTrackpad2ForWindows](https://github.com/vitoplantamura/MagicTrackpad2ForWindows) を入れます（この説明書では「PTP ドライバー」と呼びます）。手順は「[使い始める](#使い始める)」にあります。

## できること

| 操作 | 最初の動作 | 変えられること |
|---|---|---|
| **3本指でなぞる** | ドラッグ。左ボタンを押したまま動かすのと同じで、ウィンドウの移動・文字の選択・ファイルの移動に使える | 速さ、加速、指を離したときの動き。「スワイプ」や「使わない」にもできる |
| **3本指でつまむ・広げる** | 画面の縮小・拡大（Windows 拡大鏡） | ズームの方式（6種類）と感度 |
| **3本指でタップ** | 中クリック | クリックの種類、好きなキー |
| **4本指でタップ** | ウィジェットを開く（Win+W） | クリックの種類、好きなキー |
| **2本指ですばやく払う** | 最初はオフ。オンにすると、右へ払うと「戻る」、左へ払うと「進む」 | 割り当てるキー、判定の細かさ |
| **2本指でダブルタップ** | 最初は動作なし | クリックの種類、好きなキー |
| **端を1本指でなぞる** | 最初はオフ。オンにすると、右端で縦に、下端で横にスクロールする（「[端スクロール](#端スクロール)」） | 動き方（2種類）、速さ、端の幅 |

- **Windows と二重に動きません。** ポインタ・クリック・スクロールなど、Windows が得意な操作は Windows に任せます。Windows の設定でオフにした操作だけを、このアプリが受け持ちます。
- **アプリごとに変えられます。** 決めたアプリを使っている間だけ、ピンチの動きを変えられます。
- **すぐに反映、すぐに戻せます。** 設定は変えたその場で効き、［元に戻す］で戻せます。
- **指が届いているかが、目で見えます。** 触れている指が画面に映るので、動かないときの原因を探しやすくなっています。
- **インターネットには何も送りません。** 設定とログは、自分の PC の中だけに保存します。

## 使う前に

| 要るもの | |
|---|---|
| PC | Windows 11（Intel か AMD の CPU） |
| トラックパッド | Apple Magic Trackpad の **USB-C モデル**。USB ケーブルでも、Bluetooth でも |
| ドライバー | [PTP ドライバー v2.3](https://github.com/vitoplantamura/MagicTrackpad2ForWindows/releases/tag/v2.3)（無料） |

> [!NOTE]
> 動作を確かめたのは、**作者の PC 1台だけ**です（Windows 11 26H2、USB-C モデル、PTP ドライバー v2.3）。USB 接続でも、Bluetooth 接続でも使っています。Lightning モデルやほかの PC で動くかどうかは、分かりません。

## 使い始める

上から順に進めてください。途中で、PC の再起動が1〜2回あります。

### 1. ほかの Magic Trackpad 用のソフトを外す（入っている PC だけ）

ソフトとドライバーの両方をアンインストールして、PC を再起動します。残っていると、指の位置がこのアプリまで届かないことがあります。PTP ドライバーの公式ページでも、先に外すことがすすめられています。

### 2. トラックパッドをつなぐ

USB ケーブルでつなぐか、設定 →「Bluetooth とデバイス」でペアリングします。

### 3. PTP ドライバーを入れる

ドライバーは、機器を Windows で使えるようにするソフトです。PTP ドライバーを入れると、Magic Trackpad が Windows の「高精度タッチパッド」（Precision Touchpad）として動き、指の位置をアプリが受け取れるようになります。

1. [v2.3 のページ](https://github.com/vitoplantamura/MagicTrackpad2ForWindows/releases/tag/v2.3) を開き、「Assets」の中の `MT2FW11-amd64-20261111-MSSigned.zip` をダウンロードします。
2. ZIP を右クリック →「すべて展開」で開きます。
3. `AMD64` フォルダの中の `AmtPtpDevice.inf` を右クリック →「インストール」を選びます。見当たらないときは、「その他のオプションを確認」を選ぶと出てきます。確認の画面が出たら「はい」と答えます。
4. PC を再起動します。
5. デバイス マネージャー（スタート ボタンを右クリックすると選べます）の「ヒューマン インターフェイス デバイス」に、次の名前があれば入っています。
   - USB でつないでいるとき: `Apple USB Precision Touchpad Device (User-mode)`
   - Bluetooth でつないでいるとき: `Apple Multi-touch Trackpad HID Filter`

<details>
<summary>ダウンロードしたドライバーが本物かを確かめたいとき</summary>

スタート メニューで「PowerShell」と打って開いた画面で、次を実行します（「ダウンロード」フォルダに置いた場合）。

```powershell
Get-FileHash "$env:USERPROFILE\Downloads\MT2FW11-amd64-20261111-MSSigned.zip"
```

出てきた `Hash` が、次の値（公式ページにあるものと同じ）なら本物です。

```
CBCC67302E03B83733A3C4E42B1667E6AE3BFE333B33879CDE2F4115A6608121
```

</details>

### 4. Windows のタッチパッドの設定を変える

設定 →「Bluetooth とデバイス」→「タッチパッド」で、次の3つを **「なし」** にします。ほかはそのままで構いません。

| 場所 | 項目 | 残しておくと |
|---|---|---|
| 3 本指ジェスチャ | スワイプ | 3本指ドラッグと一緒に、Windows のスワイプ（アプリの切り替えなど）も動いてしまう |
| 3 本指ジェスチャ | タップ | Windows の動作になり、このアプリの割り当て（中クリック）が使われない |
| 4 本指ジェスチャ | タップ | Windows の動作になり、このアプリの割り当て（ウィジェット）が使われない |

「タッチパッド」が見当たらないときは、手順3のドライバーが入っているかを確かめてください。

### 5. MagicTrackpadWin を起動する

1. [ダウンロードのページ](https://github.com/AdeaM51/magic-trackpad-win/releases/latest) の「Assets」から `MagicTrackpadWin-1.1.0-win-x64.zip` をダウンロードし、右クリック →「すべて展開」で開きます。インストーラーはありません。
2. 開いたフォルダを、あとで消さない場所に移します（例: `C:\Users\あなたの名前` の中）。
3. `MagicTrackpadWin.exe` をダブルクリックします。
4. 画面の右下、時計のそばにアイコンが出ます。見えないときは「＾」を押すと、中にあります。

最初の1回だけ、ウイルス対策ソフトが新しいファイルを調べるあいだ、起動が断られたり、30秒ほど待たされたりすることがあります。少し待ってから、もう一度ダブルクリックしてください。

「**Windows によって PC が保護されました**」と出たら、「詳細情報」→「実行」と進みます。発行元を証明する有料の署名を付けていないために出る表示です。気になる場合は、[コード](src)を読んで自分でビルドすることもできます。
Windows の「スマート アプリ コントロール」がオンの PC では、止められて起動できないことがあります。PC を守るための機能なので、このアプリのために切ることはおすすめしません。

### 6. 動いているかを確かめる

アイコンを左クリックすると、設定の画面が開きます。トラックパッドに触れてみて、**左上の板に指が映れば成功**です。
ウィンドウのいちばん上（タイトルバー）にポインタを置き、3本指でなぞると、ウィンドウが動きます。

### 7. PC の起動時に自動で始まるようにする

アイコンを右クリック →「PC の起動時に自動で始める」をオンにします。
オフのままだと、PC を再起動したあとはアプリが止まったままになります。手順4で Windows 側を「なし」にした操作は、アプリが止まっている間は何も起きません。

## 使い方

### トレイのアイコン

<img src="docs/images/menu.png" width="288" align="right" alt="アイコンを右クリックしたときのメニュー。一時停止、3本指ドラッグ、自動起動のスイッチなどがある">

左クリックで設定の画面、右クリックでメニューが開きます。状態は、アイコンの形で分かります。

| アイコン | 状態 |
|---|---|
| <img src="docs/images/tray-connected.png" width="36" alt="指3本"> | 接続中 |
| <img src="docs/images/tray-paused.png" width="36" alt="縦線2本"> | 一時停止中 |
| <img src="docs/images/tray-disconnected.png" width="36" alt="斜線"> | 未接続 |
| <img src="docs/images/tray-attention.png" width="36" alt="橙の「!」"> | つながっているのに、指の動きが届いていない |

メニューの「困ったとき」の中に、つなぎ直しと診断があります。

<br clear="right">

### 設定の画面

| 左の項目 | 中身 |
|---|---|
| ジェスチャ | 操作ごとの動作と速さ。最初は「一覧」で開き、右上で「本数で分ける」「1枚に全部」に変えられる |
| アプリ別 | 決めたアプリを使っている間だけの、ピンチの動き |
| 全般 | 起動と通知、一時停止、最初の状態に戻す |
| 診断とログ | 触れている指、認識したジェスチャ、接続の状態、ログ |
| すべての項目 | 細かい値を、分類ごとに変える |

![最初に開く「一覧」の画面。左で操作を選び、右で動きを変える](docs/images/gestures-list.png)

「Windows が受け持つ」と出ている操作は、Windows の設定でオフにすると、このアプリで変えられるようになります。全部の項目の説明は、[設定項目の一覧](docs/CONFIGURATION.md)にあります。

### 端スクロール

トラックパッドの端を1本指でなぞって、画面をスクロールします。右端を上下になぞると縦に、下端を左右になぞると横に動きます。なぞっている間、ポインタは動きません。

最初はオフです。「ジェスチャ」の「右端で縦スクロール」「下端で横スクロール」で、使うほうをオンにします。動き方は、端ごとに選べます。

| 動き方 | 起きること |
|---|---|
| なぞった分だけ動く（最初の設定） | 2本指のスクロールと同じで、指の動きに合わせて進む |
| 離すまで進み続ける | マウスのホイールを押し込んだときの「オートスクロール」と同じ。触れた場所から離すほど速く進み、戻すと止まる。指を離しても止まる。長いページを読むときに向いている |

![端スクロールの設定。右端と下端のそれぞれに、オン・オフのスイッチと、動き方、速さがある](docs/images/edge-scroll.png)

- 端から 10mm の中で触れ始めたときだけ、スクロールになります。中央から端へ動かしたときは、ふつうのポインタ移動です。幅は「細かい判定の調整」で変えられます。
- 1本指でタップしたすぐあと（0.2秒ほど）は、始まりません。Windows の「2 回タップしてドラッグすると複数選択」をオフにすると、すぐに始められます。
- 使えることを確かめたのは、Chrome・Claude・Lightroom の上だけです。動かないアプリがあるかもしれません。そのときは、2本指でスクロールしてください。

### ズームの方式

3本指ピンチ（と、Windows の設定でオフにしたときの2本指ピンチ）の動きは、次から選べます。

| 方式 | 起きること | 向いている場面 |
|---|---|---|
| Windows 拡大鏡 | Windows の拡大鏡で、画面全体を拡大する | 画面全体を大きく見たい |
| 画面全体ズーム（なめらか） | カーソルの位置を中心に、画面をなめらかに拡大する | 同上。主モニターだけ |
| Ctrl + ホイール | Ctrl を押しながらホイールを回したのと同じ | ブラウザ、Office、画像のアプリなど |
| Ctrl + + / - | キーボードのズームと同じ | ホイールに反応しないアプリ |
| 任意のキー | 好きなキーを送る | 独自のショートカットを持つアプリ |
| タッチのピンチを合成 | 画面を2本の指で広げたのと同じ | タッチに対応したアプリ |

拡大鏡は、キーボードの Win+Esc で閉じられます。

## Windows との受け持ち

PTP ドライバーを入れると、Windows 自身もトラックパッドの操作を処理します。二重に動かないように、このアプリは Windows のタッチパッドの設定を読み（書き換えはしません）、受け持つ操作を自動で決めます。Windows の設定を変えると、数秒で切り替わります。

| 操作 | 受け持つ側 |
|---|---|
| ポインタの移動、押し込みのクリック | いつも Windows |
| 1〜4本指のタップ、タップしてドラッグ、2本指のスクロールとピンチ、3本指・4本指のスワイプ | Windows の設定でオンなら Windows、オフ（なし）ならこのアプリ |
| 右端で縦スクロール | Windows の「シングルフィンガー スクロール」（新しい Windows だけにある項目）が「右側」なら Windows、ほかはこのアプリ |
| 下端で横スクロール、3本指ドラッグ、3本指ピンチ、2本指で払う、2本指ダブルタップ | いつもこのアプリ（Windows に同じ機能がない） |

## 困ったとき

| 症状 | 確かめること |
|---|---|
| 3本指・4本指の操作が、何も起きない | 時計のそばにアイコンがあるか（アプリが動いているか）。「一時停止」になっていないか |
| ダブルクリックしても起動しない | 最初の1回は、ウイルス対策ソフトの検査が終わるまで待って、もう一度。「スマート アプリ コントロール」がオンの PC では、起動できないことがある（手順5） |
| アイコンに斜線が付いている（未接続） | トラックパッドの電源と接続。手順3の5で、ドライバーが入っているか |
| アイコンに橙の「!」が付いている | アイコンを右クリック →「困ったとき」→「トラックパッドにつなぎ直す」 |
| 3本指でなぞると、アプリの切り替えなども一緒に動く | 手順4の、3本指のスワイプが「なし」になっているか |
| 一部のアプリの上でだけ効かない | そのアプリが管理者として動いていないか（下の「知っておいてほしいこと」） |
| 端をなぞっても、スクロールしない | 「ジェスチャ」でオンにしてあるか（最初はオフ）。端から 10mm の中で触れ始めているか。ほかのアプリの上では動くか |
| 3本指スワイプが効かない | 3本指ドラッグを使っている間は、スワイプは使えない |

### 不具合を知らせるとき

1. アイコンを右クリック →「困ったとき」→「診断とログを見る」を開き、［レポートをコピー］を押します。
2. [Issues](https://github.com/AdeaM51/magic-trackpad-win/issues/new/choose)（不具合や質問を書き込む掲示板。GitHub の無料アカウントが要ります）を開き、起きたことと一緒に貼り付けます。

> [!CAUTION]
> Issues に書いたことは、だれでも読めます。レポートには、Windows のバージョン、トラックパッドの機器番号、アプリの状態、最後の80行のログが入ります。Windows の利用者名は自動で伏せますが、**貼る前に、中身を一度見てください。**

![「診断とログ」の画面。触れている指の位置、認識したジェスチャの履歴、接続の状態が並ぶ](docs/images/diagnostics.png)

## 知っておいてほしいこと

- **PTP ドライバーがないと動きません。** Windows 標準のドライバーのままでは、指の位置のデータがアプリまで届かないためです（Bluetooth 接続で確かめました）。
- **3本指ドラッグと3本指スワイプは、どちらか一方だけ**使えます。
- 管理者として動いているアプリのウィンドウには、操作を送れません（Windows の決まりです）。必要なら、このアプリも右クリック →「管理者として実行」で起動します。
- 画面の表示は日本語だけです。
- 「すべての項目」にある「クリックの感触」は、まだ効果がありません。クリックの強さは、PTP ドライバーに付いているコントロール パネルで変えられるようです（公式の説明による。作者は試していません）。
- 「タッチのピンチを合成」は、タッチに対応していないアプリでは効きません。
- 設定は `%APPDATA%\MagicTrackpadWin`、ログは `%LOCALAPPDATA%\MagicTrackpadWin\logs`（7日分）に保存します。エクスプローラーのアドレス欄に貼り付けると開けます。

## 新しい版にするとき

1. アイコンを右クリック →「終了」を選びます。
2. 新しい ZIP を展開し、いまの `MagicTrackpadWin.exe` と同じ場所に置き換えます。
3. 起動します。設定はそのまま引き継がれます。

## やめるとき

1. アイコンを右クリックし、「PC の起動時に自動で始める」をオフにしてから「終了」を選びます。
2. アプリのフォルダを消します。設定とログも消すなら、上の2つの場所のフォルダも消します。
3. 手順4で「なし」にした Windows の設定を、元に戻します。
4. PTP ドライバーも外すなら、デバイス マネージャーで手順3の5の機器を右クリック →「デバイスのアンインストール」を選び、ドライバーの削除にもチェックを入れて、PC を再起動します。作者は外したことがないため、くわしくはドライバーの公式ページで確かめてください。

## 開発する人へ

C# / .NET 10 / WinForms で書いています。[.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) を入れた Windows で、次を実行します。

```powershell
powershell -ExecutionPolicy Bypass -File scripts\build.ps1
```

復元・ビルド・全テスト（460件）のあと、`dist\MagicTrackpadWin.exe` ができます。`scripts\package.ps1` で、配布用の ZIP になります。

| 場所 | 中身 |
|---|---|
| `src/MagicTrackpadWin.Core` | Windows に依存しない部分。ジェスチャの認識、ズームの計算、設定、接続の状態 |
| `src/MagicTrackpadWin.Platform` | Windows の機能を呼ぶ部分。トラックパッドからの受信（Raw Input）、入力の送出、診断 |
| `src/MagicTrackpadWin.App` | 画面とトレイ、組み立て |
| `tests` | テスト |

設計は [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md)、設定は [docs/CONFIGURATION.md](docs/CONFIGURATION.md) にまとめています。

<details>
<summary>起動オプション</summary>

| オプション | 内容 |
|---|---|
| `--minimized` | 起動の知らせを出さない（自動起動のときに使う） |
| `--open settings`、`--open settings:名前`、`--open diagnostics` | 画面を開いた状態で始める。名前は、左の項目か「すべての項目」の分類 |
| `--exit-after N` | N 秒後に終了する（自動の確認用） |
| `--diagnose [--out ファイル]` | 画面を出さずに、診断レポートだけを作る |

</details>

開発は手元の別のリポジトリで進めていて、ここには公開できる部分を写しています。そのため、Pull Request をそのままの形では取り込めないことがあります。

## このアプリについて

作者が自分の PC で使うために、AI（Claude Code）と一緒に作ったアプリです。個人が無償で公開しているもので、動作の保証はありません。不具合や要望は [Issues](https://github.com/AdeaM51/magic-trackpad-win/issues) で受け付けますが、お返事や対応ができないこともあります。

## ライセンスと商標

- このアプリは [MIT ライセンス](LICENSE)です。だれでも無料で使え、直して配ることもできます。
- 一緒に配っている .NET の部品や、参考にしたものは、[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) にまとめています。
- Apple と Magic Trackpad は、米国その他の国や地域で登録された Apple Inc. の商標です。Windows は、Microsoft グループの企業の商標です。
- このアプリは個人が作ったもので、**Apple、Microsoft、PTP ドライバーの作者とは関係がありません。** 承認や後援も受けていません。

## English

MagicTrackpadWin is a free Windows 11 tray app that adds gestures to the Apple Magic Trackpad (USB-C): **three-finger drag**, three-finger pinch zoom, two-finger flick for back/forward, one-finger edge scrolling (off by default), and remappable three- and four-finger taps. Everything Windows already does well (pointer, clicks, scrolling) is left to Windows.

- **Requirements**: Windows 11 (x64), a USB-C Magic Trackpad, and the separate open-source driver [MagicTrackpad2ForWindows v2.3](https://github.com/vitoplantamura/MagicTrackpad2ForWindows/releases/tag/v2.3). The app does not work without that driver.
- **Setup**: install the driver and reboot → in Settings > Bluetooth & devices > Touchpad, set *three-finger swipes*, *three-finger tap* and *four-finger tap* to "Nothing" → unzip the [latest release](https://github.com/AdeaM51/magic-trackpad-win/releases/latest) and run `MagicTrackpadWin.exe`.
- **Good to know**: the user interface is in Japanese only. The app is unsigned, so SmartScreen may warn you. It has been tested on the author's PC only. It sends nothing over the network.
- MIT License. Not affiliated with, or endorsed by, Apple, Microsoft, or the driver's author. Apple and Magic Trackpad are trademarks of Apple Inc., registered in the U.S. and other countries and regions.
