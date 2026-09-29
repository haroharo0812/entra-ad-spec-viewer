using System.Text.RegularExpressions;
using SpecViewer.Core.Model;

namespace SpecViewer.Core.Learn;

/// <summary>取得の進み具合を画面に伝えるための通知。</summary>
public sealed class UpdateProgress
{
    public int Done { get; init; }
    public int Total { get; init; }
    public string SourceId { get; init; } = string.Empty;
    public UpdateCheckResult? Result { get; init; }
}

/// <summary>
/// 出典一覧表に書かれた更新日と、Microsoft Learn の現在の更新日・本文を突き合わせる。
/// 成果物そのものは書き換えない（判断が要るため）。差分を示すところまでを担当する。
/// </summary>
public sealed class UpdateChecker
{
    private readonly LearnPageFetcher _fetcher;
    private readonly SnapshotStore _store;

    public UpdateChecker(LearnPageFetcher fetcher, SnapshotStore store)
    {
        _fetcher = fetcher;
        _store = store;
    }

    /// <summary>取得せずに、保存済みスナップショットだけで一覧を組み立てる。</summary>
    public List<UpdateCheckResult> BuildFromStore(SpecSet set)
    {
        var results = new List<UpdateCheckResult>();
        if (set.Sources is null) return results;

        foreach (var entry in set.Sources.Entries)
        {
            var result = NewResult(set, entry);
            var file = _store.Load(entry.Id);
            if (file.Latest is not null)
            {
                Apply(result, file.Latest, file.Previous);
            }
            results.Add(result);
        }
        return results;
    }

    /// <summary>Learn から取得して突き合わせる。<paramref name="onlyIds"/> を指定するとその出典だけ。</summary>
    public async Task<List<UpdateCheckResult>> CheckAsync(
        SpecSet set,
        IReadOnlyCollection<string>? onlyIds = null,
        int delayMilliseconds = 400,
        IProgress<UpdateProgress>? progress = null,
        CancellationToken token = default)
    {
        var results = BuildFromStore(set);
        var targets = results
            .Where(r => onlyIds is null || onlyIds.Contains(r.SourceId))
            .Where(r => r.Url.Length > 0)
            .ToList();

        int done = 0;
        foreach (var result in targets)
        {
            token.ThrowIfCancellationRequested();

            var page = await _fetcher.FetchAsync(result.Url, token).ConfigureAwait(false);
            var snapshot = SourceSnapshot.From(result.SourceId, page);
            var previousLatest = _store.Load(result.SourceId).Latest;
            _store.Save(snapshot);
            Apply(result, snapshot, previousLatest);

            done++;
            progress?.Report(new UpdateProgress
            {
                Done = done,
                Total = targets.Count,
                SourceId = result.SourceId,
                Result = result,
            });

            if (delayMilliseconds > 0 && done < targets.Count)
            {
                await Task.Delay(delayMilliseconds, token).ConfigureAwait(false);
            }
        }
        return results;
    }

    private UpdateCheckResult NewResult(SpecSet set, SourceEntry entry)
    {
        var result = new UpdateCheckResult
        {
            SourceId = entry.Id,
            Title = entry.Title,
            Url = entry.PrimaryUrl,
            RecordedText = entry.Updated,
            RecordedDate = ParseRecorded(entry.Updated),
            RecordedPrimaryDate = ParseRecordedPrimary(entry.Updated),
        };

        if (set.Parameters is not null)
        {
            int col = set.Parameters.SourceColumnIndex;
            if (col >= 0)
            {
                foreach (var row in set.Parameters.Rows)
                {
                    var ids = row.Cell(col).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    if (ids.Any(id => string.Equals(id, entry.Id, StringComparison.OrdinalIgnoreCase)))
                    {
                        result.AffectedParameters.Add(row.Id);
                    }
                }
            }
        }
        return result;
    }

    /// <summary>「2026-07-29（更新 2026-08-04）」「参照日 2026-09-19」「—」などから最も新しい日付を取り出す。</summary>
    public static DateOnly? ParseRecorded(string? text)
    {
        var dates = ParseRecordedDates(text);
        return dates.Count > 0 ? dates[^1] : null;
    }

    /// <summary>
    /// 記載のうち最初の日付を返す。出典一覧表は「記事の日付（更新 再発行日）」の順で書いているので、
    /// これが Learn の ms.date に対応する。
    /// </summary>
    public static DateOnly? ParseRecordedPrimary(string? text)
    {
        var dates = ParseRecordedDates(text);
        return dates.Count > 0 ? dates[0] : null;
    }

    private static List<DateOnly> ParseRecordedDates(string? text)
    {
        var list = new List<DateOnly>();
        if (string.IsNullOrWhiteSpace(text)) return list;
        foreach (Match m in Regex.Matches(text, @"(\d{4})[-/年](\d{1,2})[-/月](\d{1,2})"))
        {
            var d = LearnPageFetcher.ParseDate($"{m.Groups[1].Value}-{m.Groups[2].Value}-{m.Groups[3].Value}");
            if (d is not null) list.Add(d.Value);
        }
        list.Sort();
        return list;
    }

    private static void Apply(UpdateCheckResult result, SourceSnapshot latest, SourceSnapshot? previous)
    {
        result.HttpStatus = latest.HttpStatus;
        result.FetchedAt = latest.FetchedAt;
        result.PreviousFetchedAt = previous?.FetchedAt;
        result.LearnTitle = latest.Title;
        result.LearnMsDate = LearnPageFetcher.ParseDate(latest.MsDate);
        result.LearnUpdatedAt = LearnPageFetcher.ParseDate(latest.UpdatedAt);

        if (latest.Error is not null)
        {
            result.Status = UpdateStatus.Failed;
            result.Note = latest.Error;
            return;
        }

        if (previous is not null && previous.ContentHash.Length > 0 && latest.ContentHash.Length > 0)
        {
            result.Diff = TextDiff.Compare(previous.ContentText, latest.ContentText);
        }

        if (result.Title.Length > 0 && latest.Title.Length > 0)
        {
            var recorded = Normalize(result.Title);
            var actual = Normalize(latest.Title);
            result.TitleChanged = !actual.Contains(recorded, StringComparison.OrdinalIgnoreCase)
                                  && !recorded.Contains(actual, StringComparison.OrdinalIgnoreCase);
        }

        // 記事の日付（ms.date）どうしで比べる。updated_at はページの再発行でも動くため、
        // これを基準にすると内容が変わっていないページまで「更新あり」になってしまう。
        var recordedPrimary = result.RecordedPrimaryDate;
        var learnDate = result.LearnMsDate ?? result.LearnUpdatedAt;

        if (recordedPrimary is null || learnDate is null)
        {
            result.Status = UpdateStatus.Unknown;
            result.Note = recordedPrimary is null
                ? "成果物に日付の記載がないため比較できない"
                : "Learn 側の日付を取得できなかった";
            return;
        }

        if (learnDate > recordedPrimary)
        {
            result.Status = UpdateStatus.Outdated;
            result.Note = $"記事の日付が {(learnDate.Value.DayNumber - recordedPrimary.Value.DayNumber)} 日新しい";
            return;
        }

        if (result.Diff is not null && result.Diff.HasChanges)
        {
            result.Status = UpdateStatus.ContentChanged;
            result.Note = $"記事の日付は同じだが本文が変わっている（{result.Diff.ShortText}）";
            return;
        }

        result.Status = UpdateStatus.UpToDate;

        var notes = new List<string>();
        if (result.TitleChanged) notes.Add("ページ名が変わっている");
        if (result.LearnUpdatedAt is not null && result.RecordedDate is not null && result.LearnUpdatedAt > result.RecordedDate)
        {
            notes.Add($"ページ再発行あり（{result.LearnUpdatedAt:yyyy-MM-dd}）。記事の日付は変わっていない");
        }
        result.Note = string.Join("／", notes);
    }

    private static string Normalize(string s) =>
        Regex.Replace(s, @"\s*[-–—|｜]\s*Microsoft.*$", string.Empty, RegexOptions.IgnoreCase).Trim();
}
