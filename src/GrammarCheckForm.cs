using System.Text.Json;

namespace Synbai.Office;

/// <summary>Optional LanguageTool grammar review against a user-controlled server.</summary>
public sealed class GrammarCheckForm : Form
{
    private readonly string _originalText;
    private readonly TextBox _server = new() { Text = "http://127.0.0.1:8081/v2/check", Width = 330 };
    private readonly ComboBox _language = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
    private readonly DataGridView _matches = new()
    {
        Dock = DockStyle.Fill,
        ReadOnly = true,
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        RowHeadersVisible = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        BackgroundColor = UiTheme.Surface,
        ForeColor = UiTheme.Text,
        GridColor = UiTheme.Border,
        EnableHeadersVisualStyles = false,
    };
    private readonly Label _status = new() { AutoSize = true, ForeColor = UiTheme.Muted };
    private List<GrammarMatch> _results = [];

    public string ResultText { get; private set; }

    public GrammarCheckForm(string text)
    {
        _originalText = text;
        ResultText = text;
        Text = "Synbai Office · Grammar review";
        Width = 900;
        Height = 620;
        MinimumSize = new Size(700, 460);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = UiTheme.Canvas;
        ForeColor = UiTheme.Text;
        Font = new Font("Segoe UI", 9.5F);

        _language.Items.AddRange(new object[] { "Romanian (ro-RO)", "English (US) (en-US)", "English (UK) (en-GB)", "Spanish (es-ES)", "French (fr-FR)", "German (de-DE)", "Portuguese (BR) (pt-BR)", "Portuguese (PT) (pt-PT)", "Russian (ru-RU)", "Polish (pl-PL)", "Italian (it-IT)", "Dutch (nl-NL)", "Arabic (ar)", "Ukrainian (uk-UA)", "Auto detect (auto)" });
        _language.SelectedIndex = text.Contains('ă') || text.Contains('î') || text.Contains('ș') || text.Contains('ț') ? 0 : 1;

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(18), ColumnCount = 1, RowCount = 4, BackColor = UiTheme.Canvas };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        Controls.Add(root);

        var header = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        header.Controls.Add(new Label { Text = "Grammar review", Font = new Font("Segoe UI", 21F, FontStyle.Bold), AutoSize = true, ForeColor = UiTheme.Text });
        header.Controls.Add(new Label { Text = "Optional LanguageTool connection. The default points to a server on this computer; no text is sent until you click Check grammar.", AutoSize = true, ForeColor = UiTheme.Muted });
        root.Controls.Add(header, 0, 0);

        var settings = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Padding = new Padding(0, 8, 0, 0) };
        settings.Controls.Add(new Label { Text = "Server", AutoSize = true, Padding = new Padding(0, 8, 4, 0) });
        settings.Controls.Add(_server);
        settings.Controls.Add(new Label { Text = "Language", AutoSize = true, Padding = new Padding(12, 8, 4, 0) });
        settings.Controls.Add(_language);
        var check = UiTheme.Button("Check grammar", ButtonKind.Primary); check.Width = 132; check.Click += async (_, _) => await CheckGrammarAsync();
        settings.Controls.Add(check);
        root.Controls.Add(settings, 0, 1);

        _matches.Columns.Add("excerpt", "Text");
        _matches.Columns.Add("message", "Grammar suggestion");
        _matches.Columns.Add("replacement", "Suggested replacement");
        root.Controls.Add(_matches, 0, 2);

        var footer = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        var close = UiTheme.Button("Close"); close.Width = 100; close.Click += (_, _) => Close();
        var apply = UiTheme.Button("Apply suggestions", ButtonKind.Primary); apply.Width = 160; apply.Click += (_, _) => ApplySuggestions();
        footer.Controls.Add(close); footer.Controls.Add(apply); footer.Controls.Add(_status);
        root.Controls.Add(footer, 0, 3);
        _status.Text = "Runs only after you press Check grammar. For offline use, install the free LanguageTool server locally.";
    }

    private async Task CheckGrammarAsync()
    {
        if (string.IsNullOrWhiteSpace(_originalText)) { _status.Text = "The document has no text to check."; return; }
        if (!Uri.TryCreate(_server.Text.Trim(), UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            MessageBox.Show(this, "Enter a valid HTTP or HTTPS LanguageTool /v2/check endpoint.", "Grammar review", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (!IsLoopback(uri.Host) && MessageBox.Show(this, "This server is not on this computer. The Word document text will be sent to:\n" + uri.Host + "\n\nContinue?", "Send document text to a remote server?", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            return;

        try
        {
            _status.Text = "Checking…";
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
            using var content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["text"] = _originalText,
                ["language"] = LanguageCode(_language.SelectedItem?.ToString()),
            });
            using var response = await client.PostAsync(uri, content);
            response.EnsureSuccessStatusCode();
            using var stream = await response.Content.ReadAsStreamAsync();
            using var json = await JsonDocument.ParseAsync(stream);
            _results = ParseMatches(json.RootElement, _originalText);
            _matches.Rows.Clear();
            foreach (var item in _results)
            {
                var excerpt = item.Offset >= 0 && item.Offset + item.Length <= _originalText.Length
                    ? _originalText.Substring(item.Offset, item.Length)
                    : "";
                var row = _matches.Rows.Add(excerpt, item.Message, item.Replacements.FirstOrDefault() ?? "");
                _matches.Rows[row].Tag = item;
            }
            _status.Text = $"Local grammar review found {_results.Count} suggestion(s).";
        }
        catch (Exception ex)
        {
            _status.Text = "Could not reach the grammar server.";
            MessageBox.Show(this, "Could not check grammar. Make sure a LanguageTool server is running at the selected address.\n\n" + ex.Message, "Grammar review", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    private void ApplySuggestions()
    {
        var nonOverlapping = _results.Where(x => x.Replacements.Count > 0 && x.Offset >= 0 && x.Offset + x.Length <= _originalText.Length)
            .OrderBy(x => x.Offset).ToList();
        var selected = new List<GrammarMatch>();
        var end = -1;
        foreach (var item in nonOverlapping)
        {
            if (item.Offset < end) continue;
            selected.Add(item);
            end = item.Offset + item.Length;
        }
        var result = _originalText;
        foreach (var item in selected.OrderByDescending(x => x.Offset))
            result = result.Remove(item.Offset, item.Length).Insert(item.Offset, item.Replacements[0]);
        ResultText = result;
        DialogResult = DialogResult.Yes;
        Close();
    }

    private static List<GrammarMatch> ParseMatches(JsonElement root, string source)
    {
        var results = new List<GrammarMatch>();
        if (!root.TryGetProperty("matches", out var matches) || matches.ValueKind != JsonValueKind.Array) return results;
        foreach (var match in matches.EnumerateArray())
        {
            var offset = match.TryGetProperty("offset", out var off) ? off.GetInt32() : -1;
            var length = match.TryGetProperty("length", out var len) ? len.GetInt32() : 0;
            var message = match.TryGetProperty("message", out var msg) ? msg.GetString() ?? "" : "Possible issue";
            var replacements = new List<string>();
            if (match.TryGetProperty("replacements", out var replace) && replace.ValueKind == JsonValueKind.Array)
                replacements.AddRange(replace.EnumerateArray().Take(5).Select(x => x.TryGetProperty("value", out var v) ? v.GetString() ?? "" : "").Where(x => x.Length > 0));
            if (offset >= 0 && length > 0 && offset + length <= source.Length) results.Add(new GrammarMatch(offset, length, message, replacements));
        }
        return results;
    }

    private static string LanguageCode(string? label)
    {
        if (label is null) return "en-US";
        var start = label.LastIndexOf('(') + 1;
        return start > 0 ? label[start..].TrimEnd(')') : "en-US";
    }

    private static bool IsLoopback(string host) => host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || host == "127.0.0.1" || host == "::1";

    private sealed record GrammarMatch(int Offset, int Length, string Message, List<string> Replacements);
}
