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
            
            // 명시적으로 Visible 설정
            _notifyIcon.Visible = true;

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
                var userIconPath = System.IO.Path.Combine(appDirectory, "appicon10.ico");
                
                if (System.IO.File.Exists(userIconPath))
                {
                    // 가장 간단한 방법 - 기본 크기로 로드
                    return new Icon(userIconPath);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to load app.ico: {ex.Message}");
            }
            
            var appDir = System.AppContext.BaseDirectory;
            var logFile = System.IO.Path.Combine(appDir, "icon_debug.log");
            var fallbackMessage = $"🔄 Falling back to custom icon\n";
            System.IO.File.AppendAllText(logFile, $"[{DateTime.Now}] {fallbackMessage}");
            
            System.Diagnostics.Debug.WriteLine($"🔄 Falling back to custom icon");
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
                // 밝은 배경으로 변경
                graphics.Clear(Color.FromArgb(240, 240, 240));
                
                // 더 밝고 대비가 강한 색상 사용
                var blueBrush = new SolidBrush(Color.FromArgb(0, 120, 215)); // Windows 10 파란색
                var orangeBrush = new SolidBrush(Color.FromArgb(255, 140, 0)); // 주황색
                
                // 드래그 핸들 (왼쪽 상단)
                graphics.FillRectangle(blueBrush, 4, 4, 8, 8);
                graphics.FillRectangle(blueBrush, 6, 6, 4, 4);
                
                // 화살표 (중앙)
                var orangePen = new Pen(orangeBrush, 3);
                graphics.DrawLine(orangePen, 16, 8, 24, 8);
                graphics.DrawLine(orangePen, 22, 6, 24, 8);
                graphics.DrawLine(orangePen, 22, 10, 24, 8);
                
                // 선택 영역 (오른쪽 하단)
                var bluePen = new Pen(blueBrush, 2);
                graphics.DrawRectangle(bluePen, 20, 20, 8, 8);
                
                // 선택 영역 내부 점선
                for (int i = 0; i < 3; i++)
                {
                    graphics.DrawLine(bluePen, 22 + i * 2, 22, 22 + i * 2, 26);
                    graphics.DrawLine(bluePen, 22, 22 + i * 2, 26, 22 + i * 2);
                }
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
        /// Updates the icon without disposing and recreating the NotifyIcon to prevent flickering.
        /// </summary>
        /// <param name="icon">The new icon to display in the system tray</param>
        public void UpdateIcon(Icon icon)
        {
            // ✅ 아이콘만 업데이트하고 NotifyIcon은 재생성하지 않음 (트레이 아이콘이 사라지지 않도록)
            if (_notifyIcon != null && !_disposed)
            {
                // ✅ Visible 상태를 보존하고 아이콘만 업데이트
                bool wasVisible = _notifyIcon.Visible;
                _notifyIcon.Icon = icon;
                _notifyIcon.Visible = wasVisible; // 드래그 중에도 항상 Visible 유지
            }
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
