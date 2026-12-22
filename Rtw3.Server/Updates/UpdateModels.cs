using System.Text.Json.Serialization;

namespace Rtw3.Server.Updates;

public sealed class UpdateAsset
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("size")] public long Size { get; set; }
    [JsonPropertyName("sha256")] public string? Sha256 { get; set; }
    [JsonPropertyName("downloadUrl")] public string DownloadUrl { get; set; } = "";
}

public sealed class UpdateCheckResult
{
    [JsonPropertyName("ok")] public bool Ok { get; set; }
    [JsonPropertyName("currentVersion")] public string CurrentVersion { get; set; } = "";
    [JsonPropertyName("latestVersion")] public string? LatestVersion { get; set; }
    [JsonPropertyName("updateAvailable")] public bool UpdateAvailable { get; set; }
    [JsonPropertyName("releaseName")] public string? ReleaseName { get; set; }
    [JsonPropertyName("releaseNotes")] public string? ReleaseNotes { get; set; }
    [JsonPropertyName("releaseUrl")] public string? ReleaseUrl { get; set; }
    [JsonPropertyName("publishedAt")] public string? PublishedAt { get; set; }
    [JsonPropertyName("assets")] public List<UpdateAsset> Assets { get; set; } = new();
    [JsonPropertyName("error")] public string? Error { get; set; }
    [JsonPropertyName("detail")] public string? Detail { get; set; }
}

public sealed class UpdateProgress
{
    [JsonPropertyName("phase")] public string Phase { get; set; } = "downloading";
    [JsonPropertyName("received")] public long Received { get; set; }
    [JsonPropertyName("total")] public long Total { get; set; }
}

public sealed class UpdateDownloadResult
{
    [JsonPropertyName("ok")] public bool Ok { get; set; }
    [JsonPropertyName("version")] public string? Version { get; set; }
    [JsonPropertyName("fileName")] public string? FileName { get; set; }
    [JsonPropertyName("savedTo")] public string? SavedTo { get; set; }
    [JsonPropertyName("size")] public long Size { get; set; }
    [JsonPropertyName("sha256")] public string? Sha256 { get; set; }
    [JsonPropertyName("verified")] public bool Verified { get; set; }
    [JsonPropertyName("error")] public string? Error { get; set; }
    [JsonPropertyName("detail")] public string? Detail { get; set; }
}

public sealed class UpdateInstallInput
{
    [JsonPropertyName("version")] public string? Version { get; set; }
}

public sealed class UpdateInstallResult
{
    [JsonPropertyName("ok")] public bool Ok { get; set; }
    [JsonPropertyName("version")] public string? Version { get; set; }
    [JsonPropertyName("installer")] public string? Installer { get; set; }
    [JsonPropertyName("error")] public string? Error { get; set; }
    [JsonPropertyName("detail")] public string? Detail { get; set; }
}
