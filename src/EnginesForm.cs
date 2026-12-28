using System.Text;

namespace Synbai.Office;

/// <summary>Windows care arată motoarele disponibile și permite suprascrierea manuală.</summary>
public sealed class EnginesForm : Form
{
    private readonly Label _status = new() { AutoSize = true, ForeColor = Color.FromArgb(190, 210, 230) };
    private readonly ComboBox _overrideOffice = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
    private readonly ComboBox _overridePdf = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
    private readonly ComboBox _overrideOcr = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };

    private static readonly Font TitleFont = new("Segoe UI", 22F, FontStyle.Bold);
    private static readonly Font BodyFont = new("Segoe UI", 10F);
    private static readonly Font SmallFont = new("Segoe UI", 9F);
    private static readonly Font StatusFont = new("Segoe UI", 9.5F);

    public EnginesForm()
    {
        Text = "Motoare Synbai";
        Width = 760;
        Height = 620;
        MinimumSize = new Size(700, 520);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Color.FromArgb(12, 22, 38);
        ForeColor = Color.White;
        Font = BodyFont;
        BuildUi();
        RefreshState();
    }

    private void BuildUi()
    {
        var body = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Padding = new Padding(16, 16, 16, 16),
            AutoScroll = true
        };
        Controls.Add(body);

        body.Controls.Add(new Label
        {
            Text = "Motoare",
            Font = TitleFont,
            ForeColor = Color.FromArgb(100, 220, 255),
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 4)
        });

        body.Controls.Add(new Label
        {
            Text = "Synbai Office caută mai întâi motoarele din folderul engines de lângă aplicație,\n" +
                   "apoi pe cele instalate în Windows. Poți suprascrie manual motoarele mai jos.",
            Font = SmallFont,
            ForeColor = Color.FromArgb(150, 180, 210),
            AutoSize = true,
            MaximumSize = new Size(700, 0),
            Margin = new Padding(0, 0, 0, 16)
        });

        body.Controls.Add(MakeSectionLabel("Microsoft Office"));
        body.Controls.Add(MakeRow(EngineRegistry.KindOffice, _overrideOffice));
        body.Controls.Add(MakeSectionLabel("Acrobat / Citibrief (PDF)"));
        body.Controls.Add(MakeRow(EngineRegistry.KindPdf, _overridePdf));
        body.Controls.Add(MakeSectionLabel("Tesseract OCR"));
        body.Controls.Add(MakeRow(EngineRegistry.KindOcr, _overrideOcr));

        body.Controls.Add(new Label
        {
            Text = "• „Folosește cel instalat” = ignoră motorul bundled din engines și folosește instalarea din Windows.\n" +
                   "• „Automat (implicit)” = follow cele 3 niveluri: engines → instalat → default Windows.\n" +
                   "• Suprascrierile se salvează în settings.json de lângă aplicație (sau în %AppData%\\SynbaiOffice).",
            Font = SmallFont,
            ForeColor = Color.FromArgb(120, 150, 175),
            AutoSize = false,
            MaximumSize = new Size(700, 60),
            Margin = new Padding(0, 16, 0, 8)
        });

        _status.Font = StatusFont;
        _status.ForeColor = Color.FromArgb(190, 210, 230);
        _status.AutoEllipsis = true;
        _status.Margin = new Padding(0, 8, 0, 8);
        body.Controls.Add(_status);

        var buttons = new TableLayoutPanel { Dock = DockStyle.Bottom, Height = 52, Padding = new Padding(0, 8, 0, 0), BackColor = Color.FromArgb(12, 22, 38) };
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34F));
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 22F));
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 22F));
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 22F));
        var save = MakeButton("Salvează");
        var resetAll = MakeButton("Resetează tot");
        var close = MakeButton("Închide");
        save.Click += SaveOverrides;
        resetAll.Click += ResetAllOverrides;
        close.Click += (_s, _e) => Close();
        buttons.Controls.Add(save, 0, 0);
        buttons.Controls.Add(resetAll, 1, 0);
        buttons.Controls.Add(close, 2, 0);
        Controls.Add(buttons);
    }

    private static Label MakeSectionLabel(string text)
    {
        return new Label
        {
            Text = text,
            Font = BodyFont,
            ForeColor = Color.White,
            AutoSize = true,
            Margin = new Padding(0, 12, 0, 6)
        };
    }

    private static string KindLabels(string kind)
    {
        return kind switch
        {
            EngineRegistry.KindOffice => "Microsoft Office",
            EngineRegistry.KindPdf => "Acrobat / Citibrief (PDF)",
            EngineRegistry.KindOcr => "Tesseract OCR",
            _ => kind
        };
    }

    private Control MakeRow(string kind, ComboBox combo)
    {
        var row = new TableLayoutPanel { ColumnCount = 3, Height = 42, Dock = DockStyle.Top, BackColor = Color.FromArgb(12, 22, 38) };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 220));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 260));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var bundled = new Label
        {
            Font = SmallFont,
            ForeColor = Color.FromArgb(150, 180, 210),
            AutoSize = true,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 8, 0, 0)
        };
        var installed = new Label
        {
            Font = SmallFont,
            ForeColor = Color.FromArgb(150, 180, 210),
            AutoSize = true,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 8, 0, 0)
        };

        var items = new List<ComboBoxItem> { new("", "Automat (implicit)") };
        if (EngineRegistry.HasBundled(kind))
        {
            items.Add(new("bundled", "Folosește motorul bundled (engines)"));
        }
        if (EngineRegistry.HasInstalled(kind))
        {
            items.Add(new("installed", "Folosește cel instalat în Windows"));
        }
        foreach (var item in items)
        {
            combo.Items.Add(item);
        }
        combo.DisplayMember = nameof(ComboBoxItem.Text);
        combo.SelectedIndex = 0;

        row.Controls.Add(bundled, 0, 0);
        row.Controls.Add(installed, 1, 0);
        row.Controls.Add(combo, 2, 0);
        row.Tag = kind;

        bundled.Text = EngineRegistry.HasBundled(kind)
            ? "✓ Motor bundled: disponibil (folder engines\\" + kind + ")"
            : "✗ Motor bundled: indisponibil";
        installed.Text = EngineRegistry.HasInstalled(kind)
            ? "✓ Instalare Windows: disponibil"
            : "✗ Instalare Windows: indisponibil";

        return row;
    }

    private void RefreshState()
    {
        var currentOffice = EngineRegistry.GetOverride(EngineRegistry.KindOffice);
        var currentPdf = EngineRegistry.GetOverride(EngineRegistry.KindPdf);
        var currentOcr = EngineRegistry.GetOverride(EngineRegistry.KindOcr);

        SetSelection(_overrideOffice, currentOffice);
        SetSelection(_overridePdf, currentPdf);
        SetSelection(_overrideOcr, currentOcr);

        var sb = new StringBuilder();
        sb.AppendLine("Stadiu motoare:");
        foreach (var kind in new[] { EngineRegistry.KindOffice, EngineRegistry.KindPdf, EngineRegistry.KindOcr })
        {
            sb.AppendLine($"  {KindLabels(kind)} — bundled: {(EngineRegistry.HasBundled(kind) ? "da" : "nu")}, instalat: {(EngineRegistry.HasInstalled(kind) ? "da" : "nu")}");
        }
        sb.AppendLine($"Suprascriere Office: {(string.IsNullOrEmpty(currentOffice) ? "automat" : currentOffice)}");
        sb.AppendLine($"Suprascriere PDF: {(string.IsNullOrEmpty(currentPdf) ? "automat" : currentPdf)}");
        sb.AppendLine($"Suprascriere OCR: {(string.IsNullOrEmpty(currentOcr) ? "automat" : currentOcr)}");
        _status.Text = sb.ToString();
    }

    private static void SetSelection(ComboBox combo, string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            combo.SelectedIndex = 0;
            return;
        }
        for (var i = 0; i < combo.Items.Count; i++)
        {
            if (combo.Items[i] is ComboBoxItem { Value: string v } && v == value)
            {
                combo.SelectedIndex = i;
                return;
            }
        }
        combo.SelectedIndex = 0;
    }

    private void SaveOverrides(object? sender, EventArgs e)
    {
        EngineRegistry.SetOverride(EngineRegistry.KindOffice, SelectedValue(_overrideOffice));
        EngineRegistry.SetOverride(EngineRegistry.KindPdf, SelectedValue(_overridePdf));
        EngineRegistry.SetOverride(EngineRegistry.KindOcr, SelectedValue(_overrideOcr));
        _status.Text = "Suprascrierile au fost salvate în settings.json.\n" +
                       EngineRegistry.SettingsPath + Environment.NewLine +
                       "Se vor aplica la următoarea deschidere a documentului.";
    }

    private void ResetAllOverrides(object? sender, EventArgs e)
    {
        EngineRegistry.SetOverride(EngineRegistry.KindOffice, null);
        EngineRegistry.SetOverride(EngineRegistry.KindPdf, null);
        EngineRegistry.SetOverride(EngineRegistry.KindOcr, null);
        _overrideOffice.SelectedIndex = 0;
        _overridePdf.SelectedIndex = 0;
        _overrideOcr.SelectedIndex = 0;
        RefreshState();
        _status.Text = "Toate suprascrierile au fost resetate. Se urmează ordinea automată: engines → instalat → Windows.";
    }

    private static string? SelectedValue(ComboBox combo)
    {
        return combo.SelectedItem is ComboBoxItem { Value: string v } && v.Length > 0 ? v : null;
    }

    private static Button MakeButton(string text)
    {
        return new Button
        {
            Text = text,
            Dock = DockStyle.Fill,
            BackColor = Color.FromArgb(42, 86, 150),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Font = BodyFont,
            Margin = new Padding(4, 0, 4, 0),
            Cursor = Cursors.Hand
        };
    }

    private sealed record ComboBoxItem(string Value, string Text)
    {
        public override string ToString() => Text;
    }
}