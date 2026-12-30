using System.Diagnostics;
using System.Net.Http.Json;

namespace Synbai.Office;

/// <summary>Local Ollama assistant focused on office work.</summary>
public sealed class OfficeAiForm : Form
{
    private readonly ComboBox _model = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 180, BackColor = UiTheme.Surface, ForeColor = UiTheme.Text };
    private readonly TextBox _prompt = new() { Multiline = true, ScrollBars = ScrollBars.Vertical, WordWrap = true, MaxLength = 50000, Dock = DockStyle.Fill, BackColor = UiTheme.Surface, ForeColor = UiTheme.Text, BorderStyle = BorderStyle.FixedSingle };
    private readonly TextBox _answer = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = true, Dock = DockStyle.Fill, BackColor = UiTheme.Surface, ForeColor = UiTheme.Text, BorderStyle = BorderStyle.FixedSingle };
    private readonly Label _status = new() { AutoSize = true, ForeColor = UiTheme.Muted };

    public OfficeAiForm()
    {
        Text = "Synbai Office AI"; Width = 1050; Height = 760; MinimumSize = new Size(800, 600);
        BackColor = UiTheme.Canvas; ForeColor = UiTheme.Text; Font = new Font("Segoe UI", 10F);
        BuildUi();
    }

    private void BuildUi()
    {
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(22), ColumnCount = 1, RowCount = 6 };
        root.BackColor = UiTheme.Canvas;
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 55)); root.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 42)); root.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 58)); root.RowStyles.Add(new RowStyle(SizeType.Absolute, 28)); Controls.Add(root);
        root.Controls.Add(new Label { Text = "Synbai Office AI", Font = new Font("Segoe UI", 22F, FontStyle.Bold), ForeColor = UiTheme.Text, Dock = DockStyle.Fill }, 0, 0);
        var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, BackColor = UiTheme.Canvas }; bar.Controls.Add(new Label { Text = "Local model:", AutoSize = true, Padding = new Padding(0, 8, 8, 0), ForeColor = UiTheme.Text });
        foreach (var m in new[] { "qwen3.5:4b-16k", "qwen3.5:4b", "qwen3.5:9b", "qwen-dev:latest" }) _model.Items.Add(m); _model.SelectedIndex = 0; bar.Controls.Add(_model); root.Controls.Add(bar, 0, 1);
        root.Controls.Add(_prompt, 0, 2);
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, BackColor = UiTheme.Canvas }; var run = MakeButton("Generate response", ButtonKind.Primary); run.Click += async (_, _) => await RunAsync(); actions.Controls.Add(run);
        var speech = MakeButton("Speech to text"); speech.Click += async (_, _) => await CaptureSpeechAsync(); actions.Controls.Add(speech);
        var templates = MakeButton("Writing template"); templates.Click += (_, _) => _prompt.Text = "Review the text below and suggest a clear, professional version with a short summary and concrete next steps:\r\n\r\n"; actions.Controls.Add(templates);
        var emoji = MakeButton("Emoji and stickers"); emoji.Click += (_, _) => ShowEmojiPicker(emoji); actions.Controls.Add(emoji); root.Controls.Add(actions, 0, 3);
        root.Controls.Add(_answer, 0, 4); root.Controls.Add(_status, 0, 5); _status.Text = "Runs locally through Ollama. Document content stays on this device when using this assistant.";
    }

    private static Button MakeButton(string text, ButtonKind kind = ButtonKind.Secondary) { var button = UiTheme.Button(text, kind); button.AutoSize = true; return button; }

    private void ShowEmojiPicker(Control anchor)
    {
        var menu = new ContextMenuStrip();
        var groups = new Dictionary<string, string[]>
        {
            ["Smileys"] = ["😀", "😃", "😄", "😁", "😅", "😂", "🤣", "😊", "🙂", "😉", "😍", "🤩", "🤔", "😎", "🥳", "😢", "😡", "🙏"],
            ["Gestures"] = ["👍", "👎", "👏", "🙌", "🤝", "💪", "✍️", "👋", "🤞", "✅", "❌"],
            ["Hearts"] = ["❤️", "🧡", "💛", "💚", "💙", "💜", "🖤", "🤍", "💔", "💯", "✨", "🔥"],
            ["Office"] = ["📄", "📁", "📌", "📎", "✉️", "📅", "📊", "💡", "🔒", "🔔", "📝", "🎯"],
            ["Celebrations"] = ["🎉", "🎊", "🎂", "🎁", "🏆", "🌟", "🚀", "☕", "🌈", "🎵"]
        };
        foreach (var group in groups)
        {
            var parent = new ToolStripMenuItem(group.Key);
            foreach (var symbol in group.Value)
            {
                var item = new ToolStripMenuItem(symbol) { ToolTipText = "Insert into prompt" };
                item.Click += (_, _) => _prompt.AppendText(symbol);
                parent.DropDownItems.Add(item);
            }
            menu.Items.Add(parent);
        }
        menu.Items.Add(new ToolStripSeparator());
        var source = new ToolStripMenuItem("Open-license emoji resources (OpenMoji / Noto Emoji)");
        source.Click += (_, _) => Process.Start(new ProcessStartInfo("https://github.com/hfg-gmuend/openmoji") { UseShellExecute = true });
        menu.Items.Add(source);
        menu.Show(anchor, new Point(0, anchor.Height));
    }

    private async Task RunAsync()
    {
        if (string.IsNullOrWhiteSpace(_prompt.Text)) { _answer.Text = "Enter a prompt for the assistant."; return; }
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
            var system = "You are Synbai Office AI, a local office assistant. Help with writing, summaries, translations, tables, formulas and documents. Reply clearly in the user's language and do not invent facts.";
            var request = new { model = _model.SelectedItem?.ToString() ?? "qwen3.5:4b-16k", prompt = system + "\n\n" + _prompt.Text, stream = false };
            var response = await client.PostAsJsonAsync("http://localhost:11434/api/generate", request); response.EnsureSuccessStatusCode();
            var result = await response.Content.ReadFromJsonAsync<OllamaResponse>(); _answer.Text = result?.Response ?? "The model did not return a response."; _status.Text = "Response generated locally.";
        }
        catch (Exception ex) { _answer.Text = "Ollama is unavailable or the selected model is not running: " + ex.Message; _status.Text = "Check Ollama and the selected model."; }
    }

    private async Task CaptureSpeechAsync()
    {
        var script = Path.Combine(AppContext.BaseDirectory, "assets", "SpeechToText.ps1");
        if (!File.Exists(script)) { _status.Text = "The speech-to-text module is not installed."; return; }
        try
        {
            var start = new ProcessStartInfo("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -File \"{script}\" -Culture ro-RO") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true, StandardOutputEncoding = System.Text.Encoding.UTF8 };
            using var process = Process.Start(start) ?? throw new InvalidOperationException("PowerShell did not start.");
            var text = await process.StandardOutput.ReadToEndAsync(); var error = await process.StandardError.ReadToEndAsync(); await process.WaitForExitAsync();
            if (process.ExitCode != 0) { _status.Text = string.IsNullOrWhiteSpace(error) ? "No compatible Windows speech recognizer was found." : error.Trim(); return; }
            if (!string.IsNullOrWhiteSpace(text)) { _prompt.AppendText((_prompt.TextLength == 0 ? "" : Environment.NewLine + Environment.NewLine) + text.Trim()); _status.Text = "Local transcription complete."; }
        }
        catch (Exception ex) { _status.Text = "Speech-to-text failed: " + ex.Message; }
    }

    private sealed record OllamaResponse(string? Response);
}
