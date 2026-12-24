using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Threading;

namespace ZachJohnson.Promptu.Updates;

internal static class UpdateFiles
{
    private static readonly string[] Compact = ["Promptu.exe", "Common/Promptu.WpfUI.dll", "Common/ref/Promptu.dll"];
    private static readonly string[] Standalone = ["Promptu.exe", "Common/Promptu.WpfUI.dll", "Promptu.dll",
        "Promptu.runtimeconfig.json", "Promptu.deps.json", "coreclr.dll", "hostfxr.dll", "PresentationFramework.dll"];

    internal static void RequireComplete(IEnumerable<string> files, bool compact)
    {
        var names = new HashSet<string>(files, StringComparer.OrdinalIgnoreCase);
        if (!(compact ? Compact : Standalone).All(names.Contains))
            throw new InvalidDataException("The update is missing application files.");
    }

    // Only ship app binaries, runtime files and satellite resources. Never merge a
    // downloaded directory tree into Profiles, Config, AssemblyCache or Shared Lists.
    internal static bool IsApplicationFile(string path, bool compact)
    {
        if (compact) return Compact.Contains(path);
        if (Standalone.Contains(path) || path is "Promptu.pdb" or "createdump.exe") return true;
        if (!path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) return false;
        string[] parts = path.Split('/');
        if (parts.Length > 2 || parts.Any(part => part.Length == 0 || part.StartsWith('.') ||
            part.EndsWith('.') || part.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('.' or '-' or '_')))) return false;

        if (parts.Length == 1) return true;
        // Standalone locale directories, e.g. de or zh-Hans. Common contains user DLLs.
        string locale = parts[0];
        return (locale.Length == 2 || (locale.Length > 3 && locale[2] == '-')) &&
            parts[1].EndsWith(".resources.dll", StringComparison.OrdinalIgnoreCase);
    }

    internal static void Extract(Stream input, string directory, bool compact, CancellationToken token)
    {
        using var archive = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long remaining = 512L * 1024 * 1024;
        foreach (var entry in archive.Entries)
        {
            if (!IsApplicationFile(entry.FullName, compact) || !names.Add(entry.FullName) ||
                names.Count > 2000 || entry.Length > remaining)
                throw new InvalidDataException($"Unexpected update entry: {entry.FullName}");
            remaining -= entry.Length;
        }
        RequireComplete(names, compact);

        byte[] buffer = new byte[81920];
        string root = Path.GetFullPath(directory);
        if (!Path.EndsInDirectorySeparator(root)) root += Path.DirectorySeparatorChar;
        foreach (var entry in archive.Entries)
        {
            token.ThrowIfCancellationRequested();
            // Names were allow-listed above; also enforce containment where the file is written.
            string path = Path.GetFullPath(Path.Combine(root, entry.FullName));
            if (!path.StartsWith(root, StringComparison.Ordinal))
                throw new InvalidDataException($"Unexpected update entry: {entry.FullName}");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using var source = entry.Open();
            using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
            long left = entry.Length;
            int read;
            while ((read = source.Read(buffer)) > 0)
            {
                if ((left -= read) < 0) throw new InvalidDataException("Unexpected file length.");
                output.Write(buffer, 0, read);
            }
            if (left != 0) throw new InvalidDataException("Incomplete update file.");
        }

        foreach (var file in compact ? Compact : Standalone)
        {
            if (file.EndsWith(".json")) continue;
            using var inputFile = File.OpenRead(Path.Combine(directory, file));
            using var pe = new PEReader(inputFile);
            var expected = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? Machine.Arm64 : Machine.Amd64;
            if (pe.PEHeaders.CoffHeader.Machine != expected)
                throw new InvalidDataException($"Wrong architecture: {file}");
        }
    }

    internal static IEnumerable<FileSystemInfo> Entries(string directory)
    {
        foreach (var item in new DirectoryInfo(directory).EnumerateFileSystemInfos())
        {
            if (item.LinkTarget != null) throw new IOException($"Linked path: {item.FullName}");
            yield return item;
            if (item is DirectoryInfo)
                foreach (var child in Entries(item.FullName)) yield return child;
        }
    }

    internal static void CheckDestination(string root, string relative)
    {
        string path = root;
        foreach (var part in relative.Split('/'))
        {
            path = Path.Combine(path, part);
            FileSystemInfo item = Directory.Exists(path) ? new DirectoryInfo(path) : new FileInfo(path);
            if (item.LinkTarget != null)
                throw new IOException($"Refusing to update through a link: {path}");
        }
    }
}
