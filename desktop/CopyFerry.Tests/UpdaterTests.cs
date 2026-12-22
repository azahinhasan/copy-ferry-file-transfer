using CopyFerry.Core.Updates;
using System.Net;
using System.Text;

namespace CopyFerry.Tests;

public class UpdaterTests
{
    [Fact]
    public void Reads_the_version_from_the_tag_redirect()
    {
        var r = Updater.FromTagUrl(new Uri("https://github.com/o/r/releases/tag/v1.2.0"))!;
        Assert.Equal(new Version(1, 2, 0), r.Version);
        Assert.Equal("https://github.com/azahinhasan/copy-ferry-file-transfer/releases/download/v1.2.0/CopyFerry-Setup-1.2.0.exe", r.AssetUrl(r.SetupName));
        Assert.Null(Updater.FromTagUrl(new Uri("https://github.com/o/r/releases"))); // no release yet
    }

    [Fact]
    public void Compares_major_minor_patch()
    {
        var r = new Release(new Version(1, 2, 0), "v1.2.0");
        Assert.True(Updater.IsNewer(r, new Version(1, 1, 9, 0)));
        Assert.False(Updater.IsNewer(r, new Version(1, 2, 0, 0)));
        Assert.False(Updater.IsNewer(r, new Version(1, 10, 0)));
    }

    [Fact]
    public async Task Download_writes_the_file_and_an_empty_one_is_refused()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".exe");
        using (var http = new HttpClient(new Fixed(Encoding.UTF8.GetBytes("hello"))))
            await Updater.DownloadAsync(http, "https://x/a", path);
        Assert.Equal("hello", File.ReadAllText(path));
        File.Delete(path);

        using (var empty = new HttpClient(new Fixed([])))
            await Assert.ThrowsAsync<InvalidDataException>(() => Updater.DownloadAsync(empty, "https://x/a", path));
        Assert.False(File.Exists(path));
    }

    sealed class Fixed(byte[] body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) });
    }
}
