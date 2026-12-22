using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Rtw3.Server.Core;
using Rtw3.Server.Updates;
int passed = 0;
void Check(string name, Action action)
{
    try { action(); passed++; Console.WriteLine("PASS " + name); }
    catch (Exception ex) { Environment.ExitCode = 1; Console.WriteLine("FAIL " + name + ": " + ex.Message); }
}
void True(bool condition, string message) { if (!condition) throw new Exception(message); }
void Equal<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"expected {expected}, got {actual}"); }
void Near(double expected, double actual) { if (Math.Abs(expected - actual) > 1e-6) throw new Exception($"expected {expected}, got {actual}"); }
Check("quantiser: speed 27.5 -> 28", () =>
 {
     var q = Quantise.Value(27.5, new QuantSpec(1, 0, 40));
     Equal(28.0, q.Realised); Near(0.5, q.Delta); True(!q.Clamped, "unexpected clamp");
 });
Check("quantiser: armour 1.37 -> 1.5", () =>
 {
     var q = Quantise.Value(1.37, new QuantSpec(0.5, 0, 20));
     Equal(1.5, q.Realised); Near(0.13, q.Delta);
 });
Check("quantiser: calibre 4.7 -> 5", () => Equal(5.0, Quantise.Value(4.7, new QuantSpec(1, 2, 20)).Realised));
Check("quantiser: up / down / clamp", () =>
 {
     Equal(28.0, Quantise.Value(27.1, new QuantSpec(1, 0, 40), QuantMode.Up).Realised);
     Equal(27.0, Quantise.Value(27.9, new QuantSpec(1, 0, 40), QuantMode.Down).Realised);
     var q = Quantise.Value(41, new QuantSpec(1, 0, 40));
     Equal(40.0, q.Realised); True(q.Clamped, "expected clamp");
 });
Check("quantiser: half-down tie policy", () =>
 {
     var spec = new QuantSpec(1, 2, 20);
     Equal(13.0, Quantise.Value(13.5, spec, QuantMode.Nearest, QuantTie.HalfDown).Realised);
     Equal(4.0, Quantise.Value(4.5, spec, QuantMode.Nearest, QuantTie.HalfDown).Realised);
     Equal(2.0, Quantise.Value(2.5, spec, QuantMode.Nearest, QuantTie.HalfDown).Realised);
     Equal(13.0, Quantise.Value(13.49, spec, QuantMode.Nearest, QuantTie.HalfDown).Realised);
     Equal(14.0, Quantise.Value(13.51, spec, QuantMode.Nearest, QuantTie.HalfDown).Realised);
 });
Check("resolver: Nearest calibre .5 ties round down", () =>
 {
     var resolved = ShipResolver.Resolve(new ResolveInput
     {
         Mode = "nearest",
         Speed = 18,
         Armour = Schema.ArmourSlots.ToDictionary(slot => slot.Key, _ => (double?)0),
         Guns = new GunsInput { Main = 13.5, Secondary = 4.5, Tertiary = 3.5, SecondaryCount = 0, TertiaryCount = 0 },
         Aa = new()
     });
     True(resolved.Ok, string.Join(" | ", resolved.Errors));
     Equal(13.0, resolved.Values!.Guns.Main);
     Equal(4.0, resolved.Values.Guns.Secondary);
     Equal(3.0, resolved.Values.Guns.Tertiary);
 });
Check("AA: light and medium batteries", () =>
 {
     var result = AaCompiler.Compile(new[]
     {
        new AaCalibreInput { Mm = 25, Groups = new() { new AaGroupInput { Mounts = 52, Barrels = 3 }, new AaGroupInput { Mounts = 6, Barrels = 1 } } },
        new AaCalibreInput { Mm = 13, Groups = new() { new AaGroupInput { Mounts = 2, Barrels = 2 } } },
        new AaCalibreInput { Mm = 40, Groups = new() { new AaGroupInput { Mounts = 12, Barrels = 2 } } },
        new AaCalibreInput { Mm = 28, Groups = new() { new AaGroupInput { Mounts = 4, Barrels = 1 } } }
    });
     True(result.Ok, string.Join(" | ", result.Errors)); Equal(166.0, result.LAA); Equal(28.0, result.MAA);
 });
Check("AA: band split", () =>
 {
     Equal("light", AaCompiler.AaBand(12)); Equal("light", AaCompiler.AaBand(26));
     Equal("medium", AaCompiler.AaBand(27)); Equal("medium", AaCompiler.AaBand(40));
     Equal<string?>(null, AaCompiler.AaBand(11)); Equal<string?>(null, AaCompiler.AaBand(41)); Equal<string?>(null, AaCompiler.AaBand(25.5));
 });
Check("AA: duplicate calibre refused", () =>
 {
     var result = AaCompiler.Compile(new[] { new AaCalibreInput { Mm = 25, Groups = new() { new AaGroupInput { Mounts = 1, Barrels = 1 } } }, new AaCalibreInput { Mm = 25, Groups = new() { new AaGroupInput { Mounts = 2, Barrels = 1 } } } });
     True(!result.Ok && result.Errors.Any(error => error.Contains("already declared")), "duplicate was accepted");
 });
Check("AA: 127 mm outside contract", () =>
 {
     var result = AaCompiler.Compile(new[] { new AaCalibreInput { Mm = 127, Groups = new() { new AaGroupInput { Mounts = 12, Barrels = 2 } } } });
     True(!result.Ok && result.Errors.Any(error => error.Contains("Secondary or Tertiary")), "wrong error");
 });
Check("AA: spinner limit enforced", () =>
 {
     var result = AaCompiler.Compile(new[] { new AaCalibreInput { Mm = 20, Groups = new() { new AaGroupInput { Mounts = 251, Barrels = 4 } } } });
     True(!result.Ok && result.Errors.Any(error => error.Contains("1000")), "limit was not enforced");
 });
string? FindGameFixture()
{
    string? explicitDir = Environment.GetEnvironmentVariable("RTW3_GAME_DIR");
    var candidates = new List<string>();
    if (!string.IsNullOrWhiteSpace(explicitDir)) candidates.Add(Path.Combine(explicitDir, "Data", "IDes", "B3A0.tdf"));
    foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
    {
        var directory = new DirectoryInfo(start);
        while (directory is not null)
        {
            candidates.Add(Path.Combine(directory.FullName, "Data", "IDes", "B3A0.tdf"));
            candidates.Add(Path.Combine(directory.FullName, "Rule The Waves III", "Data", "IDes", "B3A0.tdf"));
            directory = directory.Parent;
        }
    }
    foreach (string candidate in candidates) if (File.Exists(candidate)) return Path.GetFullPath(candidate);
    return null;
}
string? gameFile = FindGameFixture();
string crlf = ((char)13).ToString() + ((char)10).ToString();
if (gameFile is not null)
{
    Check("TDF: patch B3A0 and round-trip", () =>
    {
        string raw = File.ReadAllText(gameFile, System.Text.Encoding.Latin1);
        var result = DesignCompiler.Compile(new CompileInput
        {
            BaseFile = "B3A0.tdf",
            BaseText = raw,
            Mode = "nearest",
            ClassName = "Test Ship",
            Speed = 27.5,
            Armour = new() { ["B"] = 13.37, ["BE"] = 4, ["BU"] = 3, ["D"] = 2.5, ["DE"] = 1, ["CT"] = 12.5, ["T"] = 12.5, ["TT"] = 3, ["SEC"] = 6 },
            Guns = new GunsInput { Main = 14.7, Secondary = 4.7, Tertiary = 3, SecondaryCount = 14, TertiaryCount = 8 },
            Aa = new() { new AaCalibreInput { Mm = 25, Groups = new() { new AaGroupInput { Mounts = 52, Barrels = 3 }, new AaGroupInput { Mounts = 6, Barrels = 1 } } }, new AaCalibreInput { Mm = 40, Groups = new() { new AaGroupInput { Mounts = 10, Barrels = 2 } } } }
        });
        True(result.Ok, string.Join(" | ", result.Errors));
        var design = Tdf.ParseDesign(result.Tdf!);
        Equal("Test Ship", design["Data"]["Name"]); Equal("28", design["Data"]["Speed"]); Equal("28", design["Data"]["DesignSpeed"]);
        Equal("162", design["Data"]["LAA"]); Equal("20", design["Data"]["MAA"]); Equal("27", design["Armor"]["B"]);
        Equal("15", design["Guns"]["Main"]); Equal("5", design["Guns"]["Secondary"]); Equal("14", design["Guns"]["SecNo"]); Equal("8", design["Guns"]["TerNo"]);
        Equal("Test Ship.tdf", result.FileName); True(result.Changes.Any(change => change.Key == "B" && change.From == "25" && change.To == "27"), "missing armour change");
        Equal("29000", design["Data"]["Displacement"]); Equal("3", design["Turret0"]["Guns"]); True(result.Tdf!.Contains(crlf), "CRLF not preserved");
    });
    Check("TDF: decimal precision and range validation", () =>
    {
        string raw = File.ReadAllText(gameFile, System.Text.Encoding.Latin1);
        var result = DesignCompiler.Compile(new CompileInput
        {
            BaseFile = "B3A0.tdf",
            BaseText = raw,
            Speed = 27.55,
            Armour = new() { ["B"] = 13.375, ["BE"] = 4, ["BU"] = 3, ["D"] = 2.5, ["DE"] = 1, ["CT"] = 12.5, ["T"] = 12.5, ["TT"] = 3, ["SEC"] = 6 },
            Guns = new GunsInput { Main = 14.7, Secondary = 4.7, Tertiary = 3, SecondaryCount = 14, TertiaryCount = 8 },
            Aa = new()
        });
        True(!result.Ok && result.Errors.Any(error => error.Contains("at most 1 decimal")), "speed precision was not rejected");
        True(result.Errors.Any(error => error.Contains("at most 2 decimal")), "armour precision was not rejected");
    });
}
Check("TDF document: preserves BOM and CRLF", () =>
 {
     string raw = Tdf.BomFeff + "[Data]" + crlf + "Speed=18" + crlf;
     var document = new Tdf.TdfDocument(raw);
     document.Set("Data", "Speed", "21");
     Equal(Tdf.BomFeff + "[Data]" + crlf + "Speed=21" + crlf, document.ToString());
 });
// ---------- security, static assets and update checker --------------------

string FindToolkitRoot()
{
    foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
    {
        var directory = new DirectoryInfo(start);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "public", "index.html"))) return directory.FullName;
            directory = directory.Parent;
        }
    }
    return Directory.GetCurrentDirectory();
}

const string InstallerUrl = "https://github.com/MinisharkTechnologies/rtw3-toolkit/releases/download/v9.9.9/RTW3Shipyard-Setup-9.9.9.exe";
string ReleaseJson(string tag, string? assetName = null, string? digest = null, string downloadUrl = InstallerUrl)
{
    var payload = new Dictionary<string, object?>
    {
        ["tag_name"] = tag,
        ["name"] = "RTW3 Shipyard " + tag,
        ["html_url"] = "https://github.com/MinisharkTechnologies/rtw3-toolkit/releases/tag/" + tag,
        ["body"] = "## What changed" + (char)10 + "- Test release.",
        ["published_at"] = "2026-12-20T10:55:49Z",
        ["draft"] = false,
        ["prerelease"] = false,
        ["assets"] = new[]
        {
            new Dictionary<string, object?>
            {
                ["name"] = assetName ?? "RTW3Shipyard-Setup-9.9.9.exe",
                ["size"] = 1234,
                ["browser_download_url"] = downloadUrl,
                ["digest"] = digest
            }
        }
    };
    return JsonSerializer.Serialize(payload);
}
HttpResponseMessage JsonResponse(string json, HttpStatusCode status = HttpStatusCode.OK) =>
    new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
string TempDir(string prefix) => Path.Combine(Path.GetTempPath(), prefix + "-" + Guid.NewGuid().ToString("N"));
void CleanupDir(string dir) { try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { } }

Check("semver: parse and precedence", () =>
 {
     True(SemanticVersion.TryParse("v0.2.0", out SemanticVersion? parsed) && parsed!.ToString() == "0.2.0", "v0.2.0 should parse");
     True(SemanticVersion.IsNewer("0.3.0", "0.2.0"), "0.3.0 > 0.2.0");
     True(SemanticVersion.IsNewer("v0.10.0", "0.9.9"), "0.10.0 > 0.9.9");
     True(!SemanticVersion.IsNewer("0.2.0", "0.2.0"), "equal is not newer");
     True(!SemanticVersion.IsNewer("0.2.0", "0.3.0"), "older is not newer");
     True(SemanticVersion.IsNewer("0.2.0", "0.2.0-rc.2"), "release > prerelease");
     True(SemanticVersion.IsNewer("0.2.0-rc.10", "0.2.0-rc.2"), "numeric prerelease identifiers compare numerically");
     True(SemanticVersion.IsNewer("0.2.0-beta", "0.2.0-alpha"), "alphanumeric prerelease identifiers compare ordinally");
     True(!SemanticVersion.TryParse("not-a-version", out _), "garbage should be rejected");
     True(!SemanticVersion.TryParse("01.2.3", out _), "leading zeros should be rejected");
 });

Check("update: newer release is reported as available", () =>
 {
     string hex = new string('a', 64);
     string dir = TempDir("rtw3-update-check");
     var handler = new StubHttpHandler(_ => JsonResponse(ReleaseJson("v9.9.9", digest: "sha256:" + hex)));
     var service = new UpdateService(new HttpClient(handler), "https://feed.test/latest", "0.2.0", dir);
     var result = service.CheckAsync().GetAwaiter().GetResult();
     CleanupDir(dir);
     True(result.Ok, result.Detail ?? "check failed");
     Equal("0.2.0", result.CurrentVersion);
     Equal("9.9.9", result.LatestVersion ?? "");
     True(result.UpdateAvailable, "expected updateAvailable");
     Equal(1, result.Assets.Count);
     Equal(hex, result.Assets[0].Sha256 ?? "");
     Equal("https://feed.test/latest", handler.Requests.FirstOrDefault() ?? "");
 });

Check("update: same or older release means up to date", () =>
 {
     foreach (string tag in new[] { "v0.2.0", "v0.1.0" })
     {
         var handler = new StubHttpHandler(_ => JsonResponse(ReleaseJson(tag)));
         var service = new UpdateService(new HttpClient(handler), "https://feed.test/latest", "0.2.0", TempDir("rtw3-update-none"));
         var result = service.CheckAsync().GetAwaiter().GetResult();
         True(result.Ok, result.Detail ?? "check failed");
         True(!result.UpdateAvailable, tag + " should not be newer than 0.2.0");
     }
 });

Check("update: invalid feed tag is rejected", () =>
 {
     var handler = new StubHttpHandler(_ => JsonResponse(ReleaseJson("not-a-version")));
     var service = new UpdateService(new HttpClient(handler), "https://feed.test/latest", "0.2.0", TempDir("rtw3-update-bad"));
     var result = service.CheckAsync().GetAwaiter().GetResult();
     True(!result.Ok, "invalid tag should fail");
     True((result.Error ?? "").Contains("Could not check for updates"), "expected friendly error");
 });

Check("update: HTTP failure is reported", () =>
 {
     var handler = new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
     var service = new UpdateService(new HttpClient(handler), "https://feed.test/latest", "0.2.0", TempDir("rtw3-update-http"));
     var result = service.CheckAsync().GetAwaiter().GetResult();
     True(!result.Ok, "503 should fail");
     True((result.Detail ?? "").Contains("503"), "detail should include the status code");
 });

Check("update: download verifies SHA-256 and saves installer", () =>
 {
     string dir = TempDir("rtw3-update-dl");
     const string body = "MZ fake installer";
     string hex = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(body))).ToLowerInvariant();
     var handler = new StubHttpHandler(req => req.RequestUri!.ToString() == "https://feed.test/latest"
         ? JsonResponse(ReleaseJson("v9.9.9", digest: "sha256:" + hex))
         : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes(body)) });
     var service = new UpdateService(new HttpClient(handler), "https://feed.test/latest", "0.2.0", dir);
     var phases = new List<string>();
     var result = service.DownloadAsync(progress => { phases.Add(progress.Phase); return Task.CompletedTask; }).GetAwaiter().GetResult();
     True(result.Ok, (result.Error ?? "download failed") + " " + result.Detail);
     Equal("9.9.9", result.Version ?? "");
     True(result.Verified, "digest was supplied so the download should be verified");
     Equal(hex, result.Sha256 ?? "");
     True(phases.Contains("downloading") && phases.Contains("verifying"), "expected progress phases");
     string saved = Path.Combine(dir, "RTW3Shipyard-Setup-9.9.9.exe");
     True(File.Exists(saved), "installer should be saved");
     Equal(body, File.ReadAllText(saved));
     True(!File.Exists(saved + ".part"), "temporary .part file should be gone");
     CleanupDir(dir);
 });

Check("update: checksum mismatch is discarded", () =>
 {
     string dir = TempDir("rtw3-update-mismatch");
     const string body = "MZ fake installer";
     var handler = new StubHttpHandler(req => req.RequestUri!.ToString() == "https://feed.test/latest"
         ? JsonResponse(ReleaseJson("v9.9.9", digest: "sha256:" + new string('0', 64)))
         : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes(body)) });
     var service = new UpdateService(new HttpClient(handler), "https://feed.test/latest", "0.2.0", dir);
     var result = service.DownloadAsync().GetAwaiter().GetResult();
     True(!result.Ok, "mismatched checksum should fail");
     True((result.Error ?? "").Contains("SHA-256"), "expected checksum error, got: " + result.Error);
     Equal(0, Directory.Exists(dir) ? Directory.GetFiles(dir).Length : 0);
     CleanupDir(dir);
 });

Check("update: download refuses a non-GitHub installer URL", () =>
 {
     string dir = TempDir("rtw3-update-url");
     var handler = new StubHttpHandler(_ => JsonResponse(ReleaseJson("v9.9.9", downloadUrl: "https://evil.example/RTW3Shipyard-Setup-9.9.9.exe")));
     var service = new UpdateService(new HttpClient(handler), "https://feed.test/latest", "0.2.0", dir);
     var result = service.DownloadAsync().GetAwaiter().GetResult();
     True(!result.Ok, "untrusted download URL should fail");
     Equal(0, Directory.Exists(dir) ? Directory.GetFiles(dir).Length : 0);
     CleanupDir(dir);
 });

Check("resolver: class name is capped at 1024 characters and refuses control characters", () =>
 {
     ResolveInput Make(string name) => new()
     {
         Mode = "nearest",
         ClassName = name,
         Speed = 18,
         Armour = Schema.ArmourSlots.ToDictionary(slot => slot.Key, _ => (double?)0),
         Guns = new GunsInput { Main = 12, Secondary = 6, Tertiary = 3, SecondaryCount = 0, TertiaryCount = 0 },
         Aa = new()
     };
     True(ShipResolver.Resolve(Make(new string('A', 1024))).Ok, "1024 characters should be accepted");
     var over = ShipResolver.Resolve(Make(new string('A', 1025)));
     True(!over.Ok && over.Errors.Any(error => error.Contains("at most 1024 characters")), "1025 characters should be rejected");
     var control = ShipResolver.Resolve(Make("Line" + (char)10 + "Break"));
     True(!control.Ok && control.Errors.Any(error => error.Contains("control characters")), "line breaks should be rejected");
 });

Check("save: file name sanitisation cannot escape the out directory", () =>
 {
     Equal("design", DesignCompiler.SanitizeFileBase(".."));
     Equal("_", DesignCompiler.SanitizeFileBase("..\\.."));
     Equal("design", DesignCompiler.SanitizeFileBase("   "));
     foreach (string hostile in new[] { "..\\..\\Windows\\System32\\evil", "../../etc/passwd", "C:\\Windows\\evil", "con:stream" })
     {
         string cleaned = DesignCompiler.SanitizeFileBase(hostile);
         True(!cleaned.Contains('/') && !cleaned.Contains('\\') && !cleaned.Contains(':'), "separator survived in: " + cleaned);
         True(cleaned != "." && cleaned != "..", "dot segment survived");
         True(cleaned.Length <= 48, "length cap lost");
     }
 });

Check("repo: no folder named wwwroot", () =>
 {
     string root = FindToolkitRoot();
     var offenders = Directory.GetDirectories(root, "wwwroot", SearchOption.AllDirectories);
     True(offenders.Length == 0, "found wwwroot folder(s): " + string.Join(", ", offenders));
 });

Check("http: RTW3_URL only accepts loopback addresses", () =>
 {
     string? previous = Environment.GetEnvironmentVariable("RTW3_URL");
     try
     {
         foreach (string refused in new[] { "http://0.0.0.0:5713", "http://*:5713", "http://+:5713", "http://192.168.1.10:5713", "http://[::]:5713", "not a url" })
         {
             Environment.SetEnvironmentVariable("RTW3_URL", refused);
             bool rejected = false;
             try { Rtw3.Server.Program.BuildApp(Array.Empty<string>()); }
             catch (InvalidOperationException) { rejected = true; }
             True(rejected, "RTW3_URL=" + refused + " should be refused");
         }
         Environment.SetEnvironmentVariable("RTW3_URL", "http://127.0.0.1:0");
         var loopbackApp = Rtw3.Server.Program.BuildApp(Array.Empty<string>());
         True(loopbackApp is not null, "a loopback RTW3_URL should be accepted");
         Environment.SetEnvironmentVariable("RTW3_URL", "http://localhost:0;http://[::1]:0");
         var multiApp = Rtw3.Server.Program.BuildApp(Array.Empty<string>());
         True(multiApp is not null, "a semicolon list of loopback URLs should be accepted");
     }
     finally { Environment.SetEnvironmentVariable("RTW3_URL", previous); }
 });

string testDownloadDir = TempDir("rtw3-update-http");
const string httpInstallerBody = "MZ http installer";
string httpInstallerSha = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(httpInstallerBody))).ToLowerInvariant();
var httpStub = new StubHttpHandler(req => req.RequestUri!.ToString() == "https://feed.test/latest"
    ? JsonResponse(ReleaseJson("v9.9.9", digest: "sha256:" + httpInstallerSha))
    : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes(httpInstallerBody)) });
var testUpdates = new UpdateService(new HttpClient(httpStub), "https://feed.test/latest", "0.2.0", testDownloadDir);
WebApplication testApp = Rtw3.Server.Program.StartHostedAsync(Array.Empty<string>(), testUpdates).GetAwaiter().GetResult();
string testBase = Rtw3.Server.Program.ListeningUrl(testApp);
var testHttp = new HttpClient { BaseAddress = new Uri(testBase) };
const string ValidBody = "{\"mode\":\"nearest\",\"className\":\"Test\",\"speed\":18,\"armour\":{\"B\":0,\"BE\":0,\"BU\":0,\"D\":0,\"DE\":0,\"CT\":0,\"T\":0,\"TT\":0,\"SEC\":0},\"guns\":{\"main\":12,\"secondary\":6,\"tertiary\":3,\"secondaryCount\":0,\"tertiaryCount\":0},\"aa\":[]}";

Check("http: static assets come from embedded resources and traversal paths 404", () =>
 {
     var home = testHttp.GetAsync("/").GetAwaiter().GetResult();
     Equal(HttpStatusCode.OK, home.StatusCode);
     string homeText = home.Content.ReadAsStringAsync().GetAwaiter().GetResult();
     True(homeText.Contains("maxlength=\"1024\""), "index.html should carry maxlength 1024");
     True(homeText.Contains("updateBtn"), "index.html should carry the update button");
     True(homeText.Contains("aboutBtn"), "index.html should carry the About button");
     True(home.Headers.TryGetValues("Content-Security-Policy", out var csp) && csp.Any(v => v.Contains("default-src 'self'")), "CSP header missing");
     True(home.Headers.TryGetValues("X-Content-Type-Options", out var nosniff) && nosniff.Contains("nosniff"), "nosniff header missing");
     True(home.Headers.TryGetValues("X-Frame-Options", out var frame) && frame.Contains("DENY"), "frame options header missing");
     var appJs = testHttp.GetAsync("/app.js").GetAwaiter().GetResult();
     Equal(HttpStatusCode.OK, appJs.StatusCode);
     Equal("text/javascript", appJs.Content.Headers.ContentType?.MediaType ?? "");
     string appJsText = appJs.Content.ReadAsStringAsync().GetAwaiter().GetResult();
     True(appJsText.Contains("/api/update/check"), "app.js should call /api/update/check");
     True(appJsText.Contains("function showAbout"), "app.js should wire the About dialog");
     var css = testHttp.GetAsync("/style.css").GetAwaiter().GetResult();
     Equal(HttpStatusCode.OK, css.StatusCode);
     Equal("text/css", css.Content.Headers.ContentType?.MediaType ?? "");
     var icon = testHttp.GetAsync("/icons/icon-192.png").GetAwaiter().GetResult();
     Equal(HttpStatusCode.OK, icon.StatusCode);
     Equal("image/png", icon.Content.Headers.ContentType?.MediaType ?? "");
     True(icon.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult().Length > 0, "icon body should not be empty");
     Equal(HttpStatusCode.NotFound, testHttp.GetAsync("/icons/icon-999.png").GetAwaiter().GetResult().StatusCode);
     Equal(HttpStatusCode.NotFound, testHttp.GetAsync("/icons/..%2Findex.html").GetAwaiter().GetResult().StatusCode);
     Equal(HttpStatusCode.NotFound, testHttp.GetAsync("/public/index.html").GetAwaiter().GetResult().StatusCode);
     Equal(HttpStatusCode.NoContent, testHttp.GetAsync("/favicon.ico").GetAwaiter().GetResult().StatusCode);
 });

Check("http: /api/meta reports version 0.3.0 and a valid request resolves", () =>
 {
     var meta = testHttp.GetAsync("/api/meta").GetAwaiter().GetResult();
     Equal(HttpStatusCode.OK, meta.StatusCode);
     string metaJson = meta.Content.ReadAsStringAsync().GetAwaiter().GetResult();
     True(metaJson.Contains("\"version\":\"0.3.0\""), "version missing from /api/meta: " + metaJson[..Math.Min(200, metaJson.Length)]);
     var resolve = testHttp.Send(new HttpRequestMessage(HttpMethod.Post, "/api/resolve") { Content = new StringContent(ValidBody, Encoding.UTF8, "application/json") });
     Equal(HttpStatusCode.OK, resolve.StatusCode);
     string resolveJson = resolve.Content.ReadAsStringAsync().GetAwaiter().GetResult();
     True(resolveJson.Contains("\"ok\":true"), "expected resolve ok: " + resolveJson[..Math.Min(300, resolveJson.Length)]);
 });

Check("http: unknown JSON members are rejected with 400", () =>
 {
     string tampered = "{\"mode\":\"nearest\",\"speed\":18,\"bogus\":1}";
     var res = testHttp.Send(new HttpRequestMessage(HttpMethod.Post, "/api/resolve") { Content = new StringContent(tampered, Encoding.UTF8, "application/json") });
     string json = res.Content.ReadAsStringAsync().GetAwaiter().GetResult();
     True(res.StatusCode == HttpStatusCode.BadRequest, $"expected BadRequest, got {res.StatusCode}: {json}");
     True(json.Contains("bogus"), "error should name the unknown member: " + json);
     string saveBody = "{\"baseFile\":\"B3A0.tdf\",\"baseText\":\"[Data]\"}";
     var save = testHttp.Send(new HttpRequestMessage(HttpMethod.Post, "/api/save") { Content = new StringContent(saveBody, Encoding.UTF8, "application/json") });
     Equal(HttpStatusCode.BadRequest, save.StatusCode);
 });

Check("http: non-JSON, cross-origin, cross-site and foreign-host requests are refused", () =>
 {
     var plain = testHttp.Send(new HttpRequestMessage(HttpMethod.Post, "/api/resolve") { Content = new StringContent(ValidBody, Encoding.UTF8, "text/plain") });
     Equal(HttpStatusCode.UnsupportedMediaType, plain.StatusCode);
     var noType = testHttp.Send(new HttpRequestMessage(HttpMethod.Post, "/api/resolve") { Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(ValidBody))) });
     Equal(HttpStatusCode.UnsupportedMediaType, noType.StatusCode);
     var badOriginRequest = new HttpRequestMessage(HttpMethod.Post, "/api/resolve") { Content = new StringContent(ValidBody, Encoding.UTF8, "application/json") };
     badOriginRequest.Headers.Add("Origin", "http://evil.example");
     Equal(HttpStatusCode.Forbidden, testHttp.Send(badOriginRequest).StatusCode);
     var nullOriginRequest = new HttpRequestMessage(HttpMethod.Post, "/api/resolve") { Content = new StringContent(ValidBody, Encoding.UTF8, "application/json") };
     nullOriginRequest.Headers.Add("Origin", "null");
     Equal(HttpStatusCode.Forbidden, testHttp.Send(nullOriginRequest).StatusCode);
     var badOriginGet = new HttpRequestMessage(HttpMethod.Get, "/api/meta");
     badOriginGet.Headers.Add("Origin", "http://evil.example");
     Equal(HttpStatusCode.Forbidden, testHttp.Send(badOriginGet).StatusCode);
     var goodOriginGet = new HttpRequestMessage(HttpMethod.Get, "/api/meta");
     goodOriginGet.Headers.Add("Origin", testBase);
     Equal(HttpStatusCode.OK, testHttp.Send(goodOriginGet).StatusCode);
     var goodOriginRequest = new HttpRequestMessage(HttpMethod.Post, "/api/resolve") { Content = new StringContent(ValidBody, Encoding.UTF8, "application/json") };
     goodOriginRequest.Headers.Add("Origin", testBase);
     Equal(HttpStatusCode.OK, testHttp.Send(goodOriginRequest).StatusCode);
     var badHost = new HttpRequestMessage(HttpMethod.Get, "/api/meta");
     badHost.Headers.Host = "evil.example";
     Equal(HttpStatusCode.Forbidden, testHttp.Send(badHost).StatusCode);
     var crossSite = new HttpRequestMessage(HttpMethod.Get, "/api/meta");
     crossSite.Headers.Add("Sec-Fetch-Site", "cross-site");
     Equal(HttpStatusCode.Forbidden, testHttp.Send(crossSite).StatusCode);
     var sameOrigin = new HttpRequestMessage(HttpMethod.Get, "/api/meta");
     sameOrigin.Headers.Add("Sec-Fetch-Site", "same-origin");
     Equal(HttpStatusCode.OK, testHttp.Send(sameOrigin).StatusCode);
 });

Check("http: the backend rejects a class name over 1024 characters", () =>
 {
     string body = ValidBody.Replace("\"Test\"", "\"" + new string('A', 1025) + "\"");
     var res = testHttp.Send(new HttpRequestMessage(HttpMethod.Post, "/api/resolve") { Content = new StringContent(body, Encoding.UTF8, "application/json") });
     Equal(HttpStatusCode.OK, res.StatusCode);
     string json = res.Content.ReadAsStringAsync().GetAwaiter().GetResult();
     True(json.Contains("\"ok\":false"), "expected ok:false");
     True(json.Contains("at most 1024 characters"), "expected the 1024-character error: " + json[..Math.Min(400, json.Length)]);
 });

Check("http: update check and download endpoints follow the release feed", () =>
 {
     var check = testHttp.GetAsync("/api/update/check").GetAwaiter().GetResult();
     string checkJson = check.Content.ReadAsStringAsync().GetAwaiter().GetResult();
     True(check.StatusCode == HttpStatusCode.OK, $"expected OK, got {check.StatusCode}: {checkJson}");
     True(checkJson.Contains("\"updateAvailable\":true"), "expected updateAvailable: " + checkJson);
     True(checkJson.Contains("\"latestVersion\":\"9.9.9\""), "expected latestVersion 9.9.9: " + checkJson);
     var download = testHttp.Send(new HttpRequestMessage(HttpMethod.Post, "/api/update/download") { Content = new StringContent("{}", Encoding.UTF8, "application/json") });
     Equal(HttpStatusCode.OK, download.StatusCode);
     string stream = download.Content.ReadAsStringAsync().GetAwaiter().GetResult();
     string[] lines = stream.Split((char)10, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
     True(lines.Length >= 2, "expected progress lines followed by a result: " + stream);
     True(lines.Any(line => line.Contains("\"phase\":\"downloading\"")), "expected a downloading line: " + stream);
     True(lines[^1].Contains("\"ok\":true"), "expected final ok result: " + lines[^1]);
     True(File.Exists(Path.Combine(testDownloadDir, "RTW3Shipyard-Setup-9.9.9.exe")), "installer should be saved");
     var missing = testHttp.Send(new HttpRequestMessage(HttpMethod.Post, "/api/update/install") { Content = new StringContent("{\"version\":\"1.2.3\"}", Encoding.UTF8, "application/json") });
     string missingJson = missing.Content.ReadAsStringAsync().GetAwaiter().GetResult();
     True(missingJson.Contains("\"ok\":false"), "install of a version that is not downloaded must be refused: " + missingJson);
     var invalid = testHttp.Send(new HttpRequestMessage(HttpMethod.Post, "/api/update/install") { Content = new StringContent("{\"version\":\"..\\\\..\\\\evil\"}", Encoding.UTF8, "application/json") });
     string invalidJson = invalid.Content.ReadAsStringAsync().GetAwaiter().GetResult();
     True(invalidJson.Contains("Invalid version"), "path-like version must be refused: " + invalidJson);
 });

try { testApp.StopAsync().GetAwaiter().GetResult(); } catch { }
testHttp.Dispose();
CleanupDir(testDownloadDir);

if (Environment.ExitCode == 0) Console.WriteLine($"all {passed} checks passed");
else Console.WriteLine($"{passed} checks passed; failures remain");

sealed class StubHttpHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, HttpResponseMessage> respond;
    public List<string> Requests { get; } = new();
    public StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) { this.respond = respond; }
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request.RequestUri?.ToString() ?? "");
        return Task.FromResult(respond(request));
    }
}

