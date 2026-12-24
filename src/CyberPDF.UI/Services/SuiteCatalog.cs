using System.Reflection;
using System.Text.Json;

namespace CyberPDF.UI.Services;

/// <summary>One sister app from the shared suite manifest.</summary>
public sealed record SuiteApp(string Slug, string Name, string Site);

/// <summary>
/// Loads the CyberGems suite catalog from the embedded
/// <c>Assets/Suite/suite.json</c> (a verbatim copy of the canonical
/// CyberLauncher manifest), so the tray flyout and the About dialog share
/// one list instead of duplicating a hardcoded one.
/// </summary>
public static class SuiteCatalog
{
    private static readonly Lazy<IReadOnlyList<SuiteApp>> Loaded = new(LoadAll);

    /// <summary>Every app in the manifest except <paramref name="excludeSlug"/> (the host app).</summary>
    public static IReadOnlyList<SuiteApp> Load(string? excludeSlug = null)
    {
        var all = Loaded.Value;
        if (string.IsNullOrWhiteSpace(excludeSlug))
        {
            return all;
        }
        return all.Where(app => !string.Equals(app.Slug, excludeSlug, StringComparison.OrdinalIgnoreCase)).ToArray();
    }

    /// <summary>
    /// Localized pitch key for a slug, derived from the existing
    /// <c>SuiteClock</c>/<c>SuiteFeeds</c> convention: the <c>cyber</c>
    /// prefix drops off and the remainder is capitalized.
    /// </summary>
    public static string PitchKeyFor(string slug)
    {
        var stem = slug.StartsWith("cyber", StringComparison.OrdinalIgnoreCase) && slug.Length > 5
            ? slug[5..]
            : slug;
        return "Suite" + (stem.Length > 0 ? char.ToUpperInvariant(stem[0]) + stem[1..] : string.Empty);
    }

    private static List<SuiteApp> LoadAll()
    {
        try
        {
            var assembly = Assembly.GetExecutingAssembly();
            var name = assembly.GetManifestResourceNames()
                .FirstOrDefault(n => n.EndsWith("Assets.Suite.suite.json", StringComparison.OrdinalIgnoreCase));
            var stream = name is null ? null : assembly.GetManifestResourceStream(name);
            if (stream is null)
            {
                return [];
            }
            using (stream)
            using (var doc = JsonDocument.Parse(stream))
            {
                if (!doc.RootElement.TryGetProperty("apps", out var apps) || apps.ValueKind != JsonValueKind.Array)
                {
                    return [];
                }

                var list = new List<SuiteApp>();
                foreach (var app in apps.EnumerateArray())
                {
                    if (!app.TryGetProperty("slug", out var slugEl) || slugEl.GetString() is not { Length: > 0 } slug
                        || !app.TryGetProperty("name", out var nameEl) || nameEl.GetString() is not { Length: > 0 } appName
                        || !app.TryGetProperty("site", out var siteEl) || siteEl.GetString() is not { Length: > 0 } site)
                    {
                        continue;
                    }
                    // Only web URLs are ever handed to the browser.
                    if (!Uri.TryCreate(site, UriKind.Absolute, out var uri)
                        || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                    {
                        continue;
                    }
                    list.Add(new SuiteApp(slug, appName, site));
                }
                return list;
            }
        }
        catch (Exception ex)
        {
            Core.Diagnostics.AppLog.Warn($"SuiteCatalog load failed: {ex.Message}");
            return [];
        }
    }
}
