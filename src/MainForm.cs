using System.Diagnostics;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using PdfiumViewer;

namespace Synbai.Office;

/// <summary>Unified launcher for the installed office and PDF tools.</summary>
public sealed class MainForm : Form
{
    private readonly TextBox _fileBox = new() { Dock = DockStyle.Fill };
    private readonly ComboBox _certificateBox = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly NumericUpDown _donation = new() { Minimum = 5, Maximum = 10000, Value = 5, DecimalPlaces = 2, Dock = DockStyle.Fill };
    private readonly Label _status = new() { AutoSize = true, ForeColor = Color.FromArgb(190, 210, 230) };
    private readonly List<X509Certificate2> _certificates = [];

    public MainForm()
    {
        Text = "Synbai Office";
        Width = 980;
        Height = 680;
        MinimumSize = new Size(820, 560);
        BackColor = Color.FromArgb(12, 22, 38);
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 10F);
        BuildUi();
        LoadCertificates();
    }

    private void BuildUi()
    {
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(28), ColumnCount = 1, RowCount = 7 };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 92));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 92));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 116));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        Controls.Add(root);

        var title = new Label { Text = "Synbai Office", Font = new Font("Segoe UI", 28F, FontStyle.Bold), Dock = DockStyle.Fill, ForeColor = Color.FromArgb(100, 220, 255) };
        root.Controls.Add(title, 0, 0);
        root.Controls.Add(new Label { Text = "Office hub pentru documente, PDF și semnare digitală", Dock = DockStyle.Fill, ForeColor = Color.FromArgb(205, 220, 235) }, 0, 1);

        var filePanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3 };
        filePanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 140)); filePanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); filePanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
        filePanel.Controls.Add(new Label { Text = "Document", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, 0);
        filePanel.Controls.Add(_fileBox, 1, 0);
        var browse = MakeButton("Browse…"); browse.Click += (_, _) => BrowseFile(); filePanel.Controls.Add(browse, 2, 0);
        root.Controls.Add(filePanel, 0, 2);

        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        var office = MakeButton("Open in ONLYOFFICE"); office.Click += (_, _) => OpenOffice(); actions.Controls.Add(office);
        var editor = MakeButton("Deschide în editor"); editor.Click += (_, _) => OpenTextEditor(); actions.Controls.Add(editor);
        var pdf = MakeButton("Deschide PDF"); pdf.Click += (_, _) => OpenPdf(); actions.Controls.Add(pdf);
        var convert = MakeButton("Export / Convert"); convert.Click += (_, _) => ExportWithOffice(); actions.Controls.Add(convert);
        var language = MakeButton("Language Studio"); language.Click += (_, _) => new LanguageStudioForm().Show(this); actions.Controls.Add(language);
        var ai = MakeButton("Synbai Office AI"); ai.Click += (_, _) => new OfficeAiForm().Show(this); actions.Controls.Add(ai);
        var engines = MakeButton("Motoare"); engines.Click += (_, _) => new EnginesForm().ShowDialog(this); actions.Controls.Add(engines);
        root.Controls.Add(actions, 0, 3);

        var signing = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 2 };
        signing.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 140)); signing.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); signing.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 195)); signing.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 195));
        signing.Controls.Add(new Label { Text = "Certificat", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, 0);
        signing.Controls.Add(_certificateBox, 1, 0);
        // Dublu-clic pe un certificat din listă pornește direct semnarea (fără să apesi butonul).
        _certificateBox.MouseDoubleClick += (_, _) => SignInApp();
        var signInApp = MakeButton("Semnează în aplicație"); signInApp.Click += (_, _) => SignInApp(); signing.Controls.Add(signInApp, 2, 0);
        var sign = MakeButton("Semnează cu Acrobat"); sign.Click += (_, _) => SignWithAcrobat(); signing.Controls.Add(sign, 3, 0);
        var certmgr = MakeButton("Certificate Windows"); certmgr.Click += (_, _) => Process.Start(new ProcessStartInfo("certmgr.msc") { UseShellExecute = true }); signing.Controls.Add(certmgr, 3, 1);
        signing.Controls.Add(new Label { Text = "Dublu-clic pe un certificat din listă semnează direct (PAdES, fără Acrobat); „Semnează cu Acrobat” rămâne fallback.", Dock = DockStyle.Fill, ForeColor = Color.FromArgb(190, 210, 230) }, 0, 1); signing.SetColumnSpan(signing.GetControlFromPosition(0, 1)!, 3);
        root.Controls.Add(signing, 0, 4);

        var donate = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
        donate.Controls.Add(new Label { Text = "Freeware • suport opțional", AutoSize = true, Padding = new Padding(0, 8, 12, 0) });
        donate.Controls.Add(new Label { Text = "EUR", AutoSize = true, Padding = new Padding(0, 8, 4, 0) });
        _donation.Width = 100; donate.Controls.Add(_donation);
        var donateBtn = MakeButton("Donate"); donateBtn.Click += (_, _) => Donate(); donate.Controls.Add(donateBtn);
        root.Controls.Add(donate, 0, 5);
        root.Controls.Add(_status, 0, 6);
    }

    private static Button MakeButton(string text) => new() { Text = text, AutoSize = true, BackColor = Color.FromArgb(42, 86, 150), ForeColor = Color.White, FlatStyle = FlatStyle.Flat, Padding = new Padding(12, 7, 12, 7), Margin = new Padding(4) };

    private void BrowseFile()
    {
        using var dialog = new OpenFileDialog { Filter = "Office/PDF|*.pdf;*.doc;*.docx;*.odt;*.xls;*.xlsx;*.ods;*.ppt;*.pptx;*.odp;*.rtf;*.txt;*.csv|All files|*.*" };
        if (dialog.ShowDialog(this) == DialogResult.OK) _fileBox.Text = dialog.FileName;
    }

    private string? SelectedFile() => File.Exists(_fileBox.Text) ? _fileBox.Text : null;

    private void OpenOffice() => OpenEngine(EngineRegistry.KindOffice);

    /// <summary>Deschide TXT/CSV/RTF în editorul integrat (fără motor extern).</summary>
    private void OpenTextEditor()
    {
        var file = SelectedFile();
        if (file is null) { _status.Text = "Selectează mai întâi un fișier text, CSV sau RTF."; return; }
        var ext = Path.GetExtension(file);
        if (!ext.Equals(".txt", StringComparison.OrdinalIgnoreCase) &&
            !ext.Equals(".csv", StringComparison.OrdinalIgnoreCase) &&
            !ext.Equals(".rtf", StringComparison.OrdinalIgnoreCase))
        {
            _status.Text = "Editorul integrat suportă doar fișiere .txt, .csv și .rtf.";
            return;
        }
        try
        {
            using var editor = new TextEditorForm(file);
            editor.ShowDialog(this);
            _status.Text = editor.WasSaved
                ? $"„{Path.GetFileName(file)}” a fost salvat din editor."
                : $"„{Path.GetFileName(file)}” a fost deschis în editorul integrat.";
        }
        catch (Exception ex)
        {
            _status.Text = $"Fișierul nu a putut fi deschis în editor: {ex.Message}";
        }
    }

    private void OpenPdf()
    {
        var file = SelectedFile();
        if (file is not null && file.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                using var viewer = new PdfViewerForm(file);
                viewer.ShowDialog(this);
                _status.Text = $"PDF „{Path.GetFileName(file)}” a fost deschis în vizualizatorul integrat.";
            }
            catch (PdfException ex)
            {
                _status.Text = PdfViewerForm.FriendlyMessage(ex);
            }
            catch (Exception ex)
            {
                _status.Text = $"PDF-ul nu a putut fi deschis: {ex.Message}";
            }
            return;
        }

        // Fără PDF selectat (sau fișier de alt tip): motor extern ca fallback.
        OpenEngine(EngineRegistry.KindPdf);
    }

    private void OpenEngine(string kind)
    {
        if (EngineRegistry.Open(SelectedFile(), kind)) _status.Text = $"„{KindLabel(kind)}” a pornit. Exportul se face din meniul motorului.";
        else ShowEngineError();
    }

    private static string KindLabel(string kind) => kind switch
    {
        EngineRegistry.KindOffice => "Motorul de birou",
        EngineRegistry.KindPdf => "Motorul PDF",
        _ => kind,
    };

    private void ExportWithOffice()
    {
        var file = SelectedFile(); if (file is null) { _status.Text = "Selectează mai întâi un document."; return; }
        if (EngineRegistry.Open(file, EngineRegistry.KindOffice)) _status.Text = "Documentul a fost deschis în editorul de birou; exportul se face din meniul Export.";
        else ShowEngineError();
    }

    /// <summary>Semnează PDF-ul în aplicație: semnătură PAdES cu certificatul selectat,
    /// fără Acrobat. Rezultatul poate suprascrie originalul sau să fie o copie nouă.</summary>
    private void SignInApp()
    {
        var file = SelectedFile(); if (file is null) { _status.Text = "Selectează PDF-ul pe care vrei să-l semnezi."; return; }
        if (!file.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) { _status.Text = "Semnarea digitală este disponibilă pentru PDF."; return; }
        int idx = _certificateBox.SelectedIndex;
        if (idx < 0 || idx >= _certificates.Count) { _status.Text = "Selectează un certificat cu cheie privată validă."; return; }

        var cert = _certificates[idx];
        string signerName = cert.GetNameInfo(X509NameType.SimpleName, false);
        if (string.IsNullOrWhiteSpace(signerName)) signerName = cert.Thumbprint;

        try
        {
            byte[] data = File.ReadAllBytes(file);
            byte[] signed = new PdfSigner(data, cert).Sign(signerName, "Semnat digital cu Synbai Office");

            var answer = MessageBox.Show(this,
                $"Semnătura a fost construită cu succes.\n\nVrei să scrii peste fișierul original „{Path.GetFileName(file)}”?\n\n„Da” – peste original\n„Nu” – copie nouă „{Path.GetFileNameWithoutExtension(file)}_semnat.pdf”\n„Anulează” – renunță",
                "Synbai Office", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (answer == DialogResult.Cancel) { _status.Text = "Semnarea a fost anulată."; return; }

            string target = answer == DialogResult.Yes
                ? file
                : Path.Combine(Path.GetDirectoryName(file) ?? ".", Path.GetFileNameWithoutExtension(file) + "_semnat.pdf");
            File.WriteAllBytes(target, signed);
            _status.Text = answer == DialogResult.Yes
                ? $"„{Path.GetFileName(file)}” a fost semnat în aplicație (PAdES, certificat: {signerName})."
                : $"Copie semnată salvată: „{Path.GetFileName(target)}” (PAdES, certificat: {signerName}).";
        }
        catch (PdfParseException ex) { _status.Text = ex.Message; }
        catch (Exception ex) { _status.Text = $"PDF-ul nu a putut fi semnat: {ex.Message}"; }
    }

    private void SignWithAcrobat()
    {
        var file = SelectedFile(); if (file is null) { _status.Text = "Selectează PDF-ul pe care vrei să-l semnezi."; return; }
        if (!file.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) { _status.Text = "Semnarea digitală este disponibilă pentru PDF."; return; }
        var cert = _certificateBox.SelectedItem?.ToString() ?? "niciun certificat selectat";
        if (EngineRegistry.Open(file, EngineRegistry.KindPdf)) _status.Text = $"PDF deschis în motorul PDF pentru semnare. Certificat ales: {cert}";
        else ShowEngineError();
    }

    private void ShowEngineError()
    {
        var detail = string.IsNullOrWhiteSpace(EngineRegistry.LastError)
            ? "Nu s-a găsit niciun motor disponibil."
            : EngineRegistry.LastError;
        MessageBox.Show(detail + "\n\nPoți configura motoarele în fereastra „Motoare”.", "Synbai Office", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    private void LoadCertificates()
    {
        using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser); store.Open(OpenFlags.ReadOnly);
        foreach (var cert in store.Certificates.Cast<X509Certificate2>().Where(c => c.HasPrivateKey && DateTime.Now >= c.NotBefore && DateTime.Now <= c.NotAfter).OrderBy(c => c.Subject)) { _certificates.Add(cert); _certificateBox.Items.Add($"{cert.GetNameInfo(X509NameType.SimpleName, false)} · {cert.NotAfter:yyyy-MM-dd}"); }
        if (_certificateBox.Items.Count > 0) _certificateBox.SelectedIndex = 0; else _certificateBox.Items.Add("Nu există certificat cu cheie privată validă");
    }

    /// <summary>Emailul PayPal implicit pentru donații; poate fi suprascris prin donation.txt de lângă exe.</summary>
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
        catch (Exception ex) { _status.Text = "Nu am putut citi donation.txt; folosesc contul implicit. " + ex.Message; }
        var amount = _donation.Value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        Process.Start(new ProcessStartInfo($"https://www.paypal.com/donate/?business={account}&currency_code=EUR&amount={amount}") { UseShellExecute = true });
    }
}
