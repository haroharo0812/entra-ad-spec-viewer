using System.Text.RegularExpressions;
using SpecViewer.Core.Html;
using SpecViewer.Core.Model;

namespace SpecViewer.Core.Parsing;

/// <summary>技術仕様書・出典一覧表などの HTML を章／ブロック構造に変換する。</summary>
public static class SpecParser
{
    public static SpecDocument ParseFile(string path)
    {
        var doc = Parse(File.ReadAllText(path));
        doc.FilePath = path;
        return doc;
    }

    public static SpecDocument Parse(string html)
    {
        var doc = new SpecDocument
        {
            Title = ExtractTitle(html),
        };

        string body = ExtractDocBody(html);
        var current = new DocChapter { Title = "（前付）", Anchor = "front" };

        foreach (var el in Flatten(body))
        {
            switch (el.Tag)
            {
                case "div" when el.HasClass("docmeta"):
                    ReadMeta(el.Inner, doc);
                    continue;

                case "h1":
                    if (doc.Title.Length == 0) doc.Title = HtmlText.StripInline(el.Inner);
                    continue;

                case "h2":
                    if (current.Blocks.Count > 0 || current.Anchor != "front") doc.Chapters.Add(current);
                    current = new DocChapter
                    {
                        Anchor = el.IdAttr,
                        Title = HtmlText.StripInline(el.Inner),
                    };
                    continue;

                default:
                    AddBlocks(el, current.Blocks);
                    continue;
            }
        }

        if (current.Blocks.Count > 0 || doc.Chapters.Count == 0) doc.Chapters.Add(current);
        // 前付が空なら落とす
        if (doc.Chapters.Count > 0 && doc.Chapters[0].Anchor == "front" && doc.Chapters[0].Blocks.Count == 0)
        {
            doc.Chapters.RemoveAt(0);
        }
        return doc;
    }

    /// <summary>
    /// 入れ物（main・section・div など）の中に降りて、意味のある要素だけを順番に返す。
    /// 成果物によって「div.doc の直下に h2」「main &gt; section &gt; h2.ch」など構造が違うため、
    /// 章見出しがどの深さにあっても拾えるようにしている。
    /// </summary>
    private static IEnumerable<RawElement> Flatten(string html)
    {
        foreach (var el in HtmlScanner.EnumerateElements(html))
        {
            switch (el.Tag)
            {
                case "nav":
                case "script":
                case "style":
                case "footer":
                case "header":
                    continue;

                case "div" when el.HasClass("toc") || el.HasClass("filter"):
                    continue;

                case "div" when IsBoxClass(el) || el.HasClass("docmeta"):
                    yield return el;
                    break;

                case "main":
                case "section":
                case "article":
                case "div":
                    foreach (var inner in Flatten(el.Inner)) yield return inner;
                    break;

                default:
                    yield return el;
                    break;
            }
        }
    }

    private static bool IsBoxClass(RawElement el) =>
        el.HasClass("note") || el.HasClass("warn") || el.HasClass("warning") || el.HasClass("danger") || el.HasClass("tip");

    private static void AddBlocks(RawElement el, List<DocBlock> sink)
    {
        switch (el.Tag)
        {
            case "h3":
                sink.Add(new DocBlock(BlockKind.Heading, HtmlText.ToRuns(el.Inner), level: 3));
                break;

            case "h4":
                sink.Add(new DocBlock(BlockKind.Heading, HtmlText.ToRuns(el.Inner), level: 4));
                break;

            case "p":
                {
                    var kind = el.HasClass("tag") ? BlockKind.Tagline : BlockKind.Paragraph;
                    var runs = HtmlText.ToRuns(el.Inner);
                    if (runs.Count > 0) sink.Add(new DocBlock(kind, runs));
                    break;
                }

            case "ul":
                foreach (var li in HtmlScanner.Children(el.Inner, "li"))
                {
                    sink.Add(new DocBlock(BlockKind.Bullet, HtmlText.ToRuns(li.Inner)));
                }
                break;

            case "ol":
                foreach (var li in HtmlScanner.Children(el.Inner, "li"))
                {
                    sink.Add(new DocBlock(BlockKind.Numbered, HtmlText.ToRuns(li.Inner)));
                }
                break;

            case "table":
                {
                    var table = ParseTable(el);
                    if (table is not null) sink.Add(new DocBlock(BlockKind.Table, table: table));
                    break;
                }

            case "div" when IsBoxClass(el):
                {
                    var kind = el.HasClass("note") || el.HasClass("tip") ? BlockKind.Note : BlockKind.Warning;
                    var box = new DocBlock(kind);
                    foreach (var child in HtmlScanner.EnumerateElements(el.Inner))
                    {
                        AddBlocks(child, box.Children);
                    }
                    if (box.Children.Count > 0) sink.Add(box);
                    break;
                }

            case "div":
            case "section":
                foreach (var child in HtmlScanner.EnumerateElements(el.Inner)) AddBlocks(child, sink);
                break;
        }
    }

    public static DocTable? ParseTable(RawElement tableEl)
    {
        var table = new DocTable();

        foreach (var th in HtmlScanner.FindAll(tableEl.Inner, "th"))
        {
            table.Headers.Add(HtmlText.StripInline(th.Inner));
        }

        foreach (var tr in HtmlScanner.FindAll(tableEl.Inner, "tr"))
        {
            var tds = HtmlScanner.Children(tr.Inner, "td").ToList();
            if (tds.Count == 0) continue;

            var row = new DocTableRow
            {
                IsGroupHeader = tr.HasClass("grp") || (tds.Count == 1 && HtmlScanner.GetAttribute(tds[0].Attributes, "colspan").Length > 0),
            };
            foreach (var td in tds)
            {
                row.Cells.Add(new DocCell(
                    HtmlText.WithoutTags(td.Inner),
                    HtmlText.ExtractTags(td.Inner),
                    HtmlText.ExtractLinks(td.Inner)));
            }
            table.Rows.Add(row);
        }

        if (table.Headers.Count == 0 && table.Rows.Count == 0) return null;
        return table;
    }

    private static void ReadMeta(string inner, SpecDocument doc)
    {
        var h1 = HtmlScanner.FindFirst(inner, "h1");
        if (h1 is not null)
        {
            doc.Title = HtmlText.Strip(h1.Inner).Replace("\n", " ");
        }

        foreach (var tr in HtmlScanner.FindAll(inner, "tr"))
        {
            var th = HtmlScanner.FindFirst(tr.Inner, "th");
            var td = HtmlScanner.FindFirst(tr.Inner, "td");
            if (th is null || td is null) continue;
            doc.Meta.Add(new KeyValuePair<string, string>(
                HtmlText.StripInline(th.Inner), HtmlText.StripInline(td.Inner)));
        }
    }

    public static string ExtractDocBody(string html)
    {
        foreach (var el in HtmlScanner.FindAll(html, "div"))
        {
            if (el.HasClass("doc")) return el.Inner;
        }
        var main = HtmlScanner.FindFirst(html, "main");
        if (main is not null) return main.Inner;
        var body = HtmlScanner.FindFirst(html, "body");
        return body?.Inner ?? html;
    }

    public static string ExtractTitle(string html)
    {
        var m = Regex.Match(html, @"<title>(.*?)</title>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        return m.Success ? HtmlText.StripInline(m.Groups[1].Value) : string.Empty;
    }
}
