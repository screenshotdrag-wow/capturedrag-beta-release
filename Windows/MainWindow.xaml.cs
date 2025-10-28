using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using ScreenshotDrag.Utils;

namespace ScreenshotDrag.Windows
{
    public partial class MainWindow : Window
    {
        public enum CaptureMode
        {
            Area,       // 영역 선택 캡처
            FullScreen, // 전체 화면 캡처
            Window      // 창 캡처
        }
        public event Action? HotKeyPressed;

        // Continuous capture mode
        private bool _isContinuousCaptureMode = false;
        private bool _savedEditModeState = false; // 연속 캡처 전 에디터 모드 상태 저장
        
        // Current capture mode
        private CaptureMode _currentCaptureMode = CaptureMode.Area;
        
        
        // Saved editor mode position for consistent window placement
        private static double _savedEditorModeLeft = double.NaN;
        private static double _savedEditorModeTop = double.NaN;
        
        // Capture toolbar window
        private CaptureToolbarWindow? _captureToolbar = null;
        
        // Current active selection window
        private SelectionOverlayWindow? _currentSelectionWindow = null;
        
        // Current active editor window for layer synchronization
        private EditorWindow? _currentEditorWindow = null;
        
        // Thumbnail selection (pre-allocate for 8 items to reduce reallocations)
        private int _selectedThumbnailIndex = -1;
        private readonly List<System.Windows.Controls.Border> _thumbnailBorders = new List<System.Windows.Controls.Border>(8);
        private readonly List<string> _thumbnailFilePaths = new List<string>(8);
        private readonly List<System.Drawing.Bitmap> _thumbnailBitmaps = new List<System.Drawing.Bitmap>(8);
        private readonly HashSet<int> _selectedThumbnailIndices = new HashSet<int>();
        
        // Selection number display controls
        private readonly List<System.Windows.Controls.Border> _selectionNumberBackgrounds = new List<System.Windows.Controls.Border>(8);
        private readonly List<System.Windows.Controls.TextBlock> _selectionNumbers = new List<System.Windows.Controls.TextBlock>(8);
        
        // Track selection order (click order)
        private readonly List<int> _selectionOrder = new List<int>(8);
        
        // Range selection
        private bool _isRangeSelecting = false;
        private System.Windows.Point _rangeSelectionStart;
        private System.Windows.Shapes.Rectangle? _selectionRectangle;
        
        // Performance optimization for drag operations
        private DateTime _lastUpdateTime = DateTime.MinValue;
        private DateTime _lastSelectionUpdateTime = DateTime.MinValue;
        private const int UPDATE_THROTTLE_MS = 16; // ~60 FPS - balanced performance
        private const int SELECTION_UPDATE_THROTTLE_MS = 50; // Update selection less frequently for better performance
        
        // Cache styles to avoid FindResource calls during drag operations
        private System.Windows.Style? _cachedThumbnailBorderStyle;
        private System.Windows.Style? _cachedSelectedThumbnailBorderStyle;
        
        // Cache thumbnail size info to avoid recalculation during drag operations
        private ThumbnailSizeInfo? _cachedThumbnailSizeInfo;
        private DateTime _thumbnailSizeCacheTime = DateTime.MinValue;
        
        // Prevent duplicate image display
        private bool _isDisplayingImage = false;
        
        // Editor Window
        private EditorWindow? _editorWindow = null;
        


        // 디버그 로그 파일 경로 (DEBUG 모드에서만 사용)
#if DEBUG
        private readonly string _debugLogPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Desktop), 
            "screenshotdrag_detailed_debug.log"
        );
#endif
        
        /// <summary>
        /// Writes a debug message to both console and log file.
        /// File logging only occurs in DEBUG builds.
        /// </summary>
        /// <param name="message">The debug message to write</param>
        private void WriteDebugLog(string message)
        {
            try
            {
                string logMessage = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {message}";
                System.Diagnostics.Debug.WriteLine(logMessage);
#if DEBUG
                File.AppendAllText(_debugLogPath, logMessage + Environment.NewLine);
#endif
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to write debug log: {ex.Message}");
            }
        }
        
        /// <summary>
        /// Logs current memory usage for debugging purposes.
        /// File logging only occurs in DEBUG builds.
        /// </summary>
        /// <param name="context">Context description for the memory usage log</param>
        private void LogMemoryUsage(string context)
        {
            try
            {
                var process = System.Diagnostics.Process.GetCurrentProcess();
                var memoryMB = process.WorkingSet64 / 1024 / 1024;
                var logMessage = $"🧠 Memory Usage [{context}]: {memoryMB} MB";
                System.Diagnostics.Debug.WriteLine(logMessage);
#if DEBUG
                File.AppendAllText(_debugLogPath, logMessage + Environment.NewLine);
#endif
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to log memory usage: {ex.Message}");
            }
        }

        public MainWindow()
        {
            FileLogger.Log("========================================");
            FileLogger.Log("🚀 APPLICATION STARTING");
            FileLogger.Log("========================================");
            
            InitializeComponent();
            
            // Ensure window shows in taskbar
            this.ShowInTaskbar = true;
            
            // 시작 시 최상단 표시, 1초 후 일반 창으로 전환
            this.Topmost = true;
            System.Threading.Tasks.Task.Delay(1000).ContinueWith(_ =>
            {
                this.Dispatcher.Invoke(() => this.Topmost = false);
            });
            
            InitializeJumpList();
            
            // Add size changed event for responsive thumbnail sizing
            this.SizeChanged += MainWindow_SizeChanged;
            
            // Add mouse click event for deselecting when clicking outside
            this.MouseLeftButtonDown += MainWindow_MouseLeftButtonDown;
            
            // 최소화 버튼을 누르면 트레이로 최소화
            this.StateChanged += MainWindow_StateChanged;
            
            // 창 활성화 시 편집창과 레이어 동기화
            this.Activated += MainWindow_Activated;
            
            // Check license status on startup
            var licenseType = LicenseManager.GetLicenseType();
            System.Diagnostics.Debug.WriteLine($"🚀 App started with license: {licenseType}");
            
            // Update app title style based on license
            UpdateAppTitleStyle(licenseType);
            
            // Update license badge
            UpdateLicenseBadge(licenseType);
            
            // Initialize capture count display
            UpdateCaptureCountDisplay();
            
            // Cache styles for performance
            _cachedThumbnailBorderStyle = (System.Windows.Style)this.FindResource("ThumbnailBorderStyle");
            _cachedSelectedThumbnailBorderStyle = (System.Windows.Style)this.FindResource("SelectedThumbnailBorderStyle");
            
            // Add keyboard event handlers for thumbnail navigation
            this.KeyDown += MainWindow_KeyDown;
            this.Focusable = true;
            
            // Add mouse events to Canvas for range selection
            CapturedImagesPanel.MouseLeftButtonDown += CapturedImagesPanel_MouseLeftButtonDown;
            CapturedImagesPanel.MouseMove += CapturedImagesPanel_MouseMove;
            CapturedImagesPanel.MouseLeftButtonUp += CapturedImagesPanel_MouseLeftButtonUp;
            CapturedImagesPanel.MouseLeave += CapturedImagesPanel_MouseLeave;
            
            // Update Canvas size when Canvas size changes
            CapturedImagesPanel.SizeChanged += (s, e) => {
                UpdateThumbnailPositions();
            };
            
            // 창 크기 변경 시 레이아웃 업데이트
            this.StateChanged += (s, e) =>
            {
                // 창 상태가 변경되면 썸네일 위치 업데이트
                System.Threading.Tasks.Task.Delay(100).ContinueWith(_ => 
                {
                    this.Dispatcher.Invoke(() => {
                        UpdateThumbnailPositions();
                    });
                });
            };
            
            // Set window position before showing to prevent jump
            this.SourceInitialized += (s, e) =>
            {
                // Set position as early as possible
                CalculateAndSetWindowPositions();
            };
            
            // Pre-warm JIT for SelectionOverlayWindow to avoid first-capture lag
            this.Loaded += (s, e) =>
            {
                // Register hotkeys after window is fully loaded
                RegisterGlobalHotkey();
                
                System.Threading.Tasks.Task.Run(() =>
                {
                    // Force JIT compilation in background
                    var warmup = new SelectionOverlayWindow();
                    Dispatcher.Invoke(() => warmup.Close());
                });
            };
        }

        private void MainWindow_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            // Invalidate thumbnail size cache when window size changes
            _cachedThumbnailSizeInfo = null;
            
            // Update thumbnail sizes and positions when window size changes
            UpdateThumbnailSizes();
            
            // Also update positions to ensure proper layout
            System.Threading.Tasks.Task.Delay(50).ContinueWith(_ => 
            {
                this.Dispatcher.Invoke(() => {
                    UpdateThumbnailPositions();
                });
            });
        }

        private void MainWindow_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            // Check if click is on a thumbnail or its children
            var clickedElement = e.OriginalSource as System.Windows.FrameworkElement;
            bool isClickOnThumbnail = false;
            
            // Check if the clicked element is part of a thumbnail
            while (clickedElement != null)
            {
                if (clickedElement is System.Windows.Controls.Border border && 
                    _thumbnailBorders.Contains(border))
                {
                    isClickOnThumbnail = true;
                    break;
                }
                clickedElement = clickedElement.Parent as System.Windows.FrameworkElement;
            }
            
            // If click is not on a thumbnail and we have selections, clear them
            if (!isClickOnThumbnail && _selectedThumbnailIndices.Count > 0)
            {
                System.Diagnostics.Debug.WriteLine($"🖱️ Clicked outside thumbnails - clearing {_selectedThumbnailIndices.Count} selections");
                ClearAllSelections();
            }
        }

        // 썸네일 크기 계산을 위한 헬퍼 구조체
        private struct ThumbnailSizeInfo
        {
            public double ItemsPerRow;
            public double ThumbnailWidth;
            public double ThumbnailHeight;
            public double Spacing;
            public double Padding;
        }

        // 썸네일 크기를 계산하는 공통 함수 (캐싱 포함)
        private ThumbnailSizeInfo CalculateThumbnailSize(bool forceRecalculate = false)
        {
            // Check cache validity (100ms cache for drag operations)
            if (!forceRecalculate && _cachedThumbnailSizeInfo.HasValue && 
                (DateTime.Now - _thumbnailSizeCacheTime).TotalMilliseconds < 100)
            {
                return _cachedThumbnailSizeInfo.Value;
            }
            
            var spacing = 8.0;
            var padding = 25.0;
            
            var currentWindowWidth = this.ActualWidth;
            bool isMaximized = this.WindowState == System.Windows.WindowState.Maximized;
            bool isLargeWindow = currentWindowWidth >= 1200;
            
            double itemsPerRow;
            double thumbnailWidth;
            
            if (isMaximized && isLargeWindow)
            {
                // 전체창이면서 큰 창: 동적으로 10개 정도까지 확장
                var availableWidth = currentWindowWidth - (padding * 2);
                itemsPerRow = Math.Max(4, Math.Min(10, (int)((availableWidth + spacing) / (120 + spacing)))); // 120px 기준으로 계산
                thumbnailWidth = 120; // 큰 창에서는 고정 크기
            }
            else
            {
            // 기본창: 4열 고정, 창 크기에 맞춰 썸네일 크기 조정
            itemsPerRow = 4.0;
            var availableWidth = currentWindowWidth - (padding * 2);
            var requiredSpacing = (itemsPerRow - 1) * spacing;
            thumbnailWidth = (availableWidth - requiredSpacing) / itemsPerRow;
            
            // 500px 창 기준으로 정확한 계산: (500 - 50 - 24) / 4 = 426 / 4 = 106.5px
            // 안전하게 여유를 두고 100px로 고정
            thumbnailWidth = 100;
            }
            
            var thumbnailHeight = thumbnailWidth * 0.75; // 4:3 비율 유지
            
            // 디버깅 로그
            System.Diagnostics.Debug.WriteLine($"📐 Thumbnail Calc: Window={currentWindowWidth}, isMaximized={isMaximized}, itemsPerRow={itemsPerRow}, thumbnailWidth={thumbnailWidth}");
            
            // Cache the result
            var result = new ThumbnailSizeInfo
            {
                ItemsPerRow = itemsPerRow,
                ThumbnailWidth = thumbnailWidth,
                ThumbnailHeight = thumbnailHeight,
                Spacing = spacing,
                Padding = padding
            };
            
            _cachedThumbnailSizeInfo = result;
            _thumbnailSizeCacheTime = DateTime.Now;
            
            return result;
        }

        private void UpdateThumbnailSizes()
        {
            var sizeInfo = CalculateThumbnailSize(forceRecalculate: true);
            
            // Batch update for performance - skip Rectangle (DragSelectionRectangle)
            foreach (var child in CapturedImagesPanel.Children)
            {
                if (child is System.Windows.Controls.Border border && border.Child is System.Windows.Controls.Grid grid)
                {
                    // Update grid size
                    grid.Width = sizeInfo.ThumbnailWidth;
                    grid.Height = sizeInfo.ThumbnailHeight;
                    
                    // Optimized image search - avoid LINQ overhead
                    foreach (var gridChild in grid.Children)
                    {
                        if (gridChild is System.Windows.Controls.Image image)
                        {
                            image.Width = sizeInfo.ThumbnailWidth - 10;  // 버튼을 위한 공간 확보
                            image.Height = sizeInfo.ThumbnailHeight - 10;
                            break; // Only one image per grid
                        }
                    }
                }
            }
            
            // Update thumbnail positions after size change
            UpdateThumbnailPositions();
        }

        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        
        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        
        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);
        
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();
        
        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, IntPtr ProcessId);
        
        [DllImport("user32.dll")]
        private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
        
        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();
        
        [DllImport("dwmapi.dll")]
        private static extern int DwmFlush();
        
        [DllImport("user32.dll")]
        private static extern IntPtr GetDesktopWindow();
        
        [DllImport("user32.dll")]
        private static extern bool InvalidateRect(IntPtr hWnd, IntPtr lpRect, bool bErase);
        
        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
        
        [DllImport("user32.dll")]
        private static extern bool PrintWindow(IntPtr hWnd, IntPtr hdcBlt, uint nFlags);
        
        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hWnd);
        
        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        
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
        private static extern bool BitBlt(IntPtr hdc, int nXDest, int nYDest, int nWidth, int nHeight,
            IntPtr hdcSrc, int nXSrc, int nYSrc, uint dwRop);
        
        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }
        
        [DllImport("user32.dll")]
        private static extern bool UpdateWindow(IntPtr hWnd);
        
        private const int SW_HIDE = 0;
        private const int SW_SHOW = 5;
        
        // Force window to foreground (bypassing Windows restrictions)
        private void ForceWindowToForeground(IntPtr hWnd)
        {
            try
            {
                // Get current foreground window thread
                IntPtr foregroundWindow = GetForegroundWindow();
                uint foregroundThreadId = GetWindowThreadProcessId(foregroundWindow, IntPtr.Zero);
                uint currentThreadId = GetCurrentThreadId();
                
                // Attach input threads to allow SetForegroundWindow to work
                if (foregroundThreadId != currentThreadId)
                {
                    AttachThreadInput(foregroundThreadId, currentThreadId, true);
                    SetForegroundWindow(hWnd);
                    AttachThreadInput(foregroundThreadId, currentThreadId, false);
                }
                else
                {
                    SetForegroundWindow(hWnd);
                }
                
                System.Diagnostics.Debug.WriteLine("✅ Window forced to foreground");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ Error forcing window to foreground: {ex.Message}");
            }
        }

        /// <summary>
        /// 메인창을 최상단으로 복귀시킵니다
        /// </summary>
        private void BringMainWindowToFront()
        {
            try
            {
                System.Diagnostics.Debug.WriteLine("🔝 Bringing main window to front");
                
                // 창 상태 복원
                if (this.WindowState == WindowState.Minimized)
                {
                    this.WindowState = WindowState.Normal;
                }
                
                // 잠시 Topmost를 true로 설정하여 최상단으로 올리기
                this.Topmost = true;
                this.Activate();
                this.Focus();
                
                // 1초 후 Topmost를 false로 되돌리기
                System.Threading.Tasks.Task.Delay(1000).ContinueWith(_ =>
                {
                    this.Dispatcher.Invoke(() =>
                    {
                        this.Topmost = false;
                        System.Diagnostics.Debug.WriteLine("✅ Main window brought to front and Topmost reset");
                    });
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ Failed to bring main window to front: {ex.Message}");
            }
        }

        private void RegisterGlobalHotkey()
        {
            var windowHandle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            
            Console.WriteLine($"🔧 Registering hotkeys... Window Handle: {windowHandle}");
            
            // Add hook for WM_HOTKEY messages
            var source = System.Windows.Interop.HwndSource.FromHwnd(windowHandle);
            if (source != null)
            {
                source.AddHook(WndProc);
                Console.WriteLine("✅ WndProc hook added successfully");
            }
            else
            {
                Console.WriteLine("❌ Failed to get HwndSource!");
                return;
            }
            
            // Register single capture hotkey (Alt+S)
            bool singleSuccess = RegisterHotKey(windowHandle, Constants.HOTKEY_ID_SINGLE_CAPTURE, Constants.MOD_ALT, Constants.VK_S);
            System.Diagnostics.Debug.WriteLine($"⌨️ Single Capture Hotkey (Alt+S): {(singleSuccess ? "✅ Success" : "❌ Failed")}");
            
            // Register multi capture hotkey (Alt+D)
            bool multiSuccess = RegisterHotKey(windowHandle, Constants.HOTKEY_ID_MULTI_CAPTURE, Constants.MOD_ALT, Constants.VK_D);
            System.Diagnostics.Debug.WriteLine($"⌨️ Multi Capture Hotkey (Alt+D): {(multiSuccess ? "✅ Success" : "❌ Failed")}");
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == Constants.WM_HOTKEY)
            {
                int hotkeyId = wParam.ToInt32();
                
                if (hotkeyId == Constants.HOTKEY_ID_SINGLE_CAPTURE)
                {
                    System.Diagnostics.Debug.WriteLine("⌨️ Hotkey pressed: Alt+S (Single Capture)");
                    OnSingleCaptureHotKeyPressed();
                    handled = true;
                }
                else if (hotkeyId == Constants.HOTKEY_ID_MULTI_CAPTURE)
                {
                    System.Diagnostics.Debug.WriteLine("⌨️ Hotkey pressed: Alt+D (Multi Capture)");
                    OnMultiCaptureHotKeyPressed();
                    handled = true;
                }
            }
            return IntPtr.Zero;
        }

        private void OnSingleCaptureHotKeyPressed()
        {
            // 에디터창이 열려있으면 단축키 무시
            if (_editorWindow != null && _editorWindow.IsVisible)
            {
                System.Diagnostics.Debug.WriteLine("⚠️ Editor window is open - ignoring hotkey");
                return;
            }
            
            System.Diagnostics.Debug.WriteLine("🚀 Starting single capture from hotkey");
            Dispatcher.Invoke(() => StartCapture());
        }

        private void OnMultiCaptureHotKeyPressed()
        {
            // 에디터창이 열려있으면 단축키 무시
            if (_editorWindow != null && _editorWindow.IsVisible)
            {
                System.Diagnostics.Debug.WriteLine("⚠️ Editor window is open - ignoring hotkey");
                return;
            }
            
            System.Diagnostics.Debug.WriteLine("🚀 Starting multi capture from hotkey");
            Dispatcher.Invoke(() => StartContinuousCapture());
        }

        private void InitializeJumpList()
        {
            var jumpList = new JumpList();
            
            // Get executable path (compatible with single-file deployment)
            var exePath = System.Environment.ProcessPath ?? System.AppContext.BaseDirectory;
            
            // New capture task
            var newCaptureTask = new JumpTask
            {
                Title = "New capture",
                Arguments = "--new-capture",
                IconResourcePath = exePath,
                IconResourceIndex = 0
            };
            jumpList.JumpItems.Add(newCaptureTask);

            // Open captures folder task
            var openFolderTask = new JumpTask
            {
                Title = "Open captures folder",
                Arguments = "--open-folder",
                IconResourcePath = exePath,
                IconResourceIndex = 1
            };
            jumpList.JumpItems.Add(openFolderTask);

            // Settings task
            var settingsTask = new JumpTask
            {
                Title = "Settings",
                Arguments = "--settings",
                IconResourcePath = exePath,
                IconResourceIndex = 2
            };
            jumpList.JumpItems.Add(settingsTask);

            jumpList.ShowFrequentCategory = false;
            jumpList.ShowRecentCategory = false;
            JumpList.SetJumpList(Application.Current, jumpList);
        }


        private void NewCaptureButton_Click(object sender, RoutedEventArgs e)
        {
            // Single capture mode
            _isContinuousCaptureMode = false;
            
            // ✅ 에디터 모드 체크박스 제거됨 - 편집 버튼(🎨)만 사용
            
            // Update capture mode from radio buttons before starting single capture
            UpdateCaptureModeFromRadioButtons();
            Console.WriteLine($"🔧 Single Capture starting with mode: {_currentCaptureMode}");
            
            System.Diagnostics.Debug.WriteLine("📷📷📷 SINGLE CAPTURE MODE ENABLED");
            
            // Hide editor window immediately
            if (_editorWindow != null)
            {
                _editorWindow.Hide();
                System.Diagnostics.Debug.WriteLine("🎨 Editor window hidden immediately for capture");
            }
            
            // Minimize main window, but keep Feedback window visible if present (for drag/drop)
            bool feedbackOpen = Application.Current.Windows.OfType<ScreenshotDrag.Windows.FeedbackWindow>().Any(w => w.IsVisible);
            this.WindowState = WindowState.Minimized;
            this.ShowInTaskbar = false;
            if (!feedbackOpen)
            {
                this.Hide();
            }
            
            // Force hide using Windows API for instant effect
            var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            if (!feedbackOpen && hwnd != IntPtr.Zero)
            {
                ShowWindow(hwnd, SW_HIDE);
            }
            
            // Force DWM to flush and update the screen immediately - multiple times for stability
            try
            {
                System.Threading.Thread.Sleep(50); // Small delay to ensure minimize completed
                
                // Single optimized flush - no sleep to avoid flicker
                DwmFlush();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to flush DWM in NewCaptureButton_Click: {ex.Message}");
            }
            
            System.Diagnostics.Debug.WriteLine("🪟 Main window hidden (minimize + hide + Windows API + multiple DWM Flush + Desktop redraw)");
            
            // Start capture immediately (싱글 캡처에서는 툴바 없음)
            StartCapture();
        }

        private void ContinuousCaptureButton_Click(object sender, RoutedEventArgs e)
        {
            // Switch to continuous capture mode
            _isContinuousCaptureMode = true;
            WriteDebugLog("🔄🔄🔄 CONTINUOUS CAPTURE MODE ENABLED");
            
            // ✅ 에디터 모드 체크박스 제거됨 - 편집 버튼(🎨)만 사용
            
            // Close editor window completely (not just hide)
            if (_editorWindow != null)
            {
                try
                {
                    _editorWindow.Close();
                    _editorWindow = null;
                    WriteDebugLog("🎨 Editor window CLOSED completely for continuous capture");
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"⚠️ Failed to close editor window in ContinuousCaptureButton_Click: {ex.Message}");
                }
            }
            
            // Minimize main window, but keep Feedback window visible if present
            bool feedbackOpen = Application.Current.Windows.OfType<ScreenshotDrag.Windows.FeedbackWindow>().Any(w => w.IsVisible);
            this.WindowState = WindowState.Minimized;
            this.ShowInTaskbar = false;
            if (!feedbackOpen)
            {
                this.Hide();
                // Force hide using Windows API for instant effect
                var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                if (hwnd != IntPtr.Zero)
                {
                    ShowWindow(hwnd, SW_HIDE);
                }
            }
            
            // Force DWM to flush and update the screen immediately - multiple times for stability
            try
            {
                System.Threading.Thread.Sleep(50); // Small delay to ensure minimize completed
                
                // Single optimized flush - no sleep to avoid flicker
                DwmFlush();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to flush DWM in ContinuousCaptureButton_Click: {ex.Message}");
            }
            
            System.Diagnostics.Debug.WriteLine("🪟 Main window hidden (minimize + hide + Windows API + multiple DWM Flush + Desktop redraw)");
            
            // Update capture mode from radio buttons before starting continuous capture
            UpdateCaptureModeFromRadioButtons();
            Console.WriteLine($"🔧 Multi-Capture starting with mode: {_currentCaptureMode}");
            
            // Show toolbar (forced to render synchronously inside ShowCaptureToolbar)
            ShowCaptureToolbar();
            
            // Start continuous capture immediately - toolbar is now fully rendered
            StartContinuousCapture();
        }

        private void ShowCaptureToolbar()
        {
            // Create toolbar if it doesn't exist
            if (_captureToolbar == null)
            {
                _captureToolbar = new CaptureToolbarWindow();
                _captureToolbar.SetMainWindow(this);
                _captureToolbar.Closed += (s, e) => _captureToolbar = null;
            }
            
            // Update toolbar status
            _captureToolbar.UpdateStatus(_isContinuousCaptureMode);
            
            // Ensure toolbar is visible and on top of ALL windows
            _captureToolbar.Opacity = 1; // Restore opacity
            _captureToolbar.Visibility = Visibility.Visible;
            _captureToolbar.Topmost = true;
            _captureToolbar.Show();
            
            // Use Windows API to show window immediately
            var hwnd = new System.Windows.Interop.WindowInteropHelper(_captureToolbar).Handle;
            if (hwnd != IntPtr.Zero)
            {
                ShowWindow(hwnd, SW_SHOW);
            }
            
            _captureToolbar.Activate();
            _captureToolbar.Focus();
            _captureToolbar.BringIntoView();
            _captureToolbar.WindowState = WindowState.Normal;
            
            // Force toolbar to be above overlay using Windows API
            SetWindowPos(hwnd, new IntPtr(-1), 0, 0, 0, 0, 0x0002 | 0x0001 | 0x0040); // HWND_TOPMOST, SWP_NOMOVE, SWP_NOSIZE, SWP_SHOWWINDOW
            
            // Ensure main window is hidden and off taskbar (should already be hidden from button click)
            if (this.IsVisible)
            {
                this.ShowInTaskbar = false;
                this.Hide();
                
                // Force hide using Windows API
                var mainHwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                if (mainHwnd != IntPtr.Zero)
                {
                    ShowWindow(mainHwnd, SW_HIDE);
                }
                
                // Force DWM flush
                try { DwmFlush(); } catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"⚠️ Failed to flush DWM in ShowCaptureToolbar: {ex.Message}"); }
                
                System.Diagnostics.Debug.WriteLine("🪟 Main window hidden in ShowCaptureToolbar (backup + Windows API + DWM Flush)");
            }
            
            // Double-check taskbar visibility even if window is already hidden
            if (this.ShowInTaskbar)
            {
                this.ShowInTaskbar = false;
                System.Diagnostics.Debug.WriteLine("🪟 Removed main window from taskbar in ShowCaptureToolbar (backup)");
            }
            
            // CRITICAL: Force toolbar to render immediately using Dispatcher
            _captureToolbar.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);
            
            // Minimal update - no extra flush to avoid flicker
            
            System.Diagnostics.Debug.WriteLine($"🔧 Capture toolbar shown and rendered");
            System.Diagnostics.Debug.WriteLine($"🔧 Toolbar Topmost: {_captureToolbar.Topmost}");
            System.Diagnostics.Debug.WriteLine($"🔧 Toolbar IsVisible: {_captureToolbar.IsVisible}");
        }
        
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
        
        // SetWindowPos flags
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_SHOWWINDOW = 0x0040;

        public void HideCaptureToolbar()
        {
            // Close and clean up toolbar immediately
            if (_captureToolbar != null)
            {
                _captureToolbar.Opacity = 0;
                _captureToolbar.Hide();
                _captureToolbar.ClearImagePreviews();
            }
            
            // Save mode state for position calculation
            bool wasContinuousMode = _isContinuousCaptureMode;
            
            // Reset continuous capture mode FIRST
            _isContinuousCaptureMode = false;
            WriteDebugLog("❌❌❌ CONTINUOUS CAPTURE MODE DISABLED");
            
            // 에디터 모드 상태 복원 (return 문 전에 실행)
            // ✅ 에디터 모드 체크박스 제거됨 - 편집 버튼(🎨)만 사용
            // if (_savedEditModeState) {
            //     EditModeCheckBox.IsChecked = true;
            // }
            
            // Pre-calculate window position to avoid jump
            bool willOpenEditor = false; // ✅ 에디터는 버튼으로만 열림
            
            // Position windows in center of screen
            var screen = System.Windows.Forms.Screen.PrimaryScreen;
            if (screen == null) 
            {
                // Screen이 null인 경우에도 기본 위치로 설정
                this.Left = 415;
                this.Top = 176;
                return;
            }
            var workingArea = screen.WorkingArea;
            
            // Always use fixed position (415, 176) regardless of editor mode state
            // This ensures consistent positioning after capture
            var mainWindowWidth = 480; // Use fixed width for consistency
            var editorWindowWidth = 800; // Approximate editor window width
            var gap = 10;
            var totalWidth = mainWindowWidth + gap + editorWindowWidth;
            
            this.Left = workingArea.Left + (workingArea.Width - totalWidth) / 2 + 100;
            this.Top = workingArea.Top + (workingArea.Height - 680) / 2;
            
            // Save this position for future use
            _savedEditorModeLeft = this.Left;
            _savedEditorModeTop = this.Top;
            
            // Debug: Log capture position details (simplified)
            System.Diagnostics.Debug.WriteLine($"📍 Window positioned at ({this.Left}, {this.Top})");
            
            // Restore window smoothly in optimal order
            this.ShowInTaskbar = true;
            this.Visibility = Visibility.Visible;
            this.Show();
            this.WindowState = WindowState.Normal;
            
            // Bring window to front with minimal API calls
            var mainHwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            if (mainHwnd != IntPtr.Zero)
            {
                SetWindowPos(mainHwnd, new IntPtr(-1), 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
            }
            
            // Activate window smoothly
            this.Topmost = false;
            this.Activate();
            this.Focus();
            
            // Close toolbar completely
            if (_captureToolbar != null)
            {
                _captureToolbar.Close();
                _captureToolbar = null;
            }
            
            // Auto-select the newest image if was in continuous mode and nothing is selected
            // BUT only if continuous capture has actually ended (not during continuous capture)
            if (wasContinuousMode && _selectedThumbnailIndices.Count == 0 && _thumbnailBorders.Count > 0 && !_isContinuousCaptureMode)
            {
                // Execute synchronously to avoid timing issues
                ClearAllSelections();
                SelectThumbnail(0); // Select the newest image - will automatically open editor via SelectThumbnail logic
                System.Diagnostics.Debug.WriteLine("🎯 Auto-selected newest image after continuous capture ended (editor will be opened by SelectThumbnail)");
            }
            // ✅ 에디터는 이제 편집 버튼(🎨)으로만 수동으로 열림
            else if (false && _selectedThumbnailIndices.Count > 0 && !wasContinuousMode) // 비활성화됨
            {
                // Execute immediately without delay
                if (_editorWindow != null)
                {
                    // Editor window exists, just show it
                    // BUT NOT during continuous capture mode
                    if (!_isContinuousCaptureMode)
                    {
                        _editorWindow.Show();
                        _editorWindow.Activate();
                        WriteDebugLog($"🎨🎨🎨 EDITOR WINDOW RESTORED in HideCaptureToolbar - IsContinuousMode: {_isContinuousCaptureMode}");
                    }
                    else
                    {
                        System.Diagnostics.Debug.WriteLine("🔄 Continuous mode: skipping editor window restoration");
                    }
                }
                else
                {
                    // ✅ 에디터는 이제 편집 버튼(🎨)으로만 수동으로 열림
                    System.Diagnostics.Debug.WriteLine("🎨 Editor will be opened manually via Edit button (🎨)");
                }
            }
        }

        private System.Windows.Rect GetToolbarBounds()
        {
            if (_captureToolbar != null && _captureToolbar.IsVisible)
            {
                // Get toolbar position and size in screen coordinates
                var toolbarRect = new System.Windows.Rect(
                    _captureToolbar.Left,
                    _captureToolbar.Top,
                    _captureToolbar.Width,
                    _captureToolbar.Height
                );
                System.Diagnostics.Debug.WriteLine($"📏 Toolbar bounds: {toolbarRect}");
                return toolbarRect;
            }
            return System.Windows.Rect.Empty;
        }

        public void SwitchToSingleCaptureMode()
        {
            _isContinuousCaptureMode = false;
            
            // ✅ 에디터 모드 체크박스 제거됨
            
            System.Diagnostics.Debug.WriteLine("📷 Switched to Single Capture mode");
            
            // Update current selection window if it exists
            if (_currentSelectionWindow != null)
            {
                _currentSelectionWindow.IsContinuousMode = false;
                System.Diagnostics.Debug.WriteLine("✅ Updated current selection window to Single mode");
            }
            else
            {
                // No active capture - start new single capture
                System.Diagnostics.Debug.WriteLine("🚀 Starting new single capture");
                StartCapture();
            }
        }

        public void SwitchToMultiCaptureMode()
        {
            _isContinuousCaptureMode = true;
            Console.WriteLine("🔄🔄🔄 SWITCHED TO MULTI CAPTURE MODE - _isContinuousCaptureMode = true");
            
            // Update current selection window if it exists
            if (_currentSelectionWindow != null)
            {
                _currentSelectionWindow.IsContinuousMode = true;
                System.Diagnostics.Debug.WriteLine("✅ Updated current selection window to Multi mode");
            }
            else
            {
                // No active capture - start new multi capture
                System.Diagnostics.Debug.WriteLine("🚀 Starting new multi capture");
                StartContinuousCapture();
            }
        }

        public void StartCapture()
        {
            System.Diagnostics.Debug.WriteLine($"📷 Starting capture - Mode: {_currentCaptureMode}");
            System.Diagnostics.Debug.WriteLine($"📷 Current capture mode enum value: {(int)_currentCaptureMode}");
            
            // For full screen capture, capture immediately without hiding windows
            if (_currentCaptureMode == CaptureMode.FullScreen)
            {
                System.Diagnostics.Debug.WriteLine("🖥️ Executing FullScreen capture mode");
                StartFullScreenCapture();
                return;
            }
            
            // Hide toolbar if in continuous mode (2번째, 3번째... 캡처 시)
            if (_isContinuousCaptureMode && _captureToolbar != null && _captureToolbar.IsVisible)
            {
                _captureToolbar.Opacity = 0;
                _captureToolbar.Hide();
                System.Diagnostics.Debug.WriteLine("🔧 Toolbar hidden before next capture");
            }
            
            // Hide FeedbackWindow if present (will be restored after capture)
            var feedbackWindow = Application.Current.Windows.OfType<ScreenshotDrag.Windows.FeedbackWindow>().FirstOrDefault(w => w.IsVisible);
            if (feedbackWindow != null)
            {
                feedbackWindow.Hide();
                System.Diagnostics.Debug.WriteLine("💬 FeedbackWindow temporarily hidden for capture");
            }
            
            // Hide ALL windows FIRST to prevent afterimage
            if (_editorWindow != null)
            {
                _editorWindow.ShowInTaskbar = false;
                _editorWindow.Hide();
                var editorHwnd = new System.Windows.Interop.WindowInteropHelper(_editorWindow).Handle;
                if (editorHwnd != IntPtr.Zero)
                {
                    ShowWindow(editorHwnd, SW_HIDE);
                }
                System.Diagnostics.Debug.WriteLine("🎨 Editor window completely hidden for capture");
            }
            
            // Ensure main window is hidden
            if (this.IsVisible)
            {
                this.ShowInTaskbar = false;
                this.Hide();
                
                // Force hide using Windows API
                var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                if (hwnd != IntPtr.Zero)
                {
                    ShowWindow(hwnd, SW_HIDE);
                }
                
                System.Diagnostics.Debug.WriteLine("🪟 Main window completely hidden for capture");
            }
            
            // Force DWM flush after hiding windows to clear afterimage
            try { DwmFlush(); } catch { }
            
            // Small delay to ensure windows are fully hidden
            System.Threading.Thread.Sleep(30);
            
            // Close previous selection window if exists
            if (_currentSelectionWindow != null)
            {
                try
                {
                    _currentSelectionWindow.Close();
                    _currentSelectionWindow = null;
                    System.Diagnostics.Debug.WriteLine("🗑️ Closed previous SelectionOverlayWindow");
                }
                catch { }
            }
            
            // Execute capture based on selected mode
            switch (_currentCaptureMode)
            {
                case CaptureMode.Area:
                    StartAreaCapture();
                    break;
                case CaptureMode.Window:
                    StartWindowCapture();
                    break;
            }
        }
        
        public void TriggerNextCapture()
        {
            System.Diagnostics.Debug.WriteLine("📷 Triggering next capture in continuous mode");
            
            // Get capture mode from toolbar if it exists
            if (_captureToolbar != null)
            {
                _currentCaptureMode = _captureToolbar.GetCurrentCaptureMode();
                Console.WriteLine($"📷 Next capture mode from toolbar: {_currentCaptureMode}");
            }
            
            StartCapture();
        }

        private void StartContinuousCapture()
        {
            // Enable continuous capture mode FIRST
            _isContinuousCaptureMode = true;
            Console.WriteLine("🔄🔄🔄 CONTINUOUS CAPTURE MODE ENABLED - _isContinuousCaptureMode = true");
            
            // ✅ 에디터 모드 체크박스 제거됨
            
            // Hide toolbar if it exists (1번째 캡처 전에는 툴바가 없어야 함)
            if (_captureToolbar != null && _captureToolbar.IsVisible)
            {
                _captureToolbar.Opacity = 0;
                _captureToolbar.Hide();
                System.Diagnostics.Debug.WriteLine("🔧 Toolbar hidden before first capture");
            }
            
            // Hide FeedbackWindow if present (will be restored after capture)
            var feedbackWindow = Application.Current.Windows.OfType<ScreenshotDrag.Windows.FeedbackWindow>().FirstOrDefault(w => w.IsVisible);
            if (feedbackWindow != null)
            {
                feedbackWindow.Hide();
                System.Diagnostics.Debug.WriteLine("💬 FeedbackWindow temporarily hidden for continuous capture");
            }
            
            // Hide ALL windows FIRST to prevent afterimage
            if (_editorWindow != null)
            {
                _editorWindow.ShowInTaskbar = false;
                _editorWindow.Hide();
                var editorHwnd = new System.Windows.Interop.WindowInteropHelper(_editorWindow).Handle;
                if (editorHwnd != IntPtr.Zero)
                {
                    ShowWindow(editorHwnd, SW_HIDE);
                }
                System.Diagnostics.Debug.WriteLine("🎨 Editor window completely hidden for continuous capture");
            }
            
            // Ensure main window is hidden
            if (this.IsVisible)
            {
                this.ShowInTaskbar = false;
                this.Hide();
                
                // Force hide using Windows API
                var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                if (hwnd != IntPtr.Zero)
                {
                    ShowWindow(hwnd, SW_HIDE);
                }
                
                System.Diagnostics.Debug.WriteLine("🪟 Main window completely hidden for continuous capture");
            }
            
            // Force DWM flush after hiding windows to clear afterimage
            try { DwmFlush(); } catch { }
            
            // Small delay to ensure windows are fully hidden
            System.Threading.Thread.Sleep(30);
            
            // 멀티 캡처 시작 시에는 툴바를 표시하지 않음 (1번째 캡처 후에 표시)
            // Set initial mode in toolbar
            if (_captureToolbar != null)
            {
                _captureToolbar.SetCaptureMode(_currentCaptureMode);
                Console.WriteLine($"🔧 Toolbar initialized with mode: {_currentCaptureMode}");
            }
            
            // Start first capture based on selected mode
            Console.WriteLine($"🚀 Starting first capture in continuous mode with: {_currentCaptureMode}");
            
            // Start the first capture using the selected mode
            StartCapture();
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool RedrawWindow(IntPtr hWnd, IntPtr lprcUpdate, IntPtr hrgnUpdate, uint flags);
        
        private const uint RDW_INVALIDATE = 0x0001;
        private const uint RDW_ERASE = 0x0004;
        private const uint RDW_ALLCHILDREN = 0x0080;
        
        private void ForceScreenRefresh()
        {
            try
            {
                // 데스크톱 창 강제 새로고침
                var desktopHwnd = GetDesktopWindow();
                InvalidateRect(desktopHwnd, IntPtr.Zero, true);
                UpdateWindow(desktopHwnd);
                RedrawWindow(desktopHwnd, IntPtr.Zero, IntPtr.Zero, RDW_INVALIDATE | RDW_ERASE | RDW_ALLCHILDREN);
                
                System.Diagnostics.Debug.WriteLine("🔄 Screen forcefully refreshed");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ Failed to refresh screen: {ex.Message}");
            }
        }

        private void OnFirstClickDetected(object? sender, EventArgs e)
        {
            // Toolbar stays visible during selection - no need to hide it
            // The SelectionOverlayWindow will handle the visual feedback
            System.Diagnostics.Debug.WriteLine("🔧 First click detected - toolbar stays visible");
        }

        private void OnCaptureCancelled(object? sender, EventArgs e)
        {
            System.Diagnostics.Debug.WriteLine("🚫 OnCaptureCancelled called - Cleaning up capture");
            
            // Close and clear current selection window
            if (_currentSelectionWindow != null)
            {
                try
                {
                    _currentSelectionWindow.Close();
                    System.Diagnostics.Debug.WriteLine("🗑️ Closed SelectionOverlayWindow on cancel");
                }
                catch { }
                _currentSelectionWindow = null;
            }
            
            // End continuous capture mode
            if (_isContinuousCaptureMode)
            {
                _isContinuousCaptureMode = false;
                
                Dispatcher.Invoke(() =>
                {
                    HideCaptureToolbar(); // This will restore editor window after 1 second
                    
                    // 메인창을 최상단으로 복귀
                    BringMainWindowToFront();
                });
                System.Diagnostics.Debug.WriteLine("🔄 Continuous capture mode ended (ESC)");
            }
            else
            {
                // 일반 캡처 취소시 처리
                Dispatcher.Invoke(() =>
                {
                    // Restore window state
                    this.ShowInTaskbar = true;
                    
                    HideCaptureToolbar();
                    
                    // 메인창을 최상단으로 복귀
                    BringMainWindowToFront();
                    this.Focus();
                    
                    System.Diagnostics.Debug.WriteLine("✅ Window state restored after capture cancel");
                });
            }
        }

        public void OnCaptureCompleted(object? sender, Bitmap bitmap)
        {
            if (bitmap == null)
            {
                System.Diagnostics.Debug.WriteLine("❌ Bitmap is NULL!");
                return;
            }
            
            System.Diagnostics.Debug.WriteLine($"📥 Received: {bitmap.Width}x{bitmap.Height}");
            
            Dispatcher.Invoke(() =>
            {
                try
                {
                    // Apply watermark for Free users
                    Bitmap? finalBitmap = bitmap;
                    var currentLicense = LicenseManager.GetLicenseType();
                    System.Diagnostics.Debug.WriteLine($"📜 Current License: {currentLicense}");
                    
                    if (currentLicense == LicenseType.Free)
                    {
                        finalBitmap = WatermarkService.AddWatermark(bitmap);
                        System.Diagnostics.Debug.WriteLine("💧 Watermark applied (Free license)");
                    }
                    else
                    {
                        System.Diagnostics.Debug.WriteLine("✨ No watermark (Pro license)");
                    }
                    
                    if (finalBitmap == null)
                    {
                        System.Diagnostics.Debug.WriteLine("⚠️ Final bitmap is null after watermark processing");
                        return;
                    }
                    
                    // 폴더에 자동 저장 (설정이 활성화된 경우)
                    string? savedFilePath = null;
                    System.Diagnostics.Debug.WriteLine($"💾 SaveToLocalFolder setting: {SettingsWindow.SaveToLocalFolder}");
                    if (SettingsWindow.SaveToLocalFolder)
                    {
                        System.Diagnostics.Debug.WriteLine("💾 Attempting to save screenshot to folder...");
                        savedFilePath = SaveScreenshotToFolder(finalBitmap);
                        if (savedFilePath != null)
                        {
                            System.Diagnostics.Debug.WriteLine($"✅ Screenshot saved successfully to: {savedFilePath}");
                        }
                        else
                        {
                            System.Diagnostics.Debug.WriteLine("❌ Failed to save screenshot to folder");
                        }
                    }
                    else
                    {
                        System.Diagnostics.Debug.WriteLine("⏭️ Auto-save is disabled, skipping folder save");
                    }
                    
                    ShowCapturedImage(finalBitmap, savedFilePath);
                    
                    // 클립보드에 자동으로 복사
                    CopyBitmapToClipboard(finalBitmap);
                    
                    System.Diagnostics.Debug.WriteLine($"✅ Displayed and copied to clipboard ({CapturedImagesPanel.Children.Count} total)");
                    
                    // If in continuous capture mode, automatically start next capture
                    if (_isContinuousCaptureMode)
                    {
                        System.Diagnostics.Debug.WriteLine("🔄 Continuous capture: Starting next capture");
                        
                        // Add image preview to toolbar (use watermarked image if Free)
                        if (_captureToolbar != null)
                        {
                            _captureToolbar.AddImagePreview(finalBitmap);
                        }
                        
                        // Hide editor window immediately before showing toolbar
                        if (_editorWindow != null && _editorWindow.IsVisible)
                        {
                            _editorWindow.ShowInTaskbar = false;
                            _editorWindow.Hide();
                            var editorHwnd = new System.Windows.Interop.WindowInteropHelper(_editorWindow).Handle;
                            if (editorHwnd != IntPtr.Zero)
                            {
                                ShowWindow(editorHwnd, SW_HIDE);
                            }
                            System.Diagnostics.Debug.WriteLine("🎨 Editor window completely hidden before next continuous capture");
                        }
                        
                        // Show toolbar and wait for user action (Alt+D or toolbar button click)
                        ShowCaptureToolbar();
                        
                        // Close previous selection window if exists
                        if (_currentSelectionWindow != null)
                        {
                            try
                            {
                                _currentSelectionWindow.Close();
                                _currentSelectionWindow = null;
                                System.Diagnostics.Debug.WriteLine("🗑️ Closed previous SelectionOverlayWindow (waiting for next trigger)");
                            }
                            catch { }
                        }
                        
                        System.Diagnostics.Debug.WriteLine("🔄 Waiting for Alt+D or toolbar button click to start next capture");
                    }
                    else
                    {
                        // Single capture mode: Return to main window
                        System.Diagnostics.Debug.WriteLine("📷 Single capture completed - returning to main window");
                        
                        // Close current selection window to free resources
                        if (_currentSelectionWindow != null)
                        {
                            try
                            {
                                _currentSelectionWindow.Close();
                                System.Diagnostics.Debug.WriteLine("🗑️ Closed SelectionOverlayWindow after single capture");
                            }
                            catch { }
                            _currentSelectionWindow = null;
                        }
                        
                        // HideCaptureToolbar() will handle:
                        // - Closing toolbar
                        // - Restoring main window
                        // - Opening editor window if edit mode is enabled
                        HideCaptureToolbar();
                    }
                    // 일반 캡처 완료시에도 메시지 유지 (숨기지 않음)
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"❌ Display error: {ex.Message}");
                    
                    // Close and clear current selection window reference on error
                    if (_currentSelectionWindow != null)
                    {
                        try
                        {
                            _currentSelectionWindow.Close();
                        }
                        catch { }
                        _currentSelectionWindow = null;
                    }
                }
            });
        }

        // ==================== REFACTORED HELPER FUNCTIONS ====================
        
        private System.Windows.Controls.Button CreateSimpleDeleteButton()
        {
            var btn = new System.Windows.Controls.Button
            {
                Content = "✕",
                Width = 22,
                Height = 22,
                FontSize = 14,
                FontWeight = System.Windows.FontWeights.Bold,
                Foreground = System.Windows.Media.Brushes.White,
                Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(200, 220, 38, 38)), // 더 투명한 배경
                BorderThickness = new System.Windows.Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
                VerticalAlignment = System.Windows.VerticalAlignment.Top,
                Margin = new System.Windows.Thickness(0, 4, 4, 0),
                Focusable = false,
                IsHitTestVisible = true
            };
            
            // Modern style with shadow and hover effects
            var style = new System.Windows.Style(typeof(System.Windows.Controls.Button));
            var template = new System.Windows.Controls.ControlTemplate(typeof(System.Windows.Controls.Button));
            var borderElement = new System.Windows.FrameworkElementFactory(typeof(System.Windows.Controls.Border));
            borderElement.SetValue(System.Windows.Controls.Border.CornerRadiusProperty, new System.Windows.CornerRadius(11));
            borderElement.SetValue(System.Windows.Controls.Border.BackgroundProperty, new System.Windows.TemplateBindingExtension(System.Windows.Controls.Button.BackgroundProperty));
            borderElement.SetValue(System.Windows.Controls.Border.IsHitTestVisibleProperty, true);
            
            // Add subtle shadow effect
            var shadowEffect = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = System.Windows.Media.Colors.Black,
                Direction = 315,
                ShadowDepth = 2,
                BlurRadius = 4,
                Opacity = 0.3
            };
            borderElement.SetValue(System.Windows.Controls.Border.EffectProperty, shadowEffect);
            
            var contentElement = new System.Windows.FrameworkElementFactory(typeof(System.Windows.Controls.ContentPresenter));
            contentElement.SetValue(System.Windows.Controls.ContentPresenter.HorizontalAlignmentProperty, System.Windows.HorizontalAlignment.Center);
            contentElement.SetValue(System.Windows.Controls.ContentPresenter.VerticalAlignmentProperty, System.Windows.VerticalAlignment.Center);
            contentElement.SetValue(System.Windows.Controls.ContentPresenter.IsHitTestVisibleProperty, true);
            borderElement.AppendChild(contentElement);
            template.VisualTree = borderElement;
            
            // Add hover effect
            var hoverTrigger = new System.Windows.Trigger
            {
                Property = System.Windows.Controls.Button.IsMouseOverProperty,
                Value = true
            };
            hoverTrigger.Setters.Add(new System.Windows.Setter(System.Windows.Controls.Button.BackgroundProperty, 
                new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(240, 220, 38, 38))));
            style.Triggers.Add(hoverTrigger);
            
            style.Setters.Add(new System.Windows.Setter(System.Windows.Controls.Button.TemplateProperty, template));
            btn.Style = style;
            
            return btn;
        }
        
        private System.Windows.Controls.Button CreateRenameButton()
        {
            var btn = new System.Windows.Controls.Button
            {
                Content = "✏️",
                Width = 22,
                Height = 22,
                FontSize = 12,
                Foreground = System.Windows.Media.Brushes.White,
                Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(200, 59, 130, 246)), // 더 투명한 배경
                BorderThickness = new System.Windows.Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
                VerticalAlignment = System.Windows.VerticalAlignment.Top,
                Margin = new System.Windows.Thickness(0, 4, 60, 0), // 간격 조정
                Focusable = false,
                IsHitTestVisible = true
            };
            
            // Modern style with shadow and hover effects
            var style = new System.Windows.Style(typeof(System.Windows.Controls.Button));
            var template = new System.Windows.Controls.ControlTemplate(typeof(System.Windows.Controls.Button));
            var borderElement = new System.Windows.FrameworkElementFactory(typeof(System.Windows.Controls.Border));
            borderElement.SetValue(System.Windows.Controls.Border.CornerRadiusProperty, new System.Windows.CornerRadius(11));
            borderElement.SetValue(System.Windows.Controls.Border.BackgroundProperty, new System.Windows.TemplateBindingExtension(System.Windows.Controls.Button.BackgroundProperty));
            borderElement.SetValue(System.Windows.Controls.Border.IsHitTestVisibleProperty, true);
            
            // Add subtle shadow effect
            var shadowEffect = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = System.Windows.Media.Colors.Black,
                Direction = 315,
                ShadowDepth = 2,
                BlurRadius = 4,
                Opacity = 0.3
            };
            borderElement.SetValue(System.Windows.Controls.Border.EffectProperty, shadowEffect);
            
            var contentElement = new System.Windows.FrameworkElementFactory(typeof(System.Windows.Controls.ContentPresenter));
            contentElement.SetValue(System.Windows.Controls.ContentPresenter.HorizontalAlignmentProperty, System.Windows.HorizontalAlignment.Center);
            contentElement.SetValue(System.Windows.Controls.ContentPresenter.VerticalAlignmentProperty, System.Windows.VerticalAlignment.Center);
            contentElement.SetValue(System.Windows.Controls.ContentPresenter.IsHitTestVisibleProperty, true);
            borderElement.AppendChild(contentElement);
            template.VisualTree = borderElement;
            
            // Add hover effect
            var hoverTrigger = new System.Windows.Trigger
            {
                Property = System.Windows.Controls.Button.IsMouseOverProperty,
                Value = true
            };
            hoverTrigger.Setters.Add(new System.Windows.Setter(System.Windows.Controls.Button.BackgroundProperty, 
                new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(240, 59, 130, 246))));
            style.Triggers.Add(hoverTrigger);
            
            style.Setters.Add(new System.Windows.Setter(System.Windows.Controls.Button.TemplateProperty, template));
            btn.Style = style;
            
            return btn;
        }
        
        // 🎨 편집 버튼 생성
        private System.Windows.Controls.Button CreateEditButton()
        {
            var btn = new System.Windows.Controls.Button
            {
                Content = "🎨",
                Width = 22,
                Height = 22,
                FontSize = 12,
                Foreground = System.Windows.Media.Brushes.White,
                Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(200, 34, 197, 94)), // 더 투명한 배경
                BorderThickness = new System.Windows.Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
                VerticalAlignment = System.Windows.VerticalAlignment.Top,
                Margin = new System.Windows.Thickness(0, 4, 30, 0), // 간격 조정
                Focusable = false,
                IsHitTestVisible = true
            };
            
            // Modern style with shadow and hover effects
            var style = new System.Windows.Style(typeof(System.Windows.Controls.Button));
            var template = new System.Windows.Controls.ControlTemplate(typeof(System.Windows.Controls.Button));
            var borderElement = new System.Windows.FrameworkElementFactory(typeof(System.Windows.Controls.Border));
            borderElement.SetValue(System.Windows.Controls.Border.CornerRadiusProperty, new System.Windows.CornerRadius(11));
            borderElement.SetValue(System.Windows.Controls.Border.BackgroundProperty, new System.Windows.TemplateBindingExtension(System.Windows.Controls.Button.BackgroundProperty));
            borderElement.SetValue(System.Windows.Controls.Border.IsHitTestVisibleProperty, true);
            
            // Add subtle shadow effect
            var shadowEffect = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = System.Windows.Media.Colors.Black,
                Direction = 315,
                ShadowDepth = 2,
                BlurRadius = 4,
                Opacity = 0.3
            };
            borderElement.SetValue(System.Windows.Controls.Border.EffectProperty, shadowEffect);
            
            var contentElement = new System.Windows.FrameworkElementFactory(typeof(System.Windows.Controls.ContentPresenter));
            contentElement.SetValue(System.Windows.Controls.ContentPresenter.HorizontalAlignmentProperty, System.Windows.HorizontalAlignment.Center);
            contentElement.SetValue(System.Windows.Controls.ContentPresenter.VerticalAlignmentProperty, System.Windows.VerticalAlignment.Center);
            contentElement.SetValue(System.Windows.Controls.ContentPresenter.IsHitTestVisibleProperty, true);
            borderElement.AppendChild(contentElement);
            template.VisualTree = borderElement;
            
            // Add hover effect
            var hoverTrigger = new System.Windows.Trigger
            {
                Property = System.Windows.Controls.Button.IsMouseOverProperty,
                Value = true
            };
            hoverTrigger.Setters.Add(new System.Windows.Setter(System.Windows.Controls.Button.BackgroundProperty, 
                new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(240, 34, 197, 94))));
            style.Triggers.Add(hoverTrigger);
            
            style.Setters.Add(new System.Windows.Setter(System.Windows.Controls.Button.TemplateProperty, template));
            btn.Style = style;
            
            return btn;
        }
        
        private void ShowCapturedImage(Bitmap bitmap, string? filePath = null)
        {
            // Check capture limit for Free users (allow 8 captures, show popup on 9th attempt)
            var currentLicense = LicenseManager.GetLicenseType();
            if (currentLicense == LicenseType.Free)
            {
                // Count only actual captured images (exclude DragSelectionRectangle and other non-image elements)
                int currentCount = 0;
                foreach (var child in CapturedImagesPanel.Children)
                {
                    if (child is System.Windows.Controls.Border border && border.Child is System.Windows.Controls.Grid)
                    {
                        currentCount++;
                    }
                }
                
                int maxCaptures = LicenseManager.GetMaxThumbnails(); // 8
                
                // Show popup when trying to capture the 9th image (currentCount >= 8)
                if (currentCount >= maxCaptures) // Allow exactly 8 captures (0-7 index = 8 items)
                {
                    System.Diagnostics.Debug.WriteLine($"🚫 Free version limit reached: {currentCount}/{maxCaptures} captures");
                    ShowUpgradePopup();
                    return;
                }
            }
            
            // Prevent duplicate image display
            if (_isDisplayingImage)
            {
                System.Diagnostics.Debug.WriteLine("⚠️ Already displaying image, skipping duplicate");
                return;
            }
            
            _isDisplayingImage = true;
            
            try
            {
                var bitmapImage = ConvertBitmapToBitmapImage(bitmap);

                // 공통 함수를 사용하여 썸네일 크기 계산
                var sizeInfo = CalculateThumbnailSize();
                var thumbnailWidth = sizeInfo.ThumbnailWidth;
                var thumbnailHeight = sizeInfo.ThumbnailHeight;

                // Create a new image control for this capture
                var newImage = new System.Windows.Controls.Image
                {
                    Source = bitmapImage,
                    Stretch = System.Windows.Media.Stretch.Uniform,
                    // Width와 Height는 나중에 설정 (Grid 추가 후)
                    Margin = new System.Windows.Thickness(0),
                    Cursor = System.Windows.Input.Cursors.Hand,
                    FocusVisualStyle = null
                };

                // Create selection number display - larger and more prominent
                var selectionNumber = new System.Windows.Controls.TextBlock
                {
                    Text = "", // Will be set when selected
                    FontSize = 32,
                    FontWeight = System.Windows.FontWeights.Bold,
                    Foreground = System.Windows.Media.Brushes.White,
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                    VerticalAlignment = System.Windows.VerticalAlignment.Center,
                    TextAlignment = System.Windows.TextAlignment.Center,
                    Visibility = System.Windows.Visibility.Collapsed
                };

                // Create large circular background for the number - more prominent overlay
                var numberBackground = new System.Windows.Controls.Border
                {
                    Child = selectionNumber,
                    Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(200, 0, 0, 0)), // Semi-transparent black background
                    Width = 60,
                    Height = 60,
                    CornerRadius = new System.Windows.CornerRadius(30), // Circular
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                    VerticalAlignment = System.Windows.VerticalAlignment.Center,
                    Margin = new System.Windows.Thickness(0),
                    Visibility = System.Windows.Visibility.Collapsed,
                    IsHitTestVisible = false // 마우스 이벤트를 차단하지 않도록 설정
                };

                // ==================== DELETE BUTTON ====================
                var deleteBtn = CreateSimpleDeleteButton();
                
                // 버튼 로드 확인
                deleteBtn.Loaded += (s, e) => {
                    System.Diagnostics.Debug.WriteLine($"✅ DELETE BUTTON LOADED!");
                    System.Diagnostics.Debug.WriteLine($"   Size: {deleteBtn.ActualWidth} x {deleteBtn.ActualHeight}");
                    System.Diagnostics.Debug.WriteLine($"   Position: {deleteBtn.Margin}");
                    System.Diagnostics.Debug.WriteLine($"   IsVisible: {deleteBtn.IsVisible}");
                    System.Diagnostics.Debug.WriteLine($"   IsHitTestVisible: {deleteBtn.IsHitTestVisible}");
                    System.Diagnostics.Debug.WriteLine($"   Opacity: {deleteBtn.Opacity}");
                    System.Diagnostics.Debug.WriteLine($"   ZIndex: {System.Windows.Controls.Panel.GetZIndex(deleteBtn)}");
                };
                
                // 삭제 버튼 디버깅 - 모든 마우스 이벤트 추적
                deleteBtn.PreviewMouseMove += (s, e) => {
                    System.Diagnostics.Debug.WriteLine("🖱️ DELETE PreviewMouseMove - 버튼 위에 마우스 있음!");
                };
                
                deleteBtn.MouseEnter += (s, e) => {
                    System.Diagnostics.Debug.WriteLine("🖱️ DELETE MouseEnter!");
                };
                
                // ==================== RENAME BUTTON (PENCIL) ====================
                var renameBtn = CreateRenameButton();
                // Margin은 CreateRenameButton()에서 이미 설정됨 (0, 5, 75, 0)
                
                // ==================== EDIT BUTTON (PALETTE) ====================
                var editBtn = CreateEditButton();
                // Margin은 CreateEditButton()에서 이미 설정됨 (0, 5, 40, 0)
                
                // Create grid with Row/Column definitions for proper layout
                var thumbnailGrid = new System.Windows.Controls.Grid
                {
                    Width = thumbnailWidth,
                    Height = thumbnailHeight,
                    Background = System.Windows.Media.Brushes.Transparent
                };
                
                // Grid에서도 마우스 이벤트 추적
                thumbnailGrid.PreviewMouseLeftButtonDown += (s, e) => {
                    var pos = e.GetPosition(thumbnailGrid);
                    var hitElement = System.Windows.Media.VisualTreeHelper.HitTest(thumbnailGrid, pos);
                    System.Diagnostics.Debug.WriteLine($"🔍 Grid PreviewMouseLeftButtonDown");
                    System.Diagnostics.Debug.WriteLine($"   Position: ({pos.X:F0}, {pos.Y:F0})");
                    System.Diagnostics.Debug.WriteLine($"   OriginalSource: {e.OriginalSource?.GetType().Name}");
                    System.Diagnostics.Debug.WriteLine($"   HitTest result: {hitElement?.VisualHit?.GetType().Name}");
                };
                
                // ✅ 이미지 크기를 Grid보다 작게 설정하여 버튼 공간 확보
                newImage.Width = thumbnailWidth - 10;  // 버튼을 위한 공간 확보
                newImage.Height = thumbnailHeight - 10;
                newImage.HorizontalAlignment = System.Windows.HorizontalAlignment.Center;
                newImage.VerticalAlignment = System.Windows.VerticalAlignment.Center;
                
                thumbnailGrid.Children.Add(newImage);
                System.Windows.Controls.Panel.SetZIndex(newImage, 0);
                thumbnailGrid.Children.Add(numberBackground);
                System.Windows.Controls.Panel.SetZIndex(numberBackground, 50);
                thumbnailGrid.Children.Add(renameBtn);
                System.Windows.Controls.Panel.SetZIndex(renameBtn, 1000);
                thumbnailGrid.Children.Add(editBtn);
                System.Windows.Controls.Panel.SetZIndex(editBtn, 1000);
                thumbnailGrid.Children.Add(deleteBtn);
                System.Windows.Controls.Panel.SetZIndex(deleteBtn, 1000);

                // Container for thumbnail
                var borderContainer = new System.Windows.Controls.Border
                {
                    Child = thumbnailGrid,
                    BorderBrush = System.Windows.Media.Brushes.Transparent,
                    BorderThickness = new System.Windows.Thickness(2),
                    Margin = new System.Windows.Thickness(0),
                    CornerRadius = new System.Windows.CornerRadius(8),
                    Style = _cachedThumbnailBorderStyle
                };
                
                // No filename label - just the thumbnail with border
                borderContainer.Margin = new System.Windows.Thickness(5, 8, 5, 8);

                // ==================== DELETE BUTTON EVENT (SIMPLE!) ====================
                deleteBtn.PreviewMouseLeftButtonDown += (s, e) => {
                    System.Diagnostics.Debug.WriteLine("🗑️ DELETE PreviewMouseLeftButtonDown");
                    e.Handled = true;
                    
                    var idx = _thumbnailBorders.IndexOf(borderContainer);
                    if (idx >= 0) DeleteThumbnail(idx);
                };
                
                deleteBtn.MouseLeftButtonDown += (s, e) => {
                    System.Diagnostics.Debug.WriteLine("🗑️ DELETE MouseLeftButtonDown");
                    e.Handled = true;
                    
                    var idx = _thumbnailBorders.IndexOf(borderContainer);
                    if (idx >= 0) DeleteThumbnail(idx);
                };
                
                deleteBtn.Click += (s, e) => {
                    System.Diagnostics.Debug.WriteLine("🗑️ DELETE Click");
                    e.Handled = true;
                    
                    var idx = _thumbnailBorders.IndexOf(borderContainer);
                    if (idx >= 0) DeleteThumbnail(idx);
                };
                
                deleteBtn.MouseEnter += (s, e) => {
                    deleteBtn.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(255, 255, 60, 60));
                    System.Diagnostics.Debug.WriteLine("🖱️ DELETE HOVER");
                };
                
                deleteBtn.MouseLeave += (s, e) => {
                    deleteBtn.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(240, 220, 38, 38));
                };
                
                // ==================== RENAME BUTTON EVENT ====================
                renameBtn.PreviewMouseLeftButtonDown += (s, e) => {
                    System.Diagnostics.Debug.WriteLine("✏️ RENAME PreviewMouseLeftButtonDown");
                    e.Handled = true;
                    
                    var idx = _thumbnailBorders.IndexOf(borderContainer);
                    if (idx >= 0) RenameThumbnail(idx, renameBtn);
                };
                
                renameBtn.Click += (s, e) => {
                    System.Diagnostics.Debug.WriteLine("✏️ RENAME Click");
                    e.Handled = true;
                    
                    var idx = _thumbnailBorders.IndexOf(borderContainer);
                    if (idx >= 0) RenameThumbnail(idx, renameBtn);
                };
                
                renameBtn.MouseEnter += (s, e) => {
                    renameBtn.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(255, 96, 165, 250)); // Lighter blue
                };
                
                renameBtn.MouseLeave += (s, e) => {
                    renameBtn.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(240, 59, 130, 246)); // Original blue
                };
                
                // ==================== EDIT BUTTON EVENT ====================
                // PreviewMouseLeftButtonDown은 제거 - Click 이벤트만 사용
                
                editBtn.Click += (s, e) => {
                    System.Diagnostics.Debug.WriteLine("🎨 EDIT Click");
                    e.Handled = true;
                    
                    // ✅ 썸네일 선택 및 포커스 초기화
                    ClearAllSelections();
                    System.Diagnostics.Debug.WriteLine("🎨 Cleared all thumbnail selections before opening editor");
                    
                    var idx = _thumbnailBorders.IndexOf(borderContainer);
                    if (idx >= 0 && idx < _thumbnailBitmaps.Count)
                    {
                        System.Diagnostics.Debug.WriteLine($"🎨 Opening editor for thumbnail index {idx}");
                        
                        // 편집 중인 썸네일 인덱스 저장
                        _editingThumbnailIndex = idx;
                        FileLogger.Log($"📝 Set editing thumbnail index: {idx}");
                        
                        // 기존에 열린 창이 있으면 닫기
                        if (_editorWindow != null && _editorWindow.IsVisible)
                        {
                            _editorWindow.Close();
                        }
                        
                        // 기존 OpenEditorWindow 메서드 사용 (그 안에 ToolsReady 로직 통합)
                        OpenEditorWindow(_thumbnailBitmaps[idx]);
                    }
                };
                
                editBtn.MouseEnter += (s, e) => {
                    editBtn.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(255, 52, 211, 153)); // Lighter green
                    
                    // ✅ 에디터 버튼에 마우스를 올리면 썸네일 선택 초기화
                    ClearAllSelections();
                    System.Diagnostics.Debug.WriteLine("🎨 Edit button hovered - cleared thumbnail selections");
                };
                
                editBtn.MouseLeave += (s, e) => {
                    editBtn.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(240, 34, 197, 94)); // Green
                };

                // Add borderContainer to the list for selection management (최신 것이 맨 앞에)
                _thumbnailBorders.Insert(0, borderContainer);
                _thumbnailFilePaths.Insert(0, filePath ?? "");
                _thumbnailBitmaps.Insert(0, bitmap);
                
                // Log memory usage after adding new bitmap
                LogMemoryUsage($"After Adding Bitmap #{_thumbnailBitmaps.Count}");
                
                // Add selection number controls to the lists (최신 것이 맨 앞에)
                _selectionNumberBackgrounds.Insert(0, numberBackground);
                _selectionNumbers.Insert(0, selectionNumber);
                
                // 디버그 정보 출력
                var currentIndex = _selectionNumberBackgrounds.Count - 1;
                System.Diagnostics.Debug.WriteLine($"🔢 Created thumbnail {currentIndex} - Backgrounds: {_selectionNumberBackgrounds.Count}, Numbers: {_selectionNumbers.Count}");

                // Set cursor to hand to indicate draggable
                newImage.Cursor = System.Windows.Input.Cursors.Hand;
                newImage.AllowDrop = true;
                
                // Create a semi-transparent overlay for hover effect
                var hoverOverlay = new System.Windows.Controls.Border
                {
                    Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(0, 59, 130, 246)), // Transparent blue initially
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch,
                    VerticalAlignment = System.Windows.VerticalAlignment.Stretch,
                    IsHitTestVisible = false,
                    CornerRadius = new System.Windows.CornerRadius(8)
                };
                thumbnailGrid.Children.Add(hoverOverlay);
                System.Windows.Controls.Panel.SetZIndex(hoverOverlay, 5);
                
                // Add visual feedback for better UX - show overlay on hover
                borderContainer.MouseEnter += (s, e) => {
                    var idx = _thumbnailBorders.IndexOf(borderContainer);
                    
                    // ✅ 선택된 썸네일이면 빨간색, 선택 안 된 썸네일이면 파란색
                    if (_selectedThumbnailIndices.Contains(idx))
                    {
                        // 이미 선택된 썸네일은 빨간색 유지
                        borderContainer.BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(255, 255, 0, 0)); // Red
                        borderContainer.BorderThickness = new System.Windows.Thickness(3);
                    }
                    else
                    {
                        // 선택 안 된 썸네일은 파란색으로 표시 (드래그 가능 표시)
                        borderContainer.BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(255, 59, 130, 246)); // Bright blue
                        borderContainer.BorderThickness = new System.Windows.Thickness(3);
                    }
                    
                    // Show semi-transparent blue overlay
                    hoverOverlay.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(40, 59, 130, 246)); // 40 alpha
                    // Change cursor to hand
                    borderContainer.Cursor = System.Windows.Input.Cursors.Hand;
                }; 
                
                borderContainer.MouseLeave += (s, e) => {
                    var idx = _thumbnailBorders.IndexOf(borderContainer);
                    
                    if (_selectedThumbnailIndices.Contains(idx))
                    {
                        // 선택된 썸네일은 빨간색 유지
                        borderContainer.BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(255, 255, 0, 0)); // Red
                        borderContainer.BorderThickness = new System.Windows.Thickness(3);
                    }
                    else
                    {
                        // 선택 안 된 썸네일은 투명하게
                        borderContainer.BorderBrush = System.Windows.Media.Brushes.Transparent;
                        borderContainer.BorderThickness = new System.Windows.Thickness(2);
                    }
                    
                    hoverOverlay.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(0, 59, 130, 246));
                    borderContainer.Cursor = System.Windows.Input.Cursors.Arrow;
                };

                // Track mouse down position and time for click duration
                System.Windows.Point? mouseDownPosition = null;
                System.DateTime? mouseDownTime = null;
                bool dragStarted = false; // Track if drag was started
                bool isDoubleClick = false; // Track if this is a double-click
                
                // Add click event handler for thumbnail selection
                borderContainer.PreviewMouseLeftButtonDown += (s, e) => {
                    var pos = e.GetPosition(borderContainer);
                    System.Diagnostics.Debug.WriteLine($"📷 BorderContainer PreviewMouseLeftButtonDown - Position: ({pos.X:F0}, {pos.Y:F0}), OriginalSource: {e.OriginalSource?.GetType().Name}");
                    
                    // Check if click is on delete button, edit button, or rename button or any of their child elements
                    var source = e.OriginalSource as System.Windows.DependencyObject;
                    while (source != null && source != borderContainer)
                    {
                        if (source == deleteBtn)
                        {
                            System.Diagnostics.Debug.WriteLine("🗑️ CLICK ON DELETE BUTTON - IGNORING THUMBNAIL SELECTION (NOT HANDLING EVENT!)");
                            // ❌ e.Handled = true를 설정하지 않음! 버튼 이벤트가 발생하도록 허용
                            return; // Don't handle - let button handle it
                        }
                        
                        if (source == editBtn)
                        {
                            System.Diagnostics.Debug.WriteLine("🎨 CLICK ON EDIT BUTTON - IGNORING THUMBNAIL SELECTION (NOT HANDLING EVENT!)");
                            // ❌ e.Handled = true를 설정하지 않음! 버튼 이벤트가 발생하도록 허용
                            return; // Don't handle - let button handle it
                        }
                        
                        if (source == renameBtn)
                        {
                            System.Diagnostics.Debug.WriteLine("✏️ CLICK ON RENAME BUTTON - IGNORING THUMBNAIL SELECTION (NOT HANDLING EVENT!)");
                            // ❌ e.Handled = true를 설정하지 않음! 버튼 이벤트가 발생하도록 허용
                            return; // Don't handle - let button handle it
                        }
                        
                        // Check if this is a child of any button
                        var parent = System.Windows.Media.VisualTreeHelper.GetParent(source);
                        if (parent == deleteBtn || parent == editBtn || parent == renameBtn)
                        {
                            System.Diagnostics.Debug.WriteLine("🔘 CLICK ON BUTTON CHILD - IGNORING THUMBNAIL SELECTION (NOT HANDLING EVENT!)");
                            // ❌ e.Handled = true를 설정하지 않음! 버튼 이벤트가 발생하도록 허용
                            return;
                        }
                        
                        source = parent;
                    }
                    
                    // 드래그를 위해 이벤트를 처리하지 않음 (Preview 이벤트에서)
                    System.Diagnostics.Debug.WriteLine("📷 Thumbnail clicked - allowing drag to work");
                    // e.Handled = false; // 드래그가 작동하도록 허용
                    
                    int index = _thumbnailBorders.IndexOf(borderContainer);
                    System.Diagnostics.Debug.WriteLine($"📷 Handling thumbnail selection for index: {index}");
                    
                    // Track mouse position and time
                    mouseDownPosition = e.GetPosition(this);
                    mouseDownTime = System.DateTime.Now;
                    dragStarted = false; // Reset drag flag
                    isDoubleClick = false; // Reset double-click flag
                    
                    System.Diagnostics.Debug.WriteLine($"📷 Thumbnail clicked - Index: {index}, ClickCount: {e.ClickCount}, Time: {mouseDownTime}, Selected count: {_selectedThumbnailIndices.Count}, SelectionOrder: [{string.Join(", ", _selectionOrder)}]");
                    
                    // Handle double-click for zoom
                    if (e.ClickCount == 2)
                    {
                        // Double-click shows zoom (regardless of selection state)
                        isDoubleClick = true; // Mark as double-click
                        ShowImageZoom(bitmap);
                        mouseDownPosition = null;
                        mouseDownTime = null;
                        e.Handled = true;
                        return;
                    }
                    
                    // Check if Ctrl key is held down for multi-selection
                    if (System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control)
                    {
                        // Multi-selection mode
                        ToggleThumbnailSelection(index);
                        mouseDownTime = null; // Don't track time for multi-selection
                        // Don't set e.Handled - allow MouseMove for drag to work
                    }
                    else
                    {
                        // Single selection mode
                        if (_selectedThumbnailIndices.Contains(index))
                        {
                            // Selected item clicked - keep time tracking for short/long click detection
                            // Short click will deselect, long click will prepare for drag
                            System.Diagnostics.Debug.WriteLine($"✅ Clicking on selected item - tracking time for short/long click");
                        }
                        else
                        {
                            // Clicking on unselected item - clear others and select this one immediately
                            ClearAllSelections();
                            SelectThumbnail(index);
                            mouseDownTime = null; // Don't track time for new selection
                            System.Diagnostics.Debug.WriteLine($"✅ Clicking on unselected item - selecting index {index}");
                        }
                    }
                    
                    // Always set current bitmap for selected thumbnails - ALWAYS get latest from array
                    if (_selectedThumbnailIndices.Contains(index))
                    {
                        if (index >= 0 && index < _thumbnailBitmaps.Count)
                        {
                            _currentBitmap = _thumbnailBitmaps[index];
                        }
                        else
                        {
                            _currentBitmap = bitmap; // Fallback
                        }
                    }
                    
                    // Don't set e.Handled - allow drag to work after selection
                };
                
                newImage.MouseMove += (s, e) => {
                    // Early exit checks for performance
                    if (e.LeftButton != System.Windows.Input.MouseButtonState.Pressed || 
                        !mouseDownPosition.HasValue || dragStarted)
                        return;
                    
                    int index = _thumbnailBorders.IndexOf(borderContainer);
                    if (index < 0 || !_selectedThumbnailIndices.Contains(index))
                        return;
                    
                    var currentPosition = e.GetPosition(this);
                    var deltaX = currentPosition.X - mouseDownPosition.Value.X;
                    var deltaY = currentPosition.Y - mouseDownPosition.Value.Y;
                    
                    // Use squared distance to avoid expensive Sqrt calculation
                    var distanceSquared = deltaX * deltaX + deltaY * deltaY;

                    // Drag threshold: 8 pixels (64 squared) for even faster response
                    if (distanceSquared > 64)
                    {
                        dragStarted = true;
                        
                        // Pre-cache bitmap to avoid repeated lookups
                        _currentBitmap = (index < _thumbnailBitmaps.Count) ? _thumbnailBitmaps[index] : bitmap;
                        
                        // Start drag operation immediately
                        newImage.Cursor = System.Windows.Input.Cursors.SizeAll;
                        StartDragDrop();
                        newImage.Cursor = System.Windows.Input.Cursors.Hand;
                        e.Handled = true;
                    }
                };
                
                // Add a separate click event handler for selection toggle
                borderContainer.MouseLeftButtonUp += (s, e) => {
                    int index = _thumbnailBorders.IndexOf(borderContainer);
                    
                    // Calculate click duration (only if time was tracked)
                    double clickDuration = 0;
                    bool isTimedClick = false;
                    if (mouseDownTime.HasValue)
                    {
                        clickDuration = (System.DateTime.Now - mouseDownTime.Value).TotalMilliseconds;
                        isTimedClick = true;
                    }
                    
                    System.Diagnostics.Debug.WriteLine($"🖱️ MouseUp - Index: {index}, Duration: {clickDuration}ms, TimedClick: {isTimedClick}, dragStarted: {dragStarted}, isDoubleClick: {isDoubleClick}, Selected: {_selectedThumbnailIndices.Contains(index)}");
                    
                    // Only handle deselection for SELECTED items with timed clicks:
                    // 1. Time was tracked (selected item was clicked)
                    // 2. Ctrl is not pressed (to avoid conflict with multi-selection)
                    // 3. Drag was not started
                    // 4. This is not a double-click
                    // 5. Click duration is SHORT (less than 300ms = quick click for deselection)
                    if (isTimedClick &&
                        System.Windows.Input.Keyboard.Modifiers != System.Windows.Input.ModifierKeys.Control && 
                        !dragStarted &&
                        !isDoubleClick &&
                        clickDuration < 300)
                    {
                        if (_selectedThumbnailIndices.Contains(index))
                        {
                            // Quick short click on selected item - deselect it
                            ToggleThumbnailSelection(index);
                            System.Diagnostics.Debug.WriteLine($"✅ Quick click ({clickDuration}ms) on selected item - deselecting index {index}");
                            e.Handled = true;
                        }
                        else
                        {
                            System.Diagnostics.Debug.WriteLine($"⚠️ TimedClick but item not selected - Index: {index}");
                        }
                    }
                    else if (isTimedClick && clickDuration >= 300)
                    {
                        System.Diagnostics.Debug.WriteLine($"⏱️ Long click ({clickDuration}ms) on selected item - drag mode, no deselection");
                    }
                    else if (!isTimedClick)
                    {
                        System.Diagnostics.Debug.WriteLine($"⚠️ No time tracked - probably clicked unselected item or Ctrl+click");
                    }
                    
                    // Reset for next click
                    mouseDownPosition = null;
                    mouseDownTime = null;
                    dragStarted = false;
                    isDoubleClick = false;
                };

                // Add right-click context menu
                var contextMenu = new System.Windows.Controls.ContextMenu();
                
                var deleteMenuItem = new System.Windows.Controls.MenuItem
                {
                    Header = "삭제 (Delete)",
                    Icon = new System.Windows.Controls.TextBlock 
                    { 
                        Text = "🗑️", 
                        FontSize = 14 
                    }
                };
                
                deleteMenuItem.Click += (s, e) => 
                {
                    var idx = _thumbnailBorders.IndexOf(borderContainer);
                    if (idx >= 0)
                    {
                        DeleteThumbnail(idx);
                    }
                };
                
                contextMenu.Items.Add(deleteMenuItem);
                
                // Add "Deselect" menu item (only show if selected)
                var deselectMenuItem = new System.Windows.Controls.MenuItem
                {
                    Header = "선택 취소",
                    Icon = new System.Windows.Controls.TextBlock 
                    { 
                        Text = "❌", 
                        FontSize = 14 
                    }
                };
                
                deselectMenuItem.Click += (s, e) => 
                {
                    var idx = _thumbnailBorders.IndexOf(borderContainer);
                    if (idx >= 0 && _selectedThumbnailIndices.Contains(idx))
                    {
                        ToggleThumbnailSelection(idx);
                        System.Diagnostics.Debug.WriteLine($"✅ Right-click deselect - deselecting index {idx}");
                    }
                };
                
                contextMenu.Items.Add(deselectMenuItem);
                
                // Add separator
                contextMenu.Items.Add(new System.Windows.Controls.Separator());
                
                // Add "Copy" menu item
                var copyMenuItem = new System.Windows.Controls.MenuItem
                {
                    Header = "복사 (Ctrl+C)",
                    Icon = new System.Windows.Controls.TextBlock 
                    { 
                        Text = "📋", 
                        FontSize = 14 
                    }
                };
                
                copyMenuItem.Click += (s, e) => 
                {
                    var idx = _thumbnailBorders.IndexOf(borderContainer);
                    if (idx >= 0 && idx < _thumbnailBitmaps.Count)
                    {
                        CopyBitmapToClipboard(_thumbnailBitmaps[idx]);
                    }
                };
                
                contextMenu.Items.Add(copyMenuItem);
                
                borderContainer.ContextMenu = contextMenu;

                // Add to the canvas with proper positioning (최신 캡처가 왼쪽 상단에 오도록 맨 앞에 추가)
                CapturedImagesPanel.Children.Insert(0, borderContainer);
                
                // Position the thumbnail after loaded
                borderContainer.Loaded += (s, e) => {
                    UpdateThumbnailPositions();
                };

                // Limit the number of displayed captures based on license
                var licenseType = LicenseManager.GetLicenseType();
                int MAX_CAPTURES = LicenseManager.GetMaxThumbnails(); // Free: 8, Pro: 10~150 (default: 30)
                
                if (CapturedImagesPanel.Children.Count > MAX_CAPTURES)
                {
                    // Remove the oldest captures (last items in the list)
                    var itemsToRemove = CapturedImagesPanel.Children.Count - MAX_CAPTURES;
                    for (int i = 0; i < itemsToRemove; i++)
                    {
                        var lastIndex = CapturedImagesPanel.Children.Count - 1;
                        if (lastIndex >= 0)
                        {
                            CapturedImagesPanel.Children.RemoveAt(lastIndex);
                            // Also remove from our tracking lists
                            if (_thumbnailBorders.Count > lastIndex)
                                _thumbnailBorders.RemoveAt(lastIndex);
                            if (_thumbnailFilePaths.Count > lastIndex)
                                _thumbnailFilePaths.RemoveAt(lastIndex);
                            if (_thumbnailBitmaps.Count > lastIndex)
                            {
                                _thumbnailBitmaps[lastIndex]?.Dispose(); // Dispose bitmap to free memory
                                _thumbnailBitmaps.RemoveAt(lastIndex);
                            }
                            // Remove from selection number lists
                            if (_selectionNumberBackgrounds.Count > lastIndex)
                                _selectionNumberBackgrounds.RemoveAt(lastIndex);
                            if (_selectionNumbers.Count > lastIndex)
                                _selectionNumbers.RemoveAt(lastIndex);
                            
                            // Remove from selection order if present
                            _selectionOrder.Remove(lastIndex);
                        }
                    }
                    System.Diagnostics.Debug.WriteLine($"🗑️ Removed {itemsToRemove} old captures, keeping {MAX_CAPTURES} most recent");
                }

                // Store current bitmap for drag operation
                _currentBitmap = bitmap;
                
                // Auto-select the newly captured image (index 0 is the newest)
                // BUT NOT in continuous capture mode (to prevent editor window from opening)
                if (!_isContinuousCaptureMode)
                {
                    this.Dispatcher.BeginInvoke(new Action(() => {
                        ClearAllSelections();
                        SelectThumbnail(0); // Select the newest image (index 0)
                        System.Diagnostics.Debug.WriteLine("🎯 Auto-selected newest captured image");
                    }), System.Windows.Threading.DispatcherPriority.Loaded);
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine("🔄 Continuous mode: skipping auto-selection to prevent editor window");
                    
                    // 연속 캡처 모드에서는 편집창이 열려있으면 강제로 닫기
                    if (_editorWindow != null && _editorWindow.IsVisible)
                    {
                        _editorWindow.ShowInTaskbar = false;
                        _editorWindow.Hide();
                        var editorHwnd = new System.Windows.Interop.WindowInteropHelper(_editorWindow).Handle;
                        if (editorHwnd != IntPtr.Zero)
                        {
                            ShowWindow(editorHwnd, SW_HIDE);
                        }
                        System.Diagnostics.Debug.WriteLine("🎨 Editor window force-closed in continuous mode");
                    }
                }
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show($"Failed to display captured image: {ex.Message}", "Error", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            }
            finally
            {
                // Always reset the flag
                _isDisplayingImage = false;
                
                // Update capture count display
                UpdateCaptureCountDisplay();
                
                // NOTE: HideCaptureToolbar() is now called from OnCaptureCompleted instead
                // This prevents duplicate calls and ensures proper timing
            }
        }

        private System.Windows.Media.Imaging.BitmapImage ConvertBitmapToBitmapImage(Bitmap bitmap)
        {
            using var memory = new MemoryStream();
            bitmap.Save(memory, System.Drawing.Imaging.ImageFormat.Png);
            memory.Position = 0;

            var bitmapImage = new System.Windows.Media.Imaging.BitmapImage();
            bitmapImage.BeginInit();
            bitmapImage.StreamSource = memory;
            bitmapImage.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            bitmapImage.EndInit();
            bitmapImage.Freeze();

            return bitmapImage;
        }

        /// <summary>
        /// Copies the bitmap to the system clipboard.
        /// Safely handles clipboard access errors without affecting application flow.
        /// </summary>
        /// <param name="bitmap">The bitmap to copy to clipboard</param>
        private void CopyBitmapToClipboard(Bitmap bitmap)
        {
            try
            {
                // Copy original bitmap without padding for better compatibility
                var bitmapSource = BitmapHelper.ConvertToBitmapSource(bitmap);
                System.Windows.Clipboard.SetImage(bitmapSource);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to copy bitmap to clipboard: {ex.Message}");
            }
        }

        /// <summary>
        /// Saves the bitmap to the configured screenshot folder.
        /// Safely handles file I/O errors and returns null if saving fails.
        /// </summary>
        /// <param name="bitmap">The bitmap to save</param>
        /// <returns>The full path of the saved file, or null if saving failed</returns>
        private string? SaveScreenshotToFolder(Bitmap bitmap)
        {
            try
            {
                var screenshotFolder = SettingsWindow.GetScreenshotFolder();
                if (!string.IsNullOrEmpty(screenshotFolder))
                {
                    var now = DateTime.Now;
                    var reverseTimestamp = (DateTime.MaxValue.Ticks - now.Ticks).ToString("D19");
                    var fileName = $"Screenshot_{reverseTimestamp}_{now:yyyyMMdd_HHmmss}.png";
                    var fullPath = Path.Combine(screenshotFolder, fileName);
                    
                    // Save original bitmap without padding for better compatibility
                    bitmap.Save(fullPath, System.Drawing.Imaging.ImageFormat.Png);
                    
                    System.Diagnostics.Debug.WriteLine($"💾 Screenshot saved to: {fullPath}");
                    return fullPath;
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine("⚠️ Screenshot folder path is empty or null");
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to save screenshot to folder: {ex.Message}");
                System.Diagnostics.Debug.WriteLine($"Stack trace: {ex.StackTrace}");
            }
            return null;
        }



        private Bitmap? _currentBitmap;

        private void StartDragDrop()
        {
            // Check if we have multiple selections
            if (_selectedThumbnailIndices.Count > 1)
            {
                StartMultiDragDrop();
                return;
            }

            if (_currentBitmap == null) return;

            try
            {
                // Hide all windows before drag starts
                HideAllWindowsForDrag();
                
                // Create temp file for drag (optimized)
                var tempFile = CreateTempFileFast();
                if (string.IsNullOrEmpty(tempFile))
                {
                    ShowAllWindowsAfterDrag();
                    return;
                }
                
                var dataObject = new System.Windows.DataObject();
                
                // Primary format: FileDrop (most reliable and fastest)
                dataObject.SetData(System.Windows.DataFormats.FileDrop, new[] { tempFile });
                
                // Secondary format: Bitmap (for compatibility)
                dataObject.SetData(System.Windows.DataFormats.Bitmap, _currentBitmap);
                
                // Start drag operation
                var effects = DragDrop.DoDragDrop(this, dataObject, 
                    System.Windows.DragDropEffects.Copy | 
                    System.Windows.DragDropEffects.Move);
                
                // Show all windows after drag completes
                ShowAllWindowsAfterDrag();
                
                // Auto-copy to clipboard after drag drop
                if (effects != System.Windows.DragDropEffects.None)
                {
                    CopyBitmapToClipboard(_currentBitmap);
                }
            }
            catch (Exception ex)
            {
                ShowAllWindowsAfterDrag(); // Restore windows even on error
                System.Windows.MessageBox.Show($"Drag failed: {ex.Message}", "Error", 
                    System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            }
        }

        private void StartMultiDragDrop()
        {
            try
            {
                // Hide all windows before drag starts
                HideAllWindowsForDrag();
                
                var tempFiles = new List<string>();
                var dataObject = new System.Windows.DataObject();

                // Create temp files for all selected images in click order (optimized)
                foreach (int index in _selectionOrder)
                {
                    if (_selectedThumbnailIndices.Contains(index) && 
                        index >= 0 && index < _thumbnailBitmaps.Count && _thumbnailBitmaps[index] != null)
                    {
                        var tempFile = CreateTempFileFromBitmapFast(_thumbnailBitmaps[index]);
                        if (!string.IsNullOrEmpty(tempFile))
                        {
                            tempFiles.Add(tempFile);
                        }
                    }
                }

                if (tempFiles.Count == 0)
                {
                    ShowAllWindowsAfterDrag();
                    return;
                }

                // Set multiple files for drag drop
                dataObject.SetData(System.Windows.DataFormats.FileDrop, tempFiles.ToArray());
                
                // Start drag operation
                var effects = System.Windows.DragDrop.DoDragDrop(this, dataObject, 
                    System.Windows.DragDropEffects.Copy | System.Windows.DragDropEffects.Move);
                
                // Show all windows after drag completes
                ShowAllWindowsAfterDrag();
                
                // Auto-copy first image to clipboard
                if (effects != System.Windows.DragDropEffects.None && _selectionOrder.Count > 0)
                {
                    int firstIndex = _selectionOrder[0];
                    if (firstIndex >= 0 && firstIndex < _thumbnailBitmaps.Count && _thumbnailBitmaps[firstIndex] != null)
                    {
                        CopyBitmapToClipboard(_thumbnailBitmaps[firstIndex]);
                    }
                }
                
                // Clean up temp files after a delay
                System.Threading.Tasks.Task.Delay(2000).ContinueWith(_ => {
                    foreach (var tempFile in tempFiles)
                    {
                        try
                        {
                            if (File.Exists(tempFile))
                            {
                                File.Delete(tempFile);
                            }
                        }
                        catch { }
                    }
                });
            }
            catch (Exception ex)
            {
                ShowAllWindowsAfterDrag(); // Restore windows even on error
                System.Windows.MessageBox.Show($"Multi drag failed: {ex.Message}", "Error", 
                    System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            }
        }

        private string? CreateTempFileFromBitmap(System.Drawing.Bitmap bitmap)
        {
            try
            {
                var tempDir = Path.GetTempPath();
                var fileName = $"Screenshot_{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid():N}.png";
                var fullPath = Path.Combine(tempDir, fileName);
                
                // Save original bitmap without padding for better compatibility
                bitmap.Save(fullPath, System.Drawing.Imaging.ImageFormat.Png);
                
                return fullPath;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ Failed to create temp file from bitmap: {ex.Message}");
                return null;
            }
        }

        // Optimized temp file creation for multi-drag operations
        private string? CreateTempFileFromBitmapFast(System.Drawing.Bitmap bitmap)
        {
            try
            {
                var tempDir = Path.GetTempPath();
                var fileName = $"Screenshot_{Guid.NewGuid():N}.png";
                var fullPath = Path.Combine(tempDir, fileName);
                
                // Save with optimized settings for speed
                bitmap.Save(fullPath, System.Drawing.Imaging.ImageFormat.Png);
                
                return fullPath;
            }
            catch
            {
                return null;
            }
        }

        private string? CreateTempFile()
        {
            try
            {
                if (_currentBitmap == null) return null;
                
                // Check if saving to local folder is enabled
                var screenshotFolder = SettingsWindow.GetScreenshotFolder();
                if (screenshotFolder == null)
                {
                    // Create temporary file in temp directory
                    var tempPath = Path.GetTempPath();
                    var fileName = $"Screenshot_{DateTime.Now:yyyyMMdd_HHmmss}.png";
                    var fullPath = Path.Combine(tempPath, fileName);
                    
                    // Save original bitmap without padding for better compatibility
                    _currentBitmap.Save(fullPath, System.Drawing.Imaging.ImageFormat.Png);
                    return fullPath;
                }

                // Save to configured folder
                var fileName2 = $"Screenshot_{DateTime.Now:yyyyMMdd_HHmmss}.png";
                var fullPath2 = Path.Combine(screenshotFolder, fileName2);

                // Save original bitmap without padding for better compatibility
                _currentBitmap.Save(fullPath2, System.Drawing.Imaging.ImageFormat.Png);
                return fullPath2;
            }
            catch
            {
                return null;
            }
        }

        // Optimized temp file creation for drag operations
        private string? CreateTempFileFast()
        {
            try
            {
                if (_currentBitmap == null) return null;
                
                // Use temp directory for fastest performance
                var tempPath = Path.GetTempPath();
                var fileName = $"Screenshot_{Guid.NewGuid():N}.png";
                var fullPath = Path.Combine(tempPath, fileName);
                
                // Save with optimized settings for speed
                _currentBitmap.Save(fullPath, System.Drawing.Imaging.ImageFormat.Png);
                return fullPath;
            }
            catch
            {
                return null;
            }
        }



        private void OpenFolderButton_Click(object sender, RoutedEventArgs e)
        {
            // 메인창을 활성화하여 버튼 이벤트가 제대로 처리되도록 함
            this.Activate();
            
            try
            {
                // Open the folder manager window
                var folderManagerWindow = new FolderManagerWindow
                {
                    Owner = this
                };
                folderManagerWindow.Show();
                
                System.Diagnostics.Debug.WriteLine("📂 Folder Manager window opened");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to open folder manager: {ex.Message}");
                System.Windows.MessageBox.Show($"폴더 관리 창을 열 수 없습니다: {ex.Message}", "오류", 
                    System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            }
        }


        private void ClearAllButton_Click(object sender, RoutedEventArgs e)
        {
            System.Diagnostics.Debug.WriteLine("🗑️🗑️🗑️ Clear All button clicked - COMPLETE RESET");
            WriteDebugLog("🗑️🗑️🗑️ Clear All button clicked - COMPLETE RESET");
            
            // 메인창을 활성화하여 버튼 이벤트가 제대로 처리되도록 함
            this.Activate();
            
            // Save count for logging
            int count = _thumbnailBitmaps.Count;
            
            // 1. FORCEFULLY Close and dispose editor window FIRST (most important)
            CloseEditorWindowCompletely();
            
            // 2. Clear all bitmap resources with proper disposal
            foreach (var bitmap in _thumbnailBitmaps)
            {
                try
                {
                    bitmap?.Dispose();
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"⚠️ Failed to dispose bitmap in ClearAllButton_Click: {ex.Message}");
                }
            }
            _thumbnailBitmaps.Clear();
            
            // Force garbage collection to free memory immediately
            GC.Collect();
            GC.WaitForPendingFinalizers();
            
            // Log memory usage after cleanup
            LogMemoryUsage("After Clear All");
            
            // 3. Clear all lists and collections
            _thumbnailBorders.Clear();
            _thumbnailFilePaths.Clear();
            _selectedThumbnailIndices.Clear();
            _selectionOrder.Clear();
            _selectionNumberBackgrounds.Clear();
            _selectionNumbers.Clear();
            
            // 4. Clear the canvas completely
            CapturedImagesPanel.Children.Clear();
            
            // 5. Reset all state variables
            _currentBitmap = null;
            _selectedThumbnailIndex = -1;
            _isDisplayingImage = false;
            _isRangeSelecting = false;
            
            // 6. Clear selection rectangle if exists
            if (_selectionRectangle != null && CapturedImagesPanel.Children.Contains(_selectionRectangle))
            {
                CapturedImagesPanel.Children.Remove(_selectionRectangle);
            }
            
            // 7. Update capture count display
            UpdateCaptureCountDisplay();
            
            System.Diagnostics.Debug.WriteLine($"✅✅✅ COMPLETE RESET DONE - Cleared {count} capture(s) and all states");
            WriteDebugLog($"✅✅✅ COMPLETE RESET DONE - Cleared {count} capture(s) and all states");
        }
        
        // Helper method to forcefully close ALL editor windows
        private void CloseEditorWindowCompletely()
        {
            System.Diagnostics.Debug.WriteLine("🎨🎨🎨 Starting CloseEditorWindowCompletely");
            WriteDebugLog("🎨🎨🎨 Starting CloseEditorWindowCompletely");
            
            int closedCount = 0;
            
            try
            {
                // Method 1: Close the tracked _editorWindow instance
                if (_editorWindow != null)
                {
                    System.Diagnostics.Debug.WriteLine($"🎨 Found tracked editor window - IsVisible: {_editorWindow.IsVisible}, IsLoaded: {_editorWindow.IsLoaded}");
                    WriteDebugLog($"🎨 Found tracked editor window - IsVisible: {_editorWindow.IsVisible}, IsLoaded: {_editorWindow.IsLoaded}");
                    
                    try
                    {
                        // Unsubscribe from events to prevent any callbacks
                        _editorWindow.ImageChanged -= EditorWindow_ImageChanged;
                        
                        // Hide and close
                        _editorWindow.Hide();
                        _editorWindow.Close();
                        closedCount++;
                        
                        System.Diagnostics.Debug.WriteLine("✅ Tracked editor window closed");
                        WriteDebugLog("✅ Tracked editor window closed");
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"⚠️ Error closing tracked window: {ex.Message}");
                        WriteDebugLog($"⚠️ Error closing tracked window: {ex.Message}");
                    }
                    
                    _editorWindow = null;
                }
                
                // Method 2: Find and close ALL EditorWindow instances in Application.Windows
                var editorWindows = new List<EditorWindow>();
                foreach (Window window in Application.Current.Windows)
                {
                    if (window is EditorWindow editorWin)
                    {
                        editorWindows.Add(editorWin);
                    }
                }
                
                System.Diagnostics.Debug.WriteLine($"🔍 Found {editorWindows.Count} EditorWindow(s) in Application.Windows");
                WriteDebugLog($"🔍 Found {editorWindows.Count} EditorWindow(s) in Application.Windows");
                
                foreach (var editorWin in editorWindows)
                {
                    try
                    {
                        System.Diagnostics.Debug.WriteLine($"🎨 Closing EditorWindow: IsVisible={editorWin.IsVisible}, Title={editorWin.Title}");
                        WriteDebugLog($"🎨 Closing EditorWindow: IsVisible={editorWin.IsVisible}, Title={editorWin.Title}");
                        
                        editorWin.Hide();
                        editorWin.Close();
                        closedCount++;
                        
                        System.Diagnostics.Debug.WriteLine("✅ EditorWindow closed");
                        WriteDebugLog("✅ EditorWindow closed");
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"⚠️ Error closing EditorWindow: {ex.Message}");
                        WriteDebugLog($"⚠️ Error closing EditorWindow: {ex.Message}");
                    }
                }
                
                System.Diagnostics.Debug.WriteLine($"✅✅✅ Closed {closedCount} editor window(s) total");
                WriteDebugLog($"✅✅✅ Closed {closedCount} editor window(s) total");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ Error in CloseEditorWindowCompletely: {ex.Message}");
                System.Diagnostics.Debug.WriteLine($"❌ Stack trace: {ex.StackTrace}");
                WriteDebugLog($"❌ Error in CloseEditorWindowCompletely: {ex.Message}");
                WriteDebugLog($"❌ Stack trace: {ex.StackTrace}");
            }
            finally
            {
                // Always force null
                _editorWindow = null;
            }
        }

        private void MainWindow_StateChanged(object? sender, EventArgs e)
        {
            System.Diagnostics.Debug.WriteLine($"🪟 Window state changed to: {this.WindowState}");
            
            // Handle minimize to tray
            if (this.WindowState == System.Windows.WindowState.Minimized && SettingsWindow.MinimizeToTray)
            {
                System.Diagnostics.Debug.WriteLine("📦 Minimizing to tray");
                
                // EditorWindow도 함께 숨기기
                if (_editorWindow != null)
                {
                    _editorWindow.Hide();
                }
                
                this.Hide();
                return;
            }
            
            // Adjust CapturesGroupBox based on window state
            // CapturesContainer 제거됨 - ScrollViewer만 사용
            
            // Update Canvas size after state change
            this.Dispatcher.BeginInvoke(new Action(() => {
                UpdateThumbnailPositions();
            }), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        private void MainWindow_Activated(object? sender, EventArgs e)
        {
            // 메인창이 활성화될 때 편집창도 같은 레이어로 이동
            if (_currentEditorWindow != null && _currentEditorWindow.IsVisible)
            {
                try
                {
                    // 편집창을 메인창과 같은 Z-Order로 설정
                    _currentEditorWindow.Topmost = this.Topmost;
                    _currentEditorWindow.Activate();
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"⚠️ Failed to sync editor window layer: {ex.Message}");
                }
            }
        }

        private void MainWindow_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            // 트레이에서 Exit를 선택한 경우는 그냥 종료
            if (App.IsExitingFromTray)
            {
                return; // 그냥 종료
            }
            
            // X 버튼을 눌러도 트레이로 최소화 (완전 종료하지 않음)
            e.Cancel = true;
            this.Hide();
            
            // EditorWindow도 함께 숨기기
            if (_editorWindow != null)
            {
                _editorWindow.Hide();
            }
            
            // 트레이 아이콘에 알림 표시
            if (Application.Current is App app && app._trayIcon != null)
            {
                app._trayIcon.ShowNotification("ScreenshotDrag", "앱이 트레이로 최소화되었습니다. 트레이 아이콘을 더블클릭하여 다시 열 수 있습니다.");
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            // Unregister hotkeys when window is actually closed
            var windowHandle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            if (windowHandle != IntPtr.Zero)
            {
                UnregisterHotKey(windowHandle, Constants.HOTKEY_ID_SINGLE_CAPTURE);
                UnregisterHotKey(windowHandle, Constants.HOTKEY_ID_MULTI_CAPTURE);
                Console.WriteLine("⌨️ Hotkeys unregistered");
            }
            
            // Dispose resources
            
            base.OnClosed(e);
        }

        // Handle hotkey messages and inter-process communication
        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            var source = PresentationSource.FromVisual(this) as System.Windows.Interop.HwndSource;
            source?.AddHook(HwndSourceHook);
        }

        private IntPtr HwndSourceHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == Constants.WM_HOTKEY)
            {
                HotKeyPressed?.Invoke();
                handled = true;
                return IntPtr.Zero;
            }
            
            // Handle inter-process message for capture
            if (App.WM_SHOW_CAPTURE != 0 && msg == App.WM_SHOW_CAPTURE)
            {
                System.Diagnostics.Debug.WriteLine("Received capture message from another instance");
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    System.Diagnostics.Debug.WriteLine("Starting capture from inter-process message");
                    StartCapture();
                }), System.Windows.Threading.DispatcherPriority.Normal);
                handled = true;
                return IntPtr.Zero;
            }
            
            return IntPtr.Zero;
        }

        private void ShowImageZoom(Bitmap bitmap)
        {
            try
            {
                // Create temporary file for the zoom window
                var tempFile = CreateTempFile();
                if (string.IsNullOrEmpty(tempFile))
                {
                    System.Diagnostics.Debug.WriteLine("ERROR: Failed to create temp file for zoom");
                    return;
                }

                // Save bitmap to temp file
                bitmap.Save(tempFile, System.Drawing.Imaging.ImageFormat.Png);

                // Open with default image viewer
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = tempFile,
                    UseShellExecute = true
                });

                System.Diagnostics.Debug.WriteLine($"✅ Image opened in default viewer: {tempFile}");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ Failed to show image: {ex.Message}");
                MessageBox.Show($"이미지를 열 수 없습니다: {ex.Message}", "오류", 
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void SetWindowPositionToCenterLeftTop()
        {
            try
            {
                // Get working area (excluding taskbar)
                var workingArea = SystemParameters.WorkArea;
                var screenWidth = workingArea.Width;
                var screenHeight = workingArea.Height;
                
                // Calculate center-left-top position
                // Position window so its left-top corner is at center-left-top of screen
                var left = workingArea.Left + (screenWidth / 2) - (this.Width / 2);
                var top = workingArea.Top + (screenHeight / 2) - (this.Height / 2);
                
                // Adjust for better positioning (slightly more to left and top)
                left -= this.Width / 4;  // Move more to the left
                top -= this.Height / 4;  // Move more to the top
                
                // Ensure window is not positioned off-screen
                left = Math.Max(workingArea.Left, left);
                top = Math.Max(workingArea.Top, top);
                
                this.Left = left;
                this.Top = top;
                
                System.Diagnostics.Debug.WriteLine($"🪟 Window positioned at center-left-top: ({left}, {top})");
                System.Diagnostics.Debug.WriteLine($"📺 Working area: {workingArea}");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ Failed to set window position: {ex.Message}");
                // Fallback to center screen if positioning fails
                this.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }
        }

        // Windows API for getting system metrics (kept for potential future use)
        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int nIndex);

        // Thumbnail selection methods
        private void SelectThumbnail(int index)
        {
            if (index < 0 || index >= _thumbnailBorders.Count) return;

            // ✅ 모든 기존 선택 제거
            ClearAllSelections();

            // Set new single selection
            _selectedThumbnailIndex = index;
            _selectedThumbnailIndices.Add(index);
            
            // ✅ BorderBrush와 BorderThickness를 명시적으로 설정
            _thumbnailBorders[index].BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(255, 255, 0, 0)); // Red
            _thumbnailBorders[index].BorderThickness = new System.Windows.Thickness(3);
            _thumbnailBorders[index].Style = _cachedSelectedThumbnailBorderStyle;

            // Add to selection order if not already present
            if (!_selectionOrder.Contains(index))
            {
                _selectionOrder.Add(index);
            }

            // Update selection numbers
            UpdateSelectionNumbers();

            // Open editor window for selected image (only if capture toolbar is not active AND not in continuous mode)
            // ✅ 에디터는 이제 편집 버튼(🎨)으로만 수동으로 열림
            System.Diagnostics.Debug.WriteLine("🎨 Thumbnail selected - use Edit button (🎨) to open editor");

            // Ensure focus for keyboard input
            this.Focus();
        }

        private void ToggleThumbnailSelection(int index)
        {
            if (index < 0 || index >= _thumbnailBorders.Count) return;

            if (_selectedThumbnailIndices.Contains(index))
            {
                // Deselect
                _selectedThumbnailIndices.Remove(index);
                _thumbnailBorders[index].Style = _cachedThumbnailBorderStyle;
                
                // Remove from selection order
                _selectionOrder.Remove(index);
                
                // Update single selection index
                if (_selectedThumbnailIndex == index)
                {
                    _selectedThumbnailIndex = _selectedThumbnailIndices.Count > 0 ? _selectedThumbnailIndices.First() : -1;
                }
            }
            else
            {
                // Select
                _selectedThumbnailIndices.Add(index);
                _thumbnailBorders[index].Style = _cachedSelectedThumbnailBorderStyle;
                
                // Add to selection order if not already present
                if (!_selectionOrder.Contains(index))
                {
                    _selectionOrder.Add(index);
                }
                
                // Update single selection index
                _selectedThumbnailIndex = index;
            }

            // Update selection numbers
            UpdateSelectionNumbers();
            
            // Open editor window based on selection (only if capture toolbar is not active AND not in continuous mode)
            // ✅ 에디터는 이제 편집 버튼(🎨)으로만 수동으로 열림
            System.Diagnostics.Debug.WriteLine("🎨 Thumbnail toggled - use Edit button (🎨) to open editor");

            // Ensure focus for keyboard input
            this.Focus();
        }

        private void ClearAllSelections()
        {
            foreach (int index in _selectedThumbnailIndices)
            {
                if (index >= 0 && index < _thumbnailBorders.Count)
                {
                    // ✅ BorderBrush를 먼저 초기화 후 Style 적용
                    _thumbnailBorders[index].BorderBrush = System.Windows.Media.Brushes.Transparent;
                    _thumbnailBorders[index].BorderThickness = new System.Windows.Thickness(2);
                    _thumbnailBorders[index].Style = _cachedThumbnailBorderStyle;
                }
            }
            _selectedThumbnailIndices.Clear();
            _selectedThumbnailIndex = -1;
            _selectionOrder.Clear();
            
            // Hide all selection numbers
            UpdateSelectionNumbers();
            
            // No need to hide editor window as it's separate
        }

        private void SelectAllThumbnails()
        {
            ClearAllSelections();
            
            for (int i = 0; i < _thumbnailBorders.Count; i++)
            {
                _selectedThumbnailIndices.Add(i);
                _thumbnailBorders[i].Style = _cachedSelectedThumbnailBorderStyle;
                _selectionOrder.Add(i); // Add in index order for select all
            }
            
            if (_thumbnailBorders.Count > 0)
            {
                _selectedThumbnailIndex = 0;
            }
            
            // Update selection numbers
            UpdateSelectionNumbers();
            
            System.Diagnostics.Debug.WriteLine($"✅ Selected all {_thumbnailBorders.Count} thumbnails");
        }

        private void UpdateSelectionNumbers()
        {
            System.Diagnostics.Debug.WriteLine($"🔢 UpdateSelectionNumbers called - SelectionOrder: [{string.Join(", ", _selectionOrder)}], SelectedIndices: [{string.Join(", ", _selectedThumbnailIndices)}], Backgrounds: {_selectionNumberBackgrounds.Count}, Numbers: {_selectionNumbers.Count}");
            
            // Hide all selection numbers first
            for (int i = 0; i < _selectionNumberBackgrounds.Count; i++)
            {
                if (i < _selectionNumberBackgrounds.Count)
                {
                    _selectionNumberBackgrounds[i].Visibility = System.Windows.Visibility.Collapsed;
                    _selectionNumbers[i].Visibility = System.Windows.Visibility.Collapsed; // TextBlock도 명시적으로 숨김
                    _selectionNumbers[i].Text = ""; // 텍스트도 초기화
                    System.Diagnostics.Debug.WriteLine($"🔢 Hiding number for thumbnail index {i}");
                }
            }
            
            // Show numbers for selected thumbnails in order: 1, 2, 3, 4...
            for (int i = 0; i < _selectionOrder.Count; i++)
            {
                var index = _selectionOrder[i];
                System.Diagnostics.Debug.WriteLine($"🔢 Processing selection order {i}: index {index}");
                
                if (index >= 0 && index < _selectionNumberBackgrounds.Count && _selectedThumbnailIndices.Contains(index))
                {
                    _selectionNumberBackgrounds[index].Visibility = System.Windows.Visibility.Visible;
                    _selectionNumbers[index].Visibility = System.Windows.Visibility.Visible;
                    _selectionNumbers[index].Text = (i + 1).ToString(); // 1, 2, 3, 4...
                    
                    System.Diagnostics.Debug.WriteLine($"✅ Showing number {i + 1} for thumbnail index {index}");
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine($"❌ Not showing number for index {index} (Order: {i+1}) - IsSelected: {_selectedThumbnailIndices.Contains(index)}, ValidIndex: {index >= 0 && index < _selectionNumberBackgrounds.Count}");
                }
            }
        }

        private void DeleteThumbnail(int index)
        {
            if (index < 0 || index >= _thumbnailBorders.Count) return;

            // Delete immediately without confirmation dialog
            System.Diagnostics.Debug.WriteLine($"🗑️ Deleting thumbnail at index {index}");

            // Remove from selection if selected
            if (_selectedThumbnailIndices.Contains(index))
            {
                _selectedThumbnailIndices.Remove(index);
                _selectionOrder.Remove(index);
            }

            // Remove from UI
            var borderToRemove = _thumbnailBorders[index];
            CapturedImagesPanel.Children.Remove(borderToRemove);
            
            // Remove from lists (delete button is inside borderContainer so it's removed automatically)
            _thumbnailBorders.RemoveAt(index);
            _thumbnailFilePaths.RemoveAt(index);
            _thumbnailBitmaps.RemoveAt(index);
            _selectionNumberBackgrounds.RemoveAt(index);
            _selectionNumbers.RemoveAt(index);

            // Update indices for remaining thumbnails
            for (int i = index; i < _thumbnailBorders.Count; i++)
            {
                // Update selection indices that are greater than the deleted index
                if (_selectedThumbnailIndices.Contains(i + 1))
                {
                    _selectedThumbnailIndices.Remove(i + 1);
                    _selectedThumbnailIndices.Add(i);
                }
            }

            // Update selection order indices
            for (int i = 0; i < _selectionOrder.Count; i++)
            {
                if (_selectionOrder[i] > index)
                {
                    _selectionOrder[i]--;
                }
            }

            // Update single selection index
            if (_selectedThumbnailIndex > index)
            {
                _selectedThumbnailIndex--;
            }
            else if (_selectedThumbnailIndex == index)
            {
                _selectedThumbnailIndex = _selectedThumbnailIndices.Count > 0 ? _selectedThumbnailIndices.First() : -1;
            }

            // Update positions and selection numbers
            UpdateThumbnailPositions();
            UpdateSelectionNumbers();

            System.Diagnostics.Debug.WriteLine($"✅ Thumbnail deleted. Remaining: {_thumbnailBorders.Count}");
        }
        
        private void RenameThumbnail(int index, System.Windows.Controls.Button renameButton)
        {
            if (index < 0 || index >= _thumbnailFilePaths.Count) return;
            
            string currentPath = _thumbnailFilePaths[index];
            if (string.IsNullOrEmpty(currentPath) || !File.Exists(currentPath))
            {
                MessageBox.Show("Cannot rename: File not saved yet.", "Rename", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            
            string currentFileName = Path.GetFileNameWithoutExtension(currentPath);
            string directory = Path.GetDirectoryName(currentPath) ?? "";
            string extension = Path.GetExtension(currentPath);
            
            // Get the thumbnail border container position
            if (index >= _thumbnailBorders.Count) return;
            
            var borderContainer = _thumbnailBorders[index];
            if (borderContainer == null) return;
            
            var thumbnailPosition = borderContainer.PointToScreen(new System.Windows.Point(0, 0));
            
            // Create a borderless popup window above the thumbnail
            var popup = new Window
            {
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = System.Windows.Media.Brushes.Transparent,
                ShowInTaskbar = false,
                Topmost = true,
                Width = 300,
                Height = 100,
                Left = thumbnailPosition.X + (borderContainer.ActualWidth / 2) - 150,  // Center above thumbnail
                Top = thumbnailPosition.Y - 110     // Above thumbnail
            };
            
            var border = new System.Windows.Controls.Border
            {
                Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(45, 45, 48)),
                BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(59, 130, 246)),
                BorderThickness = new Thickness(2),
                CornerRadius = new System.Windows.CornerRadius(8),
                Padding = new Thickness(10)
            };
            
            var stackPanel = new System.Windows.Controls.StackPanel();
            
            var textBox = new System.Windows.Controls.TextBox
            {
                Text = currentFileName,
                FontSize = 13,
                Padding = new Thickness(6),
                Margin = new Thickness(0, 0, 0, 8),
                Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(60, 60, 65)),
                Foreground = System.Windows.Media.Brushes.White,
                BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(80, 80, 85)),
                BorderThickness = new Thickness(1)
            };
            
            var buttonGrid = new System.Windows.Controls.Grid();
            buttonGrid.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            buttonGrid.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = GridLength.Auto });
            buttonGrid.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = GridLength.Auto });
            
            var okBtn = new System.Windows.Controls.Button
            {
                Content = "✓",
                Width = 50,
                Height = 35,
                Margin = new Thickness(0, 0, 8, 0),
                Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(34, 197, 94)),
                Foreground = System.Windows.Media.Brushes.White,
                BorderThickness = new Thickness(0),
                FontWeight = System.Windows.FontWeights.Bold,
                FontSize = 16,
                Cursor = System.Windows.Input.Cursors.Hand
            };
            System.Windows.Controls.Grid.SetColumn(okBtn, 1);
            
            var cancelBtn = new System.Windows.Controls.Button
            {
                Content = "✕",
                Width = 50,
                Height = 35,
                Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(220, 38, 38)),
                Foreground = System.Windows.Media.Brushes.White,
                BorderThickness = new Thickness(0),
                FontWeight = System.Windows.FontWeights.Bold,
                FontSize = 16,
                Cursor = System.Windows.Input.Cursors.Hand
            };
            System.Windows.Controls.Grid.SetColumn(cancelBtn, 2);
            
            buttonGrid.Children.Add(okBtn);
            buttonGrid.Children.Add(cancelBtn);
            
            stackPanel.Children.Add(textBox);
            stackPanel.Children.Add(buttonGrid);
            border.Child = stackPanel;
            popup.Content = border;
            
            // OK button handler
            okBtn.Click += (s, e) =>
            {
                string newFileName = textBox.Text.Trim();
                
                if (string.IsNullOrEmpty(newFileName) || newFileName == currentFileName)
                {
                    popup.Close();
                    return;
                }
                
                // Validate filename
                char[] invalidChars = Path.GetInvalidFileNameChars();
                if (newFileName.IndexOfAny(invalidChars) >= 0)
                {
                    MessageBox.Show("File name contains invalid characters.", "Rename", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                
                string newPath = Path.Combine(directory, newFileName + extension);
                
                if (File.Exists(newPath))
                {
                    MessageBox.Show("A file with that name already exists.", "Rename", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                
                try
                {
                    File.Move(currentPath, newPath);
                    _thumbnailFilePaths[index] = newPath;
                    System.Diagnostics.Debug.WriteLine($"✅ File renamed: {currentFileName} → {newFileName}");
                    popup.Close();
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Failed to rename file:\n{ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            };
            
            // Cancel button handler
            cancelBtn.Click += (s, e) =>
            {
                popup.Close();
            };
            
            // Enter key to confirm
            textBox.KeyDown += (s, e) =>
            {
                if (e.Key == System.Windows.Input.Key.Enter)
                {
                    okBtn.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                }
                else if (e.Key == System.Windows.Input.Key.Escape)
                {
                    popup.Close();
                }
            };
            
            // Focus and select text when loaded
            popup.Loaded += (s, e) =>
            {
                textBox.Focus();
                textBox.SelectAll();
            };
            
            // Don't close on deactivate - let user click buttons
            
            popup.Show();
        }

        private void UpdateThumbnailPositions()
        {
            // 공통 함수를 사용하여 썸네일 크기 계산
            var sizeInfo = CalculateThumbnailSize();
            var itemsPerRow = (int)sizeInfo.ItemsPerRow; // double을 int로 명시적 변환
            var THUMBNAIL_WIDTH = sizeInfo.ThumbnailWidth;
            var THUMBNAIL_HEIGHT = sizeInfo.ThumbnailHeight;
            var SPACING = sizeInfo.Spacing;
            var padding = sizeInfo.Padding;
            
            // Calculate available canvas dimensions based on actual window size
            var currentWindowWidth = this.ActualWidth;
            var availableWidth = currentWindowWidth - (padding * 2); // padding 값과 일치
            var availableHeight = Math.Max(CapturedImagesPanel.ActualHeight - 50, 400);
            
            // Count thumbnails for grid calculation
            int thumbnailCount = 0;
            for (int i = 0; i < CapturedImagesPanel.Children.Count; i++)
            {
                if (!(CapturedImagesPanel.Children[i] is System.Windows.Shapes.Rectangle))
                {
                    thumbnailCount++;
                }
            }
            
            var startY = 25.0; // 위쪽 여백
            var startX = 25; // 왼쪽 여백
            
            // CalculateThumbnailSize에서 이미 itemsPerRow가 계산되었으므로 그대로 사용
            // 중앙 정렬은 큰 창에서만 적용
            bool isMaximized = this.WindowState == System.Windows.WindowState.Maximized;
            if (isMaximized && currentWindowWidth >= 1200)
            {
                startX = (int)((availableWidth - (itemsPerRow * THUMBNAIL_WIDTH + (itemsPerRow - 1) * SPACING)) / 2);
            }
            
            // Calculate grid layout
            var rows = (int)Math.Ceiling((double)thumbnailCount / itemsPerRow);
            
            // 디버깅 로그 추가
            System.Diagnostics.Debug.WriteLine($"🔧 Layout Debug: thumbnailCount={thumbnailCount}, itemsPerRow={itemsPerRow}, rows={rows}");
            System.Diagnostics.Debug.WriteLine($"🔧 Size Debug: THUMBNAIL_WIDTH={THUMBNAIL_WIDTH}, SPACING={SPACING}, startX={startX}, startY={startY}");
            
            // Process thumbnails in 4-column grid layout (Canvas-based)
            int currentIndex = 0;
            for (int i = 0; i < CapturedImagesPanel.Children.Count; i++)
            {
                // Skip selection rectangle if present
                if (CapturedImagesPanel.Children[i] is System.Windows.Shapes.Rectangle)
                    continue;
                
                var child = CapturedImagesPanel.Children[i] as System.Windows.Controls.Border;
                if (child != null)
                {
                    // 동적 그리드 계산
                    var row = currentIndex / itemsPerRow;
                    var col = currentIndex % itemsPerRow;
                    
                    // 정확한 픽셀 위치 계산
                    var x = startX + col * (THUMBNAIL_WIDTH + SPACING);
                    var y = startY + row * (THUMBNAIL_HEIGHT + SPACING);
                    
                    // Canvas에 정확한 위치 설정
                    System.Windows.Controls.Canvas.SetLeft(child, x);
                    System.Windows.Controls.Canvas.SetTop(child, y);
                    
                    System.Diagnostics.Debug.WriteLine($"📍 Canvas Thumbnail {currentIndex}: row={row}, col={col}, x={x}, y={y}");
                    
                    // 첫 번째와 마지막 썸네일의 간격 확인
                    if (currentIndex == 0)
                    {
                        System.Diagnostics.Debug.WriteLine($"🔍 1st Thumbnail: x={x} (왼쪽 마진: {x}px)");
                    }
                    if (currentIndex == 3) // 4번째 썸네일 (0-based index)
                    {
                        var rightEdge = x + THUMBNAIL_WIDTH;
                        System.Diagnostics.Debug.WriteLine($"🔍 4th Thumbnail: x={x}, rightEdge={rightEdge}, CanvasWidth={CapturedImagesPanel.Width}");
                        System.Diagnostics.Debug.WriteLine($"🔍 오른쪽 마진: {CapturedImagesPanel.Width - rightEdge}px");
                    }
                    
                    currentIndex++;
                }
            }
            
            // Calculate required canvas dimensions based on content
            var requiredHeight = startY + rows * (THUMBNAIL_HEIGHT + SPACING) + startY; // 하단 여백을 위쪽 여백과 동일하게
            
            // 캔버스 너비 설정 - 오른쪽 잘림 방지 (왼쪽 마진과 동일한 오른쪽 마진 보장)
            var leftMargin = startX; // 왼쪽 마진
            var rightMargin = leftMargin; // 오른쪽 마진을 왼쪽 마진과 정확히 동일하게
            var contentWidth = leftMargin + itemsPerRow * THUMBNAIL_WIDTH + (itemsPerRow - 1) * SPACING + rightMargin; // 좌우 여백 포함
            var requiredWidth = Math.Max(contentWidth, availableWidth); // 내용이 창보다 크면 내용 크기, 아니면 창 크기
            
            // 디버깅 로그 추가
            System.Diagnostics.Debug.WriteLine($"🔧 Margin Debug: leftMargin={leftMargin}, rightMargin={rightMargin}, contentWidth={contentWidth}, requiredWidth={requiredWidth}");
            
            // 최소 너비 보장
            requiredWidth = Math.Max(requiredWidth, 580);
            
            // Set canvas size to fit content (allow scrolling when content exceeds viewport)
            CapturedImagesPanel.Width = requiredWidth;
            CapturedImagesPanel.Height = requiredHeight;
            
            // Update ScrollViewer to show scrollbars when needed
            if (CapturesScrollViewer != null)
            {
                // 스크롤바 설정 - 세로 스크롤은 Auto, 가로 스크롤은 필요시에만
                CapturesScrollViewer.HorizontalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Disabled; // 가로 스크롤 비활성화
                CapturesScrollViewer.VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto; // 세로 스크롤 활성화
                
                // 스크롤 설정
                CapturesScrollViewer.CanContentScroll = false;
                CapturesScrollViewer.PanningMode = System.Windows.Controls.PanningMode.VerticalOnly; // 세로 팬만 허용
                
                // ScrollViewer가 창 크기에 맞춰 확장되도록 MinWidth만 설정
                CapturesScrollViewer.MinWidth = Math.Max(requiredWidth, 500);
            }
            
            // Border 컨테이너 제거됨 - ScrollViewer만 사용
            
            System.Diagnostics.Debug.WriteLine($"📐 Canvas size: {requiredWidth}x{requiredHeight}, Rows: {rows}, Thumbnails: {thumbnailCount}");
            System.Diagnostics.Debug.WriteLine($"📏 Layout: Window={this.ActualWidth}x{this.ActualHeight}, Available={availableWidth}, StartX={startX}, ItemsPerRow={itemsPerRow}");
            System.Diagnostics.Debug.WriteLine($"🔍 ScrollViewer: Viewport={CapturesScrollViewer?.ActualWidth ?? 0}x{CapturesScrollViewer?.ActualHeight ?? 0}, Extent={CapturesScrollViewer?.ExtentWidth ?? 0}x{CapturesScrollViewer?.ExtentHeight ?? 0}");
        }

        private void CapturedImagesPanel_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            System.Diagnostics.Debug.WriteLine($"🖱️ MouseLeftButtonDown - Sender: {sender?.GetType().Name}, OriginalSource: {e.OriginalSource?.GetType().Name ?? "null"}");
            
            // Check if clicking on empty space (not on any thumbnail)
            var clickedElement = e.OriginalSource as System.Windows.DependencyObject;
            
            if (clickedElement == null)
            {
                System.Diagnostics.Debug.WriteLine("⚠️ Clicked element is null");
                return;
            }
            
            var border = FindAncestor<System.Windows.Controls.Border>(clickedElement);
            var image = FindAncestor<System.Windows.Controls.Image>(clickedElement);
            
            System.Diagnostics.Debug.WriteLine($"🔍 Found Border: {border != null}, Is in list: {(border != null && _thumbnailBorders.Contains(border))}, Found Image: {image != null}");
            
            // If clicking on a thumbnail (Border or Image inside it), don't start range selection
            if ((border != null && _thumbnailBorders.Contains(border)) || image != null)
            {
                System.Diagnostics.Debug.WriteLine("👆 Clicked on thumbnail - skipping range selection, allowing thumbnail drag");
                // Don't handle the event - let it bubble to thumbnail's handler for drag
                return;
            }
            
            // Clicking on empty space - start range selection
            System.Diagnostics.Debug.WriteLine("🎯 Starting range selection on empty space");
            
            // Remove any existing selection rectangle first
            if (_selectionRectangle != null)
            {
                CapturedImagesPanel.Children.Remove(_selectionRectangle);
                _selectionRectangle = null;
            }
            
            if (System.Windows.Input.Keyboard.Modifiers != System.Windows.Input.ModifierKeys.Control)
            {
                ClearAllSelections();
            }
            
            _isRangeSelecting = true;
            // Get position relative to Canvas (content of ScrollViewer)
            _rangeSelectionStart = e.GetPosition(CapturedImagesPanel);
            
            // Capture mouse on the ScrollViewer
            var scrollViewer = sender as System.Windows.Controls.ScrollViewer;
            if (scrollViewer != null)
            {
                scrollViewer.CaptureMouse();
                System.Diagnostics.Debug.WriteLine($"🎯 Mouse captured on ScrollViewer, start position: {_rangeSelectionStart}");
            }
            else
            {
                System.Diagnostics.Debug.WriteLine("⚠️ Sender is not a ScrollViewer!");
            }
            
            // Create selection rectangle
            CreateSelectionRectangle();
            
            e.Handled = true; // Prevent further processing for range selection
        }

        private void CapturedImagesPanel_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (_isRangeSelecting && e.LeftButton == System.Windows.Input.MouseButtonState.Pressed)
            {
                var currentTime = DateTime.Now;
                var currentPosition = e.GetPosition(CapturedImagesPanel);
                
                // Always update the visual selection rectangle quickly for smooth feedback
                if ((currentTime - _lastUpdateTime).TotalMilliseconds >= UPDATE_THROTTLE_MS)
                {
                    UpdateSelectionRectangle(_rangeSelectionStart, currentPosition);
                    _lastUpdateTime = currentTime;
                }
                
                // Update actual selection state less frequently to reduce CPU load
                if ((currentTime - _lastSelectionUpdateTime).TotalMilliseconds >= SELECTION_UPDATE_THROTTLE_MS)
                {
                    UpdateRangeSelection(_rangeSelectionStart, currentPosition);
                    _lastSelectionUpdateTime = currentTime;
                }
            }
        }

        private void CapturedImagesPanel_MouseLeftButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (_isRangeSelecting)
            {
                _isRangeSelecting = false;
                
                // Do final selection update to ensure accuracy
                var currentPosition = e.GetPosition(CapturedImagesPanel);
                UpdateRangeSelection(_rangeSelectionStart, currentPosition);
                
                // Release mouse capture on ScrollViewer if needed
                if (CapturesScrollViewer != null && CapturesScrollViewer.IsMouseCaptured)
                {
                    CapturesScrollViewer.ReleaseMouseCapture();
                }
                
                RemoveSelectionRectangle();
                
                System.Diagnostics.Debug.WriteLine($"✅ Finished range selection. Selected: {_selectedThumbnailIndices.Count} items");
            }
        }

        private void CapturedImagesPanel_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
        {
            // Don't cancel range selection on mouse leave - let user continue outside panel
        }

        private void CreateSelectionRectangle()
        {
            // Remove existing selection rectangle if any
            if (_selectionRectangle != null)
            {
                CapturedImagesPanel.Children.Remove(_selectionRectangle);
                _selectionRectangle = null;
            }
            
            // Create lightweight selection rectangle with frozen brushes for better performance
            var fillBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(30, 0, 123, 255));
            fillBrush.Freeze(); // Freeze for better performance
            
            var strokeBrush = System.Windows.Media.Brushes.White; // 흰색으로 변경
            
            _selectionRectangle = new System.Windows.Shapes.Rectangle
            {
                Fill = fillBrush,
                Stroke = strokeBrush,
                StrokeThickness = 1, // Thinner stroke for better performance
                StrokeDashArray = new System.Windows.Media.DoubleCollection { 1, 1 }, // 매우 촘촘한 점선
                Visibility = System.Windows.Visibility.Visible,
                IsHitTestVisible = false, // Don't block mouse events
                SnapsToDevicePixels = true // Better rendering performance
            };
            
            // Set ZIndex to ensure it's on top of thumbnails
            System.Windows.Controls.Panel.SetZIndex(_selectionRectangle, 9999);
            
            CapturedImagesPanel.Children.Add(_selectionRectangle);
        }

        private void UpdateSelectionRectangle(System.Windows.Point start, System.Windows.Point end)
        {
            if (_selectionRectangle == null) return;

            var left = Math.Min(start.X, end.X);
            var top = Math.Min(start.Y, end.Y);
            var width = Math.Abs(end.X - start.X);
            var height = Math.Abs(end.Y - start.Y);

            // Always update to show drag feedback immediately
            System.Windows.Controls.Canvas.SetLeft(_selectionRectangle, left);
            System.Windows.Controls.Canvas.SetTop(_selectionRectangle, top);
            _selectionRectangle.Width = width;
            _selectionRectangle.Height = height;
        }

        private void RemoveSelectionRectangle()
        {
            if (_selectionRectangle != null)
            {
                CapturedImagesPanel.Children.Remove(_selectionRectangle);
                _selectionRectangle = null;
            }
        }

        private void UpdateRangeSelection(System.Windows.Point start, System.Windows.Point end)
        {
            var left = Math.Min(start.X, end.X);
            var right = Math.Max(start.X, end.X);
            var top = Math.Min(start.Y, end.Y);
            var bottom = Math.Max(start.Y, end.Y);

            // Early exit only if selection area is extremely small
            if (Math.Abs(right - left) < 0.1 && Math.Abs(bottom - top) < 0.1)
                return;

            // Store initial selections if holding Ctrl
            var initialSelections = new HashSet<int>(_selectedThumbnailIndices);
            
            // Calculate new selections without clearing existing ones first
            var newSelections = new HashSet<int>();
            
            // Restore initial selections if holding Ctrl
            if (System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control)
            {
                foreach (int idx in initialSelections)
                {
                    newSelections.Add(idx);
                }
            }

            // Get accurate thumbnail dimensions from layout calculation
            var sizeInfo = CalculateThumbnailSize();
            var thumbnailWidth = sizeInfo.ThumbnailWidth;
            var thumbnailHeight = sizeInfo.ThumbnailHeight;
            
            // 선택 영역을 모든 방향으로 10픽셀 확장 (더욱 관대한 선택)
            const double SELECTION_MARGIN = 10.0;
            left -= SELECTION_MARGIN;
            right += SELECTION_MARGIN;
            top -= SELECTION_MARGIN;
            bottom += SELECTION_MARGIN;

            // Check which thumbnails are within the selection rectangle
            // Use Canvas position directly for better performance (avoid TranslatePoint)
            int count = _thumbnailBorders.Count;
            for (int i = 0; i < count; i++)
            {
                var border = _thumbnailBorders[i];
                
                // Use Canvas position directly - much faster than TranslatePoint
                var canvasLeft = System.Windows.Controls.Canvas.GetLeft(border);
                var canvasTop = System.Windows.Controls.Canvas.GetTop(border);
                
                // Skip if position is invalid
                if (double.IsNaN(canvasLeft) || double.IsNaN(canvasTop))
                    continue;
                
                // Use calculated thumbnail dimensions for accurate bounds
                var borderRight = canvasLeft + thumbnailWidth;
                var borderBottom = canvasTop + thumbnailHeight;
                
                // 매우 관대한 선택: 조금이라도 겹치면 선택
                // 선택 영역이 썸네일과 겹치는지만 확인 (최소 겹침 임계값 사용)
                bool hasOverlap = (canvasLeft < right && borderRight > left && 
                                  canvasTop < bottom && borderBottom > top);
                
                if (hasOverlap)
                {
                    // 최소한의 겹침만 확인 (1픽셀 이상)
                    var overlapLeft = Math.Max(canvasLeft, left);
                    var overlapTop = Math.Max(canvasTop, top);
                    var overlapRight = Math.Min(borderRight, right);
                    var overlapBottom = Math.Min(borderBottom, bottom);
                    
                    var overlapWidth = overlapRight - overlapLeft;
                    var overlapHeight = overlapBottom - overlapTop;
                    
                    // 1픽셀 이상만 겹쳐도 선택 (매우 관대함)
                    if (overlapWidth > 0 && overlapHeight > 0)
                {
                    newSelections.Add(i);
                    }
                }
            }

            // Only update styles if selection actually changed
            if (!newSelections.SetEquals(_selectedThumbnailIndices))
            {
                // Clear old selections using cached style - only what changed
                foreach (int idx in _selectedThumbnailIndices)
                {
                    if (!newSelections.Contains(idx) && idx >= 0 && idx < count)
                    {
                        _thumbnailBorders[idx].Style = _cachedThumbnailBorderStyle;
                    }
                }
                
                // Apply new selections using cached style - only what changed
                bool needsSelectionUpdate = false;
                foreach (int idx in newSelections)
                {
                    if (!_selectedThumbnailIndices.Contains(idx) && idx >= 0 && idx < count)
                    {
                        _thumbnailBorders[idx].Style = _cachedSelectedThumbnailBorderStyle;
                        
                        // Add to selection order if not already present
                        if (!_selectionOrder.Contains(idx))
                        {
                            _selectionOrder.Add(idx);
                        }
                        
                        needsSelectionUpdate = true;
                        
                        // Update active selection index
                        if (_selectedThumbnailIndex == -1 || idx < _selectedThumbnailIndex)
                        {
                            _selectedThumbnailIndex = idx;
                        }
                    }
                }
                
                // Update the selection set
                _selectedThumbnailIndices.Clear();
                foreach (var idx in newSelections)
                {
                    _selectedThumbnailIndices.Add(idx);
                }
                
                // Only update numbers if needed
                if (needsSelectionUpdate)
                {
                    UpdateSelectionNumbers();
                }
            }
        }

        private T? FindAncestor<T>(System.Windows.DependencyObject current) where T : System.Windows.DependencyObject
        {
            do
            {
                if (current is T)
                {
                    return (T)current;
                }
                current = System.Windows.Media.VisualTreeHelper.GetParent(current);
            }
            while (current != null);
            return null;
        }

        private void MainWindow_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (_thumbnailBorders.Count == 0) return;

            switch (e.Key)
            {
                case System.Windows.Input.Key.Left:
                    // Move to previous thumbnail (single selection mode)
                    if (System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control)
                    {
                        // Ctrl+Left: Add previous thumbnail to selection
                        if (_selectedThumbnailIndex > 0)
                        {
                            ToggleThumbnailSelection(_selectedThumbnailIndex - 1);
                        }
                    }
                    else
                    {
                        // Normal Left: Move single selection
                        if (_selectedThumbnailIndex > 0)
                        {
                            ClearAllSelections();
                            SelectThumbnail(_selectedThumbnailIndex - 1);
                        }
                        else if (_selectedThumbnailIndex == -1)
                        {
                            // Select last thumbnail if none selected
                            SelectThumbnail(_thumbnailBorders.Count - 1);
                        }
                    }
                    e.Handled = true;
                    break;

                case System.Windows.Input.Key.Right:
                    // Move to next thumbnail (single selection mode)
                    if (System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control)
                    {
                        // Ctrl+Right: Add next thumbnail to selection
                        if (_selectedThumbnailIndex >= 0 && _selectedThumbnailIndex < _thumbnailBorders.Count - 1)
                        {
                            ToggleThumbnailSelection(_selectedThumbnailIndex + 1);
                        }
                    }
                    else
                    {
                        // Normal Right: Move single selection
                        if (_selectedThumbnailIndex >= 0 && _selectedThumbnailIndex < _thumbnailBorders.Count - 1)
                        {
                            ClearAllSelections();
                            SelectThumbnail(_selectedThumbnailIndex + 1);
                        }
                        else if (_selectedThumbnailIndex == -1)
                        {
                            // Select first thumbnail if none selected
                            SelectThumbnail(0);
                        }
                    }
                    e.Handled = true;
                    break;

                case System.Windows.Input.Key.Enter:
                    // Open selected thumbnail
                    if (_selectedThumbnailIndex >= 0 && _selectedThumbnailIndex < _thumbnailBorders.Count)
                    {
                        var filePath = _thumbnailFilePaths[_selectedThumbnailIndex];
                        if (!string.IsNullOrEmpty(filePath) && File.Exists(filePath))
                        {
                            // Open the saved file directly
                            System.Diagnostics.Debug.WriteLine($"🖼️ Opening selected thumbnail file: {filePath}");
                            try
                            {
                                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                                {
                                    FileName = filePath,
                                    UseShellExecute = true
                                });
                            }
                            catch (Exception ex)
                            {
                                System.Diagnostics.Debug.WriteLine($"❌ Failed to open file: {ex.Message}");
                            }
                        }
                        else
                        {
                            // Fallback: trigger double-click on the selected image
                            var selectedBorder = _thumbnailBorders[_selectedThumbnailIndex];
                            var image = selectedBorder.Child as System.Windows.Controls.Image;
                            if (image != null)
                            {
                                System.Diagnostics.Debug.WriteLine($"🖼️ Opening selected thumbnail at index {_selectedThumbnailIndex} (fallback)");
                                var mouseEvent = new System.Windows.Input.MouseButtonEventArgs(
                                    System.Windows.Input.Mouse.PrimaryDevice, 
                                    Environment.TickCount, 
                                    System.Windows.Input.MouseButton.Left)
                                {
                                    RoutedEvent = System.Windows.Controls.Image.MouseLeftButtonDownEvent,
                                    Source = image
                                };
                                image.RaiseEvent(mouseEvent);
                            }
                        }
                    }
                    e.Handled = true;
                    break;

                case System.Windows.Input.Key.Escape:
                    // Clear all selections
                    ClearAllSelections();
                    e.Handled = true;
                    break;

                case System.Windows.Input.Key.Delete:
                    // Delete selected thumbnails immediately without confirmation
                    if (_selectedThumbnailIndices.Count > 0)
                    {
                        // Delete in reverse order to maintain indices
                        var indicesToDelete = _selectedThumbnailIndices.OrderByDescending(i => i).ToList();
                        foreach (var index in indicesToDelete)
                        {
                            if (index >= 0 && index < _thumbnailBorders.Count)
                            {
                                // Remove from UI
                                var borderToRemove = _thumbnailBorders[index];
                                CapturedImagesPanel.Children.Remove(borderToRemove);

                                // Remove from lists
                                _thumbnailBorders.RemoveAt(index);
                                _thumbnailFilePaths.RemoveAt(index);
                                _thumbnailBitmaps.RemoveAt(index);
                                _selectionNumberBackgrounds.RemoveAt(index);
                                _selectionNumbers.RemoveAt(index);

                                System.Diagnostics.Debug.WriteLine($"🗑️ Deleted thumbnail at index {index}");
                            }
                        }

                        // Clear selections and update UI
                        ClearAllSelections();
                        UpdateThumbnailPositions();
                        UpdateSelectionNumbers();

                        System.Diagnostics.Debug.WriteLine($"✅ Deleted {indicesToDelete.Count} thumbnails. Remaining: {_thumbnailBorders.Count}");
                    }
                    e.Handled = true;
                    break;

                case System.Windows.Input.Key.A:
                    // Ctrl+A: Select all thumbnails
                    if (System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control)
                    {
                        SelectAllThumbnails();
                        e.Handled = true;
                    }
                    break;
            }
        }

        // ScrollViewer 제거됨 - 마우스 휠 기능 불필요

        // Drag and drop event handlers for the captures area
        private void CapturesScrollViewer_DragEnter(object sender, System.Windows.DragEventArgs e)
        {
            if (e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop))
            {
                e.Effects = System.Windows.DragDropEffects.Copy;
            }
            else
            {
                e.Effects = System.Windows.DragDropEffects.None;
            }
        }

        private void CapturesScrollViewer_DragOver(object sender, System.Windows.DragEventArgs e)
        {
            if (e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop))
            {
                e.Effects = System.Windows.DragDropEffects.Copy;
            }
            else
            {
                e.Effects = System.Windows.DragDropEffects.None;
            }
        }

        private void CapturesScrollViewer_Drop(object sender, System.Windows.DragEventArgs e)
        {
            if (e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop))
            {
                string[] files = (string[])e.Data.GetData(System.Windows.DataFormats.FileDrop);
                
                foreach (string file in files)
                {
                    if (System.IO.Path.GetExtension(file).ToLower() == ".png" || 
                        System.IO.Path.GetExtension(file).ToLower() == ".jpg" || 
                        System.IO.Path.GetExtension(file).ToLower() == ".jpeg")
                    {
                        try
                        {
                            var bitmap = new System.Drawing.Bitmap(file);
                            ShowCapturedImage(bitmap, file);
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"❌ Error loading dropped image: {ex.Message}");
                        }
                    }
                }
            }
        }

        // Helper method to find the horizontal scrollbar
        private System.Windows.Controls.Primitives.ScrollBar? FindScrollBar(System.Windows.Controls.ScrollViewer scrollViewer)
        {
            for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(scrollViewer); i++)
            {
                var child = System.Windows.Media.VisualTreeHelper.GetChild(scrollViewer, i);
                if (child is System.Windows.Controls.Primitives.ScrollBar scrollBar && scrollBar.Orientation == System.Windows.Controls.Orientation.Horizontal)
                {
                    return scrollBar;
                }
            }
            return null;
        }

        // Handle scrollbar button clicks
        private void ScrollBar_PreviewMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            // ScrollViewer 제거됨 - 스크롤바 기능 불필요
        }

        #region Window Position Methods
        
        private void CalculateAndSetWindowPositions()
        {
            // Use EXACT same position calculation as capture (HideCaptureToolbar method)
            bool willOpenEditor = false; // ✅ 에디터는 버튼으로만 열림
            var screen = System.Windows.Forms.Screen.PrimaryScreen;
            if (screen == null) return;
            var workingArea = screen.WorkingArea;
            
            // Debug: Log window dimensions
            Console.WriteLine($"🔍 APP STARTUP - Window dimensions: Width={this.Width}, Height={this.Height}");
            Console.WriteLine($"🔍 APP STARTUP - WorkingArea: {workingArea.Width}x{workingArea.Height}");
            Console.WriteLine($"🔍 APP STARTUP - WillOpenEditor: {willOpenEditor}");
            
            // Always use editor mode position (415, 176) for main window
            // This ensures consistent positioning regardless of editor mode state
            var mainWindowWidth = 480; // Use fixed width for consistency
            var editorWindowWidth = 800; // Approximate editor window width
            var gap = 10;
            var totalWidth = mainWindowWidth + gap + editorWindowWidth;
            
            this.Left = workingArea.Left + (workingArea.Width - totalWidth) / 2 + 100;
            this.Top = workingArea.Top + (workingArea.Height - 680) / 2;
            
            // Save this position for future use
            _savedEditorModeLeft = this.Left;
            _savedEditorModeTop = this.Top;
            
            Console.WriteLine($"🔍 APP STARTUP - Fixed position (editor mode): Left={this.Left}, Top={this.Top}");
            
            Console.WriteLine($"📍 App startup position set to CAPTURE position ({this.Left}, {this.Top})");
        }
        
        private void CalculateEditorWindowPosition()
        {
            if (_editorWindow == null) return;
            
            // 연속 캡처 모드에서는 위치 계산하지 않음
            if (_isContinuousCaptureMode)
            {
                System.Diagnostics.Debug.WriteLine("🔄 Continuous mode: skipping editor window position calculation");
                return;
            }
            
            // 화면 크기 가져오기
            var screenWidth = System.Windows.SystemParameters.PrimaryScreenWidth;
            var screenHeight = System.Windows.SystemParameters.PrimaryScreenHeight;
            var primaryScreen = System.Windows.Forms.Screen.PrimaryScreen;
            if (primaryScreen == null) return;
            var workingArea = primaryScreen.WorkingArea;
            
            // EditorWindow 크기
            var editorWindowWidth = _editorWindow.Width;
            var editorWindowHeight = _editorWindow.Height;
            
            // Position windows in center of screen
            var mainWindowWidth = this.ActualWidth;
            var mainWindowHeight = this.Height;
            
            // Calculate total width needed (main window + gap + editor window)
            var gap = 10;
            var totalWidth = mainWindowWidth + gap + editorWindowWidth;
            
            // Center the main window considering editor window space
            this.Left = workingArea.Left + (workingArea.Width - totalWidth) / 2;
            this.Top = workingArea.Top + (workingArea.Height - mainWindowHeight) / 5; // Move even higher up
            
            // 편집창을 메인창 바로 옆에 배치 (10px 간격)
            _editorWindow.Left = this.Left + mainWindowWidth + gap;
            _editorWindow.Top = this.Top; // Same vertical position as main window
            
            System.Diagnostics.Debug.WriteLine($"📍 Windows positioned CENTER - Main: ({this.Left}, {this.Top}), Editor: ({_editorWindow.Left}, {_editorWindow.Top})");
            
            // 화면 밖으로 나가지 않도록 조정
            if (_editorWindow.Left + editorWindowWidth > screenWidth)
            {
                _editorWindow.Left = screenWidth - editorWindowWidth - 10;
            }
            if (_editorWindow.Top + editorWindowHeight > screenHeight)
            {
                _editorWindow.Top = screenHeight - editorWindowHeight - 10;
            }
            if (_editorWindow.Left < 0) _editorWindow.Left = 10;
            if (_editorWindow.Top < 0) _editorWindow.Top = 10;
            
            // 메인창도 화면 밖으로 나가지 않도록 조정
            if (this.Left + mainWindowWidth > screenWidth)
            {
                this.Left = screenWidth - mainWindowWidth - 10;
            }
            if (this.Top + mainWindowHeight > screenHeight)
            {
                this.Top = screenHeight - mainWindowHeight - 10;
            }
            if (this.Left < 0) this.Left = 10;
            if (this.Top < 0) this.Top = 10;
            
            // 연속 캡처 모드에서는 창을 활성화하지 않음
            if (!_isContinuousCaptureMode)
            {
                _editorWindow.Activate();
            }
        }
        
        #endregion
        
        #region Editor Window Methods
        
        // 🎨 오버로드: 특정 이미지를 에디터로 열기 (편집 버튼 클릭 시 사용)
        private void OpenEditorWindow(System.Drawing.Bitmap bitmap)
        {
            System.Diagnostics.Debug.WriteLine($"🎨 OpenEditorWindow called with specific bitmap: {bitmap.Width}x{bitmap.Height}");
            FileLogger.Log($"🎨 Opening editor for bitmap: {bitmap.Width}x{bitmap.Height}");
            
            // ✅ 기존 창이 있으면 닫기 (항상 새 창 생성)
            if (_editorWindow != null && _editorWindow.IsVisible)
            {
                _editorWindow.Close();
                _editorWindow = null;
                System.Diagnostics.Debug.WriteLine("🎨 Closed existing editor window");
            }
            
            // 1단계: 에디터 창 생성
            System.Diagnostics.Debug.WriteLine("🎨 Step 1: Creating editor window...");
            FileLogger.Log("🎨 Step 1: Creating editor window...");
            _editorWindow = new EditorWindow(bitmap);
            _currentEditorWindow = _editorWindow; // 레이어 동기화를 위한 참조 저장
            
            // 메인창 비활성화 효과 (약간 흐리게)
            this.Opacity = 0.6;
            this.Topmost = false;  // 메인창을 일반 레이어로
            
            // Subscribe to image change events
            FileLogger.Log("🔗 Subscribing to ImageChanged event...");
            _editorWindow.ImageChanged += EditorWindow_ImageChanged;
            FileLogger.Log("✅ ImageChanged event subscribed");
            
            // Handle window close
            _editorWindow.Closed += (s, e) =>
            {
                // 메인창 다시 활성화 (불투명도 복원)
                this.Opacity = 1.0;
                this.Activate();  // 메인창 활성화
                this.Focus();
                
                if (_editorWindow != null)
                {
                    _editorWindow.ImageChanged -= EditorWindow_ImageChanged;
                    _currentEditorWindow = null; // 레이어 동기화 참조 정리
                }
                _editorWindow = null;
                
                // 편집 중인 썸네일 인덱스 리셋
                _editingThumbnailIndex = -1;
                FileLogger.Log("📝 Reset editing thumbnail index");
            };
            
            // Set position before showing
            _editorWindow.Left = this.Left + this.ActualWidth + 10; // 10px gap from main window
            _editorWindow.Top = this.Top; // Same vertical position as main window
            _editorWindow.WindowStartupLocation = WindowStartupLocation.Manual;
            
            // 에디터를 메인창의 자식 창으로 설정하여 항상 앞에 나타나도록
            _editorWindow.Owner = this;
            
            // ✅ 도구 준비 완료 이벤트 구독
            _editorWindow.ToolsReady += (isReady) =>
            {
                System.Diagnostics.Debug.WriteLine($"🎨 ToolsReady event: isReady={isReady}");
                
                if (isReady)
                {
                    // 도구가 준비되었으면 창 표시 및 자연스럽게 활성화
                    _editorWindow.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        System.Diagnostics.Debug.WriteLine("✅ Editor tools are ready, activating window");
                        
                        // 자연스러운 활성화 (Topmost 트릭 제거)
                        _editorWindow.Activate();
                        _editorWindow.Focus();
                        
                        System.Diagnostics.Debug.WriteLine("✅ Editor window activated");
                    }), System.Windows.Threading.DispatcherPriority.Loaded);
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine("❌ Editor tools NOT ready, cannot activate window");
                }
            };
            
            System.Diagnostics.Debug.WriteLine("✅ Step 1 complete: Editor window created with ToolsReady subscription");
            FileLogger.Log("✅ Step 1 complete: Editor window created with ToolsReady subscription");
            
            // 2단계: 창을 Show (도구 준비 후 활성화는 ToolsReady 이벤트에서 처리)
            System.Diagnostics.Debug.WriteLine("🎨 Step 2: Showing editor window...");
            FileLogger.Log("🎨 Step 2: Showing editor window...");
            
            _editorWindow.Show();
            
            System.Diagnostics.Debug.WriteLine("✅ Editor window shown, waiting for tools to be ready...");
            FileLogger.Log("✅ Editor window shown, waiting for tools to be ready...");
        }
        
        // ✅ OpenEditorWindow() 메서드 제거됨 - 이제 편집 버튼(🎨)으로만 에디터 열기
        
        public void RestoreEditorWindow()
        {
            // 연속 캡처 모드에서는 편집창을 복원하지 않음
            if (_isContinuousCaptureMode)
            {
                System.Diagnostics.Debug.WriteLine("🔄 Continuous mode: preventing editor window restoration");
                return;
            }
            
            // 편집 창이 숨겨져 있으면 복원
            if (_editorWindow != null && !_editorWindow.IsVisible)
            {
                _editorWindow.Show();
                _editorWindow.Activate();
                System.Diagnostics.Debug.WriteLine("🎨 Editor window restored in RestoreEditorWindow");
            }
        }
        
        // 에디터로 편집 중인 썸네일 인덱스 저장
        private int _editingThumbnailIndex = -1;
        
        private void EditorWindow_ImageChanged(System.Drawing.Bitmap updatedBitmap)
        {
            try
            {
                FileLogger.Log("📸 EditorWindow_ImageChanged called in MainWindow");
                
                // 편집 중인 썸네일 인덱스 사용
                int selectedIndex = _editingThumbnailIndex;
                
                if (selectedIndex < 0)
                {
                    FileLogger.Log($"❌ No editing thumbnail index: {selectedIndex}");
                    return;
                }
                
                if (selectedIndex >= _thumbnailBitmaps.Count)
                {
                    FileLogger.Log($"❌ Invalid index: {selectedIndex} >= {_thumbnailBitmaps.Count}");
                    return;
                }
                
                FileLogger.Log($"📸 Updating thumbnail {selectedIndex} - Bitmap size: {updatedBitmap.Width}x{updatedBitmap.Height}");
                
                // 썸네일 비트맵 업데이트
                _thumbnailBitmaps[selectedIndex]?.Dispose();
                _thumbnailBitmaps[selectedIndex] = (System.Drawing.Bitmap)updatedBitmap.Clone();
                
                FileLogger.Log($"📸 Thumbnail {selectedIndex} bitmap updated in memory");
                
                // 썸네일 UI 업데이트 (UI 스레드에서)
                Dispatcher.Invoke(() =>
                {
                    UpdateThumbnailImage(selectedIndex);
                    FileLogger.Log($"✅ Thumbnail {selectedIndex} UI updated");
                });
                
                // 파일에도 저장 (파일 경로가 있는 경우)
                if (selectedIndex < _thumbnailFilePaths.Count)
                {
                    string filePath = _thumbnailFilePaths[selectedIndex];
                    if (!string.IsNullOrEmpty(filePath) && File.Exists(filePath))
                    {
                        try
                        {
                            // 기존 파일에 편집된 이미지 저장
                            updatedBitmap.Save(filePath, ImageFormat.Png);
                            FileLogger.Log($"✅ File saved to: {filePath}");
                        }
                        catch (Exception saveEx)
                        {
                            FileLogger.Log($"❌ Failed to save file: {saveEx.Message}");
                        }
                    }
                    else
                    {
                        FileLogger.Log($"⚠️ No file path or file doesn't exist: {filePath}");
                    }
                }
                
                FileLogger.Log($"✅ EditorWindow_ImageChanged complete for thumbnail {selectedIndex}");
            }
            catch (Exception ex)
            {
                FileLogger.Log($"❌ EditorWindow_ImageChanged error: {ex.Message}\n{ex.StackTrace}");
            }
        }
        
        private void UpdateThumbnailImage(int index)
        {
            try
            {
                if (index < 0 || index >= _thumbnailBorders.Count)
                    return;
                
                var border = _thumbnailBorders[index];
                var grid = border.Child as System.Windows.Controls.Grid;
                if (grid == null)
                {
                    System.Diagnostics.Debug.WriteLine($"❌ Grid is null for index {index}");
                    return;
                }
                
                // Optimized: Find Image without LINQ
                System.Windows.Controls.Image? imageControl = null;
                foreach (var child in grid.Children)
                {
                    if (child is System.Windows.Controls.Image img)
                    {
                        imageControl = img;
                        break;
                    }
                }
                
                if (imageControl == null)
                {
                    System.Diagnostics.Debug.WriteLine($"❌ Image control not found for index {index}");
                    return;
                }
                
                // 비트맵을 BitmapImage로 변환
                var bitmap = _thumbnailBitmaps[index];
                using (var memory = new MemoryStream())
                {
                    bitmap.Save(memory, ImageFormat.Png);
                    memory.Position = 0;
                    
                    var bitmapImage = new BitmapImage();
                    bitmapImage.BeginInit();
                    bitmapImage.StreamSource = memory;
                    bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
                    bitmapImage.EndInit();
                    bitmapImage.Freeze();
                    
                    // UI 스레드에서 이미지 업데이트
                    Dispatcher.Invoke(() =>
                    {
                        imageControl.Source = bitmapImage;
                        System.Diagnostics.Debug.WriteLine($"✅ Thumbnail {index} image updated successfully");
                    });
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ UpdateThumbnailImage error: {ex.Message}");
                System.Diagnostics.Debug.WriteLine($"Stack trace: {ex.StackTrace}");
            }
        }
        
        private void CapturedImagesPanel_DragOver(object sender, System.Windows.DragEventArgs e)
        {
            // Recent Captures 영역 내부로 드래그하는 것을 막기
            e.Effects = System.Windows.DragDropEffects.None;
            e.Handled = true;
        }
        
        private void CapturedImagesPanel_Drop(object sender, System.Windows.DragEventArgs e)
        {
            // Recent Captures 영역 내부로 드롭하는 것을 막기
            e.Handled = true;
        }
        
        // ✅ EditModeCheckBox_Changed 이벤트 핸들러 제거됨 - 체크박스 자체가 제거됨
        
        #endregion

        #region New Design Event Handlers

        // Window Controls
        private void MinimizeButton_Click(object sender, RoutedEventArgs e)
        {
            this.WindowState = WindowState.Minimized;
        }

        private void MaximizeButton_Click(object sender, RoutedEventArgs e)
        {
            if (this.WindowState == WindowState.Maximized)
                this.WindowState = WindowState.Normal;
            else
                this.WindowState = WindowState.Maximized;
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }

        
        private void SettingsButton_Click(object sender, RoutedEventArgs e)
        {
            // 메인창을 활성화하여 버튼 이벤트가 제대로 처리되도록 함
            this.Activate();
            
            // Open settings window
            try
            {
                var settingsWindow = new SettingsWindow
                {
                    Owner = this
                };
                settingsWindow.Show();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ Error opening settings window: {ex.Message}");
                System.Diagnostics.Debug.WriteLine($"❌ Stack trace: {ex.StackTrace}");
                MessageBox.Show($"Failed to open settings window:\n{ex.Message}\n\nStack trace:\n{ex.StackTrace}", 
                    "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }


        private void FeedbackButton_Click(object sender, RoutedEventArgs e)
        {
            // 메인창을 활성화하여 버튼 이벤트가 제대로 처리되도록 함
            this.Activate();
            
            // Open feedback window
            try
            {
                var feedbackWindow = new FeedbackWindow
                {
                    Owner = this,
                    WindowStartupLocation = WindowStartupLocation.Manual
                };
                
                // Position feedback window to the right of main window
                var mainWindowRight = this.Left + this.Width;
                var screenWidth = SystemParameters.WorkArea.Width;
                var feedbackWidth = 600; // Feedback window width
                
                // If there's not enough space on the right, position it to the left
                if (mainWindowRight + feedbackWidth > screenWidth)
                {
                    feedbackWindow.Left = this.Left - feedbackWidth - 10; // 10px gap
                }
                else
                {
                    feedbackWindow.Left = mainWindowRight + 10; // 10px gap
                }
                
                // Position feedback window higher than main window
                var screenTop = SystemParameters.WorkArea.Top;
                var mainWindowTop = this.Top;
                var mainWindowHeight = this.Height;
                // Position feedback window above main window
                feedbackWindow.Top = mainWindowTop - 100; // 100px higher than main window
                
                feedbackWindow.Show();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"피드백 창을 열 수 없습니다: {ex.Message}", "오류", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // Capture Buttons

        // Upgrade Section
        private void LearnMoreButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "https://github.com/your-repo/screenshotdrag",
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show($"웹사이트를 열 수 없습니다: {ex.Message}", "오류", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // Capture Grid Items
        private void CaptureItem_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.Tag is string tag)
            {
                WriteDebugLog($"📸 Capture Item {tag} 클릭");
                // Handle capture item selection
                MessageBox.Show($"Capture {tag} 선택됨", "Capture Item", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        // Editor Toolbar
        // Editor functionality methods (placeholder for future implementation)
        private void UndoButton_Click(object sender, RoutedEventArgs e)
        {
            MessageBox.Show("편집 기능은 추후 구현 예정입니다.", "알림", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void ViewButton_Click(object sender, RoutedEventArgs e)
        {
            MessageBox.Show("보기 모드 기능은 추후 구현 예정입니다.", "알림", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void ShapeButton_Click(object sender, RoutedEventArgs e)
        {
            MessageBox.Show("도형 도구는 추후 구현 예정입니다.", "알림", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void PenButton_Click(object sender, RoutedEventArgs e)
        {
            MessageBox.Show("펜 도구는 추후 구현 예정입니다.", "알림", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void ShareButton_Click(object sender, RoutedEventArgs e)
        {
            MessageBox.Show("공유 기능은 추후 구현 예정입니다.", "알림", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void ColorButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is System.Windows.Shapes.Ellipse ellipse && ellipse.Tag is string colorTag)
            {
                MessageBox.Show($"색상 {colorTag} 선택 기능은 추후 구현 예정입니다.", "알림", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            MessageBox.Show("저장 기능은 추후 구현 예정입니다.", "알림", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        // Hide/Show windows for drag and drop
        private List<Window> _hiddenWindows = new List<Window>();
        
        private void HideAllWindowsForDrag()
        {
            try
            {
                System.Diagnostics.Debug.WriteLine("🙈 Hiding all windows for drag operation");
                
                _hiddenWindows.Clear();
                
                // Check if FeedbackWindow is open
                var feedbackWindow = Application.Current.Windows.OfType<ScreenshotDrag.Windows.FeedbackWindow>().FirstOrDefault(w => w.IsVisible);
                
                // Collect all visible windows and hide them (except FeedbackWindow)
                foreach (Window window in Application.Current.Windows)
                {
                    if (window.IsVisible && window != null)
                    {
                        // Skip FeedbackWindow - keep it visible and on top for drag-and-drop
                        if (window is ScreenshotDrag.Windows.FeedbackWindow)
                        {
                            window.Topmost = true;
                            System.Diagnostics.Debug.WriteLine($"💬 Keeping FeedbackWindow visible and topmost for drag-and-drop");
                            continue;
                        }
                        
                        _hiddenWindows.Add(window);
                        window.Hide();
                        System.Diagnostics.Debug.WriteLine($"🙈 Hidden window: {window.GetType().Name}");
                    }
                }
                
                // Force UI update
                System.Windows.Forms.Application.DoEvents();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Error hiding windows: {ex.Message}");
            }
        }
        
        private void ShowAllWindowsAfterDrag()
        {
            try
            {
                System.Diagnostics.Debug.WriteLine("👀 Showing all windows after drag operation");
                
                // Check if FeedbackWindow is still open
                var feedbackWindow = Application.Current.Windows.OfType<ScreenshotDrag.Windows.FeedbackWindow>().FirstOrDefault(w => w.IsVisible);
                
                // Restore all previously hidden windows
                foreach (Window window in _hiddenWindows)
                {
                    try
                    {
                        if (window != null)
                        {
                            window.Show();
                            // 창을 백그라운드로 보내기 (활성화하지 않음)
                            SendWindowToBackground(window);
                            System.Diagnostics.Debug.WriteLine($"👀 Restored window to background: {window.GetType().Name}");
                        }
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"⚠️ Error showing window {window?.GetType().Name}: {ex.Message}");
                    }
                }
                
                _hiddenWindows.Clear();
                
                // Bring FeedbackWindow to front (within our app only) after restoring other windows
                if (feedbackWindow != null)
                {
                    feedbackWindow.Topmost = false; // Reset topmost first
                    feedbackWindow.Activate(); // Bring to front within our app
                    feedbackWindow.Focus();
                    System.Diagnostics.Debug.WriteLine($"💬 FeedbackWindow brought to front within app");
                }
                
                // Force UI update
                System.Windows.Forms.Application.DoEvents();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Error showing windows: {ex.Message}");
            }
        }

        // Constants for sending window to background
        static readonly IntPtr HWND_BOTTOM = new IntPtr(1);

        private void SendWindowToBackground(Window window)
        {
            try
            {
                var hwnd = new System.Windows.Interop.WindowInteropHelper(window).Handle;
                if (hwnd != IntPtr.Zero)
                {
                    SetWindowPos(hwnd, HWND_BOTTOM, 0, 0, 0, 0, 
                        SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
                    System.Diagnostics.Debug.WriteLine($"🔙 Window sent to background: {window.GetType().Name}");
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Error sending window to background: {ex.Message}");
            }
        }


        // Show upgrade popup when Free user reaches limit
        private void ShowUpgradePopup()
        {
            try
            {
                // Exit continuous capture mode first
                if (_isContinuousCaptureMode)
                {
                    _isContinuousCaptureMode = false;
                    
                    // ✅ 에디터 모드 체크박스 제거됨
                    
                    System.Diagnostics.Debug.WriteLine("🔄 Exited continuous capture mode due to upgrade popup");
                }

                // Hide capture toolbar if visible
                if (_captureToolbar != null && _captureToolbar.IsVisible)
                {
                    _captureToolbar.Hide();
                    System.Diagnostics.Debug.WriteLine("🔧 Hidden capture toolbar due to upgrade popup");
                }

                var upgradeWindow = new UpgradeWindow();
                upgradeWindow.Owner = this;
                var dialogResult = upgradeWindow.ShowDialog();

                if (dialogResult == true && upgradeWindow.GoUpgrade)
                {
                    var settingsWindow = new SettingsWindow();
                    settingsWindow.Owner = this;
                    settingsWindow.Show();
                    System.Diagnostics.Debug.WriteLine("🚀 Upgrade modal - Settings opened");
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine("❌ Upgrade modal - User declined");
                }

                // Ensure main window is visible and activated
                this.Show();
                this.WindowState = WindowState.Normal;
                this.Activate();
                System.Diagnostics.Debug.WriteLine("🏠 Main window restored after upgrade popup");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Error showing upgrade popup: {ex.Message}");
            }
        }

        /// <summary>
        /// Refreshes the license status and updates UI elements.
        /// Called when license is activated/deactivated from Settings window.
        /// </summary>
        public void RefreshLicenseStatus()
        {
            try
            {
                // Clear license cache to force fresh read
                LicenseManager.ClearCache();
                
                // Get updated license type
                var licenseType = LicenseManager.GetLicenseType();
                System.Diagnostics.Debug.WriteLine($"🔄 License status refreshed: {licenseType}");
                
                // Update UI elements
                UpdateAppTitleStyle(licenseType);
                UpdateLicenseBadge(licenseType);
                
                // If upgraded to Pro, remove watermarks from existing images
                if (licenseType == LicenseType.Pro)
                {
                    RemoveWatermarksFromExistingImages();
                }
                
                System.Diagnostics.Debug.WriteLine($"✅ License UI updated for {licenseType} license");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to refresh license status: {ex.Message}");
            }
        }
        
        /// <summary>
        /// Removes watermarks from all existing thumbnail images when upgraded to Pro.
        /// Reloads images from saved files without watermarks.
        /// </summary>
        private void RemoveWatermarksFromExistingImages()
        {
            try
            {
                System.Diagnostics.Debug.WriteLine("🎨 Removing watermarks from existing images...");
                
                int processedCount = 0;
                int totalCount = _thumbnailFilePaths.Count;
                
                // Process each thumbnail that has a saved file
                for (int i = 0; i < _thumbnailFilePaths.Count && i < CapturedImagesPanel.Children.Count; i++)
                {
                    try
                    {
                        string filePath = _thumbnailFilePaths[i];
                        if (string.IsNullOrEmpty(filePath) || !System.IO.File.Exists(filePath))
                        {
                            System.Diagnostics.Debug.WriteLine($"⚠️ File not found for image {i + 1}: {filePath}");
                            continue;
                        }
                        
                        // Get the border container
                        var border = CapturedImagesPanel.Children[i] as System.Windows.Controls.Border;
                        if (border == null) continue;
                        
                        // Find the Image control inside
                        var image = border.Child as System.Windows.Controls.Image;
                        if (image == null) continue;
                        
                        // Load original image from file (without watermark)
                        using (var originalBitmap = new System.Drawing.Bitmap(filePath))
                        {
                            // Update stored bitmap (remove watermarked version)
                            if (i < _thumbnailBitmaps.Count && _thumbnailBitmaps[i] != null)
                            {
                                _thumbnailBitmaps[i].Dispose();
                                _thumbnailBitmaps[i] = new System.Drawing.Bitmap(originalBitmap);
                            }
                            
                            // Recreate thumbnail without watermark
                            var bitmapImage = ConvertBitmapToBitmapImage(originalBitmap);
                            image.Source = bitmapImage;
                        }
                        
                        processedCount++;
                        System.Diagnostics.Debug.WriteLine($"✨ Removed watermark from image {i + 1}/{totalCount}");
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"⚠️ Failed to process image {i}: {ex.Message}");
                    }
                }
                
                System.Diagnostics.Debug.WriteLine($"🎉 Watermark removal complete: {processedCount}/{totalCount} images processed");
                
                // Show notification
                if (processedCount > 0)
                {
                    MessageBox.Show(
                        $"Watermarks removed from {processedCount} existing images! ✨\n\n" +
                        "All your screenshots are now watermark-free.",
                        "Pro Upgrade Complete",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Error removing watermarks: {ex.Message}");
            }
        }

        /// <summary>
        /// Updates the license badge display based on license type.
        /// Free version: Shows "FREE" badge
        /// Pro version: Shows "PRO" badge with premium styling
        /// </summary>
        /// <param name="licenseType">The current license type</param>
        private void UpdateLicenseBadge(LicenseType licenseType)
        {
            try
            {
                if (LicenseStatusBadge == null || LicenseBadge == null) return;

                if (licenseType == LicenseType.Pro)
                {
                    // Pro version: Premium styling
                    LicenseStatusBadge.Text = "PRO";
                    LicenseStatusBadge.Foreground = new System.Windows.Media.SolidColorBrush(
                        (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#FFFFFF"));
                    
                    // Premium gradient background for Pro badge
                    var proGradient = new System.Windows.Media.LinearGradientBrush
                    {
                        StartPoint = new System.Windows.Point(0, 0),
                        EndPoint = new System.Windows.Point(1, 0)
                    };
                    proGradient.GradientStops.Add(new System.Windows.Media.GradientStop(
                        (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#1E40AF"), 0));
                    proGradient.GradientStops.Add(new System.Windows.Media.GradientStop(
                        (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#3B82F6"), 1));
                    
                    LicenseBadge.Background = proGradient;
                    LicenseBadge.BorderBrush = new System.Windows.Media.SolidColorBrush(
                        (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#1E40AF"));
                    
                    // Add premium shadow effect
                    LicenseBadge.Effect = new System.Windows.Media.Effects.DropShadowEffect
                    {
                        Color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#3B82F6"),
                        ShadowDepth = 0,
                        Direction = 270,
                        BlurRadius = 4,
                        Opacity = 0.4
                    };
                }
                else
                {
                    // Free version: Standard styling
                    LicenseStatusBadge.Text = "FREE";
                    LicenseStatusBadge.Foreground = new System.Windows.Media.SolidColorBrush(
                        (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#1976D2"));
                    
                    // Standard background for Free badge
                    LicenseBadge.Background = new System.Windows.Media.SolidColorBrush(
                        (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#E3F2FD"));
                    LicenseBadge.BorderBrush = new System.Windows.Media.SolidColorBrush(
                        (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#2196F3"));
                    
                    // Remove shadow effect for Free version
                    LicenseBadge.Effect = null;
                }
                
                System.Diagnostics.Debug.WriteLine($"🏷️ License badge updated for {licenseType} license");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to update license badge: {ex.Message}");
            }
        }

        /// <summary>
        /// Updates the app title text style based on license type.
        /// Free version: Standard blue gradient
        /// Pro version: Enhanced blue gradient with premium effects
        /// </summary>
        /// <param name="licenseType">The current license type</param>
        private void UpdateAppTitleStyle(LicenseType licenseType)
        {
            try
            {
                if (AppTitleText == null) return;

                if (licenseType == LicenseType.Pro)
                {
                    // Pro version: Enhanced blue gradient with premium effects
                    var proGradient = new System.Windows.Media.LinearGradientBrush
                    {
                        StartPoint = new System.Windows.Point(0, 0),
                        EndPoint = new System.Windows.Point(1, 0)
                    };
                    
                    // Optimized gradient: More vibrant and clear for "CAP" part
                    proGradient.GradientStops.Add(new System.Windows.Media.GradientStop(
                        (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#2563EB"), 0));
                    proGradient.GradientStops.Add(new System.Windows.Media.GradientStop(
                        (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#1D4ED8"), 0.35));
                    proGradient.GradientStops.Add(new System.Windows.Media.GradientStop(
                        (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#1E40AF"), 0.7));
                    proGradient.GradientStops.Add(new System.Windows.Media.GradientStop(
                        (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#1E3A8A"), 1));

                    AppTitleText.Foreground = proGradient;
                    
                    // Enhanced shadow effect for Pro with better contrast
                    AppTitleText.Effect = new System.Windows.Media.Effects.DropShadowEffect
                    {
                        Color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#1D4ED8"),
                        ShadowDepth = 0,
                        Direction = 270,
                        BlurRadius = 8,
                        Opacity = 0.4
                    };
                    
                    // Slightly larger font for Pro
                    AppTitleText.FontSize = 26;
                    AppTitleText.FontWeight = System.Windows.FontWeights.ExtraBold;
                }
                else
                {
                    // Free version: solid neutral text color, no gradient
                    AppTitleText.Foreground = new System.Windows.Media.SolidColorBrush(
                        (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#111827"));
                    AppTitleText.FontSize = 24;
                    AppTitleText.FontWeight = System.Windows.FontWeights.Bold;
                    AppTitleText.Effect = null;
                }
                
                System.Diagnostics.Debug.WriteLine($"🎨 App title style updated for {licenseType} license");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to update app title style: {ex.Message}");
            }
        }

        // Temporary methods for compatibility

        #endregion

        #region Capture Count Display

        /// <summary>
        /// Updates the capture count display in the UI
        /// Shows current count / max limit (e.g., "3/8" for Free, "5/30" for Pro)
        /// </summary>
        private void UpdateCaptureCountDisplay()
        {
            try
            {
                // Count only actual captured images (exclude DragSelectionRectangle and other non-image elements)
                var currentCount = 0;
                foreach (var child in CapturedImagesPanel.Children)
                {
                    if (child is System.Windows.Controls.Border border && border.Child is System.Windows.Controls.Grid)
                    {
                        currentCount++;
                    }
                }
                
                var licenseType = LicenseManager.GetLicenseType();
                var maxCaptures = LicenseManager.GetMaxThumbnails();

                if (licenseType == LicenseType.Pro)
                {
                    // Pro version: Show actual limit from settings (10-150)
                    CaptureCountText.Text = $"({currentCount}/{maxCaptures})";
                    CaptureCountText.Foreground = new System.Windows.Media.SolidColorBrush(
                        (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#10B981")); // Green for Pro
                }
                else
                {
                    // Free version: Show limit
                    CaptureCountText.Text = $"({currentCount}/{maxCaptures})";
                    
                    // Change color based on usage
                    if (currentCount >= maxCaptures)
                    {
                        // Red when at limit
                        CaptureCountText.Foreground = new System.Windows.Media.SolidColorBrush(
                            (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#EF4444"));
                    }
                    else if (currentCount >= maxCaptures * 0.8) // 80% threshold
                    {
                        // Orange when approaching limit
                        CaptureCountText.Foreground = new System.Windows.Media.SolidColorBrush(
                            (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#F59E0B"));
                    }
                    else
                    {
                        // Gray when normal
                        CaptureCountText.Foreground = new System.Windows.Media.SolidColorBrush(
                            (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#6B7280"));
                    }
                }

                System.Diagnostics.Debug.WriteLine($"📊 Capture count updated: {CaptureCountText.Text} (License: {licenseType})");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Error updating capture count display: {ex.Message}");
            }
        }

        #endregion

        #region Capture Mode Implementations

        /// <summary>
        /// Starts area selection capture (existing functionality)
        /// </summary>
        private void StartAreaCapture()
        {
            System.Diagnostics.Debug.WriteLine("📐 Starting area capture");
            
            // Create SelectionOverlayWindow - screen is captured synchronously in constructor
            _currentSelectionWindow = new SelectionOverlayWindow();
            _currentSelectionWindow.IsContinuousMode = _isContinuousCaptureMode;
            _currentSelectionWindow.CaptureCompleted += OnCaptureCompleted;
            _currentSelectionWindow.CaptureCancelled += OnCaptureCancelled;
            _currentSelectionWindow.FirstClickDetected += OnFirstClickDetected;
            _currentSelectionWindow.SetToolbarBounds(GetToolbarBounds());
            
            _currentSelectionWindow.Show();
            System.Diagnostics.Debug.WriteLine($"🪟 SelectionWindow created and shown for area capture");
        }

        /// <summary>
        /// Starts full screen capture
        /// </summary>
        private void StartFullScreenCapture()
        {
            System.Diagnostics.Debug.WriteLine("🖥️ Starting full screen capture");
            
            try
            {
                // Get screen dimensions
                var screenWidth = (int)SystemParameters.VirtualScreenWidth;
                var screenHeight = (int)SystemParameters.VirtualScreenHeight;
                var screenLeft = (int)SystemParameters.VirtualScreenLeft;
                var screenTop = (int)SystemParameters.VirtualScreenTop;
                
                System.Diagnostics.Debug.WriteLine($"🖥️ Screen bounds: {screenLeft},{screenTop} - {screenWidth}x{screenHeight}");
                
                // Create bitmap for full screen capture
                var fullScreenBitmap = new System.Drawing.Bitmap(screenWidth, screenHeight, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
                
                // Capture the screen
                using (var graphics = System.Drawing.Graphics.FromImage(fullScreenBitmap))
                {
                    graphics.CopyFromScreen(
                        screenLeft,
                        screenTop,
                        0, 0,
                        new System.Drawing.Size(screenWidth, screenHeight),
                        System.Drawing.CopyPixelOperation.SourceCopy
                    );
                }
                
                System.Diagnostics.Debug.WriteLine($"📸 Full screen captured successfully: {screenWidth}x{screenHeight}");
                
                // Process the captured image (same as other capture modes)
                OnCaptureCompleted(this, fullScreenBitmap);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to capture full screen: {ex.Message}");
                MessageBox.Show($"Full screen capture failed: {ex.Message}", "Error", 
                    MessageBoxButton.OK, MessageBoxImage.Error);
                
                // Restore main window on error
                RestoreMainWindow();
            }
        }

        /// <summary>
        /// Starts window capture with mouse cursor selection
        /// </summary>
        private void StartWindowCapture()
        {
            System.Diagnostics.Debug.WriteLine("🪟 Starting window capture with mouse selection");
            
            try
            {
                // Create a transparent overlay window for window selection
                var windowSelector = new WindowSelectorOverlay();
                windowSelector.WindowSelected += OnWindowSelected;
                windowSelector.CaptureCancelled += OnWindowCaptureCancelled;
                
                windowSelector.Show();
                System.Diagnostics.Debug.WriteLine("🪟 Window selector overlay opened");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to start window selection: {ex.Message}");
                MessageBox.Show($"Failed to start window selection: {ex.Message}", "Error", 
                    MessageBoxButton.OK, MessageBoxImage.Error);
                
                // Restore main window on error
                RestoreMainWindow();
            }
        }

        /// <summary>
        /// Handles window selection from mouse click
        /// </summary>
        private void OnWindowSelected(object? sender, IntPtr windowHandle)
        {
            try
            {
                System.Diagnostics.Debug.WriteLine($"🪟 Window selected: {windowHandle}");
                
                // Get window bounds
                GetWindowRect(windowHandle, out RECT rect);
                var bounds = new System.Drawing.Rectangle(rect.Left, rect.Top, 
                    rect.Right - rect.Left, rect.Bottom - rect.Top);
                
                System.Diagnostics.Debug.WriteLine($"🪟 Window bounds: {bounds}");
                
                // Capture the selected window using PrintWindow API
                var bitmap = CaptureWindowWithPrintWindow(windowHandle, bounds);
                if (bitmap != null && !IsBlackBitmap(bitmap))
                {
                    System.Diagnostics.Debug.WriteLine("🪟 Window captured successfully with PrintWindow");
                    OnWindowCaptured(this, bitmap);
                }
                else
                {
                    // Fallback: try screen capture method
                    System.Diagnostics.Debug.WriteLine("🪟 PrintWindow failed, trying screen capture");
                    bitmap = CaptureWindowFromScreen(windowHandle, bounds);
                    if (bitmap != null)
                    {
                        System.Diagnostics.Debug.WriteLine("🪟 Window captured successfully with screen capture");
                        OnWindowCaptured(this, bitmap);
                    }
                    else
                    {
                        MessageBox.Show("Failed to capture the selected window.", "Capture Error", 
                            MessageBoxButton.OK, MessageBoxImage.Error);
                        
                        // Restore main window only if NOT in continuous capture mode
                        if (!_isContinuousCaptureMode)
                        {
                            RestoreMainWindow();
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Error processing window selection: {ex.Message}");
                MessageBox.Show($"Failed to process window selection: {ex.Message}", "Error", 
                    MessageBoxButton.OK, MessageBoxImage.Error);
                
                // Restore main window only if NOT in continuous capture mode
                if (!_isContinuousCaptureMode)
                {
                    RestoreMainWindow();
                }
            }
        }

        /// <summary>
        /// Handles window capture completion
        /// </summary>
        private void OnWindowCaptured(object? sender, Bitmap capturedBitmap)
        {
            try
            {
                System.Diagnostics.Debug.WriteLine("🪟 Window captured successfully");
                
                // Process the captured window image
                OnCaptureCompleted(this, capturedBitmap);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Error processing window capture: {ex.Message}");
                MessageBox.Show($"Failed to process window capture: {ex.Message}", "Error", 
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                // Restore main window only if NOT in continuous capture mode
                if (!_isContinuousCaptureMode)
                {
                    RestoreMainWindow();
                }
            }
        }

        /// <summary>
        /// Handles window capture cancellation
        /// </summary>
        private void OnWindowCaptureCancelled(object? sender, EventArgs e)
        {
            System.Diagnostics.Debug.WriteLine("🪟 Window capture cancelled");
            
            // Restore main window only if NOT in continuous capture mode
            if (!_isContinuousCaptureMode)
            {
                RestoreMainWindow();
            }
        }

        /// <summary>
        /// Captures a specific window using PrintWindow API
        /// </summary>
        private Bitmap? CaptureWindow(IntPtr hWnd, System.Drawing.Rectangle bounds)
        {
            try
            {
                System.Diagnostics.Debug.WriteLine($"🪟 Capturing window: {hWnd} at bounds: {bounds}");
                
                // Method 1: Try PrintWindow first (works for most windows)
                var bitmap1 = CaptureWindowWithPrintWindow(hWnd, bounds);
                if (bitmap1 != null && !IsBlackBitmap(bitmap1))
                {
                    System.Diagnostics.Debug.WriteLine("🪟 PrintWindow capture successful");
                    return bitmap1;
                }
                
                // Method 2: Try screen capture of window area
                var bitmap2 = CaptureWindowFromScreen(hWnd, bounds);
                if (bitmap2 != null && !IsBlackBitmap(bitmap2))
                {
                    System.Diagnostics.Debug.WriteLine("🪟 Screen capture successful");
                    return bitmap2;
                }
                
                // Method 3: Try alternative PrintWindow with different flags
                var bitmap3 = CaptureWindowWithPrintWindowFlags(hWnd, bounds);
                if (bitmap3 != null && !IsBlackBitmap(bitmap3))
                {
                    System.Diagnostics.Debug.WriteLine("🪟 PrintWindow with flags successful");
                    return bitmap3;
                }
                
                System.Diagnostics.Debug.WriteLine("⚠️ All capture methods failed");
                return null;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ CaptureWindow error: {ex.Message}");
                return null;
            }
        }

        private Bitmap? CaptureWindowWithPrintWindow(IntPtr hWnd, System.Drawing.Rectangle bounds)
        {
            try
            {
                var bitmap = new Bitmap(bounds.Width, bounds.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
                var hdc = GetDC(hWnd);
                var memdc = CreateCompatibleDC(hdc);
                var hBitmap = CreateCompatibleBitmap(hdc, bounds.Width, bounds.Height);
                var oldBitmap = SelectObject(memdc, hBitmap);
                
                // Print the window content
                bool success = PrintWindow(hWnd, memdc, 0);
                
                if (success)
                {
                    using (var graphics = Graphics.FromImage(bitmap))
                    {
                        var hdcBitmap = graphics.GetHdc();
                        BitBlt(hdcBitmap, 0, 0, bounds.Width, bounds.Height, memdc, 0, 0, 0x00CC0020);
                        graphics.ReleaseHdc(hdcBitmap);
                    }
                }
                
                // Cleanup
                SelectObject(memdc, oldBitmap);
                DeleteObject(hBitmap);
                DeleteDC(memdc);
                ReleaseDC(hWnd, hdc);
                
                return success ? bitmap : null;
            }
            catch
            {
                return null;
            }
        }

        private Bitmap? CaptureWindowFromScreen(IntPtr hWnd, System.Drawing.Rectangle bounds)
        {
            try
            {
                // Capture the screen area where the window is located
                var bitmap = new Bitmap(bounds.Width, bounds.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
                using (var graphics = Graphics.FromImage(bitmap))
                {
                    graphics.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, new System.Drawing.Size(bounds.Width, bounds.Height));
                }
                return bitmap;
            }
            catch
            {
                return null;
            }
        }

        private Bitmap? CaptureWindowWithPrintWindowFlags(IntPtr hWnd, System.Drawing.Rectangle bounds)
        {
            try
            {
                var bitmap = new Bitmap(bounds.Width, bounds.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
                var hdc = GetDC(hWnd);
                var memdc = CreateCompatibleDC(hdc);
                var hBitmap = CreateCompatibleBitmap(hdc, bounds.Width, bounds.Height);
                var oldBitmap = SelectObject(memdc, hBitmap);
                
                // Try PrintWindow with different flags
                bool success = PrintWindow(hWnd, memdc, 2); // PW_RENDERFULLCONTENT = 2
                
                if (success)
                {
                    using (var graphics = Graphics.FromImage(bitmap))
                    {
                        var hdcBitmap = graphics.GetHdc();
                        BitBlt(hdcBitmap, 0, 0, bounds.Width, bounds.Height, memdc, 0, 0, 0x00CC0020);
                        graphics.ReleaseHdc(hdcBitmap);
                    }
                }
                
                // Cleanup
                SelectObject(memdc, oldBitmap);
                DeleteObject(hBitmap);
                DeleteDC(memdc);
                ReleaseDC(hWnd, hdc);
                
                return success ? bitmap : null;
            }
            catch
            {
                return null;
            }
        }

        private bool IsBlackBitmap(Bitmap bitmap)
        {
            try
            {
                // Check if the bitmap is mostly black (indicating a failed capture)
                var sampleSize = Math.Min(100, Math.Min(bitmap.Width, bitmap.Height));
                var stepX = Math.Max(1, bitmap.Width / sampleSize);
                var stepY = Math.Max(1, bitmap.Height / sampleSize);
                
                int blackPixels = 0;
                int totalPixels = 0;
                
                for (int y = 0; y < bitmap.Height; y += stepY)
                {
                    for (int x = 0; x < bitmap.Width; x += stepX)
                    {
                        var pixel = bitmap.GetPixel(x, y);
                        totalPixels++;
                        
                        // Consider a pixel "black" if all RGB values are very low
                        if (pixel.R < 10 && pixel.G < 10 && pixel.B < 10)
                        {
                            blackPixels++;
                        }
                    }
                }
                
                // If more than 90% of pixels are black, consider it a failed capture
                var blackRatio = (double)blackPixels / totalPixels;
                System.Diagnostics.Debug.WriteLine($"🪟 Black pixel ratio: {blackRatio:P2}");
                return blackRatio > 0.9;
            }
            catch
            {
                return true; // If we can't check, assume it's bad
            }
        }

        /// <summary>
        /// Restores the main window after capture completion or error
        /// </summary>
        private void RestoreMainWindow()
        {
            try
            {
                this.ShowInTaskbar = true;
                this.Show();
                this.WindowState = WindowState.Normal;
                this.Activate();
                System.Diagnostics.Debug.WriteLine("🪟 Main window restored");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to restore main window: {ex.Message}");
            }
        }

        #endregion

        #region Capture Mode Selection

        /// <summary>
        /// Handles capture mode radio button changes
        /// </summary>
        /// <summary>
        /// Updates _currentCaptureMode based on the currently selected radio button in the main window
        /// </summary>
        private void UpdateCaptureModeFromRadioButtons()
        {
            if (AreaModeRadio?.IsChecked == true)
            {
                _currentCaptureMode = CaptureMode.Area;
            }
            else if (FullModeRadio?.IsChecked == true)
            {
                _currentCaptureMode = CaptureMode.FullScreen;
            }
            else if (WindowModeRadio?.IsChecked == true)
            {
                _currentCaptureMode = CaptureMode.Window;
            }
            
            System.Diagnostics.Debug.WriteLine($"📋 Updated capture mode from radio buttons: {_currentCaptureMode}");
        }
        
        private void CaptureMode_Changed(object sender, RoutedEventArgs e)
        {
            try
            {
                if (sender is RadioButton radioButton)
                {
                    System.Diagnostics.Debug.WriteLine($"📋 RadioButton clicked: {radioButton.Name}, IsChecked: {radioButton.IsChecked}");
                    
                    switch (radioButton.Name)
                    {
                        case "AreaModeRadio":
                            _currentCaptureMode = CaptureMode.Area;
                            System.Diagnostics.Debug.WriteLine("📋 Capture mode changed to: Area");
                            break;
                        case "FullModeRadio":
                            _currentCaptureMode = CaptureMode.FullScreen;
                            System.Diagnostics.Debug.WriteLine("📋 Capture mode changed to: FullScreen");
                            break;
                        case "WindowModeRadio":
                            _currentCaptureMode = CaptureMode.Window;
                            System.Diagnostics.Debug.WriteLine("📋 Capture mode changed to: Window");
                            break;
                        default:
                            System.Diagnostics.Debug.WriteLine($"⚠️ Unknown radio button name: {radioButton.Name}");
                            break;
                    }
                    
                    System.Diagnostics.Debug.WriteLine($"📋 Current capture mode is now: {_currentCaptureMode} ({(int)_currentCaptureMode})");
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine("⚠️ CaptureMode_Changed called with non-RadioButton sender");
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Error in CaptureMode_Changed: {ex.Message}");
            }
        }

        #endregion
    }
}


