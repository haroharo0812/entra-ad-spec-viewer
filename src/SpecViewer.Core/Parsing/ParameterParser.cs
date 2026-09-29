using System.Text.RegularExpressions;
using SpecViewer.Core.Model;

namespace SpecViewer.Core.Parsing;

/// <summary>
/// パラメータシート（02_*.html）を表形式のモデルに変換する。
/// 「1 枚の大きな表＋区分行」の成果物と、「区分ごとに表を分けた」成果物の両方に対応する。
/// 列構成は HTML の見出し行から読み取るので、列が違う成果物でもそのまま表示できる。
/// </summary>
public static class ParameterParser
{
    public static ParameterSheet ParseFile(string path)
    {
        var sheet = Parse(File.ReadAllText(path));
        sheet.FilePath = path;
        return sheet;
    }

    public static ParameterSheet Parse(string html)
    {
        var doc = SpecParser.Parse(html);
        var sheet = new ParameterSheet { Title = doc.Title };
        sheet.Meta.AddRange(doc.Meta);

        // 見出し（章／節）と表の対応を、文書の並び順のまま集める
        var candidates = new List<(string Group, DocTable Table)>();
        foreach (var chapter in doc.Chapters)
        {
            string heading = chapter.Title;
            foreach (var block in chapter.Blocks)
            {
                if (block.Kind == BlockKind.Heading)
                {
                    heading = block.Text;
                }
                else if (block.Table is not null && block.Table.Rows.Count > 0)
                {
                    candidates.Add((heading, block.Table));
                }
            }
        }
        if (candidates.Count == 0) return sheet;

        // 同じ列構成の表をひとまとまりとみなし、いちばん行数の多い組を本体にする
        var best = candidates
            .GroupBy(c => string.Join("\u0001", c.Table.Headers))
            .Where(g => g.Key.Length > 0)
            .OrderByDescending(g => g.Sum(c => c.Table.Rows.Count))
            .FirstOrDefault();
        if (best is null || best.Sum(c => c.Table.Rows.Count) < 3) return sheet;

        sheet.Columns.AddRange(best.First().Table.Headers);

        string groupCode = string.Empty;
        string groupLabel = string.Empty;
        ParameterGroup? group = null;
        bool multiTable = best.Count() > 1;

        foreach (var (headingLabel, table) in best)
        {
            if (multiTable)
            {
                // 表ごとに区分が分かれている形式：直前の見出しを区分名にする
                (groupCode, groupLabel) = SplitGroupLabel(headingLabel);
                group = new ParameterGroup { Code = groupCode, Label = groupLabel };
                sheet.Groups.Add(group);
            }

            foreach (var row in table.Rows)
            {
                if (row.IsGroupHeader)
                {
                    (groupCode, groupLabel) = SplitGroupLabel(row.Cells.Count > 0 ? row.Cells[0].Text : string.Empty);
                    group = new ParameterGroup { Code = groupCode, Label = groupLabel };
                    sheet.Groups.Add(group);
                    continue;
                }

                var item = new ParameterRow { GroupCode = groupCode, GroupLabel = groupLabel };
                foreach (var cell in row.Cells)
                {
                    item.Cells.Add(cell.Text);
                    foreach (var tag in cell.Tags)
                    {
                        if (!item.Tags.Contains(tag)) item.Tags.Add(tag);
                    }
                }

                if (item.GroupCode.Length == 0)
                {
                    var m = Regex.Match(item.Id, @"^([A-Za-z]{2,5})-\d+$");
                    if (m.Success) item.GroupCode = m.Groups[1].Value;
                }

                sheet.Rows.Add(item);
                if (group is not null) group.Count++;
            }
        }

        // 区分が取れなかった場合は ID の接頭辞でまとめる
        if (sheet.Groups.Count == 0)
        {
            foreach (var g in sheet.Rows.GroupBy(r => r.GroupCode).Where(g => g.Key.Length > 0))
            {
                sheet.Groups.Add(new ParameterGroup { Code = g.Key, Label = g.Key, Count = g.Count() });
            }
        }
        sheet.Groups.RemoveAll(g => g.Count == 0);

        return sheet;
    }

    /// <summary>「ETN｜Entra テナント・ディレクトリ基盤（26 件）」→ ("ETN", "Entra テナント・ディレクトリ基盤")</summary>
    public static (string Code, string Label) SplitGroupLabel(string label)
    {
        var text = Regex.Replace(label ?? string.Empty, @"（\s*\d+\s*件\s*）\s*$", string.Empty).Trim();
        int bar = text.IndexOf('｜');
        if (bar < 0) bar = text.IndexOf('|');
        if (bar > 0)
        {
            return (text[..bar].Trim(), text[(bar + 1)..].Trim());
        }
        var m = Regex.Match(text, @"^([A-Za-z]{2,5})\s+(.*)$");
        if (m.Success) return (m.Groups[1].Value, m.Groups[2].Value.Trim());
        return (string.Empty, text);
    }
}
