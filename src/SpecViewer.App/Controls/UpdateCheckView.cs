using System.Diagnostics;
using System.Drawing;
using System.Text;
using System.Windows.Forms;
using SpecViewer.Core.Export;
using SpecViewer.Core.Learn;
using SpecViewer.Core.Model;

namespace SpecViewer.App.Controls;

/// <summary>
/// Microsoft Learn から出典ページの現在の更新日と本文を取得し、成果物の記載と突き合わせる画面。
/// 通信は［取得］を押したときだけ行う。成果物本体は書き換えず、出典一覧表の「文書更新日」セルのみ任意で反映する。
/// </summary>
internal sealed class UpdateCheckView : UserControl
{
    private readonly Button _checkAll = new() { Text = "最新情報を取得（すべて）", AutoSize = true, FlatStyle = FlatStyle.System };
    private readonly Button _checkSelected = new() { Text = "選択行だけ取得", AutoSize = true, FlatStyle = FlatStyle.System };
    private readonly Button _cancel = new() { Text = "中止", AutoSize = true, FlatStyle = FlatStyle.System, Enabled = false };
    private readonly NumericUpDown _delay = new() { Minimum = 0, Maximum = 5000, Increment = 100, Value = 400, Width = 70 };
    private readonly ProgressBar _progress = new() { Width = 220, Height = 18, Visible = false };
    private readonly Label _lastFetched = new() { AutoSize = true, ForeColor = AppTheme.Ink2, Padding = new Padding(8, 5, 0, 0) };
    private readonly Button _exportCsv = new() { Text = "結果を CSV 出力", AutoSize = true, FlatStyle = FlatStyle.System };
    private readonly DataGridView _grid = new();
    private readonly RichTextBox _detail = new();
    private readonly Button _openUrl = new() { Text = "ブラウザーで開く", AutoSize = true, FlatStyle = FlatStyle.System, Width = 150 };
    private readonly Button _gotoSource = new() { Text = "出典タブへ", AutoSize = true, FlatStyle = FlatStyle.System, Width = 150 };
    private readonly Button _applyDate = new() { Text = "日付を HTML に反映...", AutoSize = true, FlatStyle = FlatStyle.System, Width = 150 };
    private readonly Button _showParams = new() { Text = "影響パラメータを見る", AutoSize = true, FlatStyle = FlatStyle.System, Width = 150 };
    private SplitContainer _split = null!;

    private SpecSet? _set;
    private SnapshotStore? _store;
    private List<UpdateCheckResult> _results = new();
    private CancellationTokenSource? _cts;
    private bool _busy;

    private Action<string>? _jumpToSource;
    private Action<string>? _jumpToParameter;
    private Action<string>? _status;
    private Action? _reloadDataset;

    public UpdateCheckView()
    {
        BackColor = AppTheme.Bg2;
        Padding = new Padding(8);

        var bar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 40,
            BackColor = AppTheme.Bg,
            Padding = new Padding(8, 7, 8, 6),
            WrapContents = false,
        };
        bar.Controls.Add(_checkAll);
        bar.Controls.Add(_checkSelected);
        bar.Controls.Add(new Label { Text = "　間隔(ms):", AutoSize = true, Padding = new Padding(0, 5, 2, 0), ForeColor = AppTheme.Ink2 });
        bar.Controls.Add(_delay);
        bar.Controls.Add(_cancel);
        bar.Controls.Add(_progress);
        bar.Controls.Add(_exportCsv);
        bar.Controls.Add(_lastFetched);

        _split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Horizontal,
            BackColor = AppTheme.Line,
        };

        AppTheme.StyleGrid(_grid);
        _grid.Dock = DockStyle.Fill;
        _grid.Columns.Add("id", "出典ID");
        _grid.Columns.Add("title", "原題");
        _grid.Columns.Add("recorded", "成果物の記載");
        _grid.Columns.Add("msdate", "Learn ms.date");
        _grid.Columns.Add("updated", "Learn updated_at");
        _grid.Columns.Add("state", "状態");
        _grid.Columns.Add("diff", "本文差分");
        _grid.Columns.Add("params", "影響ﾊﾟﾗﾒｰﾀ");
        _grid.Columns.Add("note", "備考");
        _grid.Columns[0].Width = 75;
        _grid.Columns[1].Width = 260;
        _grid.Columns[2].Width = 150;
        _grid.Columns[3].Width = 105;
        _grid.Columns[4].Width = 115;
        _grid.Columns[5].Width = 85;
        _grid.Columns[6].Width = 85;
        _grid.Columns[7].Width = 85;
        _grid.Columns[8].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
        _grid.SelectionChanged += (_, _) => ShowDetail();
        _grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) OpenUrl(); };
        _split.Panel1.Controls.Add(_grid);

        var detailHost = new Panel { Dock = DockStyle.Fill, BackColor = AppTheme.Bg };
        _detail.Dock = DockStyle.Fill;
        _detail.ReadOnly = true;
        _detail.BorderStyle = BorderStyle.None;
        _detail.BackColor = AppTheme.Bg;
        _detail.Font = AppTheme.Body();
        detailHost.Controls.Add(_detail);

        var side = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            Width = 168,
            FlowDirection = FlowDirection.TopDown,
            BackColor = AppTheme.Bg,
            Padding = new Padding(6, 8, 6, 6),
            WrapContents = false,
        };
        side.Controls.Add(_openUrl);
        side.Controls.Add(_gotoSource);
        side.Controls.Add(_applyDate);
        side.Controls.Add(_showParams);
        detailHost.Controls.Add(side);

        _split.Panel2.Controls.Add(WrapDetail(detailHost));

        Controls.Add(_split);
        Controls.Add(bar);

        _checkAll.Click += async (_, _) => await RunCheckAsync(null);
        _checkSelected.Click += async (_, _) => await RunCheckAsync(SelectedIds());
        _cancel.Click += (_, _) => _cts?.Cancel();
        _exportCsv.Click += (_, _) => ExportCsv();
        _openUrl.Click += (_, _) => OpenUrl();
        _gotoSource.Click += (_, _) => { if (Selected() is { } r) _jumpToSource?.Invoke(r.SourceId); };
        _showParams.Click += (_, _) => ShowAffectedParameters();
        _applyDate.Click += (_, _) => ApplyDateToHtml();
    }

    private static Control WrapDetail(Control content)
    {
        var host = new Panel { Dock = DockStyle.Fill, BackColor = AppTheme.Bg, Padding = new Padding(1) };
        var header = new Panel { Dock = DockStyle.Top, Height = 28, BackColor = AppTheme.Bg2 };
        header.Controls.Add(new Label
        {
            Text = "選択中の出典（［取得］を押すまで通信しません。成果物の本文は書き換えません）",
            Dock = DockStyle.Fill,
            Font = AppTheme.Body(FontStyle.Bold),
            ForeColor = AppTheme.Accent,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(8, 0, 0, 0),
        });
        content.Dock = DockStyle.Fill;
        host.Controls.Add(content);
        host.Controls.Add(header);
        host.Paint += (_, e) =>
        {
            using var pen = new Pen(AppTheme.Line);
            e.Graphics.DrawRectangle(pen, 0, 0, host.Width - 1, host.Height - 1);
        };
        return host;
    }

    internal void SetCallbacks(Action<string>? jumpToSource, Action<string>? jumpToParameter, Action<string>? status, Action? reloadDataset)
    {
        _jumpToSource = jumpToSource;
        _jumpToParameter = jumpToParameter;
        _status = status;
        _reloadDataset = reloadDataset;
    }

    internal void SetSplitterDistance(int distance)
    {
        try
        {
            int max = _split.Height - _split.Panel2MinSize - _split.SplitterWidth;
            if (max > _split.Panel1MinSize) _split.SplitterDistance = Math.Clamp(distance, _split.Panel1MinSize, max);
        }
        catch (InvalidOperationException)
        {
        }
        catch (ArgumentOutOfRangeException)
        {
        }
    }

    internal void Bind(SpecSet? set, string datasetKey)
    {
        _set = set;
        _store = set is null ? null : new SnapshotStore(datasetKey);
        _results = new List<UpdateCheckResult>();

        if (set?.Sources is not null && _store is not null)
        {
            using var fetcher = new LearnPageFetcher();
            _results = new UpdateChecker(fetcher, _store).BuildFromStore(set);
        }
        Populate();
        UpdateLastFetchedLabel();
    }

    private void Populate()
    {
        _grid.Rows.Clear();
        foreach (var r in _results)
        {
            int i = _grid.Rows.Add(
                r.SourceId,
                r.Title,
                r.RecordedText,
                r.LearnMsDate?.ToString("yyyy-MM-dd") ?? string.Empty,
                r.LearnUpdatedAt?.ToString("yyyy-MM-dd") ?? string.Empty,
                r.StatusLabel,
                r.Diff?.ShortText ?? string.Empty,
                r.AffectedParameters.Count > 0 ? r.AffectedParameters.Count.ToString() : string.Empty,
                r.Note);
            var row = _grid.Rows[i];
            row.Tag = r;
            StyleRow(row, r);
        }
        _grid.ClearSelection();
        if (_grid.Rows.Count > 0) _grid.Rows[0].Selected = true;
        ShowDetail();
    }

    private static void StyleRow(DataGridViewRow row, UpdateCheckResult r)
    {
        switch (r.Status)
        {
            case UpdateStatus.Outdated:
                row.DefaultCellStyle.BackColor = AppTheme.TagBg;
                row.Cells[5].Style.ForeColor = AppTheme.OverdueFore;
                row.Cells[5].Style.Font = AppTheme.Body(FontStyle.Bold);
                break;
            case UpdateStatus.ContentChanged:
                row.DefaultCellStyle.BackColor = AppTheme.WarnBg;
                row.Cells[5].Style.ForeColor = Color.FromArgb(0x7A, 0x5A, 0x12);
                row.Cells[5].Style.Font = AppTheme.Body(FontStyle.Bold);
                break;
            case UpdateStatus.Failed:
                row.DefaultCellStyle.ForeColor = AppTheme.OverdueFore;
                break;
            case UpdateStatus.NotChecked:
                row.DefaultCellStyle.ForeColor = Color.Gray;
                break;
            case UpdateStatus.UpToDate:
                row.Cells[5].Style.ForeColor = Color.FromArgb(0x1F, 0x6B, 0x3B);
                break;
        }
    }

    private UpdateCheckResult? Selected() =>
        _grid.SelectedRows.Count > 0 ? _grid.SelectedRows[0].Tag as UpdateCheckResult : null;

    private List<string> SelectedIds()
    {
        var ids = new List<string>();
        foreach (DataGridViewRow row in _grid.SelectedRows)
        {
            if (row.Tag is UpdateCheckResult r) ids.Add(r.SourceId);
        }
        return ids;
    }

    private async Task RunCheckAsync(IReadOnlyCollection<string>? onlyIds)
    {
        if (_busy || _set?.Sources is null || _store is null) return;
        if (onlyIds is not null && onlyIds.Count == 0)
        {
            _status?.Invoke("先に対象の行を選んでください。");
            return;
        }

        int total = onlyIds?.Count ?? _results.Count(r => r.Url.Length > 0);
        if (total == 0)
        {
            _status?.Invoke("URL を持つ出典がありません。");
            return;
        }

        _busy = true;
        _cts = new CancellationTokenSource();
        _checkAll.Enabled = _checkSelected.Enabled = _exportCsv.Enabled = false;
        _cancel.Enabled = true;
        _progress.Visible = true;
        _progress.Minimum = 0;
        _progress.Maximum = total;
        _progress.Value = 0;

        var progress = new Progress<UpdateProgress>(p =>
        {
            _progress.Value = Math.Min(p.Done, _progress.Maximum);
            _status?.Invoke($"取得中… {p.Done}/{p.Total}　{p.SourceId}");
            if (p.Result is not null) RefreshRow(p.Result);
        });

        try
        {
            using var fetcher = new LearnPageFetcher();
            var checker = new UpdateChecker(fetcher, _store);
            _results = await checker.CheckAsync(_set, onlyIds, (int)_delay.Value, progress, _cts.Token);
            Populate();

            int outdated = _results.Count(r => r.Status == UpdateStatus.Outdated);
            int changed = _results.Count(r => r.Status == UpdateStatus.ContentChanged);
            int failed = _results.Count(r => r.Status == UpdateStatus.Failed);
            _status?.Invoke($"取得完了：更新あり {outdated} 件／本文変更 {changed} 件／取得失敗 {failed} 件");
        }
        catch (OperationCanceledException)
        {
            _status?.Invoke("取得を中止しました（そこまでの結果は保存済みです）。");
            Populate();
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            MessageBox.Show(this, "取得中にエラーが発生しました。\n" + ex.Message,
                "調査結果ビューアー", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            _busy = false;
            _cts?.Dispose();
            _cts = null;
            _checkAll.Enabled = _checkSelected.Enabled = _exportCsv.Enabled = true;
            _cancel.Enabled = false;
            _progress.Visible = false;
            UpdateLastFetchedLabel();
        }
    }

    private void RefreshRow(UpdateCheckResult result)
    {
        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (row.Tag is not UpdateCheckResult r || r.SourceId != result.SourceId) continue;
            row.Cells[3].Value = result.LearnMsDate?.ToString("yyyy-MM-dd") ?? string.Empty;
            row.Cells[4].Value = result.LearnUpdatedAt?.ToString("yyyy-MM-dd") ?? string.Empty;
            row.Cells[5].Value = result.StatusLabel;
            row.Cells[6].Value = result.Diff?.ShortText ?? string.Empty;
            row.Cells[8].Value = result.Note;
            StyleRow(row, result);
            return;
        }
    }

    private void UpdateLastFetchedLabel()
    {
        var last = _store?.LastFetchedAt();
        _lastFetched.Text = last is null
            ? "　未取得（保存先: %LOCALAPPDATA%\\SpecViewer\\snapshots）"
            : $"　最終取得: {last:yyyy-MM-dd HH:mm}";
    }

    private void ShowDetail()
    {
        _detail.Clear();
        if (Selected() is not { } r) return;

        AppendHeading($"{r.SourceId}　{r.Title}");
        AppendField("URL", r.Url);
        AppendField("成果物の記載", r.RecordedText);
        AppendField("Learn ms.date", r.LearnMsDate?.ToString("yyyy-MM-dd") ?? "（未取得）");
        AppendField("Learn updated_at", r.LearnUpdatedAt?.ToString("yyyy-MM-dd") ?? "（未取得）");
        AppendField("状態", r.StatusLabel + (r.Note.Length > 0 ? "　" + r.Note : string.Empty));
        if (r.LearnTitle is { Length: > 0 }) AppendField("Learn のページ名", r.LearnTitle);
        if (r.HttpStatus > 0) AppendField("HTTP", r.HttpStatus.ToString());
        if (r.FetchedAt is not null) AppendField("取得日時", r.FetchedAt.Value.ToString("yyyy-MM-dd HH:mm:ss"));
        if (r.PreviousFetchedAt is not null) AppendField("前回取得", r.PreviousFetchedAt.Value.ToString("yyyy-MM-dd HH:mm:ss"));
        if (r.AffectedParameters.Count > 0)
        {
            AppendField($"この出典を根拠にしているパラメータ（{r.AffectedParameters.Count} 件）",
                string.Join(", ", r.AffectedParameters));
        }

        if (r.Diff is { HasChanges: true })
        {
            _detail.SelectionFont = AppTheme.Body(FontStyle.Bold);
            _detail.SelectionColor = AppTheme.Accent;
            _detail.AppendText(Environment.NewLine + $"前回取得時からの本文の差分（{r.Diff.ShortText}）" + Environment.NewLine);
            foreach (var line in r.Diff.Lines)
            {
                _detail.SelectionFont = AppTheme.Mono();
                _detail.SelectionColor = line.Mark == '+' ? Color.FromArgb(0x1F, 0x6B, 0x3B) : AppTheme.OverdueFore;
                _detail.AppendText(line.Mark + " " + Trim(line.Text) + Environment.NewLine);
            }
            if (r.Diff.Truncated)
            {
                _detail.SelectionFont = AppTheme.Small();
                _detail.SelectionColor = AppTheme.Ink2;
                _detail.AppendText("（以降は省略）" + Environment.NewLine);
            }
        }
        _detail.SelectionStart = 0;
        _detail.ScrollToCaret();
    }

    private static string Trim(string s) => s.Length <= 160 ? s : s[..160] + "…";

    private void AppendHeading(string text)
    {
        _detail.SelectionFont = AppTheme.Heading(11f);
        _detail.SelectionColor = AppTheme.Accent;
        _detail.AppendText(text + Environment.NewLine + Environment.NewLine);
    }

    private void AppendField(string label, string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        _detail.SelectionFont = AppTheme.Body(FontStyle.Bold);
        _detail.SelectionColor = AppTheme.Ink2;
        _detail.AppendText(label + "：");
        _detail.SelectionFont = AppTheme.Body();
        _detail.SelectionColor = AppTheme.Ink;
        _detail.AppendText(value + Environment.NewLine);
    }

    private void OpenUrl()
    {
        if (Selected() is not { } r || r.Url.Length == 0) return;
        try
        {
            Process.Start(new ProcessStartInfo(r.Url) { UseShellExecute = true });
            _status?.Invoke("ブラウザーで開きました: " + r.Url);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException)
        {
            MessageBox.Show(this, "開けませんでした。\n" + ex.Message, "調査結果ビューアー",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void ShowAffectedParameters()
    {
        if (Selected() is not { } r) return;
        if (r.AffectedParameters.Count == 0)
        {
            _status?.Invoke($"{r.SourceId} を根拠にしているパラメータはありません。");
            return;
        }
        _jumpToParameter?.Invoke(r.AffectedParameters[0]);
        _status?.Invoke($"{r.SourceId} を根拠にしているパラメータ: {string.Join(", ", r.AffectedParameters)}");
    }

    private void ApplyDateToHtml()
    {
        if (Selected() is not { } r) return;
        if (_set?.SourcePath is null || !File.Exists(_set.SourcePath))
        {
            _status?.Invoke("出典一覧表の HTML が見つかりません。");
            return;
        }

        var learnDate = r.LearnUpdatedAt ?? r.LearnMsDate;
        if (learnDate is null)
        {
            _status?.Invoke("先に最新情報を取得してください。");
            return;
        }

        string newText = r.LearnMsDate is not null && r.LearnUpdatedAt is not null && r.LearnUpdatedAt > r.LearnMsDate
            ? $"{r.LearnMsDate:yyyy-MM-dd}（更新 {r.LearnUpdatedAt:yyyy-MM-dd}）"
            : learnDate.Value.ToString("yyyy-MM-dd");

        var answer = MessageBox.Show(this,
            $"""
            {r.SourceId} の「文書更新日」を書き換えます。

            　現在: {r.RecordedText}
            　変更後: {newText}

            対象ファイル: {Path.GetFileName(_set.SourcePath)}
            書き換える前に .bak_ 付きのバックアップを作ります。
            本文・パラメータの値は変更しません（内容の見直しは人の判断が必要です）。

            実行しますか？
            """,
            "出典の日付を反映", MessageBoxButtons.OKCancel, MessageBoxIcon.Question);
        if (answer != DialogResult.OK) return;

        try
        {
            var result = SourceDateUpdater.ApplyToFile(_set.SourcePath, r.SourceId, newText);
            _status?.Invoke(result.Message);
            if (result.Updated) _reloadDataset?.Invoke();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, "書き換えに失敗しました。\n" + ex.Message, "調査結果ビューアー",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void ExportCsv()
    {
        if (_results.Count == 0)
        {
            _status?.Invoke("出力する結果がありません。");
            return;
        }

        using var dialog = new SaveFileDialog
        {
            Filter = "CSV ファイル (*.csv)|*.csv",
            FileName = "更新確認結果.csv",
            Title = "更新確認の結果を CSV で保存",
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        var csv = CsvWriter.BuildCsv(
            new[] { "出典ID", "原題", "成果物の記載", "Learn ms.date", "Learn updated_at", "状態", "本文差分", "影響パラメータ", "備考", "URL", "取得日時" },
            _results.Select(r => (IEnumerable<string>)new[]
            {
                r.SourceId, r.Title, r.RecordedText,
                r.LearnMsDate?.ToString("yyyy-MM-dd") ?? string.Empty,
                r.LearnUpdatedAt?.ToString("yyyy-MM-dd") ?? string.Empty,
                r.StatusLabel, r.Diff?.ShortText ?? string.Empty,
                string.Join(" ", r.AffectedParameters), r.Note, r.Url,
                r.FetchedAt?.ToString("yyyy-MM-dd HH:mm:ss") ?? string.Empty,
            }));

        try
        {
            File.WriteAllText(dialog.FileName, csv, new UTF8Encoding(true));
            _status?.Invoke($"{_results.Count} 件を書き出しました: {dialog.FileName}");
        }
        catch (IOException ex)
        {
            MessageBox.Show(this, "保存に失敗しました。\n" + ex.Message, "調査結果ビューアー",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
