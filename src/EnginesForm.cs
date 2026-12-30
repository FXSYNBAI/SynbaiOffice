namespace Synbai.Office;

/// <summary>Reports the engines that are built into Synbai Office.</summary>
public sealed class EnginesForm : Form
{
    public EnginesForm()
    {
        Text = "Synbai Office engines";
        Width = 700;
        Height = 470;
        MinimumSize = new Size(620, 420);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = UiTheme.Canvas;
        ForeColor = UiTheme.Text;
        Font = new Font("Segoe UI", 10F);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(24), ColumnCount = 1, RowCount = 4, BackColor = UiTheme.Canvas };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        Controls.Add(layout);

        layout.Controls.Add(new Label { Text = "Synbai Office engines", Font = new Font("Segoe UI", 22F, FontStyle.Bold), ForeColor = UiTheme.Text, AutoSize = true }, 0, 0);
        layout.Controls.Add(new Label { Text = "Core document, PDF viewing and signing features run inside Synbai Office. No separate office or PDF app is required.", AutoSize = true, MaximumSize = new Size(620, 0), ForeColor = UiTheme.Muted }, 0, 1);

        var rows = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 6, BackColor = UiTheme.Surface, Padding = new Padding(14) };
        rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 72));
        rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28));
        AddRow(rows, 0, "Synbai Writer · DOCX, TXT, RTF", "Available");
        AddRow(rows, 1, "Synbai Sheets · XLSX, CSV", "Available");
        AddRow(rows, 2, "Synbai PDF Viewer · PDFium", "Available");
        AddRow(rows, 3, "Synbai PDF Signing · PAdES", "Available");
        AddRow(rows, 4, "Synbai Convert · DOCX/PDF/XLSX/CSV/TXT/RTF", "Available");
        AddRow(rows, 5, "OCR · scanned-page recognition", "Not included yet");
        layout.Controls.Add(rows, 0, 2);

        var close = UiTheme.Button("Close", ButtonKind.Primary);
        close.Width = 110;
        close.Anchor = AnchorStyles.Right | AnchorStyles.Bottom;
        close.Click += (_, _) => Close();
        layout.Controls.Add(close, 0, 3);
    }

    private static void AddRow(TableLayoutPanel parent, int row, string engine, string state)
    {
        var name = new Label { Text = engine, AutoSize = true, ForeColor = UiTheme.Text, Anchor = AnchorStyles.Left, Margin = new Padding(4, 7, 4, 7) };
        var value = new Label { Text = state, AutoSize = true, ForeColor = state == "Available" ? UiTheme.Accent : UiTheme.Muted, Anchor = AnchorStyles.Right, Margin = new Padding(4, 7, 4, 7) };
        parent.Controls.Add(name, 0, row);
        parent.Controls.Add(value, 1, row);
    }
}
