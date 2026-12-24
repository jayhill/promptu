using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ZachJohnson.Promptu.UIModel.Interfaces;
using ZachJohnson.Promptu.Updates;

namespace ZachJohnson.Promptu.UIModel.Presenters
{
    internal class UpdateAvailableDialogPresenter : DialogPresenterBase<IUpdateAvailableDialog>
    {
        private readonly UpdateAsset asset;
        private readonly Guid id = Guid.NewGuid();
        private readonly CancellationTokenSource cancellation = new();
        private bool staged;
        private bool downloading;

        public bool Restarting { get; private set; }

        public UpdateAvailableDialogPresenter(PromptuRelease release)
            : base(InternalGlobals.GuiManager.ToolkitHost.Factory.ConstructUpdateAvailableDialog())
        {
            asset = release.Asset;
            this.NativeInterface.MainInstructions = string.Format(CultureInfo.CurrentCulture,
                Localization.UIResources.UpdateAvailableMainInstructions, release.Version);
            this.NativeInterface.SupplementalInstructions = asset != null
                ? $"You’re running Promptu {AppVersion.Display}. Download {asset.Name} now, then choose when to restart."
                : string.Format(CultureInfo.CurrentCulture,
                Localization.UIResources.UpdateAvailableSupplement, AppVersion.Display,
                RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant());
            this.NativeInterface.Text = Localization.Promptu.AppName;
            this.NativeInterface.RemindMeLater.Text = Localization.UIResources.RemindMeLaterButtonText;
            this.NativeInterface.ViewRelease.Text = Localization.UIResources.ViewReleaseButtonText;
            NativeInterface.Download.Visible = asset != null;
            NativeInterface.Download.Text = "_Download update";
            NativeInterface.Download.Click += DownloadOrRestart;
        }

        private async void DownloadOrRestart(object sender, EventArgs e)
        {
            NativeInterface.Download.Enabled = false;
            try
            {
                downloading = true;
                if (staged)
                {
                    PromptuUtilities.PrepareForExit();
                    if (InternalGlobals.FailedToSaveFiles.Count != 0)
                        throw new IOException("Save your outstanding changes before restarting.");
                    NativeInterface.SupplementalInstructions = "Preparing to restart Promptu…";
                    await UpdateCoordinator.StartHelperAsync(id, cancellation.Token);
                    Restarting = true;
                    InternalGlobals.GuiManager.ToolkitHost.ExitApplication();
                    return;
                }

                NativeInterface.SupplementalInstructions = $"Downloading and checking {asset.Name}…";
                var token = cancellation.Token;
                using var client = PromptuHttp.Create(Updater.DefaultUserAgent, InternalGlobals.Settings.Proxy);
                client.Timeout = TimeSpan.FromMinutes(5);
                await Task.Run(() => asset.StageAsync(client, UpdateCoordinator.StagePath(id), token), token);
                if (token.IsCancellationRequested) return;
                staged = true;
                NativeInterface.SupplementalInstructions = "Download verified. Save any open edits and close Promptu on other computers sharing this folder before restarting.";
                NativeInterface.Download.Text = "_Install and restart";
                NativeInterface.Download.Enabled = true;
            }
            catch (Exception error)
            {
                if (!cancellation.IsCancellationRequested)
                    NativeInterface.SupplementalInstructions = $"Update stopped: {error.Message} You can still open the release on GitHub.";
            }
            finally
            {
                downloading = false;
                if (!Restarting && cancellation.IsCancellationRequested) UpdateCoordinator.CleanStage(id);
            }
        }

        protected override void Dispose(bool disposing)
        {
            NativeInterface.Download.Click -= DownloadOrRestart;
            cancellation.Cancel();
            cancellation.Dispose();
            if (!Restarting && !downloading) UpdateCoordinator.CleanStage(id);
            base.Dispose(disposing);
        }
    }
}
