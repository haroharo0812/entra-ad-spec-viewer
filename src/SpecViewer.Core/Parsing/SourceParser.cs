using System.Text.RegularExpressions;
using SpecViewer.Core.Html;
using SpecViewer.Core.Model;

namespace SpecViewer.Core.Parsing;

/// <summary>出典一覧表（03_*.html）を出典レコードに変換する。</summary>
public static class SourceParser
{
    // 成果物によって S-01 / S01 / R-12 など表記が違うので幅を持たせる
    private static readonly Regex IdPattern = new(@"^[A-Z]{1,3}-?\d{1,3}$", RegexOptions.Compiled);

    public static SourceList ParseFile(string path)
    {
        var list = Parse(File.ReadAllText(path));
        list.FilePath = path;
        if (list.Narrative is not null) list.Narrative.FilePath = path;
        return list;
    }

    public static SourceList Parse(string html)
    {
        var list = new SourceList { Title = SpecParser.ExtractTitle(html) };
        list.Narrative = SpecParser.Parse(html);
        if (list.Narrative.Title.Length > 0) list.Title = list.Narrative.Title;

        string body = SpecParser.ExtractDocBody(html);

        foreach (var table in HtmlScanner.FindAll(body, "table"))
        {
            var headers = HtmlScanner.FindAll(table.Inner, "th").Select(h => HtmlText.StripInline(h.Inner)).ToList();
            int idIdx = IndexOfHeader(headers, "出典", "ID");
            int titleIdx = IndexOfHeader(headers, "原題", "タイトル", "文書名");
            int dateIdx = IndexOfHeader(headers, "更新日", "発行日", "日付");
            int methodIdx = IndexOfHeader(headers, "取得方法", "確認方法");
            int noteIdx = IndexOfHeader(headers, "参照箇所", "URL", "備考");
            int urlIdx = IndexOfHeader(headers, "URL", "リンク");

            // 出典一覧表の末尾には「未確認事項の一覧」「取得した範囲」のように、ID 列を持つが出典では
            // ない表が付いていることがある。URL 列の無い表は出典表として扱わない。
            if (urlIdx < 0) continue;

            foreach (var tr in HtmlScanner.FindAll(table.Inner, "tr"))
            {
                var tds = HtmlScanner.Children(tr.Inner, "td").ToList();
                if (tds.Count < 2) continue;

                string id = HtmlText.StripInline(tds[0].Inner);
                if (!IdPattern.IsMatch(id)) continue;

                var entry = new SourceEntry { Id = id };
                var last = tds[^1];

                // 見出し行がある表では、見出しで見つからなかった列は「無い」とみなす。
                // 位置での推測は、見出しの無い表だけに使う。
                bool guess = headers.Count == 0;
                entry.Title = Pick(tds, titleIdx, guess ? 1 : -1);
                entry.Updated = Pick(tds, dateIdx, guess ? 2 : -1);
                entry.Method = Pick(tds, methodIdx, guess ? 3 : -1);

                // URL 列は成果物によって位置が違う（最後の列のこともあれば、Oracle・PostgreSQL・
                // Power Platform のように「主な参照箇所」より前のこともある）。見出しで見つけた列 →
                // 最後の列 → 行全体、の順に探す。
                CollectUrls(entry, tds, urlIdx);

                // 最後の </a> 以降が「主な参照箇所」
                string tail = last.Inner;
                int lastAnchor = tail.LastIndexOf("</a>", StringComparison.OrdinalIgnoreCase);
                if (lastAnchor >= 0) tail = tail[(lastAnchor + 4)..];
                entry.Note = HtmlText.StripInline(tail);
                if (entry.Note.Length == 0 && noteIdx >= 0 && noteIdx < tds.Count)
                {
                    entry.Note = HtmlText.StripInline(tds[noteIdx].Inner);
                }

                if (idIdx > 0) { /* ID 列が先頭でない文書は今のところ無い */ }

                list.Entries.Add(entry);
            }
        }

        if (list.Entries.Count == 0) ParseGeneric(body, list);
        return list;
    }

    /// <summary>
    /// 「No.／ページ名／URL／主に確認した内容」のように S-01 形式の ID を持たない出典表を読む。
    /// 列は見出しのキーワードで割り当て、URL はリンクか本文中の URL らしい文字列から拾う。
    /// </summary>
    private static void ParseGeneric(string body, SourceList list)
    {
        RawElement? best = null;
        int bestRows = 0;
        List<string> bestHeaders = new();

        foreach (var table in HtmlScanner.FindAll(body, "table"))
        {
            var headers = HtmlScanner.FindAll(table.Inner, "th").Select(h => HtmlText.StripInline(h.Inner)).ToList();
            if (headers.Count < 3) continue;
            if (!headers.Any(h => h.Contains("URL", StringComparison.OrdinalIgnoreCase) || h.Contains("リンク"))) continue;

            int rows = HtmlScanner.FindAll(table.Inner, "tr").Count();
            if (rows > bestRows)
            {
                bestRows = rows;
                best = table;
                bestHeaders = headers;
            }
        }
        if (best is null) return;

        int idIdx = IndexOfHeader(bestHeaders, "No", "番号", "ID");
        int titleIdx = IndexOfHeader(bestHeaders, "ページ名", "原題", "タイトル", "文書名", "名称");
        int urlIdx = IndexOfHeader(bestHeaders, "URL", "リンク");
        int noteIdx = IndexOfHeader(bestHeaders, "確認した内容", "参照箇所", "内容", "備考");
        int methodIdx = IndexOfHeader(bestHeaders, "取得", "参照区分", "区分", "方法");
        int dateIdx = IndexOfHeader(bestHeaders, "更新", "発行日", "日付");

        foreach (var tr in HtmlScanner.FindAll(best.Inner, "tr"))
        {
            var tds = HtmlScanner.Children(tr.Inner, "td").ToList();
            if (tds.Count < 3) continue;

            var entry = new SourceEntry
            {
                Id = Pick(tds, idIdx, 0),
                Title = Pick(tds, titleIdx, 1),
                Updated = dateIdx >= 0 ? Pick(tds, dateIdx, -1) : string.Empty,
                Method = methodIdx >= 0 ? Pick(tds, methodIdx, -1) : string.Empty,
                Note = noteIdx >= 0 ? Pick(tds, noteIdx, -1) : string.Empty,
            };
            if (entry.Id.Length == 0 && entry.Title.Length == 0) continue;

            if (urlIdx >= 0 && urlIdx < tds.Count)
            {
                foreach (var u in HtmlText.ExtractLinks(tds[urlIdx].Inner)) entry.Urls.Add(u);
                if (entry.Urls.Count == 0)
                {
                    var text = HtmlText.StripInline(tds[urlIdx].Inner);
                    var m = Regex.Match(text, @"(https?://\S+|[A-Za-z0-9.-]+\.[a-z]{2,}/\S*)");
                    if (m.Success)
                    {
                        var url = m.Value.TrimEnd('、', '。', ')', '）');
                        if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase)) url = "https://" + url;
                        entry.Urls.Add(url);
                    }
                }
            }
            list.Entries.Add(entry);
        }
    }

    /// <summary>
    /// 行から URL を拾う。見出しで特定した URL 列を最優先に、無ければ最後の列、それでも無ければ
    /// 行のどこかにあるリンクを使う。リンクタグが無いセルは本文から URL らしい文字列を拾う。
    /// </summary>
    private static void CollectUrls(SourceEntry entry, IReadOnlyList<RawElement> tds, int urlIdx)
    {
        if (urlIdx >= 0 && urlIdx < tds.Count && TryAddUrls(entry, tds[urlIdx].Inner)) return;
        if (TryAddUrls(entry, tds[^1].Inner)) return;
        foreach (var td in tds)
        {
            if (TryAddUrls(entry, td.Inner)) return;
        }
    }

    private static bool TryAddUrls(SourceEntry entry, string cellHtml)
    {
        bool added = false;
        foreach (var u in HtmlText.ExtractLinks(cellHtml))
        {
            entry.Urls.Add(u);
            added = true;
        }
        if (added) return true;

        var m = Regex.Match(HtmlText.StripInline(cellHtml), @"https?://\S+");
        if (!m.Success) return false;
        entry.Urls.Add(m.Value.TrimEnd('、', '。', ')', '）'));
        return true;
    }

    private static string Pick(IReadOnlyList<RawElement> tds, int index, int fallback)
    {
        int i = index >= 0 ? index : fallback;
        if (i < 0 || i >= tds.Count) return string.Empty;
        return HtmlText.StripInline(tds[i].Inner);
    }

    private static string Pick(IReadOnlyList<RawElement> tds, int index) => Pick(tds, index, -1);

    /// <summary>
    /// 見出しから列を探す。**列の並び順ではなくキーワードの並び順を優先する**——Power Platform 版は
    /// 「発行者・サイト」が「文書更新日」より左にあるため、列順で探すと発行元を更新日として読んでしまう。
    /// </summary>
    private static int IndexOfHeader(IReadOnlyList<string> headers, params string[] keywords)
    {
        foreach (var k in keywords)
        {
            for (int i = 0; i < headers.Count; i++)
            {
                if (headers[i].Contains(k, StringComparison.OrdinalIgnoreCase)) return i;
            }
        }
        return -1;
    }
}
