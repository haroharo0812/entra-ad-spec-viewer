namespace SpecViewer.Core.Learn;

/// <summary>Microsoft Learn のページから取得した内容。</summary>
public sealed class LearnPage
{
    public string Url { get; set; } = string.Empty;
    public string FinalUrl { get; set; } = string.Empty;
    public int HttpStatus { get; set; }
    public string? Error { get; set; }

    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    /// <summary>記事の日付（meta ms.date）。</summary>
    public DateOnly? MsDate { get; set; }
    /// <summary>実際に更新された日時（meta updated_at）。</summary>
    public DateOnly? UpdatedAt { get; set; }
    public string Service { get; set; } = string.Empty;
    public string GitUrl { get; set; } = string.Empty;

    /// <summary>本文のテキスト（差分比較用）。</summary>
    public string ContentText { get; set; } = string.Empty;
    public string ContentHash { get; set; } = string.Empty;
    public int ContentLength => ContentText.Length;

    /// <summary>PDF など、本文テキストとして読めない形式だった。</summary>
    public bool IsBinary { get; set; }

    public bool Ok => Error is null && HttpStatus is >= 200 and < 300;
}

/// <summary>1 出典分の取得記録（JSON で保存する）。</summary>
public sealed class SourceSnapshot
{
    public string SourceId { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public DateTime FetchedAt { get; set; }
    public int HttpStatus { get; set; }
    public string? Error { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string? MsDate { get; set; }
    public string? UpdatedAt { get; set; }
    public string ContentHash { get; set; } = string.Empty;
    public int ContentLength { get; set; }
    public string ContentText { get; set; } = string.Empty;

    /// <summary>PDF など、本文テキストとして読めない形式だった。</summary>
    public bool IsBinary { get; set; }

    public static SourceSnapshot From(string sourceId, LearnPage page) => new()
    {
        SourceId = sourceId,
        Url = page.Url,
        FetchedAt = DateTime.Now,
        HttpStatus = page.HttpStatus,
        Error = page.Error,
        Title = page.Title,
        Description = page.Description,
        MsDate = page.MsDate?.ToString("yyyy-MM-dd"),
        UpdatedAt = page.UpdatedAt?.ToString("yyyy-MM-dd"),
        ContentHash = page.ContentHash,
        ContentLength = page.ContentLength,
        ContentText = page.ContentText,
        IsBinary = page.IsBinary,
    };
}

/// <summary>出典 1 件分の保存ファイル（最新＋過去数件）。</summary>
public sealed class SnapshotFile
{
    public string SourceId { get; set; } = string.Empty;
    public List<SourceSnapshot> History { get; set; } = new();

    public SourceSnapshot? Latest => History.Count > 0 ? History[0] : null;
    public SourceSnapshot? Previous => History.Count > 1 ? History[1] : null;
}

public enum UpdateStatus
{
    /// <summary>まだ取得していない。</summary>
    NotChecked,
    /// <summary>成果物の記載と Learn の日付が一致している。</summary>
    UpToDate,
    /// <summary>Learn 側のほうが新しい（成果物の見直しが必要）。</summary>
    Outdated,
    /// <summary>日付は一致しているが、前回取得時から本文が変わっている。</summary>
    ContentChanged,
    /// <summary>日付を比較できなかった。</summary>
    Unknown,
    /// <summary>取得に失敗した。</summary>
    Failed,
}

/// <summary>出典 1 件の突き合わせ結果。</summary>
public sealed class UpdateCheckResult
{
    public string SourceId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    /// <summary>成果物（出典一覧表）に書かれている日付の文字列。</summary>
    public string RecordedText { get; set; } = string.Empty;
    public DateOnly? RecordedDate { get; set; }
    /// <summary>記載のうち最初の日付（Learn の ms.date に対応する記事の日付）。</summary>
    public DateOnly? RecordedPrimaryDate { get; set; }
    public DateOnly? LearnMsDate { get; set; }
    public DateOnly? LearnUpdatedAt { get; set; }
    public UpdateStatus Status { get; set; } = UpdateStatus.NotChecked;
    public string Note { get; set; } = string.Empty;
    public int HttpStatus { get; set; }
    public string? LearnTitle { get; set; }
    public bool TitleChanged { get; set; }
    public DiffSummary? Diff { get; set; }
    public DateTime? FetchedAt { get; set; }
    public DateTime? PreviousFetchedAt { get; set; }

    public string StatusLabel => Status switch
    {
        UpdateStatus.UpToDate => "最新",
        UpdateStatus.Outdated => "更新あり",
        UpdateStatus.ContentChanged => "本文変更",
        UpdateStatus.Unknown => "日付不明",
        UpdateStatus.Failed => "取得失敗",
        _ => "未取得",
    };

    /// <summary>この出典を根拠にしているパラメータ ID。</summary>
    public List<string> AffectedParameters { get; } = new();
}
