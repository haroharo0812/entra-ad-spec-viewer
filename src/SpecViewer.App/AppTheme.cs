using System.Drawing;
using System.Windows.Forms;

namespace SpecViewer.App;

/// <summary>画面全体で使う色とフォント。HTML 版の配色に合わせている。</summary>
internal static class AppTheme
{
    public static readonly Color Ink = Color.FromArgb(0x16, 0x20, 0x2C);
    public static readonly Color Ink2 = Color.FromArgb(0x44, 0x55, 0x6A);
    public static readonly Color Accent = Color.FromArgb(0x1F, 0x4E, 0x79);
    public static readonly Color Accent2 = Color.FromArgb(0x2B, 0x6C, 0xB0);
    public static readonly Color Line = Color.FromArgb(0xD7, 0xDE, 0xE7);
    public static readonly Color Line2 = Color.FromArgb(0xEA, 0xEE, 0xF3);
    public static readonly Color Bg = Color.White;
    public static readonly Color Bg2 = Color.FromArgb(0xF5, 0xF7, 0xFA);
    public static readonly Color NoteBg = Color.FromArgb(0xEE, 0xF4, 0xFB);
    public static readonly Color WarnBg = Color.FromArgb(0xFF, 0xF8, 0xE6);
    public static readonly Color WarnLine = Color.FromArgb(0xE0, 0xB9, 0x5C);
    public static readonly Color TagBg = Color.FromArgb(0xFD, 0xEC, 0xEC);
    public static readonly Color OkBg = Color.FromArgb(0xE8, 0xF5, 0xEC);
    public static readonly Color OverdueFore = Color.FromArgb(0x8F, 0x2B, 0x2B);

    public const string JpFont = "Yu Gothic UI";
    public const string MonoFont = "Consolas";

    private static float _scale = 1.0f;

    public static float Scale
    {
        get => _scale;
        set => _scale = Math.Clamp(value, 0.8f, 1.8f);
    }

    public static Font Body(FontStyle style = FontStyle.Regular) => new(JpFont, 9.5f * _scale, style);
    public static Font Small(FontStyle style = FontStyle.Regular) => new(JpFont, 8.5f * _scale, style);
    public static Font Heading(float size, FontStyle style = FontStyle.Bold) => new(JpFont, size * _scale, style);
    public static Font Mono(FontStyle style = FontStyle.Regular) => new(MonoFont, 9f * _scale, style);

    /// <summary>DataGridView を一覧表示用に整える。</summary>
    public static void StyleGrid(DataGridView grid)
    {
        grid.BackgroundColor = Bg;
        grid.BorderStyle = BorderStyle.None;
        grid.EnableHeadersVisualStyles = false;
        grid.ColumnHeadersDefaultCellStyle.BackColor = Accent;
        grid.ColumnHeadersDefaultCellStyle.ForeColor = Color.White;
        grid.ColumnHeadersDefaultCellStyle.Font = Body(FontStyle.Bold);
        grid.ColumnHeadersDefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
        grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        grid.ColumnHeadersHeight = (int)(30 * _scale);
        grid.DefaultCellStyle.Font = Body();
        grid.DefaultCellStyle.SelectionBackColor = NoteBg;
        grid.DefaultCellStyle.SelectionForeColor = Ink;
        grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(0xFA, 0xFB, 0xFD);
        grid.GridColor = Line;
        grid.RowHeadersVisible = false;
        grid.AllowUserToAddRows = false;
        grid.AllowUserToDeleteRows = false;
        grid.AllowUserToResizeRows = false;
        grid.ReadOnly = true;
        grid.MultiSelect = false;
        grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        grid.RowTemplate.Height = (int)(24 * _scale);
    }
}
