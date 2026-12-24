using System;
using System.Collections.Generic;
using System.Text;
using System.Net;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using ZachJohnson.Promptu.FileFileSystem;
using System.IO.Extensions;
using ZachJohnson.Promptu.Skins;
using ZachJohnson.Promptu.UIModel;
using ZachJohnson.Promptu.UIModel.Presenters;
using System.Net.Http;
using ZachJohnson.Promptu.PluginModel;
using ZachJohnson.Promptu.PluginModel.Internals;
using System.ComponentModel;
using System.Globalization;
using ZachJohnson.Promptu.Updates;

namespace ZachJohnson.Promptu
{
    internal static class Updater
    {
        private static int checkingForUpdate;
        private static long lastCheckTicks;

        internal static bool AutomaticCheckDue
        {
            get
            {
                long last = Interlocked.Read(ref lastCheckTicks);
                return last != 0 && DateTime.UtcNow.Ticks - last > TimeSpan.TicksPerDay;
            }
        }

        internal static async Task CheckForUpdateAsync(bool automatic)
        {
            if (Interlocked.Exchange(ref checkingForUpdate, 1) != 0) return;

            try
            {
                var settings = InternalGlobals.Settings;
                using var client = PromptuHttp.Create(DefaultUserAgent, settings.Proxy);
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                var release = await GitHubReleases.FindUpdateAsync(client, AppVersion.Display,
                    settings.CheckForPreReleaseUpdates, timeout.Token, UpdateAsset.InstalledPackage(AppContext.BaseDirectory)).ConfigureAwait(false);

                string reminder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Promptu", "LastUpdatePrompt");
                if (automatic && (release == null || RecentlyDeferred(reminder)))
                {
                    CheckForPluginUpdatesIfAllowed(true);
                    return;
                }

                OnMainThread(() =>
                {
                    if (release == null) ShowUpdateMessage(Localization.Promptu.AppUpToDate);
                    else OfferRelease(release, reminder);
                });
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException
                or IOException or UnauthorizedAccessException)
            {
                if (!automatic) OnMainThread(() => ShowUpdateMessage(Localization.Promptu.UpdateErrorContactingWebServer));
            }
            finally
            {
                Interlocked.Exchange(ref lastCheckTicks, DateTime.UtcNow.Ticks);
                Interlocked.Exchange(ref checkingForUpdate, 0);
            }
        }

        private static void OnMainThread(ParameterlessVoid action)
        {
            var handler = PromptHandler.GetInstance();
            if (handler.InvokeOnMainThreadRequired) handler.InvokeOnMainThread(action);
            else action();
        }

        private static void ShowUpdateMessage(string text) => UIMessageBox.Show(text, Localization.Promptu.AppName,
            UIMessageBoxButtons.OK, UIMessageBoxIcon.Information, UIMessageBoxResult.OK);

        private static bool RecentlyDeferred(string path) =>
            File.Exists(path) && File.GetLastWriteTimeUtc(path) > DateTime.UtcNow.AddDays(-7);

        private static void OfferRelease(PromptuRelease release, string reminder)
        {
            using var dialog = new UpdateAvailableDialogPresenter(release);
            var result = dialog.ShowDialog();
            if (dialog.Restarting) return;
            if (result != UIDialogResult.OK)
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(reminder));
                    File.WriteAllText(reminder, DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    System.Diagnostics.Trace.TraceWarning("Could not save the update reminder: {0}", ex.Message);
                }
                return;
            }

            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(release.PageUrl) { UseShellExecute = true });
            }
            catch (Win32Exception)
            {
                ShowUpdateMessage(Localization.Promptu.ErrorVisitingWebsite + Environment.NewLine + release.PageUrl);
            }
        }

        public static string DefaultUserAgent
        {
            get
            {
                StringBuilder userAgent = new StringBuilder();

                userAgent.AppendFormat("Promptu/{0}", AppVersion.Display);

#if DEBUG
                userAgent.Append(" (dev)");
#endif
                return userAgent.ToString();
            }
        }

        public static string FaviconUserAgent
        {
            get
            {
                StringBuilder userAgent = new StringBuilder();

                userAgent.AppendFormat("Promptu/{0}", AppVersion.Display);

                userAgent.Append(" (+http://www.promptulauncher.com/webmasters.php)");
                return userAgent.ToString();
            }
        }

        public static MemoryStream Download(string url, IIndicatesProgress progressIndicator)
        {
            using var client = PromptuHttp.Create(DefaultUserAgent, InternalGlobals.Settings.Proxy);
            return PromptuHttp.Download(client, url, progressIndicator);
        }

        public static void Unpack(FileFileDirectory directory, FileSystemDirectory physicalDirectory, bool deletePrevious)
        {
            Dictionary<string, string> meta = new Dictionary<string, string>();
            if (directory.Files.Contains(".meta"))
            {
                using (StreamReader reader = new StreamReader(directory.Files[".meta"].Contents))
                {
                    string line;
                    while (!reader.EndOfStream)
                    {
                        line = reader.ReadLine();
                        string[] split = line.Split(' ');
                        if (split.Length > 1)
                        {
                            string split0ToUpper = split[0].ToUpperInvariant();
                            switch (split0ToUpper)
                            {
                                case "DELETE":
                                    FileSystemFile fileToDelete = physicalDirectory + split[1];
                                    fileToDelete.DeleteIfExists();
                                    break;
                                case "NO-OVERWRITE":
                                    meta.Add(split[1], split0ToUpper);
                                    break;
                                default:
                                    break;
                            }
                        }
                    }
                }
            }


            foreach (FileFileDirectory child in directory.Directories)
            {
                FileSystemDirectory fileSystemDirectory = physicalDirectory.CreateDirectory(child.Name);
                Unpack(child, fileSystemDirectory, deletePrevious);
            }

            foreach (FileFile file in directory.Files)
            {
                if (file.Name.ToUpperInvariant() == ".META")
                {
                    continue;
                }

                string instructions;
                bool found = meta.TryGetValue(file.Name, out instructions);

                if (found && instructions != null)
                {
                    switch (instructions)
                    {
                        case "NO-OVERWRITE":
                            if (((FileSystemFile)(physicalDirectory + file.Name)).Exists)
                            {
                                continue;
                            }

                            break;
                        default:
                            break;
                    }
                }

                if (deletePrevious)
                {
                    FileSystemFile oldFile = physicalDirectory + file.Name;
                    if (oldFile.Exists)
                    {
                        try
                        {
                            oldFile.Delete();
                        }
                        catch (UnauthorizedAccessException)
                        {
                            string newName = physicalDirectory.GetAvailableFileName(file.Name + "{+}.deleteme", "({number})", InsertBase.Two);
                            oldFile.Rename(newName);
                        }
                    }
                }

                file.SaveIn(physicalDirectory);
            }
        }

        public static void CheckForPluginUpdatesIfAllowed(bool shouldRestart)
        {
            FileSystemDirectory settingsDirectory = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            FileSystemDirectory promptuDirectory = settingsDirectory + "Promptu";
            FileSystemFile lastPluginUpdateInteractionFile = promptuDirectory + "LastPluginUpdateInteraction";

            DateTime? lastPluginUpdateInteraction = null;

            if (lastPluginUpdateInteractionFile.Exists)
            {
                try
                {
                    lastPluginUpdateInteraction = DateTime.Parse(lastPluginUpdateInteractionFile.ReadAllText(), CultureInfo.InvariantCulture);
                }
                catch (FormatException)
                {
                }
            }

            if (lastPluginUpdateInteraction == null || lastPluginUpdateInteraction.Value < DateTime.Now.AddDays(-10))
            {
                CheckForPluginUpdates(shouldRestart, true);
            }
        }

        public static void CheckForPluginUpdates(bool shouldRestart, bool isAutoUpdate)
        {
            CheckForPluginUpdates(shouldRestart, isAutoUpdate, null);
        }

        public static void CheckForPluginUpdates(bool shouldRestart, bool isAutoUpdate, ParameterlessVoid finishedPrelimiaryCheck)
        {
            using var client = PromptuHttp.Create(DefaultUserAgent, InternalGlobals.Settings.Proxy);
            List<PromptuPlugin> pluginsToCheck = new List<PromptuPlugin>();

            using (DdMonitor.Lock(InternalGlobals.AvailablePluginsLock))
            {
                foreach (string id in InternalGlobals.CurrentProfile.PluginMeta)
                {
                    PromptuPlugin plugin = InternalGlobals.AvailablePlugins.TryGet(id);
                    if (plugin != null)
                    {
                        pluginsToCheck.Add(plugin);
                    }
                }
            }

            List<PluginUpdate> availableUpdates = new List<PluginUpdate>();

            foreach (PromptuPlugin plugin in pluginsToCheck)
            {
                string packagePath;
                ReleaseVersion latestUpdateVersion;

                if (plugin.UpdateUrl == null)
                {
                    continue;
                }

                try
                {
                    latestUpdateVersion = ReadReleaseVersionPlugin(
                       client,
                       plugin.UpdateUrl,
                       true,
                       out packagePath);
                }
                catch (WebException ex)
                {
                    ErrorConsole.WriteLine(plugin.Id, String.Format(CultureInfo.CurrentCulture, "Exception while checking for update.  Message: {0}", ex.Message));
                    continue;
                }

                if (latestUpdateVersion == null)
                {
                    continue;
                }

                if (latestUpdateVersion.IsAfter(new ReleaseVersion(plugin.Version)))
                {
                    availableUpdates.Add(new PluginUpdate(plugin, packagePath, latestUpdateVersion));
                }
            }

            if (finishedPrelimiaryCheck != null)
            {
                finishedPrelimiaryCheck();
            }

            if (availableUpdates.Count > 0)
            {
                FileSystemDirectory settingsDirectory = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                FileSystemDirectory promptuDirectory = settingsDirectory + "Promptu";
                FileSystemFile lastPluginUpdateInteractionFile = promptuDirectory + "LastPluginUpdateInteraction";

                ParameterlessVoid askUserAction = new ParameterlessVoid(delegate
                    {
                        PluginUpdateDialogPresenter updateDialog = new PluginUpdateDialogPresenter(availableUpdates);
                        updateDialog.ShowDialog();
                        lastPluginUpdateInteractionFile.WriteAllText(DateTime.Now.ToString());

                        if (shouldRestart)
                        {
                            UIMessageBox.Show(
                                Localization.Promptu.PluginUpdateSuccessful,
                                Localization.Promptu.AppName,
                                UIMessageBoxButtons.OK,
                                UIMessageBoxIcon.Information,
                                UIMessageBoxResult.OK);

                            string executablePath = Application.ExecutablePath;
                            System.Diagnostics.Process.Start(executablePath, String.Format(CultureInfo.InvariantCulture, "wait-for {0}", System.Diagnostics.Process.GetCurrentProcess().Id));
                            PromptuUtilities.ExitApplication();
                        }
                    });

                PromptHandler handler = PromptHandler.GetInstance();
                if (handler.InvokeOnMainThreadRequired)
                {
                    handler.InvokeOnMainThread(askUserAction);
                }
                else
                {
                    askUserAction();
                }
            }
            else if (!isAutoUpdate)
            {
                UIMessageBox.Show(
                    Localization.UIResources.NoPluginUpdatesMessage,
                    Localization.Promptu.AppName,
                    UIMessageBoxButtons.OK,
                    UIMessageBoxIcon.Information,
                    UIMessageBoxResult.OK);
            }
        }

        private static ReleaseVersion ReadReleaseVersionPlugin(HttpClient client, string url, bool throwWebExceptions, out string packagePath)
        {
            packagePath = null;

            try
            {
                using (Stream releaseFile = PromptuHttp.Download(client, url))
                using (StreamReader reader = new StreamReader(releaseFile))
                {
                    string file = reader.ReadToEnd();
                    ReleaseVersion latestVersion = null;

                    string[] split = file.Split('|');

                    if (split.Length > 1)
                    {
                        latestVersion = new ReleaseVersion(split[0]);
                        packagePath = split[1];

                        if (split.Length > 2)
                        {
                            string minVersion = split[2];

                            if (minVersion.StartsWith("minVersion=", StringComparison.InvariantCultureIgnoreCase))
                            {
                                minVersion = minVersion.Substring(11);

                                try
                                {
                                    ReleaseVersion minPromptuVersion = new ReleaseVersion(minVersion);

                                    if (minPromptuVersion.IsAfter(InternalGlobals.CurrentPromptuVersion))
                                    {
                                        return null;
                                    }
                                }
                                catch (FormatException)
                                {
                                    return null;
                                }
                            }
                        }
                    }

                    return latestVersion;
                }
            }
            catch (WebException)
            {
                if (throwWebExceptions)
                {
                    throw;
                }
            }
            catch (FormatException)
            {
            }

            return null;
        }
    }
}
