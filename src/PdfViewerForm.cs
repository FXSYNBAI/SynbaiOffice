using PdfiumViewer;

namespace Synbai.Office;

/// <summary>
/// Vizualizator PDF integrat, bazat pe PdfiumViewer (Pdfium) — deschide PDF-uri
/// without requiring an external PDF engine. Includes page navigation, zoom,
/// a light workspace and password retry.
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
        ForeColor = UiTheme.Text,
        Font = new Font("Segoe UI", 9.5F)
    };
    private readonly ComboBox _zoomCombo = new()
    {
        Dock = DockStyle.Fill,
        DropDownStyle = ComboBoxStyle.DropDownList,
        Font = new Font("Segoe UI", 9.5F)
    };
    private readonly Button _prevButton = MakeToolButton("◀ Previous");
    private readonly Button _nextButton = MakeToolButton("Next ▶");
    private readonly Button _zoomOutButton = MakeToolButton("−");
    private readonly Button _zoomInButton = MakeToolButton("+");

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
        BackColor = UiTheme.Canvas;
        ForeColor = UiTheme.Text;
        Font = BodyFont;

        BuildUi();

        _renderer.Load(_document);
        _renderer.ZoomMin = 0.2;
        _renderer.ZoomMax = 5;
        _zoomCombo.SelectedIndex = 0; // applies the fit-page mode through the handler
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
                if (password is null) throw;
            }
        }
        MessageBox.Show("The password was entered incorrectly three times.", "Synbai Office", MessageBoxButtons.OK, MessageBoxIcon.Warning);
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
        _renderer.BackColor = Color.FromArgb(232, 235, 240);
        _renderer.DisplayRectangleChanged += (_, _) => UpdateNavigation();
        Controls.Add(_renderer);

        var toolbar = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 48,
            BackColor = UiTheme.Surface,
            Padding = new Padding(8, 7, 8, 7),
            ColumnCount = 6,
            RowCount = 1
        };
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 104)); // previous
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112)); // next
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 158)); // zoom selector
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 34));  // −
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 34));  // +
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));  // current page
        Controls.Add(toolbar);

        toolbar.Controls.Add(_prevButton, 0, 0);
        toolbar.Controls.Add(_nextButton, 1, 0);
        toolbar.Controls.Add(_zoomCombo, 2, 0);
        toolbar.Controls.Add(_zoomOutButton, 3, 0);
        toolbar.Controls.Add(_zoomInButton, 4, 0);
        toolbar.Controls.Add(_pageLabel, 5, 0);

        _prevButton.Click += (_, _) => GoToPage(_renderer.Page - 1);
        _nextButton.Click += (_, _) => GoToPage(_renderer.Page + 1);
        _zoomOutButton.Click += (_, _) => _renderer.ZoomOut();
        _zoomInButton.Click += (_, _) => _renderer.ZoomIn();

        _zoomCombo.Items.AddRange(new object[] { "Fit page", "Fit width", "Fit height" });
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
        _renderer.Zoom = 1;
        UpdateNavigation();
    }

    private void UpdateNavigation()
    {
        if (_document.PageCount == 0) return;
        var page = Math.Clamp(_renderer.Page, 0, _document.PageCount - 1);
        _pageLabel.Text = $"Page {page + 1} of {_document.PageCount}";
        _prevButton.Enabled = page > 0;
        _nextButton.Enabled = page < _document.PageCount - 1;
    }

    private static Button MakeToolButton(string text)
    {
        var button = UiTheme.Button(text);
        button.Dock = DockStyle.Fill;
        button.Font = new Font("Segoe UI", 9.5F);
        button.Margin = new Padding(2);
        return button;
    }

    /// <summary>Friendly English message for a Pdfium error (used by MainForm).</summary>
    public static string FriendlyMessage(PdfException ex) => ex.Error switch
    {
        PdfError.CannotOpenFile => "Could not open the PDF (missing file, access denied or corrupt file).",
        PdfError.InvalidFormat => "The file is not a valid PDF.",
        PdfError.PasswordProtected => "The PDF is password protected.",
        PdfError.UnsupportedSecurityScheme => "The PDF uses an unsupported security scheme.",
        PdfError.PageNotFound => "The requested page does not exist in the PDF.",
        _ => "Could not open the PDF.",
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

    /// <summary>Simple password prompt for protected PDFs.</summary>
    private sealed class PasswordDialog : Form
    {
        private readonly TextBox _box = new()
        {
            Dock = DockStyle.Fill,
            UseSystemPasswordChar = true,
            Font = new Font("Segoe UI", 11F),
            BackColor = UiTheme.Surface,
            ForeColor = UiTheme.Text,
        };

        public string Password => _box.Text;

        public PasswordDialog()
        {
            Text = "PDF password";
            Width = 440;
            Height = 190;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = UiTheme.Canvas;
            ForeColor = UiTheme.Text;
            Font = new Font("Segoe UI", 10F);

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(20), ColumnCount = 1, RowCount = 3 };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Controls.Add(root);

            root.Controls.Add(new Label
            {
                Text = "This PDF is password protected. Enter the password:",
                Dock = DockStyle.Fill,
                ForeColor = UiTheme.Text
            }, 0, 0);
            root.Controls.Add(_box, 0, 1);

            var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
            root.Controls.Add(buttons, 0, 2);
            var ok = MakeDialogButton("Open");
            var cancel = MakeDialogButton("Cancel");
            ok.Click += (_, _) => DialogResult = DialogResult.OK;
            cancel.Click += (_, _) => DialogResult = DialogResult.Cancel;
            buttons.Controls.Add(ok);
            buttons.Controls.Add(cancel);

            AcceptButton = ok;
            CancelButton = cancel;
            Shown += (_, _) => _box.Focus();
        }

        private static Button MakeDialogButton(string text)
        {
            var button = UiTheme.Button(text);
            button.AutoSize = true;
            return button;
        }
    }
}
