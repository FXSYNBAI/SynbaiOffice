using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using DocumentFormat.OpenXml.Wordprocessing;
using DrawingFont = System.Drawing.Font;
using WRun = DocumentFormat.OpenXml.Wordprocessing.Run;
using WRunProperties = DocumentFormat.OpenXml.Wordprocessing.RunProperties;
using WBold = DocumentFormat.OpenXml.Wordprocessing.Bold;
using WItalic = DocumentFormat.OpenXml.Wordprocessing.Italic;
using WUnderline = DocumentFormat.OpenXml.Wordprocessing.Underline;
using WUnderlineValues = DocumentFormat.OpenXml.Wordprocessing.UnderlineValues;

namespace Synbai.Office;

/// <summary>Synbai's in-process editor for simple DOCX and XLSX documents.</summary>
public sealed class OfficeDocumentForm : Form
{
    private readonly bool _spreadsheet;
    private string? _sourcePath;
    private string? _savedPath;
    private readonly RichTextBox? _wordEditor;
    private readonly DataGridView? _sheetGrid;
    private readonly Label _status = new() { AutoSize = true, ForeColor = UiTheme.Muted };
    private FlowLayoutPanel _ribbon = null!;
    private readonly ComboBox _proofingLanguage = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 178 };
    private readonly System.Windows.Forms.CheckBox _autoCorrect = new() { Text = "Auto-correct while typing", AutoSize = true, Checked = true, ForeColor = UiTheme.Text, BackColor = UiTheme.Secondary, Margin = new Padding(8, 15, 4, 0) };

    private OfficeDocumentForm(bool spreadsheet, string? path)
    {
        _spreadsheet = spreadsheet;
        _sourcePath = path;
        _savedPath = null;
        Text = spreadsheet ? "Synbai Office — Spreadsheet" : "Synbai Office — Document";
        Width = 1040;
        Height = 760;
        MinimumSize = new Size(720, 520);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = UiTheme.Canvas;
        ForeColor = UiTheme.Text;
        Font = new DrawingFont("Segoe UI", 10F);

        var shell = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 4, ColumnCount = 1, BackColor = UiTheme.Canvas };
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 92));
        shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        Controls.Add(shell);

        var tabs = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Padding = new Padding(12, 0, 8, 0), BackColor = UiTheme.Surface };
        shell.Controls.Add(tabs, 0, 0);
        _ribbon = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, AutoScroll = true, Padding = new Padding(8, 4, 8, 3), BackColor = UiTheme.Secondary };
        shell.Controls.Add(_ribbon, 0, 1);
        foreach (var tabName in new[] { "File", "Home", "Insert", "Review", "View" })
        {
            var tab = UiTheme.Button(tabName, ButtonKind.Link);
            tab.Width = tabName == "Review" ? 90 : 74;
            tab.Height = 34;
            tab.Margin = new Padding(2, 1, 2, 1);
            tab.Click += (_, _) => ShowRibbonTab(tabName);
            tabs.Controls.Add(tab);
        }
        ShowRibbonTab("Home");

        if (spreadsheet)
        {
            _sheetGrid = new DataGridView
            {
                Dock = DockStyle.Fill,
                AllowUserToAddRows = true,
                AllowUserToDeleteRows = true,
                RowHeadersWidth = 48,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells,
                BackgroundColor = UiTheme.Surface,
                ForeColor = UiTheme.Text,
                GridColor = UiTheme.Border,
                EnableHeadersVisualStyles = false,
                ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle { BackColor = UiTheme.Secondary, ForeColor = UiTheme.Text },
                DefaultCellStyle = new DataGridViewCellStyle { BackColor = UiTheme.Surface, ForeColor = UiTheme.Text, SelectionBackColor = UiTheme.AccentLight, SelectionForeColor = UiTheme.Text },
            };
            for (var i = 0; i < 12; i++) _sheetGrid.Columns.Add(ColumnName(i), ColumnName(i));
            for (var i = 0; i < 35; i++) _sheetGrid.Rows.Add();
            shell.Controls.Add(_sheetGrid, 0, 2);
            _status.Text = "Synbai Sheets · edit cell values · formulas are stored as text";
            if (path is not null) LoadSpreadsheet(path);
        }
        else
        {
            _wordEditor = new RichTextBox
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None,
                BackColor = UiTheme.Surface,
                ForeColor = UiTheme.Text,
                Font = new DrawingFont("Segoe UI", 12F),
                AcceptsTab = true,
                WordWrap = true,
                DetectUrls = false,
                Padding = new Padding(48),
            };
            _wordEditor.KeyUp += WordEditorKeyUp;
            var page = new Panel { Dock = DockStyle.Fill, Padding = new Padding(28), BackColor = UiTheme.Canvas };
            page.Controls.Add(_wordEditor);
            shell.Controls.Add(page, 0, 2);
            _status.Text = "Synbai Writer · paragraphs and plain text formatting · DOCX";
            if (path is not null) LoadWord(path);
        }

        var footer = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Surface, Padding = new Padding(14, 8, 12, 4) };
        footer.Controls.Add(_status);
        shell.Controls.Add(footer, 0, 3);
    }

    public static void NewWord(IWin32Window owner) => new OfficeDocumentForm(false, null).ShowDialog(owner);
    public static void NewSpreadsheet(IWin32Window owner) => new OfficeDocumentForm(true, null).ShowDialog(owner);

    public static void Open(IWin32Window owner, string path)
    {
        var ext = Path.GetExtension(path);
        if (ext.Equals(".docx", StringComparison.OrdinalIgnoreCase))
            new OfficeDocumentForm(false, path).ShowDialog(owner);
        else if (ext.Equals(".xlsx", StringComparison.OrdinalIgnoreCase))
            new OfficeDocumentForm(true, path).ShowDialog(owner);
        else
            throw new NotSupportedException("Synbai Office currently opens DOCX and XLSX files in its Office workspace.");
    }

    private void ShowRibbonTab(string tabName)
    {
        _ribbon.SuspendLayout();
        _ribbon.Controls.Clear();
        switch (tabName)
        {
            case "File":
                AddRibbonGroup("Document", ("New", NewDocument), ("Open…", OpenAnotherDocument));
                AddRibbonGroup("Save and export", ("Save", () => SaveDocument()), ("Save as…", () => SaveDocument(true)), ("Convert…", ConvertCurrent));
                AddRibbonGroup("Window", ("Close", Close));
                break;
            case "Home":
                AddRibbonGroup("Clipboard and file", ("Save", () => SaveDocument()), ("Save as…", () => SaveDocument(true)), ("Convert…", ConvertCurrent));
                if (_spreadsheet)
                {
                    AddRibbonGroup("Cells", ("Insert row", InsertRow), ("Insert column", InsertColumn), ("AutoSum", InsertSum));
                    AddRibbonGroup("Format", ("Bold", ToggleBold), ("Clear cell", ClearSelectedCells));
                }
                else
                {
                    AddRibbonGroup("Font", ("Bold", () => ApplyWordStyle(FontStyle.Bold)), ("Italic", () => ApplyWordStyle(FontStyle.Italic)), ("Underline", () => ApplyWordStyle(FontStyle.Underline)));
                    AddRibbonGroup("Paragraph", ("Align left", () => SetAlignment(HorizontalAlignment.Left)), ("Center", () => SetAlignment(HorizontalAlignment.Center)), ("Bullets", AddBullet));
                }
                break;
            case "Insert":
                if (_spreadsheet) AddRibbonGroup("Worksheet", ("Insert row", InsertRow), ("Insert column", InsertColumn), ("AutoSum", InsertSum));
                else AddRibbonGroup("Text", ("Bullet list", AddBullet), ("Date", InsertDate), ("Page break", InsertPageBreak));
                break;
            case "Review":
                if (_spreadsheet) AddRibbonGroup("Proofing", ("Language Studio", OpenLanguageStudio));
                else
                {
                    AddRibbonGroup("Proofing", ("Grammar check", ReviewGrammar), ("Language Studio", OpenLanguageStudio));
                    AddAutoCorrectControls();
                }
                AddRibbonGroup("Document", ("Save", () => SaveDocument()));
                break;
            case "View":
                AddRibbonGroup("Zoom", ("Zoom out", () => ChangeZoom(-1)), ("Zoom in", () => ChangeZoom(1)), ("100%", ResetZoom));
                break;
        }
        _ribbon.ResumeLayout();
    }

    private void AddAutoCorrectControls()
    {
        if (_proofingLanguage.Items.Count == 0)
        {
            foreach (var language in LanguageStudioForm.SpellLanguages)
                _proofingLanguage.Items.Add(new ProofingLanguageItem(language.Code, language.Label));
            var romanian = Enumerable.Range(0, _proofingLanguage.Items.Count)
                .FirstOrDefault(i => _proofingLanguage.Items[i] is ProofingLanguageItem item && item.Code == "ro_RO");
            _proofingLanguage.SelectedIndex = romanian;
            _proofingLanguage.Margin = new Padding(4, 8, 2, 0);
            _proofingLanguage.SelectedIndexChanged += (_, _) =>
            {
                if (_proofingLanguage.SelectedItem is ProofingLanguageItem language)
                    _status.Text = $"Auto-correction language: {language.Label}. Corrections can be undone with Ctrl+Z.";
            };
        }

        var controls = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = UiTheme.Secondary,
            Margin = new Padding(8, 0, 8, 0),
        };
        controls.Controls.Add(new Label
        {
            Text = "Auto-correction language",
            AutoSize = true,
            ForeColor = UiTheme.Muted,
            Font = new DrawingFont("Segoe UI", 8F),
            Margin = new Padding(4, 0, 0, 1),
        });
        controls.Controls.Add(_proofingLanguage);
        controls.Controls.Add(_autoCorrect);
        _ribbon.Controls.Add(controls);
    }

    private void WordEditorKeyUp(object? sender, KeyEventArgs e)
    {
        if (_spreadsheet || !_autoCorrect.Checked || e.Control || e.Alt || _wordEditor is null) return;
        if (e.KeyCode is not (Keys.Space or Keys.Enter or Keys.Tab or Keys.Oemcomma or Keys.OemPeriod or Keys.OemSemicolon or Keys.OemQuestion or Keys.OemQuotes or Keys.OemCloseBrackets)) return;
        if (!_wordEditor.IsHandleCreated) return;
        _wordEditor.BeginInvoke((Action)TryAutoCorrectAtCaret);
    }

    private void TryAutoCorrectAtCaret()
    {
        var editor = _wordEditor;
        if (editor is null || editor.IsDisposed || !_autoCorrect.Checked || _proofingLanguage.SelectedItem is not ProofingLanguageItem language) return;

        var text = editor.Text;
        var caret = editor.SelectionStart;
        var end = caret;
        while (end > 0 && !char.IsLetterOrDigit(text[end - 1])) end--;
        var start = end;
        while (start > 0 && char.IsLetter(text[start - 1])) start--;
        if (end - start < 2) return;

        var word = text[start..end];
        var dictionary = AppResolver.LoadDictionary(language.Code);
        if (dictionary is null || dictionary.Check(word)) return;
        var best = dictionary.Suggest(word)
            .Take(8)
            .Select(candidate => (Text: candidate, Distance: EditDistance(word, candidate)))
            .OrderBy(candidate => candidate.Distance)
            .FirstOrDefault();
        var maximumDistance = word.Length >= 8 ? 2 : 1;
        if (string.IsNullOrWhiteSpace(best.Text) || best.Distance == 0 || best.Distance > maximumDistance) return;
        var suggestion = best.Text;

        if (word.All(char.IsUpper)) suggestion = suggestion.ToUpperInvariant();
        else if (char.IsUpper(word[0])) suggestion = char.ToUpperInvariant(suggestion[0]) + suggestion[1..];

        var trailingSeparators = caret - end;
        editor.Select(start, word.Length);
        editor.SelectedText = suggestion;
        editor.SelectionStart = Math.Min(editor.TextLength, start + suggestion.Length + trailingSeparators);
        editor.SelectionLength = 0;
        _status.Text = $"Auto-corrected ‘{word}’ to ‘{suggestion}’ using {language.Label}. Press Ctrl+Z to undo.";
    }

    private static int EditDistance(string left, string right)
    {
        var previous = Enumerable.Range(0, right.Length + 1).ToArray();
        var current = new int[right.Length + 1];
        for (var i = 1; i <= left.Length; i++)
        {
            current[0] = i;
            for (var j = 1; j <= right.Length; j++)
            {
                var substitution = previous[j - 1] + (char.ToUpperInvariant(left[i - 1]) == char.ToUpperInvariant(right[j - 1]) ? 0 : 1);
                current[j] = Math.Min(Math.Min(previous[j] + 1, current[j - 1] + 1), substitution);
            }
            (previous, current) = (current, previous);
        }
        return previous[right.Length];
    }

    private sealed record ProofingLanguageItem(string Code, string Label)
    {
        public override string ToString() => Label;
    }

    private void AddRibbonGroup(string caption, params (string Text, Action Run)[] actions)
    {
        var group = new TableLayoutPanel { AutoSize = true, ColumnCount = actions.Length, RowCount = 2, Margin = new Padding(3, 0, 8, 0), Padding = new Padding(3, 0, 3, 0), BackColor = UiTheme.Secondary };
        foreach (var _ in actions) group.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        group.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        group.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));
        for (var i = 0; i < actions.Length; i++)
        {
            var action = actions[i];
            var button = UiTheme.Button(action.Text, action.Text == "Save" ? ButtonKind.Primary : ButtonKind.Secondary);
            button.Width = action.Text.Length > 10 ? 106 : 82;
            button.Height = 54;
            button.Margin = new Padding(2, 1, 2, 1);
            button.Click += (_, _) => action.Run();
            group.Controls.Add(button, i, 0);
        }
        var label = new Label { Text = caption, AutoSize = true, ForeColor = UiTheme.Muted, TextAlign = ContentAlignment.MiddleCenter, Dock = DockStyle.Fill, Font = new DrawingFont("Segoe UI", 8F) };
        group.Controls.Add(label, 0, 1);
        group.SetColumnSpan(label, actions.Length);
        _ribbon.Controls.Add(group);
    }

    private void OpenAnotherDocument()
    {
        using var dialog = new OpenFileDialog { Filter = "Office files (*.docx;*.xlsx)|*.docx;*.xlsx|Word documents (*.docx)|*.docx|Excel workbooks (*.xlsx)|*.xlsx" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try { Open(this, dialog.FileName); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Synbai Office", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private void ApplyWordStyle(FontStyle style)
    {
        if (_wordEditor is null) return;
        var current = _wordEditor.SelectionFont ?? _wordEditor.Font;
        var next = current.Style.HasFlag(style) ? current.Style & ~style : current.Style | style;
        _wordEditor.SelectionFont = new DrawingFont(current.FontFamily, current.Size, next);
        _wordEditor.Focus();
    }

    private void SetAlignment(HorizontalAlignment alignment)
    {
        if (_wordEditor is null) return;
        _wordEditor.SelectionAlignment = alignment;
        _wordEditor.Focus();
    }

    private void AddBullet()
    {
        if (_wordEditor is null) return;
        var start = _wordEditor.SelectionStart;
        _wordEditor.SelectedText = "• " + _wordEditor.SelectedText;
        _wordEditor.SelectionStart = start + 2;
        _wordEditor.Focus();
    }

    private void InsertDate()
    {
        if (_wordEditor is null) return;
        _wordEditor.SelectedText = DateTime.Now.ToString("MMMM d, yyyy", System.Globalization.CultureInfo.GetCultureInfo("en-US"));
        _wordEditor.Focus();
    }

    private void InsertPageBreak()
    {
        if (_wordEditor is null) return;
        _wordEditor.SelectedText = Environment.NewLine + "────────── Page break ──────────" + Environment.NewLine;
        _wordEditor.Focus();
    }

    private void ToggleBold()
    {
        if (_sheetGrid is null) return;
        foreach (DataGridViewCell cell in _sheetGrid.SelectedCells)
        {
            var font = cell.InheritedStyle.Font ?? _sheetGrid.Font;
            var style = font.Bold ? font.Style & ~FontStyle.Bold : font.Style | FontStyle.Bold;
            cell.Style.Font = new DrawingFont(font.FontFamily, font.Size, style);
        }
    }

    private void ClearSelectedCells()
    {
        if (_sheetGrid is null) return;
        foreach (DataGridViewCell cell in _sheetGrid.SelectedCells) cell.Value = null;
    }

    private void InsertRow()
    {
        if (_sheetGrid is null) return;
        var index = _sheetGrid.CurrentCell?.RowIndex ?? _sheetGrid.Rows.Count;
        _sheetGrid.Rows.Insert(Math.Min(index, _sheetGrid.Rows.Count), 1);
    }

    private void InsertColumn()
    {
        if (_sheetGrid is null) return;
        var index = Math.Min((_sheetGrid.CurrentCell?.ColumnIndex ?? _sheetGrid.Columns.Count - 1) + 1, _sheetGrid.Columns.Count);
        _sheetGrid.Columns.Insert(index, new DataGridViewTextBoxColumn { Name = "Column" + (index + 1), HeaderText = ColumnName(index), Width = 100 });
    }

    private void InsertSum()
    {
        if (_sheetGrid is null) return;
        var row = Math.Max(0, _sheetGrid.CurrentCell?.RowIndex ?? 0);
        var column = Math.Max(0, _sheetGrid.CurrentCell?.ColumnIndex ?? 0);
        if (row == 0)
        {
            _status.Text = "Select a cell below the values to sum.";
            return;
        }
        _sheetGrid[column, row].Value = "=SUM(" + ColumnName(column) + "1:" + ColumnName(column) + row + ")";
        _sheetGrid.CurrentCell = _sheetGrid[column, row];
    }

    private void OpenLanguageStudio()
    {
        using var form = new LanguageStudioForm();
        form.ShowDialog(this);
    }

    private int _zoom = 100;
    private void ChangeZoom(int step)
    {
        _zoom = Math.Clamp(_zoom + step * 10, 70, 180);
        if (_wordEditor is not null) _wordEditor.ZoomFactor = _zoom / 100F;
        if (_sheetGrid is not null) _sheetGrid.Font = new DrawingFont("Segoe UI", 9F * _zoom / 100F);
        _status.Text = $"View zoom: {_zoom}%";
    }

    private void ResetZoom()
    {
        _zoom = 100;
        if (_wordEditor is not null) _wordEditor.ZoomFactor = 1F;
        if (_sheetGrid is not null) _sheetGrid.Font = new DrawingFont("Segoe UI", 9F);
        _status.Text = "View zoom: 100%";
    }

    private void LoadWord(string path)
    {
        using var doc = WordprocessingDocument.Open(path, false);
        var body = doc.MainDocumentPart?.Document?.Body ?? throw new InvalidDataException("The DOCX file has no document body.");
        _wordEditor!.Clear();
        var paragraphs = body.Elements<Paragraph>().ToList();
        for (var p = 0; p < paragraphs.Count; p++)
        {
            var paragraph = paragraphs[p];
            foreach (var run in paragraph.Descendants<WRun>())
            {
                var text = run.InnerText;
                var start = _wordEditor.TextLength;
                _wordEditor.AppendText(text);
                var properties = run.RunProperties;
                var style = FontStyle.Regular;
                if (properties?.Bold is not null && properties.Bold.Val?.Value != false) style |= FontStyle.Bold;
                if (properties?.Italic is not null && properties.Italic.Val?.Value != false) style |= FontStyle.Italic;
                if (properties?.Underline is not null && properties.Underline.Val?.Value != WUnderlineValues.None) style |= FontStyle.Underline;
                if (text.Length > 0)
                {
                    _wordEditor.Select(start, text.Length);
                    _wordEditor.SelectionFont = new DrawingFont(_wordEditor.Font.FontFamily, _wordEditor.Font.Size, style);
                }
            }
            var paragraphStart = _wordEditor.TextLength - paragraph.InnerText.Length;
            var justification = paragraph.ParagraphProperties?.Justification?.Val?.Value;
            if (paragraph.InnerText.Length > 0)
            {
                _wordEditor.Select(paragraphStart, paragraph.InnerText.Length);
                _wordEditor.SelectionAlignment = justification == JustificationValues.Center ? HorizontalAlignment.Center
                    : justification == JustificationValues.Right ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            }
            if (p < paragraphs.Count - 1) _wordEditor.AppendText(Environment.NewLine);
        }
        _wordEditor.Select(0, 0);
        _status.Text = $"Synbai Writer · opened {Path.GetFileName(path)} · complex layout and embedded images are not preserved when saving";
    }

    private void LoadSpreadsheet(string path)
    {
        using var doc = SpreadsheetDocument.Open(path, false);
        var workbook = doc.WorkbookPart ?? throw new InvalidDataException("The XLSX file has no workbook.");
        var mainWorkbook = workbook.Workbook ?? throw new InvalidDataException("The XLSX workbook part is empty.");
        var firstSheet = mainWorkbook.Sheets?.Elements<Sheet>().FirstOrDefault()
            ?? throw new InvalidDataException("The XLSX file has no worksheets.");
        var worksheet = (WorksheetPart)workbook.GetPartById(firstSheet.Id!);
        var shared = workbook.SharedStringTablePart?.SharedStringTable?.Elements<SharedStringItem>().Select(x => x.InnerText).ToList() ?? [];
        var sheetData = worksheet.Worksheet ?? throw new InvalidDataException("The first worksheet is empty.");
        foreach (var row in sheetData.Descendants<Row>())
        {
            var rowIndex = checked((int)(row.RowIndex?.Value ?? 1) - 1);
            while (_sheetGrid!.Rows.Count <= rowIndex) _sheetGrid.Rows.Add();
            foreach (var cell in row.Elements<Cell>())
            {
                var (column, _) = ParseCellReference(cell.CellReference?.Value ?? "A1");
                while (_sheetGrid.Columns.Count <= column) _sheetGrid.Columns.Add(ColumnName(_sheetGrid.Columns.Count), ColumnName(_sheetGrid.Columns.Count));
                var value = cell.CellFormula is { } formula
                    ? "=" + formula.Text
                    : cell.CellValue?.Text ?? cell.InlineString?.InnerText ?? "";
                if (cell.DataType?.Value == CellValues.SharedString && int.TryParse(value, out var index) && index >= 0 && index < shared.Count)
                    value = shared[index];
                _sheetGrid[column, rowIndex].Value = value;
                var styles = workbook.WorkbookStylesPart?.Stylesheet?.CellFormats?.Elements<CellFormat>().ToList();
                var styleIndex = (int)(cell.StyleIndex?.Value ?? 0);
                if (styles is not null && styleIndex < styles.Count)
                {
                    var fontIndex = (int)(styles[styleIndex].FontId?.Value ?? 0);
                    var fonts = workbook.WorkbookStylesPart?.Stylesheet?.Fonts?.Elements<DocumentFormat.OpenXml.Spreadsheet.Font>().ToList();
                    if (fonts is not null && fontIndex < fonts.Count && fonts[fontIndex].Bold is not null)
                        _sheetGrid[column, rowIndex].Style.Font = new DrawingFont(_sheetGrid.Font, FontStyle.Bold);
                }
            }
        }
        _status.Text = $"Synbai Sheets · opened first worksheet of {Path.GetFileName(path)} · save creates a simplified copy";
    }

    private void SaveDocument(bool saveAs = false)
    {
        string? target = null;
        if (!saveAs && _savedPath is not null)
        {
            target = _savedPath;
        }
        else if (!saveAs && _sourcePath is null)
        {
            target = PickSavePath();
        }
        else if (!saveAs && _sourcePath is not null)
        {
            target = Path.Combine(Path.GetDirectoryName(_sourcePath)!, Path.GetFileNameWithoutExtension(_sourcePath) + "_edited" + Path.GetExtension(_sourcePath));
        }
        else target = PickSavePath();
        if (string.IsNullOrWhiteSpace(target)) return;

        try
        {
            var nativeExtension = _spreadsheet ? ".xlsx" : ".docx";
            if (Path.GetExtension(target).Equals(nativeExtension, StringComparison.OrdinalIgnoreCase))
            {
                if (_spreadsheet) WriteSpreadsheet(target); else WriteWord(target);
                _sourcePath = target;
                _savedPath = target;
                _status.Text = $"Saved {target}";
                MessageBox.Show(this, $"Saved a Synbai Office document to:\n{target}", "Synbai Office", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var temp = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + nativeExtension);
            try
            {
                if (_spreadsheet) WriteSpreadsheet(temp); else WriteWord(temp);
                ConversionService.Convert(temp, target);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
            _status.Text = $"Exported {target}";
            MessageBox.Show(this, $"Saved a converted copy to:\n{target}", "Synbai Office", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not save the document.\n{ex.Message}", "Synbai Office", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ConvertCurrent()
    {
        if (_sourcePath is null || !File.Exists(_sourcePath))
        {
            SaveDocument();
            if (_sourcePath is null || !File.Exists(_sourcePath)) return;
        }
        ConvertForm.ShowForFile(this, _sourcePath);
    }

    private void ReviewGrammar()
    {
        using var form = new GrammarCheckForm(_wordEditor?.Text ?? "");
        if (form.ShowDialog(this) == DialogResult.Yes)
        {
            _wordEditor!.Text = form.ResultText;
            _status.Text = "Applied grammar suggestions. Save the document to keep the changes.";
        }
    }

    private string? PickSavePath()
    {
        using var dialog = new SaveFileDialog
        {
            Filter = _spreadsheet
                ? "Excel workbook (*.xlsx)|*.xlsx|CSV file (*.csv)|*.csv|PDF file (*.pdf)|*.pdf|Plain text (*.txt)|*.txt|Word document (*.docx)|*.docx"
                : "Word document (*.docx)|*.docx|PDF file (*.pdf)|*.pdf|Plain text (*.txt)|*.txt|Rich text (*.rtf)|*.rtf|HTML file (*.html)|*.html",
            DefaultExt = _spreadsheet ? "xlsx" : "docx",
            AddExtension = true,
            FileName = _sourcePath is null ? (_spreadsheet ? "New Spreadsheet.xlsx" : "New Document.docx") : Path.GetFileNameWithoutExtension(_sourcePath) + "_edited" + Path.GetExtension(_sourcePath),
        };
        return dialog.ShowDialog(this) == DialogResult.OK ? dialog.FileName : null;
    }

    private void WriteWord(string path)
    {
        using var doc = WordprocessingDocument.Create(path, WordprocessingDocumentType.Document);
        var main = doc.AddMainDocumentPart();
        var body = new Body();
        var lines = _wordEditor!.Text.Replace("\r\n", "\n").Split('\n');
        var documentOffset = 0;
        foreach (var line in lines)
        {
            var paragraph = new Paragraph();
            if (line.Length == 0) paragraph.Append(new WRun(new DocumentFormat.OpenXml.Wordprocessing.Text("")));
            var lineStart = documentOffset;
            var runStart = 0;
            FontStyle? currentStyle = null;
            for (var i = 0; i < line.Length; i++)
            {
                _wordEditor.Select(lineStart + i, 1);
                var style = (_wordEditor.SelectionFont ?? _wordEditor.Font).Style;
                if (currentStyle is not null && style != currentStyle.Value)
                {
                    AppendStyledRun(paragraph, line[runStart..i], currentStyle.Value);
                    runStart = i;
                }
                currentStyle = style;
            }
            if (line.Length > 0) AppendStyledRun(paragraph, line[runStart..], currentStyle ?? FontStyle.Regular);
            _wordEditor.Select(lineStart, line.Length);
            paragraph.ParagraphProperties = new ParagraphProperties(new Justification
            {
                Val = _wordEditor.SelectionAlignment switch
                {
                    HorizontalAlignment.Center => JustificationValues.Center,
                    HorizontalAlignment.Right => JustificationValues.Right,
                    _ => JustificationValues.Left,
                }
            });
            body.Append(paragraph);
            documentOffset += line.Length + 1;
        }
        _wordEditor.Select(0, 0);
        main.Document = new Document(body);
        main.Document.Save();
    }

    private static void AppendStyledRun(Paragraph paragraph, string text, FontStyle style)
    {
        var properties = new WRunProperties();
        if (style.HasFlag(FontStyle.Bold)) properties.Append(new WBold());
        if (style.HasFlag(FontStyle.Italic)) properties.Append(new WItalic());
        if (style.HasFlag(FontStyle.Underline)) properties.Append(new WUnderline { Val = WUnderlineValues.Single });
        paragraph.Append(new WRun(properties, new DocumentFormat.OpenXml.Wordprocessing.Text(text) { Space = SpaceProcessingModeValues.Preserve }));
    }

    private void WriteSpreadsheet(string path)
    {
        using var doc = SpreadsheetDocument.Create(path, SpreadsheetDocumentType.Workbook);
        var workbookPart = doc.AddWorkbookPart();
        workbookPart.Workbook = new Workbook();
        var styles = workbookPart.AddNewPart<WorkbookStylesPart>();
        styles.Stylesheet = new Stylesheet(
            new DocumentFormat.OpenXml.Spreadsheet.Fonts(new DocumentFormat.OpenXml.Spreadsheet.Font(), new DocumentFormat.OpenXml.Spreadsheet.Font(new DocumentFormat.OpenXml.Spreadsheet.Bold())) { Count = 2 },
            new Fills(new Fill(new PatternFill { PatternType = PatternValues.None }), new Fill(new PatternFill { PatternType = PatternValues.Gray125 })) { Count = 2 },
            new Borders(new DocumentFormat.OpenXml.Spreadsheet.Border()) { Count = 1 },
            new CellStyleFormats(new CellFormat()) { Count = 1 },
            new CellFormats(new CellFormat { FontId = 0, FillId = 0, BorderId = 0 }, new CellFormat { FontId = 1, FillId = 0, BorderId = 0, ApplyFont = true }) { Count = 2 });
        styles.Stylesheet.Save();
        var worksheetPart = workbookPart.AddNewPart<WorksheetPart>();
        var data = new SheetData();
        for (var r = 0; r < _sheetGrid!.Rows.Count; r++)
        {
            var gridRow = _sheetGrid.Rows[r];
            if (gridRow.IsNewRow) continue;
            var row = new Row { RowIndex = (uint)(r + 1) };
            for (var c = 0; c < _sheetGrid.Columns.Count; c++)
            {
                var value = gridRow.Cells[c].Value?.ToString() ?? "";
                if (value.Length == 0) continue;
                var cell = new Cell { CellReference = ColumnName(c) + (r + 1) };
                if (gridRow.Cells[c].Style.Font?.Bold == true) cell.StyleIndex = 1;
                if (value.StartsWith('=') && value.Length > 1)
                    cell.CellFormula = new CellFormula(value[1..]);
                else
                {
                    cell.DataType = CellValues.InlineString;
                    cell.InlineString = new InlineString(new DocumentFormat.OpenXml.Spreadsheet.Text(value) { Space = SpaceProcessingModeValues.Preserve });
                }
                row.Append(cell);
            }
            data.Append(row);
        }
        worksheetPart.Worksheet = new Worksheet(data);
        worksheetPart.Worksheet.Save();
        var sheets = workbookPart.Workbook.AppendChild(new Sheets());
        sheets.Append(new Sheet { Id = workbookPart.GetIdOfPart(worksheetPart), SheetId = 1, Name = "Sheet1" });
        workbookPart.Workbook.CalculationProperties = new CalculationProperties { ForceFullCalculation = true, FullCalculationOnLoad = true };
        workbookPart.Workbook.Save();
    }

    private void NewDocument()
    {
        _sourcePath = null;
        _savedPath = null;
        if (_spreadsheet)
        {
            _sheetGrid!.Rows.Clear();
            for (var i = 0; i < 35; i++) _sheetGrid.Rows.Add();
        }
        else _wordEditor!.Clear();
        _status.Text = _spreadsheet ? "New blank spreadsheet" : "New blank document";
    }

    private static string ColumnName(int zeroBased)
    {
        var n = zeroBased + 1;
        var result = "";
        while (n > 0) { n--; result = (char)('A' + n % 26) + result; n /= 26; }
        return result;
    }

    private static (int Column, int Row) ParseCellReference(string reference)
    {
        var column = 0;
        var row = 0;
        foreach (var c in reference)
        {
            if (char.IsLetter(c)) column = column * 26 + char.ToUpperInvariant(c) - 'A' + 1;
            else if (char.IsDigit(c)) row = row * 10 + c - '0';
        }
        return (Math.Max(0, column - 1), Math.Max(0, row - 1));
    }
}
