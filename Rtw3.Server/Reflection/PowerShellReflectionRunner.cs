using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Rtw3.Server.Core;
namespace Rtw3.Server.Reflection;

public sealed class PowerShellReflectionRunner
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };
    private static readonly string PowerShellPath = ResolvePowerShellPath();

    private static string ResolvePowerShellPath()
    {
        string[] candidates =
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe"),
            Path.Combine(Environment.GetEnvironmentVariable("SystemRoot") ?? "", "System32", "WindowsPowerShell", "v1.0", "powershell.exe"),
            @"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe"
        };
        foreach (string candidate in candidates)
        {
            if (!string.IsNullOrWhiteSpace(candidate) && File.Exists(candidate)) return candidate;
        }
        return "powershell.exe";
    }
    private static string Quote(string value) => value.Replace("'", "''");
    private static string BuildCommand(string mode, string? payloadFile) =>
        "& {" + Environment.NewLine + ReflectScript.Text + Environment.NewLine + "} -Mode '" + Quote(mode) + "' -PayloadFile '" + Quote(payloadFile ?? "") + "'";
    private static async Task<T> RunAsync<T>(string mode, string? payloadFile) where T : class
    {
        var start = new ProcessStartInfo
        {
            FileName = PowerShellPath,
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Path.GetTempPath()
        };
        start.ArgumentList.Add("-NoProfile");
        start.ArgumentList.Add("-NonInteractive");
        start.ArgumentList.Add("-STA");
        start.ArgumentList.Add("-ExecutionPolicy");
        start.ArgumentList.Add("Bypass");
        start.ArgumentList.Add("-WindowStyle");
        start.ArgumentList.Add("Hidden");
        start.ArgumentList.Add("-Command");
        start.ArgumentList.Add(BuildCommand(mode, payloadFile));
        using var process = new Process { StartInfo = start };
        if (!process.Start()) throw new InvalidOperationException("Could not start PowerShell.");
        Task<string> stdoutTask = process.StandardOutput.ReadToEndAsync();
        Task<string> stderrTask = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            throw new TimeoutException("PowerShell reflection helper timed out.");
        }
        string stdout = await stdoutTask;
        string stderr = await stderrTask;
        string? last = stdout.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(line => line.Trim()).LastOrDefault(line => line.Length > 0);
        if (last is null) throw new InvalidOperationException("PowerShell helper returned no JSON. " + stderr);
        return JsonSerializer.Deserialize<T>(last, JsonOptions) ?? throw new InvalidOperationException("PowerShell helper returned an empty result.");
    }
    public async Task<ReadDesignerResult> ReadDesignerAsync()
    {
        try { return await RunAsync<ReadDesignerResult>("read", null); }
        catch (Exception ex) { return new ReadDesignerResult { Ok = false, Connected = false, Error = "Could not run the reflection helper: " + ex.Message }; }
    }
    public async Task<ApplyDesignerResult> ApplyDesignerAsync(ApplyPayload payload)
    {
        string directory = Path.Combine(Path.GetTempPath(), "rtw3-reflect-" + Guid.NewGuid().ToString("N"));
        string payloadFile = Path.Combine(directory, "payload.json");
        try
        {
            Directory.CreateDirectory(directory);
            await File.WriteAllTextAsync(payloadFile, JsonSerializer.Serialize(payload), new UTF8Encoding(false));
            return await RunAsync<ApplyDesignerResult>("apply", payloadFile);
        }
        catch (Exception ex) { return new ApplyDesignerResult { Ok = false, Error = "Could not run the reflection helper: " + ex.Message }; }
        finally { try { if (Directory.Exists(directory)) Directory.Delete(directory, true); } catch { } }
    }
    public static List<VerificationEntry> Verify(LiveDesign readback, ApplyPayload expected, bool aaAvailable)
    {
        var output = new List<VerificationEntry>();
        void Number(string field, double expectedValue, double? actualValue)
        {
            bool ok = actualValue.HasValue && double.IsFinite(actualValue.Value) && Math.Abs(actualValue.Value - expectedValue) < 1e-6;
            output.Add(new VerificationEntry { Field = field, Expected = expectedValue, Actual = actualValue, Ok = ok });
        }
        Number("Speed", expected.Speed, readback.Speed);
        foreach (var slot in Schema.ArmourSlots)
        {
            expected.Armour.TryGetValue(slot.Key, out double expectedValue);
            readback.Armour.TryGetValue(slot.Key, out double actualValue);
            Number(slot.Label, expectedValue, actualValue);
        }
        Number("Main calibre", expected.Guns.Main, readback.Guns.Main);
        Number("Secondary calibre", expected.Guns.Secondary, readback.Guns.Secondary);
        Number("Tertiary calibre", expected.Guns.Tertiary, readback.Guns.Tertiary);
        Number("Secondary count", expected.Guns.SecondaryCount, readback.Guns.SecondaryCount);
        Number("Tertiary count", expected.Guns.TertiaryCount, readback.Guns.TertiaryCount);
        if (aaAvailable)
        {
            if (readback.Aa.Light is not null) Number("Light AA (LAA)", expected.Aa.LAA, readback.Aa.Light);
            if (readback.Aa.Medium is not null) Number("Medium AA (MAA)", expected.Aa.MAA, readback.Aa.Medium);
        }
        if (!string.IsNullOrEmpty(expected.ClassName))
            output.Add(new VerificationEntry { Field = "Class name", Expected = expected.ClassName, Actual = readback.ClassName, Ok = expected.ClassName == readback.ClassName });
        return output;
    }
}
