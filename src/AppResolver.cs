using Microsoft.Win32;

namespace Synbai.Office;

/// <summary>
/// Rezolvă locația aplicațiilor externe (ONLYOFFICE, Acrobat) și a dicționarelor
/// fără a depinde de căi hardcodate:
/// 1) registry App Paths (HKLM, HKLM\WOW6432Node, HKCU);
/// 2) locațiile de instalare uzuale;
/// 3) dicționarul inclus în pachetul aplicației (assets\dictionaries).
/// </summary>
internal static class AppResolver
{
    public const string DesktopEditorsExe = "DesktopEditors.exe";
    public const string AcrobatExe = "Acrobat.exe";

    public static string? OfficeEditorPath => FindApp(DesktopEditorsExe,
        @"ONLYOFFICE\DesktopEditors\DesktopEditors.exe",
        @"ONLYOFFICE\DesktopEditors\bin\DesktopEditors.exe");

    public static string? AcrobatPath => FindApp(AcrobatExe,
        @"Adobe\Acrobat DC\Acrobat\Acrobat.exe",
        @"Adobe\Acrobat DC\Acrobat\Acrobat\Acrobat.exe",
        @"Adobe\Acrobat 2015\Acrobat\Acrobat.exe",
        @"Adobe\Acrobat Reader DC\Reader\AcroRd32.exe",
        @"Adobe\Reader 11.0\Reader\AcroRd32.exe");

    private static string? FindApp(string exeName, params string[] relativeLocations)
    {
        var fromRegistry = FromAppPaths(exeName);
        if (fromRegistry is not null) return fromRegistry;

        foreach (var root in new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
        })
        {
            foreach (var relative in relativeLocations)
            {
                var candidate = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(candidate)) return candidate;
            }
        }
        return null;
    }

    private static string? FromAppPaths(string exeName)
    {
        foreach (var baseKey in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
        {
            foreach (var subPath in new[]
            {
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\",
                @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\App Paths\",
            })
            {
                try
                {
                    using var root = RegistryKey.OpenBaseKey(baseKey, RegistryView.Registry64);
                    using var appPaths = root.OpenSubKey(subPath + exeName);
                    var value = appPaths?.GetValue(null) as string;
                    if (!string.IsNullOrWhiteSpace(value) && File.Exists(value)) return value;
                }
                catch { /* cheia indisponibilă — continuăm cu următoarea sursă */ }
            }
        }
        return null;
    }

    /// <summary>
    /// Caută dicționarul Hunspell pentru un cod de limbă (ex. "ro_RO"):
    /// întâi pachetul inclus, apoi dicționarele din instalarea ONLYOFFICE.
    /// </summary>
    public static string? DictionaryPath(string languageCode)
    {
        var bundled = Path.Combine(AppContext.BaseDirectory, "assets", "dictionaries", languageCode, languageCode + ".dic");
        if (File.Exists(bundled)) return bundled;

        var officeDir = OfficeEditorPath is not null ? Path.GetDirectoryName(OfficeEditorPath) : null;
        if (officeDir is not null)
        {
            var fromOffice = Path.Combine(officeDir, "dictionaries", languageCode, languageCode + ".dic");
            if (File.Exists(fromOffice)) return fromOffice;
        }
        return null;
    }
}