using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace Synbai.Office;

/// <summary>
/// Registry central de motoare pentru documente.
/// Ordine de prioritate (conform docs/standalone-plan.md):
/// 1. setări de utilizator (settings.json, conținând override-uri pe tip de motor);
/// 2. motor inclus în pachet (engines\office|pdf|ocr lângă executabil);
/// 3. aplicația instalată de utilizator (registry App Paths / Program Files).
/// </summary>
public static class EngineRegistry
{
    public const string KindOffice = "office";
    public const string KindPdf = "pdf";
    public const string KindOcr = "ocr";

    private static readonly string EngineDir =
        Path.Combine(AppContext.BaseDirectory, "engines");

    /// <summary>Calea fișierului settings.json (lângă exe, cu fallback %AppData%\SynbaiOffice).</summary>
    public static readonly string SettingsPath = GetSettingsPath();

    private static Dictionary<string, string> _overrides = LoadOverrides();

    /// <summary>Mesajul ultimei erori de pornire a unui motor (null dacă nu e caso).</summary>
    public static string? LastError { get; private set; }

    /// <summary>
    /// Deschide fișierul cu motorul corespunzător tipului.
    /// Dacă <paramref name="file"/> este null, motorul e pornit fără argumente.
    /// </summary>
    public static bool Open(string? file, string kind)
    {
        LastError = null;
        var exe = Resolve(kind);
        if (exe == null)
        {
            LastError = "Niciun motor pentru tipul cerut nu a fost găsit (setări, pachet sau aplicație instalată).";
            return false;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = exe,
                Arguments = file is null ? "" : $"\"{file}\"",
                UseShellExecute = true,
            });
            return true;
        }
        catch (Exception ex)
        {
            LastError = $"Motorul nu a putut fi pornit: {ex.Message}";
            return false;
        }
    }

    /// <summary>
    /// Deschide fișierul cu motorul corespunzător (sau cel implicat),
    /// cu fallback pe programul implicit al sistemului.
    /// </summary>
    public static bool OpenWithDefault(string file)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = file,
                UseShellExecute = true,
            });
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Rezolvă executabilul motorului: override &gt; pachet &gt; instalat.
    /// </summary>
    public static string? Resolve(string kind, string? argumentTemplate = null)
    {
        // 1) Override explicit al utilizatorului.
        var overridePath = _overrides.TryGetValue(kind, out var ov) ? ov : null;
        if (!string.IsNullOrWhiteSpace(overridePath) && File.Exists(overridePath))
            return overridePath;

        // 2) Motor inclus în pachet (engines\<kind>\).
        var bundledDir = Path.Combine(EngineDir, kind);
        if (Directory.Exists(bundledDir))
        {
            var candidates = Directory
                .EnumerateFiles(bundledDir, "*.exe", SearchOption.AllDirectories)
                .Where(f => !Path.GetFileName(f).StartsWith("Uninstall", StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (candidates.Count > 0)
            {
                // Preferă executabilul „principal” al motorului.
                var preferred = candidates.FirstOrDefault(c =>
                    Path.GetFileNameWithoutExtension(c).Equals(kind, StringComparison.OrdinalIgnoreCase))
                    ?? candidates[0];
                return preferred;
            }
        }

        // 3) Aplicația instalată (comportamentul existent, via AppResolver).
        return kind switch
        {
            KindOffice => AppResolver.OfficeEditorPath,
            KindPdf => AppResolver.AcrobatPath,
            _ => null,
        };
    }

    /// <summary>
    /// Setează (sau șterge, dacă e null/gol) override-ul pentru un tip de motor.
    /// </summary>
    public static void SetOverride(string kind, string? exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath))
            _overrides.Remove(kind);
        else
            _overrides[kind] = exePath;
        SaveOverrides();
    }

    /// <summary>
    /// Override-ul curent pentru un tip (nul dacă nu există).
    /// </summary>
    public static string? GetOverride(string kind)
    {
        return _overrides.TryGetValue(kind, out var v) ? v : null;
    }

    public static bool HasBundled(string kind)
    {
        var dir = Path.Combine(EngineDir, kind);
        return Directory.Exists(dir) &&
               Directory.EnumerateFiles(dir, "*.exe", SearchOption.AllDirectories).Any();
    }

    public static bool HasInstalled(string kind) => kind switch
    {
        KindOffice => AppResolver.OfficeEditorPath != null,
        KindPdf => AppResolver.AcrobatPath != null,
        _ => false,
    };

    private static Dictionary<string, string> LoadOverrides()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var json = File.ReadAllText(SettingsPath);
                return JsonSerializer.Deserialize<Dictionary<string, string>>(json)
                       ?? new Dictionary<string, string>();
            }
        }
        catch
        {
            // Settings corupte: ignoră-le și pornește cu valorile implicite.
        }
        return new Dictionary<string, string>();
    }

    private static void SaveOverrides()
    {
        try
        {
            var dir = Path.GetDirectoryName(SettingsPath)!;
            Directory.CreateDirectory(dir);
            var json = JsonSerializer.Serialize(_overrides,
                new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(SettingsPath, json);
        }
        catch (Exception ex)
        {
            File.AppendAllText(Path.Combine(AppContext.BaseDirectory, "logs", "synbai-engine.log"),
                $"[EngineRegistry] Eroare la salvarea setărilor: {ex.Message}\n");
        }
    }

    private static string GetSettingsPath()
    {
        // Preferă settings.json lângă executabil; altfel %AppData%\SynbaiOffice.
        try
        {
            var nextToExe = Path.Combine(AppContext.BaseDirectory, "settings.json");
            // Testăm dacă directorul executabilului este scriabil.
            var dir = Path.GetDirectoryName(nextToExe)!;
            Directory.CreateDirectory(dir);
            using var probe = File.Open(nextToExe + ".probe", FileMode.Create,
                FileAccess.Write, FileShare.None);
            probe.Close();
            File.Delete(nextToExe + ".probe");
            return nextToExe;
        }
        catch
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "SynbaiOffice", "settings.json");
        }
    }
}