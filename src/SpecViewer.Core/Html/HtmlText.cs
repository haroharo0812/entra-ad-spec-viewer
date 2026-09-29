using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace SpecViewer.Core.Html;

/// <summary>段落内の 1 つの表示単位（書式付き）。</summary>
public sealed class InlineRun
{
    public InlineRun(string text, bool bold = false, bool code = false, string? link = null, bool tag = false)
    {
        Text = text;
        Bold = bold;
        Code = code;
        Link = link;
        IsTag = tag;
    }

    public string Text { get; }
    public bool Bold { get; }
    public bool Code { get; }
    /// <summary>&lt;a href&gt; のリンク先（無ければ null）。</summary>
    public string? Link { get; }
    /// <summary>「未確認」「変更不可」などのバッジ。</summary>
    public bool IsTag { get; }

    public override string ToString() => Text;
}

/// <summary>HTML のインライン部分をテキスト／書式付きランに変換する。</summary>
public static class HtmlText
{
    private static readonly Regex TagRegex = new("<[^>]+>", RegexOptions.Compiled);

    /// <summary>タグを落として素のテキストにする。</summary>
    public static string Strip(string html)
    {
        if (string.IsNullOrEmpty(html)) return string.Empty;
        var s = html;
        s = Regex.Replace(s, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"<sup>(.*?)</sup>", "^$1", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        s = Regex.Replace(s, @"</p\s*>", "\n", RegexOptions.IgnoreCase);
        s = TagRegex.Replace(s, string.Empty);
        s = WebUtility.HtmlDecode(s);
        s = s.Replace("\r\n", "\n").Replace('\r', '\n');
        s = Regex.Replace(s, @"[ \t ]+", " ");
        s = Regex.Replace(s, @" *\n *", "\n");
        s = Regex.Replace(s, @"\n{3,}", "\n\n");
        return s.Trim();
    }

    /// <summary>空白を 1 行に潰した表示用テキスト。</summary>
    public static string StripInline(string html) => Strip(html).Replace("\n", " ").Trim();

    /// <summary>インライン HTML を書式付きランの並びに変換する。</summary>
    public static IReadOnlyList<InlineRun> ToRuns(string html)
    {
        var runs = new List<InlineRun>();
        if (string.IsNullOrEmpty(html)) return runs;
        Walk(html, false, false, null, false, runs);
        return Merge(runs);
    }

    private static void Walk(string html, bool bold, bool code, string? link, bool tag, List<InlineRun> sink)
    {
        int i = 0;
        while (i < html.Length)
        {
            int lt = html.IndexOf('<', i);
            if (lt < 0)
            {
                AddText(html[i..], bold, code, link, tag, sink);
                return;
            }
            if (lt > i) AddText(html[i..lt], bold, code, link, tag, sink);

            var m = Regex.Match(html[lt..], @"^<(/?)([A-Za-z][A-Za-z0-9]*)((?:\s[^>]*?)?)(/?)>");
            if (!m.Success)
            {
                AddText("<", bold, code, link, tag, sink);
                i = lt + 1;
                continue;
            }

            string name = m.Groups[2].Value.ToLowerInvariant();
            string attrs = m.Groups[3].Value;
            bool isClose = m.Groups[1].Value == "/";
            bool selfClose = m.Groups[4].Value == "/" || HtmlScanner.IsVoidTag(name);

            if (isClose)
            {
                // 対応する開始タグは呼び出し側で処理済み
                i = lt + m.Length;
                continue;
            }

            if (name == "br")
            {
                sink.Add(new InlineRun("\n", bold, code, link, tag));
                i = lt + m.Length;
                continue;
            }

            if (selfClose)
            {
                i = lt + m.Length;
                continue;
            }

            int contentStart = lt + m.Length;
            int end = HtmlScanner.FindMatchingEnd(html, name, contentStart);
            if (end < 0)
            {
                AddText(html[contentStart..], bold, code, link, tag, sink);
                return;
            }
            string inner = html[contentStart..end];

            switch (name)
            {
                case "strong":
                case "b":
                    Walk(inner, true, code, link, tag, sink);
                    break;
                case "code":
                case "kbd":
                    Walk(inner, bold, true, link, tag, sink);
                    break;
                case "a":
                    Walk(inner, bold, code, HtmlScanner.GetAttribute(attrs, "href"), tag, sink);
                    break;
                case "span":
                    {
                        string cls = HtmlScanner.GetAttribute(attrs, "class");
                        bool isTag = cls.Contains("tag", StringComparison.OrdinalIgnoreCase);
                        Walk(inner, bold, code, link, tag || isTag, sink);
                        break;
                    }
                case "sup":
                    Walk("^" + inner, bold, code, link, tag, sink);
                    break;
                default:
                    Walk(inner, bold, code, link, tag, sink);
                    break;
            }

            i = end + name.Length + 3;
            if (i > html.Length) i = html.Length;
        }
    }

    private static void AddText(string raw, bool bold, bool code, string? link, bool tag, List<InlineRun> sink)
    {
        var text = WebUtility.HtmlDecode(raw);
        text = text.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ');
        text = Regex.Replace(text, @"[ \t ]{2,}", " ");
        if (text.Length == 0) return;
        sink.Add(new InlineRun(text, bold, code, link, tag));
    }

    private static List<InlineRun> Merge(List<InlineRun> runs)
    {
        var result = new List<InlineRun>();
        foreach (var r in runs)
        {
            if (result.Count > 0)
            {
                var last = result[^1];
                if (last.Bold == r.Bold && last.Code == r.Code && last.Link == r.Link && last.IsTag == r.IsTag)
                {
                    result[^1] = new InlineRun(last.Text + r.Text, last.Bold, last.Code, last.Link, last.IsTag);
                    continue;
                }
            }
            result.Add(r);
        }
        // 前後の空白を整える
        if (result.Count > 0)
        {
            result[0] = new InlineRun(result[0].Text.TrimStart(), result[0].Bold, result[0].Code, result[0].Link, result[0].IsTag);
            result[^1] = new InlineRun(result[^1].Text.TrimEnd(), result[^1].Bold, result[^1].Code, result[^1].Link, result[^1].IsTag);
        }
        result.RemoveAll(r => r.Text.Length == 0);
        return result;
    }

    public static string RunsToText(IEnumerable<InlineRun> runs)
    {
        var sb = new StringBuilder();
        foreach (var r in runs) sb.Append(r.Text);
        return sb.ToString();
    }

    /// <summary>セル HTML から「未確認」「変更不可」などのバッジ文字列を抜き出す。</summary>
    public static IReadOnlyList<string> ExtractTags(string html)
    {
        var list = new List<string>();
        foreach (Match m in Regex.Matches(html, @"<span[^>]*class=""[^""]*tag[^""]*""[^>]*>(.*?)</span>", RegexOptions.Singleline))
        {
            var t = Strip(m.Groups[1].Value);
            if (t.Length > 0) list.Add(t);
        }
        return list;
    }

    /// <summary>セル HTML からバッジを取り除いた本文テキスト。</summary>
    public static string WithoutTags(string html)
    {
        var s = Regex.Replace(html, @"<span[^>]*class=""[^""]*tag[^""]*""[^>]*>.*?</span>", string.Empty, RegexOptions.Singleline);
        return StripInline(s);
    }

    /// <summary>href 属性をすべて取り出す。</summary>
    public static IReadOnlyList<string> ExtractLinks(string html)
    {
        var list = new List<string>();
        foreach (Match m in Regex.Matches(html, @"href\s*=\s*""([^""]+)""", RegexOptions.IgnoreCase))
        {
            var url = WebUtility.HtmlDecode(m.Groups[1].Value);
            if (!list.Contains(url)) list.Add(url);
        }
        return list;
    }
}
