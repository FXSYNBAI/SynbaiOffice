using PdfiumViewer;

namespace Synbai.Office;

/// <summary>
/// Vizualizator PDF integrat, bazat pe PdfiumViewer (Pdfium) — deschide PDF-uri
/// fără niciun motor PDF extern instalat. Include navigare pe pagini, zoom,
/// temă dark și retry la parole.
/// </summary>
public sealed class PdfViewerForm : Form
{
    private readonly string _path;
    private readonly PdfDocument _document;
    private readonly PdfRenderer _renderer = new();

    private readonly Label _pageLabel = new()
    {
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleCenter,
        ForeColor = Color.FromArgb(190, 210, 230),
        Font = new Font("Segoe UI", 9.5F)
    };
    private readonly ComboBox _zoomCombo = new()
    {
        Dock = DockStyle.Fill,
        DropDownStyle = ComboBoxStyle.DropDownList,
        Font = new Font("Segoe UI", 9.5F)
    };
    private readonly Button _prevButton = MakeToolButton("◀ Anterioara");
    private readonly Button _nextButton = MakeToolButton("Următoarea ▶");
    private readonly Button _zoomOutButton = MakeToolButton("−");
    private readonly Button _zoomInButton = MakeToolButton("+");
    private readonly Button _externalButton = MakeToolButton("Deschide în motor extern");

    private static readonly Font BodyFont = new("Segoe UI", 10F);

    public PdfViewerForm(string path)
    {
        _path = path;
        _document = LoadDocument(path);

        Text = $"Synbai Office — {Path.GetFileName(path)}";
        Width = 1020;
        Height = 740;
        MinimumSize = new Size(720, 480);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Color.FromArgb(12, 22, 38);
        ForeColor = Color.White;
        Font = BodyFont;

        BuildUi();

        _renderer.Load(_document);
        _renderer.ZoomMin = 0.2;
        _renderer.ZoomMax = 5;
        _zoomCombo.SelectedIndex = 0; // aplică modul „Potrivit paginii” prin handler
        UpdateNavigation();
    }

    private static PdfDocument LoadDocument(string path)
    {
        string? password = null;
        PdfException? lastPasswordError = null;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                return password is null ? PdfDocument.Load(path) : PdfDocument.Load(path, password);
            }
            catch (PdfException ex) when (ex.Error == PdfError.PasswordProtected)
            {
                lastPasswordError = ex;
                password = AskPassword();
                if (password is null) throw; // utilizatorul a anulat — păstrez eroarea originală
            }
        }
        MessageBox.Show("Parola a fost introdusă greșit de trei ori.", "Synbai Office", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        throw lastPasswordError!;
    }

    private static string? AskPassword()
    {
        using var dialog = new PasswordDialog();
        return dialog.ShowDialog() == DialogResult.OK && dialog.Password.Length > 0 ? dialog.Password : null;
    }

    private void BuildUi()
    {
        _renderer.Dock = DockStyle.Fill;
        _renderer.BackColor = Color.FromArgb(12, 22, 38);
        _renderer.DisplayRectangleChanged += (_, _) => UpdateNavigation();
        Controls.Add(_renderer);

        var toolbar = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 48,
            BackColor = Color.FromArgb(16, 26, 44),
            Padding = new Padding(8, 7, 8, 7),
            ColumnCount = 7,
            RowCount = 1
        };
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 104)); // ◀ Anterioara
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112)); // Următoarea ▶
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 158)); // combo zoom
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 34));  // −
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 34));  // +
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));  // pagina curentă
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 192)); // motor extern
        Controls.Add(toolbar);

        toolbar.Controls.Add(_prevButton, 0, 0);
        toolbar.Controls.Add(_nextButton, 1, 0);
        toolbar.Controls.Add(_zoomCombo, 2, 0);
        toolbar.Controls.Add(_zoomOutButton, 3, 0);
        toolbar.Controls.Add(_zoomInButton, 4, 0);
        toolbar.Controls.Add(_pageLabel, 5, 0);
        toolbar.Controls.Add(_externalButton, 6, 0);

        _prevButton.Click += (_, _) => GoToPage(_renderer.Page - 1);
        _nextButton.Click += (_, _) => GoToPage(_renderer.Page + 1);
        _zoomOutButton.Click += (_, _) => _renderer.ZoomOut();
        _zoomInButton.Click += (_, _) => _renderer.ZoomIn();
        _externalButton.Click += OpenExternal;

        _zoomCombo.Items.AddRange(new object[] { "Potrivit paginii", "La lățime", "La înălțime" });
        _zoomCombo.SelectedIndexChanged += ZoomModeChanged;
    }

    private void GoToPage(int page)
    {
        _renderer.Page = page; // setter-ul limitează la intervalul [0, PageCount - 1]
        UpdateNavigation();
    }

    private void ZoomModeChanged(object? sender, EventArgs e)
    {
        if (_renderer.Document is null) return;
        _renderer.ZoomMode = _zoomCombo.SelectedIndex switch
        {
            1 => PdfViewerZoomMode.FitWidth,
            2 => PdfViewerZoomMode.FitHeight,
            _ => PdfViewerZoomMode.FitBest,
        };
        _renderer.Zoom = 1; // la schimbarea modulului se reia de la scalarea „potrivit”, fără zoom manual rămas
        UpdateNavigation();
    }

    private void OpenExternal(object? sender, EventArgs e)
    {
        if (EngineRegistry.Open(_path, EngineRegistry.KindPdf))
        {
            MessageBox.Show("PDF-ul a fost deschis în motorul extern.", "Synbai Office", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        else
        {
            MessageBox.Show(
                EngineRegistry.LastError ?? "Motorul extern nu a putut fi pornit.",
                "Synbai Office", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void UpdateNavigation()
    {
        if (_document.PageCount == 0) return;
        var page = Math.Clamp(_renderer.Page, 0, _document.PageCount - 1);
        _pageLabel.Text = $"Pagina {page + 1} din {_document.PageCount}";
        _prevButton.Enabled = page > 0;
        _nextButton.Enabled = page < _document.PageCount - 1;
    }

    private static Button MakeToolButton(string text) => new()
    {
        Text = text,
        Dock = DockStyle.Fill,
        BackColor = Color.FromArgb(42, 86, 150),
        ForeColor = Color.White,
        FlatStyle = FlatStyle.Flat,
        Font = new Font("Segoe UI", 9.5F),
        Margin = new Padding(2),
    };

    /// <summary>Mesaj prietenos în română pentru o eroare Pdfium (folosit de MainForm).</summary>
    public static string FriendlyMessage(PdfException ex) => ex.Error switch
    {
        PdfError.CannotOpenFile => "PDF-ul nu a putut fi deschis (fișier inexistent, acces refuzat sau fișier corupt).",
        PdfError.InvalidFormat => "PDF-ul nu este în format valid.",
        PdfError.PasswordProtected => "PDF-ul este protejat cu parolă.",
        PdfError.UnsupportedSecurityScheme => "PDF-ul folosește un sistem de securitate care nu este suportat.",
        PdfError.PageNotFound => "Pagina cerută nu există în PDF.",
        _ => "PDF-ul nu a putut fi deschis.",
    };

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _renderer.Dispose();
            _document.Dispose();
        }
        base.Dispose(disposing);
    }

    /// <summary>Dialog simplu pentru parola PDF, în tema întunecată a aplicației.</summary>
    private sealed class PasswordDialog : Form
    {
        private readonly TextBox _box = new()
        {
            Dock = DockStyle.Fill,
            UseSystemPasswordChar = true,
            Font = new Font("Segoe UI", 11F),
            BackColor = Color.FromArgb(20, 32, 52),
            ForeColor = Color.White,
        };

        public string Password => _box.Text;

        public PasswordDialog()
        {
            Text = "Parolă PDF";
            Width = 440;
            Height = 190;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Color.FromArgb(12, 22, 38);
            ForeColor = Color.White;
            Font = new Font("Segoe UI", 10F);

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(20), ColumnCount = 1, RowCount = 3 };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Controls.Add(root);

            root.Controls.Add(new Label
            {
                Text = "Acest PDF este protejat cu parolă. Introdu parola:",
                Dock = DockStyle.Fill,
                ForeColor = Color.FromArgb(205, 220, 235)
            }, 0, 0);
            root.Controls.Add(_box, 0, 1);

            var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
            root.Controls.Add(buttons, 0, 2);
            var ok = MakeDialogButton("Deschide");
            var cancel = MakeDialogButton("Anulează");
            ok.Click += (_, _) => DialogResult = DialogResult.OK;
            cancel.Click += (_, _) => DialogResult = DialogResult.Cancel;
            buttons.Controls.Add(ok);
            buttons.Controls.Add(cancel);

            AcceptButton = ok;
            CancelButton = cancel;
            Shown += (_, _) => _box.Focus();
        }

        private static Button MakeDialogButton(string text) => new()
        {
            Text = text,
            AutoSize = true,
            BackColor = Color.FromArgb(42, 86, 150),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Padding = new Padding(12, 7, 12, 7),
            Margin = new Padding(4),
        };
    }
}