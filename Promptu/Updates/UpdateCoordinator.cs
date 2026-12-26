using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ZachJohnson.Promptu.Updates;

// The verified, staged Promptu runs in helper mode, without loading a profile,
// plugins or WPF. It can replace the installed executable once the old process exits.
internal static class UpdateCoordinator
{
    private const string Apply = "--apply-promptu-update";
    private const string Confirm = "--confirm-promptu-update";
    private static EventWaitHandle pendingShutdown;
    private static string EventName(Guid id) => $"Local\\Promptu.Update.{id:N}";
    internal static string StagePath(Guid id) => Path.Combine(Path.GetTempPath(), $"Promptu-{id:N}");

    internal static async Task StartHelperAsync(Guid id, CancellationToken token)
    {
        // Check the directories we need to modify before asking the app to quit.
        ProbeWritable(AppContext.BaseDirectory);
        ProbeWritable(Path.Combine(AppContext.BaseDirectory, "Common"));
        using var ready = new EventWaitHandle(false, EventResetMode.AutoReset, EventName(id));
        using var proceed = new EventWaitHandle(false, EventResetMode.AutoReset, EventName(id) + ".Proceed");
        using var helper = Launch(StagePath(id), Apply, id);
        // Leave the app running if Windows blocks the staged build or it can't start.
        if (!await Task.Run(() => ready.WaitOne(TimeSpan.FromSeconds(15)), token))
            throw new IOException("The update helper could not start. Promptu will stay open.");
        token.ThrowIfCancellationRequested();
        pendingShutdown = EventWaitHandle.OpenExisting(EventName(id) + ".Proceed");
    }

    private static void ProbeWritable(string directory)
    {
        using var probe = new FileStream(Path.Combine(directory, Path.GetRandomFileName()),
            FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
    }

    internal static void ConfirmShutdown()
    {
        // A canceled dialog, crash or failed shutdown must not authorize the helper.
        using var pending = pendingShutdown;
        pendingShutdown = null;
        pending?.Set();
    }

    private static Process Launch(string folder, string mode, Guid id)
    {
        var start = new ProcessStartInfo(Path.Combine(folder, "Promptu.exe"))
        {
            WorkingDirectory = folder,
            UseShellExecute = false,
            ArgumentList = { mode, id.ToString("N"), Environment.ProcessId.ToString() }
        };
        return Process.Start(start) ?? throw new IOException("Windows could not start Promptu.");
    }

    internal static bool RunHelper(string[] args)
    {
        if (args.Length == 0 || args[0] != Apply) return false;
        try
        {
            if (args.Length != 3 || !Guid.TryParseExact(args[1], "N", out var id) ||
                !int.TryParse(args[2], out int pid) ||
                !Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory).Equals(StagePath(id), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Invalid update handoff.");

            using var ready = EventWaitHandle.OpenExisting(EventName(id));
            using var proceed = EventWaitHandle.OpenExisting(EventName(id) + ".Proceed");
            using var parent = Process.GetProcessById(pid);
            // Retain a handle while the launcher is alive so ExitCode remains available
            // even if shutdown finishes before WaitForExit starts.
            _ = parent.SafeHandle;
            string executable = parent.MainModule.FileName;
            if (!Path.GetFileName(executable).Equals("Promptu.exe", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Expected a running copy of Promptu.");

            string root = Path.GetDirectoryName(executable);
            string payload = AppContext.BaseDirectory;
            string installed = UpdateAsset.InstalledPackage(root);
            if (installed == null || installed != UpdateAsset.InstalledPackage(payload))
                throw new InvalidDataException("Promptu package types do not match.");

            string assembly = installed.EndsWith("-compact", StringComparison.Ordinal) ? "Common/ref/Promptu.dll" : "Promptu.dll";
            string previousVersion = FileVersionInfo.GetVersionInfo(Path.Combine(root, assembly)).ProductVersion;

            ready.Set();
            if (!proceed.WaitOne(120000)) return true;
            if (!parent.WaitForExit(120000) || parent.ExitCode != 0)
                throw new IOException("Promptu did not exit cleanly. No update was applied.");

            using var mutex = new Mutex(true, "Promptu", out bool exclusive);
            if (!exclusive) throw new IOException("Another copy of Promptu is running. No update was applied.");

            new UpdateTransaction(root, previousVersion).Run(payload, DataMigration.Steps, () =>
            {
                mutex.Dispose(); // The installed copy must now be able to take the single-instance mutex.
                using var restarted = Launch(root, Confirm, id);
                // Never roll back underneath a live process, even during slow startup.
                while (!ready.WaitOne(250))
                {
                    if (restarted.HasExited) return ready.WaitOne(0);
                }
                return true;
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Promptu could not complete the update.\n\n{ex.Message}", "Promptu update",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        return true;
    }

    internal static void ConfirmStartup(string[] args)
    {
        if (args.Length != 3 || args[0] != Confirm || !Guid.TryParseExact(args[1], "N", out var id) ||
            !int.TryParse(args[2], out int pid)) return;
        if (!EventWaitHandle.TryOpenExisting(EventName(id), out var ready)) return;
        using (ready)
        {
            Process helper;
            try { helper = Process.GetProcessById(pid); }
            catch (ArgumentException) { return; }
            ready.Set();
            _ = Task.Run(() =>
            {
                using (helper)
                {
                    if (helper.WaitForExit(30000)) CleanStage(id);
                }
            });
        }
    }

    internal static void CleanStage(Guid id)
    {
        try
        {
            string path = StagePath(id);
            if (Directory.Exists(path)) Directory.Delete(path, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning("Update staging folder retained: {0}", ex.Message);
        }
    }
}
