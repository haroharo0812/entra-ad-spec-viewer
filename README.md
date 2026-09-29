# 調査結果ビューアー（SpecViewer）

`Desktop\Calude` 配下に作りためた調査結果（**技術仕様書＋パラメータシート＋出典一覧表**の 3 点セット HTML）を、
そのまま読み込んで確認するための Windows フォームアプリケーションです。

既定では **Microsoft Entra ID / Active Directory の調査結果**（`entra-ad-spec-sheets`）を開きます。
同じ構成のフォルダーは自動で見つけて切り替えられます（Power Platform、Intune、Fabric、ConfigMgr、Oracle、PostgreSQL ほか）。

> HTML を直接読むため、**元の成果物を書き換えたら［再読み込み］（F5）で最新になります**。データベースは使いません。

---

## 1. 動かし方

```cmd
起動.cmd
```

初回は自動でビルド（`publish\SpecViewer.App.exe` を作成）してから起動します。2 回目以降はそのまま起動します。

デスクトップの **「調査結果ビューアー」ショートカット**からも起動できます（作成済み。作り直す場合は下記）。

```cmd
powershell -ExecutionPolicy Bypass -File tools\create-shortcut.ps1
```

アプリのアイコン（書類＋虫眼鏡）は `build\make-icon.ps1` で生成し、`src\SpecViewer.App\app.ico` として EXE に埋め込んでいます。
図柄を変える場合はスクリプトを直して再実行し、`起動.cmd /rebuild` でビルドし直します。

開発時は `dotnet run --project src\SpecViewer.App` でも起動できます。

## 2. 画面構成

| タブ | 内容 |
| --- | --- |
| ① 概要 | 章・表・パラメータ・未確認・変更不可・出典の件数カード／文書情報／**期日のある記述の一覧**（本日基準の残日数つき、30 日以内は赤、120 日以内は黄） |
| ② 技術仕様書 | 左に目次（章＋節、絞り込み可）、右に本文。段落・箇条書き・**表**・注記／注意ボックス・バッジを再現して表示。章単位のテキストコピー |
| ③ パラメータ | 全パラメータの一覧。区分・キーワード・未確認のみ・変更不可のみで絞り込み。行を選ぶと下に詳細（出典の原題・URL も表示）。CSV 出力 |
| ④ 出典 | 出典一覧。取得方法（本文取得／検索スニペット）とキーワードで絞り込み。ダブルクリックで既定のブラウザーを開く。**その出典を根拠にしているパラメータの逆引き**つき。CSV 出力 |
| ⑤ 横断検索 | 3 文書を串刺し検索（空白区切りは AND）。結果をダブルクリックすると該当の章／パラメータ／出典へジャンプ |

そのほか
- ［ファイル］→ フォルダーを開く／再読み込み（F5）／CSV 出力（パラメータ・出典・期日）
- ［表示］→ 文字サイズ変更（Ctrl +／Ctrl -／Ctrl 0）、各 HTML やフォルダーを開く
- 最後に開いたフォルダーと文字サイズは `%LOCALAPPDATA%\SpecViewer\settings.json` に保存されます

## 3. 読み込めるデータ

フォルダー直下の HTML を名前で判別します。

| 種類 | 対象ファイル名 |
| --- | --- |
| 技術仕様書 | `01_*technical_spec*.html` / `*_spec.html` |
| パラメータシート | `02_*parameter_sheet*.html` |
| 出典一覧表 | `03_*source_list*.html` / `*sources*.html` |

`04_`〜`06_` のように 2 組ある成果物（Windows 11＋レジストリ編、Dynamics 365＋Power Platform 観点編）は「第 2 編」として切り替えられます。

版ごとに HTML の作りが違っても読めるようにしてあります。

- 章見出しは `div.doc > h2` でも `main > section > h2.ch` でも拾う
- パラメータは「1 枚の大きな表＋区分行」でも「区分ごとに表を分割」でも読む（列構成は見出し行から取得）
- 出典は `S-01` / `S01` / `R-12` 形式のほか、`No.／ページ名／URL` 形式の表も読む

`Desktop\Calude` 配下の 12 フォルダー・14 セットで実際に読み込んだ結果は次のとおりです（`build\dataset-probe.txt` はテスト実行時に自動生成）。

| フォルダー | 章 | 表 | パラメータ | 出典 |
| --- | ---: | ---: | ---: | ---: |
| configmgr-spec-sheets | 25 | 34 | 626 | 63 |
| dynamics365-spec-sheets（本編／PP 観点編） | 24 / 18 | 54 / 36 | 438 / 290 | 41 / 28 |
| entra-ad-spec-sheets | 20 | 22 | 355 | 47 |
| fabric-spec-sheets | 25 | 73 | 570 | 60 |
| intune-spec-sheets | 25 | 48 | 554 | 43 |
| m365-copilot-spec-sheets | 22 | 22 | 438 | 54 |
| mde-spec-sheets | 26 | 46 | 607 | 63 |
| oracle-database-spec-sheets | 26 | 53 | 459 | 69 |
| postgresql-spec-sheets | 27 | 56 | 587 | 65 |
| powerplatform-spec-sheets | 16 | 35 | 337 | 39 |
| windows-kitting-spec-sheets | 25 | 39 | 476 | 51 |
| windows11-enterprise-spec-sheets（本編／レジストリ編） | 26 / 27 | 31 / 46 | 442 / 396 | 26 / 21 |

## 4. 構成

```
entra-ad-spec-viewer/
├─ SpecViewer.slnx
├─ 起動.cmd
├─ src/
│  ├─ SpecViewer.Core/      HTML パーサー・モデル・検索・期日抽出・CSV 出力（画面に依存しない）
│  │   ├─ Html/             最小 HTML スキャナー（外部ライブラリ不使用）
│  │   ├─ Parsing/          技術仕様書／パラメータ／出典／フォルダー探索
│  │   ├─ Analysis/         横断検索インデックス・期日スキャナー
│  │   └─ Export/           CSV 書き出し
│  └─ SpecViewer.App/       WinForms（.NET 10）
│      └─ Controls/         章本文のレンダラー（段落・表・注記ボックス）
├─ tests/SpecViewer.Tests/  xUnit（110 件）
├─ tools/                   画面キャプチャ・ショートカット作成の PowerShell
├─ build/make-icon.ps1      アプリアイコン（app.ico）の生成
└─ build/screenshots/       動作確認時のスクリーンショット（14 枚）
```

## 5. ビルドとテスト

```cmd
dotnet build SpecViewer.slnx
dotnet test tests\SpecViewer.Tests\SpecViewer.Tests.csproj
```

テストは HTML パーサー（インライン書式・入れ子タグ・表・バッジ）、区分の集計、期日抽出、横断検索、CSV エスケープに加えて、次の実データ検証を含みます。

- `entra-ad-spec-sheets` を読み込んで **章 20・表 22・パラメータ 355 行・17 区分・出典 47 件・未確認 5 件・変更不可 13 件**、
  さらに**パラメータの出典 ID がすべて出典一覧に存在すること**を確認
- ほかの 9 フォルダーについて既知の件数（configmgr 626/63、fabric 570/60、mde 607/63 など）と一致すること
- 区分ごとに表が分かれた成果物（Fabric）でも、区分と行数の合計が一致すること

実データが無い環境では、その分のテストは自動的に読み飛ばします。

## 6. 制限事項

- 読み取り専用です。HTML を編集する機能はありません。
- 表がひとつも無い、見出し行が無いなど、3 点セットの体裁から大きく外れた HTML は正しく読めません。
- 期日の抽出は本文中の `YYYY-MM-DD` と `YYYY 年 M 月 D 日` を対象にしています。「12 か月ローリング」のような相対表現は拾いません。
- 出典が `No.／ページ名／URL` 形式（Fabric・Dynamics 365）の場合、出典 ID は表の No. をそのまま使います。
- オフライン動作です。URL の疎通確認はしません（［ブラウザーで開く］で既定のブラウザーに渡すだけです）。
