using System.Diagnostics;
using System.Drawing;
using System.Text;
using System.Windows.Forms;
using SpecViewer.App.Controls;
using SpecViewer.Core.Analysis;
using SpecViewer.Core.Export;
using SpecViewer.Core.Model;
using SpecViewer.Core.Parsing;

namespace SpecViewer.App;

internal sealed class MainForm : Form
{
    private readonly AppSettings _settings = AppSettings.Load();
    private List<SpecFolder> _folders = new();
    private SpecSet? _set;
    private SearchIndex? _index;
    private List<DeadlineItem> _deadlines = new();
    private bool _suspend;
    private string _rootFolder = string.Empty;

    // 上部
    private readonly ToolStripComboBox _folderCombo = new() { Width = 300, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ToolStripComboBox _setCombo = new() { Width = 190, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ToolStripLabel _statusLabel = new();
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill };
    private readonly StatusStrip _status = new();
    private readonly ToolStripStatusLabel _statusText = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };

    // 概要
    private readonly FlowLayoutPanel _statsFlow = new();
    private readonly DataGridView _metaGrid = new();
    private readonly DataGridView _deadlineGrid = new();
    private readonly CheckBox _futureOnly = new() { Text = "これからの期日だけ表示", AutoSize = true, Checked = true };
    private readonly Label _fileLabel = new();

    // 技術仕様書
    private readonly TreeView _chapterTree = new();
    private readonly DocumentView _docView = new();
    private readonly TextBox _chapterFilter = new();
    private readonly Label _chapterTitle = new();

    // パラメータ
    private readonly ComboBox _groupCombo = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    private readonly TextBox _paramSearch = new() { Width = 240 };
    private readonly CheckBox _onlyUnconfirmed = new() { Text = "未確認のみ", AutoSize = true };
    private readonly CheckBox _onlyFixed = new() { Text = "変更不可のみ", AutoSize = true };
    private readonly Label _paramCount = new() { AutoSize = true, ForeColor = AppTheme.Ink2 };
    private readonly DataGridView _paramGrid = new();
    private readonly RichTextBox _paramDetail = new();

    // 出典
    private readonly ComboBox _methodCombo = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 180 };
    private readonly TextBox _sourceSearch = new() { Width = 240 };
    private readonly DataGridView _sourceGrid = new();
    private readonly RichTextBox _sourceDetail = new();
    private readonly Label _sourceCount = new() { AutoSize = true, ForeColor = AppTheme.Ink2 };

    // 横断検索
    private readonly TextBox _globalSearch = new() { Width = 320 };
    private readonly ComboBox _kindCombo = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
    private readonly DataGridView _hitGrid = new();
    private readonly Label _hitCount = new() { AutoSize = true, ForeColor = AppTheme.Ink2 };

    // 更新確認（MS Learn）
    private readonly UpdateCheckView _updateView = new() { Dock = DockStyle.Fill };

    private SplitContainer _specSplit = null!;
    private SplitContainer _paramSplit = null!;
    private SplitContainer _sourceSplit = null!;

    public MainForm()
    {
        Text = "調査結果ビューアー";
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(1320, 880);
        MinimumSize = new Size(1040, 660);
        BackColor = AppTheme.Bg2;
        Font = AppTheme.Body();
        AppTheme.Scale = _settings.Scale;
        LoadWindowIcon();

        Controls.Add(_tabs);
        Controls.Add(BuildToolBar());
        Controls.Add(BuildMenu());
        _status.Items.Add(_statusText);
        Controls.Add(_status);

        _tabs.TabPages.Add(BuildOverviewTab());
        _tabs.TabPages.Add(BuildSpecTab());
        _tabs.TabPages.Add(BuildParameterTab());
        _tabs.TabPages.Add(BuildSourceTab());
        _tabs.TabPages.Add(BuildSearchTab());
        _tabs.TabPages.Add(BuildUpdateTab());

        _updateView.SetCallbacks(JumpToSource, JumpToParameter, SetStatus, ReloadCurrent);

        Load += (_, _) => InitializeData();
        Shown += (_, _) => ApplySplitterDistances();
    }

    /// <summary>タイトルバーとタスクバーに実行ファイルのアイコンを出す。</summary>
    private void LoadWindowIcon()
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (exe is not null && File.Exists(exe))
            {
                var icon = Icon.ExtractAssociatedIcon(exe);
                if (icon is not null)
                {
                    Icon = icon;
                    return;
                }
            }
            var file = Path.Combine(AppContext.BaseDirectory, "app.ico");
            if (File.Exists(file)) Icon = new Icon(file);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or System.ComponentModel.Win32Exception)
        {
            // アイコンが取れなくても動作に影響しない
        }
    }

    // ───────────────────────────── メニューとツールバー

    private MenuStrip BuildMenu()
    {
        var menu = new MenuStrip { Dock = DockStyle.Top, BackColor = AppTheme.Bg };

        var file = new ToolStripMenuItem("ファイル(&F)");
        file.DropDownItems.Add(new ToolStripMenuItem("フォルダーを開く(&O)...", null, (_, _) => BrowseFolder()));
        file.DropDownItems.Add(new ToolStripMenuItem("再読み込み(&R)", null, (_, _) => ReloadCurrent()) { ShortcutKeys = Keys.F5 });
        file.DropDownItems.Add(new ToolStripSeparator());
        file.DropDownItems.Add(new ToolStripMenuItem("MS Learn の最新情報を確認(&U)", null, (_, _) => _tabs.SelectedIndex = 5));
        file.DropDownItems.Add(new ToolStripSeparator());
        file.DropDownItems.Add(new ToolStripMenuItem("パラメータを CSV 出力(&P)...", null, (_, _) => ExportParameters()));
        file.DropDownItems.Add(new ToolStripMenuItem("出典を CSV 出力(&S)...", null, (_, _) => ExportSources()));
        file.DropDownItems.Add(new ToolStripMenuItem("期日一覧を CSV 出力(&D)...", null, (_, _) => ExportDeadlines()));
        file.DropDownItems.Add(new ToolStripSeparator());
        file.DropDownItems.Add(new ToolStripMenuItem("終了(&X)", null, (_, _) => Close()));

        var view = new ToolStripMenuItem("表示(&V)");
        view.DropDownItems.Add(new ToolStripMenuItem("文字を大きく(&L)", null, (_, _) => ChangeScale(+0.1f)) { ShortcutKeys = Keys.Control | Keys.Oemplus });
        view.DropDownItems.Add(new ToolStripMenuItem("文字を小さく(&S)", null, (_, _) => ChangeScale(-0.1f)) { ShortcutKeys = Keys.Control | Keys.OemMinus });
        view.DropDownItems.Add(new ToolStripMenuItem("標準の大きさ(&R)", null, (_, _) => ChangeScale(0f)) { ShortcutKeys = Keys.Control | Keys.D0 });
        view.DropDownItems.Add(new ToolStripSeparator());
        view.DropDownItems.Add(new ToolStripMenuItem("技術仕様書の HTML を開く", null, (_, _) => OpenFile(_set?.SpecPath)));
        view.DropDownItems.Add(new ToolStripMenuItem("パラメータシートの HTML を開く", null, (_, _) => OpenFile(_set?.ParameterPath)));
        view.DropDownItems.Add(new ToolStripMenuItem("出典一覧表の HTML を開く", null, (_, _) => OpenFile(_set?.SourcePath)));
        view.DropDownItems.Add(new ToolStripMenuItem("フォルダーをエクスプローラーで開く", null, (_, _) => OpenFile(_set?.FolderPath)));

        var help = new ToolStripMenuItem("ヘルプ(&H)");
        help.DropDownItems.Add(new ToolStripMenuItem("このアプリについて(&A)", null, (_, _) => ShowAbout()));

        menu.Items.AddRange(new ToolStripItem[] { file, view, help });
        MainMenuStrip = menu;
        return menu;
    }

    private ToolStrip BuildToolBar()
    {
        var bar = new ToolStrip
        {
            Dock = DockStyle.Top,
            GripStyle = ToolStripGripStyle.Hidden,
            BackColor = AppTheme.Bg,
            Padding = new Padding(6, 4, 6, 4),
            Renderer = new ToolStripProfessionalRenderer(),
        };
        bar.Items.Add(new ToolStripLabel("調査結果:") { ForeColor = AppTheme.Ink2 });
        bar.Items.Add(_folderCombo);
        bar.Items.Add(new ToolStripLabel("編:") { ForeColor = AppTheme.Ink2 });
        bar.Items.Add(_setCombo);
        bar.Items.Add(new ToolStripSeparator());
        bar.Items.Add(new ToolStripButton("再読み込み", null, (_, _) => ReloadCurrent()) { DisplayStyle = ToolStripItemDisplayStyle.Text });
        bar.Items.Add(new ToolStripButton("フォルダーを開く...", null, (_, _) => BrowseFolder()) { DisplayStyle = ToolStripItemDisplayStyle.Text });
        bar.Items.Add(new ToolStripSeparator());
        bar.Items.Add(_statusLabel);

        _folderCombo.SelectedIndexChanged += (_, _) => OnFolderChanged();
        _setCombo.SelectedIndexChanged += (_, _) => OnSetChanged();
        return bar;
    }

    // ───────────────────────────── 概要タブ

    private TabPage BuildOverviewTab()
    {
        var page = new TabPage("① 概要") { BackColor = AppTheme.Bg2, Padding = new Padding(10) };

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            BackColor = AppTheme.Bg2,
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 96));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 172));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));

        _statsFlow.Dock = DockStyle.Fill;
        _statsFlow.BackColor = AppTheme.Bg2;
        _statsFlow.Padding = new Padding(0, 0, 0, 6);
        _statsFlow.WrapContents = false;
        _statsFlow.AutoScroll = false;
        layout.Controls.Add(_statsFlow, 0, 0);

        AppTheme.StyleGrid(_metaGrid);
        _metaGrid.Dock = DockStyle.Fill;
        _metaGrid.ColumnHeadersVisible = false;
        _metaGrid.Columns.Add("k", "項目");
        _metaGrid.Columns.Add("v", "内容");
        _metaGrid.Columns[0].Width = 150;
        _metaGrid.Columns[0].DefaultCellStyle.BackColor = AppTheme.Bg2;
        _metaGrid.Columns[0].DefaultCellStyle.Font = AppTheme.Body(FontStyle.Bold);
        _metaGrid.Columns[1].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
        _metaGrid.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        _metaGrid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
        layout.Controls.Add(WrapWithHeader("文書情報", _metaGrid), 0, 1);

        var deadlineHost = new Panel { Dock = DockStyle.Fill, BackColor = AppTheme.Bg };
        AppTheme.StyleGrid(_deadlineGrid);
        _deadlineGrid.Dock = DockStyle.Fill;
        _deadlineGrid.Columns.Add("date", "期日");
        _deadlineGrid.Columns.Add("state", "状態");
        _deadlineGrid.Columns.Add("kind", "区分");
        _deadlineGrid.Columns.Add("where", "場所");
        _deadlineGrid.Columns.Add("text", "内容");
        _deadlineGrid.Columns[0].Width = 100;
        _deadlineGrid.Columns[1].Width = 128;
        _deadlineGrid.Columns[2].Width = 90;
        _deadlineGrid.Columns[3].Width = 230;
        _deadlineGrid.Columns[4].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
        _deadlineGrid.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        _deadlineGrid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
        _deadlineGrid.CellDoubleClick += (_, e) => JumpFromDeadline(e.RowIndex);
        deadlineHost.Controls.Add(_deadlineGrid);

        _futureOnly.CheckedChanged += (_, _) => PopulateDeadlines();
        layout.Controls.Add(WrapWithHeader($"期日のある記述（本日 {DateOnly.FromDateTime(DateTime.Today):yyyy-MM-dd} 基準・ダブルクリックで該当箇所へ）", deadlineHost, _futureOnly), 0, 2);

        _fileLabel.Dock = DockStyle.Fill;
        _fileLabel.ForeColor = AppTheme.Ink2;
        _fileLabel.Font = AppTheme.Small();
        _fileLabel.TextAlign = ContentAlignment.MiddleLeft;
        _fileLabel.Padding = new Padding(4, 4, 4, 4);
        layout.Controls.Add(_fileLabel, 0, 3);

        page.Controls.Add(layout);
        return page;
    }

    private static Control WrapWithHeader(string title, Control content, Control? extra = null)
    {
        var host = new Panel { Dock = DockStyle.Fill, BackColor = AppTheme.Bg, Padding = new Padding(1) };
        var header = new Panel { Dock = DockStyle.Top, Height = 28, BackColor = AppTheme.Bg2 };
        var label = new Label
        {
            Text = title,
            Dock = DockStyle.Fill,
            Font = AppTheme.Body(FontStyle.Bold),
            ForeColor = AppTheme.Accent,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(8, 0, 0, 0),
        };
        header.Controls.Add(label);
        if (extra is not null)
        {
            extra.Dock = DockStyle.Right;
            extra.Padding = new Padding(0, 5, 8, 0);
            header.Controls.Add(extra);
            extra.BringToFront();
        }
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

    private Control MakeStatCard(string caption, string value, Color color)
    {
        var card = new Panel
        {
            Width = 148,
            Height = 76,
            BackColor = AppTheme.Bg,
            Margin = new Padding(0, 0, 10, 0),
        };
        card.Controls.Add(new Label
        {
            Text = value,
            Dock = DockStyle.Fill,
            Font = AppTheme.Heading(18f),
            ForeColor = color,
            TextAlign = ContentAlignment.MiddleCenter,
        });
        card.Controls.Add(new Label
        {
            Text = caption,
            Dock = DockStyle.Bottom,
            Height = 22,
            Font = AppTheme.Small(),
            ForeColor = AppTheme.Ink2,
            TextAlign = ContentAlignment.MiddleCenter,
        });
        card.Paint += (_, e) =>
        {
            using var pen = new Pen(AppTheme.Line);
            e.Graphics.DrawRectangle(pen, 0, 0, card.Width - 1, card.Height - 1);
            using var accent = new SolidBrush(color);
            e.Graphics.FillRectangle(accent, 0, 0, card.Width, 3);
        };
        return card;
    }

    // ───────────────────────────── 技術仕様書タブ

    private TabPage BuildSpecTab()
    {
        var page = new TabPage("② 技術仕様書") { BackColor = AppTheme.Bg2, Padding = new Padding(8) };
        _specSplit = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
            BackColor = AppTheme.Line,
        };

        var left = new Panel { Dock = DockStyle.Fill, BackColor = AppTheme.Bg };
        _chapterTree.Dock = DockStyle.Fill;
        _chapterTree.BorderStyle = BorderStyle.None;
        _chapterTree.HideSelection = false;
        _chapterTree.Font = AppTheme.Body();
        _chapterTree.ItemHeight = (int)(22 * AppTheme.Scale);
        _chapterTree.AfterSelect += (_, e) => OnChapterSelected(e.Node);
        var filterPanel = new Panel { Dock = DockStyle.Top, Height = 30, BackColor = AppTheme.Bg };
        _chapterFilter.Dock = DockStyle.Fill;
        _chapterFilter.PlaceholderText = "目次を絞り込む";
        _chapterFilter.BorderStyle = BorderStyle.FixedSingle;
        _chapterFilter.TextChanged += (_, _) => PopulateChapterTree(_chapterFilter.Text);
        filterPanel.Controls.Add(_chapterFilter);
        filterPanel.Padding = new Padding(4, 4, 4, 2);
        left.Controls.Add(_chapterTree);
        left.Controls.Add(filterPanel);
        _specSplit.Panel1.Controls.Add(WrapWithHeader("目次", left));

        var right = new Panel { Dock = DockStyle.Fill, BackColor = AppTheme.Bg };
        _docView.Dock = DockStyle.Fill;
        right.Controls.Add(_docView);

        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 36,
            BackColor = AppTheme.Bg2,
            Padding = new Padding(6, 5, 6, 5),
        };
        actions.Controls.Add(MakeButton("この章をコピー", () =>
        {
            var text = _docView.BuildPlainText();
            if (text.Length > 0)
            {
                Clipboard.SetText(text);
                SetStatus("章の本文をクリップボードにコピーしました。");
            }
        }));
        actions.Controls.Add(MakeButton("HTML 版を開く", () => OpenFile(_set?.SpecPath)));
        right.Controls.Add(actions);

        _chapterTitle.Dock = DockStyle.Top;
        _chapterTitle.Height = 0;
        right.Controls.Add(_chapterTitle);
        _specSplit.Panel2.Controls.Add(right);

        page.Controls.Add(_specSplit);
        return page;
    }

    // ───────────────────────────── パラメータタブ

    private TabPage BuildParameterTab()
    {
        var page = new TabPage("③ パラメータ") { BackColor = AppTheme.Bg2, Padding = new Padding(8) };

        var filter = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 40,
            BackColor = AppTheme.Bg,
            Padding = new Padding(8, 8, 8, 6),
            WrapContents = false,
        };
        filter.Controls.Add(MakeLabel("区分:"));
        filter.Controls.Add(_groupCombo);
        filter.Controls.Add(MakeLabel("　検索:"));
        filter.Controls.Add(_paramSearch);
        filter.Controls.Add(_onlyUnconfirmed);
        filter.Controls.Add(_onlyFixed);
        filter.Controls.Add(MakeButton("クリア", () =>
        {
            _suspend = true;
            _groupCombo.SelectedIndex = 0;
            _paramSearch.Text = string.Empty;
            _onlyUnconfirmed.Checked = false;
            _onlyFixed.Checked = false;
            _suspend = false;
            PopulateParameters();
        }));
        filter.Controls.Add(MakeButton("CSV 出力", ExportParameters));
        filter.Controls.Add(_paramCount);
        _groupCombo.SelectedIndexChanged += (_, _) => PopulateParameters();
        _paramSearch.TextChanged += (_, _) => PopulateParameters();
        _onlyUnconfirmed.CheckedChanged += (_, _) => PopulateParameters();
        _onlyFixed.CheckedChanged += (_, _) => PopulateParameters();

        _paramSplit = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Horizontal,
            BackColor = AppTheme.Line,
        };
        AppTheme.StyleGrid(_paramGrid);
        _paramGrid.Dock = DockStyle.Fill;
        _paramGrid.SelectionChanged += (_, _) => ShowParameterDetail();
        _paramGrid.CellDoubleClick += (_, e) => OnParameterDoubleClick(e);
        _paramSplit.Panel1.Controls.Add(_paramGrid);

        _paramDetail.Dock = DockStyle.Fill;
        _paramDetail.ReadOnly = true;
        _paramDetail.BorderStyle = BorderStyle.None;
        _paramDetail.BackColor = AppTheme.Bg;
        _paramDetail.Font = AppTheme.Body();
        _paramSplit.Panel2.Controls.Add(WrapWithHeader("選択中のパラメータ（出典セルをダブルクリックすると出典タブへ移動）", _paramDetail));

        page.Controls.Add(_paramSplit);
        page.Controls.Add(filter);
        return page;
    }

    // ───────────────────────────── 出典タブ

    private TabPage BuildSourceTab()
    {
        var page = new TabPage("④ 出典") { BackColor = AppTheme.Bg2, Padding = new Padding(8) };

        var filter = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 40,
            BackColor = AppTheme.Bg,
            Padding = new Padding(8, 8, 8, 6),
            WrapContents = false,
        };
        filter.Controls.Add(MakeLabel("取得方法:"));
        filter.Controls.Add(_methodCombo);
        filter.Controls.Add(MakeLabel("　検索:"));
        filter.Controls.Add(_sourceSearch);
        filter.Controls.Add(MakeButton("ブラウザーで開く", OpenSelectedSourceUrl));
        filter.Controls.Add(MakeButton("URL をコピー", CopySelectedSourceUrl));
        filter.Controls.Add(MakeButton("CSV 出力", ExportSources));
        filter.Controls.Add(_sourceCount);
        _methodCombo.SelectedIndexChanged += (_, _) => PopulateSources();
        _sourceSearch.TextChanged += (_, _) => PopulateSources();

        _sourceSplit = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Horizontal,
            BackColor = AppTheme.Line,
        };
        AppTheme.StyleGrid(_sourceGrid);
        _sourceGrid.Dock = DockStyle.Fill;
        _sourceGrid.Columns.Add("id", "出典ID");
        _sourceGrid.Columns.Add("title", "原題");
        _sourceGrid.Columns.Add("date", "文書更新日");
        _sourceGrid.Columns.Add("method", "取得方法");
        _sourceGrid.Columns.Add("url", "URL");
        _sourceGrid.Columns[0].Width = 80;
        _sourceGrid.Columns[1].Width = 330;
        _sourceGrid.Columns[2].Width = 110;
        _sourceGrid.Columns[3].Width = 110;
        _sourceGrid.Columns[4].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
        _sourceGrid.SelectionChanged += (_, _) => ShowSourceDetail();
        _sourceGrid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0) OpenSelectedSourceUrl();
        };
        _sourceSplit.Panel1.Controls.Add(_sourceGrid);

        _sourceDetail.Dock = DockStyle.Fill;
        _sourceDetail.ReadOnly = true;
        _sourceDetail.BorderStyle = BorderStyle.None;
        _sourceDetail.BackColor = AppTheme.Bg;
        _sourceDetail.Font = AppTheme.Body();
        _sourceSplit.Panel2.Controls.Add(WrapWithHeader("選択中の出典（行をダブルクリックすると既定のブラウザーで開く）", _sourceDetail));

        page.Controls.Add(_sourceSplit);
        page.Controls.Add(filter);
        return page;
    }

    // ───────────────────────────── 横断検索タブ

    private TabPage BuildSearchTab()
    {
        var page = new TabPage("⑤ 横断検索") { BackColor = AppTheme.Bg2, Padding = new Padding(8) };

        var bar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 40,
            BackColor = AppTheme.Bg,
            Padding = new Padding(8, 8, 8, 6),
            WrapContents = false,
        };
        bar.Controls.Add(MakeLabel("キーワード（空白区切りで AND）:"));
        bar.Controls.Add(_globalSearch);
        bar.Controls.Add(MakeButton("検索", RunGlobalSearch));
        bar.Controls.Add(MakeLabel("　種別:"));
        bar.Controls.Add(_kindCombo);
        bar.Controls.Add(_hitCount);
        _kindCombo.Items.AddRange(new object[] { "すべて", "技術仕様書", "パラメータ", "出典" });
        _kindCombo.SelectedIndex = 0;
        _kindCombo.SelectedIndexChanged += (_, _) => RunGlobalSearch();
        _globalSearch.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                RunGlobalSearch();
            }
        };

        AppTheme.StyleGrid(_hitGrid);
        _hitGrid.Dock = DockStyle.Fill;
        _hitGrid.Columns.Add("kind", "種別");
        _hitGrid.Columns.Add("loc", "場所");
        _hitGrid.Columns.Add("title", "見出し");
        _hitGrid.Columns.Add("snippet", "抜粋");
        _hitGrid.Columns[0].Width = 90;
        _hitGrid.Columns[1].Width = 210;
        _hitGrid.Columns[2].Width = 260;
        _hitGrid.Columns[3].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
        _hitGrid.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        _hitGrid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
        _hitGrid.CellDoubleClick += (_, e) => JumpFromHit(e.RowIndex);

        page.Controls.Add(WrapWithHeader("検索結果（ダブルクリックで該当箇所へ移動）", _hitGrid));
        page.Controls.Add(bar);
        return page;
    }

    // ───────────────────────────── 更新確認タブ

    private TabPage BuildUpdateTab()
    {
        var page = new TabPage("⑥ 更新確認（MS Learn）") { BackColor = AppTheme.Bg2 };
        page.Controls.Add(_updateView);
        return page;
    }

    // ───────────────────────────── 部品

    private static Label MakeLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Padding = new Padding(0, 5, 2, 0),
        ForeColor = AppTheme.Ink2,
    };

    private static Button MakeButton(string text, Action onClick)
    {
        var b = new Button
        {
            Text = text,
            AutoSize = true,
            FlatStyle = FlatStyle.System,
            Margin = new Padding(6, 0, 0, 0),
            Padding = new Padding(6, 1, 6, 1),
        };
        b.Click += (_, _) => onClick();
        return b;
    }

    private void ApplySplitterDistances()
    {
        SafeSetSplitter(_specSplit, (int)(Math.Max(260, Width * 0.24)));
        SafeSetSplitter(_paramSplit, (int)(Math.Max(320, (Height - 220) * 0.62)));
        SafeSetSplitter(_sourceSplit, (int)(Math.Max(300, (Height - 220) * 0.58)));
        _updateView.SetSplitterDistance((int)Math.Max(300, (Height - 220) * 0.55));
    }

    private static void SafeSetSplitter(SplitContainer split, int distance)
    {
        try
        {
            int min = split.Panel1MinSize;
            int max = (split.Orientation == Orientation.Vertical ? split.Width : split.Height) - split.Panel2MinSize - split.SplitterWidth;
            if (max <= min) return;
            split.SplitterDistance = Math.Clamp(distance, min, max);
        }
        catch (InvalidOperationException)
        {
            // レイアウト確定前は無視する
        }
        catch (ArgumentOutOfRangeException)
        {
        }
    }

    // ───────────────────────────── データ読み込み

    private void InitializeData()
    {
        _rootFolder = ResolveRoot();
        _folders = DatasetLoader.Discover(_rootFolder);

        if (_folders.Count == 0)
        {
            SetStatus($"調査結果フォルダーが見つかりません（探索先: {_rootFolder}）。［ファイル］→［フォルダーを開く］で指定してください。");
            return;
        }

        _suspend = true;
        _folderCombo.Items.Clear();
        foreach (var f in _folders) _folderCombo.Items.Add(f.ToString());

        int index = 0;
        if (_settings.LastFolder.Length > 0)
        {
            int saved = _folders.FindIndex(f => string.Equals(f.Path, _settings.LastFolder, StringComparison.OrdinalIgnoreCase));
            if (saved >= 0) index = saved;
        }
        else
        {
            int entra = _folders.FindIndex(f => f.FolderName.Contains("entra-ad", StringComparison.OrdinalIgnoreCase));
            if (entra >= 0) index = entra;
        }
        _folderCombo.SelectedIndex = index;
        _suspend = false;
        OnFolderChanged();
    }

    private string ResolveRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "entra-ad-spec-sheets"))) return dir.FullName;
            dir = dir.Parent;
        }
        var desktop = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Calude");
        return Directory.Exists(desktop) ? desktop : AppContext.BaseDirectory;
    }

    private void OnFolderChanged()
    {
        if (_suspend) return;
        int i = _folderCombo.SelectedIndex;
        if (i < 0 || i >= _folders.Count) return;

        var folder = _folders[i];
        _suspend = true;
        _setCombo.Items.Clear();
        foreach (var s in folder.Sets) _setCombo.Items.Add(s.Name);
        _setCombo.SelectedIndex = folder.Sets.Count > 0 ? 0 : -1;
        _suspend = false;

        _settings.LastFolder = folder.Path;
        _settings.Save();
        OnSetChanged();
    }

    private void OnSetChanged()
    {
        if (_suspend) return;
        int fi = _folderCombo.SelectedIndex;
        int si = _setCombo.SelectedIndex;
        if (fi < 0 || fi >= _folders.Count || si < 0 || si >= _folders[fi].Sets.Count) return;

        UseWaitCursor = true;
        try
        {
            _set = DatasetLoader.Load(_folders[fi].Sets[si]);
            _index = SearchIndex.Build(_set);
            _deadlines = DeadlineScanner.Scan(_set);
            PopulateAll();
        }
        catch (IOException ex)
        {
            MessageBox.Show(this, "読み込みに失敗しました。\n" + ex.Message, "調査結果ビューアー",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            UseWaitCursor = false;
        }
    }

    private void ReloadCurrent()
    {
        if (_set is null) return;
        DatasetLoader.Load(_set, force: true);
        _index = SearchIndex.Build(_set);
        _deadlines = DeadlineScanner.Scan(_set);
        PopulateAll();
        SetStatus("再読み込みしました。");
    }

    private void BrowseFolder()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "調査結果（01_技術仕様書 / 02_パラメータシート / 03_出典一覧表）が入ったフォルダーを選択してください。",
            UseDescriptionForTitle = true,
            SelectedPath = _set?.FolderPath ?? _rootFolder,
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        var folder = DatasetLoader.Inspect(dialog.SelectedPath);
        if (folder is null)
        {
            MessageBox.Show(this, "このフォルダーには技術仕様書・パラメータシートの HTML が見つかりませんでした。",
                "調査結果ビューアー", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        int existing = _folders.FindIndex(f => string.Equals(f.Path, folder.Path, StringComparison.OrdinalIgnoreCase));
        if (existing < 0)
        {
            _folders.Add(folder);
            _folderCombo.Items.Add(folder.ToString());
            existing = _folders.Count - 1;
        }
        _folderCombo.SelectedIndex = existing;
    }

    private void PopulateAll()
    {
        PopulateOverview();
        PopulateChapterTree(_chapterFilter.Text);
        PopulateGroupCombo();
        PopulateParameters();
        PopulateMethodCombo();
        PopulateSources();
        _updateView.Bind(_set, CurrentDatasetKey());
        _hitGrid.Rows.Clear();
        _hitCount.Text = string.Empty;

        var parts = new List<string>();
        if (_set?.Spec is not null) parts.Add($"技術仕様書 {_set.Spec.Chapters.Count} 章");
        if (_set?.Parameters is not null) parts.Add($"パラメータ {_set.Parameters.Rows.Count} 行");
        if (_set?.Sources is not null) parts.Add($"出典 {_set.Sources.Entries.Count} 件");
        _statusLabel.Text = string.Join("　/　", parts);
        SetStatus($"{_set?.Name} を読み込みました。");
    }

    private void SetStatus(string text) => _statusText.Text = text;

    /// <summary>スナップショットの保存先を分けるためのキー（フォルダー名＋編番号）。</summary>
    private string CurrentDatasetKey()
    {
        if (_set is null) return "default";
        var folder = Path.GetFileName(_set.FolderPath.TrimEnd(Path.DirectorySeparatorChar));
        int index = _setCombo.SelectedIndex >= 0 ? _setCombo.SelectedIndex : 0;
        return SpecViewer.Core.Learn.SnapshotStore.KeyFor(folder, index);
    }

    // ───────────────────────────── 概要

    private void PopulateOverview()
    {
        _statsFlow.Controls.Clear();
        if (_set is null) return;

        var spec = _set.Spec;
        var pars = _set.Parameters;
        var srcs = _set.Sources;

        _statsFlow.Controls.Add(MakeStatCard("章", (spec?.Chapters.Count ?? 0).ToString(), AppTheme.Accent));
        _statsFlow.Controls.Add(MakeStatCard("表", (spec?.TableCount ?? 0).ToString(), AppTheme.Accent));
        _statsFlow.Controls.Add(MakeStatCard("パラメータ", (pars?.Rows.Count ?? 0).ToString(), AppTheme.Accent2));
        _statsFlow.Controls.Add(MakeStatCard("区分", (pars?.Groups.Count ?? 0).ToString(), AppTheme.Accent2));
        _statsFlow.Controls.Add(MakeStatCard("未確認", (pars?.UnconfirmedCount ?? 0).ToString(), AppTheme.OverdueFore));
        _statsFlow.Controls.Add(MakeStatCard("変更不可", (pars?.FixedCount ?? 0).ToString(), AppTheme.Ink2));
        _statsFlow.Controls.Add(MakeStatCard("出典", (srcs?.Entries.Count ?? 0).ToString(), AppTheme.Accent));
        int snippet = srcs?.Entries.Count(e => e.Method.Contains("スニペット")) ?? 0;
        _statsFlow.Controls.Add(MakeStatCard("要再確認の出典", snippet.ToString(), snippet > 0 ? AppTheme.WarnLine : AppTheme.Ink2));

        _metaGrid.Rows.Clear();
        var meta = spec?.Meta ?? pars?.Meta;
        if (meta is not null)
        {
            foreach (var kv in meta) _metaGrid.Rows.Add(kv.Key, kv.Value);
        }
        if (_set.Spec is not null) _metaGrid.Rows.Add("技術仕様書", _set.Spec.Title);
        if (_set.Parameters is not null) _metaGrid.Rows.Add("パラメータシート", _set.Parameters.Title);
        if (_set.Sources is not null) _metaGrid.Rows.Add("出典一覧表", _set.Sources.Title);
        _metaGrid.ClearSelection();

        PopulateDeadlines();

        var files = new List<string>();
        if (_set.SpecPath is not null) files.Add(Path.GetFileName(_set.SpecPath));
        if (_set.ParameterPath is not null) files.Add(Path.GetFileName(_set.ParameterPath));
        if (_set.SourcePath is not null) files.Add(Path.GetFileName(_set.SourcePath));
        _fileLabel.Text = $"読み込み元: {_set.FolderPath}　［{string.Join(" / ", files)}］";
    }

    private void PopulateDeadlines()
    {
        _deadlineGrid.Rows.Clear();
        var today = DateOnly.FromDateTime(DateTime.Today);
        foreach (var item in _deadlines)
        {
            if (_futureOnly.Checked && item.DaysFrom(today) < 0) continue;

            int index = _deadlineGrid.Rows.Add(
                item.Date.ToString("yyyy-MM-dd"),
                item.StatusLabel(today),
                item.Kind == HitKind.Chapter ? "技術仕様書" : "パラメータ",
                item.Where,
                item.Text);

            var row = _deadlineGrid.Rows[index];
            row.Tag = item;
            int days = item.DaysFrom(today);
            if (days < 0)
            {
                row.DefaultCellStyle.ForeColor = Color.Gray;
            }
            else if (days <= 30)
            {
                row.DefaultCellStyle.BackColor = AppTheme.TagBg;
                row.DefaultCellStyle.ForeColor = AppTheme.OverdueFore;
                row.Cells[1].Style.Font = AppTheme.Body(FontStyle.Bold);
            }
            else if (days <= 120)
            {
                row.DefaultCellStyle.BackColor = AppTheme.WarnBg;
            }
        }
        _deadlineGrid.ClearSelection();
    }

    private void JumpFromDeadline(int rowIndex)
    {
        if (rowIndex < 0 || rowIndex >= _deadlineGrid.Rows.Count) return;
        if (_deadlineGrid.Rows[rowIndex].Tag is not DeadlineItem item) return;

        if (item.Kind == HitKind.Chapter) JumpToChapter(item.Key, item.Date.ToString("yyyy-MM-dd"));
        else JumpToParameter(item.Key);
    }

    // ───────────────────────────── 技術仕様書

    private void PopulateChapterTree(string filter)
    {
        _chapterTree.BeginUpdate();
        _chapterTree.Nodes.Clear();
        if (_set?.Spec is not null)
        {
            foreach (var ch in _set.Spec.Chapters)
            {
                if (filter.Length > 0 && ch.SearchText.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;

                var node = new TreeNode(ch.Title) { Tag = ch };
                foreach (var section in ch.Sections)
                {
                    node.Nodes.Add(new TreeNode(section) { Tag = ch });
                }
                _chapterTree.Nodes.Add(node);
            }
        }
        _chapterTree.EndUpdate();

        if (_chapterTree.Nodes.Count > 0)
        {
            _chapterTree.SelectedNode = _chapterTree.Nodes[0];
        }
        else
        {
            _docView.ClearContent();
        }
    }

    private void OnChapterSelected(TreeNode? node)
    {
        if (node?.Tag is not DocChapter ch) return;
        _docView.ShowChapter(ch);
        if (node.Parent is not null) _docView.ScrollToTerm(node.Text);
    }

    private void JumpToChapter(string anchor, string? term = null)
    {
        if (_set?.Spec is null) return;
        _tabs.SelectedIndex = 1;

        foreach (TreeNode node in _chapterTree.Nodes)
        {
            if (node.Tag is DocChapter ch && (ch.Anchor == anchor || ch.Title == anchor))
            {
                _chapterTree.SelectedNode = node;
                _docView.ShowChapter(ch);
                if (!string.IsNullOrEmpty(term)) _docView.ScrollToTerm(term);
                return;
            }
        }
        SetStatus("対象の章が目次の絞り込みで隠れています。絞り込みを消してから選択してください。");
    }

    // ───────────────────────────── パラメータ

    private void PopulateGroupCombo()
    {
        _suspend = true;
        _groupCombo.Items.Clear();
        _groupCombo.Items.Add("すべての区分");
        if (_set?.Parameters is not null)
        {
            foreach (var g in _set.Parameters.Groups) _groupCombo.Items.Add(g.ToString());
        }
        _groupCombo.SelectedIndex = 0;
        _suspend = false;
    }

    private void PopulateParameters()
    {
        if (_suspend) return;
        _paramGrid.SuspendLayout();
        _paramGrid.Rows.Clear();
        _paramGrid.Columns.Clear();

        var sheet = _set?.Parameters;
        if (sheet is null || sheet.Columns.Count == 0)
        {
            _paramGrid.ResumeLayout();
            _paramCount.Text = string.Empty;
            return;
        }

        foreach (var col in sheet.Columns)
        {
            int i = _paramGrid.Columns.Add("c" + _paramGrid.Columns.Count, col);
            var c = _paramGrid.Columns[i];
            c.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
            c.Width = col switch
            {
                "ID" => 90,
                "パラメータ" => 250,
                "既定値" => 150,
                "単位" => 60,
                "適用スコープ" => 120,
                "出典" => 90,
                _ => 330,
            };
            if (col.Contains("範囲") || col.Contains("上限"))
            {
                c.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            }
        }
        _paramGrid.Columns.Add("flags", "バッジ");
        _paramGrid.Columns[^1].Width = 110;

        string groupCode = string.Empty;
        if (_groupCombo.SelectedIndex > 0 && _set?.Parameters is not null)
        {
            groupCode = _set.Parameters.Groups[_groupCombo.SelectedIndex - 1].Code;
        }
        var terms = SearchIndex.SplitTerms(_paramSearch.Text);

        int shown = 0;
        foreach (var row in sheet.Rows)
        {
            if (groupCode.Length > 0 && !string.Equals(row.GroupCode, groupCode, StringComparison.OrdinalIgnoreCase)) continue;
            if (_onlyUnconfirmed.Checked && !row.IsUnconfirmed) continue;
            if (_onlyFixed.Checked && !row.IsFixed) continue;
            if (terms.Length > 0 && !terms.All(t => row.SearchText.Contains(t, StringComparison.OrdinalIgnoreCase))) continue;

            var values = new object[sheet.Columns.Count + 1];
            for (int i = 0; i < sheet.Columns.Count; i++) values[i] = row.Cell(i);
            values[^1] = string.Join(" ", row.Tags);

            int index = _paramGrid.Rows.Add(values);
            _paramGrid.Rows[index].Tag = row;
            if (row.IsUnconfirmed)
            {
                _paramGrid.Rows[index].Cells[^1].Style.BackColor = AppTheme.WarnBg;
                _paramGrid.Rows[index].Cells[^1].Style.ForeColor = Color.FromArgb(0x7A, 0x5A, 0x12);
                _paramGrid.Rows[index].Cells[^1].Style.Font = AppTheme.Body(FontStyle.Bold);
            }
            else if (row.IsFixed)
            {
                _paramGrid.Rows[index].Cells[^1].Style.BackColor = AppTheme.TagBg;
                _paramGrid.Rows[index].Cells[^1].Style.ForeColor = AppTheme.OverdueFore;
            }
            shown++;
        }

        _paramGrid.ResumeLayout();
        _paramCount.Text = $"　{shown} / {sheet.Rows.Count} 行";
        _paramGrid.ClearSelection();
        if (_paramGrid.Rows.Count > 0) _paramGrid.Rows[0].Selected = true;
        ShowParameterDetail();
    }

    private void ShowParameterDetail()
    {
        _paramDetail.Clear();
        if (_paramGrid.SelectedRows.Count == 0) return;
        if (_paramGrid.SelectedRows[0].Tag is not ParameterRow row) return;
        var sheet = _set?.Parameters;
        if (sheet is null) return;

        AppendHeading(_paramDetail, $"{row.Id}　{(row.Cells.Count > 1 ? row.Cells[1] : string.Empty)}");
        AppendField(_paramDetail, "区分", $"{row.GroupCode}　{row.GroupLabel}");
        for (int i = 0; i < sheet.Columns.Count; i++)
        {
            if (i == 0 || i == 1) continue;
            AppendField(_paramDetail, sheet.Columns[i], row.Cell(i));
        }
        if (row.Tags.Count > 0) AppendField(_paramDetail, "バッジ", string.Join(" / ", row.Tags));

        int srcCol = sheet.SourceColumnIndex;
        if (srcCol >= 0 && _set?.Sources is not null)
        {
            foreach (var id in row.Cell(srcCol).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var entry = _set.Sources.Find(id);
                if (entry is null) continue;
                AppendField(_paramDetail, $"出典 {entry.Id}", $"{entry.Title}（{entry.Updated}／{entry.Method}）\n{entry.PrimaryUrl}");
            }
        }
        _paramDetail.SelectionStart = 0;
        _paramDetail.ScrollToCaret();
    }

    private void OnParameterDoubleClick(DataGridViewCellEventArgs e)
    {
        if (e.RowIndex < 0 || _set?.Parameters is null) return;
        if (_paramGrid.Rows[e.RowIndex].Tag is not ParameterRow row) return;

        int srcCol = _set.Parameters.SourceColumnIndex;
        if (srcCol >= 0 && e.ColumnIndex == srcCol)
        {
            var first = row.Cell(srcCol).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
            if (!string.IsNullOrEmpty(first) && _set.Sources?.Find(first) is not null)
            {
                JumpToSource(first);
            }
        }
    }

    private void JumpToParameter(string id)
    {
        _tabs.SelectedIndex = 2;
        _suspend = true;
        _groupCombo.SelectedIndex = 0;
        _paramSearch.Text = string.Empty;
        _onlyUnconfirmed.Checked = false;
        _onlyFixed.Checked = false;
        _suspend = false;
        PopulateParameters();

        foreach (DataGridViewRow row in _paramGrid.Rows)
        {
            if (row.Tag is ParameterRow p && string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase))
            {
                row.Selected = true;
                _paramGrid.FirstDisplayedScrollingRowIndex = row.Index;
                ShowParameterDetail();
                return;
            }
        }
    }

    // ───────────────────────────── 出典

    private void PopulateMethodCombo()
    {
        _suspend = true;
        _methodCombo.Items.Clear();
        _methodCombo.Items.Add("すべて");
        if (_set?.Sources is not null)
        {
            foreach (var m in _set.Sources.Entries.Select(e => e.Method).Where(m => m.Length > 0).Distinct().OrderBy(m => m))
            {
                _methodCombo.Items.Add(m);
            }
        }
        _methodCombo.SelectedIndex = 0;
        _suspend = false;
    }

    private void PopulateSources()
    {
        if (_suspend) return;
        _sourceGrid.Rows.Clear();
        var list = _set?.Sources;
        if (list is null)
        {
            _sourceCount.Text = string.Empty;
            return;
        }

        string method = _methodCombo.SelectedIndex > 0 ? (_methodCombo.SelectedItem?.ToString() ?? string.Empty) : string.Empty;
        var terms = SearchIndex.SplitTerms(_sourceSearch.Text);

        int shown = 0;
        foreach (var e in list.Entries)
        {
            if (method.Length > 0 && e.Method != method) continue;
            if (terms.Length > 0 && !terms.All(t => e.SearchText.Contains(t, StringComparison.OrdinalIgnoreCase))) continue;

            int index = _sourceGrid.Rows.Add(e.Id, e.Title, e.Updated, e.Method, e.PrimaryUrl);
            _sourceGrid.Rows[index].Tag = e;
            if (e.Method.Contains("スニペット"))
            {
                _sourceGrid.Rows[index].Cells[3].Style.BackColor = AppTheme.WarnBg;
                _sourceGrid.Rows[index].Cells[3].Style.ForeColor = Color.FromArgb(0x7A, 0x5A, 0x12);
                _sourceGrid.Rows[index].Cells[3].Style.Font = AppTheme.Body(FontStyle.Bold);
            }
            shown++;
        }
        _sourceCount.Text = $"　{shown} / {list.Entries.Count} 件";
        _sourceGrid.ClearSelection();
        if (_sourceGrid.Rows.Count > 0) _sourceGrid.Rows[0].Selected = true;
        ShowSourceDetail();
    }

    private void ShowSourceDetail()
    {
        _sourceDetail.Clear();
        if (_sourceGrid.SelectedRows.Count == 0) return;
        if (_sourceGrid.SelectedRows[0].Tag is not SourceEntry e) return;

        AppendHeading(_sourceDetail, $"{e.Id}　{e.Title}");
        AppendField(_sourceDetail, "文書更新日", e.Updated);
        AppendField(_sourceDetail, "取得方法", e.Method);
        for (int i = 0; i < e.Urls.Count; i++)
        {
            AppendField(_sourceDetail, e.Urls.Count == 1 ? "URL" : $"URL {i + 1}", e.Urls[i]);
        }
        AppendField(_sourceDetail, "主な参照箇所", e.Note);

        if (_set?.Parameters is not null)
        {
            int col = _set.Parameters.SourceColumnIndex;
            if (col >= 0)
            {
                var users = _set.Parameters.Rows
                    .Where(r => r.Cell(col).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                        .Any(id => string.Equals(id, e.Id, StringComparison.OrdinalIgnoreCase)))
                    .Select(r => r.Id).ToList();
                if (users.Count > 0)
                {
                    AppendField(_sourceDetail, $"この出典を根拠にしているパラメータ（{users.Count} 件）", string.Join(", ", users));
                }
            }
        }
        _sourceDetail.SelectionStart = 0;
        _sourceDetail.ScrollToCaret();
    }

    private void JumpToSource(string id)
    {
        _tabs.SelectedIndex = 3;
        _suspend = true;
        _methodCombo.SelectedIndex = 0;
        _sourceSearch.Text = string.Empty;
        _suspend = false;
        PopulateSources();

        foreach (DataGridViewRow row in _sourceGrid.Rows)
        {
            if (row.Tag is SourceEntry e && string.Equals(e.Id, id, StringComparison.OrdinalIgnoreCase))
            {
                row.Selected = true;
                _sourceGrid.FirstDisplayedScrollingRowIndex = row.Index;
                ShowSourceDetail();
                return;
            }
        }
    }

    private void OpenSelectedSourceUrl()
    {
        if (_sourceGrid.SelectedRows.Count == 0) return;
        if (_sourceGrid.SelectedRows[0].Tag is not SourceEntry e || e.PrimaryUrl.Length == 0) return;
        OpenUrl(e.PrimaryUrl);
    }

    private void CopySelectedSourceUrl()
    {
        if (_sourceGrid.SelectedRows.Count == 0) return;
        if (_sourceGrid.SelectedRows[0].Tag is not SourceEntry e || e.Urls.Count == 0) return;
        Clipboard.SetText(string.Join(Environment.NewLine, e.Urls));
        SetStatus($"{e.Id} の URL をコピーしました。");
    }

    // ───────────────────────────── 横断検索

    private void RunGlobalSearch()
    {
        _hitGrid.Rows.Clear();
        if (_index is null) return;

        var hits = _index.Search(_globalSearch.Text);
        string kind = _kindCombo.SelectedItem?.ToString() ?? "すべて";
        foreach (var hit in hits)
        {
            if (kind != "すべて" && hit.KindLabel != kind) continue;
            int index = _hitGrid.Rows.Add(hit.KindLabel, hit.Location, hit.Title, hit.Snippet);
            _hitGrid.Rows[index].Tag = hit;
        }
        _hitCount.Text = $"　{_hitGrid.Rows.Count} 件";
        SetStatus(_hitGrid.Rows.Count == 0 && _globalSearch.Text.Trim().Length > 0
            ? "該当する記述は見つかりませんでした。"
            : $"「{_globalSearch.Text}」の検索結果 {_hitGrid.Rows.Count} 件");
    }

    private void JumpFromHit(int rowIndex)
    {
        if (rowIndex < 0 || rowIndex >= _hitGrid.Rows.Count) return;
        if (_hitGrid.Rows[rowIndex].Tag is not SearchHit hit) return;

        var term = SearchIndex.SplitTerms(_globalSearch.Text).FirstOrDefault();
        switch (hit.Kind)
        {
            case HitKind.Chapter:
                JumpToChapter(hit.Key, term);
                break;
            case HitKind.Parameter:
                JumpToParameter(hit.Key);
                break;
            case HitKind.Source:
                JumpToSource(hit.Key);
                break;
        }
    }

    // ───────────────────────────── 出力・その他

    private void ExportParameters()
    {
        var sheet = _set?.Parameters;
        if (sheet is null)
        {
            SetStatus("パラメータシートが読み込まれていません。");
            return;
        }

        var rows = new List<ParameterRow>();
        foreach (DataGridViewRow row in _paramGrid.Rows)
        {
            if (row.Tag is ParameterRow p) rows.Add(p);
        }
        if (rows.Count == 0) rows = sheet.Rows;

        SaveCsv("パラメータ一覧", CsvWriter.BuildParameterCsv(sheet, rows), rows.Count);
    }

    private void ExportSources()
    {
        var list = _set?.Sources;
        if (list is null)
        {
            SetStatus("出典一覧表が読み込まれていません。");
            return;
        }

        var entries = new List<SourceEntry>();
        foreach (DataGridViewRow row in _sourceGrid.Rows)
        {
            if (row.Tag is SourceEntry e) entries.Add(e);
        }
        if (entries.Count == 0) entries = list.Entries;

        SaveCsv("出典一覧", CsvWriter.BuildSourceCsv(entries), entries.Count);
    }

    private void ExportDeadlines()
    {
        if (_deadlines.Count == 0)
        {
            SetStatus("期日のある記述はありません。");
            return;
        }
        var today = DateOnly.FromDateTime(DateTime.Today);
        var csv = CsvWriter.BuildCsv(
            new[] { "期日", "残日数", "状態", "区分", "場所", "内容" },
            _deadlines.Select(d => (IEnumerable<string>)new[]
            {
                d.Date.ToString("yyyy-MM-dd"),
                d.DaysFrom(today).ToString(),
                d.StatusLabel(today),
                d.Kind == HitKind.Chapter ? "技術仕様書" : "パラメータ",
                d.Where,
                d.Text,
            }));
        SaveCsv("期日一覧", csv, _deadlines.Count);
    }

    private void SaveCsv(string kind, string csv, int count)
    {
        using var dialog = new SaveFileDialog
        {
            Filter = "CSV ファイル (*.csv)|*.csv",
            FileName = $"{SafeName(_set?.Name ?? "調査結果")}_{kind}.csv",
            Title = $"{kind}を CSV で保存",
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            File.WriteAllText(dialog.FileName, csv, new UTF8Encoding(true));
            SetStatus($"{count} 件を書き出しました: {dialog.FileName}");
        }
        catch (IOException ex)
        {
            MessageBox.Show(this, "保存に失敗しました。\n" + ex.Message, "調査結果ビューアー",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private static string SafeName(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return name;
    }

    private void ChangeScale(float delta)
    {
        AppTheme.Scale = delta == 0f ? 1.0f : AppTheme.Scale + delta;
        _settings.Scale = AppTheme.Scale;
        _settings.Save();
        Font = AppTheme.Body();
        AppTheme.StyleGrid(_paramGrid);
        AppTheme.StyleGrid(_sourceGrid);
        AppTheme.StyleGrid(_hitGrid);
        AppTheme.StyleGrid(_deadlineGrid);
        AppTheme.StyleGrid(_metaGrid);
        _chapterTree.Font = AppTheme.Body();
        _chapterTree.ItemHeight = (int)(22 * AppTheme.Scale);
        _paramDetail.Font = AppTheme.Body();
        _sourceDetail.Font = AppTheme.Body();
        PopulateAll();
        SetStatus($"文字の大きさを {AppTheme.Scale:0.0} 倍にしました。");
    }

    private static void AppendHeading(RichTextBox box, string text)
    {
        box.SelectionFont = AppTheme.Heading(11f);
        box.SelectionColor = AppTheme.Accent;
        box.AppendText(text + Environment.NewLine + Environment.NewLine);
    }

    private static void AppendField(RichTextBox box, string label, string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        box.SelectionFont = AppTheme.Body(FontStyle.Bold);
        box.SelectionColor = AppTheme.Ink2;
        box.AppendText(label + "：");
        box.SelectionFont = AppTheme.Body();
        box.SelectionColor = AppTheme.Ink;
        box.AppendText(value + Environment.NewLine);
    }

    private void OpenFile(string? path)
    {
        if (string.IsNullOrEmpty(path) || (!File.Exists(path) && !Directory.Exists(path)))
        {
            SetStatus("開く対象が見つかりません。");
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException)
        {
            MessageBox.Show(this, "開けませんでした。\n" + ex.Message, "調査結果ビューアー",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void OpenUrl(string url)
    {
        if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            SetStatus("http/https 以外の URL は開きません。");
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            SetStatus($"ブラウザーで開きました: {url}");
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException)
        {
            MessageBox.Show(this, "ブラウザーを開けませんでした。\n" + ex.Message, "調査結果ビューアー",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void ShowAbout()
    {
        MessageBox.Show(this,
            """
            調査結果ビューアー v1.0

            Desktop\Calude 配下の調査結果（技術仕様書・パラメータシート・出典一覧表の
            3 点セット HTML）をそのまま読み込んで、章立ての閲覧・パラメータの絞り込み・
            出典の確認・横断検索・期日の確認ができます。

            HTML を直接読むため、元の成果物を更新すれば［再読み込み］で最新になります。
            """,
            "このアプリについて", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }
}
