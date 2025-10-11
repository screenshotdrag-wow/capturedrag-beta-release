using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using ScreenshotDrag.Services;

namespace ScreenshotDrag
{
    public partial class App : Application
    {
        private static Mutex? _mutex;
        private const string MutexName = "ScreenshotDrag_SingleInstance_Mutex";
        private const string AppUserModelId = "com.screenshotdrag.app";

        // Windows API for hotkey registration
        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("shell32.dll")]
        private static extern int SetCurrentProcessExplicitAppUserModelID([MarshalAs(UnmanagedType.LPWStr)] string AppId);

        private const int HOTKEY_ID = 9000;
        private const uint MOD_CONTROL = 0x0002;
        private const uint MOD_SHIFT = 0x0004;
        private const uint VK_S = 0x53;

        private TrayIcon? _trayIcon;

        protected override void OnStartup(StartupEventArgs e)
        {
            // Check for single instance
            _mutex = new Mutex(true, MutexName, out bool isNewInstance);
            if (!isNewInstance)
            {
                // Another instance is already running
                Environment.Exit(0);
                return;
            }

            // Set AppUserModelID for taskbar pinning (optional)
            try
            {
                SetCurrentProcessExplicitAppUserModelID(AppUserModelId);
            }
            catch
            {
                // Ignore if not supported on this system
            }

            // Initialize services
            _trayIcon = new TrayIcon();

            base.OnStartup(e);
        }

        protected override void OnExit(ExitEventArgs e)
        {
            // Unregister hotkey
            UnregisterGlobalHotkey();

            // Dispose services
            _trayIcon?.Dispose();

            // Release mutex
            _mutex?.ReleaseMutex();
            _mutex?.Dispose();

            base.OnExit(e);
        }

        private void RegisterGlobalHotkey()
        {
            // Register hotkey when main window is available
            if (MainWindow != null)
            {
                var windowHandle = new System.Windows.Interop.WindowInteropHelper(MainWindow).Handle;
                RegisterHotKey(windowHandle, HOTKEY_ID, MOD_CONTROL | MOD_SHIFT, VK_S);
            }
        }

        private void UnregisterGlobalHotkey()
        {
            if (MainWindow != null)
            {
                var windowHandle = new System.Windows.Interop.WindowInteropHelper(MainWindow).Handle;
                UnregisterHotKey(windowHandle, HOTKEY_ID);
            }
        }

        // Handle hotkey messages - moved to MainWindow

        private void OnHotKeyPressed()
        {
            // Start capture process
            var selectionWindow = new Windows.SelectionOverlayWindow();
            selectionWindow.CaptureCompleted += (s, bitmap) =>
            {
                // Bitmap will be handled by MainWindow
            };
            selectionWindow.Show();
        }
    }
}
