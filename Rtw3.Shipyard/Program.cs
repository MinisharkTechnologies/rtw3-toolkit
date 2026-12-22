using System.Diagnostics;
using System.Net.Http;
using System.Runtime.InteropServices;
using Photino.NET;

namespace Rtw3.Shipyard;

internal static class Program
{
    private const string WebView2RegPath = @"SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}";
    private const string BootstrapperUrl = "https://go.microsoft.com/fwlink/p/?LinkId=2124703";

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);

    [STAThread]
    private static void Main(string[] args)
    {
        if (Rtw3.Server.Program.TryReport(args)) return;
        if (!EnsureWebView2()) return;
        var appTask = Task.Run(() => Rtw3.Server.Program.StartHostedAsync(args));
        try { appTask.Wait(); }
        catch (Exception ex) { Fail("server failed to start: " + ex.Message); return; }
        var app = appTask.Result;
        string url = Rtw3.Server.Program.ListeningUrl(app);
        Console.WriteLine("RTW3 Shipyard UI at " + url);
        try
        {
            // The window is a fixed loopback UI: no devtools, no context menu, no browser permissions,
            // no file-system access, no script clipboard access and no notifications.
            var window = new PhotinoWindow()
                .SetTitle("RTW3 Shipyard")
                .SetLogVerbosity(0)
                .SetUseOsDefaultSize(false)
                .SetSize(1280, 900)
                .Center()
                .SetDevToolsEnabled(false)
                .SetContextMenuEnabled(false)
                .SetGrantBrowserPermissions(false)
                .SetFileSystemAccessEnabled(false)
                .SetJavascriptClipboardAccessEnabled(false)
                .SetNotificationsEnabled(false)
                .Load(url + "/");
            try
            {
                string iconFile = Path.Combine(AppContext.BaseDirectory, "public", "icons", "shipyard.ico");
                if (File.Exists(iconFile)) window.SetIconFile(iconFile);
            }
            catch { }
            window.WaitForClose();
        }
        finally
        {
            try { app.StopAsync().GetAwaiter().GetResult(); } catch { }
        }
    }

    private static bool EnsureWebView2()
    {
        if (WebView2Present()) return true;
        Console.WriteLine("WebView2 runtime missing; running Evergreen bootstrapper...");
        try
        {
            string installer = Path.Combine(Path.GetTempPath(), "MicrosoftEdgeWebview2Setup.exe");
            using (var http = new HttpClient())
            {
                byte[] bytes = http.GetByteArrayAsync(BootstrapperUrl).GetAwaiter().GetResult();
                File.WriteAllBytes(installer, bytes);
            }
            var psi = new ProcessStartInfo
            {
                FileName = installer,
                Arguments = "/silent /install",
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            if (proc is null) { Fail("could not launch WebView2 bootstrapper"); return false; }
            if (!proc.WaitForExit(180000)) { Fail("WebView2 bootstrapper timed out"); return false; }
            if (proc.ExitCode != 0) { Fail("WebView2 bootstrapper failed with exit code " + proc.ExitCode); return false; }
        }
        catch (Exception ex) { Fail("WebView2 bootstrap failed: " + ex.Message); return false; }
        if (WebView2Present()) return true;
        Fail("WebView2 runtime still missing after bootstrapper; install Microsoft Edge WebView2 manually.");
        return false;
    }

    private static bool WebView2Present()
    {
        try
        {
            var psi = new ProcessStartInfo("reg", @"query ""HKLM\SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}"" /v pv")
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            using var proc = Process.Start(psi);
            if (proc is null) return false;
            string output = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit(15000);
            return proc.ExitCode == 0 && output.Contains("pv");
        }
        catch { return false; }
    }

    private static void Fail(string message)
    {
        Console.Error.WriteLine("RTW3 Shipyard: " + message);
        MessageBoxW(IntPtr.Zero, message, "RTW3 Shipyard", 0);
    }
}
