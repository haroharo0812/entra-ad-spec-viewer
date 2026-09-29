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
| ⑥ 更新確認（MS Learn） | 出典の URL を Microsoft Learn から取得し、**成果物に書いた更新日と現在の記事の日付を突き合わせる**。前回取得時からの本文の差分も出す。結果は CSV 出力可 |

そのほか
- ［ファイル］→ フォルダーを開く／再読み込み（F5）／CSV 出力（パラメータ・出典・期日）
- ［表示］→ 文字サイズ変更（Ctrl +／Ctrl -／Ctrl 0）、各 HTML やフォルダーを開く
- 最後に開いたフォルダーと文字サイズは `%LOCALAPPDATA%\SpecViewer\settings.json` に保存されます

## 3. 更新確認（MS Learn から最新仕様を取り込む）

⑥ タブの［最新情報を取得］を押したときだけ通信します。起動時や他のタブでは一切通信しません。

**取ってくるもの**（出典 1 件につき 1 リクエスト）

| 項目 | 取得元 |
| --- | --- |
| 記事の日付 | ページの `<meta name="ms.date">` |
| ページ再発行日 | ページの `<meta name="updated_at">` |
| ページ名・説明・サービス名 | `<title>`、`<meta name="description">`、`ms.service` |
| 本文テキスト | `<main>` の中身（h1 以降）をタグ除去したもの。差分比較に使う |

**判定のしかた**

- **更新あり**：Learn の `ms.date`（記事の日付）が成果物の記載より新しい。→ 内容を見直す対象
- **本文変更**：記事の日付は同じだが、前回取得時から本文が変わっている（差分行を表示）
- **最新**：記事の日付が一致。`updated_at` だけ動いている場合は備考に「ページ再発行あり」と出す
  （`updated_at` はテンプレート更新などページの作り直しでも動くため、これを基準にすると内容が変わっていないページまで更新扱いになる）
- **取得失敗 / 日付不明**：HTTP エラー、または比較できる日付が無い

**保存先**：`%LOCALAPPDATA%\SpecViewer\snapshots\<フォルダー名>_<編番号>\<出典ID>.json`（1 出典あたり直近 5 世代。
本文が前回と同じなら世代を増やさず日時だけ更新）。データセットごとに分かれるので、別の調査結果と混ざりません。

**書き戻し**：［日付を HTML に反映］は、出典一覧表の**「文書更新日」セルだけ**を書き換えます（実行前に確認ダイアログ、
書き換え前に `.bak_yyyyMMddHHmmss` を作成）。書き方は成果物ごとに違う（`2024-12-19<br>（更新 2026-08-31）` /
`2026-06-23<br>(2026-08-14)` / `2026-08-11／2026-09-09` / 日付 1 つ）ので、**元のセルの区切りと改行を引き継ぎます**。**本文・パラメータの値は書き換えません**——どの記述をどう直すかは人の判断が要るため、
代わりに「その出典を根拠にしているパラメータの一覧」を示します。

**通信の作法**：既定で 1 件ごとに 400 ms 空けます（画面で変更可）。中止ボタンでいつでも止められ、そこまでの結果は保存されます。

### 画面を開かずに確認する（CLI）

全フォルダーをまとめて確認したいときは `tools\SpecViewer.Cli` を使います。画面と同じ Core のコードを呼ぶので、
スナップショットも判定も画面と共通です。

```cmd
dotnet build tools\SpecViewer.Cli\SpecViewer.Cli.csproj

rem すべての調査結果フォルダーを確認して CSV に出す
tools\SpecViewer.Cli\bin\Debug\net10.0\SpecViewer.Cli.exe check --delay 300 --csv build\update-check-all.csv

rem 1 フォルダーだけ
SpecViewer.Cli.exe check --folder intune

rem 反映（まず --dry-run で確認してから実行する）
SpecViewer.Cli.exe apply-date --folder entra-ad-spec-sheets --source S-10 --dry-run
SpecViewer.Cli.exe apply-date --folder entra-ad-spec-sheets --source S-10

rem 直前の check で「更新あり」になった出典をまとめて反映（1 ファイルにつきバックアップは 1 つ）
SpecViewer.Cli.exe apply-date --folder all --source all --dry-run
SpecViewer.Cli.exe apply-date --folder all --source all
```

## 4. 読み込めるデータ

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
- URL 列の位置は成果物ごとに違う（最後の列とは限らない）ので見出しで探す。**URL 列が無い表は出典表として扱わない**——末尾の「未確認事項の一覧」のように ID 列だけを持つ表を出典に数えてしまうため

`Desktop\Calude` 配下の 12 フォルダー・14 セットで実際に読み込んだ結果は次のとおりです（`build\dataset-probe.txt` はテスト実行時に自動生成）。

| フォルダー | 章 | 表 | パラメータ | 出典 |
| --- | ---: | ---: | ---: | ---: |
| configmgr-spec-sheets | 25 | 34 | 626 | 57 |
| dynamics365-spec-sheets（本編／PP 観点編） | 24 / 18 | 56 / 37 | 447 / 301 | 41 / 28 |
| entra-ad-spec-sheets | 20 | 22 | 355 | 47 |
| fabric-spec-sheets | 25 | 73 | 570 | 60 |
| intune-spec-sheets | 25 | 48 | 554 | 43 |
| m365-copilot-spec-sheets | 22 | 22 | 438 | 54 |
| mde-spec-sheets | 26 | 46 | 607 | 61 |
| oracle-database-spec-sheets | 26 | 53 | 459 | 66 |
| postgresql-spec-sheets | 27 | 56 | 587 | 65 |
| powerplatform-spec-sheets | 16 | 35 | 337 | 39 |
| windows-kitting-spec-sheets | 25 | 39 | 476 | 51 |
| windows11-enterprise-spec-sheets（本編／レジストリ編） | 26 / 27 | 31 / 46 | 443 / 396 | 26 / 21 |

## 5. 構成

```
entra-ad-spec-viewer/
├─ SpecViewer.slnx
├─ 起動.cmd
├─ src/
│  ├─ SpecViewer.Core/      HTML パーサー・モデル・検索・期日抽出・CSV 出力（画面に依存しない）
│  │   ├─ Html/             最小 HTML スキャナー（外部ライブラリ不使用）
│  │   ├─ Parsing/          技術仕様書／パラメータ／出典／フォルダー探索
│  │   ├─ Analysis/         横断検索インデックス・期日スキャナー
│  │   ├─ Learn/            MS Learn 取得・スナップショット保存・突き合わせ・行差分・日付の書き戻し
│  │   └─ Export/           CSV 書き出し
│  └─ SpecViewer.App/       WinForms（.NET 10）
│      └─ Controls/         章本文のレンダラー（段落・表・注記ボックス）
├─ tests/SpecViewer.Tests/  xUnit（169 件）
├─ tools/                   画面キャプチャ・ショートカット作成の PowerShell
├─ build/make-icon.ps1      アプリアイコン（app.ico）の生成
└─ build/screenshots/       動作確認時のスクリーンショット（15 枚）
```

## 6. ビルドとテスト

```cmd
dotnet build SpecViewer.slnx
dotnet test tests\SpecViewer.Tests\SpecViewer.Tests.csproj
```

テストは HTML パーサー（インライン書式・入れ子タグ・表・バッジ）、区分の集計、期日抽出、横断検索、CSV エスケープに加えて、次の実データ検証を含みます。

- `entra-ad-spec-sheets` を読み込んで **章 20・表 22・パラメータ 355 行・17 区分・出典 47 件・未確認 5 件・変更不可 13 件**、
  さらに**パラメータの出典 ID がすべて出典一覧に存在すること**を確認
- ほかの 10 フォルダーについて既知の件数（configmgr 626/57、fabric 570/60、mde 607/61 など）と一致すること
- 5 フォルダーで**出典の URL が 1 件も欠けていないこと**（URL 列が最後の列でない成果物の回帰防止）
- 区分ごとに表が分かれた成果物（Fabric）でも、区分と行数の合計が一致すること
- 更新確認まわり：Learn ページのメタ情報・本文抽出、記載日付の解釈、状態判定（更新あり／本文変更／再発行のみ）、
  スナップショットの世代管理、行差分、出典一覧表の日付セルだけを書き換えること（バックアップ作成・冪等）

実データが無い環境では、その分のテストは自動的に読み飛ばします。

## 7. 制限事項

- 読み取り専用です。HTML を編集する機能はありません。
- 表がひとつも無い、見出し行が無いなど、3 点セットの体裁から大きく外れた HTML は正しく読めません。
- 期日の抽出は本文中の `YYYY-MM-DD` と `YYYY 年 M 月 D 日` を対象にしています。「12 か月ローリング」のような相対表現は拾いません。
- 出典が `No.／ページ名／URL` 形式（Fabric・Dynamics 365）の場合、出典 ID は表の No. をそのまま使います。
- ⑥ タブ以外はオフラインで動きます。⑥ で［取得］を押したときだけ Microsoft Learn へ HTTPS 接続します（プロキシ認証が要る環境では失敗します）。
- 更新確認が見るのは**出典ページのメタ情報と本文**です。成果物の本文・パラメータ値を自動で書き換えることはしません
  （値の妥当性は人が判断する必要があるため）。書き戻しは出典一覧表の「文書更新日」セルのみです。
- 本文差分は「前回このアプリで取得した内容」との比較です。初回取得時は比較対象が無いので差分は出ません。
