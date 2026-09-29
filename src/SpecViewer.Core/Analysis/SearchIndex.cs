using SpecViewer.Core.Model;

namespace SpecViewer.Core.Analysis;

public enum HitKind
{
    Chapter,
    Parameter,
    Source,
}

public sealed class SearchHit
{
    public HitKind Kind { get; init; }
    public string Location { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string Snippet { get; init; } = string.Empty;
    /// <summary>ジャンプ先のキー（章アンカー／パラメータ ID／出典 ID）。</summary>
    public string Key { get; init; } = string.Empty;

    public string KindLabel => Kind switch
    {
        HitKind.Chapter => "技術仕様書",
        HitKind.Parameter => "パラメータ",
        HitKind.Source => "出典",
        _ => string.Empty,
    };
}

/// <summary>3 文書を横断して検索する。空白区切りは AND 条件。</summary>
public sealed class SearchIndex
{
    private readonly List<(HitKind Kind, string Location, string Title, string Key, string Text)> _entries = new();

    public int EntryCount => _entries.Count;

    public static SearchIndex Build(SpecSet set)
    {
        var index = new SearchIndex();

        if (set.Spec is not null)
        {
            foreach (var ch in set.Spec.Chapters)
            {
                index._entries.Add((HitKind.Chapter, ch.Title, ch.Title, ch.Anchor, ch.SearchText));
            }
        }
        if (set.Parameters is not null)
        {
            foreach (var row in set.Parameters.Rows)
            {
                string title = row.Cells.Count > 1 ? row.Cells[1] : row.Id;
                index._entries.Add((HitKind.Parameter, $"{row.Id}（{row.GroupLabel}）", title, row.Id, row.SearchText));
            }
        }
        if (set.Sources is not null)
        {
            foreach (var s in set.Sources.Entries)
            {
                index._entries.Add((HitKind.Source, s.Id, s.Title, s.Id, s.SearchText));
            }
        }
        return index;
    }

    public static string[] SplitTerms(string query) =>
        (query ?? string.Empty)
            .Replace('　', ' ')
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public List<SearchHit> Search(string query, int maxHits = 500)
    {
        var terms = SplitTerms(query);
        var hits = new List<SearchHit>();
        if (terms.Length == 0) return hits;

        foreach (var e in _entries)
        {
            bool all = true;
            foreach (var t in terms)
            {
                if (e.Text.IndexOf(t, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    all = false;
                    break;
                }
            }
            if (!all) continue;

            hits.Add(new SearchHit
            {
                Kind = e.Kind,
                Location = e.Location,
                Title = e.Title,
                Key = e.Key,
                Snippet = MakeSnippet(e.Text, terms[0]),
            });
            if (hits.Count >= maxHits) break;
        }
        return hits;
    }

    public static string MakeSnippet(string text, string term, int width = 70)
    {
        var flat = text.Replace("\n", " ").Replace("\r", " ");
        int at = flat.IndexOf(term, StringComparison.OrdinalIgnoreCase);
        if (at < 0) return flat.Length <= width * 2 ? flat : flat[..(width * 2)] + "…";

        int start = Math.Max(0, at - width / 2);
        int len = Math.Min(flat.Length - start, width * 2);
        var s = flat.Substring(start, len);
        if (start > 0) s = "…" + s;
        if (start + len < flat.Length) s += "…";
        return s;
    }
}
