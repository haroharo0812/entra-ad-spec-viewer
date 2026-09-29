using SpecViewer.Core.Html;

namespace SpecViewer.Tests;

public class HtmlScannerTests
{
    [Fact]
    public void 直下の要素だけを列挙する()
    {
        var html = "<p>あ</p><div><p>い</p></div><p>う</p>";
        var tags = HtmlScanner.EnumerateElements(html).Select(e => e.Tag).ToArray();
        Assert.Equal(new[] { "p", "div", "p" }, tags);
    }

    [Fact]
    public void 入れ子の終了タグを正しく対応付ける()
    {
        var html = "<div><div>中</div>外</div>";
        var outer = HtmlScanner.EnumerateElements(html).Single();
        Assert.Equal("<div>中</div>外", outer.Inner);
    }

    [Fact]
    public void 前方一致する別タグを入れ子と誤判定しない()
    {
        var html = "<tr><td>a</td></tr>";
        int end = HtmlScanner.FindMatchingEnd(html, "tr", "<tr>".Length);
        Assert.Equal(html.IndexOf("</tr>", StringComparison.Ordinal), end);
    }

    [Fact]
    public void 終了タグが無ければマイナス1を返す()
    {
        Assert.Equal(-1, HtmlScanner.FindMatchingEnd("<div>中身", "div", 5));
    }

    [Fact]
    public void 空要素は内容なしで返る()
    {
        var el = HtmlScanner.EnumerateElements("<br><p>x</p>").First();
        Assert.Equal("br", el.Tag);
        Assert.Equal(string.Empty, el.Inner);
    }

    [Fact]
    public void 自己終了タグを扱える()
    {
        var tags = HtmlScanner.EnumerateElements("<img src=\"a.png\" /><p>x</p>").Select(e => e.Tag).ToArray();
        Assert.Equal(new[] { "img", "p" }, tags);
    }

    [Fact]
    public void クラス属性を判定できる()
    {
        var el = HtmlScanner.EnumerateElements("<div class=\"tag dt\">x</div>").Single();
        Assert.True(el.HasClass("tag"));
        Assert.True(el.HasClass("dt"));
        Assert.False(el.HasClass("d"));
    }

    [Fact]
    public void ID属性を取得できる()
    {
        var el = HtmlScanner.EnumerateElements("<h2 id=\"c12\">見出し</h2>").Single();
        Assert.Equal("c12", el.IdAttr);
    }

    [Fact]
    public void コメントを読み飛ばす()
    {
        var tags = HtmlScanner.EnumerateElements("<!-- メモ --><p>x</p>").Select(e => e.Tag).ToArray();
        Assert.Equal(new[] { "p" }, tags);
    }

    [Fact]
    public void 入れ子を問わず全件検索できる()
    {
        var html = "<table><tr><td>1</td></tr><tr><td>2</td></tr></table>";
        Assert.Equal(2, HtmlScanner.FindAll(html, "tr").Count());
    }

    [Fact]
    public void 最初の要素だけを取り出せる()
    {
        var el = HtmlScanner.FindFirst("<div><span>A</span><span>B</span></div>", "span");
        Assert.NotNull(el);
        Assert.Equal("A", el!.Inner);
    }

    [Fact]
    public void シングルクォートの属性も読める()
    {
        Assert.Equal("x", HtmlScanner.GetAttribute(" class='x'", "class"));
    }
}

public class HtmlTextTests
{
    [Fact]
    public void タグを落として実体参照を戻す()
    {
        Assert.Equal("A & B", HtmlText.Strip("<p>A &amp; B</p>"));
    }

    [Fact]
    public void BRタグを改行にする()
    {
        Assert.Equal("上\n下", HtmlText.Strip("上<br>下"));
    }

    [Fact]
    public void 上付き文字をキャレット付きにする()
    {
        Assert.Equal("2^30 個", HtmlText.Strip("2<sup>30</sup> 個"));
        Assert.Equal("2^31 個", HtmlText.StripInline("<td>2<sup>31</sup> 個</td>"));
    }

    [Fact]
    public void インライン化すると改行が空白になる()
    {
        Assert.Equal("上 下", HtmlText.StripInline("上<br>下"));
    }

    [Fact]
    public void 太字をランに反映する()
    {
        var runs = HtmlText.ToRuns("通常<strong>強調</strong>");
        Assert.Equal(2, runs.Count);
        Assert.False(runs[0].Bold);
        Assert.True(runs[1].Bold);
        Assert.Equal("強調", runs[1].Text);
    }

    [Fact]
    public void コード要素をランに反映する()
    {
        var runs = HtmlText.ToRuns("値は<code>240</code>です");
        Assert.Contains(runs, r => r.Code && r.Text == "240");
    }

    [Fact]
    public void リンクのURLを保持する()
    {
        var runs = HtmlText.ToRuns("<a href=\"https://example.com\">こちら</a>");
        Assert.Single(runs);
        Assert.Equal("https://example.com", runs[0].Link);
    }

    [Fact]
    public void バッジをタグランとして扱う()
    {
        var runs = HtmlText.ToRuns("値<span class=\"tag dt\">変更不可</span>");
        Assert.Contains(runs, r => r.IsTag && r.Text == "変更不可");
    }

    [Fact]
    public void 同じ書式の隣接ランをまとめる()
    {
        var runs = HtmlText.ToRuns("あ<span>い</span>う");
        Assert.Single(runs);
        Assert.Equal("あいう", runs[0].Text);
    }

    [Fact]
    public void セルからバッジ文字列を抜き出す()
    {
        var tags = HtmlText.ExtractTags("10 <span class=\"tag dt\">未確認</span>");
        Assert.Equal(new[] { "未確認" }, tags);
    }

    [Fact]
    public void バッジを除いた本文を取り出す()
    {
        Assert.Equal("10", HtmlText.WithoutTags("10 <span class=\"tag dt\">未確認</span>"));
    }

    [Fact]
    public void リンクを重複なく列挙する()
    {
        var links = HtmlText.ExtractLinks("<a href=\"https://a\">1</a><a href=\"https://b\">2</a><a href=\"https://a\">3</a>");
        Assert.Equal(new[] { "https://a", "https://b" }, links);
    }

    [Fact]
    public void ランを連結してテキストにできる()
    {
        var runs = HtmlText.ToRuns("A<strong>B</strong>C");
        Assert.Equal("ABC", HtmlText.RunsToText(runs));
    }
}
