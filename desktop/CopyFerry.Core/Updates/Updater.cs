using System.Net;

namespace CopyFerry.Core.Updates;

/// <summary>The latest GitHub release: "v1.2.0" in Tag, 1.2.0 in Version.</summary>
public sealed record Release(Version Version, string Tag)
{
    public string AssetUrl(string name) => $"{Updater.Repo}/releases/download/{Tag}/{name}";

    /// <summary>The build names the installer after the version, and the tag is "v" plus that version.</summary>
    public string SetupName => $"CopyFerry-Setup-{Tag.TrimStart('v', 'V')}.exe";
}

/// <summary>
/// In-app updates from the latest GitHub release, which carries CopyFerry-Setup-<version>.exe and CopyFerry-<version>.apk.
/// Uses github.com links, not the API: the API allows 60 calls an hour per IP, which shared IPs use up.
/// The repo must be public: the apps read it without signing in.
/// </summary>
public static class Updater
{
    public const string Repo = "https://github.com/azahinhasan/copy-ferry-file-transfer";
    public const string ReleasesPage = Repo + "/releases/latest";

    public static HttpClient CreateClient()
    {
        var http = new HttpClient();
        http.DefaultRequestHeaders.UserAgent.ParseAdd("CopyFerry-Updater");
        return http;
    }

    /// <summary>releases/latest redirects to releases/tag/v1.2.0; anything else (no release yet) is null.</summary>
    public static Release? FromTagUrl(Uri? url)
    {
        var path = url?.AbsolutePath ?? "";
        var i = path.IndexOf("/releases/tag/", StringComparison.Ordinal);
        if (i < 0) return null;
        var tag = Uri.UnescapeDataString(path[(i + "/releases/tag/".Length)..]);
        return Version.TryParse(tag.TrimStart('v', 'V'), out var v) ? new Release(v, tag) : null;
    }

    /// <summary>Compares major.minor.patch only, so 1.0.0 and 1.0.0.0 count as the same.</summary>
    public static bool IsNewer(Release r, Version current) => Plain(r.Version) > Plain(current);

    static Version Plain(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));

    /// <summary>Null when there is no release (or the repo is private). Throws HttpRequestException when offline.</summary>
    public static async Task<Release?> LatestAsync(HttpClient http, CancellationToken ct = default)
    {
        using var res = await http.SendAsync(new HttpRequestMessage(HttpMethod.Head, ReleasesPage), ct);
        if (res.StatusCode == HttpStatusCode.NotFound) return null;
        res.EnsureSuccessStatusCode();
        return FromTagUrl(res.RequestMessage?.RequestUri);
    }

    /// <summary>
    /// Streams the asset to <paramref name="path"/>, reporting 0..1. Throws InvalidDataException, and deletes
    /// the file, when it is shorter than the server said.
    /// </summary>
    public static async Task DownloadAsync(HttpClient http, string url, string path, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        using var res = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        res.EnsureSuccessStatusCode();
        var total = res.Content.Headers.ContentLength ?? 0;
        long done = 0;
        try
        {
            await using var src = await res.Content.ReadAsStreamAsync(ct);
            await using var dst = File.Create(path);
            var buf = new byte[256 * 1024];
            int n;
            while ((n = await src.ReadAsync(buf, ct)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, n), ct);
                done += n;
                if (total > 0) progress?.Report((double)done / total);
            }
        }
        catch { File.Delete(path); throw; }
        if (done == 0 || (total > 0 && done != total))
        {
            File.Delete(path);
            throw new InvalidDataException("The download is incomplete.");
        }
    }
}
