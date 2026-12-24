using System;
using System.IO;
using System.Net;
using System.Net.Http;

namespace ZachJohnson.Promptu;

internal sealed class FaviconCache : IDisposable
{
    private readonly HttpClient client;
    private readonly LastModifiedDictionary missing;
    private readonly Action<byte[]> validate;

    internal FaviconCache(HttpClient client, LastModifiedDictionary missing, Action<byte[]> validate)
    {
        this.client = client;
        this.missing = missing;
        this.validate = validate;
        client.MaxResponseContentBufferSize = IconCache.MaxBytes;
    }

    internal static FaviconCache Create(LastModifiedDictionary missing, bool userInitiated)
    {
        FaviconCache cache = null;
        IconCache.Try("proxy setup", () =>
        {
            using var settings = Updater.GetFaviconWebClient();
            var handler = new HttpClientHandler { Proxy = settings.Proxy, UseProxy = settings.Proxy != null };
            var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(userInitiated ? 2 : 8) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd(settings.UserAgent);
            cache = new FaviconCache(http, missing, bytes => { using var image = IconCache.Decode(bytes); });
        });
        return cache;
    }

    internal void Refresh(Uri target, string path)
    {
        IconCache.Try("favicon refresh", () => RefreshCore(target, path));
    }

    private void RefreshCore(Uri target, string path)
    {
        string key = Path.GetFileNameWithoutExtension(path);
        DateTime? modified = File.Exists(path) ? File.GetLastWriteTime(path) : null;
        if (missing.TryGetValue(key, out var lastMiss)) modified = lastMiss;
        if (modified > DateTime.Now.AddDays(-7)) return;

        var uri = new UriBuilder(target.Scheme, target.Host, target.Port, "/favicon.ico").Uri;
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        if (modified.HasValue) request.Headers.IfModifiedSince = modified.Value;

        // Runs on the cache worker. Buffer the complete, size-limited response under
        // the request timeout before opening a file or calling the image decoder.
        using var response = client.SendAsync(request).GetAwaiter().GetResult();
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.NotModified)
        {
            if (File.Exists(path)) File.SetLastWriteTime(path, DateTime.Now);
            else missing.Set(key, DateTime.Now);
            return;
        }

        if (response.StatusCode != HttpStatusCode.OK) return;
        byte[] bytes = response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
        if (bytes.Length is 0 or > IconCache.MaxBytes) return;
        validate(bytes);
        IconCache.Replace(path, output => output.Write(bytes));
        missing.Remove(key);
    }

    public void Dispose() => client.Dispose();
}
