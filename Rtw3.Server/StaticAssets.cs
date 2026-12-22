using System.Reflection;

namespace Rtw3.Server;

/// <summary>
/// Serves the frontend from resources embedded in this assembly. Every route is an explicit
/// constant entry in an allow-list and no request value ever becomes part of a file-system path,
/// so the GET endpoints cannot be used for path traversal or path injection.
/// </summary>
public static class StaticAssets
{
    private static readonly Assembly Assembly = typeof(StaticAssets).Assembly;
    private sealed record Asset(string ResourceName, string ContentType);
    private static readonly IReadOnlyDictionary<string, Asset> Routes = new Dictionary<string, Asset>(StringComparer.Ordinal)
    {
        ["index.html"] = new("Rtw3.Server.public.index.html", "text/html; charset=utf-8"),
        ["app.js"] = new("Rtw3.Server.public.app.js", "text/javascript; charset=utf-8"),
        ["style.css"] = new("Rtw3.Server.public.style.css", "text/css; charset=utf-8"),
        ["icons/icon-192.png"] = new("Rtw3.Server.public.icons.icon-192.png", "image/png"),
        ["icons/icon-512.png"] = new("Rtw3.Server.public.icons.icon-512.png", "image/png")
    };

    public static IReadOnlyCollection<string> RouteKeys => Routes.Keys.ToArray();

    public static IResult Get(string key)
    {
        if (!Routes.TryGetValue(key, out Asset? asset)) return Results.NotFound();
        Stream? stream = Assembly.GetManifestResourceStream(asset.ResourceName);
        return stream is null ? Results.NotFound() : Results.Stream(stream, asset.ContentType);
    }
}
