using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace ZachJohnson.Promptu;

internal static class PromptuHttp
{
    internal static HttpClient Create(string userAgent, ProxySettings settings)
    {
        var client = new HttpClient(CreateHandler(settings));
        client.DefaultRequestHeaders.UserAgent.ParseAdd(userAgent);
        return client;
    }

    internal static HttpClientHandler CreateHandler(ProxySettings settings)
    {
        var handler = new HttpClientHandler
        {
            UseProxy = settings.Mode != ProxyMode.NoProxy,
            DefaultProxyCredentials = CredentialCache.DefaultCredentials
        };
        if (settings.Mode != ProxyMode.CustomSettings || string.IsNullOrWhiteSpace(settings.Address))
            return handler;

        try
        {
            handler.Proxy = new WebProxy(settings.Address, true)
            {
                Credentials = string.IsNullOrEmpty(settings.Username)
                    ? CredentialCache.DefaultCredentials
                    : new NetworkCredential(settings.Username, settings.Password)
            };
        }
        catch (UriFormatException)
        {
            // Keep the system proxy when a legacy custom address cannot be parsed.
        }
        return handler;
    }

    // Keep the updater's synchronous entry points and WebException handling while
    // streaming the response with a timeout that also covers reads after headers.
    internal static MemoryStream Download(HttpClient client, string url, IIndicatesProgress progress = null)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
            throw new WebException("Expected an HTTP or HTTPS update URL.");

        try
        {
            return DownloadAsync(client, uri, progress).GetAwaiter().GetResult();
        }
        catch (Exception error) when (error is HttpRequestException or IOException or OperationCanceledException)
        {
            throw new WebException(error.Message, error);
        }
    }

    private static async Task<MemoryStream> DownloadAsync(HttpClient client, Uri uri, IIndicatesProgress progress)
    {
        using var timeout = new CancellationTokenSource(client.Timeout);
        using var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, timeout.Token)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var input = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
        var output = new MemoryStream();
        if (progress == null)
        {
            await input.CopyToAsync(output, timeout.Token).ConfigureAwait(false);
        }
        else
        {
            long? length = response.Content.Headers.ContentLength;
            string format = length.HasValue
                ? Localization.Promptu.UpdateDownloadProgressFormatWithTotalLength.Replace("[1]", (length.Value / 1024).ToString(CultureInfo.CurrentCulture))
                : Localization.Promptu.UpdateDownloadProgressFormat;
            progress.ProgressPercentage = 0;
            progress.StatusMessage = string.Format(CultureInfo.CurrentCulture, format, 0);
            byte[] buffer = new byte[81920];
            int read;
            while ((read = await input.ReadAsync(buffer, timeout.Token).ConfigureAwait(false)) > 0)
            {
                output.Write(buffer, 0, read);
                if (length > 0) progress.ProgressPercentage = (int)Math.Min(100, output.Length * 100 / length.Value);
                progress.StatusMessage = string.Format(CultureInfo.CurrentCulture, format, output.Length / 1024);
            }
            progress.ProgressPercentage = 100;
        }

        output.Position = 0;
        return output;
    }
}
