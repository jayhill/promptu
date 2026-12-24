using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ZachJohnson.Promptu.Updates;

internal sealed record UpdateAsset(string Name, string Tag, string Version, string Digest, int Size)
{
    internal const int MaxDownload = 128 * 1024 * 1024;

    internal static string InstalledPackage(string root)
    {
        bool compact = File.Exists(Path.Combine(root, "Common", "ref", "Promptu.dll"));
        bool standalone = File.Exists(Path.Combine(root, "coreclr.dll"));
        if (compact == standalone || File.Exists(Path.Combine(root, "Promptu.dll")) != standalone) return null;
        string arch = RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();
        return $"win-{arch}-" + (compact ? "compact" : "standalone");
    }

    internal static UpdateAsset Find(JsonElement release, string tag, string version, string package)
    {
        if (package == null || !release.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
            return null;

        string expected = $"promptu-{version}-{package}.zip";
        foreach (var asset in assets.EnumerateArray())
        {
            if (asset.ValueKind != JsonValueKind.Object || !asset.TryGetProperty("name", out var name) ||
                name.ValueKind != JsonValueKind.String || name.GetString() != expected ||
                !asset.TryGetProperty("size", out var size) || size.ValueKind != JsonValueKind.Number ||
                !size.TryGetInt32(out int length) || length is <= 0 or > MaxDownload ||
                !asset.TryGetProperty("digest", out var hash) || hash.ValueKind != JsonValueKind.String) continue;

            string digest = hash.GetString();
            if (digest.Length == 71 && digest.StartsWith("sha256:", StringComparison.Ordinal) &&
                Array.TrueForAll(digest[7..].ToCharArray(), char.IsAsciiHexDigit))
                return new UpdateAsset(expected, tag, version, digest[7..], length);
        }
        return null;
    }

    internal async Task StageAsync(HttpClient client, string directory, CancellationToken token)
    {
        string url = $"https://github.com/jayhill/promptu/releases/download/{Uri.EscapeDataString(Tag)}/{Uri.EscapeDataString(Name)}";
        client.MaxResponseContentBufferSize = Size;
        byte[] bytes = await client.GetByteArrayAsync(url, token).ConfigureAwait(false);
        if (bytes.Length != Size || !Convert.ToHexString(SHA256.HashData(bytes)).Equals(Digest, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The download does not match GitHub's SHA-256 digest.");

        using var stream = new MemoryStream(bytes, writable: false);
        bool compact = Name.EndsWith("-compact.zip", StringComparison.Ordinal);
        UpdateFiles.Extract(stream, directory, compact, token);
        var info = FileVersionInfo.GetVersionInfo(Path.Combine(directory, compact ? "Common/ref/Promptu.dll" : "Promptu.dll"));
        if (info.ProductVersion != Version) throw new InvalidDataException("Unexpected launcher version.");
    }
}
