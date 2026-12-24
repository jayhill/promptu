using System;
using System.Globalization;
using System.Runtime.InteropServices;
using ZachJohnson.Promptu.UIModel.Interfaces;

namespace ZachJohnson.Promptu.UIModel.Presenters
{
    internal class UpdateAvailableDialogPresenter : DialogPresenterBase<IUpdateAvailableDialog>
    {
        public UpdateAvailableDialogPresenter(string version)
            : base(InternalGlobals.GuiManager.ToolkitHost.Factory.ConstructUpdateAvailableDialog())
        {
            this.NativeInterface.MainInstructions = string.Format(CultureInfo.CurrentCulture,
                Localization.UIResources.UpdateAvailableMainInstructions, version);
            this.NativeInterface.SupplementalInstructions = string.Format(CultureInfo.CurrentCulture,
                Localization.UIResources.UpdateAvailableSupplement, AppVersion.Display,
                RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant());
            this.NativeInterface.Text = Localization.Promptu.AppName;
            this.NativeInterface.RemindMeLater.Text = Localization.UIResources.RemindMeLaterButtonText;
            this.NativeInterface.ViewRelease.Text = Localization.UIResources.ViewReleaseButtonText;
        }
    }
}
