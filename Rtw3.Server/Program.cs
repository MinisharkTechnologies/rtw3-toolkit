using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Net.Http.Headers;
using Rtw3.Server.Core;
using Rtw3.Server.Reflection;
using Rtw3.Server.Updates;
namespace Rtw3.Server;

public static class Program
{
    private const int MaxRequestBodyBytes = 1024 * 1024;
    private const string ContentSecurityPolicy = "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self'; connect-src 'self'; object-src 'none'; base-uri 'none'; frame-ancestors 'none'; form-action 'none'";
    private static readonly SemaphoreSlim ReflectionLock = new(1, 1);
    private static readonly SemaphoreSlim BaseLock = new(1, 1);
    private static readonly PowerShellReflectionRunner ReflectionRunner = new();
    private const string DefaultListenUrl = "http://127.0.0.1:0";
    private static readonly HashSet<string> ExtraAllowedHosts = new(StringComparer.OrdinalIgnoreCase);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };
    private static string repoRoot = "";
    private static string outDir = "";
    private static string idsDir = "";
    private static List<BaseInfo>? baseCache;
    private static UpdateService updateService = CreateDefaultUpdateService();
    private sealed record BaseInfo(string File, string Type, string Name, int Tons, int Year, int Speed);

    public static async Task Main(string[] args)
    {
        Prepare();
        if (args.Length > 0 && args[0] == "--report") { RunReport(args.Skip(1).ToArray()); return; }
        var app = BuildApp(args);
        await app.StartAsync();
        var server = app.Services.GetRequiredService<IServer>();
        var addresses = server.Features.Get<IServerAddressesFeature>()?.Addresses ?? app.Urls;
        foreach (string address in addresses) Console.WriteLine($"RTW3 Shipyard listening on {address}");
        Console.WriteLine($"Game data: {idsDir}");
        Console.WriteLine("Open the URL above in a browser. Keep this window open while you design.");
        await app.WaitForShutdownAsync();
    }

    public static void Prepare()
    {
        System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
        System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = System.Globalization.CultureInfo.InvariantCulture;
        repoRoot = FindRepoRoot();
        outDir = Path.Combine(repoRoot, "out");
        string gameDir = ResolveGameDir(repoRoot);
        idsDir = Path.Combine(gameDir, "Data", "IDes");
    }

    private static UpdateService CreateDefaultUpdateService() => new(
        UpdateService.CreateHttpClient(),
        UpdateService.DefaultFeedUrl,
        AppInfo.Version,
        UpdateService.DefaultDownloadDirectory);

    public static bool TryReport(string[] args)
    {
        Prepare();
        if (args.Length > 0 && args[0] == "--report") { RunReport(args.Skip(1).ToArray()); return true; }
        return false;
    }

    public static WebApplication BuildApp(string[] args, UpdateService? updates = null)
    {
        Prepare();
        updateService = updates ?? CreateDefaultUpdateService();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args, ContentRootPath = repoRoot });
        builder.Logging.ClearProviders();
        string listenUrl = ResolveListenUrl();
        ConfigureAllowedHosts(listenUrl);
        builder.WebHost.UseUrls(listenUrl);
        builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = MaxRequestBodyBytes);
        builder.Services.ConfigureHttpJsonOptions(options =>
        {
            options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
            options.SerializerOptions.PropertyNameCaseInsensitive = true;
            options.SerializerOptions.NumberHandling = JsonNumberHandling.AllowReadingFromString;
            options.SerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
        });
        var app = builder.Build();
        app.Use(async (context, next) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers["X-Content-Type-Options"] = "nosniff";
            context.Response.Headers["X-Frame-Options"] = "DENY";
            context.Response.Headers["Referrer-Policy"] = "no-referrer";
            context.Response.Headers["Content-Security-Policy"] = ContentSecurityPolicy;
            context.Response.Headers["Cross-Origin-Resource-Policy"] = "same-origin";
            if (!IsAllowedHost(context.Request.Host))
            {
                await Reject(context, StatusCodes.Status403Forbidden, "Host not allowed.");
                return;
            }
            string fetchSite = context.Request.Headers["Sec-Fetch-Site"].ToString();
            if (fetchSite.Length > 0 && fetchSite != "same-origin" && fetchSite != "none")
            {
                await Reject(context, StatusCodes.Status403Forbidden, "Cross-site requests are not allowed.");
                return;
            }
            string origin = context.Request.Headers.Origin.ToString();
            if (origin.Length > 0 && !IsSameOrigin(origin, context.Request))
            {
                await Reject(context, StatusCodes.Status403Forbidden, "Origin not allowed.");
                return;
            }
            if (HttpMethods.IsPost(context.Request.Method) && !IsJsonContentType(context.Request.ContentType))
            {
                await Reject(context, StatusCodes.Status415UnsupportedMediaType, "Content-Type must be application/json.");
                return;
            }
            try { await next(); }
            catch (JsonException ex)
            {
                if (context.Response.HasStarted) throw;
                await Reject(context, StatusCodes.Status400BadRequest, "Invalid JSON body: " + ex.Message);
            }
            catch (BadHttpRequestException ex)
            {
                if (context.Response.HasStarted) throw;
                await Reject(context, ex.StatusCode, ex.Message);
            }
            catch (Exception ex)
            {
                if (context.Response.HasStarted) throw;
                await Reject(context, StatusCodes.Status500InternalServerError, ex.Message);
            }
        });
        RegisterEndpoints(app);
        return app;
    }

    public static async Task<WebApplication> StartHostedAsync(string[] args, UpdateService? updates = null)
    {
        Prepare();
        var app = BuildApp(args, updates);
        await app.StartAsync();
        return app;
    }

    public static string ListeningUrl(WebApplication app)
    {
        var server = app.Services.GetRequiredService<IServer>();
        var addresses = server.Features.Get<IServerAddressesFeature>()?.Addresses ?? app.Urls;
        return addresses.FirstOrDefault() ?? "";
    }

    private static async Task Reject(HttpContext context, int statusCode, string message)
    {
        context.Response.StatusCode = statusCode;
        await context.Response.WriteAsJsonAsync(new { ok = false, error = message });
    }

    /// <summary>
    /// Resolves the listen URL. RTW3_URL may change the loopback address or port, but it may not
    /// bind the unauthenticated server to a non-loopback interface: wildcard and LAN values are
    /// refused at startup (the same stance DeepSeek Harness takes for wildcard webserver hosts).
    /// </summary>
    private static string ResolveListenUrl()
    {
        string? configured = Environment.GetEnvironmentVariable("RTW3_URL");
        if (string.IsNullOrWhiteSpace(configured)) return DefaultListenUrl;
        foreach (string raw in configured.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!Uri.TryCreate(raw, UriKind.Absolute, out Uri? uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                throw new InvalidOperationException($"RTW3_URL contains a value that is not an absolute http(s) URL: '{raw}'.");
            if (!IsLoopbackHost(uri.Host))
                throw new InvalidOperationException($"RTW3_URL must bind to a loopback address (127.0.0.1, localhost or ::1). Refusing to listen on '{uri.Host}': RTW3 Shipyard has no authentication and must not be exposed to a network.");
        }
        return configured.Trim();
    }

    private static bool IsLoopbackHost(string host)
    {
        string name = host.Trim('[', ']');
        if (name.Equals("localhost", StringComparison.OrdinalIgnoreCase)) return true;
        return IPAddress.TryParse(name, out IPAddress? address) && IPAddress.IsLoopback(address);
    }

    private static void ConfigureAllowedHosts(string listenUrl)
    {
        ExtraAllowedHosts.Clear();
        foreach (string raw in listenUrl.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!Uri.TryCreate(raw, UriKind.Absolute, out Uri? uri)) continue;
            string host = uri.Host.Trim('[', ']');
            if (host.Length > 0) ExtraAllowedHosts.Add(host);
        }
    }

    private static bool IsAllowedHost(HostString host)
    {
        if (!host.HasValue) return false;
        string name = host.Host.Trim('[', ']');
        return name.Equals("127.0.0.1", StringComparison.OrdinalIgnoreCase)
            || name.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || name.Equals("::1", StringComparison.OrdinalIgnoreCase)
            || ExtraAllowedHosts.Contains(name);
    }

    private static bool IsJsonContentType(string? contentType)
    {
        if (string.IsNullOrWhiteSpace(contentType)) return false;
        if (!MediaTypeHeaderValue.TryParse(contentType, out MediaTypeHeaderValue? parsed)) return false;
        return string.Equals(parsed.MediaType.Value, "application/json", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsSameOrigin(string origin, HttpRequest request)
    {
        if (!Uri.TryCreate(origin, UriKind.Absolute, out Uri? uri)) return false;
        if (!string.Equals(uri.Scheme, request.Scheme, StringComparison.OrdinalIgnoreCase)) return false;
        return string.Equals(uri.Authority, request.Host.Value, StringComparison.OrdinalIgnoreCase);
    }

    private static void RunReport(string[] requested)
    {
        string[] files = requested.Length > 0 ? requested : Directory.GetFiles(idsDir, "*.tdf").Take(3).Select(Path.GetFileName).Select(name => name!).ToArray();
        foreach (string file in files)
        {
            var design = new Tdf.ShipDesign(file, File.ReadAllText(Path.Combine(idsDir, file), Encoding.Latin1));
            var armour = design.Armour(); var guns = design.Guns(); var aa = design.Aa(); var weights = design.Weights();
            Console.WriteLine($"\n{file}   {design.Type}  {design.Tons} t  {design.Year}  {design.Speed} kn (hp {design.Hp})");
            Console.WriteLine(new string('-', 58));
            Console.WriteLine(string.Join("\n", armour.Select(slot => $"  {slot.Label.PadRight(18)} {slot.Inches,5} in")));
            Console.WriteLine($"  {new string('-', 30)}");
            Console.WriteLine($"  main {guns.Main} in | secondary {guns.Secondary} in x {guns.SecondaryCount} | tertiary {guns.Tertiary} in x {guns.TertiaryCount}");
            Console.WriteLine($"  AA: light {aa.Light}, medium {aa.Medium}");
            Console.WriteLine($"  turrets: {string.Join(" ", design.Turrets().Select(turret => turret.Pos + turret.Guns))}");
            Console.WriteLine($"  weights: hull {weights.Hull}  armour {weights.Armour}  engines {weights.Engines}  total {weights.Total}");
            Console.WriteLine($"  cost {design.Cost}  upkeep {design.Upkeep}");
        }
    }
    private static string ResolveGameDir(string toolkitRoot)
    {
        string? explicitDir = Environment.GetEnvironmentVariable("RTW3_GAME_DIR");
        if (!string.IsNullOrWhiteSpace(explicitDir)) return Path.GetFullPath(explicitDir);
        string? parent = Directory.GetParent(toolkitRoot)?.FullName;
        var candidates = new List<string>();
        if (parent is not null)
        {
            candidates.Add(parent);
            candidates.Add(Path.Combine(parent, "Rule The Waves III"));
        }
        candidates.Add(Path.Combine(toolkitRoot, "Rule The Waves III"));
        candidates.Add(toolkitRoot);
        foreach (string candidate in candidates)
        {
            if (Directory.Exists(Path.Combine(candidate, "Data", "IDes")) || File.Exists(Path.Combine(candidate, "RTW3.exe"))) return Path.GetFullPath(candidate);
        }
        return Path.GetFullPath(parent is not null ? Path.Combine(parent, "Rule The Waves III") : toolkitRoot);
    }
    private static string FindRepoRoot()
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

    private static void RegisterEndpoints(WebApplication app)
    {
        app.MapGet("/", () => StaticAssets.Get("index.html"));
        app.MapGet("/index.html", () => StaticAssets.Get("index.html"));
        app.MapGet("/app.js", () => StaticAssets.Get("app.js"));
        app.MapGet("/style.css", () => StaticAssets.Get("style.css"));
        app.MapGet("/icons/icon-192.png", () => StaticAssets.Get("icons/icon-192.png"));
        app.MapGet("/icons/icon-512.png", () => StaticAssets.Get("icons/icon-512.png"));
        app.MapGet("/favicon.ico", () => Results.NoContent());
        app.MapGet("/api/meta", () => Results.Json(new Dictionary<string, object?>
        {
            ["ok"] = true,
            ["version"] = AppInfo.Version,
            ["armourSlots"] = Schema.ArmourSlots,
            ["armourStep"] = Schema.ArmourStepIn,
            ["speed"] = Schema.SpeedBounds,
            ["gunCalibres"] = Schema.GunCalibres,
            ["gunCounts"] = Schema.GunCountBounds,
            ["aa"] = Schema.Aa
        }));
        app.MapGet("/api/bases", async () =>
        {
            var bases = await ListBases();
            return Results.Json(new { ok = true, count = bases.Count, bases });
        });
        app.MapGet("/api/base", (string? file) => BaseResult(file));
        app.MapGet("/api/live/read", async () => Results.Json(await WithReflectionLock(() => ReflectionRunner.ReadDesignerAsync())));
        app.MapGet("/api/update/check", async () => Results.Json(await updateService.CheckAsync()));
        app.MapPost("/api/update/download", async (HttpContext context) =>
        {
            context.Response.ContentType = "application/x-ndjson; charset=utf-8";
            var result = await updateService.DownloadAsync(async progress =>
            {
                string progressLine = JsonSerializer.Serialize(new { phase = progress.Phase, received = progress.Received, total = progress.Total }, JsonOptions) + "\n";
                await context.Response.Body.WriteAsync(Encoding.UTF8.GetBytes(progressLine));
                await context.Response.Body.FlushAsync();
            });
            string resultLine = JsonSerializer.Serialize(result, JsonOptions) + "\n";
            await context.Response.Body.WriteAsync(Encoding.UTF8.GetBytes(resultLine));
            await context.Response.Body.FlushAsync();
        });
        app.MapPost("/api/update/install", async (HttpRequest request) =>
        {
            var input = await ReadBody<UpdateInstallInput>(request);
            if (input is null) return Results.Json(new UpdateInstallResult { Ok = false, Error = "Invalid JSON body." }, statusCode: StatusCodes.Status400BadRequest);
            return Results.Json(updateService.Install(input.Version));
        });
        app.MapPost("/api/resolve", async (HttpRequest request) =>
        {
            var input = await ReadBody<ResolveInput>(request);
            if (input is null) return Results.Json(new { ok = false, error = "Invalid JSON body." }, statusCode: StatusCodes.Status400BadRequest);
            var resolved = ShipResolver.Resolve(input);
            string? json = resolved.Ok && resolved.Values is not null ? ShipResolver.BuildExportJson(resolved.Values, input.ClassName) : null;
            return Results.Json(ResolvePayload(resolved, json));
        });
        app.MapPost("/api/reflect", async (HttpRequest request) => await ReflectResult(await ReadBody<ResolveInput>(request)));
        app.MapPost("/api/compile", async (HttpRequest request) =>
        {
            var input = await ReadCompileInput(request);
            if (input is null) return Results.Json(new { ok = false, errors = new[] { "Unknown base design." } }, statusCode: StatusCodes.Status400BadRequest);
            return Results.Json(DesignCompiler.Compile(input));
        });
        app.MapPost("/api/save", async (HttpRequest request) =>
        {
            var input = await ReadCompileInput(request);
            if (input is null) return Results.Json(new { ok = false, errors = new[] { "Unknown base design." } }, statusCode: StatusCodes.Status400BadRequest);
            var result = DesignCompiler.Compile(input);
            if (result.Ok && result.Tdf is not null)
            {
                Directory.CreateDirectory(outDir);
                result.SavedTo = Path.Combine(outDir, Path.GetFileName(result.FileName));
                await File.WriteAllTextAsync(result.SavedTo, result.Tdf, Encoding.Latin1);
            }
            return Results.Json(result);
        });
    }

    private static async Task<T?> ReadBody<T>(HttpRequest request) where T : class
    {
        if (request.ContentLength > MaxRequestBodyBytes) throw new BadHttpRequestException("Request body too large.", StatusCodes.Status413PayloadTooLarge);
        return await JsonSerializer.DeserializeAsync<T>(request.Body, JsonOptions);
    }

    private static Dictionary<string, object?> ResolvePayload(ResolveResult resolved, string? json) => new()
    {
        ["ok"] = resolved.Ok,
        ["errors"] = resolved.Errors,
        ["warnings"] = resolved.Warnings,
        ["logs"] = resolved.Logs,
        ["aa"] = resolved.Aa,
        ["values"] = resolved.Values,
        ["json"] = json
    };

    private static async Task<T> WithReflectionLock<T>(Func<Task<T>> action)
    {
        await ReflectionLock.WaitAsync();
        try { return await action(); } finally { ReflectionLock.Release(); }
    }

    private static async Task<IResult> ReflectResult(ResolveInput? input)
    {
        if (input is null) return Results.Json(new { ok = false, error = "Invalid JSON body." }, statusCode: StatusCodes.Status400BadRequest);
        var resolved = ShipResolver.Resolve(input);
        string? json = resolved.Ok && resolved.Values is not null ? ShipResolver.BuildExportJson(resolved.Values, input.ClassName) : null;
        if (!resolved.Ok || resolved.Values is null)
        {
            var failure = ResolvePayload(resolved, json);
            failure["verification"] = new List<VerificationEntry>();
            failure["readback"] = null;
            failure["aaAvailable"] = false;
            return Results.Json(failure);
        }
        var values = resolved.Values;
        var payload = new ApplyPayload
        {
            ClassName = string.IsNullOrWhiteSpace(input.ClassName) ? null : input.ClassName.Trim(),
            Speed = values.Speed,
            Armour = new Dictionary<string, double>(values.Armour),
            Guns = new ApplyGuns
            {
                Main = values.Guns.Main,
                Secondary = values.Guns.Secondary,
                Tertiary = values.Guns.Tertiary,
                SecondaryCount = values.Guns.SecondaryCount,
                TertiaryCount = values.Guns.TertiaryCount
            },
            Aa = new ApplyAa { LAA = values.Aa.LAA, MAA = values.Aa.MAA }
        };
        var applied = await WithReflectionLock(() => ReflectionRunner.ApplyDesignerAsync(payload));
        if (!applied.Ok || applied.Readback is null)
        {
            var failure = ResolvePayload(resolved, json);
            failure["ok"] = false;
            failure["errors"] = resolved.Errors.Concat(new[] { applied.Error ?? "Reflection failed." }).ToList();
            failure["verification"] = new List<VerificationEntry>();
            failure["readback"] = null;
            failure["aaAvailable"] = applied.AaAvailable ?? false;
            return Results.Json(failure);
        }
        bool aaAvailable = applied.AaAvailable ?? true;
        var verification = PowerShellReflectionRunner.Verify(applied.Readback, payload, aaAvailable);
        var mismatches = verification.Where(entry => !entry.Ok).ToList();
        var warnings = new List<string>(resolved.Warnings);
        if (!aaAvailable) warnings.Add("AA controls are not available in this designer (this game year has no AA technology); AA values were not written.");
        if (mismatches.Count > 0) warnings.Add("Readback differed from: " + string.Join(", ", mismatches.Select(entry => entry.Field)));
        var response = ResolvePayload(resolved, json);
        response["ok"] = mismatches.Count == 0;
        response["errors"] = mismatches.Count > 0 ? new List<string> { "Reflection finished, but readback differed from: " + string.Join(", ", mismatches.Select(entry => entry.Field)) + "." } : new List<string>();
        response["warnings"] = warnings;
        response["verification"] = verification;
        response["readback"] = applied.Readback;
        response["aaAvailable"] = aaAvailable;
        return Results.Json(response);
    }

    private static async Task<CompileInput?> ReadCompileInput(HttpRequest request)
    {
        var wire = await ReadBody<CompileRequest>(request);
        if (wire is null) return null;
        var info = (await ListBases()).FirstOrDefault(baseInfo => baseInfo.File == wire.BaseFile);
        if (info is null) return null;
        return new CompileInput
        {
            Mode = wire.Mode,
            ClassName = wire.ClassName,
            Speed = wire.Speed,
            Armour = wire.Armour,
            Guns = wire.Guns,
            Aa = wire.Aa,
            AaOverride = wire.AaOverride,
            BaseFile = wire.BaseFile,
            BaseText = await File.ReadAllTextAsync(Path.Combine(idsDir, info.File), Encoding.Latin1)
        };
    }

    private static async Task<List<BaseInfo>> ListBases()
    {
        if (baseCache is not null) return baseCache;
        await BaseLock.WaitAsync();
        try
        {
            if (baseCache is not null) return baseCache;
            var output = new List<BaseInfo>();
            foreach (string file in Directory.GetFiles(idsDir, "*.tdf").Select(Path.GetFileName).Where(name => name is not null).Select(name => name!))
            {
                try
                {
                    string raw = await File.ReadAllTextAsync(Path.Combine(idsDir, file), Encoding.Latin1);
                    var design = new Tdf.ShipDesign(file, raw);
                    output.Add(new BaseInfo(file, design.Type, design.Name.Length > 0 ? design.Name : Path.GetFileNameWithoutExtension(file), design.Tons, design.Year, design.Speed));
                }
                catch { }
            }
            output.Sort((left, right) =>
            {
                int byType = string.CompareOrdinal(left.Type, right.Type);
                if (byType != 0) return byType;
                int byYear = left.Year.CompareTo(right.Year);
                return byYear != 0 ? byYear : string.CompareOrdinal(left.File, right.File);
            });
            baseCache = output;
            return output;
        }
        finally { BaseLock.Release(); }
    }

    private static async Task<IResult> BaseResult(string? file)
    {
        var info = (await ListBases()).FirstOrDefault(baseInfo => baseInfo.File == file);
        if (info is null) return Results.Json(new { ok = false, error = "Unknown base design." }, statusCode: 400);
        string raw = await File.ReadAllTextAsync(Path.Combine(idsDir, info.File), Encoding.Latin1);
        var design = new Tdf.ShipDesign(info.File, raw);
        var armour = new Dictionary<string, double>();
        foreach (var slot in Schema.ArmourSlots) armour[slot.Key] = design.I("Armor", slot.Key) * Schema.ArmourStepIn;
        var guns = design.Guns();
        var turrets = design.Turrets();
        var aa = design.Aa();
        int mainGuns = (int)turrets.Sum(turret => turret.Guns);
        var meta = new Dictionary<string, object?>
        {
            ["file"] = info.File,
            ["name"] = info.Name,
            ["type"] = info.Type,
            ["year"] = info.Year,
            ["tons"] = info.Tons,
            ["speed"] = info.Speed,
            ["hp"] = design.Hp,
            ["cost"] = design.Cost,
            ["upkeep"] = design.Upkeep,
            ["mainGuns"] = mainGuns,
            ["turretCount"] = turrets.Count,
            ["turretSummary"] = string.Join(" ", turrets.Select(turret => turret.Pos + turret.Guns))
        };
        return Results.Json(new Dictionary<string, object?>
        {
            ["ok"] = true,
            ["file"] = info.File,
            ["meta"] = meta,
            ["armour"] = armour,
            ["guns"] = new Dictionary<string, object?>
            {
                ["main"] = guns.Main,
                ["secondary"] = guns.Secondary,
                ["tertiary"] = guns.Tertiary,
                ["secondaryCount"] = guns.SecondaryCount,
                ["tertiaryCount"] = guns.TertiaryCount,
                ["mainGuns"] = mainGuns
            },
            ["aa"] = new Dictionary<string, object?> { ["light"] = aa.Light, ["medium"] = aa.Medium }
        });
    }
}
