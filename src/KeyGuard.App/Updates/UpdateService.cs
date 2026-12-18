using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace KeyGuard.App.Updates;

internal readonly record struct AppVersion(int Major, int Minor, int Patch, string? Prerelease) : IComparable<AppVersion>
{
    public static bool TryParse(string? raw, out AppVersion version)
    {
        version = default;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        string trimmed = raw.Trim();
        if (trimmed.StartsWith('v') || trimmed.StartsWith('V'))
        {
            trimmed = trimmed[1..];
        }

        int plusIndex = trimmed.IndexOf('+');
        if (plusIndex >= 0)
        {
            trimmed = trimmed[..plusIndex];
        }

        string? prerelease = null;
        int dashIndex = trimmed.IndexOf('-');
        if (dashIndex >= 0)
        {
            prerelease = trimmed[(dashIndex + 1)..];
            if (string.IsNullOrWhiteSpace(prerelease))
            {
                return false;
            }
            trimmed = trimmed[..dashIndex];
        }

        string[] parts = trimmed.Split('.');
        if (parts.Length < 2 || parts.Length > 3)
        {
            return false;
        }

        if (!int.TryParse(parts[0], out int major) || major < 0 ||
            !int.TryParse(parts[1], out int minor) || minor < 0)
        {
            return false;
        }

        int patch = 0;
        if (parts.Length == 3 && (!int.TryParse(parts[2], out patch) || patch < 0))
        {
            return false;
        }

        version = new AppVersion(major, minor, patch, prerelease);
        return true;
    }

    public int CompareTo(AppVersion other)
    {
        int c = Major.CompareTo(other.Major);
        if (c != 0) return c;
        c = Minor.CompareTo(other.Minor);
        if (c != 0) return c;
        c = Patch.CompareTo(other.Patch);
        if (c != 0) return c;

        if (Prerelease is null && other.Prerelease is null) return 0;
        if (Prerelease is null) return 1;
        if (other.Prerelease is null) return -1;

        string[] left = Prerelease.Split('.');
        string[] right = other.Prerelease.Split('.');
        int count = Math.Min(left.Length, right.Length);
        for (int i = 0; i < count; i++)
        {
            bool leftNum = int.TryParse(left[i], out int li);
            bool rightNum = int.TryParse(right[i], out int ri);

            if (leftNum && rightNum)
            {
                c = li.CompareTo(ri);
                if (c != 0) return c;
            }
            else if (leftNum != rightNum)
            {
                return leftNum ? -1 : 1;
            }
            else
            {
                c = string.Compare(left[i], right[i], StringComparison.OrdinalIgnoreCase);
                if (c != 0) return c;
            }
        }

        return left.Length.CompareTo(right.Length);
    }

    public override string ToString() =>
        Prerelease is null ? $"{Major}.{Minor}.{Patch}" : $"{Major}.{Minor}.{Patch}-{Prerelease}";
}

internal sealed record UpdateReleaseInfo(
    string TagName,
    string ReleaseUrl,
    string? InstallerAssetName,
    string? InstallerDownloadUrl,
    long? InstallerSizeBytes,
    bool IsPrerelease,
    string? InstallerSha256 = null);

internal sealed class GitHubReleaseDto
{
    [JsonPropertyName("tag_name")]
    public string? TagName { get; set; }

    [JsonPropertyName("html_url")]
    public string? HtmlUrl { get; set; }

    [JsonPropertyName("draft")]
    public bool Draft { get; set; }

    [JsonPropertyName("prerelease")]
    public bool Prerelease { get; set; }

    [JsonPropertyName("assets")]
    public List<GitHubReleaseAssetDto>? Assets { get; set; }
}

internal sealed class GitHubReleaseAssetDto
{
    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("browser_download_url")]
    public string? BrowserDownloadUrl { get; set; }

    [JsonPropertyName("size")]
    public long Size { get; set; }

    /// <summary>GitHub's "sha256:&lt;hex&gt;" digest of the asset, when the API provides one.</summary>
    [JsonPropertyName("digest")]
    public string? Digest { get; set; }
}

internal sealed class UpdateService
{
    internal const string ReleasesApiUrl = "https://api.github.com/repos/sleepisfun17/KeyGuardLab/releases?per_page=20";
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public static AppVersion GetCurrentVersion()
    {
        var infoAttr = typeof(UpdateService).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>();
        if (AppVersion.TryParse(infoAttr?.InformationalVersion, out AppVersion infoVersion))
        {
            return infoVersion;
        }

        Version? asmVersion = typeof(UpdateService).Assembly.GetName().Version;
        return asmVersion is not null
            ? new AppVersion(Math.Max(0, asmVersion.Major), Math.Max(0, asmVersion.Minor), Math.Max(0, asmVersion.Build), null)
            : new AppVersion(0, 0, 0, null);
    }

    internal static UpdateReleaseInfo? SelectLatestRelease(
        IReadOnlyList<GitHubReleaseDto> releases,
        AppVersion currentVersion,
        bool includePrereleases,
        string? skippedVersion)
    {
        AppVersion? skipped = AppVersion.TryParse(skippedVersion, out AppVersion parsedSkipped) ? parsedSkipped : null;

        UpdateReleaseInfo? bestInfo = null;
        AppVersion bestVersion = currentVersion;

        foreach (GitHubReleaseDto release in releases)
        {
            if (release.Draft || (release.Prerelease && !includePrereleases))
            {
                continue;
            }

            if (!AppVersion.TryParse(release.TagName, out AppVersion candidate))
            {
                continue;
            }

            if (candidate.CompareTo(bestVersion) <= 0)
            {
                continue;
            }

            if (skipped is { } s && candidate.CompareTo(s) == 0)
            {
                continue;
            }

            string versionText = candidate.ToString();
            string expectedAssetName = $"KeyGuardLab-{versionText}-win-x64-setup.exe";
            GitHubReleaseAssetDto? asset = release.Assets?.FirstOrDefault(a =>
                string.Equals(a.Name, expectedAssetName, StringComparison.OrdinalIgnoreCase));

            bestVersion = candidate;
            bestInfo = new UpdateReleaseInfo(
                release.TagName!,
                release.HtmlUrl ?? $"https://github.com/sleepisfun17/KeyGuardLab/releases/tag/{release.TagName}",
                asset?.Name,
                asset?.BrowserDownloadUrl,
                asset?.Size,
                release.Prerelease,
                ParseSha256(asset?.Digest));
        }

        return bestInfo;
    }

    public async Task<UpdateReleaseInfo?> CheckForUpdateAsync(
        AppVersion currentVersion,
        bool includePrereleases,
        string? skippedVersion,
        CancellationToken cancellationToken)
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("KeyGuardLab", currentVersion.ToString()));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));

        using HttpResponseMessage response = await client.GetAsync(ReleasesApiUrl, cancellationToken).ConfigureAwait(false);
        // A failed request (rate limit, outage) must not be reported as "you are up to date".
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        List<GitHubReleaseDto>? releases = await JsonSerializer.DeserializeAsync<List<GitHubReleaseDto>>(
            stream, JsonOptions, cancellationToken).ConfigureAwait(false);

        return releases is null
            ? null
            : SelectLatestRelease(releases, currentVersion, includePrereleases, skippedVersion);
    }

    internal static bool IsInstalledCopy(string? executablePath = null)
    {
        string? exeDir = Path.GetDirectoryName(executablePath ?? Environment.ProcessPath);
        if (string.IsNullOrWhiteSpace(exeDir))
        {
            return false;
        }

        string installDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs",
            "KeyGuard Lab");

        return string.Equals(
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(exeDir)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(installDir)),
            StringComparison.OrdinalIgnoreCase);
    }

    internal static bool IsTrustedDownloadUrl(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            return false;
        }

        return uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) ||
               uri.Host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The installer must come from this repository's release downloads, not just any GitHub URL.</summary>
    internal static bool IsRepositoryInstallerUrl(string? url) =>
        IsTrustedDownloadUrl(url) &&
        Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) &&
        uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) &&
        uri.AbsolutePath.StartsWith("/sleepisfun17/KeyGuardLab/releases/download/", StringComparison.OrdinalIgnoreCase);

    internal static string? ParseSha256(string? digest)
    {
        const string prefix = "sha256:";
        if (digest is null || !digest.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        string hex = digest[prefix.Length..];
        return hex.Length == 64 && hex.All(Uri.IsHexDigit) ? hex.ToUpperInvariant() : null;
    }

    public async Task<string> DownloadInstallerAsync(
        UpdateReleaseInfo release,
        IProgress<int>? progress,
        CancellationToken cancellationToken)
    {
        if (!IsRepositoryInstallerUrl(release.InstallerDownloadUrl))
        {
            throw new InvalidOperationException("The release does not have a trusted installer download URL.");
        }

        string tempDir = Path.Combine(Path.GetTempPath(), "KeyGuardLab");
        Directory.CreateDirectory(tempDir);
        string fileName = Path.GetFileName(release.InstallerAssetName ?? "KeyGuardLab-setup.exe");
        if (!fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("The release installer must be an .exe file.");
        }

        string destinationPath = Path.Combine(tempDir, fileName);
        try
        {
            await DownloadAndVerifyAsync(release, destinationPath, progress, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            TryDelete(destinationPath);
            throw;
        }

        return destinationPath;
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static async Task DownloadAndVerifyAsync(
        UpdateReleaseInfo release,
        string destinationPath,
        IProgress<int>? progress,
        CancellationToken cancellationToken)
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("KeyGuardLab", GetCurrentVersion().ToString()));

        using HttpResponseMessage response = await client.GetAsync(
            release.InstallerDownloadUrl,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        await using (var remoteStream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
        await using (var localStream = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
        {
            long? total = release.InstallerSizeBytes ?? response.Content.Headers.ContentLength;
            await CopyWithProgressAsync(remoteStream, localStream, total, progress, cancellationToken).ConfigureAwait(false);
        }

        if (release.InstallerSizeBytes is long expectedSize && expectedSize > 0)
        {
            long actualSize = new FileInfo(destinationPath).Length;
            if (actualSize != expectedSize)
            {
                throw new InvalidOperationException($"Downloaded installer size ({actualSize} bytes) did not match expected size ({expectedSize} bytes).");
            }
        }

        if (release.InstallerSha256 is { } expectedHash)
        {
            await using var verify = new FileStream(destinationPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
            string actualHash = Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(verify, cancellationToken).ConfigureAwait(false));
            if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Downloaded installer did not match the published SHA-256 checksum.");
            }
        }
    }

    /// <summary>Copies the download, reporting each new whole percent. Nothing is reported without a known size.</summary>
    internal static async Task CopyWithProgressAsync(
        Stream source,
        Stream destination,
        long? totalBytes,
        IProgress<int>? progress,
        CancellationToken cancellationToken)
    {
        byte[] buffer = new byte[81920];
        long copied = 0;
        int reported = -1;
        int read;
        while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            copied += read;
            if (totalBytes is > 0)
            {
                int percent = (int)Math.Min(100, copied * 100 / totalBytes.Value);
                if (percent != reported)
                {
                    reported = percent;
                    progress?.Report(percent);
                }
            }
        }
    }

    public static void LaunchSilentInstaller(string installerPath)
    {
        Process.Start(new ProcessStartInfo(installerPath, "/VERYSILENT /SUPPRESSMSGBOXES")
        {
            UseShellExecute = true
        });
    }
}
