# 使わせてもらっているもの（Third-party notices）

MagicTrackpadWin 自身のコードは [MIT ライセンス](LICENSE)です。ほかの人の作品との関係は、次のとおりです。

## 配布している exe に入っているもの

### Microsoft .NET 10

`MagicTrackpadWin.exe` は、.NET を別に入れなくても動くように、.NET の実行部品を中に含んでいます（v1.1.0 では 10.0.15）。

- 部品の大半は MIT ライセンスです（Copyright (c) .NET Foundation and Contributors）。
- 1つの exe にまとめるための実行部品（coreclr を含む本体）は、Microsoft の「.NET Library License」です。
- 条文と、.NET が使っているほかの作品の一覧は、配布の ZIP の `licenses` フォルダに入っています。
- くわしい説明: <https://github.com/dotnet/core/blob/main/license-information-windows.md>

## 別に入れてもらうもの（このリポジトリにも、配布の ZIP にも入っていません）

### MagicTrackpad2ForWindows（PTP ドライバー）

- 作者: vitoplantamura さんほか。GPL-2.0。<https://github.com/vitoplantamura/MagicTrackpad2ForWindows>
- このアプリは、ドライバーが Windows に渡した指の位置を、Windows の標準の仕組み（Raw Input）で受け取るだけです。ドライバーのコードは使っていません。

## 参考にしたもの

### Linux カーネルの `drivers/hid/hid-magicmouse.c`

- Copyright (c) 2010 Michael Poole、Copyright (c) 2010 Chase Douglas。GPL-2.0-or-later。
- `src/MagicTrackpadWin.Core/Input/AppleTrackpadReportParser.cs`（PTP ドライバーを使わない、予備の受け取り方）を作るときに、トラックパッドが送るデータの形式と座標の範囲を、このファイルで知りました。コードは写さず、このアプリのために書いています。

## 開発のときだけ使うもの（配布の exe には入りません）

テストに、xUnit（Apache-2.0）、Microsoft.NET.Test.Sdk（MIT）、coverlet（MIT）を、NuGet から取得して使っています。
