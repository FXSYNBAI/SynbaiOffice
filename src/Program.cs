using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Synbai.Office;

internal static class Program
{
    /// <summary>Starts the Synbai Office desktop hub.</summary>
    [STAThread]
    private static void Main()
    {
        // Înregistrează providerul de encoding-uri (Windows-1250 etc.), altfel
        // Encoding.GetEncoding(1250) aruncă pe .NET 10+.
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => ReportFatal("UI", e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => ReportFatal("AppDomain", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) => { Log("Task", e.Exception); e.SetObserved(); };
        Application.Run(new MainForm());
    }

    private static void ReportFatal(string source, Exception? ex)
    {
        if (ex is null) return;
        Log(source, ex);
        MessageBox.Show(
            "A apărut o eroare neașteptată. Detalii tehnice au fost salvate în log.\n" +
            "Te rugăm să ne contactezi cu fișierul de log atașat, dacă este posibil.",
            "Synbai Office", MessageBoxButtons.OK, MessageBoxIcon.Error);
    }

    internal static void Log(string source, Exception ex)
    {
        try
        {
            var dir = Path.Combine(AppContext.BaseDirectory, "logs");
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, $"synbai-{DateTime.Now:yyyy-MM-dd}.log");
            var entry = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {source}\r\n{ex}\r\n\r\n";
            File.AppendAllText(file, entry);
        }
        catch
        {
            // Logarea nu trebuie să mai arunce exceptii.
        }
    }
}