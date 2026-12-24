using System.Net;

namespace ZachJohnson.Promptu.Tests;

public class PromptuHttpTests
{
    private const string Url = "https://example.test/update";

    private sealed class Handler(Func<HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<HttpMethod> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Requests.Add(request.Method);
            return Task.FromResult(respond());
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DownloadReportsProgressWithOrWithoutContentLength(bool knownLength)
    {
        var bytes = new byte[160 * 1024];
        bytes[^1] = 42;
        var content = new ByteArrayContent(bytes);
        if (!knownLength) content.Headers.ContentLength = null;
        var handler = new Handler(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        using var client = new HttpClient(handler);
        var updates = new List<int>();
        var indicator = new ProgressIndicator();
        indicator.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(ProgressIndicator.ProgressPercentage))
                updates.Add(indicator.ProgressPercentage);
        };

        using var stream = PromptuHttp.Download(client, Url, indicator);
        Assert.Equal(HttpMethod.Get, Assert.Single(handler.Requests));
        Assert.Equal(0, stream.Position);
        Assert.Equal(bytes, stream.ToArray());
        Assert.Equal(0, updates.First());
        Assert.Equal(100, updates.Last());
        Assert.All(updates, percent => Assert.InRange(percent, 0, 100));
        Assert.Equal(knownLength, updates.Contains(50));
    }

    [Fact]
    public void MetadataCanBeReadAfterTheResponseIsDisposed()
    {
        using var client = new HttpClient(new Handler(() => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("1.0.0.0|https://example.test/package")
        }));
        using var reader = new StreamReader(PromptuHttp.Download(client, Url));
        Assert.Equal("1.0.0.0|https://example.test/package", reader.ReadToEnd());
    }

    [Theory]
    [InlineData("timeout")]
    [InlineData("network")]
    [InlineData("http")]
    public void DownloadUsesExistingUpdaterErrorHandling(string failure)
    {
        using var client = new HttpClient(new Handler(() => failure switch
        {
            "timeout" => throw new TaskCanceledException(),
            "network" => throw new HttpRequestException(),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound)
        }));
        var error = Assert.Throws<WebException>(() => PromptuHttp.Download(client, Url));
        Assert.NotNull(error.InnerException);
    }

    [Fact]
    public void ProxyConfigurationIsScopedToTheClient()
    {
        using var direct = PromptuHttp.CreateHandler(new ProxySettings());
        using var system = PromptuHttp.CreateHandler(new ProxySettings { Mode = ProxyMode.FromIE });
        using var custom = PromptuHttp.CreateHandler(new ProxySettings(ProxyMode.CustomSettings, "http://example.test:8080", null, "tester"));
        Assert.False(direct.UseProxy);
        Assert.True(system.UseProxy);
        Assert.Null(system.Proxy);
        var proxy = Assert.IsType<WebProxy>(custom.Proxy);
        Assert.Equal(8080, proxy.Address.Port);
        Assert.Equal("tester", Assert.IsType<NetworkCredential>(proxy.Credentials).UserName);
    }
}
