namespace SpecViewer.Core.Learn;

public sealed class DiffLine
{
    public DiffLine(char mark, string text)
    {
        Mark = mark;
        Text = text;
    }

    /// <summary>'+' 追加 / '-' 削除</summary>
    public char Mark { get; }
    public string Text { get; }
    public override string ToString() => Mark + " " + Text;
}

public sealed class DiffSummary
{
    public int Added { get; set; }
    public int Removed { get; set; }
    public List<DiffLine> Lines { get; } = new();
    public bool Truncated { get; set; }
    public bool HasChanges => Added > 0 || Removed > 0;

    public string ShortText => HasChanges ? $"+{Added} / -{Removed}" : "変更なし";
}

/// <summary>行単位の差分（外部ライブラリを使わない LCS 実装）。</summary>
public static class TextDiff
{
    /// <summary>行数が多い文書でも詰まらないよう、比較する行数に上限を設ける。</summary>
    public const int MaxLines = 4000;

    public static DiffSummary Compare(string? oldText, string? newText, int maxReportedLines = 60)
    {
        var a = SplitLines(oldText);
        var b = SplitLines(newText);
        var summary = new DiffSummary();

        if (a.Length == 0 && b.Length == 0) return summary;

        if (a.Length > MaxLines || b.Length > MaxLines)
        {
            // 大きすぎる場合は集合の差でおおまかに出す
            var setA = new HashSet<string>(a, StringComparer.Ordinal);
            var setB = new HashSet<string>(b, StringComparer.Ordinal);
            foreach (var line in b)
            {
                if (!setA.Contains(line)) Add(summary, '+', line, maxReportedLines);
            }
            foreach (var line in a)
            {
                if (!setB.Contains(line)) Add(summary, '-', line, maxReportedLines);
            }
            return summary;
        }

        int[,] lcs = new int[a.Length + 1, b.Length + 1];
        for (int i = a.Length - 1; i >= 0; i--)
        {
            for (int j = b.Length - 1; j >= 0; j--)
            {
                lcs[i, j] = string.Equals(a[i], b[j], StringComparison.Ordinal)
                    ? lcs[i + 1, j + 1] + 1
                    : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);
            }
        }

        int x = 0, y = 0;
        while (x < a.Length && y < b.Length)
        {
            if (string.Equals(a[x], b[y], StringComparison.Ordinal))
            {
                x++;
                y++;
            }
            else if (lcs[x + 1, y] >= lcs[x, y + 1])
            {
                Add(summary, '-', a[x], maxReportedLines);
                x++;
            }
            else
            {
                Add(summary, '+', b[y], maxReportedLines);
                y++;
            }
        }
        while (x < a.Length) Add(summary, '-', a[x++], maxReportedLines);
        while (y < b.Length) Add(summary, '+', b[y++], maxReportedLines);

        return summary;
    }

    private static void Add(DiffSummary summary, char mark, string line, int max)
    {
        if (mark == '+') summary.Added++;
        else summary.Removed++;

        if (summary.Lines.Count < max) summary.Lines.Add(new DiffLine(mark, line));
        else summary.Truncated = true;
    }

    private static string[] SplitLines(string? text)
    {
        if (string.IsNullOrEmpty(text)) return Array.Empty<string>();
        return text.Replace("\r\n", "\n").Replace('\r', '\n')
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Trim())
            .Where(l => l.Length > 0)
            .ToArray();
    }
}
