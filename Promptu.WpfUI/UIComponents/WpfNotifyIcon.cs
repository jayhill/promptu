using System;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Interop;
using ZachJohnson.Promptu.UIModel.Interfaces;
using System.Drawing;
using ZachJohnson.Promptu.UIModel;

namespace ZachJohnson.Promptu.WpfUI.UIComponents
{
    internal class WpfNotifyIcon : INotifyIcon
    {
        private readonly NotifyIcon notifyIcon;
        private readonly WpfContextMenu wpfContextMenu;
        private readonly UIContextMenu contextMenu;

        public WpfNotifyIcon()
        {
            this.notifyIcon = new NotifyIcon();
            this.notifyIcon.MouseClick += this.HandleClick;

            this.wpfContextMenu = new WpfContextMenu();
            this.contextMenu = new UIContextMenu(this.wpfContextMenu);
            this.wpfContextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            this.wpfContextMenu.Opened += this.HandleMenuOpened;
        }

        public event ParameterlessVoid TimeToOpenPrompt;

        public string ToolTipText
        {
            get { return this.notifyIcon.Text; }
            set { this.notifyIcon.Text = value; }
        }

        public Icon Icon
        {
            get { return this.notifyIcon.Icon; }
            set { this.notifyIcon.Icon = value; }
        }

        //public INativeUICollection<IGenericMenuItem> ContextMenuItems
        //{
        //    get { return ((INativeContextMenu)this.wpfContextMenu).Items; }
        //}

        public UIContextMenu ContextMenu
        {
            get { return this.contextMenu; }
        }

        public void Show()
        {
            this.notifyIcon.Visible = true;
        }

        public void Hide()
        {
            this.notifyIcon.Visible = false;
        }

        private void HandleClick(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                this.OnTimeToOpenPrompt();
            }
            else if (e.Button == MouseButtons.Right)
            {
                this.wpfContextMenu.IsOpen = true;
            }
        }

        private void HandleMenuOpened(object sender, RoutedEventArgs e)
        {
            // The popup has its own HWND once open. Foreground it so clicking
            // outside dismisses the tray menu without accessing NotifyIcon internals.
            if (PresentationSource.FromVisual(this.wpfContextMenu) is HwndSource source && source.Handle != IntPtr.Zero)
            {
                NativeMethods.SetForegroundWindow(source.Handle);
            }
        }

        protected virtual void OnTimeToOpenPrompt()
        {
            ParameterlessVoid handler = TimeToOpenPrompt;
            if (handler != null)
            {
                handler();
            }
        }
    }
}
