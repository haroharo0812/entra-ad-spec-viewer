using System.Globalization;
using System.Text.RegularExpressions;
using SpecViewer.Core.Model;

namespace SpecViewer.Core.Analysis;

/// <summary>文書中の日付を拾って、期日管理用の一覧にする。</summary>
public sealed class DeadlineItem
{
    public DateOnly Date { get; init; }
    public string Where { get; init; } = string.Empty;
    public string Text { get; init; } = string.Empty;
    public string Key { get; init; } = string.Empty;
    public HitKind Kind { get; init; }

    public int DaysFrom(DateOnly today) => Date.DayNumber - today.DayNumber;

    public string StatusLabel(DateOnly today)
    {
        int d = DaysFrom(today);
        if (d < 0) return $"経過（{-d} 日前）";
        if (d == 0) return "本日";
        return $"あと {d} 日";
    }
}

public static class DeadlineScanner
{
    private static readonly Regex IsoDate = new(@"(20\d{2})-(\d{1,2})-(\d{1,2})", RegexOptions.Compiled);
    private static readonly Regex JpDate = new(@"(20\d{2})\s*年\s*(\d{1,2})\s*月\s*(\d{1,2})\s*日", RegexOptions.Compiled);

    /// <summary>日付を含む記述を収集する（同じ日付＋同じ文はまとめる）。</summary>
    public static List<DeadlineItem> Scan(SpecSet set)
    {
        var items = new List<DeadlineItem>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        if (set.Spec is not null)
        {
            foreach (var ch in set.Spec.Chapters)
            {
                foreach (var block in Flatten(ch.Blocks))
                {
                    if (block.Table is not null)
                    {
                        // 表は行ごとに 1 件とする（「期日」セルだけを拾うと文脈が失われるため）
                        foreach (var row in block.Table.Rows)
                        {
                            var text = string.Join(" / ", row.Cells.Select(c => c.Text).Where(t => t.Length > 0));
                            AddFrom(text, ch.Title, ch.Anchor, HitKind.Chapter, items, seen);
                        }
                        continue;
                    }
                    foreach (var line in SplitLines(block.Text))
                    {
                        AddFrom(line, ch.Title, ch.Anchor, HitKind.Chapter, items, seen);
                    }
                }
            }
        }

        if (set.Parameters is not null)
        {
            foreach (var row in set.Parameters.Rows)
            {
                string where = $"{row.Id}　{(row.Cells.Count > 1 ? row.Cells[1] : string.Empty)}";
                foreach (var cell in row.Cells.Skip(2))
                {
                    AddFrom(cell, where, row.Id, HitKind.Parameter, items, seen);
                }
            }
        }

        items.Sort((a, b) => a.Date.CompareTo(b.Date));
        return items;
    }

    private static IEnumerable<DocBlock> Flatten(IEnumerable<DocBlock> blocks)
    {
        foreach (var b in blocks)
        {
            yield return b;
            foreach (var c in Flatten(b.Children)) yield return c;
        }
    }

    private static IEnumerable<string> SplitLines(string text)
    {
        foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            // 表の行は "|" 区切りなのでセル単位に割る
            if (line.Contains('|'))
            {
                foreach (var cell in line.Split('|', StringSplitOptions.RemoveEmptyEntries))
                {
                    yield return cell.Trim();
                }
            }
            else
            {
                yield return line.Trim();
            }
        }
    }

    private static void AddFrom(string text, string where, string key, HitKind kind, List<DeadlineItem> items, HashSet<string> seen)
    {
        if (string.IsNullOrWhiteSpace(text)) return;

        foreach (Match m in IsoDate.Matches(text))
        {
            TryAdd(m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value, text, where, key, kind, items, seen);
        }
        foreach (Match m in JpDate.Matches(text))
        {
            TryAdd(m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value, text, where, key, kind, items, seen);
        }
    }

    private static void TryAdd(string y, string mo, string d, string text, string where, string key, HitKind kind,
        List<DeadlineItem> items, HashSet<string> seen)
    {
        if (!int.TryParse(y, NumberStyles.Integer, CultureInfo.InvariantCulture, out int year)) return;
        if (!int.TryParse(mo, NumberStyles.Integer, CultureInfo.InvariantCulture, out int month)) return;
        if (!int.TryParse(d, NumberStyles.Integer, CultureInfo.InvariantCulture, out int day)) return;
        if (month is < 1 or > 12 || day is < 1 or > 31) return;

        DateOnly date;
        try
        {
            date = new DateOnly(year, month, day);
        }
        catch (ArgumentOutOfRangeException)
        {
            return;
        }

        var trimmed = text.Trim();
        // 日付しか書かれていない断片（表の日付セル単体など）は文脈が無いので採らない
        if (trimmed.Length <= 12) return;
        if (trimmed.Length > 220) trimmed = trimmed[..220] + "…";

        var sig = date.ToString("yyyy-MM-dd") + "|" + trimmed;
        if (!seen.Add(sig)) return;

        items.Add(new DeadlineItem
        {
            Date = date,
            Where = where,
            Text = trimmed,
            Key = key,
            Kind = kind,
        });
    }
}
