using System.Reflection;

namespace Rtw3.Server.Core;

/// <summary>Product identity shared by the UI, API and update checker.</summary>
public static class AppInfo
{
    public const string ProductName = "RTW3 Shipyard";
    public static string Version { get; } = ResolveVersion();

    private static string ResolveVersion()
    {
        Assembly assembly = typeof(AppInfo).Assembly;
        string? informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(informational))
        {
            int plus = informational.IndexOf('+');
            string trimmed = (plus >= 0 ? informational[..plus] : informational).Trim();
            if (trimmed.Length > 0) return trimmed;
        }
        Version? version = assembly.GetName().Version;
        if (version is null) return "0.0.0";
        return version.Revision > 0
            ? $"{version.Major}.{version.Minor}.{version.Build}.{version.Revision}"
            : $"{version.Major}.{version.Minor}.{version.Build}";
    }
}
