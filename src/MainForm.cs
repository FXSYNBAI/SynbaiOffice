using System.Diagnostics;
using System.Security.Cryptography.X509Certificates;
using PdfiumViewer;

namespace Synbai.Office;

/// <summary>Lightweight, English-language start center for Synbai Office.</summary>
public sealed class MainForm : Form
{
    private readonly TextBox _fileBox = new() { Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = UiTheme.Surface, ForeColor = UiTheme.Text };
    private readonly ComboBox _certificateBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, BackColor = UiTheme.Surface, ForeColor = UiTheme.Text, FlatStyle = FlatStyle.Flat };
    private readonly NumericUpDown _donation = new() { Minimum = 5, Maximum = 10000, Value = 5, DecimalPlaces = 2, Width = 96, BackColor = UiTheme.Surface, ForeColor = UiTheme.Text };
    private readonly Label _status = new() { AutoSize = true, ForeColor = UiTheme.Muted };
    private readonly Label _selectedFileLabel = new() { AutoSize = true, ForeColor = UiTheme.Muted, Text = "No document selected" };
    private readonly List<X509Certificate2> _certificates = [];

    public MainForm()
    {
        Text = "Synbai Office";
        StartPosition = FormStartPosition.CenterScreen;
        Width = 1320;
        Height = 860;
        MinimumSize = new Size(1020, 700);
        BackColor = UiTheme.Canvas;
        ForeColor = UiTheme.Text;
        Font = new Font("Segoe UI", 9.5F);
        BuildUi();
        LoadCertificates();
    }

    private void BuildUi()
    {
        var shell = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = UiTheme.Canvas, Margin = Padding.Empty };
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
        shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 142));
        Controls.Add(shell);

        shell.Controls.Add(BuildHeader(), 0, 0);

        var workspace = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Canvas, Margin = Padding.Empty };
        shell.Controls.Add(workspace, 0, 1);
        workspace.Controls.Add(BuildMainContent());
        workspace.Controls.Add(BuildSidebar());

        shell.Controls.Add(BuildSigningBar(), 0, 2);
    }

    private Control BuildHeader()
    {
        var header = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Surface, Padding = new Padding(26, 0, 28, 0) };
        header.Paint += (_, e) =>
        {
            using var pen = new Pen(UiTheme.Border);
            e.Graphics.DrawLine(pen, 0, header.Height - 1, header.Width, header.Height - 1);
        };

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Color.Transparent };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.Controls.Add(layout);

        var identity = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = Color.Transparent, Padding = new Padding(0, 11, 0, 0) };
        var mark = CreateBrandMark();
        mark.Margin = new Padding(0, 0, 12, 0);
        var titleStack = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, RowCount = 2, BackColor = Color.Transparent, Margin = Padding.Empty };
        titleStack.RowStyles.Add(new RowStyle(SizeType.Absolute, 29));
        titleStack.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));
        titleStack.Controls.Add(new Label { Text = "Synbai Office", AutoSize = true, Font = new Font("Segoe UI", 16F, FontStyle.Bold), ForeColor = UiTheme.Text, Margin = Padding.Empty }, 0, 0);
        titleStack.Controls.Add(new Label { Text = "A clear workspace for your documents", AutoSize = true, Font = new Font("Segoe UI", 9F), ForeColor = UiTheme.Muted, Margin = Padding.Empty }, 0, 1);
        identity.Controls.Add(mark);
        identity.Controls.Add(titleStack);
        layout.Controls.Add(identity, 0, 0);

        var free = new Label { Text = "FREE OFFICE WORKSPACE", AutoSize = true, ForeColor = UiTheme.Accent, Font = new Font("Segoe UI", 8.5F, FontStyle.Bold), TextAlign = ContentAlignment.MiddleRight, Anchor = AnchorStyles.Right, Margin = new Padding(0, 0, 0, 0) };
        layout.Controls.Add(free, 1, 0);
        return header;
    }

    private static Control CreateBrandMark()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "assets", "logo", "synbai-office-mark.png");
        if (File.Exists(path))
        {
            using var source = Image.FromFile(path);
            return new PictureBox { Image = new Bitmap(source), SizeMode = PictureBoxSizeMode.Zoom, Size = new Size(42, 42), BackColor = Color.Transparent };
        }
        return new Label { Text = "S", AutoSize = false, Size = new Size(42, 42), TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI", 20F, FontStyle.Bold), ForeColor = Color.White, BackColor = UiTheme.Accent };
    }

    private Control BuildSidebar()
    {
        var sidebar = new Panel { Dock = DockStyle.Left, Width = 268, BackColor = UiTheme.Sidebar, Padding = new Padding(16, 20, 14, 14) };
        sidebar.Paint += (_, e) =>
        {
            using var pen = new Pen(UiTheme.Border);
            e.Graphics.DrawLine(pen, sidebar.Width - 1, 0, sidebar.Width - 1, sidebar.Height);
        };

        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = UiTheme.Sidebar };
        sidebar.Controls.Add(scroll);
        var stack = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = UiTheme.Sidebar, Margin = Padding.Empty, Padding = Padding.Empty };
        scroll.Controls.Add(stack);

        var openFile = UiTheme.Button("＋   Open a document", ButtonKind.Primary);
        openFile.Width = 224; openFile.Height = 44; openFile.Margin = new Padding(0, 0, 0, 22);
        openFile.Click += (_, _) => BrowseFile();
        stack.Controls.Add(openFile);

        AddSectionLabel(stack, "DOCUMENTS");
        AddNavGroup(stack, "Office documents", true,
            ("New Word document", NewWordDocument),
            ("New Excel spreadsheet", NewExcelSpreadsheet),
            ("Open in Synbai Office", OpenOffice),
            ("Convert…", ConvertSelected));
        AddNavGroup(stack, "PDF", false,
            ("Open PDF workspace", OpenPdf));
        AddNavGroup(stack, "Text and tables", false,
            ("Open text editor", OpenTextEditor));

        AddSectionLabel(stack, "TOOLS");
        AddNavGroup(stack, "Writing and language", false,
            ("Synbai Office AI", () => new OfficeAiForm().Show(this)),
            ("Language Studio", () => new LanguageStudioForm().Show(this)));
        AddNavGroup(stack, "Setup", false,
            ("Office engines", () => new EnginesForm().ShowDialog(this)));

        AddSectionLabel(stack, "SUPPORT");
        var donateRow = new FlowLayoutPanel { AutoSize = true, Width = 224, WrapContents = false, FlowDirection = FlowDirection.LeftToRight, BackColor = UiTheme.Sidebar, Margin = new Padding(0, 0, 0, 6) };
        donateRow.Controls.Add(_donation);
        var donate = UiTheme.Button("Donate", ButtonKind.Link); donate.Width = 108; donate.Height = 36; donate.Click += (_, _) => Donate();
        donateRow.Controls.Add(donate);
        stack.Controls.Add(donateRow);
        return sidebar;
    }

    private static void AddSectionLabel(FlowLayoutPanel parent, string text)
    {
        parent.Controls.Add(new Label { Text = text, AutoSize = false, Width = 224, Height = 25, Font = new Font("Segoe UI", 8F, FontStyle.Bold), ForeColor = UiTheme.Muted, TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(4, 8, 0, 2) });
    }

    private static void AddNavGroup(FlowLayoutPanel parent, string title, bool expanded, params (string Text, Action Run)[] items)
    {
        var group = new FlowLayoutPanel { AutoSize = true, Width = 224, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = UiTheme.Sidebar, Margin = new Padding(0, 0, 0, 5), Padding = Padding.Empty };
        var toggle = UiTheme.Button((expanded ? "⌄   " : "›   ") + title, ButtonKind.Sidebar);
        toggle.Width = 224; toggle.Height = 38; toggle.Margin = new Padding(0, 1, 0, 1);
        group.Controls.Add(toggle);
        var submenu = new FlowLayoutPanel { AutoSize = true, Width = 224, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = UiTheme.Sidebar, Margin = Padding.Empty, Padding = new Padding(15, 2, 0, 4), Visible = expanded };
        foreach (var item in items)
        {
            var button = UiTheme.Button(item.Text, ButtonKind.Sidebar);
            button.Width = 204; button.Height = 36; button.Margin = new Padding(0, 1, 0, 1);
            button.Click += (_, _) => item.Run();
            submenu.Controls.Add(button);
        }
        group.Controls.Add(submenu);
        toggle.Click += (_, _) =>
        {
            submenu.Visible = !submenu.Visible;
            toggle.Text = (submenu.Visible ? "⌄   " : "›   ") + title;
            group.PerformLayout();
            parent.PerformLayout();
        };
        parent.Controls.Add(group);
    }

    private Control BuildMainContent()
    {
        var content = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Canvas, Padding = new Padding(36, 30, 36, 24) };
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = UiTheme.Canvas };
        content.Controls.Add(scroll);

        var stack = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, RowCount = 4, BackColor = UiTheme.Canvas, Margin = Padding.Empty };
        stack.RowStyles.Add(new RowStyle(SizeType.Absolute, 78));
        stack.RowStyles.Add(new RowStyle(SizeType.Absolute, 188));
        stack.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        stack.RowStyles.Add(new RowStyle(SizeType.Absolute, 176));
        scroll.Controls.Add(stack);

        var welcome = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Color.Transparent, Margin = new Padding(0, 0, 0, 14) };
        welcome.RowStyles.Add(new RowStyle(SizeType.Absolute, 43));
        welcome.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        welcome.Controls.Add(new Label { Text = "Welcome to Synbai Office", AutoSize = true, Font = new Font("Segoe UI", 23F, FontStyle.Bold), ForeColor = UiTheme.Text, Margin = Padding.Empty }, 0, 0);
        welcome.Controls.Add(new Label { Text = "Open a file, then choose a tool from the left panel.", AutoSize = true, Font = new Font("Segoe UI", 10.5F), ForeColor = UiTheme.Muted, Margin = Padding.Empty }, 0, 1);
        stack.Controls.Add(welcome, 0, 0);

        var fileCard = new CardPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 16) };
        var fileLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Color.Transparent };
        fileLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 31));
        fileLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 27));
        fileLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        fileLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
        fileLayout.Controls.Add(new Label { Text = "Your document", AutoSize = true, Font = new Font("Segoe UI", 12F, FontStyle.Bold), ForeColor = UiTheme.Text, Margin = Padding.Empty }, 0, 0);
        fileLayout.Controls.Add(_selectedFileLabel, 0, 1);
        var pathShell = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Surface, Padding = new Padding(12, 8, 12, 4), Margin = new Padding(0, 3, 0, 0) };
        pathShell.Paint += (_, e) => { using var pen = new Pen(UiTheme.Border); e.Graphics.DrawRectangle(pen, 0, 0, pathShell.Width - 1, pathShell.Height - 1); };
        pathShell.Controls.Add(_fileBox);
        fileLayout.Controls.Add(pathShell, 0, 2);
        _status.Dock = DockStyle.Fill;
        _status.Margin = new Padding(0, 4, 0, 0);
        fileLayout.Controls.Add(_status, 0, 3);
        fileCard.Controls.Add(fileLayout);
        stack.Controls.Add(fileCard, 0, 1);

        stack.Controls.Add(new Label { Text = "A FEW THINGS YOU CAN DO", AutoSize = false, Dock = DockStyle.Fill, Font = new Font("Segoe UI", 8F, FontStyle.Bold), ForeColor = UiTheme.Muted, TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty }, 0, 2);
        var features = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, BackColor = UiTheme.Canvas, Margin = new Padding(0) };
        features.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.333F));
        features.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.333F));
        features.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.333F));
        features.Controls.Add(FeatureCard("PDF workspace", "View PDFs, select a Windows certificate and sign digitally."), 0, 0);
        features.Controls.Add(FeatureCard("Office files", "Create Word and Excel files, edit basic DOCX and XLSX, and convert supported formats."), 1, 0);
        features.Controls.Add(FeatureCard("Local tools", "Edit text and CSV files, or use the local AI assistant."), 2, 0);
        stack.Controls.Add(features, 0, 3);

        return content;
    }

    private static Control FeatureCard(string title, string body)
    {
        var card = new CardPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 12, 0), Padding = new Padding(16) };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Color.Transparent };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(new Label { Text = title, AutoSize = true, Font = new Font("Segoe UI", 10F, FontStyle.Bold), ForeColor = UiTheme.Text, Margin = Padding.Empty }, 0, 0);
        layout.Controls.Add(new Label { Text = body, Dock = DockStyle.Fill, Font = new Font("Segoe UI", 9F), ForeColor = UiTheme.Muted, Margin = Padding.Empty }, 0, 1);
        card.Controls.Add(layout);
        return card;
    }

    private Control BuildSigningBar()
    {
        var outer = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Surface, Padding = new Padding(26, 14, 26, 12) };
        outer.Paint += (_, e) => { using var pen = new Pen(UiTheme.Border); e.Graphics.DrawLine(pen, 0, 0, outer.Width, 0); };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 2, BackColor = Color.Transparent };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 210));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 29));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        outer.Controls.Add(layout);

        var heading = new Label { Text = "DIGITAL PDF SIGNING", AutoSize = true, Font = new Font("Segoe UI", 8F, FontStyle.Bold), ForeColor = UiTheme.Muted, TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty };
        layout.Controls.Add(heading, 0, 0);
        layout.SetColumnSpan(heading, 3);

        var certificatePanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Color.Transparent };
        certificatePanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));
        certificatePanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        certificatePanel.Controls.Add(new Label { Text = "Certificate", AutoSize = true, ForeColor = UiTheme.Text, Font = new Font("Segoe UI", 9F, FontStyle.Bold), Margin = Padding.Empty }, 0, 0);
        _certificateBox.Dock = DockStyle.Fill;
        certificatePanel.Controls.Add(_certificateBox, 0, 1);
        layout.Controls.Add(certificatePanel, 0, 1);

        var sign = UiTheme.Button("Sign PDF", ButtonKind.Primary);
        sign.Dock = DockStyle.Fill; sign.Margin = new Padding(10, 4, 6, 4);
        sign.Click += (_, _) => SignInApp();
        layout.Controls.Add(sign, 1, 1);

        var certmgr = UiTheme.Button("Manage certificates", ButtonKind.Link);
        certmgr.Dock = DockStyle.Fill;
        certmgr.Margin = new Padding(6, 4, 0, 4);
        certmgr.Click += (_, _) => Process.Start(new ProcessStartInfo("certmgr.msc") { UseShellExecute = true });
        layout.Controls.Add(certmgr, 2, 1);

        _certificateBox.MouseDoubleClick += (_, _) => SignInApp();
        return outer;
    }

    private void BrowseFile()
    {
        using var dialog = new OpenFileDialog { Title = "Open a document", Filter = "Office and PDF documents|*.pdf;*.doc;*.docx;*.odt;*.xls;*.xlsx;*.ods;*.ppt;*.pptx;*.odp;*.rtf;*.txt;*.csv|All files|*.*" };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _fileBox.Text = dialog.FileName;
            _selectedFileLabel.Text = Path.GetFileName(dialog.FileName);
            _status.Text = "Document selected. Choose an action from the left panel.";
        }
    }

    private string? SelectedFile() => File.Exists(_fileBox.Text) ? _fileBox.Text : null;

    private void NewWordDocument() => OfficeDocumentForm.NewWord(this);

    private void NewExcelSpreadsheet() => OfficeDocumentForm.NewSpreadsheet(this);

    private void ConvertSelected()
    {
        var file = SelectedFile();
        if (file is null) { _status.Text = "Choose a document first."; return; }
        if (Path.GetExtension(file).ToLowerInvariant() is not (".docx" or ".pdf" or ".xlsx" or ".csv" or ".rtf" or ".txt"))
        { _status.Text = "Convert supports DOCX, PDF, XLSX, CSV, RTF and TXT files."; return; }
        ConvertForm.ShowForFile(this, file);
    }

    private void OpenOffice()
    {
        var file = SelectedFile();
        if (file is null) { _status.Text = "Choose a document first."; return; }
        var ext = Path.GetExtension(file);
        try
        {
            if (ext.Equals(".docx", StringComparison.OrdinalIgnoreCase) || ext.Equals(".xlsx", StringComparison.OrdinalIgnoreCase))
                OfficeDocumentForm.Open(this, file);
            else if (ext.Equals(".txt", StringComparison.OrdinalIgnoreCase) || ext.Equals(".csv", StringComparison.OrdinalIgnoreCase) || ext.Equals(".rtf", StringComparison.OrdinalIgnoreCase))
                OpenTextEditor();
            else
                _status.Text = "Synbai Office currently edits DOCX, XLSX, TXT, CSV and RTF files. Legacy DOC/XLS/PPT and ODF editing are not available yet.";
        }
        catch (Exception ex) { _status.Text = $"Could not open the document: {ex.Message}"; }
    }

    private void OpenTextEditor()
    {
        var file = SelectedFile();
        if (file is null) { _status.Text = "Choose a TXT, CSV or RTF file first."; return; }
        var ext = Path.GetExtension(file);
        if (!ext.Equals(".txt", StringComparison.OrdinalIgnoreCase) && !ext.Equals(".csv", StringComparison.OrdinalIgnoreCase) && !ext.Equals(".rtf", StringComparison.OrdinalIgnoreCase))
        { _status.Text = "The Synbai text editor supports TXT, CSV and RTF files."; return; }
        try
        {
            using var editor = new TextEditorForm(file);
            editor.ShowDialog(this);
            _status.Text = editor.WasSaved ? $"{Path.GetFileName(file)} was saved from the editor." : $"{Path.GetFileName(file)} was opened in the built-in editor.";
        }
        catch (Exception ex) { _status.Text = $"Could not open the file in the editor: {ex.Message}"; }
    }

    private void OpenPdf()
    {
        var file = SelectedFile();
        if (file is null)
        {
            _status.Text = "Choose a PDF file first.";
            return;
        }
        if (file.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                using var viewer = new PdfViewerForm(file);
                viewer.ShowDialog(this);
                _status.Text = $"{Path.GetFileName(file)} was opened in the built-in PDF viewer.";
            }
            catch (PdfException ex) { _status.Text = PdfViewerForm.FriendlyMessage(ex); }
            catch (Exception ex) { _status.Text = $"Could not open the PDF: {ex.Message}"; }
            return;
        }
        _status.Text = "The selected file is not a PDF.";
    }

    private void SignInApp()
    {
        var file = SelectedFile();
        if (file is null) { _status.Text = "Choose the PDF you want to sign."; return; }
        if (!file.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) { _status.Text = "Digital signing is available for PDF files."; return; }
        int idx = _certificateBox.SelectedIndex;
        if (idx < 0 || idx >= _certificates.Count) { _status.Text = "Select a valid certificate with a private key."; return; }

        var cert = _certificates[idx];
        string signerName = cert.GetNameInfo(X509NameType.SimpleName, false);
        if (string.IsNullOrWhiteSpace(signerName)) signerName = cert.Thumbprint;
        try
        {
            byte[] data = File.ReadAllBytes(file);
            byte[] signed = new PdfSigner(data, cert).Sign(signerName, "Digitally signed with Synbai Office");
            var answer = MessageBox.Show(this,
                $"The signature was created successfully.\n\nOverwrite the original file '{Path.GetFileName(file)}'?\n\nYes — overwrite original\nNo — save a new copy '{Path.GetFileNameWithoutExtension(file)}_signed.pdf'\nCancel — stop",
                "Synbai Office", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (answer == DialogResult.Cancel) { _status.Text = "Signing was cancelled."; return; }

            string target = answer == DialogResult.Yes ? file : Path.Combine(Path.GetDirectoryName(file) ?? ".", Path.GetFileNameWithoutExtension(file) + "_signed.pdf");
            File.WriteAllBytes(target, signed);
            _status.Text = answer == DialogResult.Yes
                ? $"{Path.GetFileName(file)} was signed in the app (PAdES, certificate: {signerName})."
                : $"Signed copy saved: {Path.GetFileName(target)} (PAdES, certificate: {signerName}).";
        }
        catch (PdfParseException ex) { _status.Text = ex.Message; }
        catch (Exception ex) { _status.Text = $"Could not sign the PDF: {ex.Message}"; }
    }

    private void LoadCertificates()
    {
        using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
        store.Open(OpenFlags.ReadOnly);
        foreach (var cert in store.Certificates.Cast<X509Certificate2>().Where(c => c.HasPrivateKey && DateTime.Now >= c.NotBefore && DateTime.Now <= c.NotAfter).OrderBy(c => c.Subject))
        {
            _certificates.Add(cert);
            _certificateBox.Items.Add($"{cert.GetNameInfo(X509NameType.SimpleName, false)} · expires {cert.NotAfter:yyyy-MM-dd}");
        }
        if (_certificateBox.Items.Count > 0) _certificateBox.SelectedIndex = 0;
        else _certificateBox.Items.Add("No valid certificate with a private key");
    }

    private const string DefaultDonationAccount = "lupoaicadacica%40gmail.com";

    private void Donate()
    {
        var account = DefaultDonationAccount;
        try
        {
            var overrideFile = Path.Combine(AppContext.BaseDirectory, "donation.txt");
            if (File.Exists(overrideFile))
            {
                var custom = File.ReadAllText(overrideFile).Trim();
                if (!string.IsNullOrWhiteSpace(custom)) account = custom;
            }
        }
        catch (Exception ex) { _status.Text = "Could not read donation.txt; using the default account. " + ex.Message; }
        var amount = _donation.Value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        Process.Start(new ProcessStartInfo($"https://www.paypal.com/donate/?business={account}&currency_code=EUR&amount={amount}") { UseShellExecute = true });
    }
}
