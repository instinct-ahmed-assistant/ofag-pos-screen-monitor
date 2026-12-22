using System.IO;
using System.Windows;

namespace Ofag.ScreenMonitor.Proof;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var outDir = args.Length > 0 ? args[0] : Path.Combine(Path.GetTempPath(), "ofag-screenmon-proof");
        Directory.CreateDirectory(outDir);

        Dpi.EnablePerMonitorV2();

        var exitCode = 9;
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Startup += (_, _) =>
        {
            var window = new ProofWindow();
            window.Show();
            window.Activate();
            window.Dispatcher.InvokeAsync(async () =>
            {
                try
                {
                    exitCode = await Proofs.RunAsync(window, outDir);
                }
                catch (Exception ex)
                {
                    File.WriteAllText(Path.Combine(outDir, "crash.txt"), ex.ToString());
                    Console.WriteLine("CRASH " + ex);
                    exitCode = 3;
                }
                finally
                {
                    app.Shutdown();
                }
            });
        };

        app.Run();
        return exitCode;
    }
}

internal static class Dpi
{
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetProcessDpiAwarenessContext(IntPtr value);

    public static void EnablePerMonitorV2()
    {
        try { SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { /* older Windows: stay with the default */ }
    }
}
