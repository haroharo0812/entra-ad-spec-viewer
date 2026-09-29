using SpecViewer.Core.Analysis;
using SpecViewer.Core.Model;
using SpecViewer.Core.Parsing;

namespace SpecViewer.Tests;

/// <summary>実データ（Desktop\Calude 配下の調査結果フォルダ）の場所を解決する。</summary>
internal static class TestPaths
{
    public static string? CaludeRoot
    {
        get
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null)
            {
                var candidate = Path.Combine(dir.FullName, "entra-ad-spec-sheets");
                if (Directory.Exists(candidate)) return dir.FullName;
                dir = dir.Parent;
            }
            return null;
        }
    }

    public static string? EntraFolder
    {
        get
        {
            var root = CaludeRoot;
            return root is null ? null : Path.Combine(root, "entra-ad-spec-sheets");
        }
    }

    public static SpecSet? LoadEntraSet()
    {
        var folder = EntraFolder;
        if (folder is null) return null;
        var inspected = DatasetLoader.Inspect(folder);
        if (inspected is null || inspected.Sets.Count == 0) return null;
        return DatasetLoader.Load(inspected.Sets[0]);
    }
}

public class SearchIndexTests
{
    private static SpecSet BuildSet()
    {
        var set = new SpecSet { Name = "テスト" };
        var doc = new SpecDocument();
        var ch = new DocChapter { Anchor = "c1", Title = "第1章　条件付きアクセス" };
        ch.Blocks.Add(new DocBlock(BlockKind.Paragraph, SpecViewer.Core.Html.HtmlText.ToRuns("ポリシーの上限は 240 である。")));
        doc.Chapters.Add(ch);
        set.Spec = doc;

        var sheet = new ParameterSheet();
        sheet.Columns.AddRange(new[] { "ID", "パラメータ", "既定値" });
        var row = new ParameterRow { GroupCode = "ECA", GroupLabel = "条件付きアクセス" };
        row.Cells.AddRange(new[] { "ECA-001", "条件付きアクセスポリシー数", "240" });
        sheet.Rows.Add(row);
        set.Parameters = sheet;

        var list = new SourceList();
        list.Entries.Add(new SourceEntry { Id = "S-01", Title = "Service limits", Note = "ポリシー 240" });
        set.Sources = list;
        return set;
    }

    [Fact]
    public void 三文書を横断して索引を作る()
    {
        var index = SearchIndex.Build(BuildSet());
        Assert.Equal(3, index.EntryCount);
    }

    [Fact]
    public void 語を含む項目を種別つきで返す()
    {
        var hits = SearchIndex.Build(BuildSet()).Search("240");
        Assert.Equal(3, hits.Count);
        Assert.Contains(hits, h => h.Kind == HitKind.Chapter);
        Assert.Contains(hits, h => h.Kind == HitKind.Parameter && h.Key == "ECA-001");
        Assert.Contains(hits, h => h.Kind == HitKind.Source && h.Key == "S-01");
    }

    [Fact]
    public void 空白区切りはAND条件になる()
    {
        var index = SearchIndex.Build(BuildSet());
        Assert.Single(index.Search("条件付きアクセス 240"), h => h.Kind == HitKind.Parameter);
        Assert.Empty(index.Search("240 存在しない語"));
    }

    [Fact]
    public void 大文字小文字を区別しない()
    {
        Assert.NotEmpty(SearchIndex.Build(BuildSet()).Search("service LIMITS"));
    }

    [Fact]
    public void 空の検索語では何も返さない()
    {
        Assert.Empty(SearchIndex.Build(BuildSet()).Search("   "));
    }

    [Fact]
    public void 全角空白でも区切る()
    {
        Assert.Equal(2, SearchIndex.SplitTerms("条件付き　240").Length);
    }

    [Fact]
    public void 抜粋は該当語の周辺を返す()
    {
        var snippet = SearchIndex.MakeSnippet(new string('あ', 200) + "要注意" + new string('い', 200), "要注意");
        Assert.Contains("要注意", snippet);
        Assert.StartsWith("…", snippet);
        Assert.EndsWith("…", snippet);
    }
}

public class DeadlineScannerTests
{
    private static SpecSet BuildSet()
    {
        var set = new SpecSet();
        var doc = new SpecDocument();
        var ch = new DocChapter { Anchor = "c19", Title = "第19章　時間軸" };
        ch.Blocks.Add(new DocBlock(BlockKind.Paragraph,
            SpecViewer.Core.Html.HtmlText.ToRuns("2026-09-30 までに 2.5.79.0 以上へ上げないと同期が停止する。")));
        ch.Blocks.Add(new DocBlock(BlockKind.Paragraph,
            SpecViewer.Core.Html.HtmlText.ToRuns("2025 年 10 月 1 日にフェーズ 2 が始まった。")));
        doc.Chapters.Add(ch);
        set.Spec = doc;

        var sheet = new ParameterSheet();
        sheet.Columns.AddRange(new[] { "ID", "パラメータ", "既定値", "範囲" });
        var row = new ParameterRow();
        row.Cells.AddRange(new[] { "EHY-034", "必須バージョン", "—", "2026-09-30 までに適用" });
        sheet.Rows.Add(row);
        set.Parameters = sheet;
        return set;
    }

    [Fact]
    public void ISO形式の日付を拾う()
    {
        var items = DeadlineScanner.Scan(BuildSet());
        Assert.Contains(items, i => i.Date == new DateOnly(2026, 9, 30));
    }

    [Fact]
    public void 和文形式の日付も拾う()
    {
        var items = DeadlineScanner.Scan(BuildSet());
        Assert.Contains(items, i => i.Date == new DateOnly(2025, 10, 1));
    }

    [Fact]
    public void 日付順に並べる()
    {
        var items = DeadlineScanner.Scan(BuildSet());
        for (int i = 1; i < items.Count; i++)
        {
            Assert.True(items[i - 1].Date <= items[i].Date);
        }
    }

    [Fact]
    public void 章とパラメータの両方を出典にする()
    {
        var items = DeadlineScanner.Scan(BuildSet());
        Assert.Contains(items, i => i.Kind == HitKind.Chapter);
        Assert.Contains(items, i => i.Kind == HitKind.Parameter && i.Key == "EHY-034");
    }

    [Fact]
    public void 同じ日付と同じ文はまとめる()
    {
        var set = BuildSet();
        var ch = set.Spec!.Chapters[0];
        ch.Blocks.Add(new DocBlock(BlockKind.Paragraph,
            SpecViewer.Core.Html.HtmlText.ToRuns("2026-09-30 までに 2.5.79.0 以上へ上げないと同期が停止する。")));
        var items = DeadlineScanner.Scan(set);
        Assert.Single(items, i => i.Kind == HitKind.Chapter && i.Date == new DateOnly(2026, 9, 30));
    }

    [Fact]
    public void 残日数を計算する()
    {
        var item = new DeadlineItem { Date = new DateOnly(2026, 9, 30) };
        Assert.Equal(1, item.DaysFrom(new DateOnly(2026, 9, 29)));
        Assert.Equal(-1, item.DaysFrom(new DateOnly(2026, 10, 1)));
    }

    [Fact]
    public void 状態表示を切り替える()
    {
        var item = new DeadlineItem { Date = new DateOnly(2026, 9, 30) };
        Assert.Equal("本日", item.StatusLabel(new DateOnly(2026, 9, 30)));
        Assert.Equal("あと 2 日", item.StatusLabel(new DateOnly(2026, 9, 28)));
        Assert.Equal("経過（3 日前）", item.StatusLabel(new DateOnly(2026, 10, 3)));
    }

    [Fact]
    public void 表は行全体を文脈として拾う()
    {
        var set = new SpecSet { Spec = new SpecDocument() };
        var ch = new DocChapter { Title = "第19章　時間軸", Anchor = "c19" };
        var table = new DocTable();
        table.Headers.AddRange(new[] { "期日", "事象", "影響と対応" });
        var row = new DocTableRow();
        row.Cells.Add(new DocCell("2026-09-30"));
        row.Cells.Add(new DocCell("Connect Sync の必須アップグレード期限"));
        row.Cells.Add(new DocCell("2.5.79.0 未満は同期が停止する"));
        table.Rows.Add(row);
        ch.Blocks.Add(new DocBlock(BlockKind.Table, table: table));
        set.Spec.Chapters.Add(ch);

        var items = DeadlineScanner.Scan(set);
        var item = Assert.Single(items);
        Assert.Equal(new DateOnly(2026, 9, 30), item.Date);
        Assert.Contains("必須アップグレード期限", item.Text);
        Assert.Contains("2.5.79.0", item.Text);
    }

    [Fact]
    public void 日付だけの断片は拾わない()
    {
        var set = new SpecSet { Spec = new SpecDocument() };
        var ch = new DocChapter { Title = "章", Anchor = "c1" };
        ch.Blocks.Add(new DocBlock(BlockKind.Paragraph, SpecViewer.Core.Html.HtmlText.ToRuns("2026-09-30")));
        set.Spec.Chapters.Add(ch);
        Assert.Empty(DeadlineScanner.Scan(set));
    }

    [Fact]
    public void ありえない日付は無視する()
    {
        var set = new SpecSet { Spec = new SpecDocument() };
        var ch = new DocChapter { Title = "x" };
        ch.Blocks.Add(new DocBlock(BlockKind.Paragraph, SpecViewer.Core.Html.HtmlText.ToRuns("2026-02-30 は存在しない")));
        set.Spec.Chapters.Add(ch);
        Assert.Empty(DeadlineScanner.Scan(set));
    }
}

public class DatasetLoaderTests
{
    [Fact]
    public void HTMLが無いフォルダはnullを返す()
    {
        var tmp = Directory.CreateTempSubdirectory("specviewer");
        try
        {
            Assert.Null(DatasetLoader.Inspect(tmp.FullName));
        }
        finally
        {
            tmp.Delete(true);
        }
    }

    [Fact]
    public void 三点セットを組にする()
    {
        var tmp = Directory.CreateTempSubdirectory("specviewer");
        try
        {
            File.WriteAllText(Path.Combine(tmp.FullName, "01_technical_spec.html"), "<html></html>");
            File.WriteAllText(Path.Combine(tmp.FullName, "02_parameter_sheet.html"), "<html></html>");
            File.WriteAllText(Path.Combine(tmp.FullName, "03_source_list.html"), "<html></html>");
            var folder = DatasetLoader.Inspect(tmp.FullName);
            Assert.NotNull(folder);
            Assert.Single(folder!.Sets);
            Assert.EndsWith("01_technical_spec.html", folder.Sets[0].SpecPath);
            Assert.EndsWith("03_source_list.html", folder.Sets[0].SourcePath);
        }
        finally
        {
            tmp.Delete(true);
        }
    }

    [Fact]
    public void 六点なら二編に分ける()
    {
        var tmp = Directory.CreateTempSubdirectory("specviewer");
        try
        {
            foreach (var n in new[]
                     {
                         "01_technical_spec.html", "02_parameter_sheet.html", "03_source_list.html",
                         "04_registry_spec.html", "05_registry_parameter_sheet.html", "06_registry_source_list.html",
                     })
            {
                File.WriteAllText(Path.Combine(tmp.FullName, n), "<html></html>");
            }
            var folder = DatasetLoader.Inspect(tmp.FullName)!;
            Assert.Equal(2, folder.Sets.Count);
            Assert.EndsWith("04_registry_spec.html", folder.Sets[1].SpecPath);
            Assert.Contains("第 2 編", folder.Sets[1].Name);
        }
        finally
        {
            tmp.Delete(true);
        }
    }

    [Fact]
    public void indexのタイトルを表示名にする()
    {
        var tmp = Directory.CreateTempSubdirectory("specviewer");
        try
        {
            File.WriteAllText(Path.Combine(tmp.FullName, "01_technical_spec.html"), "<html></html>");
            File.WriteAllText(Path.Combine(tmp.FullName, "index.html"), "<html><head><title>テスト調査 一式</title></head></html>");
            var folder = DatasetLoader.Inspect(tmp.FullName)!;
            Assert.Equal("テスト調査", folder.DisplayName);
        }
        finally
        {
            tmp.Delete(true);
        }
    }

    [Fact]
    public void 親フォルダから調査結果フォルダを見つける()
    {
        var root = TestPaths.CaludeRoot;
        if (root is null) return;
        var folders = DatasetLoader.Discover(root);
        Assert.Contains(folders, f => f.FolderName == "entra-ad-spec-sheets");
        Assert.True(folders.Count >= 2);
    }
}

/// <summary>実データ（entra-ad-spec-sheets）に対する検証。データが無い環境では自動的にスキップする。</summary>
public class RealDataTests
{
    [Fact]
    public void 技術仕様書の章を二十章読み込む()
    {
        var set = TestPaths.LoadEntraSet();
        if (set?.Spec is null) return;
        var chapters = set.Spec.Chapters.Where(c => c.Title.StartsWith('第')).ToList();
        Assert.Equal(20, chapters.Count);
        Assert.StartsWith("第1章", chapters[0].Title);
        Assert.StartsWith("第20章", chapters[^1].Title);
    }

    [Fact]
    public void 技術仕様書の表を二十二件読み込む()
    {
        var set = TestPaths.LoadEntraSet();
        if (set?.Spec is null) return;
        // HTML 内の table は 23 個。うち 1 個は文書情報（docmeta）なので本文の表は 22 個。
        Assert.Equal(22, set.Spec.TableCount);
        Assert.All(set.Spec.AllTables, t => Assert.True(t.ColumnCount >= 2));
    }

    [Fact]
    public void 注記ボックスを取り込む()
    {
        var set = TestPaths.LoadEntraSet();
        if (set?.Spec is null) return;
        var boxes = set.Spec.Chapters.SelectMany(c => c.Blocks)
            .Where(b => b.Kind == BlockKind.Note || b.Kind == BlockKind.Warning).ToList();
        Assert.True(boxes.Count >= 10, $"注記ボックスが {boxes.Count} 件しかない");
        Assert.All(boxes, b => Assert.NotEmpty(b.Children));
    }

    [Fact]
    public void パラメータを三百五十五行読み込む()
    {
        var set = TestPaths.LoadEntraSet();
        if (set?.Parameters is null) return;
        Assert.Equal(355, set.Parameters.Rows.Count);
        Assert.Equal(17, set.Parameters.Groups.Count);
    }

    [Fact]
    public void 区分ごとの件数がHTMLの見出しと一致する()
    {
        var set = TestPaths.LoadEntraSet();
        if (set?.Parameters is null) return;
        var ehy = set.Parameters.Groups.Single(g => g.Code == "EHY");
        Assert.Equal(37, ehy.Count);
        Assert.Equal(26, set.Parameters.Groups.Single(g => g.Code == "ETN").Count);
        Assert.Equal(355, set.Parameters.Groups.Sum(g => g.Count));
    }

    [Fact]
    public void 未確認と変更不可の件数を数える()
    {
        var set = TestPaths.LoadEntraSet();
        if (set?.Parameters is null) return;
        Assert.Equal(5, set.Parameters.UnconfirmedCount);
        Assert.Equal(13, set.Parameters.FixedCount);
    }

    [Fact]
    public void 出典を四十七件読み込む()
    {
        var set = TestPaths.LoadEntraSet();
        if (set?.Sources is null) return;
        Assert.Equal(47, set.Sources.Entries.Count);
        Assert.All(set.Sources.Entries, e => Assert.StartsWith("S-", e.Id));
        Assert.Equal("S-01", set.Sources.Entries[0].Id);
    }

    [Fact]
    public void 出典のURLが取得できている()
    {
        var set = TestPaths.LoadEntraSet();
        if (set?.Sources is null) return;
        var s01 = set.Sources.Find("S-01")!;
        Assert.StartsWith("https://learn.microsoft.com/", s01.PrimaryUrl);
        Assert.Equal(2, set.Sources.Find("S-44")!.Urls.Count);
    }

    [Fact]
    public void 検索スニペット由来の出典が四件ある()
    {
        var set = TestPaths.LoadEntraSet();
        if (set?.Sources is null) return;
        var snippets = set.Sources.Entries.Where(e => e.Method.Contains("スニペット")).Select(e => e.Id).ToArray();
        Assert.Equal(new[] { "S-35", "S-36", "S-38", "S-44" }, snippets);
    }

    [Fact]
    public void 期日に必須アップグレードが含まれる()
    {
        var set = TestPaths.LoadEntraSet();
        if (set is null) return;
        var items = DeadlineScanner.Scan(set);
        Assert.Contains(items, i => i.Date == new DateOnly(2026, 9, 30) && i.Text.Contains("2.5.79.0"));
    }

    [Fact]
    public void 横断検索が三文書すべてに当たる()
    {
        var set = TestPaths.LoadEntraSet();
        if (set is null) return;
        var hits = SearchIndex.Build(set).Search("Connect Sync");
        Assert.Contains(hits, h => h.Kind == HitKind.Chapter);
        Assert.Contains(hits, h => h.Kind == HitKind.Parameter);
        Assert.Contains(hits, h => h.Kind == HitKind.Source);
    }

    [Fact]
    public void パラメータの出典IDが出典一覧に存在する()
    {
        var set = TestPaths.LoadEntraSet();
        if (set?.Parameters is null || set.Sources is null) return;
        int col = set.Parameters.SourceColumnIndex;
        Assert.True(col >= 0);

        var missing = new List<string>();
        foreach (var row in set.Parameters.Rows)
        {
            foreach (var id in row.Cell(col).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (id is "—" or "-" or "") continue;
                if (set.Sources.Find(id) is null) missing.Add($"{row.Id}:{id}");
            }
        }
        Assert.Empty(missing);
    }

    [Fact]
    public void 技術仕様書の本文が空でない()
    {
        var set = TestPaths.LoadEntraSet();
        if (set?.Spec is null) return;
        foreach (var ch in set.Spec.Chapters)
        {
            Assert.NotEmpty(ch.Blocks);
            Assert.False(string.IsNullOrWhiteSpace(ch.Title));
        }
    }
}

/// <summary>ほかの調査結果フォルダーも同じパーサーで読めることを確認し、件数を build\dataset-probe.txt に残す。</summary>
public class OtherDatasetTests
{
    [Fact]
    public void 他の調査結果フォルダーも読み込める()
    {
        var root = TestPaths.CaludeRoot;
        if (root is null) return;

        var folders = DatasetLoader.Discover(root);
        Assert.NotEmpty(folders);

        var lines = new List<string>
        {
            $"探索先: {root}",
            $"フォルダー数: {folders.Count}",
            string.Empty,
            string.Format("{0,-36}{1,-34}{2,6}{3,6}{4,8}{5,6}", "フォルダー", "技術仕様書ファイル", "章", "表", "パラメータ", "出典"),
        };

        int loadedSets = 0;
        foreach (var folder in folders)
        {
            foreach (var set in folder.Sets)
            {
                DatasetLoader.Load(set);
                loadedSets++;
                lines.Add(string.Format("{0,-36}{1,-34}{2,6}{3,6}{4,8}{5,6}",
                    Truncate(folder.FolderName, 35),
                    Truncate(Path.GetFileName(set.SpecPath ?? set.ParameterPath ?? "なし"), 33),
                    set.Spec?.Chapters.Count ?? 0,
                    set.Spec?.TableCount ?? 0,
                    set.Parameters?.Rows.Count ?? 0,
                    set.Sources?.Entries.Count ?? 0));
            }
        }

        var outDir = Path.Combine(root, "entra-ad-spec-viewer", "build");
        if (Directory.Exists(outDir))
        {
            File.WriteAllLines(Path.Combine(outDir, "dataset-probe.txt"), lines);
        }

        Assert.True(loadedSets >= folders.Count);
    }

    [Fact]
    public void 同じ書式の別フォルダーでパラメータが読める()
    {
        var root = TestPaths.CaludeRoot;
        if (root is null) return;

        foreach (var name in new[] { "intune-spec-sheets", "powerplatform-spec-sheets", "fabric-spec-sheets" })
        {
            var folder = DatasetLoader.Inspect(Path.Combine(root, name));
            if (folder is null) continue;

            var set = DatasetLoader.Load(folder.Sets[0]);
            Assert.True(set.Parameters is null || set.Parameters.Rows.Count > 100,
                $"{name} のパラメータが {set.Parameters?.Rows.Count} 行しか読めていない");
            Assert.True(set.Spec is null || set.Spec.Chapters.Count > 5,
                $"{name} の章が {set.Spec?.Chapters.Count} 章しか読めていない");
        }
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];
}

/// <summary>ほかの成果物でも既知の件数どおり読めることを確かめる（回帰防止）。</summary>
public class KnownDatasetCountsTests
{
    // 出典件数は各成果物が冒頭で宣言している件数に合わせている（configmgr 57・mde 61・oracle 66 など）。
    // 末尾の「未確認事項の一覧」のように ID 列を持つだけの表は出典に数えない。
    [Theory]
    [InlineData("configmgr-spec-sheets", 626, 57)]
    [InlineData("dynamics365-spec-sheets", 447, 41)]
    [InlineData("entra-ad-spec-sheets", 355, 47)]
    [InlineData("fabric-spec-sheets", 570, 60)]
    [InlineData("intune-spec-sheets", 554, 43)]
    [InlineData("m365-copilot-spec-sheets", 438, 54)]
    [InlineData("mde-spec-sheets", 607, 61)]
    [InlineData("oracle-database-spec-sheets", 459, 66)]
    [InlineData("postgresql-spec-sheets", 587, 65)]
    [InlineData("powerplatform-spec-sheets", 337, 39)]
    [InlineData("windows-kitting-spec-sheets", 476, 51)]
    public void 既知のパラメータ件数と出典件数に一致する(string folderName, int parameters, int sources)
    {
        var root = TestPaths.CaludeRoot;
        if (root is null) return;
        var folder = DatasetLoader.Inspect(Path.Combine(root, folderName));
        if (folder is null) return;

        var set = DatasetLoader.Load(folder.Sets[0]);
        Assert.Equal(parameters, set.Parameters?.Rows.Count ?? 0);
        Assert.Equal(sources, set.Sources?.Entries.Count ?? 0);
        Assert.True((set.Spec?.Chapters.Count ?? 0) >= 15, $"{folderName} の章が少なすぎる");
    }

    /// <summary>
    /// URL 列が最後の列でない成果物（Oracle・PostgreSQL・Power Platform）でも URL を拾えること。
    /// 最後のセルだけを見ていた頃は、この 3 フォルダー 173 件が URL 無しになり更新確認の対象外になっていた。
    /// </summary>
    [Theory]
    [InlineData("oracle-database-spec-sheets")]
    [InlineData("postgresql-spec-sheets")]
    [InlineData("powerplatform-spec-sheets")]
    [InlineData("configmgr-spec-sheets")]
    [InlineData("entra-ad-spec-sheets")]
    public void 出典のURLが全件そろっている(string folderName)
    {
        var root = TestPaths.CaludeRoot;
        if (root is null) return;
        var folder = DatasetLoader.Inspect(Path.Combine(root, folderName));
        if (folder is null) return;

        var set = DatasetLoader.Load(folder.Sets[0]);
        Assert.NotNull(set.Sources);

        var withoutUrl = set.Sources!.Entries.Where(e => e.PrimaryUrl.Length == 0).Select(e => e.Id).ToList();
        Assert.True(withoutUrl.Count == 0, $"{folderName}: URL が取れていない出典 {string.Join(", ", withoutUrl)}");
        Assert.All(set.Sources.Entries, e => Assert.StartsWith("http", e.PrimaryUrl));
    }

    [Fact]
    public void 区分ごとに表が分かれた成果物でも区分が取れる()
    {
        var root = TestPaths.CaludeRoot;
        if (root is null) return;
        var folder = DatasetLoader.Inspect(Path.Combine(root, "fabric-spec-sheets"));
        if (folder is null) return;

        var set = DatasetLoader.Load(folder.Sets[0]);
        Assert.NotNull(set.Parameters);
        Assert.True(set.Parameters!.Groups.Count >= 10, $"区分が {set.Parameters.Groups.Count} 個しか取れていない");
        Assert.Equal(set.Parameters.Rows.Count, set.Parameters.Groups.Sum(g => g.Count));
        Assert.All(set.Parameters.Rows, r => Assert.NotEqual(string.Empty, r.GroupLabel));
    }
}
