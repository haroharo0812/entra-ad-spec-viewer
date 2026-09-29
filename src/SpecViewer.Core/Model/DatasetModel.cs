namespace SpecViewer.Core.Model;

/// <summary>パラメータ 1 行。列構成は文書ごとに異なるため配列で保持する。</summary>
public sealed class ParameterRow
{
    public string GroupCode { get; set; } = string.Empty;
    public string GroupLabel { get; set; } = string.Empty;
    public List<string> Cells { get; } = new();
    public List<string> Tags { get; } = new();

    public string Id => Cells.Count > 0 ? Cells[0] : string.Empty;
    public bool IsUnconfirmed => Tags.Any(t => t.Contains("未確認"));
    public bool IsFixed => Tags.Any(t => t.Contains("変更不可"));

    public string Cell(int index) => index >= 0 && index < Cells.Count ? Cells[index] : string.Empty;
    public string SearchText => string.Join(" ", Cells) + " " + GroupLabel + " " + string.Join(" ", Tags);
}

/// <summary>パラメータシート（02_*.html）。</summary>
public sealed class ParameterSheet
{
    public string FilePath { get; set; } = string.Empty;
    public string FileName => Path.GetFileName(FilePath);
    public string Title { get; set; } = string.Empty;
    public List<KeyValuePair<string, string>> Meta { get; } = new();
    public List<string> Columns { get; } = new();
    public List<ParameterRow> Rows { get; } = new();
    public List<ParameterGroup> Groups { get; } = new();

    public int UnconfirmedCount => Rows.Count(r => r.IsUnconfirmed);
    public int FixedCount => Rows.Count(r => r.IsFixed);

    /// <summary>出典 ID 列の位置（見つからなければ -1）。</summary>
    public int SourceColumnIndex
    {
        get
        {
            for (int i = 0; i < Columns.Count; i++)
            {
                if (Columns[i].Contains("出典")) return i;
            }
            return -1;
        }
    }
}

public sealed class ParameterGroup
{
    public string Code { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public int Count { get; set; }
    public override string ToString() => Code.Length > 0 ? $"{Code}｜{Label}（{Count}）" : Label;
}

/// <summary>出典 1 件。</summary>
public sealed class SourceEntry
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Updated { get; set; } = string.Empty;
    public string Method { get; set; } = string.Empty;
    public string Note { get; set; } = string.Empty;
    public List<string> Urls { get; } = new();

    public string PrimaryUrl => Urls.Count > 0 ? Urls[0] : string.Empty;
    public string SearchText => $"{Id} {Title} {Updated} {Method} {Note} {string.Join(" ", Urls)}";
}

/// <summary>出典一覧表（03_*.html）。</summary>
public sealed class SourceList
{
    public string FilePath { get; set; } = string.Empty;
    public string FileName => Path.GetFileName(FilePath);
    public string Title { get; set; } = string.Empty;
    public List<SourceEntry> Entries { get; } = new();
    /// <summary>出典表以外の説明（採用方針・更新手順など）。</summary>
    public SpecDocument? Narrative { get; set; }

    public SourceEntry? Find(string id) =>
        Entries.FirstOrDefault(e => string.Equals(e.Id, id, StringComparison.OrdinalIgnoreCase));
}

/// <summary>技術仕様書・パラメータシート・出典一覧表の 3 点セット。</summary>
public sealed class SpecSet
{
    public string Name { get; set; } = string.Empty;
    public string FolderPath { get; set; } = string.Empty;
    public string? SpecPath { get; set; }
    public string? ParameterPath { get; set; }
    public string? SourcePath { get; set; }

    public SpecDocument? Spec { get; set; }
    public ParameterSheet? Parameters { get; set; }
    public SourceList? Sources { get; set; }

    public bool IsLoaded => Spec is not null || Parameters is not null || Sources is not null;
    public override string ToString() => Name;
}

/// <summary>1 フォルダ（調査結果 1 案件）。</summary>
public sealed class SpecFolder
{
    public string Path { get; set; } = string.Empty;
    public string FolderName => System.IO.Path.GetFileName(Path.TrimEnd(System.IO.Path.DirectorySeparatorChar));
    public string DisplayName { get; set; } = string.Empty;
    public List<SpecSet> Sets { get; } = new();
    public override string ToString() => DisplayName.Length > 0 ? DisplayName : FolderName;
}
