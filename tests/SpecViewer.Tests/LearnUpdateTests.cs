using SpecViewer.Core.Learn;
using SpecViewer.Core.Model;

namespace SpecViewer.Tests;

public class LearnPageFetcherTests
{
    private const string Html = """
        <html><head>
        <title>Service limits and restrictions - Microsoft Entra ID | Microsoft Learn</title>
        <meta name="description" content="Usage constraints and other service limits" />
        <meta name="ms.date" content="2026-07-29T00:00:00Z" />
        <meta name="updated_at" content="2026-08-04T07:34:00Z" />
        <meta name="ms.service" content="entra-id" />
        <meta name="original_content_git_url" content="https://github.com/MicrosoftDocs/entra-docs-pr/blob/live/docs/a.md" />
        </head><body>
        <nav>ナビ</nav>
        <main id="main" role="main">
          <div class="nav-chrome">Table of contents</div>
          <h1>Service limits</h1>
          <p>Tenants: 500 per user.</p>
          <table><tr><th>Category</th><th>Limit</th></tr><tr><td>Domains</td><td>5,000</td></tr></table>
          <script>var x = 1;</script>
        </main>
        <footer>フッター</footer></body></html>
        """;

    private static LearnPage Parse()
    {
        var page = new LearnPage { Url = "https://learn.microsoft.com/a" };
        LearnPageFetcher.Populate(page, Html);
        return page;
    }

    [Fact]
    public void メタ情報から日付を取り出す()
    {
        var page = Parse();
        Assert.Equal(new DateOnly(2026, 7, 29), page.MsDate);
        Assert.Equal(new DateOnly(2026, 8, 4), page.UpdatedAt);
    }

    [Fact]
    public void タイトルと説明とサービス名を取り出す()
    {
        var page = Parse();
        Assert.StartsWith("Service limits and restrictions", page.Title);
        Assert.Equal("Usage constraints and other service limits", page.Description);
        Assert.Equal("entra-id", page.Service);
        Assert.Contains("entra-docs-pr", page.GitUrl);
    }

    [Fact]
    public void 本文はmainの中からh1以降を取る()
    {
        var text = Parse().ContentText;
        Assert.Contains("Service limits", text);
        Assert.Contains("Tenants: 500 per user.", text);
        Assert.DoesNotContain("Table of contents", text);
        Assert.DoesNotContain("ナビ", text);
        Assert.DoesNotContain("フッター", text);
    }

    [Fact]
    public void スクリプトとタグを落とす()
    {
        var text = Parse().ContentText;
        Assert.DoesNotContain("var x = 1", text);
        Assert.DoesNotContain("<", text);
    }

    [Fact]
    public void 表はセル区切りで残す()
    {
        Assert.Contains("Domains | 5,000", Parse().ContentText);
    }

    [Fact]
    public void ハッシュは内容が同じなら同じで違えば変わる()
    {
        var a = LearnPageFetcher.Hash("abc");
        Assert.Equal(a, LearnPageFetcher.Hash("abc"));
        Assert.NotEqual(a, LearnPageFetcher.Hash("abd"));
        Assert.Equal(16, a.Length);
    }

    [Theory]
    [InlineData("2026-07-29T00:00:00Z", 2026, 7, 29)]
    [InlineData("2026/8/4", 2026, 8, 4)]
    [InlineData("2026-13-40", 0, 0, 0)]
    [InlineData("", 0, 0, 0)]
    public void 日付文字列を解釈する(string input, int y, int m, int d)
    {
        var parsed = LearnPageFetcher.ParseDate(input);
        if (y == 0) Assert.Null(parsed);
        else Assert.Equal(new DateOnly(y, m, d), parsed);
    }

    [Fact]
    public async Task 不正なURLは取得せずにエラーを返す()
    {
        using var fetcher = new LearnPageFetcher();
        var page = await fetcher.FetchAsync("ftp://example.com/a");
        Assert.False(page.Ok);
        Assert.Contains("http", page.Error);
    }
}

public class TextDiffTests
{
    [Fact]
    public void 追加と削除を数える()
    {
        var d = TextDiff.Compare("a\nb\nc", "a\nB\nc\nd");
        Assert.Equal(2, d.Added);   // B と d
        Assert.Equal(1, d.Removed); // b
        Assert.True(d.HasChanges);
        Assert.Equal("+2 / -1", d.ShortText);
    }

    [Fact]
    public void 同じなら変更なし()
    {
        var d = TextDiff.Compare("a\nb", "a\nb");
        Assert.False(d.HasChanges);
        Assert.Equal("変更なし", d.ShortText);
        Assert.Empty(d.Lines);
    }

    [Fact]
    public void 空白行は無視する()
    {
        Assert.False(TextDiff.Compare("a\n\n\nb", "a\nb").HasChanges);
    }

    [Fact]
    public void 報告行数に上限がある()
    {
        var older = string.Join("\n", Enumerable.Range(0, 200).Select(i => "old" + i));
        var newer = string.Join("\n", Enumerable.Range(0, 200).Select(i => "new" + i));
        var d = TextDiff.Compare(older, newer, maxReportedLines: 10);
        Assert.Equal(200, d.Added);
        Assert.Equal(200, d.Removed);
        Assert.Equal(10, d.Lines.Count);
        Assert.True(d.Truncated);
    }

    [Fact]
    public void 片方が空でも動く()
    {
        Assert.Equal(2, TextDiff.Compare(null, "a\nb").Added);
        Assert.Equal(2, TextDiff.Compare("a\nb", null).Removed);
        Assert.False(TextDiff.Compare(null, null).HasChanges);
    }

    [Fact]
    public void 行数が多い場合は集合比較にする()
    {
        var older = string.Join("\n", Enumerable.Range(0, TextDiff.MaxLines + 10).Select(i => "l" + i));
        var newer = older + "\nextra";
        var d = TextDiff.Compare(older, newer);
        Assert.Equal(1, d.Added);
        Assert.Equal(0, d.Removed);
    }
}

public class SnapshotStoreTests
{
    private static SnapshotStore NewStore(out string dir)
    {
        dir = Directory.CreateTempSubdirectory("specviewer-snap").FullName;
        return new SnapshotStore("テスト データ", dir);
    }

    private static SourceSnapshot Snap(string id, string hash, string text, DateTime when) => new()
    {
        SourceId = id,
        Url = "https://learn.microsoft.com/a",
        FetchedAt = when,
        HttpStatus = 200,
        ContentHash = hash,
        ContentText = text,
        MsDate = "2026-07-29",
    };

    [Fact]
    public void フォルダー名に使えない文字を置き換える()
    {
        Assert.Equal("a_b", SnapshotStore.Sanitize("a/b"));
        Assert.Equal("default", SnapshotStore.Sanitize("///"));
    }

    [Fact]
    public void 保存して読み戻せる()
    {
        var store = NewStore(out var dir);
        try
        {
            store.Save(Snap("S-01", "h1", "本文", DateTime.Now));
            var file = store.Load("S-01");
            Assert.NotNull(file.Latest);
            Assert.Equal("h1", file.Latest!.ContentHash);
            Assert.Equal("本文", file.Latest.ContentText);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void 内容が同じなら履歴を増やさない()
    {
        var store = NewStore(out var dir);
        try
        {
            store.Save(Snap("S-01", "h1", "本文", DateTime.Now.AddHours(-1)));
            var file = store.Save(Snap("S-01", "h1", "本文", DateTime.Now));
            Assert.Single(file.History);
            Assert.Null(file.Previous);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void 内容が変わったら履歴に積む()
    {
        var store = NewStore(out var dir);
        try
        {
            store.Save(Snap("S-01", "h1", "旧本文", DateTime.Now.AddDays(-1)));
            var file = store.Save(Snap("S-01", "h2", "新本文", DateTime.Now));
            Assert.Equal(2, file.History.Count);
            Assert.Equal("新本文", file.Latest!.ContentText);
            Assert.Equal("旧本文", file.Previous!.ContentText);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void 履歴は上限で打ち切る()
    {
        var store = NewStore(out var dir);
        try
        {
            for (int i = 0; i < SnapshotStore.HistoryLimit + 3; i++)
            {
                store.Save(Snap("S-01", "h" + i, "本文" + i, DateTime.Now.AddMinutes(i)));
            }
            Assert.Equal(SnapshotStore.HistoryLimit, store.Load("S-01").History.Count);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void 保存済みIDと最終取得日時を返す()
    {
        var store = NewStore(out var dir);
        try
        {
            var t = new DateTime(2026, 9, 29, 10, 0, 0);
            store.Save(Snap("S-01", "h1", "a", t));
            store.Save(Snap("S-02", "h2", "b", t.AddHours(2)));
            Assert.Equal(2, store.StoredSourceIds().Count());
            Assert.Equal(t.AddHours(2), store.LastFetchedAt());
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void 未保存のIDは空の履歴を返す()
    {
        var store = NewStore(out var dir);
        try
        {
            Assert.Empty(store.Load("S-99").History);
            Assert.Null(store.LastFetchedAt());
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}

public class UpdateCheckerTests
{
    private static SpecSet BuildSet()
    {
        var set = new SpecSet { Name = "テスト" };
        var sources = new SourceList();
        var s1 = new SourceEntry { Id = "S-01", Title = "Service limits", Updated = "2026-07-29（更新 2026-08-04）" };
        s1.Urls.Add("https://learn.microsoft.com/a");
        var s2 = new SourceEntry { Id = "S-02", Title = "No date", Updated = "—" };
        s2.Urls.Add("https://learn.microsoft.com/b");
        sources.Entries.Add(s1);
        sources.Entries.Add(s2);
        set.Sources = sources;

        var sheet = new ParameterSheet();
        sheet.Columns.AddRange(new[] { "ID", "パラメータ", "出典" });
        var row = new ParameterRow();
        row.Cells.AddRange(new[] { "ETN-001", "テナント数", "S-01" });
        sheet.Rows.Add(row);
        var row2 = new ParameterRow();
        row2.Cells.AddRange(new[] { "ETN-002", "ドメイン数", "S-01, S-02" });
        sheet.Rows.Add(row2);
        set.Parameters = sheet;
        return set;
    }

    [Theory]
    [InlineData("2026-07-29（更新 2026-08-04）", 2026, 8, 4)]
    [InlineData("2026-07-29", 2026, 7, 29)]
    [InlineData("参照日 2026-09-19", 2026, 9, 19)]
    [InlineData("2026年9月19日", 2026, 9, 19)]
    [InlineData("—", 0, 0, 0)]
    public void 記載された日付のうち新しい方を採る(string text, int y, int m, int d)
    {
        var parsed = UpdateChecker.ParseRecorded(text);
        if (y == 0) Assert.Null(parsed);
        else Assert.Equal(new DateOnly(y, m, d), parsed);
    }

    [Fact]
    public void 未取得なら未取得として並べる()
    {
        var dir = Directory.CreateTempSubdirectory("specviewer-chk").FullName;
        try
        {
            var checker = new UpdateChecker(new LearnPageFetcher(), new SnapshotStore("ds", dir));
            var results = checker.BuildFromStore(BuildSet());
            Assert.Equal(2, results.Count);
            Assert.All(results, r => Assert.Equal(UpdateStatus.NotChecked, r.Status));
            Assert.Equal(new DateOnly(2026, 8, 4), results[0].RecordedDate);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void 影響するパラメータを数える()
    {
        var dir = Directory.CreateTempSubdirectory("specviewer-chk").FullName;
        try
        {
            var checker = new UpdateChecker(new LearnPageFetcher(), new SnapshotStore("ds", dir));
            var results = checker.BuildFromStore(BuildSet());
            Assert.Equal(new[] { "ETN-001", "ETN-002" }, results[0].AffectedParameters);
            Assert.Equal(new[] { "ETN-002" }, results[1].AffectedParameters);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Theory]
    [InlineData("2026-07-29", "2026-08-04", UpdateStatus.UpToDate)]   // 記事の日付は記載どおり
    [InlineData("2026-09-25", "2026-09-25", UpdateStatus.Outdated)]   // 記事の日付が進んだ
    [InlineData(null, null, UpdateStatus.Unknown)]
    public void 日付の比較で状態が決まる(string? msDate, string? updatedAt, UpdateStatus expected)
    {
        var dir = Directory.CreateTempSubdirectory("specviewer-chk").FullName;
        try
        {
            var store = new SnapshotStore("ds", dir);
            store.Save(new SourceSnapshot
            {
                SourceId = "S-01",
                FetchedAt = DateTime.Now,
                HttpStatus = 200,
                Title = "Service limits",
                MsDate = msDate,
                UpdatedAt = updatedAt,
                ContentHash = "h1",
                ContentText = "本文",
            });

            var checker = new UpdateChecker(new LearnPageFetcher(), store);
            var result = checker.BuildFromStore(BuildSet()).Single(r => r.SourceId == "S-01");
            Assert.Equal(expected, result.Status);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void 取得に失敗した記録は取得失敗になる()
    {
        var dir = Directory.CreateTempSubdirectory("specviewer-chk").FullName;
        try
        {
            var store = new SnapshotStore("ds", dir);
            store.Save(new SourceSnapshot
            {
                SourceId = "S-01",
                FetchedAt = DateTime.Now,
                HttpStatus = 404,
                Error = "HTTP 404 Not Found",
            });
            var checker = new UpdateChecker(new LearnPageFetcher(), store);
            var result = checker.BuildFromStore(BuildSet()).Single(r => r.SourceId == "S-01");
            Assert.Equal(UpdateStatus.Failed, result.Status);
            Assert.Equal("取得失敗", result.StatusLabel);
            Assert.Equal(404, result.HttpStatus);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void 日付が同じで本文が変わっていれば本文変更になる()
    {
        var dir = Directory.CreateTempSubdirectory("specviewer-chk").FullName;
        try
        {
            var store = new SnapshotStore("ds", dir);
            store.Save(new SourceSnapshot
            {
                SourceId = "S-01", FetchedAt = DateTime.Now.AddDays(-7), HttpStatus = 200,
                Title = "Service limits", MsDate = "2026-07-29", UpdatedAt = "2026-08-04",
                ContentHash = "h1", ContentText = "旧本文\n共通",
            });
            store.Save(new SourceSnapshot
            {
                SourceId = "S-01", FetchedAt = DateTime.Now, HttpStatus = 200,
                Title = "Service limits", MsDate = "2026-07-29", UpdatedAt = "2026-08-04",
                ContentHash = "h2", ContentText = "新本文\n共通",
            });

            var checker = new UpdateChecker(new LearnPageFetcher(), store);
            var result = checker.BuildFromStore(BuildSet()).Single(r => r.SourceId == "S-01");
            Assert.Equal(UpdateStatus.ContentChanged, result.Status);
            Assert.NotNull(result.Diff);
            Assert.Equal(1, result.Diff!.Added);
            Assert.Equal(1, result.Diff.Removed);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void ページ名が変わっていれば知らせる()
    {
        var dir = Directory.CreateTempSubdirectory("specviewer-chk").FullName;
        try
        {
            var store = new SnapshotStore("ds", dir);
            store.Save(new SourceSnapshot
            {
                SourceId = "S-01", FetchedAt = DateTime.Now, HttpStatus = 200,
                Title = "まったく別のページ名 | Microsoft Learn",
                MsDate = "2026-07-29", UpdatedAt = "2026-08-04", ContentHash = "h1", ContentText = "x",
            });
            var checker = new UpdateChecker(new LearnPageFetcher(), store);
            var result = checker.BuildFromStore(BuildSet()).Single(r => r.SourceId == "S-01");
            Assert.True(result.TitleChanged);
            Assert.Contains("ページ名", result.Note);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}

public class SourceDateUpdaterTests
{
    private const string Html = """
        <table class="tbl">
        <thead><tr><th>ID</th><th>原題</th><th>文書更新日</th><th>取得方法</th><th>URL</th></tr></thead>
        <tbody>
        <tr><td class="id">S-01</td><td>Service limits</td><td>2026-07-29<br>（更新 2026-08-04）</td><td>本文取得</td><td><a href="https://a">a</a></td></tr>
        <tr><td class="id">S-02</td><td>Another</td><td>2025-04-09</td><td>本文取得</td><td><a href="https://b">b</a></td></tr>
        </tbody></table>
        """;

    [Fact]
    public void 見出しから日付列を見つける()
    {
        Assert.Equal(2, SourceDateUpdater.FindDateColumn(Html));
    }

    [Fact]
    public void 指定した出典の日付セルだけ書き換える()
    {
        var (html, result) = SourceDateUpdater.Apply(Html, "S-01", "2026-09-25");
        Assert.True(result.Updated);
        Assert.Contains("<td class=\"id\">S-01</td><td>Service limits</td><td>2026-09-25</td>", html);
        Assert.Contains("<td class=\"id\">S-02</td><td>Another</td><td>2025-04-09</td>", html);
        Assert.Contains("2026-07-29", result.OldText);
    }

    [Fact]
    public void 同じ日付なら書き換えない()
    {
        var (html, result) = SourceDateUpdater.Apply(Html, "S-02", "2025-04-09");
        Assert.False(result.Updated);
        Assert.Equal(Html, html);
        Assert.Contains("すでに同じ", result.Message);
    }

    [Fact]
    public void 存在しないIDでは何もしない()
    {
        var (html, result) = SourceDateUpdater.Apply(Html, "S-99", "2026-09-25");
        Assert.False(result.Updated);
        Assert.Equal(Html, html);
        Assert.Contains("見つかりません", result.Message);
    }

    [Fact]
    public void ファイル更新ではバックアップを作る()
    {
        var dir = Directory.CreateTempSubdirectory("specviewer-upd").FullName;
        try
        {
            var path = Path.Combine(dir, "03_source_list.html");
            File.WriteAllText(path, Html);

            var result = SourceDateUpdater.ApplyToFile(path, "S-01", "2026-09-25");
            Assert.True(result.Updated);
            Assert.NotNull(result.BackupPath);
            Assert.True(File.Exists(result.BackupPath!));
            Assert.Equal(Html, File.ReadAllText(result.BackupPath!));
            Assert.Contains("2026-09-25", File.ReadAllText(path));

            // 2 回目は変化なし（バックアップも増えない）
            var again = SourceDateUpdater.ApplyToFile(path, "S-01", "2026-09-25");
            Assert.False(again.Updated);
            Assert.Single(Directory.GetFiles(dir, "*.bak_*"));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void 実データの出典一覧表でも日付列を特定できる()
    {
        var folder = TestPaths.EntraFolder;
        if (folder is null) return;
        var path = Path.Combine(folder, "03_source_list.html");
        if (!File.Exists(path)) return;

        var html = File.ReadAllText(path);
        Assert.Equal(2, SourceDateUpdater.FindDateColumn(html));

        // ファイルは書き換えず、対象セルだけを差し替えられることを確認する
        var (updated, result) = SourceDateUpdater.Apply(html, "S-01", "9999-12-31");
        Assert.True(result.Updated);
        Assert.Contains("2026-07-29", result.OldText);

        // 新しい日付はちょうど 1 か所だけに入る
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(updated, "9999-12-31"));
        // ほかの出典の行は変わっていない
        Assert.Contains("S-10", updated);
        Assert.Equal(
            System.Text.RegularExpressions.Regex.Matches(html, "<tr").Count,
            System.Text.RegularExpressions.Regex.Matches(updated, "<tr").Count);
    }
}

/// <summary>ms.date（記事の日付）を基準に判定することの確認。updated_at はページ再発行でも動くため状態を変えない。</summary>
public class UpdateStatusRuleTests
{
    private static SpecSet SetWith(string recorded)
    {
        var set = new SpecSet();
        var list = new SourceList();
        var e = new SourceEntry { Id = "S-01", Title = "Doc", Updated = recorded };
        e.Urls.Add("https://learn.microsoft.com/a");
        list.Entries.Add(e);
        set.Sources = list;
        return set;
    }

    private static UpdateCheckResult Check(string recorded, string? msDate, string? updatedAt,
        string? prevText = null, string? nowText = null)
    {
        var dir = Directory.CreateTempSubdirectory("specviewer-rule").FullName;
        try
        {
            var store = new SnapshotStore("ds", dir);
            if (prevText is not null)
            {
                store.Save(new SourceSnapshot
                {
                    SourceId = "S-01", FetchedAt = DateTime.Now.AddDays(-1), HttpStatus = 200, Title = "Doc",
                    MsDate = msDate, UpdatedAt = updatedAt, ContentHash = "old", ContentText = prevText,
                });
            }
            store.Save(new SourceSnapshot
            {
                SourceId = "S-01", FetchedAt = DateTime.Now, HttpStatus = 200, Title = "Doc",
                MsDate = msDate, UpdatedAt = updatedAt,
                ContentHash = nowText is null ? "same" : "new", ContentText = nowText ?? prevText ?? "本文",
            });

            using var fetcher = new LearnPageFetcher();
            return new UpdateChecker(fetcher, store).BuildFromStore(SetWith(recorded)).Single();
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void 記事の日付が進んでいれば更新あり()
    {
        var r = Check("2026-09-16", "2026-09-23", "2026-09-24");
        Assert.Equal(UpdateStatus.Outdated, r.Status);
        Assert.Contains("7 日新しい", r.Note);
    }

    [Fact]
    public void 再発行だけなら最新のまま知らせる()
    {
        // 記載 2026-01-14、記事の日付も同じ。updated_at だけが後ろにずれている。
        var r = Check("2026-01-14", "2026-01-14", "2026-09-17");
        Assert.Equal(UpdateStatus.UpToDate, r.Status);
        Assert.Contains("ページ再発行あり", r.Note);
        Assert.Contains("記事の日付は変わっていない", r.Note);
    }

    [Fact]
    public void 記載が記事日付と再発行日の両方でも記事日付で比べる()
    {
        // 「2026-07-29（更新 2026-08-04）」の記載に対して Learn 側も同じ組み合わせ
        var r = Check("2026-07-29（更新 2026-08-04）", "2026-07-29", "2026-08-04");
        Assert.Equal(new DateOnly(2026, 7, 29), r.RecordedPrimaryDate);
        Assert.Equal(new DateOnly(2026, 8, 4), r.RecordedDate);
        Assert.Equal(UpdateStatus.UpToDate, r.Status);
        Assert.Equal(string.Empty, r.Note);
    }

    [Fact]
    public void 日付が同じで本文が変わっていれば本文変更()
    {
        var r = Check("2026-07-29", "2026-07-29", "2026-07-29", prevText: "旧\n共通", nowText: "新\n共通");
        Assert.Equal(UpdateStatus.ContentChanged, r.Status);
        Assert.Contains("本文が変わっている", r.Note);
    }

    [Fact]
    public void 記載に日付が無ければ日付不明()
    {
        Assert.Equal(UpdateStatus.Unknown, Check("—", "2026-07-29", "2026-07-29").Status);
    }
}

public class SnapshotKeyTests
{
    [Theory]
    [InlineData("entra-ad-spec-sheets", 0, "entra-ad-spec-sheets_1")]
    [InlineData("windows11-enterprise-spec-sheets", 1, "windows11-enterprise-spec-sheets_2")]
    public void 画面とCLIで同じ保存キーになる(string folder, int index, string expected)
    {
        Assert.Equal(expected, SnapshotStore.KeyFor(folder, index));
    }

    [Fact]
    public void 使えない文字は置き換える()
    {
        Assert.Equal("a_b_1", SnapshotStore.KeyFor("a/b", 0));
    }

    [Fact]
    public void キーで保存先フォルダーが分かれる()
    {
        var dir = Directory.CreateTempSubdirectory("specviewer-key").FullName;
        try
        {
            var a = new SnapshotStore(SnapshotStore.KeyFor("folder-x", 0), dir);
            var b = new SnapshotStore(SnapshotStore.KeyFor("folder-x", 1), dir);
            Assert.NotEqual(a.Folder, b.Folder);

            a.Save(new SourceSnapshot { SourceId = "S-01", ContentHash = "h", ContentText = "第1編", FetchedAt = DateTime.Now });
            Assert.Empty(b.Load("S-01").History);
            Assert.Single(a.Load("S-01").History);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}

/// <summary>記録した値が取得し直した本文に残っているかの照合。</summary>
public class ValueVerifierTests
{
    [Fact]
    public void 日付は照合語にしない()
    {
        // 「2025-07-25」は本文では「July 25, 2025」と書かれるので照合しても必ず外れる。
        // 伏せておかないと「07」「25」が数字として拾われてしまう。
        var tokens = ValueVerifier.Tokenize("2025-07-25 以降、Copilot アプリを制御しない");
        Assert.DoesNotContain("07", tokens);
        Assert.DoesNotContain("25", tokens);
        Assert.DoesNotContain("2025-07-25", tokens);
    }

    [Fact]
    public void 二桁以下の数字は照合語にしない()
    {
        var tokens = ValueVerifier.Tokenize("最大 20,000 サイト、既定は 5 件、版は 2503");
        Assert.Contains("20,000", tokens);
        Assert.Contains("2503", tokens);
        Assert.DoesNotContain("5", tokens);
    }

    [Fact]
    public void 版番号のドット区切りは残す()
    {
        Assert.Contains("10.0.26100", ValueVerifier.Tokenize("Windows 11 24H2（10.0.26100）"));
    }

    [Fact]
    public void URLはパスまで含めて照合語にしない()
    {
        // 本文抽出はリンク先 URL を落とすので、URL で照合すると必ず「本文に無い語」になる。
        // ドメインだけでなくパスも伏せないと、短縮 URL の末尾が語として残ってしまう。
        var tokens = ValueVerifier.Tokenize("Connectivity Test tool（connectivity.office.com）");
        Assert.DoesNotContain("connectivity.office.com", tokens);
        Assert.Contains("Connectivity", tokens);

        var shortUrl = ValueVerifier.Tokenize("Copilot License Details 診断（aka.ms/CopilotLicenseDetails）");
        Assert.DoesNotContain("CopilotLicenseDetails", shortUrl);
        Assert.Contains("Copilot", shortUrl);
        Assert.Contains("Details", shortUrl);
    }

    [Fact]
    public void けた区切りの有無を吸収する()
    {
        Assert.True(ValueVerifier.Contains("up to 20000 sites", "20,000"));
        Assert.True(ValueVerifier.Contains("up to 20,000 sites", "20000"));
    }

    [Fact]
    public void 成果物の略記は正式名で照合する()
    {
        Assert.True(ValueVerifier.Contains("requires Microsoft 365 E5", "M365"));
        Assert.True(ValueVerifier.Contains(@"HKEY_LOCAL_MACHINE\SOFTWARE", "HKLM"));
        Assert.False(ValueVerifier.Contains("requires Microsoft 365 E5", "O365"));
    }

    [Fact]
    public void 併記したもう一方の出典に書いてあれば裏付けとみなす()
    {
        var sheet = new ParameterSheet();
        sheet.Columns.AddRange(new[] { "ID", "パラメータ", "既定値", "設定可能範囲・上限", "単位", "適用スコープ", "出典" });
        var row = new ParameterRow();
        row.Cells.AddRange(new[] { "ISC-004", "IME の非対応環境", "—", "Windows Home、Surface Hub", "—", "デバイス", "S-14, S-17" });
        sheet.Rows.Add(row);

        // S-14 には Surface Hub が無いが、併記している S-17 にはある
        var alone = ValueVerifier.Check(sheet, "S-14", "excluding Windows Home and devices in S mode");
        Assert.Equal(ValueVerdict.Miss, alone[0].Verdict);

        var together = ValueVerifier.Check(sheet, "S-14", "excluding Windows Home and devices in S mode",
            id => id == "S-17" ? "Scripts don't run on Surface Hubs or Windows in S mode." : null);
        Assert.Equal(ValueVerdict.Match, together[0].Verdict);
    }

    [Fact]
    public void 値が無い行は照合しない()
    {
        Assert.Empty(ValueVerifier.Tokenize("—"));
        Assert.Empty(ValueVerifier.Tokenize("該当なし"));
    }
}

/// <summary>PDF などテキストとして読めない出典の扱い。</summary>
public class BinarySourceTests
{
    [Theory]
    [InlineData("text/html", true)]
    [InlineData("text/plain", true)]
    [InlineData("application/xhtml+xml", true)]
    [InlineData("application/pdf", false)]
    [InlineData("image/png", false)]
    [InlineData("application/octet-stream", false)]
    public void 本文として読める形式かを判定する(string mediaType, bool expected)
    {
        Assert.Equal(expected, LearnPageFetcher.IsReadableText(mediaType, "<html><body>x</body></html>"));
    }

    [Fact]
    public void 種別が分からなくても中身がPDFなら読めないとみなす()
    {
        // Oracle の価格表はバイナリのまま返り、タグを剥がしても文字化けした本文になる。
        Assert.False(LearnPageFetcher.IsReadableText(string.Empty, "%PDF-1.3\n%âã"));
    }

    [Fact]
    public void 本文が無ければ値の照合はしない()
    {
        var sheet = new ParameterSheet();
        sheet.Columns.AddRange(new[] { "ID", "項目", "値・仕様", "備考", "出典" });
        var row = new ParameterRow();
        row.Cells.AddRange(new[] { "A-2", "Base ライセンスの定義", "最初の 1 本", "フルユーザー向け", "2" });
        sheet.Rows.Add(row);

        var checks = ValueVerifier.Check(sheet, "2", body: null);
        Assert.Equal(ValueVerdict.NoBody, checks[0].Verdict);
        Assert.Empty(checks[0].Missing);
    }

    [Fact]
    public void 値と範囲の列名は成果物ごとの違いを吸収する()
    {
        // Fabric と Dynamics 365 は「値・仕様／備考」、標準は「既定値／設定可能範囲・上限」。
        var sheet = new ParameterSheet();
        sheet.Columns.AddRange(new[] { "No.", "項目", "値・仕様", "備考", "出典" });
        var row = new ParameterRow();
        row.Cells.AddRange(new[] { "A-2", "F2 の CU", "2 CU", "30秒あたり 60 CU 秒", "1" });
        sheet.Rows.Add(row);

        var checks = ValueVerifier.Check(sheet, "1", "F2 provides 2 CU and 60 CU seconds per 30 seconds.");

        // 「値・仕様」を値の列、「備考」を範囲の列として拾えていること
        Assert.Equal("2 CU", checks[0].Value);
        Assert.Equal("30秒あたり 60 CU 秒", checks[0].Range);
        Assert.Equal("F2 の CU", checks[0].Name);

        // この行のように 2 桁以下の数字と 2 文字の語しか無い値は照合できない。
        // 「一致」と言い切れないので「照合語なし」に落とすのが正しい。
        Assert.Equal(ValueVerdict.NoToken, checks[0].Verdict);
    }
}

/// <summary>英語の文書は大きい数を語で書く（PostgreSQL の「The default is 50 million」）。</summary>
public class LargeNumberWordTests
{
    [Theory]
    [InlineData("The default is 50 million transactions.", "50,000,000")]
    [InlineData("The default is 5 million multixacts.", "5,000,000")]
    [InlineData("up to 1.6 billion", "1,600,000,000")]
    [InlineData("about 400 million", "400000000")]
    public void 百万や十億の語と数字を同じものとして扱う(string body, string token)
    {
        Assert.True(ValueVerifier.Contains(body, token));
    }

    [Fact]
    public void 語が違えば一致とはしない()
    {
        Assert.False(ValueVerifier.Contains("The default is 50 million transactions.", "60,000,000"));
    }
}
