using System.Text;
using SpecViewer.Core.Model;

namespace SpecViewer.Core.Export;

/// <summary>Excel でそのまま開ける CSV（UTF-8 BOM 付き・CRLF）を書き出す。</summary>
public static class CsvWriter
{
    public static string Escape(string? value)
    {
        var v = value ?? string.Empty;
        bool needQuote = v.Contains('"') || v.Contains(',') || v.Contains('\n') || v.Contains('\r');
        v = v.Replace("\"", "\"\"");
        return needQuote ? "\"" + v + "\"" : v;
    }

    public static string BuildCsv(IEnumerable<string> headers, IEnumerable<IEnumerable<string>> rows)
    {
        var sb = new StringBuilder();
        sb.Append(string.Join(",", headers.Select(Escape))).Append("\r\n");
        foreach (var row in rows)
        {
            sb.Append(string.Join(",", row.Select(Escape))).Append("\r\n");
        }
        return sb.ToString();
    }

    public static void Write(string path, IEnumerable<string> headers, IEnumerable<IEnumerable<string>> rows)
    {
        File.WriteAllText(path, BuildCsv(headers, rows), new UTF8Encoding(true));
    }

    public static string BuildParameterCsv(ParameterSheet sheet, IEnumerable<ParameterRow> rows)
    {
        var headers = new List<string> { "区分コード", "区分名" };
        headers.AddRange(sheet.Columns);
        headers.Add("バッジ");

        var data = rows.Select(r =>
        {
            var cells = new List<string> { r.GroupCode, r.GroupLabel };
            for (int i = 0; i < sheet.Columns.Count; i++) cells.Add(r.Cell(i));
            cells.Add(string.Join(" ", r.Tags));
            return (IEnumerable<string>)cells;
        });

        return BuildCsv(headers, data);
    }

    public static string BuildSourceCsv(IEnumerable<SourceEntry> entries)
    {
        var headers = new[] { "出典ID", "原題", "文書更新日", "取得方法", "URL", "主な参照箇所" };
        var rows = entries.Select(e => (IEnumerable<string>)new[]
        {
            e.Id, e.Title, e.Updated, e.Method, string.Join(" / ", e.Urls), e.Note,
        });
        return BuildCsv(headers, rows);
    }
}
