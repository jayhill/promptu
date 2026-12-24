using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace ZachJohnson.Promptu.Updates;

internal sealed class MigrationBackup
{
    private const int Retain = 5;
    private const string Manifest = "backup-manifest.yaml";
    private const string Marker = "Promptu automatic migration backup v1: ";
    private readonly string pending;
    private readonly string destination;

    private MigrationBackup(string pending, string destination)
    {
        this.pending = pending;
        this.destination = destination;
    }

    internal static MigrationBackup Create(string root, string workspace, string previousVersion,
        int fromSchema, int toSchema)
    {
        UpdateFiles.CheckDestination(root, "Backups/Automatic");
        string directory = Directory.CreateDirectory(Path.Combine(root, "Backups", "Automatic")).FullName;
        var now = DateTime.UtcNow;
        string stamp = now.ToString("yyyy-MM-dd_HH-mm-ss-fffffff'Z'", CultureInfo.InvariantCulture);
        string name = $"{stamp}_before-{AppVersion.Display}_schema-{fromSchema}-to-{toSchema}.zip";
        string pending = Path.Combine(Path.GetDirectoryName(workspace), name);

        // Only the untouched working copy is archived. The rollback binaries live outside it.
        using (var zip = ZipFile.Open(pending, ZipArchiveMode.Create))
        {
            zip.Comment = Marker + name;
            using (var writer = new StreamWriter(zip.CreateEntry(Manifest).Open()))
            {
                // JSON-quoted scalars are also valid YAML and preserve version strings.
                writer.WriteLine($"createdUtc: \"{now:O}\"");
                writer.WriteLine("application:");
                writer.WriteLine($"  previousVersion: {JsonSerializer.Serialize(previousVersion)}");
                writer.WriteLine($"  targetVersion: {JsonSerializer.Serialize(AppVersion.Display)}");
                writer.WriteLine("schema:");
                writer.WriteLine($"  previousVersion: {fromSchema}");
                writer.WriteLine($"  targetVersion: {toSchema}");
                writer.WriteLine($"migrations: [{string.Join(", ", Enumerable.Range(fromSchema + 1, toSchema - fromSchema))}]");
                writer.WriteLine("contents: [Profiles, Config]");
            }

            foreach (var item in UpdateFiles.Entries(workspace))
            {
                string entry = Path.GetRelativePath(workspace, item.FullName).Replace('\\', '/');
                if (item is DirectoryInfo) zip.CreateEntry(entry + "/");
                else zip.CreateEntryFromFile(item.FullName, entry, CompressionLevel.Optimal);
            }
        }

        // Verify the compressed data before allowing a migration to touch the copy.
        using var check = ZipFile.OpenRead(pending);
        foreach (var file in UpdateFiles.Entries(workspace).OfType<FileInfo>())
        {
            string path = Path.GetRelativePath(workspace, file.FullName).Replace('\\', '/');
            var entry = check.GetEntry(path) ?? throw new InvalidDataException($"Missing backup entry: {path}");
            using var original = file.OpenRead();
            using var archived = entry.Open();
            if (!SHA256.HashData(original).SequenceEqual(SHA256.HashData(archived)))
                throw new InvalidDataException($"Backup verification failed: {path}");
        }
        return new MigrationBackup(pending, Path.Combine(directory, name));
    }

    internal void Complete()
    {
        File.Move(pending, destination);
        // Always keep the just-created archive, even if the system clock moved backwards.
        var older = new DirectoryInfo(Path.GetDirectoryName(destination))
            .EnumerateFiles("*_before-*_schema-*-to-*.zip")
            .Where(file => file.FullName != destination && IsAutomatic(file))
            .OrderByDescending(file => file.Name, StringComparer.Ordinal)
            .Skip(Retain - 1);
        foreach (var file in older)
        {
            try { file.Delete(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Trace.TraceWarning("Could not rotate {0}: {1}", file.FullName, ex.Message);
            }
        }
    }

    private static bool IsAutomatic(FileInfo file)
    {
        try
        {
            if (file.LinkTarget != null) return false;
            using var archive = ZipFile.OpenRead(file.FullName);
            return archive.Comment == Marker + file.Name && archive.GetEntry(Manifest) != null;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
