using System.Text;
using SpecViewer.Core.Export;
using SpecViewer.Core.Learn;
using SpecViewer.Core.Model;
using SpecViewer.Core.Parsing;

namespace SpecViewer.Cli;

/// <summary>
/// 画面を開かずに更新確認と日付の反映を行うための補助ツール。
/// 画面（⑥ 更新確認タブ）とまったく同じ Core のコードを呼ぶので、結果もスナップショットも共通になる。
///
///   SpecViewer.Cli check      [--root &lt;dir&gt;] [--folder &lt;名前|all&gt;] [--delay 400] [--csv out.csv] [--changed-only]
///   SpecViewer.Cli apply-date  --folder &lt;名前&gt; --source S-10 [--date "2026-09-23（更新 2026-09-24）"] [--dry-run]
/// </summary>
internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        if (args.Length == 0)
        {
            PrintUsage();
            return 1;
        }

        var options = ParseArgs(args.Skip(1).ToArray());
        string root = options.GetValueOrDefault("root") ?? ResolveRoot();

        return args[0].ToLowerInvariant() switch
        {
            "check" => await CheckAsync(root, options),
            "apply-date" => ApplyDate(root, options),
            "verify" => Verify(root, options),
            _ => Usage(),
        };
    }

    private static int Usage()
    {
        PrintUsage();
        return 1;
    }

    private static void PrintUsage()
    {
        Console.WriteLine("""
            使い方:
              SpecViewer.Cli check [--root <dir>] [--folder <名前|all>] [--delay 400] [--csv out.csv] [--changed-only]
              SpecViewer.Cli verify [--folder <名前|all>] [--csv out.csv] [--all-sources]
              SpecViewer.Cli apply-date --folder <名前|all> --source <出典ID|all> [--date <文字列>] [--dry-run]
                  --source all … 直前の check で「更新あり」になった出典をまとめて反映する
                                 （1 ファイルにつきバックアップは 1 つ）
            """);
    }

    private static Dictionary<string, string> ParseArgs(string[] args)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--", StringComparison.Ordinal)) continue;
            var key = args[i][2..];
            var value = i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal) ? args[++i] : "true";
            map[key] = value;
        }
        return map;
    }

    private static string ResolveRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "entra-ad-spec-sheets"))) return dir.FullName;
            dir = dir.Parent;
        }
        return Directory.GetCurrentDirectory();
    }

    /// <summary>画面と同じ規則でスナップショットの保存先キーを作る（規則は Core に集約）。</summary>
    private static string DatasetKey(SpecFolder folder, int setIndex) => SnapshotStore.KeyFor(folder.FolderName, setIndex);

    private static async Task<int> CheckAsync(string root, Dictionary<string, string> options)
    {
        var folders = DatasetLoader.Discover(root);
        var wanted = options.GetValueOrDefault("folder") ?? "all";
        if (!string.Equals(wanted, "all", StringComparison.OrdinalIgnoreCase))
        {
            folders = folders.Where(f => f.FolderName.Contains(wanted, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        if (folders.Count == 0)
        {
            Console.WriteLine($"対象のフォルダーが見つかりません（探索先: {root}）。");
            return 1;
        }

        int delay = int.TryParse(options.GetValueOrDefault("delay"), out int d) ? d : 400;
        bool changedOnly = options.ContainsKey("changed-only");
        var allRows = new List<(string Folder, string Set, UpdateCheckResult Result)>();

        using var fetcher = new LearnPageFetcher();

        foreach (var folder in folders)
        {
            for (int i = 0; i < folder.Sets.Count; i++)
            {
                var set = DatasetLoader.Load(folder.Sets[i]);
                if (set.Sources is null || set.Sources.Entries.Count == 0)
                {
                    Console.WriteLine($"[skip] {folder.FolderName} 第{i + 1}編: 出典一覧表がありません");
                    continue;
                }

                var store = new SnapshotStore(DatasetKey(folder, i));
                var checker = new UpdateChecker(fetcher, store);
                int total = set.Sources.Entries.Count(e => e.PrimaryUrl.Length > 0);
                Console.Write($"{folder.FolderName} 第{i + 1}編: {total} 件 …");

                var progress = new Progress<UpdateProgress>(p =>
                {
                    if (p.Done % 10 == 0) Console.Write($" {p.Done}");
                });

                var results = await checker.CheckAsync(set, null, delay, progress);
                foreach (var r in results) allRows.Add((folder.FolderName, $"第{i + 1}編", r));

                int outdated = results.Count(r => r.Status == UpdateStatus.Outdated);
                int changed = results.Count(r => r.Status == UpdateStatus.ContentChanged);
                int failed = results.Count(r => r.Status == UpdateStatus.Failed);
                int unknown = results.Count(r => r.Status == UpdateStatus.Unknown);
                int notChecked = results.Count(r => r.Status == UpdateStatus.NotChecked);
                Console.WriteLine($" 完了 → 更新あり {outdated} / 本文変更 {changed} / 日付不明 {unknown} / 未取得 {notChecked} / 失敗 {failed}");
            }
        }

        Console.WriteLine();
        Console.WriteLine("=== 要確認の出典 ===");
        var attention = allRows
            .Where(x => x.Result.Status is UpdateStatus.Outdated or UpdateStatus.ContentChanged or UpdateStatus.Failed)
            .OrderBy(x => x.Folder).ThenBy(x => x.Result.SourceId, StringComparer.Ordinal)
            .ToList();

        if (attention.Count == 0)
        {
            Console.WriteLine("（なし）");
        }
        foreach (var (folderName, setName, r) in attention)
        {
            Console.WriteLine($"{folderName,-34}{setName,-6}{r.SourceId,-7}{r.StatusLabel,-6}" +
                              $"記載 {r.RecordedText,-24} Learn {r.LearnMsDate:yyyy-MM-dd}  影響 {r.AffectedParameters.Count,3} 件  {Shorten(r.Title, 46)}");
        }

        Console.WriteLine();
        Console.WriteLine("=== フォルダー別のまとめ ===");
        foreach (var g in allRows.GroupBy(x => x.Folder + " " + x.Set))
        {
            Console.WriteLine($"{g.Key,-42}出典 {g.Count(),3} / 更新あり {g.Count(x => x.Result.Status == UpdateStatus.Outdated),2}" +
                              $" / 本文変更 {g.Count(x => x.Result.Status == UpdateStatus.ContentChanged),2}" +
                              $" / 日付不明 {g.Count(x => x.Result.Status == UpdateStatus.Unknown),2}" +
                              // 未取得（URL が無く 1 件も通信していない）を並べないと、「更新あり 0」が
                              // 「確認したうえで最新」に見えてしまう。
                              $" / 未取得 {g.Count(x => x.Result.Status == UpdateStatus.NotChecked),2}" +
                              $" / 失敗 {g.Count(x => x.Result.Status == UpdateStatus.Failed),2}");
        }

        if (options.TryGetValue("csv", out var csvPath))
        {
            var rows = allRows
                .Where(x => !changedOnly || x.Result.Status is UpdateStatus.Outdated or UpdateStatus.ContentChanged or UpdateStatus.Failed)
                .Select(x => (IEnumerable<string>)new[]
                {
                    x.Folder, x.Set, x.Result.SourceId, x.Result.Title, x.Result.RecordedText,
                    x.Result.LearnMsDate?.ToString("yyyy-MM-dd") ?? string.Empty,
                    x.Result.LearnUpdatedAt?.ToString("yyyy-MM-dd") ?? string.Empty,
                    x.Result.StatusLabel, x.Result.Note,
                    string.Join(" ", x.Result.AffectedParameters), x.Result.Url,
                });
            var csv = CsvWriter.BuildCsv(
                new[] { "フォルダー", "編", "出典ID", "原題", "成果物の記載", "Learn ms.date", "Learn updated_at", "状態", "備考", "影響パラメータ", "URL" },
                rows);
            File.WriteAllText(csvPath, csv, new UTF8Encoding(true));
            Console.WriteLine();
            Console.WriteLine($"CSV を書き出しました: {csvPath}");
        }

        return 0;
    }

    /// <summary>
    /// 「更新あり」の出典をまとめて反映する。1 ファイルにつきバックアップは 1 つだけ作る
    /// （1 件ずつ apply-date を呼ぶと .bak が出典の数だけ増えてしまう）。
    /// </summary>
    private static int ApplyOutdated(string root, Dictionary<string, string> options)
    {
        var folders = DatasetLoader.Discover(root);
        var wanted = options.GetValueOrDefault("folder") ?? "all";
        if (!string.Equals(wanted, "all", StringComparison.OrdinalIgnoreCase))
        {
            folders = folders.Where(f => f.FolderName.Contains(wanted, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        bool dryRun = options.ContainsKey("dry-run");
        int applied = 0;

        foreach (var folder in folders)
        {
            for (int i = 0; i < folder.Sets.Count; i++)
            {
                var set = DatasetLoader.Load(folder.Sets[i]);
                if (set.Sources is null || set.SourcePath is null) continue;

                var store = new SnapshotStore(DatasetKey(folder, i));
                var results = new UpdateChecker(new LearnPageFetcher(), store).BuildFromStore(set)
                    .Where(r => r.Status == UpdateStatus.Outdated)
                    .ToList();
                if (results.Count == 0) continue;

                string html = File.ReadAllText(set.SourcePath);
                var lines = new List<string>();
                foreach (var r in results)
                {
                    var ms = r.LearnMsDate;
                    if (ms is null) continue;
                    var (next, res) = SourceDateUpdater.Apply(html, r.SourceId, ms.Value, r.LearnUpdatedAt);
                    if (!res.Updated) { lines.Add($"  [skip] {r.SourceId}: {res.Message}"); continue; }
                    html = next;
                    lines.Add($"  {r.SourceId,-7}「{res.OldText}」→「{res.NewText}」  影響パラメータ {r.AffectedParameters.Count} 件");
                    applied++;
                }
                if (lines.Count == 0) continue;

                Console.WriteLine($"{folder.FolderName} 第{i + 1}編 — {Path.GetFileName(set.SourcePath)}");
                foreach (var line in lines) Console.WriteLine(line);

                if (dryRun)
                {
                    Console.WriteLine("  [dry-run] 書き込みはしていません。");
                }
                else
                {
                    var backup = set.SourcePath + ".bak_" + DateTime.Now.ToString("yyyyMMddHHmmss");
                    File.Copy(set.SourcePath, backup, overwrite: false);
                    File.WriteAllText(set.SourcePath, html);
                    Console.WriteLine($"  → 書き込みました（バックアップ: {Path.GetFileName(backup)}）");
                }
                Console.WriteLine();
            }
        }

        Console.WriteLine(dryRun ? $"[dry-run] 反映対象 {applied} 件" : $"{applied} 件を反映しました。");
        return 0;
    }

    /// <summary>
    /// 記録したパラメータの値が、取得し直した本文にまだ残っているかを見る。通信はしない
    /// （直前の check で保存したスナップショットを使う）。既定では「更新あり」だった出典だけ。
    /// </summary>
    private static int Verify(string root, Dictionary<string, string> options)
    {
        var folders = DatasetLoader.Discover(root);
        var wanted = options.GetValueOrDefault("folder") ?? "all";
        if (!string.Equals(wanted, "all", StringComparison.OrdinalIgnoreCase))
        {
            folders = folders.Where(f => f.FolderName.Contains(wanted, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        bool allSources = options.ContainsKey("all-sources");

        var rows = new List<(string Folder, UpdateCheckResult Src, ValueCheck Check)>();
        using var fetcher = new LearnPageFetcher();

        foreach (var folder in folders)
        {
            for (int i = 0; i < folder.Sets.Count; i++)
            {
                var set = DatasetLoader.Load(folder.Sets[i]);
                if (set.Sources is null || set.Parameters is null) continue;

                var store = new SnapshotStore(DatasetKey(folder, i));
                var results = new UpdateChecker(fetcher, store).BuildFromStore(set);
                foreach (var r in results)
                {
                    if (!allSources && r.Status != UpdateStatus.Outdated) continue;
                    if (r.AffectedParameters.Count == 0) continue;

                    var body = store.Load(r.SourceId).Latest?.ContentText;
                    foreach (var c in ValueVerifier.Check(set.Parameters, r.SourceId, body,
                                 otherId => store.Load(otherId).Latest?.ContentText))
                    {
                        rows.Add((folder.FolderName, r, c));
                    }
                }
            }
        }

        foreach (var g in rows.GroupBy(x => x.Folder).OrderBy(x => x.Key))
        {
            Console.WriteLine($"{g.Key,-30}対象 {g.Count(),3} / 一致 {g.Count(x => x.Check.Verdict == ValueVerdict.Match),3}" +
                              $" / 要確認 {g.Count(x => x.Check.Verdict == ValueVerdict.Miss),3}" +
                              $" / 照合語なし {g.Count(x => x.Check.Verdict == ValueVerdict.NoToken),3}" +
                              $" / 本文なし {g.Count(x => x.Check.Verdict == ValueVerdict.NoBody),3}");
        }
        Console.WriteLine();
        Console.WriteLine($"合計 {rows.Count} / 一致 {rows.Count(x => x.Check.Verdict == ValueVerdict.Match)}" +
                          $" / 要確認 {rows.Count(x => x.Check.Verdict == ValueVerdict.Miss)}" +
                          $" / 照合語なし {rows.Count(x => x.Check.Verdict == ValueVerdict.NoToken)}" +
                          $" / 本文なし {rows.Count(x => x.Check.Verdict == ValueVerdict.NoBody)}");

        if (options.TryGetValue("csv", out var csvPath))
        {
            var csv = CsvWriter.BuildCsv(
                new[] { "フォルダー", "出典ID", "出典原題", "パラメータID", "パラメータ", "既定値", "設定可能範囲・上限", "判定", "本文に無い語", "URL" },
                rows.Select(x => (IEnumerable<string>)new[]
                {
                    x.Folder, x.Src.SourceId, x.Src.Title, x.Check.ParameterId, x.Check.Name,
                    x.Check.Value, x.Check.Range, x.Check.VerdictLabel,
                    string.Join(" / ", x.Check.Missing), x.Src.Url,
                }));
            File.WriteAllText(csvPath, csv, new UTF8Encoding(true));
            Console.WriteLine();
            Console.WriteLine($"CSV を書き出しました: {csvPath}");
        }
        return 0;
    }

    private static int ApplyDate(string root, Dictionary<string, string> options)
    {
        if (string.Equals(options.GetValueOrDefault("source"), "all", StringComparison.OrdinalIgnoreCase))
        {
            return ApplyOutdated(root, options);
        }

        var folderName = options.GetValueOrDefault("folder");
        var sourceId = options.GetValueOrDefault("source");
        if (folderName is null || sourceId is null)
        {
            Console.WriteLine("--folder と --source は必須です。");
            return 1;
        }

        var folder = DatasetLoader.Discover(root)
            .FirstOrDefault(f => f.FolderName.Contains(folderName, StringComparison.OrdinalIgnoreCase));
        if (folder is null)
        {
            Console.WriteLine($"フォルダーが見つかりません: {folderName}");
            return 1;
        }

        int setIndex = 0;
        var set = DatasetLoader.Load(folder.Sets[setIndex]);
        if (set.SourcePath is null)
        {
            Console.WriteLine("出典一覧表の HTML が見つかりません。");
            return 1;
        }

        string? dateText = options.GetValueOrDefault("date");
        if (dateText is null)
        {
            // 直近のスナップショットから「記事の日付（更新 再発行日）」を組み立てる
            var store = new SnapshotStore(DatasetKey(folder, setIndex));
            var latest = store.Load(sourceId).Latest;
            if (latest is null)
            {
                Console.WriteLine($"{sourceId} の取得結果がありません。先に check を実行してください。");
                return 1;
            }
            var ms = LearnPageFetcher.ParseDate(latest.MsDate);
            var up = LearnPageFetcher.ParseDate(latest.UpdatedAt);
            if (ms is null && up is null)
            {
                Console.WriteLine($"{sourceId} の日付を取得できていません。");
                return 1;
            }
            dateText = ms is not null && up is not null && up > ms
                ? $"{ms:yyyy-MM-dd}（更新 {up:yyyy-MM-dd}）"
                : (ms ?? up)!.Value.ToString("yyyy-MM-dd");
        }

        if (options.ContainsKey("dry-run"))
        {
            var (_, preview) = SourceDateUpdater.Apply(File.ReadAllText(set.SourcePath), sourceId, dateText);
            Console.WriteLine(preview.Updated
                ? $"[dry-run] {sourceId}: 「{preview.OldText}」→「{preview.NewText}」"
                : $"[dry-run] {preview.Message}");
            return 0;
        }

        var result = SourceDateUpdater.ApplyToFile(set.SourcePath, sourceId, dateText);
        Console.WriteLine(result.Message);
        return result.Updated ? 0 : 2;
    }

    private static string Shorten(string s, int max) => s.Length <= max ? s : s[..max] + "…";
}
