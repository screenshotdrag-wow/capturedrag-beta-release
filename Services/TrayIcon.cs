using System;
using System.Drawing;
using System.Windows;
using System.Windows.Forms;
using ScreenshotDrag.Windows;

namespace ScreenshotDrag.Services
{
    public class TrayIcon : IDisposable
    {
        private NotifyIcon? _notifyIcon;
        private bool _disposed = false;

        public event EventHandler? OpenRequested;
        public event EventHandler? NewCaptureRequested;
        public event EventHandler? ExitRequested;

        public TrayIcon()
        {
            InitializeTrayIcon();
        }

        private void InitializeTrayIcon()
        {
            _notifyIcon = new NotifyIcon
            {
                Icon = CreateTrayIcon(),
                Text = "ScreenshotDrag - Skip Ctrl C + V. Just drag it.",
                Visible = true
            };

            // Create context menu
            var contextMenu = new ContextMenuStrip();
            
            var openItem = new ToolStripMenuItem("Open", null, (s, e) => OpenRequested?.Invoke(this, EventArgs.Empty));
            var newCaptureItem = new ToolStripMenuItem("New capture", null, (s, e) => NewCaptureRequested?.Invoke(this, EventArgs.Empty));
            var separatorItem = new ToolStripSeparator();
            var exitItem = new ToolStripMenuItem("Exit", null, (s, e) => ExitRequested?.Invoke(this, EventArgs.Empty));

            contextMenu.Items.AddRange(new ToolStripItem[] { openItem, newCaptureItem, separatorItem, exitItem });
            
            _notifyIcon.ContextMenuStrip = contextMenu;

            // Handle double-click to open main window
            _notifyIcon.DoubleClick += (s, e) => OpenRequested?.Invoke(this, EventArgs.Empty);
        }

        private Icon CreateTrayIcon()
        {
            // Create a simple icon for the tray
            // In a real application, you would load this from a resource file
            var bitmap = new Bitmap(16, 16);
            using (var graphics = Graphics.FromImage(bitmap))
            {
                graphics.Clear(Color.Transparent);
                graphics.FillRectangle(Brushes.Blue, 2, 2, 12, 12);
                graphics.DrawRectangle(Pens.White, 2, 2, 12, 12);
            }
            return Icon.FromHandle(bitmap.GetHicon());
        }

        public void ShowNotification(string title, string message, System.Windows.Forms.ToolTipIcon icon = System.Windows.Forms.ToolTipIcon.Info)
        {
            _notifyIcon?.ShowBalloonTip(3000, title, message, icon);
        }

        public void UpdateIcon(Icon icon)
        {
            _notifyIcon?.Dispose();
            _notifyIcon = new NotifyIcon
            {
                Icon = icon,
                Text = "ScreenshotDrag - Skip Ctrl C + V. Just drag it.",
                Visible = true
            };
        }

        public void Dispose()
        {
            if (!_disposed)
            {
                _notifyIcon?.Dispose();
                _disposed = true;
            }
        }
    }
}
