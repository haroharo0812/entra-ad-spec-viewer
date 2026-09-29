using SpecViewer.Core.Html;

namespace SpecViewer.Core.Model;

public enum BlockKind
{
    Paragraph,
    Heading,
    Bullet,
    Numbered,
    Table,
    Note,
    Warning,
    Caption,
    Tagline,
}

/// <summary>章の中の 1 ブロック。</summary>
public sealed class DocBlock
{
    public DocBlock(BlockKind kind, IReadOnlyList<InlineRun>? runs = null, DocTable? table = null, int level = 0)
    {
        Kind = kind;
        Runs = runs ?? Array.Empty<InlineRun>();
        Table = table;
        Level = level;
    }

    public BlockKind Kind { get; }
    public IReadOnlyList<InlineRun> Runs { get; }
    public DocTable? Table { get; }
    /// <summary>見出しの階層（3 = h3）。</summary>
    public int Level { get; }
    /// <summary>注記ボックスの中身（Note/Warning のとき）。</summary>
    public List<DocBlock> Children { get; } = new();

    public string Text => Table is not null ? Table.ToPlainText() : HtmlText.RunsToText(Runs);

    public string SearchText
    {
        get
        {
            if (Table is not null) return Table.ToPlainText();
            var self = HtmlText.RunsToText(Runs);
            if (Children.Count == 0) return self;
            return self + "\n" + string.Join("\n", Children.Select(c => c.SearchText));
        }
    }
}

/// <summary>表（見出し行＋データ行）。</summary>
public sealed class DocTable
{
    public List<string> Headers { get; } = new();
    public List<DocTableRow> Rows { get; } = new();
    public string Caption { get; set; } = string.Empty;

    public int ColumnCount => Headers.Count > 0
        ? Headers.Count
        : (Rows.Count > 0 ? Rows.Max(r => r.Cells.Count) : 0);

    public string ToPlainText()
    {
        var lines = new List<string>();
        if (Caption.Length > 0) lines.Add(Caption);
        if (Headers.Count > 0) lines.Add(string.Join(" | ", Headers));
        foreach (var r in Rows) lines.Add(string.Join(" | ", r.Cells.Select(c => c.Text)));
        return string.Join("\n", lines);
    }
}

public sealed class DocTableRow
{
    public List<DocCell> Cells { get; } = new();
    /// <summary>区分見出し行（colspan で 1 セルだけの行）。</summary>
    public bool IsGroupHeader { get; set; }
}

public sealed class DocCell
{
    public DocCell(string text, IReadOnlyList<string>? tags = null, IReadOnlyList<string>? links = null)
    {
        Text = text;
        Tags = tags ?? Array.Empty<string>();
        Links = links ?? Array.Empty<string>();
    }

    public string Text { get; }
    public IReadOnlyList<string> Tags { get; }
    public IReadOnlyList<string> Links { get; }

    public override string ToString() => Text;
}

/// <summary>章（h2 単位）。</summary>
public sealed class DocChapter
{
    public string Anchor { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public List<DocBlock> Blocks { get; } = new();

    /// <summary>章内の h3 見出し（目次のぶら下がり用）。</summary>
    public IEnumerable<string> Sections =>
        Blocks.Where(b => b.Kind == BlockKind.Heading).Select(b => b.Text);

    public string SearchText => Title + "\n" + string.Join("\n", Blocks.Select(b => b.SearchText));
}

/// <summary>1 つの HTML 文書（技術仕様書・出典一覧表など）。</summary>
public sealed class SpecDocument
{
    public string FilePath { get; set; } = string.Empty;
    public string FileName => Path.GetFileName(FilePath);
    public string Title { get; set; } = string.Empty;
    public List<KeyValuePair<string, string>> Meta { get; } = new();
    public List<DocChapter> Chapters { get; } = new();

    public int TableCount => Chapters.Sum(c => c.Blocks.Count(b => b.Kind == BlockKind.Table));
    public int BlockCount => Chapters.Sum(c => c.Blocks.Count);

    public IEnumerable<DocTable> AllTables =>
        Chapters.SelectMany(c => c.Blocks).Where(b => b.Table is not null).Select(b => b.Table!);
}
