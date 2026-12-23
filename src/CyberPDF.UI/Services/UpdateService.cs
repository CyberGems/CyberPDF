using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using CyberPDF.Common.Settings;

namespace CyberPDF.UI.Services;

internal enum UpdateCheckStatus
{
    UpToDate,
    Available,
    PackageUnavailable,
    TagUnrecognized,
    CheckFailed,
    Timeout,
}

internal sealed record UpdateCheckResult(
    Version CurrentVersion,
    Version? LatestVersion,
    string LatestVersionLabel,
    string ReleaseUrl,
    string? DownloadUrl,
    string? AssetName,
    string? Sha256,
    string? Notes,
    DateTimeOffset? PublishedAt,
    bool IsPortable,
    UpdateCheckStatus Status)
{
    public bool IsUpdateAvailable => Status == UpdateCheckStatus.Available;
}

internal readonly record struct UpdateDownloadProgress(long Downloaded, long? Total);

internal sealed record UpdateAsset(string Name, string Url, string? Sha256);

/// <summary>
/// GitHub release check and download pipeline shared by the automatic and
/// manual update paths. It mirrors the suite pattern: compare the latest tag,
/// prefer the installer for installed builds and the ZIP for portable ones,
/// verify the asset hash and launch the installer silently.
/// </summary>
internal static class UpdateService
{
    internal const string RepoOwner = "CyberGems";
    internal const string RepoName = "CyberPDF";
    private const string LatestReleaseApiUrl = $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases/latest";
    private const string ReleasesUrl = $"https://github.com/{RepoOwner}/{RepoName}/releases";

    private static readonly HttpClient ApiHttp = CreateHttpClient(TimeSpan.FromSeconds(15));
    private static readonly HttpClient DownloadHttp = CreateHttpClient(Timeout.InfiniteTimeSpan);

    public static async Task<UpdateCheckResult> CheckForUpdatesAsync(CancellationToken cancellationToken = default)
    {
        var current = ParseVersion(AppVersion.Format()) ?? new Version(0, 0, 0);
        var currentLabel = AppVersion.Format();
        var fallbackReleaseUrl = ReleasesUrl;
        var portable = AppPaths.IsPortable;

        try
        {
            using var response = await ApiHttp.GetAsync(LatestReleaseApiUrl, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return UpToDate(current, currentLabel, fallbackReleaseUrl, portable);
            }

            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
            var root = document.RootElement;
            var tag = root.TryGetProperty("tag_name", out var tagElement) ? tagElement.GetString() : null;
            var releaseUrl = root.TryGetProperty("html_url", out var urlElement)
                ? urlElement.GetString() ?? fallbackReleaseUrl
                : fallbackReleaseUrl;
            var notes = root.TryGetProperty("body", out var bodyElement) && bodyElement.ValueKind == JsonValueKind.String
                ? bodyElement.GetString()
                : null;
            DateTimeOffset? publishedAt = root.TryGetProperty("published_at", out var publishedElement) &&
                publishedElement.ValueKind == JsonValueKind.String &&
                publishedElement.TryGetDateTimeOffset(out var published)
                    ? published
                    : null;

            if (!TryParseReleaseTag(tag, out var latest) || latest is null)
            {
                return new UpdateCheckResult(
                    current,
                    null,
                    tag ?? currentLabel,
                    releaseUrl,
                    null,
                    null,
                    null,
                    notes,
                    publishedAt,
                    portable,
                    UpdateCheckStatus.TagUnrecognized);
            }

            var assets = ReadAssets(root);
            var asset = SelectAsset(assets, portable);
            // An asset without a SHA-256 digest cannot be verified, so it is
            // not downloadable. Report it the same as a missing package
            // instead of letting the download skip verification.
            if (asset is not null && !IsValidSha256Hex(asset.Sha256))
            {
                asset = null;
            }
            var newer = latest > current;
            var status = !newer
                ? UpdateCheckStatus.UpToDate
                : asset is null
                    ? UpdateCheckStatus.PackageUnavailable
                    : UpdateCheckStatus.Available;

            return new UpdateCheckResult(
                current,
                latest,
                tag!.TrimStart('v', 'V'),
                releaseUrl,
                asset?.Url,
                asset?.Name,
                asset?.Sha256,
                notes,
                publishedAt,
                portable,
                status);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return new UpdateCheckResult(
                current, null, currentLabel, fallbackReleaseUrl, null, null, null, null, null, portable,
                UpdateCheckStatus.Timeout);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException)
        {
            Debug.WriteLine($"Update check failed: {ex}");
            return new UpdateCheckResult(
                current, null, currentLabel, fallbackReleaseUrl, null, null, null, null, null, portable,
                UpdateCheckStatus.CheckFailed);
        }
    }

    internal static bool TryParseReleaseTag(string? tag, out Version? version)
    {
        version = null;
        if (string.IsNullOrWhiteSpace(tag))
        {
            return false;
        }

        return Version.TryParse(tag.Trim().TrimStart('v', 'V'), out version);
    }

    internal static UpdateAsset? SelectAsset(IReadOnlyList<UpdateAsset> assets, bool portable)
    {
        if (portable)
        {
            return assets.FirstOrDefault(asset =>
                asset.Name.Contains("-Portable-", StringComparison.OrdinalIgnoreCase) &&
                asset.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase));
        }

        var installer = assets.FirstOrDefault(asset =>
            asset.Name.StartsWith("CyberPDF-Setup-", StringComparison.OrdinalIgnoreCase) &&
            asset.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase));
        return installer ?? assets.FirstOrDefault(asset =>
            asset.Name.Contains("-Portable-", StringComparison.OrdinalIgnoreCase) &&
            asset.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase));
    }

    internal static IReadOnlyList<UpdateAsset> ReadAssets(JsonElement root)
    {
        if (!root.TryGetProperty("assets", out var assetsElement) || assetsElement.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var assets = new List<UpdateAsset>();
        foreach (var asset in assetsElement.EnumerateArray())
        {
            var name = asset.TryGetProperty("name", out var nameElement) ? nameElement.GetString() : null;
            var url = asset.TryGetProperty("browser_download_url", out var urlElement) ? urlElement.GetString() : null;
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(url))
            {
                continue;
            }

            var sha256 = asset.TryGetProperty("digest", out var digestElement) &&
                digestElement.ValueKind == JsonValueKind.String &&
                digestElement.GetString() is { } digest &&
                digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)
                    ? digest["sha256:".Length..]
                    : null;
            assets.Add(new UpdateAsset(name, url, sha256));
        }

        return assets;
    }

    public static async Task<string> DownloadUpdateAsync(
        string downloadUrl,
        string assetName,
        string? expectedSha256,
        IProgress<UpdateDownloadProgress>? progress,
        CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(downloadUrl, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps ||
            !IsAllowedDownloadHost(uri.Host))
        {
            throw new InvalidDataException("The update URL is not an allowed GitHub download.");
        }

        var extension = Path.GetExtension(assetName);
        if (!extension.Equals(".exe", StringComparison.OrdinalIgnoreCase) &&
            !extension.Equals(".zip", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("The update asset is not an installer or a portable ZIP.");
        }

        var directory = Path.Combine(Path.GetTempPath(), "CyberPDF", "updates");
        Directory.CreateDirectory(directory);
        PruneStaleUpdates(directory);
        var destination = Path.Combine(directory, Path.GetFileName(assetName));
        var temporary = destination + ".part";
        if (File.Exists(temporary))
        {
            File.Delete(temporary);
        }

        using var response = await DownloadHttp.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength;
        await using (var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
        await using (var target = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))
        {
            var buffer = new byte[81920];
            long downloaded = 0;
            int read;
            while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                downloaded += read;
                progress?.Report(new UpdateDownloadProgress(downloaded, total));
            }
        }

        if (!IsValidSha256Hex(expectedSha256))
        {
            File.Delete(temporary);
            throw new InvalidDataException("The release did not provide a valid SHA-256 digest for this update.");
        }

        await using (var stream = File.OpenRead(temporary))
        {
            var actual = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
            var expected = Convert.FromHexString(expectedSha256!.Trim());
            if (!CryptographicOperations.FixedTimeEquals(actual, expected))
            {
                File.Delete(temporary);
                throw new InvalidDataException("The downloaded update failed SHA-256 verification.");
            }
        }

        File.Move(temporary, destination, true);
        return destination;
    }

    public static void LaunchInstaller(string path)
    {
        var extension = Path.GetExtension(path);
        if (!File.Exists(path) || !extension.Equals(".exe", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("The downloaded update is not an installable CyberPDF package.");
        }

        var start = new ProcessStartInfo
        {
            FileName = path,
            Arguments = "/SILENT /SP- /SUPPRESSMSGBOXES /NORESTART",
            UseShellExecute = true,
        };
        using var installer = Process.Start(start) ?? throw new InvalidOperationException("The installer could not start.");
    }

    /// <summary>
    /// Removes update packages left by older downloads. The package of the
    /// current update may still be loading in a running installer, so only
    /// files older than a day are touched and every failure is best effort:
    /// pruning must never break a download.
    /// </summary>
    private static void PruneStaleUpdates(string directory)
    {
        try
        {
            var cutoff = DateTime.UtcNow.AddDays(-1);
            foreach (var file in Directory.GetFiles(directory))
            {
                try
                {
                    if (File.GetLastWriteTimeUtc(file) < cutoff)
                    {
                        File.Delete(file);
                    }
                }
                catch (IOException)
                {
                    // Locked or already gone: not worth failing over.
                }
            }
        }
        catch (IOException)
        {
            // The directory may be unavailable; the download proceeds anyway.
        }
    }

    public static void OpenReleasePage(string url)
    {
        var target = ReleasesUrl;
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
            uri.Scheme == Uri.UriSchemeHttps &&
            uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) &&
            uri.AbsolutePath.StartsWith($"/{RepoOwner}/{RepoName}/releases", StringComparison.OrdinalIgnoreCase))
        {
            target = url;
        }

        Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose();
    }

    private static UpdateCheckResult UpToDate(Version current, string currentLabel, string releaseUrl, bool portable) =>
        new(current, current, currentLabel, releaseUrl, null, null, null, null, null, portable, UpdateCheckStatus.UpToDate);

    private static Version? ParseVersion(string? text) =>
        Version.TryParse(text?.Trim().TrimStart('v', 'V'), out var version) ? version : null;

    internal static bool IsValidSha256Hex(string? value) =>
        value is { Length: 64 } && value.All(Uri.IsHexDigit);

    private static bool IsAllowedDownloadHost(string host) =>
        host.Equals("github.com", StringComparison.OrdinalIgnoreCase) ||
        host.EndsWith(".github.com", StringComparison.OrdinalIgnoreCase) ||
        host.Equals("githubusercontent.com", StringComparison.OrdinalIgnoreCase) ||
        host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase);

    private static HttpClient CreateHttpClient(TimeSpan timeout)
    {
        var client = new HttpClient { Timeout = timeout };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"CyberPDF/{AppVersion.Format()}");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }
}
