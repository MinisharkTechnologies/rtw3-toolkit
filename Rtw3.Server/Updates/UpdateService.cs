using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Rtw3.Server.Core;

namespace Rtw3.Server.Updates;

/// <summary>
/// Checks the GitHub release feed for a newer version, downloads the official installer into a
/// per-user folder and launches it on request.
///
/// The user-facing flow (check -> compare semver -> confirm -> download -> install) is adapted
/// from DeepSeek Harness, https://github.com/deepseek-ai/deepseek-harness, MIT License,
/// Copyright (c) 2026 DeepSeek. See THIRD-PARTY-NOTICES.md.
/// </summary>
public sealed class UpdateService
{
    public const string DefaultFeedUrl = "https://api.github.com/repos/MinisharkTechnologies/rtw3-toolkit/releases/latest";
    public const string RepositoryUrl = "https://github.com/MinisharkTechnologies/rtw3-toolkit";
    public const string InstallerPrefix = "RTW3Shipyard-Setup-";
    private const string CheckFailedMessage = "Could not check for updates. Please try again later.";
    private const string CheckNetworkMessage = "Could not check for updates. Check your connection and try again.";
    private const string DownloadFailedMessage = "Could not download the update. Please try again.";
    private const string DownloadNetworkMessage = "Could not download the update. Check your connection and try again.";
    private static readonly Regex SafeInstallerName = new("^RTW3Shipyard-Setup-[0-9A-Za-z._-]+\\.exe$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    private static readonly Regex SafeVersionText = new("^[0-9]+(\\.[0-9]+){0,3}(-[0-9A-Za-z.-]+)?$", RegexOptions.CultureInvariant);
    private static readonly JsonSerializerOptions ReleaseJsonOptions = new() { PropertyNameCaseInsensitive = true };
    private readonly HttpClient http;
    private readonly string feedUrl;
    private readonly string currentVersion;
    private readonly string downloadDirectory;
    private readonly SemaphoreSlim gate = new(1, 1);

    public UpdateService(HttpClient http, string feedUrl, string currentVersion, string downloadDirectory)
    {
        this.http = http;
        this.feedUrl = feedUrl;
        this.currentVersion = currentVersion;
        this.downloadDirectory = downloadDirectory;
    }

    public string FeedUrl => feedUrl;
    public string CurrentVersion => currentVersion;
    public static string DefaultDownloadDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RTW3 Shipyard", "Updates");

    public static HttpClient CreateHttpClient()
    {
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = true,
            MaxAutomaticRedirections = 5,
            AutomaticDecompression = DecompressionMethods.All,
            ConnectTimeout = TimeSpan.FromSeconds(10)
        };
        return new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(5) };
    }

    private sealed class GitHubRelease
    {
        [JsonPropertyName("tag_name")] public string? TagName { get; set; }
        [JsonPropertyName("name")] public string? Name { get; set; }
        [JsonPropertyName("html_url")] public string? HtmlUrl { get; set; }
        [JsonPropertyName("body")] public string? Body { get; set; }
        [JsonPropertyName("published_at")] public string? PublishedAt { get; set; }
        [JsonPropertyName("draft")] public bool Draft { get; set; }
        [JsonPropertyName("prerelease")] public bool Prerelease { get; set; }
        [JsonPropertyName("assets")] public List<GitHubAsset>? Assets { get; set; }
    }

    private sealed class GitHubAsset
    {
        [JsonPropertyName("name")] public string? Name { get; set; }
        [JsonPropertyName("size")] public long Size { get; set; }
        [JsonPropertyName("browser_download_url")] public string? BrowserDownloadUrl { get; set; }
        [JsonPropertyName("digest")] public string? Digest { get; set; }
    }

    public async Task<UpdateCheckResult> CheckAsync(CancellationToken cancellationToken = default)
    {
        var result = new UpdateCheckResult { CurrentVersion = currentVersion };
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(12));
            using var request = new HttpRequestMessage(HttpMethod.Get, feedUrl);
            request.Headers.UserAgent.ParseAdd($"RTW3-Shipyard/{currentVersion}");
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            using HttpResponseMessage response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                result.Error = CheckFailedMessage;
                result.Detail = $"The update feed answered HTTP {(int)response.StatusCode} ({response.ReasonPhrase}).";
                return result;
            }
            await using Stream body = await response.Content.ReadAsStreamAsync(timeout.Token);
            GitHubRelease? release = await JsonSerializer.DeserializeAsync<GitHubRelease>(body, ReleaseJsonOptions, timeout.Token);
            if (release is null || release.Draft || release.Prerelease)
            {
                result.Error = CheckFailedMessage;
                result.Detail = "The update feed did not return a published release.";
                return result;
            }
            if (!SemanticVersion.TryParse(release.TagName, out SemanticVersion? latest) || latest is null)
            {
                result.Error = CheckFailedMessage;
                result.Detail = "The update feed returned an invalid version tag.";
                return result;
            }
            result.Ok = true;
            result.LatestVersion = latest.ToString();
            result.UpdateAvailable = SemanticVersion.IsNewer(result.LatestVersion, currentVersion);
            result.ReleaseName = release.Name;
            result.ReleaseNotes = release.Body;
            result.ReleaseUrl = release.HtmlUrl;
            result.PublishedAt = release.PublishedAt;
            result.Assets = (release.Assets ?? new List<GitHubAsset>())
                .Where(asset => !string.IsNullOrWhiteSpace(asset.Name) && !string.IsNullOrWhiteSpace(asset.BrowserDownloadUrl))
                .Select(asset => new UpdateAsset
                {
                    Name = asset.Name!,
                    Size = asset.Size,
                    Sha256 = ParseDigest(asset.Digest),
                    DownloadUrl = asset.BrowserDownloadUrl!
                }).ToList();
            return result;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            result.Error = CheckNetworkMessage;
            result.Detail = "The update feed request timed out.";
            return result;
        }
        catch (HttpRequestException ex)
        {
            result.Error = CheckNetworkMessage;
            result.Detail = ex.Message;
            return result;
        }
        catch (JsonException ex)
        {
            result.Error = CheckFailedMessage;
            result.Detail = ex.Message;
            return result;
        }
        catch (Exception ex)
        {
            result.Error = CheckFailedMessage;
            result.Detail = ex.Message;
            return result;
        }
    }

    private static string? ParseDigest(string? digest)
    {
        if (string.IsNullOrWhiteSpace(digest)) return null;
        const string prefix = "sha256:";
        if (!digest.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;
        string hex = digest[prefix.Length..].Trim();
        return hex.Length == 64 && hex.All(char.IsAsciiHexDigit) ? hex.ToLowerInvariant() : null;
    }

    private static UpdateAsset? SelectInstaller(UpdateCheckResult check) =>
        check.Assets.FirstOrDefault(asset => asset.Name.StartsWith(InstallerPrefix, StringComparison.OrdinalIgnoreCase) && asset.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        ?? check.Assets.FirstOrDefault(asset => asset.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase));

    private static bool IsTrustedDownloadUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)) return false;
        if (uri.Scheme != Uri.UriSchemeHttps) return false;
        if (!string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase)) return false;
        return uri.AbsolutePath.StartsWith("/MinisharkTechnologies/rtw3-toolkit/releases/download/", StringComparison.Ordinal);
    }

    public async Task<UpdateDownloadResult> DownloadAsync(Func<UpdateProgress, Task>? progress = null, CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken);
        string? partPath = null;
        try
        {
            UpdateCheckResult check = await CheckAsync(cancellationToken);
            if (!check.Ok)
            {
                return new UpdateDownloadResult { Error = check.Error, Detail = check.Detail };
            }
            if (!check.UpdateAvailable || check.LatestVersion is null)
            {
                return new UpdateDownloadResult { Ok = false, Version = check.LatestVersion, Error = "You're up to date!", Detail = "There is no newer release to download." };
            }
            UpdateAsset? asset = SelectInstaller(check);
            if (asset is null)
            {
                return new UpdateDownloadResult { Ok = false, Version = check.LatestVersion, Error = DownloadFailedMessage, Detail = "The latest release has no installer (.exe) asset." };
            }
            if (!SafeInstallerName.IsMatch(asset.Name))
            {
                return new UpdateDownloadResult { Ok = false, Version = check.LatestVersion, Error = DownloadFailedMessage, Detail = $"The installer asset name was not recognised: {asset.Name}" };
            }
            if (!IsTrustedDownloadUrl(asset.DownloadUrl))
            {
                return new UpdateDownloadResult { Ok = false, Version = check.LatestVersion, Error = DownloadFailedMessage, Detail = "The installer download address was not a GitHub release asset of this repository." };
            }
            Directory.CreateDirectory(downloadDirectory);
            string finalPath = Path.Combine(downloadDirectory, asset.Name);
            partPath = finalPath + ".part";
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromMinutes(5));
            using var request = new HttpRequestMessage(HttpMethod.Get, asset.DownloadUrl);
            request.Headers.UserAgent.ParseAdd($"RTW3-Shipyard/{currentVersion}");
            using HttpResponseMessage response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                return new UpdateDownloadResult { Ok = false, Version = check.LatestVersion, Error = DownloadFailedMessage, Detail = $"The installer download answered HTTP {(int)response.StatusCode} ({response.ReasonPhrase})." };
            }
            long total = response.Content.Headers.ContentLength ?? asset.Size;
            long received = 0;
            string sha256;
            using (IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            {
                await using Stream source = await response.Content.ReadAsStreamAsync(timeout.Token);
                await using (var target = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
                {
                    byte[] buffer = new byte[81920];
                    int read;
                    while ((read = await source.ReadAsync(buffer, timeout.Token)) > 0)
                    {
                        await target.WriteAsync(buffer.AsMemory(0, read), timeout.Token);
                        hash.AppendData(buffer, 0, read);
                        received += read;
                        if (progress is not null) await progress(new UpdateProgress { Phase = "downloading", Received = received, Total = total });
                    }
                }
                sha256 = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
            }
            if (progress is not null) await progress(new UpdateProgress { Phase = "verifying", Received = received, Total = total });
            if (asset.Sha256 is not null && !string.Equals(asset.Sha256, sha256, StringComparison.OrdinalIgnoreCase))
            {
                try { File.Delete(partPath); } catch { }
                partPath = null;
                return new UpdateDownloadResult { Ok = false, Version = check.LatestVersion, Error = "The downloaded update failed its SHA-256 integrity check and was discarded.", Detail = $"Expected {asset.Sha256}, got {sha256}." };
            }
            File.Move(partPath, finalPath, overwrite: true);
            partPath = null;
            return new UpdateDownloadResult { Ok = true, Version = check.LatestVersion, FileName = asset.Name, SavedTo = finalPath, Size = received, Sha256 = sha256, Verified = asset.Sha256 is not null };
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new UpdateDownloadResult { Ok = false, Error = DownloadNetworkMessage, Detail = "The update download timed out." };
        }
        catch (HttpRequestException ex)
        {
            return new UpdateDownloadResult { Ok = false, Error = DownloadNetworkMessage, Detail = ex.Message };
        }
        catch (Exception ex)
        {
            return new UpdateDownloadResult { Ok = false, Error = DownloadFailedMessage, Detail = ex.Message };
        }
        finally
        {
            if (partPath is not null) { try { if (File.Exists(partPath)) File.Delete(partPath); } catch { } }
            gate.Release();
        }
    }

    private string? FindInstaller(string version)
    {
        if (!Directory.Exists(downloadDirectory)) return null;
        string exact = Path.Combine(downloadDirectory, InstallerPrefix + version + ".exe");
        if (File.Exists(exact)) return exact;
        foreach (string file in Directory.GetFiles(downloadDirectory, InstallerPrefix + "*.exe"))
        {
            string name = Path.GetFileName(file);
            if (!SafeInstallerName.IsMatch(name)) continue;
            if (name.Contains("-" + version + ".exe", StringComparison.OrdinalIgnoreCase)) return file;
        }
        return null;
    }

    public UpdateInstallResult Install(string? version)
    {
        string value = (version ?? "").Trim();
        if (value.Length == 0 || !SafeVersionText.IsMatch(value) || !SemanticVersion.TryParse(value, out _))
        {
            return new UpdateInstallResult { Ok = false, Error = "Invalid version.", Detail = "The installer version was missing or not a version number." };
        }
        string? installer = FindInstaller(value);
        if (installer is null)
        {
            return new UpdateInstallResult { Ok = false, Version = value, Error = "The update has not been downloaded yet.", Detail = "Download the update before running its installer." };
        }
        try
        {
            Process.Start(new ProcessStartInfo(installer) { UseShellExecute = true });
            return new UpdateInstallResult { Ok = true, Version = value, Installer = installer };
        }
        catch (Exception ex)
        {
            return new UpdateInstallResult { Ok = false, Version = value, Error = "Could not start the installer.", Detail = ex.Message };
        }
    }
}
