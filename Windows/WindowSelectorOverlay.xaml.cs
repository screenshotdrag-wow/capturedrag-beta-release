using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace ScreenshotDrag.Windows
{
    public partial class WindowSelectorOverlay : Window
    {
        #region Windows API Declarations
        
        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc enumProc, IntPtr lParam);
        
        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);
        
        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
        
        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hWnd);
        
        [DllImport("user32.dll")]
        private static extern bool IsWindowEnabled(IntPtr hWnd);
        
        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);
        
        [DllImport("user32.dll")]
        private static extern IntPtr GetParent(IntPtr hWnd);
        
        [DllImport("user32.dll")]
        private static extern int GetWindowTextLength(IntPtr hWnd);
        
        [DllImport("user32.dll")]
        private static extern int GetWindowText(IntPtr hWnd, System.Text.StringBuilder lpString, int nMaxCount);
        
        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
        
        [DllImport("user32.dll")]
        private static extern bool PtInRect(ref RECT lprc, POINT pt);
        
        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT lpPoint);
        
        [DllImport("user32.dll")]
        private static extern IntPtr SetCapture(IntPtr hWnd);
        
        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();
        
        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
        
        [DllImport("user32.dll")]
        private static extern bool EnableWindow(IntPtr hWnd, bool bEnable);
        
        [DllImport("user32.dll")]
        private static extern bool SetWindowLong(IntPtr hWnd, int nIndex, uint dwNewLong);
        
        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        
        [DllImport("user32.dll")]
        private static extern IntPtr GetDesktopWindow();
        
        [DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(POINT Point);
        
        [DllImport("user32.dll")]
        private static extern IntPtr ChildWindowFromPoint(IntPtr hWndParent, POINT Point);
        
        [DllImport("user32.dll")]
        private static extern IntPtr GetAncestor(IntPtr hWnd, uint gaFlags);
        
        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder lpClassName, int nMaxCount);
        
        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hWnd, int dwAttribute, out bool pvAttribute, int cbAttribute);
        
        [DllImport("user32.dll")]
        private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdcBlt, uint nFlags);
        
        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        
        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int nWidth, int nHeight);
        
        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr hdc, IntPtr hgdiobj);
        
        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);
        
        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr hdc);
        
        [DllImport("gdi32.dll")]
        private static extern IntPtr GetDC(IntPtr hWnd);
        
        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        
        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
        
        private const int GWL_EXSTYLE = -20;
        private const uint WS_EX_TOOLWINDOW = 0x00000080;
        private const uint WS_EX_APPWINDOW = 0x00040000;
        private const uint PW_RENDERFULLCONTENT = 0x00000002;
        private const uint GA_ROOT = 2;
        private const int DWMWA_CLOAKED = 13;
        
        // SetWindowPos constants
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_SHOWWINDOW = 0x0040;
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        
        // Window style constants
        private const int GWL_STYLE = -16;
        private const uint WS_DISABLED = 0x08000000;
        private const uint WS_VISIBLE = 0x10000000;
        private const int SW_HIDE = 0;
        private const int SW_SHOW = 5;
        
        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }
        
        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }
        
        #endregion
        
        #region Events
        
        public event EventHandler<IntPtr>? WindowSelected;
        public event EventHandler? CaptureCancelled;
        
        #endregion
        
        #region Private Fields
        
        private readonly List<WindowInfo> _visibleWindows = new List<WindowInfo>();
        private WindowInfo? _currentHoveredWindow = null;
        private IntPtr _overlayHandle;
        private readonly List<IntPtr> _appWindowHandles = new List<IntPtr>();
        private System.Drawing.Bitmap? _screenCapture;
        
        #endregion
        
        #region Constructor
        
        public WindowSelectorOverlay()
        {
            InitializeComponent();
            
            // Setup overlay window properties for multi-monitor support
            this.WindowStyle = WindowStyle.None;
            this.AllowsTransparency = true;
            this.Background = Brushes.Transparent; // Transparent background - overlay is handled by Path
            this.Topmost = true;
            this.ShowInTaskbar = false;
            this.Cursor = Cursors.Arrow;
            this.IsHitTestVisible = true; // Ensure we can receive mouse events
            
            // Set window to cover all monitors (virtual screen)
            this.Left = SystemParameters.VirtualScreenLeft;
            this.Top = SystemParameters.VirtualScreenTop;
            this.Width = SystemParameters.VirtualScreenWidth;
            this.Height = SystemParameters.VirtualScreenHeight;
            this.WindowState = WindowState.Normal; // Don't use Maximized for multi-monitor
            
            System.Diagnostics.Debug.WriteLine($"🪟 오버레이 초기화:");
            System.Diagnostics.Debug.WriteLine($"   위치: ({this.Left}, {this.Top})");
            System.Diagnostics.Debug.WriteLine($"   크기: {this.Width}x{this.Height}");
            System.Diagnostics.Debug.WriteLine($"   가상 스크린: Left={SystemParameters.VirtualScreenLeft}, Top={SystemParameters.VirtualScreenTop}");
            System.Diagnostics.Debug.WriteLine($"   가상 스크린: Width={SystemParameters.VirtualScreenWidth}, Height={SystemParameters.VirtualScreenHeight}");
            
            // Get overlay window handle (after window is created)
            this.SourceInitialized += (s, e) =>
            {
                _overlayHandle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                System.Diagnostics.Debug.WriteLine($"🪟 오버레이 핸들: {_overlayHandle}");
                
                // Force overlay to be on top and capture all mouse events
                SetWindowPos(_overlayHandle, HWND_TOPMOST, 0, 0, 0, 0, 
                    SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
                
                // Capture mouse to this window
                SetCapture(_overlayHandle);
                
                // 앱의 모든 창 핸들 수집 (우리 앱 창들 제외하기 위해)
                CollectAppWindowHandles();
            };
            
            // Setup mouse event handlers
            this.MouseMove += OnMouseMove;
            this.MouseLeftButtonDown += OnMouseLeftButtonDown;
            this.MouseRightButtonDown += OnMouseRightButtonDown;
            this.KeyDown += OnKeyDown;
            
            // Initialize overlay path to cover full screen
            this.Loaded += (s, e) => {
                ResetOverlayPath();
                CaptureFullScreen();
            };
            
            // Load visible windows when overlay is shown
            this.Loaded += OnLoaded;
        }
        
        #endregion
        
        #region Event Handlers
        
        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            // Step 2: Get list of visible windows
            var msg = $"🪟 === 오버레이 로드 완료 ===";
            System.Diagnostics.Debug.WriteLine(msg);
            Console.WriteLine(msg);
            
            ListAllWindows(); // Debug: List all windows first
            LoadVisibleWindows();
            
            msg = $"🪟 Loaded {_visibleWindows.Count} visible windows";
            System.Diagnostics.Debug.WriteLine(msg);
            Console.WriteLine(msg);
        }
        
        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            try
            {
                // Get mouse position in screen coordinates
                var mousePosition = e.GetPosition(this);
                var screenPoint = new POINT
                {
                    X = (int)(mousePosition.X + this.Left),
                    Y = (int)(mousePosition.Y + this.Top)
                };
                
                // Find the best window at this point using multiple methods
                var bestWindow = FindBestWindowAtPoint(screenPoint);
                
                if (bestWindow != null && bestWindow != _currentHoveredWindow)
                {
                    _currentHoveredWindow = bestWindow;
                    HighlightWindow(bestWindow);
                    var msg = $"🪟 Hovering over: '{bestWindow.Title}' ({bestWindow.Handle})";
                    System.Diagnostics.Debug.WriteLine(msg);
                    Console.WriteLine(msg);
                }
                else if (bestWindow == null && _currentHoveredWindow != null)
                {
                    _currentHoveredWindow = null;
                    ClearHighlight();
                    var msg = "🪟 No valid window under cursor";
                    System.Diagnostics.Debug.WriteLine(msg);
                    Console.WriteLine(msg);
                }
            }
            catch (Exception ex)
            {
                var msg = $"⚠️ Mouse move error: {ex.Message}";
                System.Diagnostics.Debug.WriteLine(msg);
                Console.WriteLine(msg);
            }
        }
        
        private WindowInfo? FindBestWindowAtPoint(POINT point)
        {
            try
            {
                System.Diagnostics.Debug.WriteLine($"🪟 === 2단계: 마우스 위치로 최상위 창 감지 시작 ===");
                System.Diagnostics.Debug.WriteLine($"🪟 마우스 위치: ({point.X}, {point.Y})");
                System.Diagnostics.Debug.WriteLine($"🪟 오버레이 핸들: {_overlayHandle}");
                System.Diagnostics.Debug.WriteLine($"🪟 캡처 가능한 창 목록 수: {_visibleWindows.Count}");
                
                // 2단계: WindowFromPoint로 Z-Order 문제 해결
                var windowHandle = WindowFromPoint(point);
                System.Diagnostics.Debug.WriteLine($"🪟 WindowFromPoint 결과: {windowHandle}");
                
                // 오버레이 자신이면 그 아래 창 찾기
                if (windowHandle == _overlayHandle)
                {
                    System.Diagnostics.Debug.WriteLine($"🪟 오버레이 자신이 감지됨 - 1단계 리스트에서 직접 검색");
                    
                    // 1단계에서 수집한 창 목록에서 마우스 포인트가 속한 창 찾기
                    foreach (var window in _visibleWindows)
                    {
                        if (point.X >= window.Rect.Left && 
                            point.X <= window.Rect.Right &&
                            point.Y >= window.Rect.Top && 
                            point.Y <= window.Rect.Bottom)
                        {
                            System.Diagnostics.Debug.WriteLine($"🪟 ✅ 캡처 가능 창 발견 (좌표 비교): '{window.Title}' ({window.Handle})");
                            System.Diagnostics.Debug.WriteLine($"   창 위치: ({window.Rect.Left}, {window.Rect.Top}) ~ ({window.Rect.Right}, {window.Rect.Bottom})");
                            return window;
                        }
                    }
                    
                    System.Diagnostics.Debug.WriteLine($"🪟 ❌ 좌표에 해당하는 창을 찾지 못함");
                    return null;
                }
                
                if (windowHandle != IntPtr.Zero)
                {
                    // 여러 단계로 부모 창 찾기
                    var currentWindow = windowHandle;
                    var bestWindow = IntPtr.Zero;
                    
                    // 최대 5단계까지 부모 창을 찾아보기
                    for (int i = 0; i < 5; i++)
                    {
                        var parentWindow = GetAncestor(currentWindow, GA_ROOT);
                        System.Diagnostics.Debug.WriteLine($"🪟 GetAncestor 단계 {i}: {parentWindow}");
                        
                        // 1단계에서 만든 캡처 가능 창 리스트와 비교
                        var targetWindow = _visibleWindows.FirstOrDefault(w => w.Handle == parentWindow);
                        
                        if (targetWindow != null)
                        {
                            bestWindow = parentWindow;
                            System.Diagnostics.Debug.WriteLine($"🪟 ✅ 캡처 가능 창 발견: '{targetWindow.Title}' ({targetWindow.Handle})");
                            break;
                        }
                        
                        // 더 이상 부모가 없으면 중단
                        if (parentWindow == currentWindow)
                            break;
                            
                        currentWindow = parentWindow;
                    }
                    
                    if (bestWindow != IntPtr.Zero)
                    {
                        var targetWindow = _visibleWindows.FirstOrDefault(w => w.Handle == bestWindow);
                        if (targetWindow != null)
                        {
                            return targetWindow;
                        }
                    }
                    else
                    {
                        System.Diagnostics.Debug.WriteLine($"🪟 ❌ 캡처 불가능한 창: {windowHandle} (1단계 리스트에 없음)");
                    }
                }
                
                System.Diagnostics.Debug.WriteLine("🪟 === 2단계 완료: 캡처 가능한 창 없음 ===");
                return null;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ FindBestWindowAtPoint error: {ex.Message}");
                return null;
            }
        }
        
        private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            // Always handle the event to prevent it from reaching underlying windows
            e.Handled = true;
            
            try
            {
                // Step 4: Click to select window
                var mousePosition = e.GetPosition(this);
                var screenPoint = new POINT
                {
                    X = (int)(mousePosition.X + this.Left),
                    Y = (int)(mousePosition.Y + this.Top)
                };
                
                // Check if click is over the currently highlighted window
                if (_currentHoveredWindow != null)
                {
                    var windowRect = _currentHoveredWindow.Rect;
                    if (screenPoint.X >= windowRect.Left && screenPoint.X <= windowRect.Right &&
                        screenPoint.Y >= windowRect.Top && screenPoint.Y <= windowRect.Bottom)
                    {
                        // Click is over the highlighted window - capture it
                        System.Diagnostics.Debug.WriteLine($"🪟 Window selected: {_currentHoveredWindow.Title}");
                        Console.WriteLine($"🪟 Window selected: {_currentHoveredWindow.Title}");
                        
                        // Hide overlay first, then capture after a short delay
                        this.Hide();
                        
                        // Wait for overlay to be hidden, then trigger capture
                        var timer = new DispatcherTimer();
                        timer.Interval = TimeSpan.FromMilliseconds(100);
                        timer.Tick += (s, args) =>
                        {
                            timer.Stop();
                            ReleaseCapture();
                            WindowSelected?.Invoke(this, _currentHoveredWindow.Handle);
                            this.Close();
                        };
                        timer.Start();
                        
                        e.Handled = true;
                        return;
                    }
                }
                
                // B. Background clicked - cancel capture
                System.Diagnostics.Debug.WriteLine("🪟 Background clicked - cancelling capture");
                Console.WriteLine("🪟 Background clicked - cancelling capture");
                ReleaseCapture();
                CaptureCancelled?.Invoke(this, EventArgs.Empty);
                this.Close();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Mouse click error: {ex.Message}");
                ReleaseCapture();
                CaptureCancelled?.Invoke(this, EventArgs.Empty);
                this.Close();
            }
        }
        
        private void OnMouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            // Right click or ESC: cancel
            System.Diagnostics.Debug.WriteLine("🪟 Right click - cancelling capture");
            ReleaseCapture();
            CaptureCancelled?.Invoke(this, EventArgs.Empty);
            this.Close();
        }
        
        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                // ESC: cancel
                System.Diagnostics.Debug.WriteLine("🪟 ESC pressed - cancelling capture");
                ReleaseCapture();
                CaptureCancelled?.Invoke(this, EventArgs.Empty);
                this.Close();
            }
        }
        
        protected override void OnClosed(EventArgs e)
        {
            // Release mouse capture when window is closed
            ReleaseCapture();
            base.OnClosed(e);
        }
        
        #endregion
        
        #region Window Detection Methods
        
        private void CollectAppWindowHandles()
        {
            _appWindowHandles.Clear();
            
            try
            {
                // 현재 프로세스의 모든 WPF 창 수집
                foreach (Window window in Application.Current.Windows)
                {
                    try
                    {
                        var handle = new System.Windows.Interop.WindowInteropHelper(window).Handle;
                        if (handle != IntPtr.Zero)
                        {
                            _appWindowHandles.Add(handle);
                            var windowTitle = window.Title ?? window.GetType().Name;
                            System.Diagnostics.Debug.WriteLine($"🪟 앱 창 제외 목록에 추가: '{windowTitle}' ({handle})");
                        }
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"⚠️ 창 핸들 가져오기 실패: {ex.Message}");
                    }
                }
                
                System.Diagnostics.Debug.WriteLine($"🪟 총 {_appWindowHandles.Count}개의 앱 창을 제외 목록에 추가함");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ CollectAppWindowHandles error: {ex.Message}");
            }
        }
        
        private void LoadVisibleWindows()
        {
            _visibleWindows.Clear();
            
            System.Diagnostics.Debug.WriteLine("🪟 === 1단계: 캡처 가능한 모든 창 목록 수집 시작 ===");
            System.Diagnostics.Debug.WriteLine($"🪟 오버레이 핸들: {_overlayHandle}");
            
            EnumWindows((hWnd, lParam) =>
            {
                // 1단계 필터링 로직 (제안된 로직 적용)
                if (IsCapturableWindow(hWnd))
                {
                    var title = GetWindowTitle(hWnd);
                    GetWindowRect(hWnd, out RECT rect);
                    
                    _visibleWindows.Add(new WindowInfo
                    {
                        Handle = hWnd,
                        Rect = rect,
                        Title = title
                    });
                    
                    System.Diagnostics.Debug.WriteLine($"🪟 ✅ 캡처 가능 창 추가: '{title}' ({hWnd})");
                    System.Diagnostics.Debug.WriteLine($"   위치: ({rect.Left}, {rect.Top}) ~ ({rect.Right}, {rect.Bottom})");
                    System.Diagnostics.Debug.WriteLine($"   크기: {rect.Right - rect.Left}x{rect.Bottom - rect.Top}");
                }
                return true;
            }, IntPtr.Zero);
            
            System.Diagnostics.Debug.WriteLine($"🪟 === 1단계 완료: 총 {_visibleWindows.Count}개 창 수집 ===");
            
            // 수집된 창 목록 요약
            if (_visibleWindows.Count > 0)
            {
                System.Diagnostics.Debug.WriteLine($"🪟 📋 수집된 창 목록:");
                foreach (var window in _visibleWindows)
                {
                    System.Diagnostics.Debug.WriteLine($"   - {window.Title} ({window.Handle})");
                }
            }
            else
            {
                System.Diagnostics.Debug.WriteLine($"🪟 ⚠️ 경고: 캡처 가능한 창이 하나도 없습니다!");
            }
        }
        
        // 1단계: 캡처 가능한 창인지 확인하는 새로운 메서드
        private bool IsCapturableWindow(IntPtr hWnd)
        {
            try
            {
                // 필수 API 체크들
                if (!IsWindow(hWnd) || !IsWindowVisible(hWnd))
                    return false;
                
                // 최소화된 창 제외
                if (IsIconic(hWnd))
                    return false;
                
                // 자신(오버레이 창) 제외
                if (hWnd == _overlayHandle)
                    return false;
                
                // 우리 앱의 모든 창 제외 (MainWindow, EditorWindow, SettingsWindow 등)
                if (_appWindowHandles.Contains(hWnd))
                {
                    var windowTitle = GetWindowTitle(hWnd);
                    System.Diagnostics.Debug.WriteLine($"🪟 우리 앱 창 제외: '{windowTitle}' ({hWnd})");
                    return false;
                }
                
                // 창 크기 확인
                GetWindowRect(hWnd, out RECT rect);
                var width = rect.Right - rect.Left;
                var height = rect.Bottom - rect.Top;
                
                // 비정상적으로 작은 창 제외 
                // 최소 100x100 크기 이상이어야 함 (작은 컨트롤이나 시스템 창 제외)
                if (width < 100 || height < 100)
                    return false;
                
                // 화면 영역과 교차하는지 확인 (화면에 보이는 창만 선택)
                var virtualScreenLeft = (int)SystemParameters.VirtualScreenLeft;
                var virtualScreenTop = (int)SystemParameters.VirtualScreenTop;
                var virtualScreenRight = virtualScreenLeft + (int)SystemParameters.VirtualScreenWidth;
                var virtualScreenBottom = virtualScreenTop + (int)SystemParameters.VirtualScreenHeight;
                
                // 창이 화면 영역과 겹치는지 확인
                bool isOnScreen = !(rect.Right < virtualScreenLeft || 
                                   rect.Left > virtualScreenRight ||
                                   rect.Bottom < virtualScreenTop || 
                                   rect.Top > virtualScreenBottom);
                
                if (!isOnScreen)
                {
                    System.Diagnostics.Debug.WriteLine($"🪟 화면 밖 창 제외: 창 영역({rect.Left}, {rect.Top}, {rect.Right}, {rect.Bottom}) vs 화면({virtualScreenLeft}, {virtualScreenTop}, {virtualScreenRight}, {virtualScreenBottom})");
                    return false;
                }
                
                // 창이 화면 밖에 너무 많이 벗어난 경우 제외 (일부만 보이는 경우도 허용)
                int visibleWidth = Math.Min(rect.Right, virtualScreenRight) - Math.Max(rect.Left, virtualScreenLeft);
                int visibleHeight = Math.Min(rect.Bottom, virtualScreenBottom) - Math.Max(rect.Top, virtualScreenTop);
                
                // 최소 10% 이상이 화면에 보여야 함
                if (visibleWidth < width * 0.1 || visibleHeight < height * 0.1)
                {
                    System.Diagnostics.Debug.WriteLine($"🪟 화면에 충분히 보이지 않는 창 제외: 보이는 크기({visibleWidth}x{visibleHeight}) vs 전체 크기({width}x{height})");
                    return false;
                }
                
                // 화면 전체 또는 거의 전체를 차지하는 창 제외 (바탕화면, 시스템 레이어 등)
                // 약간의 여유를 두고 화면 크기의 95% 이상인 경우 제외
                var screenWidth = virtualScreenRight - virtualScreenLeft;
                var screenHeight = virtualScreenBottom - virtualScreenTop;
                
                if (width >= screenWidth * 0.95 && height >= screenHeight * 0.95)
                {
                    System.Diagnostics.Debug.WriteLine($"🪟 전체화면 크기 창 제외: 창 크기({width}x{height}) vs 화면 크기({screenWidth}x{screenHeight})");
                    return false;
                }
                
                // 창 제목 확인 (제목 없는 창도 허용 - 크롬 내부 창들)
                var titleLength = GetWindowTextLength(hWnd);
                var title = GetWindowTitle(hWnd);
                
                // 클래스 이름으로 시스템 창 제외
                var className = new System.Text.StringBuilder(256);
                GetClassName(hWnd, className, className.Capacity);
                var classNameStr = className.ToString();
                
                // 더 엄격한 시스템 창 제외
                var excludedClasses = new[] { 
                    "Progman", "WorkerW", "Shell_TrayWnd", "Button", "Static", "Edit", "ComboBox",
                    "ListBox", "ScrollBar", "Toolbar", "StatusBar", "ReBarWindow32", "MSTaskSwWClass",
                    "TrayNotifyWnd", "SysPager", "ToolbarWindow32", "Intermediate D3D Window",
                    "GDI+ Window", "DesktopWindowXamlSource", "SysListView32", "DirectUIHWND",
                    "Windows.UI.Core.CoreWindow", "ApplicationFrameWindow"
                };
                
                if (excludedClasses.Any(excluded => classNameStr.Contains(excluded)))
                {
                    System.Diagnostics.Debug.WriteLine($"🪟 시스템 창 제외 (클래스): '{title}' - 클래스: {classNameStr}");
                    return false;
                }
                
                // 제목으로 시스템 창 제외
                var excludedTitles = new[] { 
                    "Program Manager", "Default IME", "MSCTFIME UI", "DWM", "Windows Input Experience",
                    "Desktop", "Desktop Window Manager", "Windows Shell Experience Host",
                    "설정" // Windows 설정 앱
                };
                
                if (!string.IsNullOrWhiteSpace(title) && excludedTitles.Any(excluded => title.Contains(excluded)))
                {
                    System.Diagnostics.Debug.WriteLine($"🪟 시스템 창 제외 (제목): '{title}'");
                    return false;
                }
                
                // 제목이 없는 창은 제외 (대부분 시스템 창이거나 백그라운드 프로세스)
                // 단, 크기가 충분히 큰 경우는 예외 (일부 앱은 제목이 없을 수 있음)
                if (string.IsNullOrWhiteSpace(title))
                {
                    // 크기가 작으면 무조건 제외
                    if (width < 200 || height < 200)
                    {
                        System.Diagnostics.Debug.WriteLine($"🪟 제목 없는 작은 창 제외: 크기 {width}x{height}, 클래스: {classNameStr}");
                        return false;
                    }
                    
                    // 크기가 크더라도 특정 클래스는 제외
                    var excludedClassesNoTitle = new[] { "Shell_SecondaryTrayWnd", "XamlExplorerHostIslandWindow" };
                    if (excludedClassesNoTitle.Any(excluded => classNameStr.Contains(excluded)))
                    {
                        System.Diagnostics.Debug.WriteLine($"🪟 제목 없는 시스템 창 제외: 클래스 {classNameStr}");
                        return false;
                    }
                }
                
                // 부모 창이 있는 경우 제외 (자식 창은 대부분 컨트롤이나 내부 요소)
                var parent = GetParent(hWnd);
                if (parent != IntPtr.Zero)
                {
                    System.Diagnostics.Debug.WriteLine($"🪟 자식 창 제외: '{title}' - 부모: {parent}");
                    return false;
                }
                
                // WS_EX_TOOLWINDOW 스타일 제외
                var exStyle = GetWindowLong(hWnd, GWL_EXSTYLE);
                if ((exStyle & WS_EX_TOOLWINDOW) != 0 && (exStyle & WS_EX_APPWINDOW) == 0)
                {
                    System.Diagnostics.Debug.WriteLine($"🪟 도구 창 제외: '{title}'");
                    return false;
                }
                
                // DWM Cloaked 속성 확인 (가상 데스크톱에 있거나 숨겨진 UWP 앱)
                try
                {
                    if (DwmGetWindowAttribute(hWnd, DWMWA_CLOAKED, out bool isCloaked, sizeof(bool)) == 0 && isCloaked)
                        return false;
                }
                catch
                {
                    // DWM API 실패 시 무시하고 계속 진행
                }
                
                System.Diagnostics.Debug.WriteLine($"🪟 캡처 가능 창 후보: '{title}' ({hWnd}) - 클래스: {classNameStr} - 크기: {width}x{height} - 화면 내 크기: {visibleWidth}x{visibleHeight}");
                
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ IsCapturableWindow error: {ex.Message}");
                return false;
            }
        }
        
        // Debug method to list all windows
        private void ListAllWindows()
        {
            System.Diagnostics.Debug.WriteLine("🪟 === ALL WINDOWS DEBUG LIST ===");
            
            EnumWindows((hWnd, lParam) =>
            {
                var title = GetWindowTitle(hWnd);
                var isVisible = IsWindowVisible(hWnd);
                var isEnabled = IsWindowEnabled(hWnd);
                var isIconic = IsIconic(hWnd);
                var parent = GetParent(hWnd);
                
                GetWindowRect(hWnd, out RECT rect);
                var width = rect.Right - rect.Left;
                var height = rect.Bottom - rect.Top;
                
                var exStyle = GetWindowLong(hWnd, GWL_EXSTYLE);
                var isToolWindow = (exStyle & WS_EX_TOOLWINDOW) != 0;
                var isAppWindow = (exStyle & WS_EX_APPWINDOW) != 0;
                
                System.Diagnostics.Debug.WriteLine($"🪟 {hWnd}: '{title}' - Visible:{isVisible} Enabled:{isEnabled} Iconic:{isIconic} Parent:{parent} Size:{width}x{height} Tool:{isToolWindow} App:{isAppWindow}");
                
                return true;
            }, IntPtr.Zero);
            
            System.Diagnostics.Debug.WriteLine("🪟 === END WINDOWS LIST ===");
        }
        
        private bool IsValidWindow(IntPtr hWnd)
        {
            try
            {
                // Basic validation
                if (!IsWindow(hWnd) || !IsWindowVisible(hWnd))
                    return false;
                
                // Exclude this overlay window
                if (hWnd == _overlayHandle)
                    return false;
                
                // Exclude desktop window
                var desktopWindow = GetDesktopWindow();
                if (hWnd == desktopWindow)
                    return false;
                
                // Exclude minimized windows
                if (IsIconic(hWnd))
                    return false;
                
                // Get window bounds
                GetWindowRect(hWnd, out RECT rect);
                var width = rect.Right - rect.Left;
                var height = rect.Bottom - rect.Top;
                
                // Strict size filtering to avoid desktop selection
                if (width < 100 || height < 100)
                    return false;
                
                // Exclude very large windows (desktop, system overlays)
                if (width > 3000 || height > 3000)
                    return false;
                
                // Get window title
                var title = GetWindowTitle(hWnd);
                
                // Exclude system windows and desktop-related windows
                var excludedTitles = new[] { 
                    "Program Manager", "Default IME", "MSCTFIME UI", "DWM", "Windows Input Experience",
                    "Shell_TrayWnd", "WorkerW", "Progman", "Button", "Static", "Edit", "ComboBox",
                    "ListBox", "ScrollBar", "Toolbar", "StatusBar", "ReBarWindow32", "MSTaskSwWClass",
                    "TrayNotifyWnd", "SysPager", "ToolbarWindow32", "Intermediate D3D Window",
                    "GDI+ Window", "DesktopWindowXamlSource", "NVIDIA GeForce Overlay",
                    "Desktop", "Desktop Window Manager", "Windows Shell Experience Host"
                };
                
                if (excludedTitles.Any(excluded => title.Contains(excluded)))
                    return false;
                
                // Exclude windows without titles (often system windows)
                if (string.IsNullOrWhiteSpace(title))
                    return false;
                
                // Check if window is on screen
                if (rect.Left < -1000 || rect.Top < -1000 || rect.Right > 10000 || rect.Bottom > 10000)
                    return false;
                
                // Check window extended style to exclude tool windows
                var exStyle = GetWindowLong(hWnd, GWL_EXSTYLE);
                if ((exStyle & WS_EX_TOOLWINDOW) != 0)
                    return false;
                
                System.Diagnostics.Debug.WriteLine($"🪟 Valid window: '{title}' - Size: {width}x{height}");
                
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ IsValidWindow error: {ex.Message}");
                return false;
            }
        }
        
        
        private string GetWindowTitle(IntPtr hWnd)
        {
            try
            {
                var length = GetWindowTextLength(hWnd);
                if (length > 0)
                {
                    var title = new System.Text.StringBuilder(length + 1);
                    GetWindowText(hWnd, title, title.Capacity);
                    return title.ToString();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ GetWindowTitle error: {ex.Message}");
            }
            return "";
        }
        
        #endregion
        
        #region Highlighting Methods
        
        private void HighlightWindow(WindowInfo window)
        {
            try
            {
                // 클래스명도 가져와서 로그에 출력
                var className = new System.Text.StringBuilder(256);
                GetClassName(window.Handle, className, className.Capacity);
                var classNameStr = className.ToString();
                
                // Update overlay path to exclude selected window area
                UpdateOverlayPath(window);
                
                // Create highlight border using Rectangle for dashed stroke
                var highlightBorder = new System.Windows.Shapes.Rectangle
                {
                    Stroke = new SolidColorBrush(Colors.White),
                    StrokeThickness = 2,
                    Fill = new SolidColorBrush(Colors.Transparent), // Transparent background - show original window
                    StrokeDashArray = new DoubleCollection { 1, 1 } // Dashed line like area capture
                };
                
                // Position highlight border over the window
                System.Windows.Controls.Canvas.SetLeft(highlightBorder, window.Rect.Left);
                System.Windows.Controls.Canvas.SetTop(highlightBorder, window.Rect.Top);
                highlightBorder.Width = window.Rect.Right - window.Rect.Left;
                highlightBorder.Height = window.Rect.Bottom - window.Rect.Top;
                
                // Clear previous highlight and add new one
                HighlightCanvas.Children.Clear();
                HighlightCanvas.Children.Add(highlightBorder);
                
                // 디버그 정보는 상용화를 위해 제거
                
                var msg = $"🪟 ✅ 하이라이트 중인 창: 제목='{window.Title}', 클래스={classNameStr}, 핸들={window.Handle}, 위치=({window.Rect.Left},{window.Rect.Top}), 크기={window.Rect.Right - window.Rect.Left}x{window.Rect.Bottom - window.Rect.Top}";
                System.Diagnostics.Debug.WriteLine(msg);
                Console.WriteLine(msg);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Highlight error: {ex.Message}");
            }
        }
        
        private void ClearHighlight()
        {
            HighlightCanvas.Children.Clear();
            // Reset overlay to cover full screen
            ResetOverlayPath();
        }
        
        private void UpdateOverlayPath(WindowInfo window)
        {
            try
            {
                // Create a geometry that covers the full screen but excludes the selected window
                var fullScreenGeometry = new RectangleGeometry(new Rect(0, 0, this.Width, this.Height));
                var windowGeometry = new RectangleGeometry(new Rect(
                    window.Rect.Left, 
                    window.Rect.Top, 
                    window.Rect.Right - window.Rect.Left, 
                    window.Rect.Bottom - window.Rect.Top));
                
                // Combine geometries to create a cutout
                var combinedGeometry = new CombinedGeometry(GeometryCombineMode.Exclude, fullScreenGeometry, windowGeometry);
                
                // Apply the geometry to the overlay path
                OverlayPath.Data = combinedGeometry;
                
                // No need for transparent overlay - we handle clicks at window level
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ UpdateOverlayPath error: {ex.Message}");
            }
        }
        
        
        private void ResetOverlayPath()
        {
            try
            {
                // Reset to full screen coverage
                OverlayPath.Data = new RectangleGeometry(new Rect(0, 0, this.Width, this.Height));
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ ResetOverlayPath error: {ex.Message}");
            }
        }
        
        private void CaptureFullScreen()
        {
            try
            {
                // Capture the entire screen
                var screenWidth = (int)SystemParameters.VirtualScreenWidth;
                var screenHeight = (int)SystemParameters.VirtualScreenHeight;
                var screenLeft = (int)SystemParameters.VirtualScreenLeft;
                var screenTop = (int)SystemParameters.VirtualScreenTop;
                
                _screenCapture = new System.Drawing.Bitmap(screenWidth, screenHeight);
                using (var graphics = System.Drawing.Graphics.FromImage(_screenCapture))
                {
                    graphics.CopyFromScreen(screenLeft, screenTop, 0, 0, new System.Drawing.Size(screenWidth, screenHeight));
                }
                
                System.Diagnostics.Debug.WriteLine($"🪟 Full screen captured: {screenWidth}x{screenHeight}");
                
                // Set the frozen screen image
                SetFrozenScreenBackground();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ CaptureFullScreen error: {ex.Message}");
            }
        }
        
        private void SetFrozenScreenBackground()
        {
            try
            {
                if (_screenCapture != null)
                {
                    // Convert bitmap to BitmapImage
                    var bitmapImage = new System.Windows.Media.Imaging.BitmapImage();
                    using (var ms = new System.IO.MemoryStream())
                    {
                        _screenCapture.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                        ms.Position = 0;
                        bitmapImage.BeginInit();
                        bitmapImage.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                        bitmapImage.StreamSource = ms;
                        bitmapImage.EndInit();
                    }
                    
                    FrozenScreenImage.Source = bitmapImage;
                    
                    // Position the image to cover the virtual screen
                    FrozenScreenImage.Margin = new Thickness(
                        SystemParameters.VirtualScreenLeft,
                        SystemParameters.VirtualScreenTop,
                        0, 0);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ SetFrozenScreenBackground error: {ex.Message}");
            }
        }
        
        
        #endregion
        
        #region Helper Classes
        
        private class WindowInfo
        {
            public IntPtr Handle { get; set; }
            public RECT Rect { get; set; }
            public string Title { get; set; } = "";
        }
        
        #endregion
    }
}