using System.Text;

namespace Synbai.Office;

/// <summary>
/// Editor de text integrat pentru fișiere TXT, CSV și RTF — le deschide și
/// salvează fără niciun motor de birou extern instalat. Fișierele CSV pot fi
/// afișate și editate și ca tabel (comutarea „Tabel”/„Text”).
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

    /// <summary>true dacă utilizatorul a salvat fișierul din acest editor (folosit de MainForm).</summary>
    public bool WasSaved { get; private set; }

    private static readonly Color Bg = Color.FromArgb(12, 22, 38);
    private static readonly Color EditorBg = Color.FromArgb(20, 32, 52);
    private static readonly Color ToolbarBg = Color.FromArgb(16, 26, 44);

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
        ForeColor = Color.White,
        BorderStyle = BorderStyle.None,
    };

    private readonly RichTextBox _richTextBox = new()
    {
        Dock = DockStyle.Fill,
        Font = new Font("Segoe UI", 10.5F),
        BackColor = EditorBg,
        ForeColor = Color.White,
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
    };

    private readonly Label _statusLabel = new()
    {
        AutoSize = true,
        ForeColor = Color.FromArgb(190, 210, 230),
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
        ForeColor = Color.White;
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

    /// <summary>Detectează encodingul și sfârșitul de linie al unui fișier text.</summary>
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

    /// <summary>Detectează delimitatorul CSV din prima linie (virgulă, punct și virgulă sau tab).</summary>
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

        toolbar.Controls.Add(MakeToolButton("Deschide", () => OpenFile()));
        toolbar.Controls.Add(MakeToolButton("Salvează", () => Save()));
        toolbar.Controls.Add(MakeToolButton("Salvează ca…", () => SaveAs()));
        toolbar.Controls.Add(new Label { Text = "  " });
        toolbar.Controls.Add(MakeToolButton("Caută / Înlocuiește", () => ShowFindDialog(null, EventArgs.Empty)));
        toolbar.Controls.Add(MakeToolButton("Deschide în motor", () => OpenInEngine()));
        _gridToggleButton = new Button
        {
            Text = "Tabel",
            BackColor = Color.FromArgb(42, 86, 150),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 9.5F),
            Width = 90,
            Height = 30,
            Cursor = Cursors.Hand,
            Margin = new Padding(0, 0, 6, 0),
            Visible = !_isRtf,
        };
        _gridToggleButton.FlatAppearance.BorderSize = 0;
        _gridToggleButton.Click += ToggleGrid;
        toolbar.Controls.Add(_gridToggleButton);

        // panelul central (Fill) se adaugă primul, ca să nu acopere bara de instrumente
        var center = new Panel { Dock = DockStyle.Fill };
        Controls.Add(center);

        Controls.Add(toolbar);

        var statusStrip = new Panel { Dock = DockStyle.Bottom, Height = 28, BackColor = ToolbarBg };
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
        var b = new Button
        {
            Text = text,
            BackColor = Color.FromArgb(42, 86, 150),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 9.5F),
            Width = 110,
            Height = 30,
            Cursor = Cursors.Hand,
            Margin = new Padding(0, 0, 6, 0),
        };
        b.FlatAppearance.BorderSize = 0;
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
            SyncGridToText();
            SetActiveEditor(_textBox);
            return;
        }
        if (!IsCsv(_path))
        {
            MessageBox.Show(this, "Modul tabel există doar pentru fișiere CSV.", "Tabel",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (TryBuildGrid())
        {
            _gridMode = true;
            SetActiveEditor(_grid);
        }
        else
        {
            MessageBox.Show(this, "Nu am putut construi tabelul din conținutul CSV.", "Tabel",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void SwitchToGrid()
    {
        _gridMode = true;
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
            _statusLabel.Text = $"RTF · {CountLines()} linii";
            return;
        }
        var enc = EncodingName(_encoding);
        _statusLabel.Text = IsCsv(_path)
            ? $"CSV · delimitator „{_delimiter}” · {enc} · {CountRows()} linii"
            : $"{enc} · {CountLines()} linii";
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

    /// <summary>Reconstruiește tabelul din textul CSV (detectează delimitatorul).</summary>
    private bool TryBuildGrid()
    {
        try
        {
            var text = _textBox.Text.Replace("\r\n", "\n");
            _delimiter = DetectDelimiter(text);
            var headers = ParseCsvLine(text.Split('\n')[0], _delimiter);
            _grid.Columns.Clear();
            for (var i = 0; i < headers.Length; i++)
                _grid.Columns.Add($"c{i}", $"Coloana {i + 1}");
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

    /// <summary>Împacetează tabelul înapoi în text CSV (quoting minim: virgule, ghilimele, noapte).</summary>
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
            Program.Log("Salvare", ex);
            MessageBox.Show(this, $"Nu am putut salva fișierul.\n{ex.Message}", "Salvare",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
    }

    private void SaveAs()
    {
        using var dialog = new SaveFileDialog
        {
            Title = "Salvează ca…",
            FileName = Path.GetFileName(_path),
            Filter = FilterFor(_path),
        };
        var dir = Path.GetDirectoryName(_path);
        if (dir is not null && Directory.Exists(dir)) dialog.InitialDirectory = dir;
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        SaveTo(dialog.FileName);
    }

    private static string FilterFor(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".csv" => "Fișiere CSV (*.csv)|*.csv|Toate fișierele (*.*)|*.*",
        ".rtf" => "Fișiere RTF (*.rtf)|*.rtf|Toate fișierele (*.*)|*.*",
        _ => "Fișiere text (*.txt)|*.txt|Toate fișierele (*.*)|*.*",
    };

    private void OpenFile()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Deschide",
            Filter = "Fișiere text, CSV, RTF (*.txt;*.csv;*.rtf)|*.txt;*.csv;*.rtf|Toate fișierele (*.*)|*.*",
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
            Program.Log("Deschidere", ex);
            MessageBox.Show(this, $"Nu am putut deschide fișierul.\n{ex.Message}", "Deschidere",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void OpenInEngine()
    {
        if (!EngineRegistry.Open(_path, EngineRegistry.KindOffice))
            MessageBox.Show(this,
                "Nu am găsit un motor de birou care să deschină acest fișier.\n" +
                (EngineRegistry.LastError ?? "Adaugă un motor în folderul engines\\office."),
                "Motor extern", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    // ─────────────────────────── Căutare / Înlocuire ───────────────────────────

    private void ShowFindDialog(object? sender, EventArgs e)
    {
        if (_gridMode)
        {
            MessageBox.Show(this,
                "Căutarea funcționează doar în modul „Text”. Comută pe „Text” (butonul „Tabel”) mai întâi.",
                "Căutare", MessageBoxButtons.OK, MessageBoxIcon.Information);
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
                "Fișierul are modificări nesalvate. Vrei să le salvezi înainte de închidere?",
                "Modificări nesalvate", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (answer == DialogResult.Cancel) { e.Cancel = true; return; }
            if (answer == DialogResult.Yes && !Save()) { e.Cancel = true; return; }
        }
        _findDialog?.Close();
        base.OnFormClosing(e);
    }

    /// <summary>Dialog modest de căutare/înlocuire, atașat editorului.</summary>
    private sealed class FindDialog : Form
    {
        private readonly TextEditorForm _owner;
        private readonly TextBox _findBox = new() { Dock = DockStyle.Fill };
        private readonly TextBox _replaceBox = new() { Dock = DockStyle.Fill };
        private readonly Label _resultLabel = new()
        {
            AutoSize = true,
            ForeColor = Color.FromArgb(190, 210, 230),
            Font = new Font("Segoe UI", 9F),
        };

        public FindDialog(TextEditorForm owner)
        {
            _owner = owner;
            Text = "Caută / Înlocuiește";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Color.FromArgb(12, 22, 38);
            ForeColor = Color.White;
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

            panel.Controls.Add(new Label { Text = "Caută:", TextAlign = ContentAlignment.MiddleLeft }, 0, 0);
            panel.Controls.Add(_findBox, 1, 0);
            panel.Controls.Add(new Label { Text = "Înlocuiește:", TextAlign = ContentAlignment.MiddleLeft }, 0, 1);
            panel.Controls.Add(_replaceBox, 1, 1);

            var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight };
            buttons.Controls.Add(MakeButton("Următoarea", (_, _) =>
            {
                var found = _owner.FindNext(_findBox.Text);
                _resultLabel.Text = found ? "Găsit." : "Nu există apariții mai mult.";
            }));
            buttons.Controls.Add(MakeButton("Înlocuiește", (_, _) =>
            {
                if (_owner.FindNext(_findBox.Text)) _owner.ReplaceCurrent(_replaceBox.Text);
                else _resultLabel.Text = "Nu există apariții mai mult.";
            }));
            buttons.Controls.Add(MakeButton("Înlocuiește tot", (_, _) =>
            {
                var n = _owner.ReplaceAll(_findBox.Text, _replaceBox.Text);
                _resultLabel.Text = n > 0 ? $"{n} înlocuiri." : "Nu există apariții.";
            }));
            buttons.Controls.Add(MakeButton("Închide", (_, _) => Close()));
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
            var b = new Button
            {
                Text = text,
                BackColor = Color.FromArgb(42, 86, 150),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Width = 100,
                Height = 28,
                Margin = new Padding(0, 0, 6, 0),
            };
            b.FlatAppearance.BorderSize = 0;
            b.Click += onClick;
            return b;
        }

        private void OnFindNext()
        {
            var found = _owner.FindNext(_findBox.Text);
            _resultLabel.Text = found ? "Găsit." : "Nu există apariții mai mult.";
        }
    }
}