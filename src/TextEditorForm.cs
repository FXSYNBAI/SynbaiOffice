using System.Text;

namespace Synbai.Office;

/// <summary>
/// Built-in editor for TXT, CSV and RTF files. CSV files can also be edited as a table.
/// </summary>
public sealed class TextEditorForm : Form
{
    private string _path;
    private Encoding _encoding = Encoding.UTF8;
    private string _eol = "\r\n"; // sfârșitul de linie al fișierului original ("\r\n" sau "\n")
    private bool _isRtf;
    private TextBoxBase _edit = null!;
    private bool _dirty;
    private bool _loading; // setat în LoadContent, ca TextChanged-ul de încărcare să nu marcheze modificarea
    private bool _gridMode;
    private char _delimiter = ',';
    private int _searchPos;
    private FindDialog? _findDialog;
    private Button? _gridToggleButton;

    /// <summary>True when the user saved the file from this editor.</summary>
    public bool WasSaved { get; private set; }

    private static readonly Color Bg = UiTheme.Canvas;
    private static readonly Color EditorBg = UiTheme.Surface;
    private static readonly Color ToolbarBg = UiTheme.Surface;

    private readonly TextBox _textBox = new()
    {
        Dock = DockStyle.Fill,
        Multiline = true,
        ScrollBars = ScrollBars.Both,
        WordWrap = true,
        AcceptsReturn = true,
        AcceptsTab = true,
        Font = new Font("Consolas", 10.5F),
        BackColor = EditorBg,
        ForeColor = UiTheme.Text,
        BorderStyle = BorderStyle.None,
    };

    private readonly RichTextBox _richTextBox = new()
    {
        Dock = DockStyle.Fill,
        Font = new Font("Segoe UI", 10.5F),
        BackColor = EditorBg,
        ForeColor = UiTheme.Text,
        BorderStyle = BorderStyle.None,
    };

    private readonly DataGridView _grid = new()
    {
        Dock = DockStyle.Fill,
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        AllowUserToResizeRows = false,
        RowHeadersVisible = false,
        ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
        AutoGenerateColumns = false,
        BackgroundColor = EditorBg,
        ForeColor = UiTheme.Text,
        GridColor = UiTheme.Border,
        EnableHeadersVisualStyles = false,
        ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle { BackColor = UiTheme.Secondary, ForeColor = UiTheme.Text, SelectionBackColor = UiTheme.AccentLight, SelectionForeColor = UiTheme.Text },
        DefaultCellStyle = new DataGridViewCellStyle { BackColor = UiTheme.Surface, ForeColor = UiTheme.Text, SelectionBackColor = UiTheme.AccentLight, SelectionForeColor = UiTheme.Text },
        AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle { BackColor = Color.FromArgb(249, 250, 252), ForeColor = UiTheme.Text, SelectionBackColor = UiTheme.AccentLight, SelectionForeColor = UiTheme.Text },
    };

    private readonly Label _statusLabel = new()
    {
        AutoSize = true,
        ForeColor = UiTheme.Muted,
        Font = new Font("Segoe UI", 9.5F),
    };

    public TextEditorForm(string path)
    {
        _path = path;
        _isRtf = Path.GetExtension(path).Equals(".rtf", StringComparison.OrdinalIgnoreCase);

        Text = $"Synbai Office — {Path.GetFileName(path)}";
        Width = 980;
        Height = 720;
        MinimumSize = new Size(640, 420);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Bg;
        ForeColor = UiTheme.Text;
        Font = new Font("Segoe UI", 10F);

        BuildUi();
        LoadContent();
    }

    private void LoadContent()
    {
        _loading = true;
        try
        {
            if (_isRtf)
            {
                _edit = _richTextBox;
                _richTextBox.LoadFile(_path, RichTextBoxStreamType.RichText);
                _encoding = Encoding.UTF8; // RTF nu necesită gestionare de encoding
                _eol = "\r\n";
            }
            else
            {
                _edit = _textBox;
                var bytes = File.ReadAllBytes(_path);
                var (text, encoding, eol) = DetectText(bytes);
                _encoding = encoding;
                _eol = eol;
                _textBox.Text = text;

                if (IsCsv(_path) && TryBuildGrid()) SwitchToGrid();
            }
        }
        finally
        {
            _loading = false;
        }
        UpdateTitle();
        UpdateStatus();
    }

    private static bool IsCsv(string path) =>
        Path.GetExtension(path).Equals(".csv", StringComparison.OrdinalIgnoreCase);

    /// <summary>Detects a text file's encoding and line ending.</summary>
    private static (string text, Encoding encoding, string eol) DetectText(byte[] bytes)
    {
        var body = StripBom(bytes, out var bomEncoding);
        Encoding encoding;
        string text;
        try
        {
            // UTF-8 strict: doar secvențele valide UTF-8 sunt decodate cu succes.
            encoding = bomEncoding ?? new UTF8Encoding(false, true);
            text = encoding.GetString(body);
        }
        catch (DecoderFallbackException)
        {
            encoding = Windows1250();
            text = encoding.GetString(body);
        }
        var eol = text.Contains("\r\n") ? "\r\n" : "\n";
        return (text, encoding, eol);
    }

    private static Encoding Windows1250()
    {
        try { return Encoding.GetEncoding(1250); }
        catch { return Encoding.Latin1; }
    }

    private static byte[] StripBom(byte[] bytes, out Encoding? bomEncoding)
    {
        bomEncoding = null;
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            // UTF-8 cu BOM: emitem din nou BOM-ul la salvare, ca fișierul să-și păstreze formatul.
            bomEncoding = new UTF8Encoding(true);
            return bytes[3..];
        }
        if (bytes.Length >= 2)
        {
            if (bytes[0] == 0xFF && bytes[1] == 0xFE)
            {
                bomEncoding = Encoding.Unicode;
                return bytes[2..];
            }
            if (bytes[0] == 0xFE && bytes[1] == 0xFF)
            {
                bomEncoding = Encoding.BigEndianUnicode;
                return bytes[2..];
            }
        }
        return bytes;
    }

    /// <summary>Detects the CSV delimiter from the first line.</summary>
    private static char DetectDelimiter(string text)
    {
        var firstLine = text.Split('\n')[0].TrimEnd('\r');
        var comma = 0; var semi = 0; var tab = 0;
        foreach (var c in firstLine)
        {
            if (c == ',') comma++;
            else if (c == ';') semi++;
            else if (c == '\t') tab++;
        }
        if (tab > comma && tab > semi) return '\t';
        if (semi > comma) return ';';
        return ',';
    }

    // ─────────────────────────── UI ───────────────────────────

    private void BuildUi()
    {
        var toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 44,
            FlowDirection = FlowDirection.LeftToRight,
            Padding = new Padding(6, 6, 6, 6),
            BackColor = ToolbarBg,
            WrapContents = false,
        };

        toolbar.Controls.Add(MakeToolButton("Open", () => OpenFile()));
        toolbar.Controls.Add(MakeToolButton("Save", () => Save()));
        toolbar.Controls.Add(MakeToolButton("Save as…", () => SaveAs()));
        toolbar.Controls.Add(new Label { Text = "  " });
        toolbar.Controls.Add(MakeToolButton("Find and replace", () => ShowFindDialog(null, EventArgs.Empty)));
        toolbar.Controls.Add(MakeToolButton("Convert…", () => ConvertCurrent()));
        _gridToggleButton = UiTheme.Button("Table view");
        _gridToggleButton.Width = 100;
        _gridToggleButton.Height = 34;
        _gridToggleButton.Margin = new Padding(0, 0, 6, 0);
        _gridToggleButton.Visible = !_isRtf;
        _gridToggleButton.Click += ToggleGrid;
        toolbar.Controls.Add(_gridToggleButton);

        var center = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Surface, Padding = new Padding(10) };
        Controls.Add(center);

        Controls.Add(toolbar);

        var statusStrip = new Panel { Dock = DockStyle.Bottom, Height = 30, BackColor = ToolbarBg };
        statusStrip.Paint += (_, e) => { using var pen = new Pen(UiTheme.Border); e.Graphics.DrawLine(pen, 0, 0, statusStrip.Width, 0); };
        statusStrip.Controls.Add(_statusLabel);
        _statusLabel.Location = new Point(10, 6);
        Controls.Add(statusStrip);

        _grid.CellEndEdit += (_, _) => SetGridDirty(true);

        // editorul activ e adăugat în centrul layout-ului
        SetActiveEditor(_isRtf ? _richTextBox : _textBox);

        _textBox.TextChanged += (_, _) => OnEdited();
        _richTextBox.TextChanged += (_, _) => OnEdited();
        KeyPreview = true;
        KeyDown += OnKeyDown;
    }

    private static Button MakeToolButton(string text, Action onClick)
    {
        var b = UiTheme.Button(text);
        b.Font = new Font("Segoe UI", 9.5F);
        b.Width = 124;
        b.Height = 34;
        b.Margin = new Padding(0, 0, 6, 0);
        b.Click += (_, _) => onClick();
        return b;
    }

    /// <summary>Arată doar un singur editor (text, rich text sau tabel) în zona centrală.</summary>
    private void SetActiveEditor(Control editor)
    {
        foreach (var c in new Control[] { _textBox, _richTextBox, _grid })
        {
            c.Visible = false;
            if (c.Parent is not null) c.Parent.Controls.Remove(c);
        }
        // gasește panelul central (DockStyle.Fill)
        var center = Controls.OfType<Panel>().FirstOrDefault(p => p.Dock == DockStyle.Fill);
        if (center is null)
        {
            center = new Panel { Dock = DockStyle.Fill };
            Controls.Add(center);
            center.BringToFront();
        }
        editor.Parent = center;
        editor.Visible = true;
        editor.BringToFront();
    }

    private void ToggleGrid(object? sender, EventArgs e)
    {
        if (_gridMode)
        {
            _gridMode = false;
            if (_gridToggleButton is not null) _gridToggleButton.Text = "Table view";
            SyncGridToText();
            SetActiveEditor(_textBox);
            return;
        }
        if (!IsCsv(_path))
        {
            MessageBox.Show(this, "Table view is available only for CSV files.", "Table view",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (TryBuildGrid())
        {
            _gridMode = true;
            if (_gridToggleButton is not null) _gridToggleButton.Text = "Text view";
            SetActiveEditor(_grid);
        }
        else
        {
            MessageBox.Show(this, "Could not build a table from the CSV content.", "Table view",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void SwitchToGrid()
    {
        _gridMode = true;
        if (_gridToggleButton is not null) _gridToggleButton.Text = "Text view";
        SetActiveEditor(_grid);
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Control)
        {
            switch (e.KeyCode)
            {
                case Keys.S:
                    Save();
                    e.Handled = true;
                    break;
                case Keys.F:
                    ShowFindDialog(sender, e);
                    e.Handled = true;
                    break;
                case Keys.H:
                    ShowFindDialog(sender, e);
                    e.Handled = true;
                    break;
            }
        }
        else if (e.KeyCode == Keys.Escape)
        {
            if (_findDialog?.Visible == true) _findDialog.Close();
        }
    }

    private void OnEdited()
    {
        if (_loading) return; // încărcarea inițială nu e o modificare a utilizatorului
        _dirty = true;
        UpdateTitle();
    }

    private void UpdateTitle()
    {
        var name = Path.GetFileName(_path);
        Text = $"{(_dirty ? "● " : "")}{name} — Synbai Office";
        UpdateStatus();
    }

    private void UpdateStatus()
    {
        if (_isRtf)
        {
            _statusLabel.Text = $"RTF · {CountLines()} lines";
            return;
        }
        var enc = EncodingName(_encoding);
        _statusLabel.Text = IsCsv(_path)
            ? $"CSV · delimiter '{_delimiter}' · {enc} · {CountRows()} rows"
            : $"{enc} · {CountLines()} lines";
    }

    private static string EncodingName(Encoding encoding)
    {
        if (encoding is UTF8Encoding) return encoding.GetPreamble().Length > 0 ? "UTF-8 (BOM)" : "UTF-8";
        if (encoding == Encoding.Unicode) return "UTF-16 LE";
        if (encoding == Encoding.BigEndianUnicode) return "UTF-16 BE";
        if (encoding.CodePage == 1250) return "Windows-1250";
        return encoding.WebName;
    }

    private int CountLines() => _textBox.Text.Split('\n').Length;

    private int CountRows() => _gridMode
        ? Math.Max(_grid.Rows.Count, 1)
        : _textBox.Text.Split('\n').Length;

    // ─────────────────────────── CSV: tabel ───────────────────────────

    /// <summary>Builds the table from CSV text and detects its delimiter.</summary>
    private bool TryBuildGrid()
    {
        try
        {
            var text = _textBox.Text.Replace("\r\n", "\n");
            _delimiter = DetectDelimiter(text);
            var headers = ParseCsvLine(text.Split('\n')[0], _delimiter);
            _grid.Columns.Clear();
            for (var i = 0; i < headers.Length; i++)
                _grid.Columns.Add($"c{i}", $"Column {i + 1}");
            // toate liniile intră ca rânduri (inclusiv prima), ca textul să fie recuperat identic
            foreach (var line in text.Split('\n'))
                if (line.Length > 0)
                    _grid.Rows.Add(ParseCsvLine(line, _delimiter));
            return true;
        }
        catch (Exception ex)
        {
            Program.Log("CSV-grid", ex);
            return false;
        }
    }

    /// <summary>Serializes the table back to CSV.</summary>
    private void SyncGridToText()
    {
        var lines = new List<string>();
        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (row.IsNewRow) continue;
            var cells = new List<string>();
            foreach (DataGridViewCell cell in row.Cells)
                cells.Add(CsvEscape(cell.Value?.ToString() ?? string.Empty));
            lines.Add(string.Join(_delimiter, cells));
        }
        _textBox.Text = string.Join(_eol, lines);
    }

    private static string CsvEscape(string value)
    {
        if (value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\t'))
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        return value;
    }

    /// <summary>Parsează o linie CSV cu gestionarea quote-urilor și a delimiter-lor escape.</summary>
    private static string[] ParseCsvLine(string line, char delimiter)
    {
        var result = new List<string>();
        var current = new StringBuilder();
        var inQuotes = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    // double-quote escaped?
                    if (i + 1 < line.Length && line[i + 1] == '"')
                    {
                        current.Append('"');
                        i++;
                    }
                    else inQuotes = false;
                }
                else current.Append(c);
            }
            else if (c == '"') inQuotes = true;
            else if (c == delimiter)
            {
                result.Add(current.ToString());
                current.Clear();
            }
            else current.Append(c);
        }
        result.Add(current.ToString());
        return result.ToArray();
    }

    /// <summary>Marchează tabela modificată (doar la schimbări reale de la utilizator).</summary>
    private void SetGridDirty(bool dirty)
    {
        if (dirty != _dirty) { _dirty = dirty; UpdateTitle(); }
    }

    // ─────────────────────────── Salvare / Deschidere ───────────────────────────

    private bool Save()
    {
        // Dacă suntem în modul tabel, sincronizăm grid-ul în text înainte de salvare,
        // altfel s-ar salva vechiul conținut (de dinaintea editei în grid).
        if (_gridMode) SyncGridToText();
        return SaveTo(_path);
    }

    private bool SaveTo(string path)
    {
        try
        {
            if (_isRtf)
                _richTextBox.SaveFile(path, RichTextBoxStreamType.RichText);
            else
                File.WriteAllText(path, _textBox.Text, _encoding);

            _path = path;
            _dirty = false;
            WasSaved = true;
            UpdateTitle();
            return true;
        }
        catch (Exception ex)
        {
            Program.Log("Save", ex);
            MessageBox.Show(this, $"Could not save the file.\n{ex.Message}", "Save",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
    }

    private void SaveAs()
    {
        using var dialog = new SaveFileDialog
        {
            Title = "Save as…",
            FileName = Path.GetFileName(_path),
            Filter = "Word document (*.docx)|*.docx|PDF file (*.pdf)|*.pdf|Excel workbook (*.xlsx)|*.xlsx|CSV file (*.csv)|*.csv|Rich text (*.rtf)|*.rtf|Plain text (*.txt)|*.txt|HTML file (*.html)|*.html|All files (*.*)|*.*",
            DefaultExt = Path.GetExtension(_path).TrimStart('.'),
            AddExtension = true,
        };
        var dir = Path.GetDirectoryName(_path);
        if (dir is not null && Directory.Exists(dir)) dialog.InitialDirectory = dir;
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        if (_gridMode) SyncGridToText();
        var targetExt = Path.GetExtension(dialog.FileName).ToLowerInvariant();
        var currentExt = Path.GetExtension(_path).ToLowerInvariant();
        try
        {
            if (targetExt == currentExt && (targetExt is ".txt" or ".csv" or ".rtf"))
            {
                SaveTo(dialog.FileName);
                return;
            }
            var text = _isRtf ? _richTextBox.Text : _textBox.Text;
            ConversionService.ConvertText(text, dialog.FileName);
            _statusLabel.Text = $"Exported: {Path.GetFileName(dialog.FileName)}";
            MessageBox.Show(this, $"Saved a converted copy to:\n{dialog.FileName}", "Synbai Office", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not save the converted file.\n{ex.Message}", "Save as", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private static string FilterFor(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".csv" => "CSV files (*.csv)|*.csv|All files (*.*)|*.*",
        ".rtf" => "RTF files (*.rtf)|*.rtf|All files (*.*)|*.*",
        _ => "Text files (*.txt)|*.txt|All files (*.*)|*.*",
    };

    private void OpenFile()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Open",
            Filter = "Text, CSV and RTF files (*.txt;*.csv;*.rtf)|*.txt;*.csv;*.rtf|All files (*.*)|*.*",
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        OpenNew(dialog.FileName);
    }

    /// <summary>Încarcă un fișier nou în aceeași fereastră (redeschide).</summary>
    private void OpenNew(string path)
    {
        try
        {
            _path = path;
            _isRtf = Path.GetExtension(path).Equals(".rtf", StringComparison.OrdinalIgnoreCase);
            _gridMode = false;
            if (_gridToggleButton is not null) _gridToggleButton.Visible = !_isRtf;
            LoadContent();
            _dirty = false;
            WasSaved = false;
            UpdateTitle();
            Text = $"Synbai Office — {Path.GetFileName(path)}";
        }
        catch (Exception ex)
        {
            Program.Log("Open", ex);
            MessageBox.Show(this, $"Could not open the file.\n{ex.Message}", "Open",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ConvertCurrent()
    {
        if (_dirty && !Save()) return;
        ConvertForm.ShowForFile(this, _path);
    }

    // ─────────────────────────── Căutare / Înlocuire ───────────────────────────

    private void ShowFindDialog(object? sender, EventArgs e)
    {
        if (_gridMode)
        {
            MessageBox.Show(this,
                "Search is available in text mode. Switch from Table view to Text view first.",
                "Find and replace", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        _findDialog ??= new FindDialog(this);
        _findDialog.Show();
        _findDialog.BringToFront();
    }

    /// <summary>Caută într-un editor: RichTextBox folosește Find nativ, TextBox pe IndexOf.</summary>
    private int FindInEditor(string query, int start)
    {
        if (_edit is RichTextBox r) return r.Find(query, start, RichTextBoxFinds.None);
        return _textBox.Text.IndexOf(query, Math.Max(start, 0), StringComparison.Ordinal);
    }

    /// <summary>Caută următoarea apariție (cu wrap). true dacă ceva a fost găsit.</summary>
    private bool FindNext(string query)
    {
        if (string.IsNullOrEmpty(query)) return false;
        var idx = FindInEditor(query, _searchPos);
        if (idx < 0) idx = FindInEditor(query, 0);
        if (idx < 0) return false;
        _edit.Select(idx, query.Length);
        _edit.ScrollToCaret();
        _searchPos = idx + query.Length;
        return true;
    }

    /// <summary>Înlocuiește selecția curentă (dacă este activă).</summary>
    private void ReplaceCurrent(string replacement)
    {
        if (_edit.SelectionLength == 0) return;
        _edit.SelectedText = replacement;
        _searchPos = _edit.SelectionStart + replacement.Length;
    }

    /// <summary>Înlocuiește toate aparițiile; întoarce numărul de înlocuiri.</summary>
    private int ReplaceAll(string query, string replacement)
    {
        if (string.IsNullOrEmpty(query)) return 0;
        _searchPos = 0;
        var count = 0;
        while (true)
        {
            var idx = FindInEditor(query, _searchPos);
            if (idx < 0) break;
            _edit.Select(idx, query.Length);
            _edit.SelectedText = replacement;
            _searchPos = _edit.SelectionStart + replacement.Length;
            count++;
        }
        _searchPos = 0;
        return count;
    }

    // ─────────────────────────── Închidere ───────────────────────────

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_dirty)
        {
            var answer = MessageBox.Show(this,
                "This file has unsaved changes. Save them before closing?",
                "Unsaved changes", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (answer == DialogResult.Cancel) { e.Cancel = true; return; }
            if (answer == DialogResult.Yes && !Save()) { e.Cancel = true; return; }
        }
        _findDialog?.Close();
        base.OnFormClosing(e);
    }

    /// <summary>Find and replace dialog owned by the editor.</summary>
    private sealed class FindDialog : Form
    {
        private readonly TextEditorForm _owner;
        private readonly TextBox _findBox = new() { Dock = DockStyle.Fill };
        private readonly TextBox _replaceBox = new() { Dock = DockStyle.Fill };
        private readonly Label _resultLabel = new()
        {
            AutoSize = true,
            ForeColor = UiTheme.Muted,
            Font = new Font("Segoe UI", 9F),
        };

        public FindDialog(TextEditorForm owner)
        {
            _owner = owner;
            Text = "Find and replace";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = UiTheme.Canvas;
            ForeColor = UiTheme.Text;
            Font = new Font("Segoe UI", 9.5F);
            ClientSize = new Size(420, 190);

            var panel = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(12),
                ColumnCount = 2,
                RowCount = 4,
            };
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            panel.BackColor = UiTheme.Canvas;
            panel.Controls.Add(new Label { Text = "Find:", TextAlign = ContentAlignment.MiddleLeft, ForeColor = UiTheme.Text }, 0, 0);
            panel.Controls.Add(_findBox, 1, 0);
            panel.Controls.Add(new Label { Text = "Replace:", TextAlign = ContentAlignment.MiddleLeft, ForeColor = UiTheme.Text }, 0, 1);
            panel.Controls.Add(_replaceBox, 1, 1);

            var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight };
            buttons.Controls.Add(MakeButton("Find next", (_, _) =>
            {
                var found = _owner.FindNext(_findBox.Text);
                _resultLabel.Text = found ? "Found." : "No more matches.";
            }));
            buttons.Controls.Add(MakeButton("Replace", (_, _) =>
            {
                if (_owner.FindNext(_findBox.Text)) _owner.ReplaceCurrent(_replaceBox.Text);
                else _resultLabel.Text = "No more matches.";
            }));
            buttons.Controls.Add(MakeButton("Replace all", (_, _) =>
            {
                var n = _owner.ReplaceAll(_findBox.Text, _replaceBox.Text);
                _resultLabel.Text = n > 0 ? $"{n} replacement(s)." : "No matches found.";
            }));
            buttons.Controls.Add(MakeButton("Close", (_, _) => Close()));
            panel.Controls.Add(buttons, 0, 2);
            panel.SetColumnSpan(buttons, 2);
            panel.Controls.Add(_resultLabel, 0, 3);
            panel.SetColumnSpan(_resultLabel, 2);

            Controls.Add(panel);
            AcceptButton = null;
            _findBox.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; OnFindNext(); } };
        }

        private static Button MakeButton(string text, EventHandler onClick)
        {
            var b = UiTheme.Button(text);
            b.Width = 108;
            b.Height = 34;
            b.Margin = new Padding(0, 0, 6, 0);
            b.Click += onClick;
            return b;
        }

        private void OnFindNext()
        {
            var found = _owner.FindNext(_findBox.Text);
            _resultLabel.Text = found ? "Found." : "No more matches.";
        }
    }
}
