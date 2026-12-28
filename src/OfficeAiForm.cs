using System.Diagnostics;
using System.Net.Http.Json;

namespace Synbai.Office;

/// <summary>Local Ollama assistant focused on office work.</summary>
public sealed class OfficeAiForm : Form
{
    private readonly ComboBox _model = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 180 };
    private readonly TextBox _prompt = new() { Multiline = true, ScrollBars = ScrollBars.Vertical, WordWrap = true, MaxLength = 50000, Dock = DockStyle.Fill };
    private readonly TextBox _answer = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = true, Dock = DockStyle.Fill };
    private readonly Label _status = new() { AutoSize = true, ForeColor = Color.FromArgb(190, 210, 230) };

    public OfficeAiForm()
    {
        Text = "Synbai Office AI"; Width = 1050; Height = 760; MinimumSize = new Size(800, 600);
        BackColor = Color.FromArgb(12, 22, 38); ForeColor = Color.White; Font = new Font("Segoe UI", 10F);
        BuildUi();
    }

    private void BuildUi()
    {
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(22), ColumnCount = 1, RowCount = 6 };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 55)); root.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 42)); root.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 58)); root.RowStyles.Add(new RowStyle(SizeType.Absolute, 28)); Controls.Add(root);
        root.Controls.Add(new Label { Text = "Synbai Office AI", Font = new Font("Segoe UI", 22F, FontStyle.Bold), ForeColor = Color.FromArgb(100, 220, 255), Dock = DockStyle.Fill }, 0, 0);
        var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true }; bar.Controls.Add(new Label { Text = "Model local:", AutoSize = true, Padding = new Padding(0, 8, 8, 0) });
        foreach (var m in new[] { "qwen3.5:4b-16k", "qwen3.5:4b", "qwen3.5:9b", "qwen-dev:latest" }) _model.Items.Add(m); _model.SelectedIndex = 0; bar.Controls.Add(_model); root.Controls.Add(bar, 0, 1);
        root.Controls.Add(_prompt, 0, 2);
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true }; var run = MakeButton("Ajută-mă"); run.Click += async (_, _) => await RunAsync(); actions.Controls.Add(run);
        var speech = MakeButton("Speech-to-text"); speech.Click += async (_, _) => await CaptureSpeechAsync(); actions.Controls.Add(speech);
        var templates = MakeButton("Resumă / reformulează / e-mail"); templates.Click += (_, _) => _prompt.Text = "Analizează textul de mai jos și propune o versiune clară, profesională, cu un rezumat și acțiuni concrete:\r\n\r\n"; actions.Controls.Add(templates);
        var emoji = MakeButton("Emoji & stickers"); emoji.Click += (_, _) => ShowEmojiPicker(emoji); actions.Controls.Add(emoji); root.Controls.Add(actions, 0, 3);
        root.Controls.Add(_answer, 0, 4); root.Controls.Add(_status, 0, 5); _status.Text = "Rulează local prin Ollama; documentele nu părăsesc laptopul.";
    }

    private static Button MakeButton(string text) => new() { Text = text, AutoSize = true, BackColor = Color.FromArgb(42, 86, 150), ForeColor = Color.White, FlatStyle = FlatStyle.Flat, Padding = new Padding(10, 6, 10, 6), Margin = new Padding(4) };

    private void ShowEmojiPicker(Control anchor)
    {
        var menu = new ContextMenuStrip();
        var groups = new Dictionary<string, string[]>
        {
            ["Smileys"] = ["😀", "😃", "😄", "😁", "😅", "😂", "🤣", "😊", "🙂", "😉", "😍", "🤩", "🤔", "😎", "🥳", "😢", "😡", "🙏"],
            ["Gesturi"] = ["👍", "👎", "👏", "🙌", "🤝", "💪", "✍️", "👋", "🤞", "✅", "❌"],
            ["Inimi"] = ["❤️", "🧡", "💛", "💚", "💙", "💜", "🖤", "🤍", "💔", "💯", "✨", "🔥"],
            ["Birou"] = ["📄", "📁", "📌", "📎", "✉️", "📅", "📊", "💡", "🔒", "🔔", "📝", "🎯"],
            ["Sărbătoare"] = ["🎉", "🎊", "🎂", "🎁", "🏆", "🌟", "🚀", "☕", "🌈", "🎵"]
        };
        foreach (var group in groups)
        {
            var parent = new ToolStripMenuItem(group.Key);
            foreach (var symbol in group.Value)
            {
                var item = new ToolStripMenuItem(symbol) { ToolTipText = "Inserează în mesaj" };
                item.Click += (_, _) => _prompt.AppendText(symbol);
                parent.DropDownItems.Add(item);
            }
            menu.Items.Add(parent);
        }
        menu.Items.Add(new ToolStripSeparator());
        var source = new ToolStripMenuItem("Pachete open-license (OpenMoji / Noto Emoji)");
        source.Click += (_, _) => Process.Start(new ProcessStartInfo("https://github.com/hfg-gmuend/openmoji") { UseShellExecute = true });
        menu.Items.Add(source);
        menu.Show(anchor, new Point(0, anchor.Height));
    }

    private async Task RunAsync()
    {
        if (string.IsNullOrWhiteSpace(_prompt.Text)) { _answer.Text = "Scrie o cerință pentru asistent."; return; }
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
            var system = "Ești Synbai Office AI, un asistent local pentru muncă de birou. Ajută la redactare, rezumate, traduceri, tabele, formule și documente. Răspunde clar în limba utilizatorului și nu inventa fapte.";
            var request = new { model = _model.SelectedItem?.ToString() ?? "qwen3.5:4b-16k", prompt = system + "\n\n" + _prompt.Text, stream = false };
            var response = await client.PostAsJsonAsync("http://localhost:11434/api/generate", request); response.EnsureSuccessStatusCode();
            var result = await response.Content.ReadFromJsonAsync<OllamaResponse>(); _answer.Text = result?.Response ?? "Modelul nu a returnat un răspuns."; _status.Text = "Răspuns generat local.";
        }
        catch (Exception ex) { _answer.Text = "Ollama nu este disponibil sau modelul nu este pornit: " + ex.Message; _status.Text = "Verifică Ollama și modelul selectat."; }
    }

    private async Task CaptureSpeechAsync()
    {
        var script = Path.Combine(AppContext.BaseDirectory, "assets", "SpeechToText.ps1");
        if (!File.Exists(script)) { _status.Text = "Modulul speech-to-text nu este instalat."; return; }
        try
        {
            var start = new ProcessStartInfo("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -File \"{script}\" -Culture ro-RO") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true, StandardOutputEncoding = System.Text.Encoding.UTF8 };
            using var process = Process.Start(start) ?? throw new InvalidOperationException("PowerShell nu a pornit.");
            var text = await process.StandardOutput.ReadToEndAsync(); var error = await process.StandardError.ReadToEndAsync(); await process.WaitForExitAsync();
            if (process.ExitCode != 0) { _status.Text = string.IsNullOrWhiteSpace(error) ? "Nu există un recognizer Windows compatibil." : error.Trim(); return; }
            if (!string.IsNullOrWhiteSpace(text)) { _prompt.AppendText(( _prompt.TextLength == 0 ? "" : Environment.NewLine + Environment.NewLine) + text.Trim()); _status.Text = "Transcriere locală finalizată."; }
        }
        catch (Exception ex) { _status.Text = "Speech-to-text nu a reușit: " + ex.Message; }
    }

    private sealed record OllamaResponse(string? Response);
}
