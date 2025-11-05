using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using ScreenshotDrag.Services;
using ScreenshotDrag.Utils;

namespace ScreenshotDrag
{
    public partial class App : Application
    {
        private static Mutex? _mutex;
        private const string MutexName = "ScreenshotDrag_SingleInstance_Mutex";
        private const string AppUserModelId = "com.screenshotdrag.app";

        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("shell32.dll")]
        private static extern int SetCurrentProcessExplicitAppUserModelID([MarshalAs(UnmanagedType.LPWStr)] string AppId);

        [DllImport("user32.dll")]
        private static extern IntPtr FindWindow(string? lpClassName, string lpWindowName);

        [DllImport("user32.dll")]
        private static extern uint RegisterWindowMessage(string lpString);
        
        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        
        private const int SW_SHOW = 5;

        public static uint WM_SHOW_CAPTURE = 0;
        public TrayIcon? _trayIcon;
        public static bool IsExitingFromTray = false;

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        private static bool TryActivateExistingInstance()
        {
            try
            {
                string[] possibleTitles = { "Screenshot Drag", "ScreenshotDrag" };
                
                foreach (string title in possibleTitles)
                {
                    IntPtr windowHandle = FindWindow(null, title);

                    if (windowHandle != IntPtr.Zero)
                    {
                        Application.Current.Dispatcher.Invoke(() =>
                        {
                            if (Application.Current.MainWindow != null)
                            {
                                var mainWindow = Application.Current.MainWindow;
                                mainWindow.Visibility = System.Windows.Visibility.Hidden;
                                mainWindow.Visibility = System.Windows.Visibility.Visible;
                                mainWindow.Show();
                                mainWindow.WindowState = System.Windows.WindowState.Normal;
                                mainWindow.Activate();
                                mainWindow.Topmost = true;
                                mainWindow.Topmost = false;
                                mainWindow.UpdateLayout();
                                mainWindow.InvalidateVisual();
                            }
                        });
                        
                        return true;
                    }
                }

                return false;
            }
            catch
            {
                return false;
            }
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            // ★ 전역 예외 처리기 등록 (앱이 죽기 직전에 crash_log.txt 저장)
            DispatcherUnhandledException += App_DispatcherUnhandledException;
            AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
            
            WM_SHOW_CAPTURE = RegisterWindowMessage("ScreenshotDrag_ShowCapture");

            _mutex = new Mutex(true, MutexName, out bool isNewInstance);
            if (!isNewInstance)
            {
                TryActivateExistingInstance();
                Environment.Exit(0);
                return;
            }

            try
            {
                SetCurrentProcessExplicitAppUserModelID(AppUserModelId);
            }
            catch { }

            _trayIcon = new TrayIcon();
            
            _trayIcon.OpenRequested += (s, args) =>
            {
                if (MainWindow != null)
                {
                    MainWindow.Show();
                    MainWindow.ShowInTaskbar = true; // 작업 표시줄에 다시 표시
                    MainWindow.WindowState = WindowState.Normal;
                    MainWindow.Activate();
                    
                    if (MainWindow is ScreenshotDrag.Windows.MainWindow mainWindow)
                    {
                        mainWindow.RestoreEditorWindow();
                    }
                }
            };
            
            _trayIcon.NewCaptureRequested += (s, args) =>
            {
                Dispatcher.Invoke(() =>
                {
                    if (MainWindow is Windows.MainWindow mainWin)
                    {
                        // ✅ 에디터 창이 열려있으면 캡처 차단 (무시)
                        var editorWindow = Application.Current.Windows.OfType<Windows.EditorWindow>().FirstOrDefault(w => w.IsVisible);
                        if (editorWindow != null)
                        {
                            System.Diagnostics.Debug.WriteLine("⚠️ Cannot start capture - editor window is open");
                            return;
                        }
                        
                        var selectionWindow = new Windows.SelectionOverlayWindow();
                        selectionWindow.CaptureCompleted += mainWin.OnCaptureCompleted;
                        selectionWindow.Show();
                    }
                });
            };
            
            _trayIcon.ExitRequested += (s, args) =>
            {
                IsExitingFromTray = true;
                Shutdown();
            };

            base.OnStartup(e);
            
            // ✅ 앱 시작 시 메인창이 표시되도록 보장
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (MainWindow != null)
                {
                    System.Diagnostics.Debug.WriteLine("🚀 Ensuring main window is visible on startup");
                    MainWindow.ShowInTaskbar = true;
                    MainWindow.Visibility = Visibility.Visible;
                    MainWindow.Show();
                    MainWindow.WindowState = WindowState.Normal;
                    MainWindow.Activate();
                    
                    // Windows API로 강제 표시
                    var hwnd = new System.Windows.Interop.WindowInteropHelper(MainWindow).Handle;
                    if (hwnd != IntPtr.Zero)
                    {
                        ShowWindow(hwnd, SW_SHOW);
                        System.Diagnostics.Debug.WriteLine($"✅ Main window shown via Windows API (HWND: {hwnd})");
                    }
                }
            }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            
            HandleCommandLineArguments(e.Args);
            
            // 자동 업데이트 확인 (백그라운드에서 비동기로 실행)
            if (ScreenshotDrag.Utils.AutoUpdater.IsAutoUpdateEnabled())
            {
                System.Threading.Tasks.Task.Run(async () =>
                {
                    // 앱 시작 후 3초 대기 (UI 초기화 완료 후)
                    await System.Threading.Tasks.Task.Delay(3000);
                    await ScreenshotDrag.Utils.AutoUpdater.CheckAndApplyUpdateAsync();
                });
            }
        }
        
        private void HandleCommandLineArguments(string[] args)
        {
            if (args.Length == 0) return;
            
            foreach (var arg in args)
            {
                switch (arg.ToLower())
                {
                    case "--open":
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (MainWindow != null)
                            {
                                MainWindow.Show();
                                MainWindow.ShowInTaskbar = true;
                                MainWindow.WindowState = WindowState.Normal;
                                MainWindow.Activate();
                                
                                if (MainWindow is Windows.MainWindow mainWindow)
                                {
                                    mainWindow.RestoreEditorWindow();
                                }
                            }
                        }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                        break;
                        
                    case "--new-capture":
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (MainWindow is Windows.MainWindow mainWin)
                            {
                                var selectionWindow = new Windows.SelectionOverlayWindow();
                                selectionWindow.CaptureCompleted += mainWin.OnCaptureCompleted;
                                selectionWindow.Show();
                            }
                        }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                        break;
                        
                    case "--open-folder":
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            try
                            {
                                // GetScreenshotFolder()를 사용하여 현재 저장 폴더 열기
                                var folder = ScreenshotDrag.Windows.SettingsWindow.GetScreenshotFolder();
                                if (string.IsNullOrEmpty(folder))
                                {
                                    // 기본 폴더 사용
                                    var picturesFolder = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
                                    folder = System.IO.Path.Combine(picturesFolder, "CaptureDrag");
                                }
                                if (!System.IO.Directory.Exists(folder))
                                    System.IO.Directory.CreateDirectory(folder);
                                System.Diagnostics.Process.Start("explorer.exe", folder);
                            }
                            catch { }
                        }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                        break;
                        
                    case "--settings":
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (MainWindow != null)
                            {
                                var settingsWindow = new Windows.SettingsWindow { Owner = MainWindow };
                                settingsWindow.Show();
                            }
                        }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                        break;
                }
            }
        }

        protected override void OnExit(ExitEventArgs e)
        {
            UnregisterGlobalHotkey();
            _trayIcon?.Dispose();
            _mutex?.ReleaseMutex();
            _mutex?.Dispose();
            base.OnExit(e);
        }

        private void RegisterGlobalHotkey()
        {
            if (MainWindow != null)
            {
                var windowHandle = new System.Windows.Interop.WindowInteropHelper(MainWindow).Handle;
                RegisterHotKey(windowHandle, Constants.HOTKEY_ID_SINGLE_CAPTURE, Constants.MOD_ALT, Constants.VK_S);
                RegisterHotKey(windowHandle, Constants.HOTKEY_ID_MULTI_CAPTURE, Constants.MOD_ALT, Constants.VK_D);
            }
        }

        private void UnregisterGlobalHotkey()
        {
            if (MainWindow != null)
            {
                var windowHandle = new System.Windows.Interop.WindowInteropHelper(MainWindow).Handle;
                UnregisterHotKey(windowHandle, Constants.HOTKEY_ID_SINGLE_CAPTURE);
                UnregisterHotKey(windowHandle, Constants.HOTKEY_ID_MULTI_CAPTURE);
            }
        }

        private void OnHotKeyPressed()
        {
            var selectionWindow = new Windows.SelectionOverlayWindow();
            selectionWindow.CaptureCompleted += (s, bitmap) => { };
            selectionWindow.Show();
        }
        
        /// <summary>
        /// WPF UI 스레드에서 발생한 처리되지 않은 예외를 처리합니다.
        /// 앱이 죽기 직전에 crash_log.txt 파일에 로그를 남깁니다.
        /// </summary>
        private void App_DispatcherUnhandledException(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
        {
            try
            {
                // ★ crash_log.txt 파일에 예외 정보 저장
                var appDataPath = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                var appFolder = Path.Combine(appDataPath, "CaptureDrag");
                var crashLogPath = Path.Combine(appFolder, "crash_log.txt");
                
                // 폴더가 없으면 생성
                if (!Directory.Exists(appFolder))
                {
                    Directory.CreateDirectory(appFolder);
                }
                
                // 예외 정보를 파일에 기록
                var logEntry = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] WPF UI 스레드 예외 발생\n";
                logEntry += $"예외 타입: {e.Exception.GetType().Name}\n";
                logEntry += $"예외 메시지: {e.Exception.Message}\n";
                logEntry += $"스택 트레이스:\n{e.Exception.StackTrace}\n";
                logEntry += $"내부 예외: {(e.Exception.InnerException != null ? e.Exception.InnerException.Message : "없음")}\n";
                logEntry += new string('-', 80) + "\n\n";
                
                File.AppendAllText(crashLogPath, logEntry, System.Text.Encoding.UTF8);
                
                // 디버그 콘솔에도 출력
                System.Diagnostics.Debug.WriteLine("❌❌❌ 처리되지 않은 예외 발생 (WPF UI 스레드)");
                System.Diagnostics.Debug.WriteLine($"예외 타입: {e.Exception.GetType().Name}");
                System.Diagnostics.Debug.WriteLine($"예외 메시지: {e.Exception.Message}");
                System.Diagnostics.Debug.WriteLine($"스택 트레이스: {e.Exception.StackTrace}");
                System.Diagnostics.Debug.WriteLine($"크래시 로그 저장 위치: {crashLogPath}");
            }
            catch (Exception logEx)
            {
                // 크래시 로그 저장 실패 시에도 최소한 디버그 콘솔에 출력
                System.Diagnostics.Debug.WriteLine($"❌ 크래시 로그 저장 실패: {logEx.Message}");
                System.Diagnostics.Debug.WriteLine($"원본 예외: {e.Exception.Message}");
            }
            
            // 예외를 처리했다고 표시 (앱이 계속 실행되도록)
            // 주의: 치명적인 예외인 경우 앱을 종료하는 것이 나을 수 있음
            e.Handled = true; // 앱이 계속 실행되도록 설정 (필요시 false로 변경)
        }
        
        /// <summary>
        /// 비 UI 스레드에서 발생한 처리되지 않은 예외를 처리합니다.
        /// 앱이 죽기 직전에 crash_log.txt 파일에 로그를 남깁니다.
        /// </summary>
        private void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            try
            {
                var exception = e.ExceptionObject as Exception;
                
                // ★ crash_log.txt 파일에 예외 정보 저장
                var appDataPath = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                var appFolder = Path.Combine(appDataPath, "CaptureDrag");
                var crashLogPath = Path.Combine(appFolder, "crash_log.txt");
                
                // 폴더가 없으면 생성
                if (!Directory.Exists(appFolder))
                {
                    Directory.CreateDirectory(appFolder);
                }
                
                // 예외 정보를 파일에 기록
                var logEntry = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] 비 UI 스레드 예외 발생 (종료 예정: {e.IsTerminating})\n";
                if (exception != null)
                {
                    logEntry += $"예외 타입: {exception.GetType().Name}\n";
                    logEntry += $"예외 메시지: {exception.Message}\n";
                    logEntry += $"스택 트레이스:\n{exception.StackTrace}\n";
                    logEntry += $"내부 예외: {(exception.InnerException != null ? exception.InnerException.Message : "없음")}\n";
                }
                else
                {
                    logEntry += $"예외 객체: {e.ExceptionObject}\n";
                }
                logEntry += new string('-', 80) + "\n\n";
                
                File.AppendAllText(crashLogPath, logEntry, System.Text.Encoding.UTF8);
                
                // 디버그 콘솔에도 출력
                System.Diagnostics.Debug.WriteLine("❌❌❌ 처리되지 않은 예외 발생 (비 UI 스레드)");
                if (exception != null)
                {
                    System.Diagnostics.Debug.WriteLine($"예외 타입: {exception.GetType().Name}");
                    System.Diagnostics.Debug.WriteLine($"예외 메시지: {exception.Message}");
                    System.Diagnostics.Debug.WriteLine($"스택 트레이스: {exception.StackTrace}");
                }
                System.Diagnostics.Debug.WriteLine($"종료 예정: {e.IsTerminating}");
                System.Diagnostics.Debug.WriteLine($"크래시 로그 저장 위치: {crashLogPath}");
            }
            catch (Exception logEx)
            {
                // 크래시 로그 저장 실패 시에도 최소한 디버그 콘솔에 출력
                System.Diagnostics.Debug.WriteLine($"❌ 크래시 로그 저장 실패: {logEx.Message}");
            }
        }
    }
}
