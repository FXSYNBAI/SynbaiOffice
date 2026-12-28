using System.Net.Http.Json;
using System.Text.RegularExpressions;

namespace Synbai.Office;

/// <summary>Offline-first spelling/style helper and opt-in online translator.</summary>
public sealed class LanguageStudioForm : Form
{
    private readonly TextBox _input = new() { Multiline = true, ScrollBars = ScrollBars.Both, Dock = DockStyle.Fill };
    private readonly TextBox _output = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, Dock = DockStyle.Fill };
    private readonly ComboBox _source = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
    private readonly ComboBox _target = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
    private readonly Label _status = new() { AutoSize = true, ForeColor = Color.FromArgb(190, 210, 230) };

    public LanguageStudioForm()
    {
        Text = "Synbai Language Studio";
        Width = 1050; Height = 680; MinimumSize = new Size(800, 520);
        BackColor = Color.FromArgb(12, 22, 38); ForeColor = Color.White; Font = new Font("Segoe UI", 10F);
        BuildUi();
    }

    private void BuildUi()
    {
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(22), ColumnCount = 1, RowCount = 5 };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 55)); root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); root.RowStyles.Add(new RowStyle(SizeType.Absolute, 50)); root.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        Controls.Add(root);
        root.Controls.Add(new Label { Text = "Synbai Language Studio", Font = new Font("Segoe UI", 22F, FontStyle.Bold), ForeColor = Color.FromArgb(100, 220, 255), Dock = DockStyle.Fill }, 0, 0);

        var options = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        options.Controls.Add(new Label { Text = "From", AutoSize = true, Padding = new Padding(0, 8, 4, 0) });
        FillLanguages(_source); options.Controls.Add(_source);
        options.Controls.Add(new Label { Text = "To", AutoSize = true, Padding = new Padding(14, 8, 4, 0) });
        FillLanguages(_target); options.Controls.Add(_target);
        _source.SelectedItem = "Romanian (ro)"; _target.SelectedItem = "English (en)";
        root.Controls.Add(options, 0, 1);

        var editors = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2 };
        editors.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50)); editors.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        editors.Controls.Add(_input, 0, 0); editors.Controls.Add(_output, 1, 0); root.Controls.Add(editors, 0, 2);

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        var check = MakeButton("Check spelling & style"); check.Click += (_, _) => CheckText(); buttons.Controls.Add(check);
        var translate = MakeButton("Translate selected text"); translate.Click += async (_, _) => await TranslateAsync(); buttons.Controls.Add(translate);
        var paste = MakeButton("Paste clipboard"); paste.Click += (_, _) => _input.Text = Clipboard.ContainsText() ? Clipboard.GetText() : ""; buttons.Controls.Add(paste);
        root.Controls.Add(buttons, 0, 3);
        root.Controls.Add(_status, 0, 4);
        _status.Text = "Spellcheck local; traducerea online trimite textul către MyMemory API doar când apeși Translate.";
    }

    private static Button MakeButton(string text) => new() { Text = text, AutoSize = true, BackColor = Color.FromArgb(42, 86, 150), ForeColor = Color.White, FlatStyle = FlatStyle.Flat, Padding = new Padding(10, 6, 10, 6), Margin = new Padding(4) };

    private static void FillLanguages(ComboBox box)
    {
        foreach (var item in new[] { "Romanian (ro)", "English (en)", "French (fr)", "German (de)", "Spanish (es)", "Italian (it)", "Portuguese (pt)", "Dutch (nl)", "Polish (pl)", "Hungarian (hu)", "Czech (cs)", "Slovak (sk)", "Bulgarian (bg)", "Greek (el)", "Russian (ru)", "Ukrainian (uk)", "Turkish (tr)", "Arabic (ar)", "Chinese (zh)", "Japanese (ja)", "Korean (ko)", "Vietnamese (vi)", "Indonesian (id)", "Swedish (sv)", "Danish (da)", "Norwegian (no)" }) box.Items.Add(item);
    }

    private void CheckText()
    {
        var text = _input.Text; if (string.IsNullOrWhiteSpace(text)) { _output.Text = "Scrie sau lipește textul pentru verificare."; return; }
        var findings = new List<string>();
        if (Regex.IsMatch(text, @" {2,}")) findings.Add("Stil: există spații consecutive.");
        if (Regex.IsMatch(text, @"\s+[,.!?;:]")) findings.Add("Punctuație: elimină spațiul înainte de semnul de punctuație.");
        if (Regex.IsMatch(text, @"[,.!?;:](?!\s|$)")) findings.Add("Punctuație: adaugă spațiu după semnul de punctuație.");
        if (text.Contains(" ??") || text.Contains(" !!")) findings.Add("Stil: evită semnele de întrebare/exclamare dublate în texte formale.");
        var words = Regex.Matches(text.ToLowerInvariant(), @"[\p{L}]{3,}").Select(m => m.Value).Distinct().Take(80).ToList();
        var dictionary = LoadDictionary(_source.SelectedItem?.ToString() ?? "Romanian (ro)");
        if (dictionary.Count > 0) { var unknown = words.Where(w => !dictionary.Contains(w)).Take(12).ToList(); if (unknown.Count > 0) findings.Add("Posibile cuvinte necunoscute: " + string.Join(", ", unknown)); }
        _output.Text = findings.Count == 0 ? "Nu am găsit probleme de bază în verificarea locală." : string.Join(Environment.NewLine, findings);
        _status.Text = $"Verificare locală finalizată: {findings.Count} observații.";
    }

    private static HashSet<string> LoadDictionary(string language)
    {
        var code = language[(language.IndexOf('(') + 1)..].TrimEnd(')');
        code = code switch { "ro" => "ro_RO", "en" => "en_US", "pt" => "pt_PT", "no" => "nb_NO", "zh" => "zh_CN", "ja" => "ja_JP", _ => code };
        var path = AppResolver.DictionaryPath(code);
        if (path is null) return [];
        return File.ReadLines(path).Skip(1).Select(line => line.Split('/')[0].Trim().ToLowerInvariant()).Where(w => w.Length > 2).ToHashSet();
    }

    private async Task TranslateAsync()
    {
        var text = _input.Text.Trim(); if (text.Length == 0) { _output.Text = "Scrie sau lipește textul pentru traducere."; return; }
        var from = Code(_source.SelectedItem?.ToString()); var to = Code(_target.SelectedItem?.ToString());
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            var url = $"https://api.mymemory.translated.net/get?q={Uri.EscapeDataString(text[..Math.Min(text.Length, 4500)])}&langpair={from}|{to}";
            var result = await client.GetFromJsonAsync<MyMemoryResponse>(url);
            _output.Text = result?.ResponseData?.TranslatedText ?? "Nu am primit un rezultat de traducere.";
            _status.Text = "Traducere online finalizată; pentru documente confidențiale folosește verificarea locală sau un provider privat configurat ulterior.";
        }
        catch (Exception ex) { _output.Text = "Traducerea nu a reușit: " + ex.Message; }
    }

    private static string Code(string? value) => value is null ? "ro" : value[(value.IndexOf('(') + 1)..].TrimEnd(')');
    private sealed record MyMemoryResponse(ResponseData? ResponseData);
    private sealed record ResponseData(string? TranslatedText);
}
