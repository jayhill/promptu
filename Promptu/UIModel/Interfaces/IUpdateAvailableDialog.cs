using System;
using System.Collections.Generic;
using System.Text;

namespace ZachJohnson.Promptu.UIModel.Interfaces
{
    internal interface IUpdateAvailableDialog : IDialog
    {
        string MainInstructions { set; }

        string SupplementalInstructions { set; }

        IButton ViewRelease { get; }

        IButton Download { get; }

        IButton RemindMeLater { get; }

        //ICommandLink IgnoreThisUpdate { get; }
    }
}
