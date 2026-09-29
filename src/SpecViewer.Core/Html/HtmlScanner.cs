using System.Text.RegularExpressions;

namespace SpecViewer.Core.Html;

/// <summary>HTML の 1 要素（開始タグ・属性・内側の HTML）。</summary>
public sealed class RawElement
{
    public RawElement(string tag, string attributes, string inner, int start, int end)
    {
        Tag = tag;
        Attributes = attributes;
        Inner = inner;
        Start = start;
        End = end;
    }

    public string Tag { get; }
    public string Attributes { get; }
    public string Inner { get; }
    /// <summary>開始タグの '&lt;' の位置。</summary>
    public int Start { get; }
    /// <summary>終了タグの直後の位置。</summary>
    public int End { get; }

    public string ClassAttr => HtmlScanner.GetAttribute(Attributes, "class");
    public string IdAttr => HtmlScanner.GetAttribute(Attributes, "id");

    public bool HasClass(string name)
    {
        var cls = ClassAttr;
        if (cls.Length == 0) return false;
        foreach (var part in cls.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (string.Equals(part, name, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }
}

/// <summary>生成済み HTML を素直に走査するための最小スキャナー。外部ライブラリを使わない。</summary>
public static class HtmlScanner
{
    private static readonly HashSet<string> VoidTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "br", "hr", "img", "input", "meta", "link", "col", "source", "area", "base", "embed", "param", "track", "wbr",
    };

    private static readonly Regex OpenTagRegex = new(@"\G<([A-Za-z][A-Za-z0-9]*)((?:\s[^>]*?)?)(/?)>", RegexOptions.Compiled);

    public static bool IsVoidTag(string tag) => VoidTags.Contains(tag);

    public static string GetAttribute(string attributes, string name)
    {
        if (string.IsNullOrEmpty(attributes)) return string.Empty;
        var m = Regex.Match(attributes, name + @"\s*=\s*""([^""]*)""", RegexOptions.IgnoreCase);
        if (m.Success) return m.Groups[1].Value;
        m = Regex.Match(attributes, name + @"\s*=\s*'([^']*)'", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : string.Empty;
    }

    /// <summary>
    /// <paramref name="contentStart"/> から始まる内容に対応する終了タグ &lt;/tag&gt; を、入れ子を数えながら探す。
    /// 戻り値は終了タグの '&lt;' の位置。見つからなければ -1。
    /// </summary>
    public static int FindMatchingEnd(string html, string tag, int contentStart)
    {
        int depth = 1;
        int i = contentStart;
        string open = "<" + tag;
        string close = "</" + tag;
        while (i < html.Length)
        {
            int nextOpen = html.IndexOf(open, i, StringComparison.OrdinalIgnoreCase);
            int nextClose = html.IndexOf(close, i, StringComparison.OrdinalIgnoreCase);
            if (nextClose < 0) return -1;

            if (nextOpen >= 0 && nextOpen < nextClose)
            {
                // <tr> と <track> のような前方一致の誤判定を避ける
                int after = nextOpen + open.Length;
                char c = after < html.Length ? html[after] : '>';
                if (c == '>' || c == ' ' || c == '\t' || c == '\r' || c == '\n' || c == '/')
                {
                    depth++;
                }
                i = nextOpen + open.Length;
                continue;
            }

            depth--;
            if (depth == 0) return nextClose;
            i = nextClose + close.Length;
        }
        return -1;
    }

    /// <summary>与えられた HTML 断片の直下にある要素を順番に返す。</summary>
    public static IEnumerable<RawElement> EnumerateElements(string html)
    {
        if (string.IsNullOrEmpty(html)) yield break;
        int i = 0;
        while (i < html.Length)
        {
            int lt = html.IndexOf('<', i);
            if (lt < 0) yield break;

            if (html.AsSpan(lt).StartsWith("<!--"))
            {
                int endComment = html.IndexOf("-->", lt, StringComparison.Ordinal);
                i = endComment < 0 ? html.Length : endComment + 3;
                continue;
            }

            var m = OpenTagRegex.Match(html, lt);
            if (!m.Success || m.Index != lt)
            {
                i = lt + 1;
                continue;
            }

            string tag = m.Groups[1].Value.ToLowerInvariant();
            string attrs = m.Groups[2].Value;
            bool selfClosing = m.Groups[3].Value == "/";
            int contentStart = lt + m.Length;

            if (selfClosing || IsVoidTag(tag))
            {
                yield return new RawElement(tag, attrs, string.Empty, lt, contentStart);
                i = contentStart;
                continue;
            }

            int endTag = FindMatchingEnd(html, tag, contentStart);
            if (endTag < 0)
            {
                yield return new RawElement(tag, attrs, html[contentStart..], lt, html.Length);
                yield break;
            }

            string inner = html[contentStart..endTag];
            int after = endTag + tag.Length + 3; // </tag>
            if (after > html.Length) after = html.Length;
            yield return new RawElement(tag, attrs, inner, lt, after);
            i = after;
        }
    }

    /// <summary>直下から指定タグの要素だけを拾う。</summary>
    public static IEnumerable<RawElement> Children(string html, params string[] tags)
    {
        var want = new HashSet<string>(tags, StringComparer.OrdinalIgnoreCase);
        foreach (var e in EnumerateElements(html))
        {
            if (want.Contains(e.Tag)) yield return e;
        }
    }

    /// <summary>入れ子を問わず、最初に見つかった指定タグの要素を返す。</summary>
    public static RawElement? FindFirst(string html, string tag)
    {
        foreach (var e in EnumerateElements(html))
        {
            if (string.Equals(e.Tag, tag, StringComparison.OrdinalIgnoreCase)) return e;
            var nested = FindFirst(e.Inner, tag);
            if (nested is not null) return nested;
        }
        return null;
    }

    /// <summary>入れ子を問わず、指定タグの要素をすべて返す（浅い順）。</summary>
    public static IEnumerable<RawElement> FindAll(string html, string tag)
    {
        foreach (var e in EnumerateElements(html))
        {
            if (string.Equals(e.Tag, tag, StringComparison.OrdinalIgnoreCase))
            {
                yield return e;
                continue; // 同じ種類の入れ子（table in table）は想定しない
            }
            foreach (var nested in FindAll(e.Inner, tag)) yield return nested;
        }
    }
}
