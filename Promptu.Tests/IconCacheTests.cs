using System.Drawing;
using System.Net;
using System.Xml;

namespace ZachJohnson.Promptu.Tests;

public sealed class IconCacheTests : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("Promptu.Icons-");
    private string IconPath => Path.Combine(directory.FullName, "example.ico");
    private string MetadataPath => Path.Combine(directory.FullName, "404.xml");
    private static readonly Uri Target = new("https://example.test:8443/folder/page?query=hello#section");

    public void Dispose() => directory.Delete(recursive: true);

    private sealed class Handler(Func<HttpResponseMessage> respond) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public Uri LastUri { get; private set; }
        public DateTimeOffset? IfModifiedSince { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Calls++;
            LastUri = request.RequestUri;
            IfModifiedSince = request.Headers.IfModifiedSince;
            return Task.FromResult(respond());
        }
    }

    private static HttpResponseMessage Ok(byte[] body) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(body) };

    private sealed class WindowsFactAttribute : FactAttribute
    {
        public WindowsFactAttribute()
        {
            if (!OperatingSystem.IsWindows()) Skip = "Requires the Windows image decoder.";
        }
    }

    [WindowsFact]
    public async Task RealIcoAndPngSurviveBadFilesAndDisplayFailures()
    {
        var orders = new Queue<IconLoadOrder>();
        File.WriteAllBytes(IconPath, [0, 0, 1, 0, 3, 0]);
        orders.Enqueue(new CommandIconLoadOrder(IconPath, false, 0));
        foreach (var name in new[] { "Promptu.ico", "Promptu.png", "Promptu.ico" })
        {
            var file = Path.Combine(directory.FullName, orders.Count + ".ico");
            File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", name), file);
            orders.Enqueue(new CommandIconLoadOrder(file, false, orders.Count));
        }

        var widths = new List<int>();
        await IconLoadOrder.ProcessAsync(orders, IconSize.Large, () => true, (_, bitmap) =>
        {
            widths.Add(bitmap.Width);
            if (widths.Count == 1) throw new InvalidOperationException("display failed");
        });
        Assert.Equal(new[] { 32, 16, 32 }, widths);
        foreach (var file in directory.GetFiles()) file.Delete();
        Assert.Empty(directory.GetFiles());
    }

    [Fact]
    public void HtmlAtFaviconAddressDoesNotBecomeACachedIcon()
    {
        var handler = new Handler(() => Ok("<html>missing</html>"u8.ToArray()));
        using var cache = new FaviconCache(new HttpClient(handler), new(MetadataPath),
            bytes => { using var image = IconCache.Decode(bytes); });
        cache.Refresh(Target, IconPath);
        Assert.Equal(1, handler.Calls);
        Assert.False(File.Exists(IconPath));
        Assert.Throws<InvalidDataException>(() => IconCache.Decode("<html>missing</html>"u8.ToArray()));
    }

    [Fact]
    public void OversizedFileIsRejectedBeforeDecoding()
    {
        File.WriteAllBytes(IconPath, new byte[IconCache.MaxBytes + 1]);
        Assert.Throws<InvalidDataException>(() => IconCache.Read(IconPath));
    }

    private sealed class ReadOrder(Action read) : IconLoadOrder(0)
    {
        public override Bitmap Read(IconSize size)
        {
            read();
            return null;
        }
    }

    [Fact]
    public async Task BrokenIconsDoNotStopTheSuggestionQueue()
    {
        var orders = new Queue<IconLoadOrder>();
        bool finished = false;
        File.WriteAllBytes(IconPath, []);
        orders.Enqueue(new CommandIconLoadOrder(IconPath, false, 0));
        orders.Enqueue(new CommandIconLoadOrder(IconPath + ".missing", false, 1));
        orders.Enqueue(new ReadOrder(() => throw new ArgumentException("invalid ICO")));
        orders.Enqueue(new ReadOrder(() => throw new OutOfMemoryException("invalid GDI+ image")));
        orders.Enqueue(new ReadOrder(() => throw new UnauthorizedAccessException()));
        orders.Enqueue(new ReadOrder(() => finished = true));
        int updates = 0;
        await IconLoadOrder.ProcessAsync(orders, IconSize.Large, () => true, (_, _) => updates++);
        Assert.True(finished);
        Assert.Equal(0, updates);
    }

    [Fact]
    public async Task ChangingTheFilterAbandonsTheOldQueue()
    {
        bool current = true;
        int reads = 0;
        var orders = new Queue<IconLoadOrder>();
        orders.Enqueue(new ReadOrder(() => current = false));
        orders.Enqueue(new ReadOrder(() => reads++));
        await IconLoadOrder.ProcessAsync(orders, IconSize.Large, () => current, (_, _) => { });
        Assert.Equal(0, reads);
        Assert.Single(orders);
    }

    [Fact]
    public void InterruptedWriteLeavesPreviousIconIntactAndNoTemporaryFile()
    {
        File.WriteAllText(IconPath, "old");
        Assert.Throws<IOException>(() => IconCache.Replace(IconPath, stream =>
        {
            stream.WriteByte(7);
            throw new IOException("write failed");
        }));
        Assert.Equal("old", File.ReadAllText(IconPath));
        Assert.Single(directory.GetFiles());
    }

    [Fact]
    public void BadDownloadDoesNotPoisonTheCacheOrBlockTheNextIcon()
    {
        File.WriteAllText(IconPath, "last good icon");
        File.SetLastWriteTimeUtc(IconPath, DateTime.UtcNow.AddDays(-10));
        var handler = new Handler(() => Ok([1, 2, 3]));
        int attempts = 0;
        using var cache = new FaviconCache(new HttpClient(handler), new(MetadataPath), _ =>
        {
            if (++attempts == 1) throw new InvalidDataException("decoder failed");
        });
        cache.Refresh(Target, IconPath);
        Assert.NotNull(handler.IfModifiedSince);
        Assert.Equal("last good icon", File.ReadAllText(IconPath));
        var next = Path.Combine(directory.FullName, "next.ico");
        cache.Refresh(Target, next);
        Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(next));
        Assert.Equal(new Uri("https://example.test:8443/favicon.ico"), handler.LastUri);
        Assert.Null(handler.IfModifiedSince);
        cache.Refresh(Target, next);
        Assert.Equal(2, handler.Calls);
    }

    [Theory]
    [InlineData("timeout")]
    [InlineData("network")]
    [InlineData("server error")]
    [InlineData("partial")]
    [InlineData("empty")]
    [InlineData("oversize")]
    public void UnusableResponsesNeverReachTheDecoder(string failure)
    {
        var handler = new Handler(() => failure switch
        {
            "timeout" => throw new TaskCanceledException(),
            "network" => throw new HttpRequestException(),
            "server error" => new(HttpStatusCode.InternalServerError),
            "partial" => new(HttpStatusCode.PartialContent) { Content = new ByteArrayContent([1]) },
            "empty" => Ok([]),
            _ => Ok(new byte[IconCache.MaxBytes + 1])
        });
        bool decoded = false;
        using var cache = new FaviconCache(new HttpClient(handler), new(MetadataPath), _ => decoded = true);
        cache.Refresh(Target, IconPath);
        Assert.Equal(1, handler.Calls);
        Assert.False(decoded);
        Assert.Empty(directory.GetFiles());
    }

    [Fact]
    public void MissingFaviconIsRememberedAcrossRefreshes()
    {
        var handler = new Handler(() => new(HttpStatusCode.NotFound));
        var missing = new LastModifiedDictionary(MetadataPath);
        using var cache = new FaviconCache(new HttpClient(handler), missing, _ => { });
        cache.Refresh(Target, IconPath);
        cache.Refresh(Target, IconPath);
        Assert.Equal(1, handler.Calls);
        Assert.False(File.Exists(IconPath));
        missing.Save();
        var restored = new LastModifiedDictionary(MetadataPath);
        restored.Reload();
        Assert.True(restored.TryGetValue("example", out _));
    }

    [Fact]
    public void NotModifiedRetainsIconAndRestartsFreshnessWindow()
    {
        File.WriteAllText(IconPath, "old");
        File.SetLastWriteTimeUtc(IconPath, DateTime.UtcNow.AddDays(-9));
        var handler = new Handler(() => new(HttpStatusCode.NotModified));
        using var cache = new FaviconCache(new HttpClient(handler), new(MetadataPath), _ => { });
        cache.Refresh(Target, IconPath);
        cache.Refresh(Target, IconPath);
        Assert.Equal(1, handler.Calls);
        Assert.Equal("old", File.ReadAllText(IconPath));
    }

    [Fact]
    public void InaccessibleCacheDirectoryDoesNotStopLaterRefreshes()
    {
        File.WriteAllText(IconPath, "file blocking directory creation");
        var missing = new LastModifiedDictionary(Path.Combine(IconPath, "404.xml"));
        missing.Save();
        using var cache = new FaviconCache(new HttpClient(new Handler(() => Ok([1]))), missing, _ => { });
        cache.Refresh(Target, Path.Combine(IconPath, "blocked.ico"));
        string next = Path.Combine(directory.FullName, "other.ico");
        cache.Refresh(Target, next);
        Assert.True(File.Exists(next));
        Assert.Equal("file blocking directory creation", File.ReadAllText(IconPath));
    }

    [Fact]
    public void InvalidTimestampDoesNotHideValidEntries()
    {
        File.WriteAllText(MetadataPath, """
            <Items><Item id="bad" lastModified="4611686018427387903"/><Item id="ok" lastModified="1"/></Items>
            """);
        var missing = new LastModifiedDictionary(MetadataPath);
        missing.Reload();
        Assert.False(missing.TryGetValue("bad", out _));
        Assert.True(missing.TryGetValue("ok", out _));
    }

    [Fact]
    public void ConcurrentRefreshesCanSaveAndUpdateMetadata()
    {
        var missing = new LastModifiedDictionary(MetadataPath);
        Parallel.For(0, 32, i =>
        {
            missing.Set($"site-{i}", DateTime.Now);
            if (i % 2 == 0) missing.Remove($"site-{i}");
            missing.Save();
        });
        var saved = new XmlDocument();
        saved.Load(MetadataPath);
        Assert.Equal(16, saved.DocumentElement.ChildNodes.Count);
        Assert.Single(directory.GetFiles());
    }
}
