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
            try
            {
                // Try to load the user's ICO file from the executable directory
                var appDirectory = System.AppContext.BaseDirectory;
                var userIconPath = System.IO.Path.Combine(appDirectory, "app.ico");
                
                System.Diagnostics.Debug.WriteLine($"Looking for user icon at: {userIconPath}");
                
                if (System.IO.File.Exists(userIconPath))
                {
                    System.Diagnostics.Debug.WriteLine("Found user icon, creating enhanced version");
                    
                    // Load ICO file and create a larger, more visible version
                    var originalIcon = new Icon(userIconPath);
                    
                    // Create a 32x32 bitmap for better visibility
                    var enhancedBitmap = new Bitmap(32, 32);
                    using (var graphics = Graphics.FromImage(enhancedBitmap))
                    {
                        graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
                        graphics.Clear(Color.Transparent);
                        
                        // Draw the icon larger for better visibility
                        graphics.DrawIcon(originalIcon, new Rectangle(0, 0, 32, 32));
                    }
                    
                    var enhancedIcon = Icon.FromHandle(enhancedBitmap.GetHicon());
                    originalIcon.Dispose();
                    return enhancedIcon;
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine("User icon not found, using fallback");
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to load user icon: {ex.Message}");
            }
            
            // Fallback to programmatic icon
            return CreateDragSelectIcon();
        }
        
        private Icon CreateDragSelectIcon()
        {
            // Create a more visible drag select icon design - darker colors and larger size
            var bitmap = new Bitmap(32, 32);
            using (var graphics = Graphics.FromImage(bitmap))
            {
                // Dark background for better contrast
                graphics.Clear(Color.FromArgb(30, 30, 30));
                
                // Darker teal cursor for better visibility
                var tealBrush = new SolidBrush(Color.FromArgb(50, 150, 180));
                
                // Cursor body (larger for 32x32)
                graphics.FillRectangle(tealBrush, 3, 6, 10, 6);
                
                // Cursor arrow (larger)
                graphics.FillRectangle(tealBrush, 3, 3, 6, 6);
                
                // Darker pink cursor tail
                var pinkBrush = new SolidBrush(Color.FromArgb(220, 50, 120));
                graphics.FillRectangle(pinkBrush, 10, 8, 8, 4);
                
                // Pink selection area (dashed rectangle) - larger
                var pinkPen = new Pen(pinkBrush, 2);
                graphics.DrawRectangle(pinkPen, 18, 4, 10, 8);
                
                // Add dashed effect with larger lines
                graphics.DrawLine(pinkPen, 18, 4, 22, 4); // Top dashed line
                graphics.DrawLine(pinkPen, 26, 4, 28, 4);
                graphics.DrawLine(pinkPen, 18, 12, 22, 12); // Bottom dashed line
                graphics.DrawLine(pinkPen, 26, 12, 28, 12);
                graphics.DrawLine(pinkPen, 18, 4, 18, 8); // Left dashed line
                graphics.DrawLine(pinkPen, 18, 10, 18, 12);
                graphics.DrawLine(pinkPen, 28, 4, 28, 8); // Right dashed line
                graphics.DrawLine(pinkPen, 28, 10, 28, 12);
            }
            return Icon.FromHandle(bitmap.GetHicon());
        }
        
        private Icon CreateFallbackIcon()
        {
            // Create a simple fallback icon
            var bitmap = new Bitmap(16, 16);
            using (var graphics = Graphics.FromImage(bitmap))
            {
                graphics.Clear(Color.Transparent);
                // Draw a camera icon
                graphics.FillRectangle(new SolidBrush(Color.FromArgb(14, 165, 233)), 2, 4, 12, 8);
                graphics.FillRectangle(new SolidBrush(Color.FromArgb(14, 165, 233)), 6, 2, 4, 2);
                graphics.DrawRectangle(new Pen(Color.White, 1), 3, 5, 10, 6);
                graphics.FillEllipse(Brushes.White, 6, 7, 4, 4);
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
