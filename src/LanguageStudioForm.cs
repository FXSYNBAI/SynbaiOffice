using System.Net.Http.Json;
using System.Text.RegularExpressions;
using WeCantSpell.Hunspell;

namespace Synbai.Office;

/// <summary>Offline-first spelling/style helper and opt-in online translator.</summary>
public sealed class LanguageStudioForm : Form
{
    private readonly TextBox _input = new() { Multiline = true, ScrollBars = ScrollBars.Both, Dock = DockStyle.Fill, BackColor = UiTheme.Surface, ForeColor = UiTheme.Text };
    private readonly TextBox _output = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, Dock = DockStyle.Fill, BackColor = UiTheme.Surface, ForeColor = UiTheme.Text };
    private readonly ComboBox _source = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150, BackColor = UiTheme.Surface, ForeColor = UiTheme.Text };
    private readonly ComboBox _target = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150, BackColor = UiTheme.Surface, ForeColor = UiTheme.Text };
    private readonly Label _status = new() { AutoSize = true, ForeColor = UiTheme.Muted };

    public LanguageStudioForm()
    {
        Text = "Synbai Language Studio";
        Width = 1050; Height = 680; MinimumSize = new Size(800, 520);
        BackColor = UiTheme.Canvas; ForeColor = UiTheme.Text; Font = new Font("Segoe UI", 10F);
        BuildUi();
    }

    private void BuildUi()
    {
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(22), ColumnCount = 1, RowCount = 5 };
        root.BackColor = UiTheme.Canvas;
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 55)); root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); root.RowStyles.Add(new RowStyle(SizeType.Absolute, 50)); root.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        Controls.Add(root);
        root.Controls.Add(new Label { Text = "Synbai Language Studio", Font = new Font("Segoe UI", 22F, FontStyle.Bold), ForeColor = UiTheme.Text, Dock = DockStyle.Fill }, 0, 0);

        var options = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        options.BackColor = UiTheme.Canvas;
        options.Controls.Add(new Label { Text = "From", AutoSize = true, Padding = new Padding(0, 8, 4, 0), ForeColor = UiTheme.Text });
        FillLanguages(_source); options.Controls.Add(_source);
        options.Controls.Add(new Label { Text = "To", AutoSize = true, Padding = new Padding(14, 8, 4, 0), ForeColor = UiTheme.Text });
        FillLanguages(_target); options.Controls.Add(_target);
        _source.SelectedItem = "Romanian (ro)"; _target.SelectedItem = "English (en)";
        root.Controls.Add(options, 0, 1);

        var editors = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2 };
        editors.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50)); editors.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        editors.Controls.Add(_input, 0, 0); editors.Controls.Add(_output, 1, 0); root.Controls.Add(editors, 0, 2);

        editors.BackColor = UiTheme.Canvas;
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, BackColor = UiTheme.Canvas };
        var check = MakeButton("Check spelling and style"); check.Click += (_, _) => CheckText(); buttons.Controls.Add(check);
        var translate = MakeButton("Translate text online"); translate.Click += async (_, _) => await TranslateAsync(); buttons.Controls.Add(translate);
        var paste = MakeButton("Paste from clipboard"); paste.Click += (_, _) => _input.Text = Clipboard.ContainsText() ? Clipboard.GetText() : ""; buttons.Controls.Add(paste);
        root.Controls.Add(buttons, 0, 3);
        root.Controls.Add(_status, 0, 4);
        _status.Text = "Spellcheck runs locally for languages with a bundled dictionary. Online translation sends selected text only when you choose Translate.";
    }

    private static Button MakeButton(string text) { var button = UiTheme.Button(text); button.AutoSize = true; return button; }

    internal static readonly (string Label, string Code)[] SpellLanguages =
    [
        ("Arabic (ar)", "ar"), ("Azerbaijani (az-Latn-AZ)", "az_Latn_AZ"), ("Bengali (bn-BD)", "bn_BD"), ("Bulgarian (bg-BG)", "bg_BG"),
        ("Catalan (ca-ES)", "ca_ES"), ("Czech (cs-CZ)", "cs_CZ"), ("Danish (da-DK)", "da_DK"),
        ("German (de-DE)", "de_DE"), ("English (US) (en-US)", "en_US"), ("English (UK) (en-GB)", "en_GB"), ("Hindi (hi-IN)", "hi_IN"),
        ("Spanish (es-ES)", "es_ES"), ("French (fr-FR)", "fr_FR"), ("Greek (el-GR)", "el_GR"),
        ("Croatian (hr-HR)", "hr_HR"), ("Hungarian (hu-HU)", "hu_HU"), ("Indonesian (id-ID)", "id_ID"),
        ("Italian (it-IT)", "it_IT"), ("Kazakh (kk-KZ)", "kk_KZ"), ("Korean (ko-KR)", "ko_KR"), ("Marathi (mr-IN)", "mr_IN"),
        ("Lithuanian (lt-LT)", "lt_LT"), ("Latvian (lv-LV)", "lv_LV"), ("Dutch (nl-NL)", "nl_NL"),
        ("Norwegian Bokmål (nb-NO)", "nb_NO"), ("Norwegian Nynorsk (nn-NO)", "nn_NO"), ("Polish (pl-PL)", "pl_PL"),
        ("Portuguese (Brazil) (pt-BR)", "pt_BR"), ("Portuguese (Portugal) (pt-PT)", "pt_PT"), ("Swahili (sw-TZ)", "sw_TZ"),
        ("Romanian (ro-RO)", "ro_RO"), ("Russian (ru-RU)", "ru_RU"), ("Slovak (sk-SK)", "sk_SK"),
        ("Slovenian (sl-SI)", "sl_SI"), ("Serbian (Latin) (sr-Latn-RS)", "sr_Latn_RS"),
        ("Serbian (Cyrillic) (sr-Cyrl-RS)", "sr_Cyrl_RS"), ("Swedish (sv-SE)", "sv_SE"),
        ("Tamil (ta-IN)", "ta_IN"), ("Telugu (te-IN)", "te_IN"), ("Turkish (tr-TR)", "tr_TR"), ("Ukrainian (uk-UA)", "uk_UA"), ("Vietnamese (vi-VN)", "vi_VN"),
    ];

    private static readonly Dictionary<string, string> TranslationLanguages = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Arabic"] = "ar", ["Bengali"] = "bn", ["Chinese"] = "zh", ["English"] = "en", ["French"] = "fr",
        ["German"] = "de", ["Hindi"] = "hi", ["Indonesian"] = "id", ["Japanese"] = "ja", ["Korean"] = "ko",
        ["Marathi"] = "mr", ["Portuguese"] = "pt", ["Romanian"] = "ro", ["Russian"] = "ru", ["Spanish"] = "es",
        ["Swahili"] = "sw", ["Tamil"] = "ta", ["Telugu"] = "te", ["Turkish"] = "tr", ["Urdu"] = "ur", ["Vietnamese"] = "vi", ["Hausa"] = "ha",
    };

    private static void FillLanguages(ComboBox box)
    {
        box.Items.AddRange(SpellLanguages.Select(x => x.Label).Cast<object>().ToArray());
        box.Items.AddRange(TranslationLanguages.Keys.Select(x => $"{x} (translation only)").Cast<object>().ToArray());
    }

    private void CheckText()
    {
        var text = _input.Text; if (string.IsNullOrWhiteSpace(text)) { _output.Text = "Enter or paste text to check."; return; }
        var findings = new List<string>();
        if (Regex.IsMatch(text, @" {2,}")) findings.Add("Style: repeated spaces found.");
        if (Regex.IsMatch(text, @"\s+[,.!?;:]")) findings.Add("Punctuation: remove the space before the punctuation mark.");
        if (Regex.IsMatch(text, @"[,.!?;:](?!\s|$)")) findings.Add("Punctuation: add a space after the punctuation mark.");
        if (text.Contains(" ??") || text.Contains(" !!")) findings.Add("Style: avoid repeated question or exclamation marks in formal writing.");
        var words = Regex.Matches(text.ToLowerInvariant(), @"[\p{L}]{3,}").Select(m => m.Value).Distinct().Take(80).ToList();
        var selected = _source.SelectedItem?.ToString() ?? "Romanian (ro-RO)";
        var languageCode = SpellLanguages.FirstOrDefault(x => x.Label == selected).Code;
        var dictionary = string.IsNullOrEmpty(languageCode) ? null : AppResolver.LoadDictionary(languageCode);
        if (dictionary is not null)
        {
            var unknown = words.Where(w => !dictionary.Check(w)).Take(12).ToList();
            if (unknown.Count > 0)
            {
                var suggestions = unknown.Select(word =>
                {
                    var candidates = dictionary.Suggest(word).Take(3).ToArray();
                    return candidates.Length == 0 ? word : word + " → " + string.Join(", ", candidates);
                });
                findings.Add("Possible spelling issues: " + string.Join("; ", suggestions));
            }
        }
        else findings.Add("Local spellchecking is unavailable for this language. Select a language with a bundled Hunspell dictionary.");
        _output.Text = findings.Count == 0 ? "No basic issues found in the local check." : string.Join(Environment.NewLine, findings);
        _status.Text = $"Local check complete: {findings.Count} suggestion(s).";
    }

    private async Task TranslateAsync()
    {
        var text = _input.Text.Trim(); if (text.Length == 0) { _output.Text = "Enter or paste text to translate."; return; }
        var from = TranslationCode(_source.SelectedItem?.ToString()); var to = TranslationCode(_target.SelectedItem?.ToString());
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            var url = $"https://api.mymemory.translated.net/get?q={Uri.EscapeDataString(text[..Math.Min(text.Length, 4500)])}&langpair={from}|{to}";
            var result = await client.GetFromJsonAsync<MyMemoryResponse>(url);
            _output.Text = result?.ResponseData?.TranslatedText ?? "No translation result was returned.";
            _status.Text = "Online translation complete. Avoid sending confidential text to a public translation service.";
        }
        catch (Exception ex) { _output.Text = "Translation failed: " + ex.Message; }
    }

    private static string TranslationCode(string? value)
    {
        if (value is null) return "ro";
        var languageName = value.Split(" (", StringSplitOptions.None)[0];
        if (TranslationLanguages.TryGetValue(languageName, out var translationCode)) return translationCode;
        var code = SpellLanguages.FirstOrDefault(x => x.Label == value).Code;
        return string.IsNullOrEmpty(code) ? "ro" : code.Split('_')[0];
    }
    private sealed record MyMemoryResponse(ResponseData? ResponseData);
    private sealed record ResponseData(string? TranslatedText);
}
