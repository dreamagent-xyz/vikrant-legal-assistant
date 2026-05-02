using System.Windows;

namespace VikrantLegal;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // Global exception handlers — never let the app crash silently
        this.DispatcherUnhandledException += (s, args) =>
        {
            try
            {
                var log = System.IO.Path.Combine(
                    System.Environment.GetFolderPath(System.Environment.SpecialFolder.ApplicationData),
                    "VikrantLegal", "app_error.log");
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(log)!);
                System.IO.File.AppendAllText(log,
                    $"[{System.DateTime.Now:O}] UI: {args.Exception}\n\n");
            }
            catch { }
            MessageBox.Show(args.Exception.Message, "Vikrant Legal — Error",
                MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };

        System.AppDomain.CurrentDomain.UnhandledException += (s, args) =>
        {
            try
            {
                var log = System.IO.Path.Combine(
                    System.Environment.GetFolderPath(System.Environment.SpecialFolder.ApplicationData),
                    "VikrantLegal", "app_error.log");
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(log)!);
                System.IO.File.AppendAllText(log,
                    $"[{System.DateTime.Now:O}] FATAL: {args.ExceptionObject}\n\n");
            }
            catch { }
        };

        base.OnStartup(e);
    }
}
