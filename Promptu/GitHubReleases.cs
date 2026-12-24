using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Semver;
using ZachJohnson.Promptu.Updates;

namespace ZachJohnson.Promptu;

internal sealed record PromptuRelease(string Tag, SemVersion Version)
{
    internal UpdateAsset Asset { get; init; }
    // Never pass a URL supplied by release metadata to the Windows shell.
    public string PageUrl => "https://github.com/jayhill/promptu/releases/tag/" + Uri.EscapeDataString(Tag);
}

internal static class GitHubReleases
{
    private const string Endpoint = "https://api.github.com/repos/jayhill/promptu/releases";
    private const int PageSize = 100;

    internal static async Task<PromptuRelease> FindUpdateAsync(HttpClient client, string currentVersion,
        bool includePrereleases, CancellationToken cancellationToken = default, string package = null)
    {
        var current = SemVersion.Parse(currentVersion);
        includePrereleases |= current.IsPrerelease;
        PromptuRelease latest = null;

        // GitHub orders releases by date. Backports can come after newer versions.
        for (int page = 1; ; page++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"{Endpoint}?per_page={PageSize}&page={page}");
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false));
            if (json.RootElement.ValueKind != JsonValueKind.Array) throw new JsonException("Expected a GitHub release list.");

            foreach (var item in json.RootElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object ||
                    !item.TryGetProperty("draft", out var draft) || draft.ValueKind != JsonValueKind.False ||
                    !item.TryGetProperty("prerelease", out var preview) || preview.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ||
                    !item.TryGetProperty("tag_name", out var name) || name.ValueKind != JsonValueKind.String)
                    continue;

                string tag = name.GetString();
                if (!SemVersion.TryParse(tag.StartsWith('v') ? tag[1..] : tag, out var version)) continue;
                if (!includePrereleases && (preview.GetBoolean() || version.IsPrerelease)) continue;
                if (version.ComparePrecedenceTo(latest?.Version ?? current) > 0)
                    latest = new PromptuRelease(tag, version) { Asset = UpdateAsset.Find(item, tag, version.ToString(), package) };
            }

            if (json.RootElement.GetArrayLength() < PageSize) return latest;
        }
    }
}
