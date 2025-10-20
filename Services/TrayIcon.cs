using System;
using System.Drawing;
using System.Windows;
using System.Windows.Forms;
using ScreenshotDrag.Windows;

namespace ScreenshotDrag.Services
{
    /// <summary>
    /// Manages the system tray icon for ScreenshotDrag application.
    /// Provides context menu functionality and handles user interactions.
    /// Implements IDisposable for proper resource cleanup.
    /// </summary>
    public class TrayIcon : IDisposable
    {
        private NotifyIcon? _notifyIcon;
        private bool _disposed = false;

        /// <summary>
        /// Event triggered when user requests to open the main window
        /// </summary>
        public event EventHandler? OpenRequested;
        
        /// <summary>
        /// Event triggered when user requests a new capture
        /// </summary>
        public event EventHandler? NewCaptureRequested;
        
        /// <summary>
        /// Event triggered when user requests to exit the application
        /// </summary>
        public event EventHandler? ExitRequested;

        /// <summary>
        /// Initializes a new instance of the TrayIcon class.
        /// Sets up the system tray icon with context menu and event handlers.
        /// </summary>
        public TrayIcon()
        {
            InitializeTrayIcon();
        }

        /// <summary>
        /// Initializes the system tray icon with context menu and event handlers.
        /// Creates the NotifyIcon, sets up the context menu, and configures event handlers.
        /// </summary>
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

        /// <summary>
        /// Creates the tray icon from the application icon file.
        /// Attempts to load and enhance the app.ico file, falls back to a custom icon if loading fails.
        /// </summary>
        /// <returns>An Icon object for the system tray</returns>
        private Icon CreateTrayIcon()
        {
            try
            {
                var appDirectory = System.AppContext.BaseDirectory;
                var userIconPath = System.IO.Path.Combine(appDirectory, "app.ico");
                
                if (System.IO.File.Exists(userIconPath))
                {
                    var originalIcon = new Icon(userIconPath);
                    
                    var enhancedBitmap = new Bitmap(32, 32);
                    using (var graphics = Graphics.FromImage(enhancedBitmap))
                    {
                        graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
                        graphics.Clear(Color.Transparent);
                        graphics.DrawIcon(originalIcon, new Rectangle(0, 0, 32, 32));
                    }
                    
                    var enhancedIcon = Icon.FromHandle(enhancedBitmap.GetHicon());
                    originalIcon.Dispose();
                    return enhancedIcon;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to create enhanced tray icon: {ex.Message}");
            }
            
            return CreateDragSelectIcon();
        }
        
        /// <summary>
        /// Creates a custom drag-and-select themed icon for the system tray.
        /// Generates a 32x32 bitmap with drag-and-drop visual elements.
        /// </summary>
        /// <returns>A custom Icon object representing drag-and-select functionality</returns>
        private Icon CreateDragSelectIcon()
        {
            var bitmap = new Bitmap(32, 32);
            using (var graphics = Graphics.FromImage(bitmap))
            {
                graphics.Clear(Color.FromArgb(30, 30, 30));
                
                var tealBrush = new SolidBrush(Color.FromArgb(50, 150, 180));
                graphics.FillRectangle(tealBrush, 3, 6, 10, 6);
                graphics.FillRectangle(tealBrush, 3, 3, 6, 6);
                
                var pinkBrush = new SolidBrush(Color.FromArgb(220, 50, 120));
                graphics.FillRectangle(pinkBrush, 10, 8, 8, 4);
                
                var pinkPen = new Pen(pinkBrush, 2);
                graphics.DrawRectangle(pinkPen, 18, 4, 10, 8);
                
                graphics.DrawLine(pinkPen, 18, 4, 22, 4);
                graphics.DrawLine(pinkPen, 26, 4, 28, 4);
                graphics.DrawLine(pinkPen, 18, 12, 22, 12);
                graphics.DrawLine(pinkPen, 26, 12, 28, 12);
                graphics.DrawLine(pinkPen, 18, 4, 18, 8);
                graphics.DrawLine(pinkPen, 18, 10, 18, 12);
                graphics.DrawLine(pinkPen, 28, 4, 28, 8);
                graphics.DrawLine(pinkPen, 28, 10, 28, 12);
            }
            return Icon.FromHandle(bitmap.GetHicon());
        }

        /// <summary>
        /// Shows a balloon tip notification in the system tray.
        /// </summary>
        /// <param name="title">The notification title</param>
        /// <param name="message">The notification message</param>
        /// <param name="icon">The notification icon type (default: Info)</param>
        public void ShowNotification(string title, string message, System.Windows.Forms.ToolTipIcon icon = System.Windows.Forms.ToolTipIcon.Info)
        {
            _notifyIcon?.ShowBalloonTip(3000, title, message, icon);
        }

        /// <summary>
        /// Updates the tray icon with a new icon.
        /// Disposes the current NotifyIcon and creates a new one with the provided icon.
        /// </summary>
        /// <param name="icon">The new icon to display in the system tray</param>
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

        /// <summary>
        /// Disposes of the TrayIcon resources.
        /// Implements IDisposable pattern to ensure proper cleanup of NotifyIcon.
        /// </summary>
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
