using System.Text.RegularExpressions;
using SpecViewer.Core.Html;

namespace SpecViewer.Core.Learn;

public sealed class DateUpdateResult
{
    public bool Updated { get; init; }
    public string SourceId { get; init; } = string.Empty;
    public string OldText { get; init; } = string.Empty;
    public string NewText { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
    public string? BackupPath { get; init; }
}

/// <summary>
/// 出典一覧表（03_*.html）の「文書更新日」セルだけを書き換える。
/// 本文やパラメータの値は人の判断が要るので触らない。書き換える前に必ずバックアップを作る。
/// </summary>
public static class SourceDateUpdater
{
    /// <summary>書き換え後の HTML を返す（ファイルには書かない）。</summary>
    public static (string Html, DateUpdateResult Result) Apply(string html, string sourceId, string newDateText)
    {
        int dateColumn = FindDateColumn(html);

        foreach (Match row in Regex.Matches(html, @"<tr[^>]*>.*?</tr>", RegexOptions.Singleline | RegexOptions.IgnoreCase))
        {
            var cells = Regex.Matches(row.Value, @"<td([^>]*)>(.*?)</td>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
            if (cells.Count <= dateColumn) continue;

            var idText = HtmlText.StripInline(cells[0].Groups[2].Value);
            if (!string.Equals(idText, sourceId, StringComparison.OrdinalIgnoreCase)) continue;

            var target = cells[dateColumn];
            var oldInner = target.Groups[2].Value;
            var oldText = HtmlText.StripInline(oldInner);
            if (string.Equals(oldText, newDateText, StringComparison.Ordinal))
            {
                return (html, new DateUpdateResult
                {
                    Updated = false,
                    SourceId = sourceId,
                    OldText = oldText,
                    NewText = newDateText,
                    Message = "すでに同じ日付です。",
                });
            }

            int cellStart = row.Index + target.Index;
            string replacement = "<td" + target.Groups[1].Value + ">" + System.Net.WebUtility.HtmlEncode(newDateText) + "</td>";
            var updated = html[..cellStart] + replacement + html[(cellStart + target.Length)..];

            return (updated, new DateUpdateResult
            {
                Updated = true,
                SourceId = sourceId,
                OldText = oldText,
                NewText = newDateText,
                Message = $"{sourceId} の文書更新日を「{oldText}」から「{newDateText}」に書き換えました。",
            });
        }

        return (html, new DateUpdateResult
        {
            Updated = false,
            SourceId = sourceId,
            Message = $"{sourceId} の行が見つかりませんでした。",
        });
    }

    /// <summary>ファイルを書き換える。変更がある場合だけ .bak を作る。</summary>
    public static DateUpdateResult ApplyToFile(string path, string sourceId, string newDateText)
    {
        var html = File.ReadAllText(path);
        var (updated, result) = Apply(html, sourceId, newDateText);
        if (!result.Updated) return result;

        var backup = path + ".bak_" + DateTime.Now.ToString("yyyyMMddHHmmss");
        File.Copy(path, backup, overwrite: false);
        File.WriteAllText(path, updated);

        return new DateUpdateResult
        {
            Updated = true,
            SourceId = result.SourceId,
            OldText = result.OldText,
            NewText = result.NewText,
            Message = result.Message + $"（バックアップ: {Path.GetFileName(backup)}）",
            BackupPath = backup,
        };
    }

    /// <summary>見出し行から「文書更新日」列の位置を求める（見つからなければ 3 列目）。</summary>
    public static int FindDateColumn(string html)
    {
        var headerRow = Regex.Match(html, @"<tr[^>]*>\s*<th.*?</tr>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        if (!headerRow.Success) return 2;

        var headers = Regex.Matches(headerRow.Value, @"<th[^>]*>(.*?)</th>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        for (int i = 0; i < headers.Count; i++)
        {
            var text = HtmlText.StripInline(headers[i].Groups[1].Value);
            if (text.Contains("更新日") || text.Contains("発行")) return i;
        }
        return 2;
    }
}
