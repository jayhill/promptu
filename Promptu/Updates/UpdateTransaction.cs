using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ZachJohnson.Promptu.Updates;

// All backups live on the installation volume so renames do not cross disks.
internal sealed class UpdateTransaction(string root)
{
    private readonly Stack<Action> undo = new();
    private readonly string backup = Path.Combine(root, ".promptu-backup-" + Guid.NewGuid().ToString("N"));
    private bool migrated;

    internal void Run(string payload, IReadOnlyList<DataMigration> migrations, Func<bool> start)
    {
        try
        {
            if (payload != null) ReplaceApplication(payload);
            Migrate(migrations);
            if (!start()) throw new IOException("The updated launcher closed before completing startup.");
        }
        catch (Exception failure)
        {
            var errors = new List<Exception> { failure };
            while (undo.TryPop(out var restore))
            {
                try { restore(); }
                catch (Exception ex) { errors.Add(ex); }
            }
            if (errors.Count > 1)
                throw new AggregateException($"Rollback was incomplete. Keep the recovery files in {backup}.", errors);
            throw;
        }

        // Keep pre-migration user data. Cleanup failures must never undo a running update.
        if (!migrated && Directory.Exists(backup))
        {
            try { Directory.Delete(backup, true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                System.Diagnostics.Trace.TraceWarning("Backup retained at {0}: {1}", backup, ex.Message);
            }
        }
    }

    private void ReplaceApplication(string payload)
    {
        string package = UpdateAsset.InstalledPackage(root);
        if (package == null || UpdateAsset.InstalledPackage(payload) != package)
            throw new InvalidDataException("The update does not match this installation.");

        bool compact = package.EndsWith("-compact", StringComparison.Ordinal);
        var files = UpdateFiles.Entries(payload).OfType<FileInfo>()
            .Select(file => Path.GetRelativePath(payload, file.FullName).Replace('\\', '/')).ToArray();
        UpdateFiles.RequireComplete(files, compact);
        foreach (string file in files)
        {
            if (!UpdateFiles.IsApplicationFile(file, compact)) throw new InvalidDataException($"Unexpected file: {file}");
            UpdateFiles.CheckDestination(root, file);
        }

        // Overlay only files in the release. Unrelated files never enter the transaction.
        foreach (string file in files.OrderBy(file => file == "Promptu.exe"))
        {
            string target = Path.Combine(root, file);
            string original = Path.Combine(backup, file);
            if (Directory.Exists(target)) throw new IOException($"A directory occupies the file path {target}.");
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            Directory.CreateDirectory(Path.GetDirectoryName(original));
            string temporary = Path.Combine(backup, "incoming.tmp");
            File.Copy(Path.Combine(payload, file), temporary);
            if (File.Exists(target))
            {
                File.Replace(temporary, target, original);
                undo.Push(() => File.Move(original, target, overwrite: true));
            }
            else
            {
                File.Move(temporary, target);
                undo.Push(() => File.Delete(target));
            }
        }
    }

    private void Migrate(IReadOnlyList<DataMigration> migrations)
    {
        int current = DataMigration.CurrentSchema(root);
        if (current == migrations.Count) return;
        if (current > migrations.Count) throw new InvalidDataException("This data requires a newer version of Promptu.");

        string workspace = Path.Combine(backup, "work");
        string[] folders = ["Profiles", "Config"];
        foreach (string name in folders)
        {
            UpdateFiles.CheckDestination(root, name);
            string source = Path.Combine(root, name);
            string copy = Path.Combine(workspace, name);
            Directory.CreateDirectory(copy);
            if (!Directory.Exists(source)) continue;
            foreach (var item in UpdateFiles.Entries(source))
            {
                string target = Path.Combine(copy, Path.GetRelativePath(source, item.FullName));
                if (item is DirectoryInfo) Directory.CreateDirectory(target);
                else File.Copy(item.FullName, target);
            }
        }

        for (int i = current; i < migrations.Count; i++)
        {
            if (migrations[i].Schema != i + 1) throw new InvalidDataException("Missing or unordered data migration.");
            migrations[i].Apply(workspace);
        }
        DataMigration.WriteSchema(workspace, migrations.Count);

        foreach (string name in folders)
        {
            string target = Path.Combine(root, name);
            string original = Path.Combine(backup, name);
            if (Directory.Exists(target))
            {
                Directory.Move(target, original);
                undo.Push(() => Directory.Move(original, target));
            }
            Directory.Move(Path.Combine(workspace, name), target);
            undo.Push(() => Directory.Move(target, Path.Combine(workspace, name)));
        }
        migrated = true;
    }
}
