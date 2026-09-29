using SpecViewer.Core.Analysis;
using SpecViewer.Core.Export;
using SpecViewer.Core.Model;
using SpecViewer.Core.Parsing;

namespace SpecViewer.Tests;

public class SpecParserTests
{
    private const string Sample = """
        <html><head><title>第I編 技術仕様書 — テスト</title></head><body>
        <div class="doc">
        <nav class="nav"><a href="index.html">表紙</a></nav>
        <div class="docmeta"><h1>テスト<br>技術仕様書</h1>
          <table><tr><th>文書番号</th><td>TEST-2026-01</td></tr>
                 <tr><th>作成日</th><td>2026-09-19</td></tr></table></div>
        <div class="toc"><h2>目次</h2><ol><li>章</li></ol></div>
        <h2 id="c1">第1章　はじめに</h2>
        <h3>1.1　目的</h3>
        <p>本書は<strong>テスト</strong>である。</p>
        <ul><li>箇条書き A</li><li>箇条書き B</li></ul>
        <div class="note"><p><strong>注記</strong></p><p>補足の文。</p></div>
        <h2 id="c2">第2章　表</h2>
        <table class="tbl"><thead><tr><th>項目</th><th>値</th></tr></thead>
          <tbody><tr><td>既定</td><td>240</td></tr><tr><td>上限</td><td>500</td></tr></tbody></table>
        <p class="tag">対応パラメータ区分：ETN</p>
        <footer><p>脚注</p></footer>
        </div></body></html>
        """;

    [Fact]
    public void タイトルを取得する()
    {
        Assert.Equal("テスト 技術仕様書", SpecParser.Parse(Sample).Title);
    }

    [Fact]
    public void 文書情報を読み取る()
    {
        var doc = SpecParser.Parse(Sample);
        Assert.Contains(doc.Meta, m => m.Key == "文書番号" && m.Value == "TEST-2026-01");
        Assert.Equal(2, doc.Meta.Count);
    }

    [Fact]
    public void 章を見出しで分割する()
    {
        var doc = SpecParser.Parse(Sample);
        Assert.Equal(2, doc.Chapters.Count);
        Assert.Equal("第1章　はじめに", doc.Chapters[0].Title);
        Assert.Equal("c2", doc.Chapters[1].Anchor);
    }

    [Fact]
    public void 目次とナビゲーションを取り込まない()
    {
        var doc = SpecParser.Parse(Sample);
        Assert.DoesNotContain(doc.Chapters, c => c.Title == "目次");
    }

    [Fact]
    public void 節見出しを取得する()
    {
        var doc = SpecParser.Parse(Sample);
        Assert.Equal(new[] { "1.1　目的" }, doc.Chapters[0].Sections.ToArray());
    }

    [Fact]
    public void 箇条書きを個別ブロックにする()
    {
        var doc = SpecParser.Parse(Sample);
        Assert.Equal(2, doc.Chapters[0].Blocks.Count(b => b.Kind == BlockKind.Bullet));
    }

    [Fact]
    public void 注記ボックスを子ブロック付きで読む()
    {
        var note = SpecParser.Parse(Sample).Chapters[0].Blocks.Single(b => b.Kind == BlockKind.Note);
        Assert.Equal(2, note.Children.Count);
        Assert.Contains("補足の文", note.SearchText);
    }

    [Fact]
    public void 表を見出し行とデータ行に分ける()
    {
        var table = SpecParser.Parse(Sample).Chapters[1].Blocks.Single(b => b.Kind == BlockKind.Table).Table!;
        Assert.Equal(new[] { "項目", "値" }, table.Headers);
        Assert.Equal(2, table.Rows.Count);
        Assert.Equal("240", table.Rows[0].Cells[1].Text);
    }

    [Fact]
    public void 区分タグ段落を区別する()
    {
        var doc = SpecParser.Parse(Sample);
        Assert.Contains(doc.Chapters[1].Blocks, b => b.Kind == BlockKind.Tagline);
    }

    [Fact]
    public void 章の検索テキストに本文と表が入る()
    {
        var text = SpecParser.Parse(Sample).Chapters[1].SearchText;
        Assert.Contains("240", text);
        Assert.Contains("第2章", text);
    }

    [Fact]
    public void docクラスが無くても本文を拾う()
    {
        var doc = SpecParser.Parse("<html><body><h2 id=\"x\">章</h2><p>本文</p></body></html>");
        Assert.Single(doc.Chapters);
        Assert.Equal("本文", doc.Chapters[0].Blocks[0].Text);
    }
}

public class ParameterParserTests
{
    private const string Sample = """
        <html><head><title>第II編 パラメータシート</title></head><body><div class="doc">
        <div class="docmeta"><h1>テスト パラメータシート</h1>
          <table><tr><th>収録件数</th><td>3 件</td></tr></table></div>
        <div class="tbl-wrap"><table class="tbl" id="ps">
        <thead><tr><th>ID</th><th>パラメータ</th><th>既定値</th><th>設定可能範囲・上限</th><th>単位</th><th>適用スコープ</th><th>出典</th></tr></thead>
        <tbody>
        <tr class="grp"><td colspan="7">ETN｜テナント基盤（2 件）</td></tr>
        <tr><td class="id">ETN-001</td><td>テナント数</td><td>—</td><td>500</td><td>個</td><td>ユーザー</td><td class="src">S-01</td></tr>
        <tr><td class="id">ETN-002</td><td>保持期間</td><td>30</td><td>30<span class="tag dt">変更不可</span></td><td>日</td><td>オブジェクト</td><td class="src">S-01</td></tr>
        <tr class="grp"><td colspan="7">ADO｜AD オブジェクト（1 件）</td></tr>
        <tr><td class="id">ADO-022</td><td>MachineAccountQuota</td><td>10 <span class="tag dt">未確認</span></td><td>実値を確認する</td><td>台</td><td>ドメイン</td><td class="src">—</td></tr>
        </tbody></table></div>
        </div></body></html>
        """;

    [Fact]
    public void 列見出しを読み取る()
    {
        var sheet = ParameterParser.Parse(Sample);
        Assert.Equal(7, sheet.Columns.Count);
        Assert.Equal("ID", sheet.Columns[0]);
        Assert.Equal("出典", sheet.Columns[6]);
    }

    [Fact]
    public void 区分行を行数から除外する()
    {
        var sheet = ParameterParser.Parse(Sample);
        Assert.Equal(3, sheet.Rows.Count);
        Assert.Equal(2, sheet.Groups.Count);
    }

    [Fact]
    public void 区分ごとの件数を数える()
    {
        var sheet = ParameterParser.Parse(Sample);
        Assert.Equal(2, sheet.Groups[0].Count);
        Assert.Equal(1, sheet.Groups[1].Count);
    }

    [Fact]
    public void 行に区分コードと区分名が入る()
    {
        var row = ParameterParser.Parse(Sample).Rows[0];
        Assert.Equal("ETN", row.GroupCode);
        Assert.Equal("テナント基盤", row.GroupLabel);
    }

    [Fact]
    public void 変更不可バッジを検出する()
    {
        var row = ParameterParser.Parse(Sample).Rows[1];
        Assert.True(row.IsFixed);
        Assert.False(row.IsUnconfirmed);
        Assert.Equal("30", row.Cell(3));
    }

    [Fact]
    public void 未確認バッジを検出する()
    {
        var sheet = ParameterParser.Parse(Sample);
        Assert.Equal(1, sheet.UnconfirmedCount);
        Assert.Equal(1, sheet.FixedCount);
        Assert.True(sheet.Rows[2].IsUnconfirmed);
        Assert.Equal("10", sheet.Rows[2].Cell(2));
    }

    [Fact]
    public void 出典列の位置を特定する()
    {
        Assert.Equal(6, ParameterParser.Parse(Sample).SourceColumnIndex);
    }

    [Theory]
    [InlineData("ETN｜テナント基盤（26 件）", "ETN", "テナント基盤")]
    [InlineData("EHY｜ハイブリッド ID（Connect Sync）（37 件）", "EHY", "ハイブリッド ID（Connect Sync）")]
    [InlineData("区分なしの見出し", "", "区分なしの見出し")]
    public void 区分見出しを分解する(string input, string code, string label)
    {
        var (c, l) = ParameterParser.SplitGroupLabel(input);
        Assert.Equal(code, c);
        Assert.Equal(label, l);
    }

    [Fact]
    public void 区分行が無くてもID接頭辞で区分を作る()
    {
        var html = """
            <div class="doc"><table class="tbl"><thead><tr><th>ID</th><th>名前</th></tr></thead>
            <tbody><tr><td>AAA-001</td><td>x</td></tr><tr><td>AAA-002</td><td>y</td></tr><tr><td>BBB-001</td><td>z</td></tr></tbody></table></div>
            """;
        var sheet = ParameterParser.Parse(html);
        Assert.Equal(3, sheet.Rows.Count);
        Assert.Equal(2, sheet.Groups.Count);
        Assert.Equal("AAA", sheet.Groups[0].Code);
        Assert.Equal(2, sheet.Groups[0].Count);
    }

    [Fact]
    public void 文書情報を読み取る()
    {
        var sheet = ParameterParser.Parse(Sample);
        Assert.Contains(sheet.Meta, m => m.Key == "収録件数");
    }
}

public class SourceParserTests
{
    private const string Sample = """
        <html><head><title>別冊 出典一覧表</title></head><body><div class="doc">
        <h2>1. 出典の採用方針</h2><p>一次情報のみ。</p>
        <h2>2. 出典一覧</h2>
        <div class="tbl-wrap"><table class="tbl">
        <thead><tr><th>ID</th><th>原題</th><th>文書更新日</th><th>取得方法</th><th>URL／主な参照箇所</th></tr></thead>
        <tbody>
        <tr><td class="id">S-01</td><td>Service limits</td><td>2026-07-29</td><td>本文取得</td>
            <td><a href="https://learn.microsoft.com/a" target="_blank" rel="noopener">learn/a</a><br>テナント上限</td></tr>
        <tr><td class="id">S-44</td><td>Kerberos の 2 ページ</td><td>—</td><td>検索スニペット</td>
            <td><a href="https://learn.microsoft.com/b" target="_blank" rel="noopener">b</a>／<a href="https://learn.microsoft.com/c" target="_blank" rel="noopener">c</a><br>TGT 既定 10 時間</td></tr>
        </tbody></table></div>
        </div></body></html>
        """;

    [Fact]
    public void 出典を件数どおり読む()
    {
        Assert.Equal(2, SourceParser.Parse(Sample).Entries.Count);
    }

    [Fact]
    public void 各列を割り当てる()
    {
        var e = SourceParser.Parse(Sample).Entries[0];
        Assert.Equal("S-01", e.Id);
        Assert.Equal("Service limits", e.Title);
        Assert.Equal("2026-07-29", e.Updated);
        Assert.Equal("本文取得", e.Method);
    }

    [Fact]
    public void URLを抽出する()
    {
        var e = SourceParser.Parse(Sample).Entries[0];
        Assert.Equal("https://learn.microsoft.com/a", e.PrimaryUrl);
    }

    [Fact]
    public void 複数URLを保持する()
    {
        var e = SourceParser.Parse(Sample).Entries[1];
        Assert.Equal(2, e.Urls.Count);
    }

    [Fact]
    public void 最後のリンク以降を参照箇所にする()
    {
        Assert.Equal("TGT 既定 10 時間", SourceParser.Parse(Sample).Entries[1].Note);
    }

    [Fact]
    public void IDで検索できる()
    {
        var list = SourceParser.Parse(Sample);
        Assert.NotNull(list.Find("s-01"));
        Assert.Null(list.Find("S-99"));
    }

    [Fact]
    public void 解説部分も文書として読める()
    {
        var list = SourceParser.Parse(Sample);
        Assert.NotNull(list.Narrative);
        Assert.Contains(list.Narrative!.Chapters, c => c.Title.Contains("採用方針"));
    }
}

public class CsvWriterTests
{
    [Fact]
    public void カンマを含む値を引用符で囲む()
    {
        Assert.Equal("\"a,b\"", CsvWriter.Escape("a,b"));
    }

    [Fact]
    public void 引用符を二重にする()
    {
        Assert.Equal("\"say \"\"hi\"\"\"", CsvWriter.Escape("say \"hi\""));
    }

    [Fact]
    public void 改行を含む値を引用符で囲む()
    {
        Assert.Equal("\"a\nb\"", CsvWriter.Escape("a\nb"));
    }

    [Fact]
    public void 普通の値はそのまま()
    {
        Assert.Equal("abc", CsvWriter.Escape("abc"));
    }

    [Fact]
    public void nullは空文字にする()
    {
        Assert.Equal(string.Empty, CsvWriter.Escape(null));
    }

    [Fact]
    public void ヘッダーと行をCRLFで連結する()
    {
        var csv = CsvWriter.BuildCsv(new[] { "A", "B" }, new[] { new[] { "1", "2" } });
        Assert.Equal("A,B\r\n1,2\r\n", csv);
    }

    [Fact]
    public void パラメータCSVに区分列とバッジ列を足す()
    {
        var sheet = new ParameterSheet();
        sheet.Columns.AddRange(new[] { "ID", "パラメータ" });
        var row = new ParameterRow { GroupCode = "ETN", GroupLabel = "基盤" };
        row.Cells.AddRange(new[] { "ETN-001", "テナント数" });
        row.Tags.Add("変更不可");
        sheet.Rows.Add(row);

        var csv = CsvWriter.BuildParameterCsv(sheet, sheet.Rows);
        Assert.StartsWith("区分コード,区分名,ID,パラメータ,バッジ\r\n", csv);
        Assert.Contains("ETN,基盤,ETN-001,テナント数,変更不可", csv);
    }

    [Fact]
    public void 出典CSVにURLを連結して書く()
    {
        var e = new SourceEntry { Id = "S-44", Title = "t" };
        e.Urls.Add("https://a");
        e.Urls.Add("https://b");
        var csv = CsvWriter.BuildSourceCsv(new[] { e });
        Assert.Contains("https://a / https://b", csv);
    }
}
