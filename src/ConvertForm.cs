using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using DocumentFormat.OpenXml.Wordprocessing;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfiumViewer;
using DrawingFont = System.Drawing.Font;

namespace Synbai.Office;

/// <summary>In-process format conversion. Originals are never overwritten.</summary>
public sealed class ConvertForm : Form
{
    private readonly string _source;
    private readonly ComboBox _format = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
    private readonly Label _note = new() { AutoSize = true, MaximumSize = new Size(480, 0), ForeColor = UiTheme.Muted };

    private ConvertForm(string source)
    {
        _source = source;
        Text = "Convert with Synbai Office";
        Width = 560;
        Height = 270;
        MinimumSize = new Size(520, 250);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = UiTheme.Canvas;
        ForeColor = UiTheme.Text;
        Font = new DrawingFont("Segoe UI", 10F);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(24), ColumnCount = 1, RowCount = 5, BackColor = UiTheme.Canvas };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        Controls.Add(layout);
        layout.Controls.Add(new Label { Text = "Convert document", Font = new DrawingFont("Segoe UI", 18F, FontStyle.Bold), AutoSize = true, ForeColor = UiTheme.Text }, 0, 0);
        layout.Controls.Add(new Label { Text = Path.GetFileName(source), AutoSize = true, ForeColor = UiTheme.Muted }, 0, 1);
        foreach (var target in Targets(Path.GetExtension(source))) _format.Items.Add(target);
        if (_format.Items.Count > 0) _format.SelectedIndex = 0;
        _format.SelectedIndexChanged += (_, _) => UpdateNote();
        layout.Controls.Add(_format, 0, 2);
        layout.Controls.Add(_note, 0, 3);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        var convert = UiTheme.Button("Convert", ButtonKind.Primary); convert.Width = 120;
        convert.Click += (_, _) => RunConversion();
        var cancel = UiTheme.Button("Cancel"); cancel.Width = 100; cancel.Click += (_, _) => Close();
        buttons.Controls.Add(convert); buttons.Controls.Add(cancel);
        layout.Controls.Add(buttons, 0, 4);
        UpdateNote();
    }

    public static void ShowForFile(IWin32Window owner, string path)
    {
        using var form = new ConvertForm(path);
        form.ShowDialog(owner);
    }

    private static string[] Targets(string extension) => extension.ToLowerInvariant() switch
    {
        ".docx" => ["PDF (*.pdf)", "Plain text (*.txt)", "Rich text (*.rtf)", "HTML (*.html)"],
        ".pdf" => ["Word document (*.docx)", "Plain text (*.txt)", "Rich text (*.rtf)"],
        ".xlsx" => ["CSV (*.csv)", "Plain text (*.txt)", "PDF (*.pdf)"],
        ".csv" => ["Excel workbook (*.xlsx)", "Plain text (*.txt)", "PDF (*.pdf)", "Word document (*.docx)"],
        ".rtf" => ["Word document (*.docx)", "Plain text (*.txt)", "PDF (*.pdf)"],
        ".txt" => ["Word document (*.docx)", "Rich text (*.rtf)", "PDF (*.pdf)", "HTML (*.html)"],
        _ => [],
    };

    private string TargetExtension()
    {
        var match = System.Text.RegularExpressions.Regex.Match(_format.SelectedItem?.ToString() ?? "", @"\(\*\.([a-z0-9]+)\)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return match.Success ? "." + match.Groups[1].Value.ToLowerInvariant() : ".docx";
    }

    private void UpdateNote()
    {
        var sourceExt = Path.GetExtension(_source).ToLowerInvariant();
        _note.Text = sourceExt == ".pdf"
            ? "PDF to Word extracts selectable text into a new DOCX. Page layout, tables, scanned pages and embedded images may need manual rebuilding. The original PDF is kept unchanged."
            : sourceExt == ".docx" && TargetExtension() == ".pdf"
                ? "Word to PDF exports the document text. Complex page layout, tables and embedded images are not preserved in this first native converter."
                : "Conversion creates a separate output file and leaves the source unchanged.";
    }

    private void RunConversion()
    {
        if (_format.SelectedItem is null) return;
        var ext = TargetExtension();
        using var dialog = new SaveFileDialog
        {
            FileName = Path.GetFileNameWithoutExtension(_source) + ext,
            DefaultExt = ext.TrimStart('.'),
            AddExtension = true,
            Filter = $"{ext.TrimStart('.').ToUpperInvariant()} file (*{ext})|*{ext}|All files (*.*)|*.*",
            InitialDirectory = Path.GetDirectoryName(_source),
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            ConversionService.Convert(_source, dialog.FileName);
            MessageBox.Show(this, $"Converted file saved to:\n{dialog.FileName}", "Synbai Office", MessageBoxButtons.OK, MessageBoxIcon.Information);
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Conversion failed.\n{ex.Message}", "Synbai Office", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}

internal static class ConversionService
{
    public static void ConvertText(string text, string destination)
    {
        switch (Path.GetExtension(destination).ToLowerInvariant())
        {
            case ".txt": case ".csv": File.WriteAllText(destination, text, new System.Text.UTF8Encoding(true)); break;
            case ".rtf": WriteRtf(destination, text); break;
            case ".docx": WriteDocx(destination, text); break;
            case ".xlsx": WriteSheet(destination, text); break;
            case ".pdf": WritePdf(destination, text); break;
            case ".html": File.WriteAllText(destination, "<!doctype html><meta charset=\"utf-8\"><title>Converted document</title><pre>" + System.Net.WebUtility.HtmlEncode(text) + "</pre>", new System.Text.UTF8Encoding(true)); break;
            default: throw new NotSupportedException("This output format is not supported by the Synbai converter.");
        }
    }

    public static void Convert(string source, string destination)
    {
        var sourceExt = Path.GetExtension(source).ToLowerInvariant();
        var destExt = Path.GetExtension(destination).ToLowerInvariant();
        if (sourceExt == ".xlsx" && destExt == ".csv") { File.WriteAllText(destination, ReadSheet(source), new System.Text.UTF8Encoding(true)); return; }
        if (sourceExt == ".csv" && destExt == ".xlsx") { WriteSheet(destination, ReadPlain(source)); return; }

        var text = ReadText(source);
        switch (destExt)
        {
            case ".txt": File.WriteAllText(destination, text, new System.Text.UTF8Encoding(true)); break;
            case ".rtf": WriteRtf(destination, text); break;
            case ".docx": WriteDocx(destination, text); break;
            case ".pdf": WritePdf(destination, text); break;
            case ".html": File.WriteAllText(destination, "<!doctype html><meta charset=\"utf-8\"><title>Converted document</title><pre>" + System.Net.WebUtility.HtmlEncode(text) + "</pre>", new System.Text.UTF8Encoding(true)); break;
            default: throw new NotSupportedException($"Conversion to {destExt} is not available.");
        }
    }

    private static string ReadText(string path)
    {
        return Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".txt" or ".csv" => File.ReadAllText(path),
            ".rtf" => ReadRtf(path),
            ".docx" => ReadDocx(path),
            ".pdf" => ReadPdf(path),
            ".xlsx" => ReadSheet(path),
            _ => throw new NotSupportedException("This source format is not supported by the Synbai converter."),
        };
    }

    private static string ReadRtf(string path)
    {
        using var box = new RichTextBox();
        box.LoadFile(path, RichTextBoxStreamType.RichText);
        return box.Text;
    }

    private static string ReadDocx(string path)
    {
        using var doc = WordprocessingDocument.Open(path, false);
        var body = doc.MainDocumentPart?.Document?.Body ?? throw new InvalidDataException("The DOCX file has no document body.");
        return string.Join(Environment.NewLine, body.Descendants<Paragraph>().Select(x => x.InnerText));
    }

    private static string ReadPdf(string path)
    {
        using var doc = PdfiumViewer.PdfDocument.Load(path);
        var pages = new List<string>(doc.PageCount);
        for (var i = 0; i < doc.PageCount; i++) pages.Add(doc.GetPdfText(i));
        return string.Join(Environment.NewLine + Environment.NewLine, pages);
    }

    private static string ReadSheet(string path)
    {
        using var doc = SpreadsheetDocument.Open(path, false);
        var workbook = doc.WorkbookPart ?? throw new InvalidDataException("The workbook has no workbook part.");
        var mainWorkbook = workbook.Workbook ?? throw new InvalidDataException("The workbook part is empty.");
        var sheet = mainWorkbook.Sheets?.Elements<Sheet>().FirstOrDefault() ?? throw new InvalidDataException("The workbook has no worksheets.");
        var part = (WorksheetPart)workbook.GetPartById(sheet.Id!);
        var strings = workbook.SharedStringTablePart?.SharedStringTable?.Elements<SharedStringItem>().Select(x => x.InnerText).ToArray() ?? [];
        var worksheet = part.Worksheet ?? throw new InvalidDataException("The first worksheet is empty.");
        var lines = new List<string>();
        foreach (var row in worksheet.Descendants<Row>())
        {
            var cells = new SortedDictionary<int, string>();
            foreach (var cell in row.Elements<Cell>())
            {
                var match = System.Text.RegularExpressions.Regex.Match(cell.CellReference?.Value ?? "A1", "^[A-Z]+");
                var col = 0;
                foreach (var c in match.Value) col = col * 26 + c - 'A' + 1;
                var value = cell.CellFormula is { } formula
                    ? "=" + formula.Text
                    : cell.CellValue?.Text ?? cell.InlineString?.InnerText ?? "";
                if (cell.DataType?.Value == CellValues.SharedString && int.TryParse(value, out var idx) && idx >= 0 && idx < strings.Length) value = strings[idx];
                cells[col - 1] = value;
            }
            var max = cells.Count == 0 ? -1 : cells.Keys.Max();
            lines.Add(string.Join(",", Enumerable.Range(0, max + 1).Select(c => CsvEscape(cells.GetValueOrDefault(c, "")))));
        }
        return string.Join(Environment.NewLine, lines);
    }

    private static string ReadPlain(string path) => File.ReadAllText(path);

    private static void WriteDocx(string path, string value)
    {
        using var doc = WordprocessingDocument.Create(path, WordprocessingDocumentType.Document);
        var main = doc.AddMainDocumentPart();
        var body = new Body();
        foreach (var line in value.Replace("\r\n", "\n").Split('\n')) body.Append(new Paragraph(new DocumentFormat.OpenXml.Wordprocessing.Run(new DocumentFormat.OpenXml.Wordprocessing.Text(line) { Space = SpaceProcessingModeValues.Preserve })));
        main.Document = new Document(body);
        main.Document.Save();
    }

    private static void WriteRtf(string path, string value)
    {
        using var box = new RichTextBox { Text = value };
        box.SaveFile(path, RichTextBoxStreamType.RichText);
    }

    private static void WritePdf(string path, string value)
    {
        using var pdf = new PdfSharp.Pdf.PdfDocument();
        var font = new XFont("Arial", 10, XFontStyleEx.Regular);
        var page = pdf.AddPage();
        var gfx = XGraphics.FromPdfPage(page);
        double y = 44;
        foreach (var raw in value.Replace("\r\n", "\n").Split('\n'))
        {
            foreach (var line in Wrap(raw, 92))
            {
                if (y > page.Height.Point - 42) { page = pdf.AddPage(); gfx = XGraphics.FromPdfPage(page); y = 44; }
                gfx.DrawString(line, font, XBrushes.Black, new XRect(42, y, page.Width.Point - 84, 16), XStringFormats.TopLeft);
                y += 14;
            }
        }
        pdf.Save(path);
    }

    private static void WriteSheet(string path, string csv)
    {
        using var doc = SpreadsheetDocument.Create(path, SpreadsheetDocumentType.Workbook);
        var workbookPart = doc.AddWorkbookPart();
        workbookPart.Workbook = new Workbook();
        var worksheetPart = workbookPart.AddNewPart<WorksheetPart>();
        var data = new SheetData();
        var lines = csv.Replace("\r\n", "\n").Split('\n');
        for (var r = 0; r < lines.Length; r++)
        {
            var row = new Row { RowIndex = (uint)(r + 1) };
            var values = ParseCsv(lines[r]);
            for (var c = 0; c < values.Length; c++) row.Append(new Cell { CellReference = ColumnName(c) + (r + 1), DataType = CellValues.InlineString, InlineString = new InlineString(new DocumentFormat.OpenXml.Spreadsheet.Text(values[c]) { Space = SpaceProcessingModeValues.Preserve }) });
            data.Append(row);
        }
        worksheetPart.Worksheet = new Worksheet(data);
        worksheetPart.Worksheet.Save();
        workbookPart.Workbook.AppendChild(new Sheets()).Append(new Sheet { Id = workbookPart.GetIdOfPart(worksheetPart), SheetId = 1, Name = "Sheet1" });
        workbookPart.Workbook.Save();
    }

    private static string[] ParseCsv(string line)
    {
        var values = new List<string>(); var current = new System.Text.StringBuilder(); var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (c == '"' && quoted && i + 1 < line.Length && line[i + 1] == '"') { current.Append('"'); i++; }
            else if (c == '"') quoted = !quoted;
            else if (c == ',' && !quoted) { values.Add(current.ToString()); current.Clear(); }
            else current.Append(c);
        }
        values.Add(current.ToString()); return values.ToArray();
    }

    private static string CsvEscape(string value) => value.Contains(',') || value.Contains('"') || value.Contains('\n') ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
    private static string ColumnName(int zeroBased) { var n = zeroBased + 1; var result = ""; while (n > 0) { n--; result = (char)('A' + n % 26) + result; n /= 26; } return result; }
    private static IEnumerable<string> Wrap(string line, int max) { if (line.Length == 0) { yield return ""; yield break; } for (var i = 0; i < line.Length; i += max) yield return line.Substring(i, Math.Min(max, line.Length - i)); }
}
