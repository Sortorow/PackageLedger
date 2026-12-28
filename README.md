# PackageLedger（パッケージ台帳）

wingetで照合できるパッケージとVSCode拡張の一覧を日時付きで記録し、前回から何が変わったかを表示するWindows用ツールです。

読み取り専用です。インストール、アンインストール、アップグレードの機能はなく、管理者権限も要求しません。

## できること

- **記録**: 「今の状態を記録」を押すと、その時点の一覧を保存します。
- **差分の表示**: 前回からの変更を「追加」「削除」「バージョン変更」に分けて表示します。
- **任意の2つの比較**: 過去の記録から2つを選んで比較できます。選ぶ順番に関係なく、古い方から新しい方への変更として表示します。
- **検索**: パッケージ名の一部で絞り込めます。大文字と小文字、全角と半角、ひらがなとカタカナは区別しません。

## 必要なもの

- Windows 11（x64）。Windows 10では動作を確認していません
- [winget](https://learn.microsoft.com/windows/package-manager/winget/)
- Visual Studio Code（`code` コマンドを使います）

wingetとVSCodeのどちらかの取得に失敗した場合は、不完全な記録を残さないよう、保存せずにエラーを表示します。

wingetを一度も使ったことがない環境では、ソース規約への同意が必要なため、記録に失敗することがあります。このツールは同意を代行しません。先にターミナルで `winget list` を実行し、内容を確認して同意してください。

## 使い方

配布用のexeはまだ用意していないため、ソースからビルドします。[.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) が必要です。

```powershell
dotnet publish src/PackageLedger.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

`src/PackageLedger.App/bin/Release/net10.0-windows/win-x64/publish/PackageLedger.exe` ができます。このファイルだけで動作し、.NETのインストールは不要です。

## 対象と限界

**この台帳はwingetで照合できたものとVSCode拡張だけが対象です。同じID・バージョンのまま配布元だけが変わる改竄は検出できません。** セキュリティ製品の代わりにはなりません。

- **照合できなかったもの**: wingetのどのソースとも照合できなかったアプリは、名前だけを記録し、追加と削除を表示します。名前にバージョンが含まれるアプリは、更新すると「削除」と「追加」の両方に出ます。
- **ソースの変更**: 同じIDのパッケージでもwingetのソースが変わった場合は、「削除」と「追加」として表示します。
- **wingetの表示言語**: 警告の解析は日本語と英語に対応しています（winget 1.30で確認）。解析できない警告は原文のまま保存し、その記録との比較では「照合できなかったもの」を「比較できません」と表示します。
- **VSCodeのプロファイル**: 既定のプロファイルの拡張だけを記録します。
- **通信**: このツール自身は通信しません。ただし、記録時に呼び出すwingetが、ソースの情報を更新するために通信することがあります。

## 記録の保存先

記録は `%LOCALAPPDATA%\PackageLedger\snapshots\` に、1回につき1つのJSONファイルとして保存されます。不要な記録は、ファイルを削除すれば一覧から消えます。

**記録には、お使いのPCに入っているアプリの一覧が含まれます。** 不具合の報告などで公開の場に添付しないでください。

| 項目 | 内容 |
| --- | --- |
| `formatVersion` | 形式の版。現在は `1` |
| `recordedAt` | 記録した日時 |
| `wingetVersion` | 記録に使ったwingetのバージョン |
| `wingetPackages` | wingetパッケージのソース名、ID、バージョン。ソース名が不明なら `source` は `null` |
| `vscodeExtensions` | VSCode拡張のIDとバージョン |
| `unparsedVscodeLines` | VSCodeの出力のうち、解析できなかった行 |
| `unmatched` | 照合できなかったものの名前（`names`）と、解析できなかった警告の原文（`rawWarnings`）。すべて解析できたときだけ `isParsed` が `true` |
| `referenceWarnings` | 照合できたパッケージに関する警告。差分の対象外 |

## 開発

```powershell
dotnet build
dotnet run --project tests/PackageLedger.SelfTest
```

自己テストは架空のデータを使うため、wingetやVSCodeを呼び出しません。失敗があると終了コードが1になります。
プルリクエストごとに、GitHub Actionsでビルド、自己テスト、単一ファイル発行を確認します。

| フォルダ | 内容 |
| --- | --- |
| `src/PackageLedger.Core` | 取得、解析、差分計算、保存 |
| `src/PackageLedger.App` | WPFの画面 |
| `tests/PackageLedger.SelfTest` | 自己テストとフィクスチャ |

- 外部のNuGetパッケージは使っていません。
- C#のコードはclang-formatで整形しています。clang-formatは生文字列リテラル（`"""`）を壊すため、使わないでください。

## ライセンス

[MIT License](LICENSE)
