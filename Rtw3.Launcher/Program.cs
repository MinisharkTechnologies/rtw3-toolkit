using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace Rtw3.Launcher;

internal static class Program
{
    private sealed record ServerCommand(string FileName, IReadOnlyList<string> Arguments);
    private static readonly Regex ListeningPattern = new(@"RTW3 Shipyard listening on (http://\S+)", RegexOptions.Compiled);
    private static readonly object StopLock = new();
    private static Process? serverProcess;

    public static async Task<int> Main(string[] args)
    {
        try { Console.OutputEncoding = Encoding.UTF8; } catch { }
        bool checkOnly = args.Any(arg => arg.Equals("--check", StringComparison.OrdinalIgnoreCase));
        string[] serverArgs = args.Where(arg => !arg.Equals("--check", StringComparison.OrdinalIgnoreCase)).ToArray();
        string toolkitRoot = FindToolkitRoot();
        ServerCommand? command = FindServerCommand(toolkitRoot);
        if (command is null)
        {
            Console.Error.WriteLine("RTW3 Shipyard server build was not found.");
            Console.Error.WriteLine("Build it first with: dotnet build Rtw3.Server/Rtw3.Server.csproj -c Release");
            return 1;
        }
        var startInfo = new ProcessStartInfo
        {
            FileName = command.FileName,
            WorkingDirectory = toolkitRoot,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (string arg in command.Arguments) startInfo.ArgumentList.Add(arg);
        foreach (string arg in serverArgs) startInfo.ArgumentList.Add(arg);
        var server = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
        serverProcess = server;
        var ready = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        string? listeningUrl = null;
        server.OutputDataReceived += (_, eventArgs) =>
        {
            if (eventArgs.Data is null) return;
            Console.WriteLine(eventArgs.Data);
            if (listeningUrl is not null) return;
            Match match = ListeningPattern.Match(eventArgs.Data);
            if (!match.Success) return;
            listeningUrl = match.Groups[1].Value;
            ready.TrySetResult(listeningUrl);
        };
        server.ErrorDataReceived += (_, eventArgs) =>
        {
            if (eventArgs.Data is not null) Console.Error.WriteLine(eventArgs.Data);
        };
        server.Exited += (_, _) =>
        {
            if (listeningUrl is null) ready.TrySetException(new InvalidOperationException("Server exited before reporting its listening URL."));
        };
        Console.CancelKeyPress += (_, eventArgs) => { eventArgs.Cancel = true; StopServer(); };
        AppDomain.CurrentDomain.ProcessExit += (_, _) => StopServer();
        if (!server.Start())
        {
            Console.Error.WriteLine("Could not start RTW3 Shipyard server.");
            return 1;
        }
        server.BeginOutputReadLine();
        server.BeginErrorReadLine();
        string url;
        try { url = await ready.Task.WaitAsync(TimeSpan.FromSeconds(30)); }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Could not determine the server URL: " + ex.Message);
            StopServer();
            return 1;
        }
        if (checkOnly)
        {
            StopServer();
            Console.WriteLine("Launcher check passed: " + url);
            return 0;
        }
        OpenBrave(url);
        Console.WriteLine("Press Q then Enter, or Ctrl+C, to stop the server.");
        _ = Task.Run(async () =>
        {
            while (true)
            {
                string? line = await Console.In.ReadLineAsync();
                if (line is null) return;
                string command = line.Trim();
                if (command.Equals("q", StringComparison.OrdinalIgnoreCase) || command.Equals("quit", StringComparison.OrdinalIgnoreCase) || command.Equals("exit", StringComparison.OrdinalIgnoreCase))
                {
                    StopServer();
                    return;
                }
            }
        });
        try { await server.WaitForExitAsync(); }
        catch (OperationCanceledException) { }
        return 0;

    }

    private static string FindToolkitRoot()
    {
        foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            var directory = new DirectoryInfo(start);
            while (directory is not null)
            {
                if (Directory.Exists(Path.Combine(directory.FullName, "Rtw3.Server")) && Directory.Exists(Path.Combine(directory.FullName, "public"))) return directory.FullName;
                directory = directory.Parent;
            }
        }
        return AppContext.BaseDirectory;
    }

    private static ServerCommand? FindServerCommand(string toolkitRoot)
    {
        foreach (string configuration in new[] { "Release", "Debug" })
        {
            string directory = Path.Combine(toolkitRoot, "Rtw3.Server", "bin", configuration, "net8.0");
            string exe = Path.Combine(directory, "Rtw3.Server.exe");
            if (File.Exists(exe)) return new ServerCommand(exe, Array.Empty<string>());
            string dll = Path.Combine(directory, "Rtw3.Server.dll");
            if (File.Exists(dll)) return new ServerCommand("dotnet", new[] { dll });
        }
        return null;
    }

    private static void OpenBrave(string url)
    {
        string? bravePath = FindBrave();
        if (bravePath is null)
        {
            Console.WriteLine("Brave was not found. Open " + url + " manually.");
            return;
        }
        try
        {
            var startInfo = new ProcessStartInfo { FileName = bravePath, UseShellExecute = false };
            startInfo.ArgumentList.Add("--new-tab");
            startInfo.ArgumentList.Add(url);
            Process.Start(startInfo);
            Console.WriteLine("Opened the Shipyard UI in a new Brave tab.");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Could not open Brave: " + ex.Message);
            Console.WriteLine("Open " + url + " manually.");
        }
    }

    private static string? FindBrave()
    {
        var candidates = new List<string?> { Environment.GetEnvironmentVariable("BRAVE_PATH") };
        foreach (Environment.SpecialFolder folder in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.LocalApplicationData })
        {
            string baseDirectory = Environment.GetFolderPath(folder);
            if (!string.IsNullOrWhiteSpace(baseDirectory)) candidates.Add(Path.Combine(baseDirectory, "BraveSoftware", "Brave-Browser", "Application", "brave.exe"));
        }
        candidates.Add(@"C:\Program Files\BraveSoftware\Brave-Browser\Application\brave.exe");
        candidates.Add(@"C:\Program Files (x86)\BraveSoftware\Brave-Browser\Application\brave.exe");
        foreach (string? candidate in candidates)
        {
            if (!string.IsNullOrWhiteSpace(candidate) && File.Exists(candidate)) return Path.GetFullPath(candidate);
        }
        string? pathVariable = Environment.GetEnvironmentVariable("PATH");
        if (!string.IsNullOrWhiteSpace(pathVariable))
        {
            foreach (string directory in pathVariable.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                string candidate = Path.Combine(directory.Trim(), "brave.exe");
                if (File.Exists(candidate)) return candidate;
            }
        }
        return null;
    }

    private static void StopServer()
    {
        lock (StopLock)
        {
            Process? process = serverProcess;
            if (process is null) return;
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { }
        }
    }
}
