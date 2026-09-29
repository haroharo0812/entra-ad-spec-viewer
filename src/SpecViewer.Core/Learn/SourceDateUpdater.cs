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
    /// <param name="newTextIsHtml">
    /// true なら <paramref name="newDateText"/> をセルの中身の HTML としてそのまま入れる
    /// （<c>&lt;br&gt;</c> を残して元の書き方に合わせたいときに使う）。
    /// </param>
    public static (string Html, DateUpdateResult Result) Apply(
        string html, string sourceId, string newDateText, bool newTextIsHtml = false)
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
            var newText = newTextIsHtml ? HtmlText.StripInline(newDateText) : newDateText;
            if (string.Equals(oldText, newText, StringComparison.Ordinal))
            {
                return (html, new DateUpdateResult
                {
                    Updated = false,
                    SourceId = sourceId,
                    OldText = oldText,
                    NewText = newText,
                    Message = "すでに同じ日付です。",
                });
            }

            int cellStart = row.Index + target.Index;
            string inner = newTextIsHtml ? newDateText : System.Net.WebUtility.HtmlEncode(newDateText);
            string replacement = "<td" + target.Groups[1].Value + ">" + inner + "</td>";
            var updated = html[..cellStart] + replacement + html[(cellStart + target.Length)..];

            return (updated, new DateUpdateResult
            {
                Updated = true,
                SourceId = sourceId,
                OldText = oldText,
                NewText = newText,
                Message = $"{sourceId} の文書更新日を「{oldText}」から「{newText}」に書き換えました。",
            });
        }

        return (html, new DateUpdateResult
        {
            Updated = false,
            SourceId = sourceId,
            Message = $"{sourceId} の行が見つかりませんでした。",
        });
    }

    /// <summary>その出典の「文書更新日」セルの中身（HTML のまま）を返す。行が無ければ null。</summary>
    public static string? FindDateCellHtml(string html, string sourceId)
    {
        int dateColumn = FindDateColumn(html);
        foreach (Match row in Regex.Matches(html, @"<tr[^>]*>.*?</tr>", RegexOptions.Singleline | RegexOptions.IgnoreCase))
        {
            var cells = Regex.Matches(row.Value, @"<td([^>]*)>(.*?)</td>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
            if (cells.Count <= dateColumn) continue;
            if (!string.Equals(HtmlText.StripInline(cells[0].Groups[2].Value), sourceId, StringComparison.OrdinalIgnoreCase)) continue;
            return cells[dateColumn].Groups[2].Value;
        }
        return null;
    }

    /// <summary>Learn の日付を、その成果物の書き方のまま反映する。</summary>
    public static (string Html, DateUpdateResult Result) Apply(string html, string sourceId, DateOnly msDate, DateOnly? updatedAt)
    {
        var cell = FindDateCellHtml(html, sourceId);
        if (cell is null)
        {
            return (html, new DateUpdateResult { SourceId = sourceId, Message = $"{sourceId} の行が見つかりませんでした。" });
        }
        return Apply(html, sourceId, FormatLike(cell, msDate, updatedAt), newTextIsHtml: true);
    }

    /// <summary>ファイルを書き換える。変更がある場合だけ .bak を作る。</summary>
    public static DateUpdateResult ApplyToFile(string path, string sourceId, string newDateText, bool newTextIsHtml = false)
    {
        var html = File.ReadAllText(path);
        var (updated, result) = Apply(html, sourceId, newDateText, newTextIsHtml);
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

    /// <summary>
    /// 元のセルと同じ書き方で新しい日付セルを組み立てる。成果物ごとに
    /// 「2024-12-19&lt;br&gt;（更新 2026-08-31）」「2026-06-23&lt;br&gt;(2026-08-14)」
    /// 「2026-08-11／2026-09-09」「2026-05-28」と流儀が違うため、書き換えた行だけ
    /// 見た目が変わらないように元の区切りと改行を引き継ぐ。
    /// </summary>
    public static string FormatLike(string oldCellHtml, DateOnly msDate, DateOnly? updatedAt)
    {
        string primary = msDate.ToString("yyyy-MM-dd");
        bool hadSecond = Regex.Matches(oldCellHtml, @"\d{4}-\d{2}-\d{2}").Count >= 2;
        if (updatedAt is null || updatedAt <= msDate || !hadSecond) return primary;

        string second = updatedAt.Value.ToString("yyyy-MM-dd");
        string br = Regex.IsMatch(oldCellHtml, @"<br\s*/?>", RegexOptions.IgnoreCase) ? "<br>" : string.Empty;

        if (oldCellHtml.Contains("（更新")) return $"{primary}{br}（更新 {second}）";
        if (oldCellHtml.Contains("(")) return $"{primary}{br}({second})";
        if (oldCellHtml.Contains("／")) return $"{primary}／{second}";
        return $"{primary}{br}（更新 {second}）";
    }

    /// <summary>
    /// 出典表の見出し行から「文書更新日」列の位置を求める（見つからなければ 3 列目）。
    ///
    /// 注意が 2 つある。
    /// ・文書の冒頭には「作成日／収録出典」のようなメタ情報の表があり、最初に見つかる見出し行は
    ///   そちらなので、**URL 列を持つ見出し行**＝出典表の見出しを選ぶ。
    /// ・列の並び順ではなくキーワードの並び順で探す。Power Platform 版は「発行者・サイト」が
    ///   「文書更新日」より左にあるため、列順だと発行元の列を書き換えてしまう。
    ///   照合語を「発行」ではなく「発行日」にしているのも同じ理由（Oracle 版の「発行元」に当たる）。
    /// </summary>
    public static int FindDateColumn(string html)
    {
        foreach (Match headerRow in Regex.Matches(html, @"<tr[^>]*>\s*<th.*?</tr>", RegexOptions.Singleline | RegexOptions.IgnoreCase))
        {
            var headers = Regex.Matches(headerRow.Value, @"<th[^>]*>(.*?)</th>", RegexOptions.Singleline | RegexOptions.IgnoreCase)
                .Select(m => HtmlText.StripInline(m.Groups[1].Value)).ToList();
            if (!headers.Any(h => h.Contains("URL", StringComparison.OrdinalIgnoreCase) || h.Contains("リンク"))) continue;

            foreach (var keyword in new[] { "更新日", "発行日", "日付" })
            {
                for (int i = 0; i < headers.Count; i++)
                {
                    if (headers[i].Contains(keyword)) return i;
                }
            }
            return 2;
        }
        return 2;
    }
}
