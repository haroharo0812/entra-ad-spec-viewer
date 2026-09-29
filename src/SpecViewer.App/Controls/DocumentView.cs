using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using SpecViewer.Core.Html;
using SpecViewer.Core.Model;

namespace SpecViewer.App.Controls;

/// <summary>マウスホイールを親のスクロールに渡す読み取り専用 RichTextBox。</summary>
internal sealed class BlockTextBox : RichTextBox
{
    private const int WM_MOUSEWHEEL = 0x020A;

    [DllImport("user32.dll", EntryPoint = "SendMessageW", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_MOUSEWHEEL && Parent is not null)
        {
            SendMessage(Parent.Handle, m.Msg, m.WParam, m.LParam);
            return;
        }
        base.WndProc(ref m);
    }
}

/// <summary>章の内容（段落・箇条書き・表・注記）を描画するパネル。</summary>
internal sealed class DocumentView : UserControl
{
    private readonly FlowLayoutPanel _flow;
    private readonly Label _empty;
    private bool _relayouting;
    private DocChapter? _chapter;

    public DocumentView()
    {
        BackColor = AppTheme.Bg;
        _flow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            BackColor = AppTheme.Bg,
            Padding = new Padding(18, 14, 18, 24),
        };
        _empty = new Label
        {
            Text = "左の目次から章を選んでください。",
            AutoSize = true,
            ForeColor = AppTheme.Ink2,
            Font = AppTheme.Body(),
            Padding = new Padding(8),
        };
        _flow.Controls.Add(_empty);
        Controls.Add(_flow);
        _flow.Resize += (_, _) => RelayoutChildren();
    }

    internal void ShowChapter(DocChapter? chapter)
    {
        _chapter = chapter;
        Rebuild();
    }

    internal void ClearContent() => ShowChapter(null);

    /// <summary>指定語を含む最初のブロックまでスクロールし、その語を選択する。</summary>
    internal void ScrollToTerm(string term)
    {
        if (string.IsNullOrWhiteSpace(term)) return;
        foreach (Control c in _flow.Controls)
        {
            string text = c is RichTextBox rtb ? rtb.Text : c is DataGridView g ? GridText(g) : c.Text;
            int at = text.IndexOf(term, StringComparison.OrdinalIgnoreCase);
            if (at < 0) continue;

            _flow.ScrollControlIntoView(c);
            if (c is RichTextBox r)
            {
                r.SelectionStart = at;
                r.SelectionLength = term.Length;
                r.SelectionBackColor = Color.Yellow;
            }
            return;
        }
    }

    /// <summary>表示中の章をプレーンテキストにする（コピー用）。</summary>
    internal string BuildPlainText()
    {
        if (_chapter is null) return string.Empty;
        var sb = new StringBuilder();
        sb.AppendLine(_chapter.Title).AppendLine();
        AppendBlocks(_chapter.Blocks, sb, string.Empty);
        return sb.ToString();
    }

    private static void AppendBlocks(IEnumerable<DocBlock> blocks, StringBuilder sb, string indent)
    {
        foreach (var b in blocks)
        {
            switch (b.Kind)
            {
                case BlockKind.Heading:
                    sb.AppendLine().AppendLine(indent + b.Text);
                    break;
                case BlockKind.Bullet:
                    sb.AppendLine(indent + "・" + b.Text);
                    break;
                case BlockKind.Numbered:
                    sb.AppendLine(indent + "- " + b.Text);
                    break;
                case BlockKind.Table:
                    sb.AppendLine().AppendLine(b.Table!.ToPlainText()).AppendLine();
                    break;
                case BlockKind.Note:
                case BlockKind.Warning:
                    sb.AppendLine(indent + (b.Kind == BlockKind.Warning ? "【注意】" : "【注記】"));
                    AppendBlocks(b.Children, sb, indent + "  ");
                    break;
                default:
                    sb.AppendLine(indent + b.Text);
                    break;
            }
        }
    }

    private static string GridText(DataGridView grid)
    {
        var sb = new StringBuilder();
        foreach (DataGridViewRow row in grid.Rows)
        {
            foreach (DataGridViewCell cell in row.Cells) sb.Append(cell.Value).Append(' ');
        }
        return sb.ToString();
    }

    private void Rebuild()
    {
        _flow.SuspendLayout();
        foreach (Control c in _flow.Controls.Cast<Control>().ToList())
        {
            _flow.Controls.Remove(c);
            c.Dispose();
        }

        if (_chapter is null)
        {
            _flow.Controls.Add(_empty);
            _flow.ResumeLayout();
            return;
        }

        _flow.Controls.Add(MakeTitle(_chapter.Title));
        AddBlocks(_chapter.Blocks, 0);
        _flow.ResumeLayout();
        RelayoutChildren();
        _flow.AutoScrollPosition = new Point(0, 0);
    }

    private void AddBlocks(IEnumerable<DocBlock> blocks, int indentLevel)
    {
        foreach (var b in blocks)
        {
            switch (b.Kind)
            {
                case BlockKind.Heading:
                    _flow.Controls.Add(MakeHeading(b));
                    break;
                case BlockKind.Table:
                    _flow.Controls.Add(MakeTable(b.Table!));
                    break;
                case BlockKind.Note:
                case BlockKind.Warning:
                    _flow.Controls.Add(MakeBox(b));
                    break;
                default:
                    _flow.Controls.Add(MakeText(b, indentLevel));
                    break;
            }
        }
    }

    private Control MakeTitle(string title)
    {
        return new Label
        {
            Text = title,
            AutoSize = false,
            Height = (int)(34 * AppTheme.Scale),
            Font = AppTheme.Heading(14f),
            ForeColor = AppTheme.Accent,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(0, 0, 0, 4),
            Margin = new Padding(0, 0, 0, 8),
            BorderStyle = BorderStyle.None,
        };
    }

    private Control MakeHeading(DocBlock b)
    {
        return new Label
        {
            Text = b.Text,
            AutoSize = false,
            Height = (int)((b.Level >= 4 ? 24 : 28) * AppTheme.Scale),
            Font = AppTheme.Heading(b.Level >= 4 ? 10f : 11.5f),
            ForeColor = b.Level >= 4 ? AppTheme.Accent2 : AppTheme.Ink,
            TextAlign = ContentAlignment.BottomLeft,
            Margin = new Padding(0, 14, 0, 4),
        };
    }

    private Control MakeText(DocBlock b, int indentLevel)
    {
        var rtb = new BlockTextBox
        {
            BorderStyle = BorderStyle.None,
            ReadOnly = true,
            BackColor = AppTheme.Bg,
            Font = AppTheme.Body(),
            ScrollBars = RichTextBoxScrollBars.None,
            WordWrap = true,
            Margin = new Padding(indentLevel * 16, 2, 0, 6),
            Height = 20,
            TabStop = false,
        };

        string prefix = b.Kind switch
        {
            BlockKind.Bullet => "・",
            BlockKind.Numbered => "◆ ",
            BlockKind.Tagline => "▸ ",
            _ => string.Empty,
        };

        rtb.ContentsResized += (_, e) => rtb.Height = e.NewRectangle.Height + (int)(6 * AppTheme.Scale);
        FillRuns(rtb, b.Runs, prefix, b.Kind == BlockKind.Tagline ? AppTheme.Ink2 : AppTheme.Ink);
        return rtb;
    }

    private void FillRuns(RichTextBox rtb, IReadOnlyList<InlineRun> runs, string prefix, Color baseColor)
    {
        rtb.Clear();
        if (prefix.Length > 0)
        {
            rtb.SelectionFont = AppTheme.Body();
            rtb.SelectionColor = AppTheme.Accent2;
            rtb.AppendText(prefix);
        }
        foreach (var run in runs)
        {
            if (run.IsTag)
            {
                rtb.SelectionFont = AppTheme.Small(FontStyle.Bold);
                rtb.SelectionColor = AppTheme.OverdueFore;
                rtb.SelectionBackColor = AppTheme.WarnBg;
                rtb.AppendText("［" + run.Text.Trim() + "］");
                rtb.SelectionBackColor = rtb.BackColor;
                continue;
            }
            if (run.Code)
            {
                rtb.SelectionFont = AppTheme.Mono();
                rtb.SelectionColor = AppTheme.Accent;
                rtb.SelectionBackColor = AppTheme.Bg2;
                rtb.AppendText(run.Text);
                rtb.SelectionBackColor = rtb.BackColor;
                continue;
            }
            rtb.SelectionFont = AppTheme.Body(run.Bold ? FontStyle.Bold : FontStyle.Regular);
            rtb.SelectionColor = run.Link is not null ? AppTheme.Accent2 : baseColor;
            rtb.AppendText(run.Text);
        }
        rtb.SelectionStart = 0;
        rtb.SelectionLength = 0;
    }

    private Control MakeBox(DocBlock b)
    {
        bool warn = b.Kind == BlockKind.Warning;
        var panel = new Panel
        {
            BackColor = warn ? AppTheme.WarnBg : AppTheme.NoteBg,
            Padding = new Padding(12, 10, 12, 10),
            Margin = new Padding(0, 8, 0, 10),
            AutoSize = false,
        };

        int y = panel.Padding.Top;
        var inner = new List<Control>();
        foreach (var child in b.Children)
        {
            if (child.Kind == BlockKind.Table)
            {
                inner.Add(MakeTable(child.Table!));
                continue;
            }
            var rtb = new BlockTextBox
            {
                BorderStyle = BorderStyle.None,
                ReadOnly = true,
                BackColor = panel.BackColor,
                Font = AppTheme.Body(),
                ScrollBars = RichTextBoxScrollBars.None,
                WordWrap = true,
                Height = 20,
                TabStop = false,
            };
            rtb.ContentsResized += (_, e) =>
            {
                rtb.Height = e.NewRectangle.Height + (int)(6 * AppTheme.Scale);
                LayoutBox(panel);
            };
            string prefix = child.Kind switch
            {
                BlockKind.Bullet => "・",
                BlockKind.Numbered => "◆ ",
                _ => string.Empty,
            };
            FillRuns(rtb, child.Runs, prefix, AppTheme.Ink);
            inner.Add(rtb);
        }

        foreach (var c in inner)
        {
            c.Top = y;
            c.Left = panel.Padding.Left + (warn ? 6 : 6);
            panel.Controls.Add(c);
            y += c.Height + 4;
        }
        panel.Height = y + panel.Padding.Bottom;
        panel.Paint += (_, e) =>
        {
            using var pen = new Pen(warn ? AppTheme.WarnLine : AppTheme.Accent2, 4f);
            e.Graphics.DrawLine(pen, 2, 0, 2, panel.Height);
            using var border = new Pen(AppTheme.Line);
            e.Graphics.DrawRectangle(border, 0, 0, panel.Width - 1, panel.Height - 1);
        };
        return panel;
    }

    private static void LayoutBox(Panel panel)
    {
        int y = panel.Padding.Top;
        foreach (Control c in panel.Controls)
        {
            c.Top = y;
            y += c.Height + 4;
        }
        panel.Height = y + panel.Padding.Bottom;
    }

    private Control MakeTable(DocTable table)
    {
        var grid = new DataGridView
        {
            Margin = new Padding(0, 8, 0, 12),
            ScrollBars = ScrollBars.None,
            AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            ColumnHeadersVisible = table.Headers.Count > 0,
            TabStop = false,
        };
        AppTheme.StyleGrid(grid);
        grid.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        grid.DefaultCellStyle.Padding = new Padding(4, 3, 4, 3);

        int cols = table.ColumnCount;
        for (int i = 0; i < cols; i++)
        {
            string header = i < table.Headers.Count ? table.Headers[i] : string.Empty;
            grid.Columns.Add("c" + i, header);
        }

        foreach (var row in table.Rows)
        {
            var values = new object[cols];
            for (int i = 0; i < cols; i++)
            {
                values[i] = i < row.Cells.Count ? row.Cells[i].Text : string.Empty;
            }
            int index = grid.Rows.Add(values);
            if (row.IsGroupHeader)
            {
                grid.Rows[index].DefaultCellStyle.BackColor = AppTheme.Line2;
                grid.Rows[index].DefaultCellStyle.Font = AppTheme.Body(FontStyle.Bold);
            }
        }

        grid.ClearSelection();
        return grid;
    }

    private void RelayoutChildren()
    {
        if (_relayouting) return;
        _relayouting = true;
        try
        {
            int width = _flow.ClientSize.Width - _flow.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth;
            if (width < 200) width = 200;

            _flow.SuspendLayout();
            foreach (Control c in _flow.Controls)
            {
                int w = width - c.Margin.Horizontal;
                if (w < 120) w = 120;
                c.Width = w;

                if (c is DataGridView grid)
                {
                    FitGridHeight(grid);
                }
                else if (c is Panel box)
                {
                    foreach (Control inner in box.Controls)
                    {
                        inner.Width = w - box.Padding.Horizontal - 8;
                        if (inner is DataGridView innerGrid) FitGridHeight(innerGrid);
                    }
                    LayoutBox(box);
                }
            }
            _flow.ResumeLayout();
        }
        finally
        {
            _relayouting = false;
        }
    }

    private static void FitGridHeight(DataGridView grid)
    {
        grid.AutoResizeRows(DataGridViewAutoSizeRowsMode.AllCells);
        int h = grid.ColumnHeadersVisible ? grid.ColumnHeadersHeight : 0;
        foreach (DataGridViewRow r in grid.Rows) h += r.Height;
        grid.Height = h + 3;
    }
}
