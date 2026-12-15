using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;

namespace NMCInjector;

public sealed record DownloadedPlugin(
    string ReleaseTag,
    string AssetName,
    string FilePath,
    string Sha256,
    bool PublisherDigestVerified);

public sealed class GitHubReleaseClient
{
    private const string ReleaseApiUrl =
        "https://api.github.com/repos/notmonk1/notmonk.client/releases/latest";

    private static readonly HttpClient Http = CreateHttpClient();

    public async Task<string> GetLatestDescriptionAsync()
    {
        using JsonDocument release = JsonDocument.Parse(
            await Http.GetStringAsync(ReleaseApiUrl));

        string? body = GetOptionalString(release.RootElement, "body");

        return string.IsNullOrWhiteSpace(body)
            ? "The latest release has no description."
            : body.Replace("\r\n", "\n").Trim();
    }

    public async Task<DownloadedPlugin> DownloadLatestPluginAsync(
        CancellationToken cancellationToken = default)
    {
        using HttpResponseMessage releaseResponse = await Http.GetAsync(
            ReleaseApiUrl,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);

        releaseResponse.EnsureSuccessStatusCode();

        await using Stream releaseStream = await releaseResponse.Content.ReadAsStreamAsync(
            cancellationToken);

        using JsonDocument releaseDocument = await JsonDocument.ParseAsync(
            releaseStream,
            cancellationToken: cancellationToken);

        JsonElement releaseRoot = releaseDocument.RootElement;
        string releaseTag = GetRequiredString(releaseRoot, "tag_name");

        if (!releaseRoot.TryGetProperty("assets", out JsonElement assets) ||
            assets.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException(
                "The latest GitHub release does not contain an asset list.");
        }

        JsonElement[] matchingAssets = assets
            .EnumerateArray()
            .Where(IsNotMonkClientDll)
            .ToArray();

        if (matchingAssets.Length == 0)
        {
            string availableAssets = string.Join(
                ", ",
                assets.EnumerateArray()
                    .Select(asset => GetOptionalString(asset, "name"))
                    .Where(name => !string.IsNullOrWhiteSpace(name)));

            throw new FileNotFoundException(
                "The latest release does not contain a recognizable NotMonk.Client DLL. " +
                $"Published assets: {(availableAssets.Length == 0 ? "none" : availableAssets)}");
        }

        if (matchingAssets.Length > 1)
        {
            string names = string.Join(
                ", ",
                matchingAssets.Select(asset => GetOptionalString(asset, "name")));

            throw new InvalidDataException(
                "The latest release contains multiple matching DLLs. " +
                $"Refusing to guess: {names}");
        }

        JsonElement selectedAsset = matchingAssets[0];
        string assetName = GetRequiredString(selectedAsset, "name");
        string downloadUrl = GetRequiredString(selectedAsset, "browser_download_url");
        string? publishedDigest = GetOptionalString(selectedAsset, "digest");

        ValidateDownloadUrl(downloadUrl);

        string downloadDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "NMCInjector");

        Directory.CreateDirectory(downloadDirectory);

        string destinationPath = Path.Combine(
            downloadDirectory,
            $"NotMonk.Client-{Guid.NewGuid():N}.part");

        try
        {
            using HttpResponseMessage downloadResponse = await Http.GetAsync(
                downloadUrl,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);

            downloadResponse.EnsureSuccessStatusCode();

            if (downloadResponse.Content.Headers.ContentLength is long contentLength &&
                contentLength > 100 * 1024 * 1024)
            {
                throw new InvalidDataException(
                    "The release DLL is unexpectedly large (over 100 MB).");
            }

            await using Stream input = await downloadResponse.Content.ReadAsStreamAsync(
                cancellationToken);

            await using (var output = new FileStream(
                destinationPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 81920,
                useAsync: true))
            {
                await input.CopyToAsync(output, cancellationToken);
            }

            ValidateManagedPluginFile(destinationPath);

            string sha256 = await ComputeSha256Async(
                destinationPath,
                cancellationToken);

            bool digestVerified = VerifyPublishedDigest(
                publishedDigest,
                sha256);

            string finalPath = Path.Combine(downloadDirectory, "NotMonk.Client.dll");
            File.Move(destinationPath, finalPath, overwrite: true);

            return new DownloadedPlugin(
                releaseTag,
                assetName,
                finalPath,
                sha256,
                digestVerified);
        }
        catch
        {
            if (File.Exists(destinationPath))
            {
                File.Delete(destinationPath);
            }

            throw;
        }
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient
        {
            Timeout = TimeSpan.FromMinutes(3)
        };

        client.DefaultRequestHeaders.UserAgent.Add(
            new ProductInfoHeaderValue("NMCInjector", "1.0"));

        client.DefaultRequestHeaders.Accept.Add(
            new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));

        client.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");

        return client;
    }

    private static bool IsNotMonkClientDll(JsonElement asset)
    {
        string? name = GetOptionalString(asset, "name");

        if (string.IsNullOrWhiteSpace(name) ||
            !name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string normalizedName = new string(
            Path.GetFileNameWithoutExtension(name)
                .Where(char.IsLetterOrDigit)
                .ToArray());

        return normalizedName.Equals(
            "NotMonkClient",
            StringComparison.OrdinalIgnoreCase);
    }

    private static void ValidateDownloadUrl(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out Uri? uri) ||
            uri.Scheme != Uri.UriSchemeHttps ||
            !(uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) ||
              uri.Host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidDataException(
                "GitHub returned an unexpected release download URL.");
        }
    }

    private static void ValidateManagedPluginFile(string path)
    {
        var fileInfo = new FileInfo(path);

        if (!fileInfo.Exists || fileInfo.Length < 256)
        {
            throw new InvalidDataException(
                "The downloaded file is empty or too small to be a valid plugin DLL.");
        }

        using var stream = File.OpenRead(path);
        int firstByte = stream.ReadByte();
        int secondByte = stream.ReadByte();

        if (firstByte != 'M' || secondByte != 'Z')
        {
            throw new InvalidDataException(
                "The downloaded asset does not have a Windows/.NET assembly header.");
        }
    }

    private static async Task<string> ComputeSha256Async(
        string path,
        CancellationToken cancellationToken)
    {
        await using FileStream stream = File.OpenRead(path);
        byte[] hash = await SHA256.HashDataAsync(stream, cancellationToken);
        return Convert.ToHexString(hash);
    }

    private static bool VerifyPublishedDigest(
        string? publishedDigest,
        string actualSha256)
    {
        if (string.IsNullOrWhiteSpace(publishedDigest))
        {
            return false;
        }

        const string prefix = "sha256:";

        if (!publishedDigest.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException(
                "GitHub provided a release digest using an unsupported algorithm.");
        }

        string expected = publishedDigest[prefix.Length..];

        if (!CryptographicOperations.FixedTimeEquals(
            Convert.FromHexString(expected),
            Convert.FromHexString(actualSha256)))
        {
            throw new InvalidDataException(
                "The downloaded DLL failed GitHub's published SHA-256 digest check.");
        }

        return true;
    }

    private static string GetRequiredString(JsonElement element, string propertyName)
    {
        string? value = GetOptionalString(element, propertyName);

        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidDataException(
                $"The GitHub release response is missing '{propertyName}'.");
        }

        return value;
    }

    private static string? GetOptionalString(JsonElement element, string propertyName)
    {
        return element.TryGetProperty(propertyName, out JsonElement property) &&
            property.ValueKind == JsonValueKind.String
                ? property.GetString()
                : null;
    }
}
