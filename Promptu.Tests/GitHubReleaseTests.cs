using System.Net;
using System.Text.Json;

namespace ZachJohnson.Promptu.Tests;

public class GitHubReleaseTests
{
    private sealed class Feed(params string[] pages) : HttpMessageHandler
    {
        public List<Uri> Requests { get; } = [];
        public HttpStatusCode Status { get; init; } = HttpStatusCode.OK;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Requests.Add(request.RequestUri);
            return Task.FromResult(new HttpResponseMessage(Status)
            {
                Content = new StringContent(pages[Requests.Count - 1])
            });
        }
    }

    private static string Release(string tag, bool preview = false, bool draft = false) =>
        JsonSerializer.Serialize(new { tag_name = tag, prerelease = preview, draft, html_url = "https://example.test/other" });

    [Theory]
    [InlineData("1.0.0", "v1.0.1", true)]
    [InlineData("1.0.0", "1.0.1", true)]
    [InlineData("1.0.0", "v1.0.0", false)]
    [InlineData("1.0.0", "v1.0.0+build.2", false)]
    [InlineData("1.0.0", "v0.9.9", false)]
    [InlineData("1.0.0", "v2.0.0-beta.1", false)]
    [InlineData("1.1.0-beta.2", "v1.1.0-beta.10", true)]
    [InlineData("1.1.0-beta.1", "v1.1.0", true)]
    [InlineData("1.1.0-rc.1", "v1.1.0-beta.3", false)]
    [InlineData("1.0.0", "nightly", false)]
    [InlineData("1.0.0", "v2.0.0/other", false)]
    public async Task ComparesSemanticVersions(string installed, string tag, bool expected)
    {
        using var client = new HttpClient(new Feed("[" + Release(tag) + "]"));
        var update = await GitHubReleases.FindUpdateAsync(client, installed, false);
        Assert.Equal(expected, update != null);
        if (expected) Assert.Equal("https://github.com/jayhill/promptu/releases/tag/" + tag, update.PageUrl);
    }

    [Theory]
    [InlineData("1.0.0", false, "v1.10.0")]
    [InlineData("1.0.0", true, "v2.0.0-beta.1")]
    [InlineData("1.1.0-rc.1", false, "v2.0.0-beta.1")]
    public async Task PicksHighestEligibleReleaseRegardlessOfDate(string current, bool previews, string expected)
    {
        var page = string.Join(",", Release("v1.9.0"), Release("v3.0.0", draft: true),
            Release("v1.10.0"), Release("v2.0.0-beta.1", preview: true), Release("v1.11.0", preview: true));
        using var client = new HttpClient(new Feed("[" + page + "]"));
        var update = await GitHubReleases.FindUpdateAsync(client, current, previews);
        Assert.Equal(expected, update.Tag);
    }

    [Fact]
    public async Task SearchesLaterPagesForStableReleases()
    {
        var page = string.Join(",", Enumerable.Repeat(Release("v3.0.0-beta.1", preview: true), 100));
        var feed = new Feed("[" + page + "]", "[" + Release("v1.4.0") + "]");
        using var client = new HttpClient(feed);
        var update = await GitHubReleases.FindUpdateAsync(client, "1.0.0", false);
        Assert.Equal("v1.4.0", update.Tag);
        Assert.Equal(new[] {
            "https://api.github.com/repos/jayhill/promptu/releases?per_page=100&page=1",
            "https://api.github.com/repos/jayhill/promptu/releases?per_page=100&page=2"
        }, feed.Requests.Select(uri => uri.AbsoluteUri));
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("[null, {}, {\"tag_name\":\"v9.0.0\"}]")]
    public async Task EmptyOrIncompleteListingsDoNotOfferAnUpdate(string json)
    {
        using var client = new HttpClient(new Feed(json));
        Assert.Null(await GitHubReleases.FindUpdateAsync(client, "1.0.0", true));
    }

    [Fact]
    public async Task RateLimitsAreNotReportedAsUpToDate()
    {
        using var client = new HttpClient(new Feed("[]") { Status = HttpStatusCode.TooManyRequests });
        await Assert.ThrowsAsync<HttpRequestException>(() => GitHubReleases.FindUpdateAsync(client, "1.0.0", false));
    }

    [Fact]
    public async Task MalformedResponseIsNotReportedAsUpToDate()
    {
        using var client = new HttpClient(new Feed("{}"));
        await Assert.ThrowsAsync<JsonException>(() => GitHubReleases.FindUpdateAsync(client, "1.0.0", false));
    }
}
