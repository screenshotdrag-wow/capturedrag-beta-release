using System;
using System.Diagnostics;
using System.IO;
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

        // Windows API for inter-process communication
        [DllImport("user32.dll")]
        private static extern IntPtr FindWindow(string? lpClassName, string lpWindowName);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool BringWindowToTop(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int nIndex);

        [DllImport("user32.dll")]
        private static extern uint RegisterWindowMessage(string lpString);

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        private const int SW_RESTORE = 9;
        private const int SW_SHOW = 5;
        private const int SW_SHOWNORMAL = 1;
        private const int SW_HIDE = 0;
        
        // SetWindowPos flags
        private static readonly IntPtr HWND_TOP = new IntPtr(0);
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOZORDER = 0x0002;
        private const uint SWP_SHOWWINDOW = 0x0040;
        
        // System metrics
        private const int SM_CXSCREEN = 0;
        private const int SM_CYSCREEN = 1;
        public static uint WM_SHOW_CAPTURE = 0;

        private const int HOTKEY_ID = 9000;
        private const uint MOD_CONTROL = 0x0002;
        private const uint MOD_SHIFT = 0x0004;
        private const uint VK_S = 0x53;

        public TrayIcon? _trayIcon;

        // RECT structure for GetWindowRect
        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        // 기존 인스턴스 활성화 함수 - 창 제목으로 찾기
        private static bool TryActivateExistingInstance()
        {
            try
            {
                // Log to file
                try
                {
                    var logPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "screenshotdrag_debug.log");
                    File.AppendAllText(logPath, $"[{DateTime.Now}] Looking for Screenshot Drag window by title\n");
                }
                catch { }

                // 창 제목으로 찾기
                string[] possibleTitles = { "Screenshot Drag", "ScreenshotDrag" };
                
                foreach (string title in possibleTitles)
                {
                    IntPtr windowHandle = FindWindow(null, title);
                    
                    // Log to file
                    try
                    {
                        var logPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "screenshotdrag_debug.log");
                        File.AppendAllText(logPath, $"[{DateTime.Now}] Trying title '{title}': {(windowHandle != IntPtr.Zero ? "Found" : "Not found")}\n");
                    }
                    catch { }

                    if (windowHandle != IntPtr.Zero)
                    {
                        // Log to file
                        try
                        {
                            var logPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "screenshotdrag_debug.log");
                            File.AppendAllText(logPath, $"[{DateTime.Now}] Attempting to activate window {windowHandle}\n");
                        }
                        catch { }

                        // 기존 창을 유지하면서 UI 강제 새로고침
                        Application.Current.Dispatcher.Invoke(() =>
                        {
                            if (Application.Current.MainWindow != null)
                            {
                                var mainWindow = Application.Current.MainWindow;
                                
                                // 창 상태 강제 새로고침 (위치는 유지)
                                mainWindow.Visibility = System.Windows.Visibility.Hidden;
                                mainWindow.Visibility = System.Windows.Visibility.Visible;
                                mainWindow.Show();
                                mainWindow.WindowState = System.Windows.WindowState.Normal;
                                mainWindow.Activate();
                                
                                // 창을 최상위로 가져오기
                                mainWindow.Topmost = true;
                                mainWindow.Topmost = false;
                                
                                // UI 강제 업데이트
                                mainWindow.UpdateLayout();
                                mainWindow.InvalidateVisual();
                            }
                        });

                        // Log to file
                        try
                        {
                            var logPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "screenshotdrag_debug.log");
                            File.AppendAllText(logPath, $"[{DateTime.Now}] Window activation completed for '{title}'\n");
                        }
                        catch { }
                        
                        return true;
                    }
                }

                // Log to file
                try
                {
                    var logPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "screenshotdrag_debug.log");
                    File.AppendAllText(logPath, $"[{DateTime.Now}] No window found by title\n");
                }
                catch { }

                return false;
            }
            catch (Exception ex)
            {
                // Log to file
                try
                {
                    var logPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "screenshotdrag_debug.log");
                    File.AppendAllText(logPath, $"[{DateTime.Now}] Exception in TryActivateExistingInstance: {ex.Message}\n");
                }
                catch { }
                return false;
            }
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            // Register window message for inter-process communication
            WM_SHOW_CAPTURE = RegisterWindowMessage("ScreenshotDrag_ShowCapture");
            
            // Log startup to file for debugging
            try
            {
                var logPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "screenshotdrag_debug.log");
                File.AppendAllText(logPath, $"[{DateTime.Now}] App startup with args: {string.Join(", ", e.Args)}\n");
            }
            catch { }

            // Check for single instance
            _mutex = new Mutex(true, MutexName, out bool isNewInstance);
            if (!isNewInstance)
            {
                // Another instance is already running - try to activate it
                Debug.WriteLine("Another instance is running, trying to activate it");
                
                // Log to file
                try
                {
                    var logPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "screenshotdrag_debug.log");
                    File.AppendAllText(logPath, $"[{DateTime.Now}] Another instance detected, trying to activate\n");
                }
                catch { }
                
                // Try to find and activate existing window
                bool activated = TryActivateExistingInstance();
                
                // Log result
                try
                {
                    var logPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "screenshotdrag_debug.log");
                    File.AppendAllText(logPath, $"[{DateTime.Now}] Activation {(activated ? "succeeded" : "failed")}\n");
                }
                catch { }
                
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
            
            // Connect tray icon events
            _trayIcon.OpenRequested += (s, args) =>
            {
                if (MainWindow != null)
                {
                    MainWindow.Show();
                    MainWindow.WindowState = WindowState.Normal;
                    MainWindow.Activate();
                }
            };
            
            _trayIcon.NewCaptureRequested += (s, args) =>
            {
                Dispatcher.Invoke(() =>
                {
                    if (MainWindow is Windows.MainWindow mainWin)
                    {
                        // Start capture directly without showing main window
                        var selectionWindow = new Windows.SelectionOverlayWindow();
                        selectionWindow.CaptureCompleted += mainWin.OnCaptureCompleted;
                        selectionWindow.Show();
                        System.Diagnostics.Debug.WriteLine("New capture started from tray icon");
                    }
                });
            };
            
            _trayIcon.ExitRequested += (s, args) =>
            {
                Shutdown();
            };

            base.OnStartup(e);
            
            // Handle command-line arguments (JumpList support)
            HandleCommandLineArguments(e.Args);
            
            // MainWindow is automatically created by StartupUri in App.xaml
        }
        
        private void HandleCommandLineArguments(string[] args)
        {
            if (args.Length == 0) return;
            
            foreach (var arg in args)
            {
                System.Diagnostics.Debug.WriteLine($"Command-line arg: {arg}");
                
                switch (arg.ToLower())
                {
                    case "--new-capture":
                        // Start capture after main window is loaded
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (MainWindow is Windows.MainWindow mainWin)
                            {
                                System.Diagnostics.Debug.WriteLine("Starting capture from JumpList");
                                var selectionWindow = new Windows.SelectionOverlayWindow();
                                selectionWindow.CaptureCompleted += mainWin.OnCaptureCompleted;
                                selectionWindow.Show();
                            }
                        }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                        break;
                        
                    case "--open-folder":
                        // Open screenshots folder
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            try
                            {
                                var folder = System.IO.Path.Combine(
                                    Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                                    "ScreenshotDrag");
                                if (!System.IO.Directory.Exists(folder))
                                    System.IO.Directory.CreateDirectory(folder);
                                System.Diagnostics.Process.Start("explorer.exe", folder);
                            }
                            catch (Exception ex)
                            {
                                System.Diagnostics.Debug.WriteLine($"Failed to open folder: {ex.Message}");
                            }
                        }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                        break;
                        
                    case "--settings":
                        // Open settings window
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (MainWindow != null)
                            {
                                var settingsWindow = new Windows.SettingsWindow { Owner = MainWindow };
                                settingsWindow.Show(); // ShowDialog() 대신 Show() 사용 (비모달)
                            }
                        }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                        break;
                }
            }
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
