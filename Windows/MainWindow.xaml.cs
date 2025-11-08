using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using ScreenshotDrag.Utils;
using Path = System.IO.Path;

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
        
        // Thumbnail count when multi-capture mode started (to preserve existing thumbnails on cancel)
        private int _thumbnailCountWhenMultiCaptureStarted = 0;
        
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
        
        // Cancellation token source for SelectTextInTargetWindow to cancel previous operations
        private System.Threading.CancellationTokenSource? _selectTextCancellationTokenSource = null;
        
        // Cached main window handle for performance (avoid repeated WindowInteropHelper creation)
        private IntPtr? _cachedMainWindowHandle = null;
        
        /// <summary>
        /// Gets the main window handle with caching for performance optimization
        /// </summary>
        private IntPtr GetMainWindowHandle()
        {
            if (_cachedMainWindowHandle == null || _cachedMainWindowHandle.Value == IntPtr.Zero)
            {
                _cachedMainWindowHandle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            }
            return _cachedMainWindowHandle.Value;
        }
        
        // Thumbnail selection (pre-allocate for 8 items to reduce reallocations)
        private int _selectedThumbnailIndex = -1;
        private readonly List<System.Windows.Controls.Border> _thumbnailBorders = new List<System.Windows.Controls.Border>(8);
        private readonly List<string> _thumbnailFilePaths = new List<string>(8);
        private readonly List<System.Drawing.Bitmap?> _thumbnailBitmaps = new List<System.Drawing.Bitmap?>(8); // ★ nullable로 변경 (메모리 최적화를 위해 null 저장)
        private readonly HashSet<int> _selectedThumbnailIndices = new HashSet<int>();
        
        // ✅ UI 가상화를 위한 데이터 모델 (향후 ItemsControl ItemsSource 바인딩용)
        // 현재는 Canvas 기반이므로 사용하지 않지만, 가상화 전환 시 필요
        public class ThumbnailItem
        {
            public int Index { get; set; }
            public string FilePath { get; set; } = string.Empty;
            public System.Windows.Media.ImageSource? ThumbnailSource { get; set; }
        }
        
        // Selection number display controls
        private readonly List<System.Windows.FrameworkElement> _selectionNumberBackgrounds = new List<System.Windows.FrameworkElement>(8);
        private readonly List<System.Windows.Controls.TextBlock> _selectionNumbers = new List<System.Windows.Controls.TextBlock>(8);
        
        // Thumbnail action buttons (outside border)
        private readonly List<System.Windows.Controls.Button> _thumbnailEditButtons = new List<System.Windows.Controls.Button>(8);
        private readonly List<System.Windows.Controls.Button> _thumbnailDeleteButtons = new List<System.Windows.Controls.Button>(8);
        
        // 타이머 관리: 썸네일 호버 지연 표시/숨김을 위한 딕셔너리
        private readonly Dictionary<int, System.Windows.Threading.DispatcherTimer> _thumbnailHoverShowTimers = new Dictionary<int, System.Windows.Threading.DispatcherTimer>(); // 호버 버튼 표시 타이머
        private readonly Dictionary<int, System.Windows.Threading.DispatcherTimer> _thumbnailHoverHideTimers = new Dictionary<int, System.Windows.Threading.DispatcherTimer>(); // 호버 버튼 숨김 타이머
        private const int HOVER_SHOW_DELAY_MS = 200; // 호버 후 200ms 후에 표시
        private const int HOVER_HIDE_DELAY_MS = 50; // 마우스 벗어난 후 50ms 후에 숨김
        
        // Track selection order (click order)
        private readonly List<int> _selectionOrder = new List<int>(8);
        
        // Range selection
        private bool _isRangeSelecting = false;
        private System.Windows.Point _rangeSelectionStart;
        
        // 드래그 상태 추적 (전역): 드래그 중일 때 호버 기능 비활성화
        private bool _isDraggingThumbnail = false;
        private System.Windows.Shapes.Rectangle? _selectionRectangle;
        
        // Performance optimization for drag operations
        private DateTime _lastUpdateTime = DateTime.MinValue;
        private DateTime _lastSelectionUpdateTime = DateTime.MinValue;
        private const int UPDATE_THROTTLE_MS = 8; // ~120 FPS - smoother performance
        private const int SELECTION_UPDATE_THROTTLE_MS = 16; // Update selection more frequently for better responsiveness
        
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
        
        // Cached brushes and thickness for performance optimization (reuse instead of creating new instances)
        private static readonly System.Windows.Media.SolidColorBrush _cachedBlueBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(255, 59, 130, 246));
        private static readonly System.Windows.Media.SolidColorBrush _cachedBlueOverlayBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(30, 59, 130, 246));
        private static readonly System.Windows.Thickness _cachedThickness4 = new System.Windows.Thickness(4);
        private static readonly System.Windows.Thickness _cachedThickness1 = new System.Windows.Thickness(1);
        
        // Track temporary files for cleanup
        private readonly List<string> _tempFilesToCleanup = new List<string>();
        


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
            
            // Set window title with version from assembly
            SetWindowTitleWithVersion();
            
            // Set window position immediately after InitializeComponent
            this.WindowStartupLocation = WindowStartupLocation.Manual;
            SetWindowPositionImmediate();
            
            // Ensure window shows in taskbar
            this.ShowInTaskbar = true;
            
            // 최초 실행 시 최상단에 표시 (1초 후 일반 창으로 전환)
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
            this.PreviewMouseLeftButtonDown += MainWindow_PreviewMouseLeftButtonDown;
            
            // 최소화 버튼을 누르면 트레이로 최소화
            this.StateChanged += MainWindow_StateChanged;
            
            // 창 활성화 시 편집창과 레이어 동기화
            this.Activated += MainWindow_Activated;
            
            // 창이 비활성화되면 Topmost 해제하여 다른 창 뒤로 이동
            this.Deactivated += MainWindow_Deactivated;
            
            // Check license status on startup
            var licenseType = LicenseManager.GetLicenseType();
            System.Diagnostics.Debug.WriteLine($"🚀 App started with license: {licenseType}");
            
            // ✅ 메모리 최적화: 창 로드 완료 후 GC 강제 실행
            this.Loaded += (s, e) =>
            {
                // ✅ 앱 시작 시 고아 파일(Orphaned files) 정리 (1초 후 백그라운드에서 실행)
                System.Threading.Tasks.Task.Delay(1000).ContinueWith(_ =>
                {
                    CleanupOrphanedCacheFiles();
                });
                
                System.Threading.Tasks.Task.Delay(2000).ContinueWith(_ =>
                {
                    System.Diagnostics.Debug.WriteLine("🧹 Performing initial memory cleanup...");
                    GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized, false);
                    GC.WaitForPendingFinalizers();
                    GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized, false);
                    
                    var memoryAfter = GC.GetTotalMemory(false) / 1024 / 1024;
                    System.Diagnostics.Debug.WriteLine($"✅ Initial memory cleanup completed: ~{memoryAfter}MB");
                });
            };
            
            // ✅ 주기적 메모리 정리 (30초마다, 썸네일이 없을 때만)
            var memoryCleanupTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = System.TimeSpan.FromSeconds(30)
            };
            memoryCleanupTimer.Tick += (s, e) =>
            {
                // 썸네일이 없고 메모리 사용량이 높을 때만 정리
                if (_thumbnailBorders.Count == 0)
                {
                    var memoryBefore = GC.GetTotalMemory(false) / 1024 / 1024;
                    if (memoryBefore > 100)
                    {
                        System.Diagnostics.Debug.WriteLine($"🧹 Periodic memory cleanup: {memoryBefore}MB → ...");
                        GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized, false);
                        GC.WaitForPendingFinalizers();
                        GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized, false);
                        
                        var memoryAfter = GC.GetTotalMemory(false) / 1024 / 1024;
                        System.Diagnostics.Debug.WriteLine($"✅ Memory cleanup: {memoryBefore}MB → {memoryAfter}MB");
                    }
                }
            };
            memoryCleanupTimer.Start();
            
            // Update app title style based on license
            UpdateAppTitleStyle(licenseType);
            
            // Update license badge
            UpdateLicenseBadge(licenseType);
            
            // Update beta button visibility
            UpdateBetaButtonVisibility(licenseType);
            
            // Initialize capture count display
            UpdateCaptureCountDisplay();
            
            // 썸네일이 없으면 초기 창 크기를 작게 설정 (캡처 모드 박스까지만 보이도록)
            if (_thumbnailBorders.Count == 0)
            {
                this.Height = 300; // 캡처 버튼 + 캡처 모드 박스 높이 + 최소 여백
                ThumbnailContentArea.Visibility = System.Windows.Visibility.Collapsed;
            }
            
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
            
            // Performance optimizations for smooth mouse interaction
            RenderOptions.SetBitmapScalingMode(CapturedImagesPanel, BitmapScalingMode.LowQuality);
            RenderOptions.SetEdgeMode(CapturedImagesPanel, EdgeMode.Aliased);
            RenderOptions.SetCachingHint(CapturedImagesPanel, CachingHint.Cache);
            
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
                System.Diagnostics.Debug.WriteLine($"📍 Window position set in SourceInitialized: Left={this.Left}, Top={this.Top}");
            };
            
            // Pre-warm JIT for SelectionOverlayWindow to avoid first-capture lag
            this.Loaded += (s, e) =>
            {
                // Set window position again when loaded (to ensure it's applied)
                CalculateAndSetWindowPositions();
                System.Diagnostics.Debug.WriteLine($"📍 Window position set in Loaded event: Left={this.Left}, Top={this.Top}");
                
                // Also set position after content is rendered (most reliable)
                this.ContentRendered += (s2, e2) =>
                {
                    CalculateAndSetWindowPositions();
                    System.Diagnostics.Debug.WriteLine($"📍 Window position set in ContentRendered event: Left={this.Left}, Top={this.Top}");
                    
                    // Force position again after a short delay to override Windows restoring position
                    System.Threading.Tasks.Task.Delay(100).ContinueWith(_ =>
                    {
                        this.Dispatcher.Invoke(() =>
                        {
                            CalculateAndSetWindowPositions();
                            var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                            if (hwnd != IntPtr.Zero)
                            {
                                var screen = System.Windows.Forms.Screen.PrimaryScreen;
                                if (screen != null)
                                {
                                    var workingArea = screen.WorkingArea;
                                    const int leftMargin = 50;
                                    const int topMargin = 100;
                                    const uint SWP_NOSIZE = 0x0001;
                                    const uint SWP_NOZORDER = 0x0004;
                                    SetWindowPos(hwnd, IntPtr.Zero, workingArea.Left + leftMargin, workingArea.Top + topMargin, 0, 0, SWP_NOSIZE | SWP_NOZORDER);
                                    System.Diagnostics.Debug.WriteLine($"📍 SetWindowPos API called after delay: Left={workingArea.Left + leftMargin}, Top={workingArea.Top + topMargin}");
                                }
                            }
                        });
                    });
                };
                
                // Register hotkeys after window is fully loaded
                RegisterGlobalHotkey();
                
                // Show drag area hint if no thumbnails are present
                var dragAreaHint = CapturedImagesPanel.FindName("DragAreaHint") as System.Windows.Controls.TextBlock;
                if (dragAreaHint != null && CapturedImagesPanel.Children.Count == 0)
                {
                    dragAreaHint.Visibility = System.Windows.Visibility.Visible;
                }
                
                System.Threading.Tasks.Task.Run(() =>
                {
                    // Force JIT compilation in background
                    var warmup = new SelectionOverlayWindow();
                    Dispatcher.Invoke(() => warmup.Close());
                });
                
                // Windows 시작 시 설정 확인: StartWithWindows와 MinimizeToTray가 모두 체크되어 있으면
                // 메인창을 트레이에만 표시 (작업 표시줄에는 표시하지 않음)
                CheckStartupSettingsAndHideIfNeeded();
            };
        }
        
        private void CheckStartupSettingsAndHideIfNeeded()
        {
            try
            {
                // 설정 로드 (SettingsWindow와 동일한 방식)
                bool startWithWindows = true;
                bool minimizeToTray = true;
                
                // ★ Registry 작업을 try-catch로 감싸기
                try
                {
                    using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Utils.Constants.REGISTRY_KEY))
                    {
                        if (key != null)
                        {
                            try
                            {
                                var startWithWindowsValue = key.GetValue(Utils.Constants.REGISTRY_VALUE_START_WITH_WINDOWS);
                                if (startWithWindowsValue != null)
                                {
                                    startWithWindows = (bool)startWithWindowsValue;
                                }
                            }
                            catch (Exception regEx)
                            {
                                System.Diagnostics.Debug.WriteLine($"❌ Registry 읽기 실패 (StartWithWindows): {regEx.Message}");
                            }
                            
                            try
                            {
                                var minimizeToTrayValue = key.GetValue(Utils.Constants.REGISTRY_VALUE_MINIMIZE_TO_TRAY);
                                if (minimizeToTrayValue != null)
                                {
                                    if (minimizeToTrayValue is int intValue)
                                    {
                                        minimizeToTray = intValue != 0;
                                    }
                                    else if (minimizeToTrayValue is bool boolValue)
                                    {
                                        minimizeToTray = boolValue;
                                    }
                                    else
                                    {
                                        minimizeToTray = (bool)minimizeToTrayValue;
                                    }
                                }
                            }
                            catch (Exception regEx)
                            {
                                System.Diagnostics.Debug.WriteLine($"❌ Registry 읽기 실패 (MinimizeToTray): {regEx.Message}");
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"❌ Registry 접근 실패: {ex.Message}");
                    // 기본값 사용 (startWithWindows = true, minimizeToTray = true)
                }
                
                // Windows 시작 시 자동 시작되고, 트레이로 최소화 설정이 켜져 있으면
                // 메인창을 숨기고 작업 표시줄에서도 숨김 (트레이에만 표시)
                if (startWithWindows && minimizeToTray)
                {
                    // 이미 숨겨져 있지 않은 경우에만 숨기기 (중복 방지)
                    if (this.Visibility == System.Windows.Visibility.Visible && this.ShowInTaskbar)
                    {
                        System.Diagnostics.Debug.WriteLine("🚀 Windows startup detected - hiding main window to tray only");
                        this.Hide();
                        this.ShowInTaskbar = false;
                        this.WindowState = System.Windows.WindowState.Minimized;
                        
                        // ✅ 메모리 최적화: 시작 시 트레이로 이동한 경우 최적화
                        System.Threading.Tasks.Task.Delay(1000).ContinueWith(_ =>
                        {
                            this.Dispatcher.Invoke(() => OptimizeMemoryForTrayMode());
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Error checking startup settings in MainWindow: {ex.Message}");
            }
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

        private void MainWindow_PreviewMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            // Bring window to front when clicked (Preview event fires first, before WS_EX_NOACTIVATE blocks)
            try
            {
                var mainHwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                if (mainHwnd != IntPtr.Zero)
                {
                    // WS_EX_NOACTIVATE 모드가 활성화되어 있다면 먼저 해제 (창이 클릭되었을 때 활성화되도록)
                    IntPtr currentStyle = GetWindowLong(mainHwnd, GWL_EXSTYLE);
                    bool wasNoActivate = (currentStyle.ToInt64() & WS_EX_NOACTIVATE) != 0;
                    
                    if (wasNoActivate)
                    {
                        // WS_EX_NOACTIVATE 모드 해제
                        DisableNoActivateMode();
                        System.Diagnostics.Debug.WriteLine("✅ Disabled WS_EX_NOACTIVATE mode on mouse click (Preview)");
                    }
                        
                    var foregroundHwnd = GetForegroundWindow();
                    if (foregroundHwnd != mainHwnd || wasNoActivate)
                    {
                        // Bring to front with thread input attachment
                        uint processId = 0;
                        uint foregroundThreadId = GetWindowThreadProcessId(foregroundHwnd, out processId);
                        uint currentThreadId = GetCurrentThreadId();
                        bool attached = false;
                        
                        if (foregroundThreadId != currentThreadId)
                        {
                            attached = AttachThreadInput(foregroundThreadId, currentThreadId, true);
                        }
                        
                        try
                        {
                            SetForegroundWindow(mainHwnd);
                            this.Activate();
                            this.Focus();
                            // 정상적인 창 동작 유지 (Topmost 사용 안 함)
                        }
                        finally
                        {
                            if (attached)
                            {
                                AttachThreadInput(foregroundThreadId, currentThreadId, false);
                            }
                        }
                        
                        System.Diagnostics.Debug.WriteLine("✅ Main window brought to front on click (Preview)");
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to bring window to front: {ex.Message}");
            }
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
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint ProcessId);
        
        [DllImport("user32.dll")]
        private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
        
        [DllImport("user32.dll")]
        private static extern uint SendInput(uint nInputs, [MarshalAs(UnmanagedType.LPArray), In] INPUT[] pInputs, int cbSize);
        
        [DllImport("user32.dll")]
        private static extern IntPtr GetFocus();
        
        [DllImport("user32.dll")]
        private static extern IntPtr GetActiveWindow();
        
        [DllImport("user32.dll")]
        private static extern int SendMessage(IntPtr hWnd, uint Msg, IntPtr wParam, System.Text.StringBuilder lParam);
        
        [DllImport("user32.dll")]
        private static extern int SendMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
        
        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
        
        private const uint WM_GETTEXT = 0x000D;
        private const uint WM_GETTEXTLENGTH = 0x000E;
        private const uint WM_KEYDOWN = 0x0100;
        private const uint WM_KEYUP = 0x0101;
        private const uint WM_CHAR = 0x0102;
        private const uint EM_SETSEL = 0x00B1;
        private const uint EM_SELECTALL = 0x00B3;
        private const uint VK_CONTROL_MSG = 0x11;
        private const uint VK_A_MSG = 0x41;
        
        private struct INPUT
        {
            public uint type;
            public INPUTUNION union;
        }
        
        [StructLayout(LayoutKind.Explicit)]
        private struct INPUTUNION
        {
            [FieldOffset(0)]
            public KEYBDINPUT ki;
        }
        
        private struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }
        
        private const uint INPUT_KEYBOARD = 1;
        private const uint KEYEVENTF_KEYUP = 0x0002;
        private const ushort VK_CONTROL = 0x11;
        private const ushort VK_A = 0x41;
        private const ushort VK_TAB = 0x09;
        private const ushort VK_RETURN = 0x0D;
        
        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();
        
        // Win32 API for WS_EX_NOACTIVATE
        [DllImport("user32.dll")]
        public static extern IntPtr SetWindowLong(IntPtr hWnd, int nIndex, IntPtr dwNewLong);
        
        [DllImport("user32.dll")]
        public static extern IntPtr GetWindowLong(IntPtr hWnd, int nIndex);
        
        public const int GWL_EXSTYLE = -20;
        public const int WS_EX_NOACTIVATE = 0x08000000;
        
        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_SHOWWINDOW = 0x0040;
        
        [DllImport("dwmapi.dll")]
        private static extern int DwmFlush();
        
        [DllImport("user32.dll")]
        private static extern IntPtr GetDesktopWindow();
        
        [DllImport("user32.dll")]
        private static extern bool InvalidateRect(IntPtr hWnd, IntPtr lpRect, bool bErase);
        
        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
        
        [DllImport("user32.dll")]
        private static extern bool GetClientRect(IntPtr hWnd, out RECT lpRect);
        
        [DllImport("user32.dll")]
        private static extern bool ClientToScreen(IntPtr hWnd, ref System.Drawing.Point lpPoint);
        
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
        private const int SW_RESTORE = 9;
        
        // Force window to foreground (bypassing Windows restrictions)
        private void ForceWindowToForeground(IntPtr hWnd)
        {
            try
            {
                // Get current foreground window thread
                IntPtr foregroundWindow = GetForegroundWindow();
                uint processId = 0;
                uint foregroundThreadId = GetWindowThreadProcessId(foregroundWindow, out processId);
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
                
                // 창을 앞으로 가져오기 (Topmost 없이)
                this.Activate();
                this.Focus();
                System.Diagnostics.Debug.WriteLine("✅ Main window brought to front");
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
            // ✅ 에디터 창이 열려있으면 멀티 캡처 차단 (무시)
            if (_editorWindow != null && _editorWindow.IsVisible)
            {
                System.Diagnostics.Debug.WriteLine("⚠️ Cannot start multi capture - editor window is open");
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
            
            // Open task (match system tray menu)
            var openTask = new JumpTask
            {
                Title = "Open",
                Arguments = "--open",
                IconResourcePath = exePath,
                IconResourceIndex = 0
            };
            jumpList.JumpItems.Add(openTask);

            // New capture task (match system tray menu)
            var newCaptureTask = new JumpTask
            {
                Title = "New capture",
                Arguments = "--new-capture",
                IconResourcePath = exePath,
                IconResourceIndex = 1
            };
            jumpList.JumpItems.Add(newCaptureTask);

            jumpList.ShowFrequentCategory = false;
            jumpList.ShowRecentCategory = false;
            JumpList.SetJumpList(Application.Current, jumpList);
        }


        private void NewCaptureButton_Click(object sender, RoutedEventArgs e)
        {
            // ✅ 에디터 창이 열려있으면 캡처 차단 (무시)
            if (_editorWindow != null && _editorWindow.IsVisible)
            {
                System.Diagnostics.Debug.WriteLine("⚠️ Cannot start capture - editor window is open");
                return;
            }
            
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
            // ✅ 에디터 창이 열려있으면 멀티 캡처 차단 (무시)
            if (_editorWindow != null && _editorWindow.IsVisible)
            {
                System.Diagnostics.Debug.WriteLine("⚠️ Cannot start multi capture - editor window is open");
                return;
            }
            
            // Switch to continuous capture mode
            _isContinuousCaptureMode = true;
            // 멀티 캡쳐 모드 시작 시점의 썸네일 개수 저장 (취소 시 기존 썸네일 보존)
            _thumbnailCountWhenMultiCaptureStarted = _thumbnailBorders.Count;
            WriteDebugLog($"🔄🔄🔄 CONTINUOUS CAPTURE MODE ENABLED - Starting with {_thumbnailCountWhenMultiCaptureStarted} existing thumbnails");
            
            // ✅ 에디터 모드 체크박스 제거됨 - 편집 버튼(🎨)만 사용
            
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
            
            // Don't show toolbar yet - wait for first capture to complete
            // This prevents toolbar flickering when multi-capture button is clicked
            
            // Start continuous capture immediately - toolbar will show after first capture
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
            
            // ✅ 멀티 캡처 모드에서는 메인창을 숨겨야 하지만, 이미 숨겨져 있을 가능성이 높음
            // 메인창이 보이고 있다면 숨기기 (멀티 캡처 모드에서만)
            if (_isContinuousCaptureMode && this.IsVisible)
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
        
        // SetWindowPos flags (기존 정의 사용)
        private const uint SWP_NOZORDER = 0x0004;
        
        // WS_EX_NOACTIVATE 모드 관리
        private void EnableNoActivateMode()
        {
            try
            {
                var mainWindowHandle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                if (mainWindowHandle == IntPtr.Zero) return;
                
                // 현재 확장 스타일 가져오기
                IntPtr currentStyle = GetWindowLong(mainWindowHandle, GWL_EXSTYLE);
                
                // WS_EX_NOACTIVATE 추가 (포커스를 훔치지 않음)
                IntPtr newStyle = new IntPtr(currentStyle.ToInt64() | WS_EX_NOACTIVATE);
                SetWindowLong(mainWindowHandle, GWL_EXSTYLE, newStyle);
                
                // HWND_TOPMOST는 설정하지 않음 - Deactivated 이벤트에서 자연스럽게 한 칸만 뒤로 이동
                
                System.Diagnostics.Debug.WriteLine("✅ Enabled WS_EX_NOACTIVATE mode - 포커스를 훔치지 않습니다 (HWND_TOPMOST 없이 일반 창처럼 동작)");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ Failed to enable WS_EX_NOACTIVATE mode: {ex.Message}");
            }
        }
        
        private void DisableNoActivateMode()
        {
            try
            {
                var mainWindowHandle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                if (mainWindowHandle == IntPtr.Zero) return;
                
                // 현재 확장 스타일 가져오기
                IntPtr currentStyle = GetWindowLong(mainWindowHandle, GWL_EXSTYLE);
                
                // WS_EX_NOACTIVATE 제거
                IntPtr newStyle = new IntPtr(currentStyle.ToInt64() & ~WS_EX_NOACTIVATE);
                SetWindowLong(mainWindowHandle, GWL_EXSTYLE, newStyle);
                
                // HWND_NOTOPMOST로 변경 (일반 창으로 복구)
                SetWindowPos(mainWindowHandle, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
                
                System.Diagnostics.Debug.WriteLine("✅ Disabled WS_EX_NOACTIVATE + HWND_TOPMOST mode - 일반 창으로 복구");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ Failed to disable WS_EX_NOACTIVATE mode: {ex.Message}");
            }
        }

        public void HideCaptureToolbar()
        {
            System.Diagnostics.Debug.WriteLine("🔧 HideCaptureToolbar() called - restoring main window");
            
            // ✅ 1. 모든 오버레이 창을 먼저 강제로 닫기 (메인창을 가릴 수 있는 모든 창)
            try
            {
                // SelectionOverlayWindow 강제 닫기
                if (_currentSelectionWindow != null)
                {
                    try
                    {
                        _currentSelectionWindow.Close();
                        System.Diagnostics.Debug.WriteLine("✅ Closed _currentSelectionWindow");
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"⚠️ Error closing _currentSelectionWindow: {ex.Message}");
                    }
                    _currentSelectionWindow = null;
                }
                
                // 모든 SelectionOverlayWindow 인스턴스 찾아서 닫기
                var allSelectionWindows = Application.Current.Windows.OfType<SelectionOverlayWindow>().ToList();
                foreach (var sw in allSelectionWindows)
                {
                    try
                    {
                        sw.Close();
                        System.Diagnostics.Debug.WriteLine($"✅ Closed SelectionOverlayWindow: {sw.GetHashCode()}");
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"⚠️ Error closing SelectionOverlayWindow: {ex.Message}");
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Error closing overlay windows: {ex.Message}");
            }
            
            // Close and clean up toolbar immediately
            if (_captureToolbar != null)
            {
                _captureToolbar.Opacity = 0;
                _captureToolbar.Hide();
                _captureToolbar.ClearImagePreviews();
                _captureToolbar.Close();
                _captureToolbar = null;
                System.Diagnostics.Debug.WriteLine("✅ Closed capture toolbar");
            }
            
            // Save mode state for position calculation
            bool wasContinuousMode = _isContinuousCaptureMode;
            
            // Reset continuous capture mode FIRST
            _isContinuousCaptureMode = false;
            WriteDebugLog("❌❌❌ CONTINUOUS CAPTURE MODE DISABLED");
            
            // Position main window at top-left with margin
            var screen = System.Windows.Forms.Screen.PrimaryScreen;
            if (screen == null) 
            {
                // Screen이 null인 경우에도 기본 위치로 설정
                const int defaultLeftMargin = 60;
                const int defaultTopMargin = 60;
                this.Left = defaultLeftMargin;
                this.Top = defaultTopMargin;
                System.Diagnostics.Debug.WriteLine("⚠️ Screen is null, using default position");
            }
            else
            {
                var workingArea = screen.WorkingArea;
                
                // Position main window at top-left: 50px from left, 100px from top
                const int leftMargin = 60;
                const int topMargin = 60;
                this.Left = workingArea.Left + leftMargin;
                this.Top = workingArea.Top + topMargin;
                
                // Save this position for future use
                _savedEditorModeLeft = this.Left;
                _savedEditorModeTop = this.Top;
                
                // Debug: Log capture position details (simplified)
                System.Diagnostics.Debug.WriteLine($"📍 Window positioned at top-left ({this.Left}, {this.Top})");
            }
            
            // ✅ 2. Windows API로 먼저 창을 보이게 함 (ShowWindow가 WPF Show보다 우선)
            var mainHwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            if (mainHwnd != IntPtr.Zero)
            {
                System.Diagnostics.Debug.WriteLine($"🔧 Restoring main window via Windows API (HWND: {mainHwnd})");
                
                // 최소화 상태 복원
                ShowWindow(mainHwnd, SW_RESTORE);
                System.Threading.Thread.Sleep(20); // 잠시 대기
                
                // 창 표시
                ShowWindow(mainHwnd, SW_SHOW);
                System.Threading.Thread.Sleep(20); // 잠시 대기
                
                // 최상단으로 가져오기 (HWND_TOPMOST = -1)
                SetWindowPos(mainHwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
                System.Threading.Thread.Sleep(50);
                
                // 다시 일반 순서로 (HWND_NOTOPMOST = -2)
                SetWindowPos(mainHwnd, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
                
                System.Diagnostics.Debug.WriteLine("✅ Windows API calls completed");
            }
            else
            {
                System.Diagnostics.Debug.WriteLine("⚠️ Main window HWND is zero!");
            }
            
            // ✅ 3. WPF 속성 설정
            System.Diagnostics.Debug.WriteLine("🔧 Setting WPF properties...");
            this.ShowInTaskbar = true;
            this.Visibility = Visibility.Visible;
            this.Show();
            this.WindowState = WindowState.Normal;
            System.Diagnostics.Debug.WriteLine($"✅ WPF properties set (IsVisible: {this.IsVisible}, WindowState: {this.WindowState})");
            
            // ✅ 4. 창 활성화 및 포커스
            this.Topmost = false;
            this.Activate();
            this.Focus();
            
            // ✅ 5. 강제로 앞으로 가져오기
            BringMainWindowToFront();
            
            System.Diagnostics.Debug.WriteLine($"✅ Main window restoration complete (IsVisible: {this.IsVisible}, WindowState: {this.WindowState})");
            
            // 자동 선택 해제: 호버에서 드래그가 가능하므로 자동 선택 불필요
            // if (wasContinuousMode && _selectedThumbnailIndices.Count == 0 && _thumbnailBorders.Count > 0 && !_isContinuousCaptureMode)
            // {
            //     ClearAllSelections();
            //     SelectThumbnail(0);
            //     System.Diagnostics.Debug.WriteLine("🎯 Auto-selected newest image after continuous capture ended");
            // }
            // ✅ 에디터는 이제 편집 버튼(🎨)으로만 수동으로 열림
            if (false && _selectedThumbnailIndices.Count > 0 && !wasContinuousMode) // 비활성화됨
            {
                // Execute immediately without delay
                if (_editorWindow != null)
                {
                    // Editor window exists, just show it
                    // BUT NOT during continuous capture mode
                    if (!_isContinuousCaptureMode)
                    {
                        _editorWindow.Show();
                        // 강제 활성화 제거 - 일반 창처럼 동작
                        // _editorWindow.Activate(); 제거됨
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
            // 멀티 캡쳐 모드 시작 시점의 썸네일 개수 저장 (취소 시 기존 썸네일 보존)
            _thumbnailCountWhenMultiCaptureStarted = _thumbnailBorders.Count;
            Console.WriteLine($"🔄🔄🔄 SWITCHED TO MULTI CAPTURE MODE - _isContinuousCaptureMode = true - Starting with {_thumbnailCountWhenMultiCaptureStarted} existing thumbnails");
            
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

        /// <summary>
        /// Done 버튼 클릭 시: 모든 썸네일 저장 후 멀티캡쳐 모드 종료
        /// </summary>
        public void FinishMultiCaptureMode()
        {
            System.Diagnostics.Debug.WriteLine("✓ FinishMultiCaptureMode: Saving all thumbnails and exiting multi-capture mode");
            
            try
            {
                // 멀티캡쳐 모드에서 생성된 모든 썸네일 저장
                if (SettingsWindow.SaveToLocalFolder)
                {
                    for (int i = 0; i < _thumbnailBitmaps.Count; i++)
                    {
                        // ✅ 메모리 최적화: 원본 비트맵은 메모리에 없으므로 파일 경로가 없으면 저장 불가
                        if (i >= _thumbnailFilePaths.Count || string.IsNullOrEmpty(_thumbnailFilePaths[i]))
                        {
                            // 원본 파일이 없으면 저장 불가 (원본 비트맵은 메모리에 저장하지 않음)
                            System.Diagnostics.Debug.WriteLine($"⚠️ Cannot save thumbnail {i} - original file path not found");
                        }
                    }
                }
                
                // 멀티캡쳐 모드 종료
                _isContinuousCaptureMode = false;
                System.Diagnostics.Debug.WriteLine("🔄 Multi-capture mode ended (Done button clicked)");
                
                // ✅ 멀티 캡처 완료 후 최종 강력한 메모리 정리 (메모리 누적 방지)
                System.Threading.Tasks.Task.Delay(200).ContinueWith(_ =>
                {
                    var memoryBefore = GC.GetTotalMemory(false) / 1024 / 1024;
                    System.Diagnostics.Debug.WriteLine($"🧹 Final multi-capture memory cleanup: {memoryBefore}MB → ...");
                    GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true);
                    GC.WaitForPendingFinalizers();
                    GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true);
                    GC.WaitForPendingFinalizers();
                    GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true);
                    var memoryAfter = GC.GetTotalMemory(false) / 1024 / 1024;
                    System.Diagnostics.Debug.WriteLine($"✅ Final multi-capture memory cleanup: {memoryBefore}MB → {memoryAfter}MB");
                });
                
                // 툴바 숨기기 및 메인 윈도우 복귀
                HideCaptureToolbar();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ Error in FinishMultiCaptureMode: {ex.Message}");
                // 에러가 발생해도 멀티캡쳐 모드는 종료
                _isContinuousCaptureMode = false;
                HideCaptureToolbar();
            }
        }

        /// <summary>
        /// X 버튼 클릭 시: 멀티캡쳐 모드 취소 및 멀티 캡쳐에서 추가된 썸네일만 삭제 (기존 썸네일 보존)
        /// </summary>
        public void CancelMultiCaptureMode()
        {
            System.Diagnostics.Debug.WriteLine($"✕ CancelMultiCaptureMode: Canceling multi-capture mode and removing only multi-capture thumbnails (preserving {_thumbnailCountWhenMultiCaptureStarted} existing thumbnails)");
            
            try
            {
                // 멀티캡쳐 모드에서 생성된 썸네일만 삭제 (기존 썸네일은 보존)
                int currentThumbnailCount = _thumbnailBorders.Count;
                int startingCount = _thumbnailCountWhenMultiCaptureStarted;
                int multiCaptureThumbnailCount = currentThumbnailCount - startingCount;
                
                System.Diagnostics.Debug.WriteLine($"📊 Thumbnail counts - Existing: {startingCount}, Current: {currentThumbnailCount}, To remove: {multiCaptureThumbnailCount}");
                
                if (multiCaptureThumbnailCount <= 0)
                {
                    System.Diagnostics.Debug.WriteLine("ℹ️ No multi-capture thumbnails to remove");
                }
                else
                {
                    // 멀티 캡쳐 모드에서 추가된 썸네일만 역순으로 삭제 (기존 썸네일 보존)
                    for (int i = currentThumbnailCount - 1; i >= startingCount; i--)
                    {
                        try
                        {
                            // Bitmap dispose
                            if (i < _thumbnailBitmaps.Count)
                            {
                                var bitmap = _thumbnailBitmaps[i];
                                if (bitmap != null)
                                {
                                    bitmap.Dispose();
                                    _thumbnailBitmaps[i] = null;
                                }
                            }
                            
                            // Border 제거
                            if (i < _thumbnailBorders.Count)
                            {
                                var border = _thumbnailBorders[i];
                                if (border != null)
                                {
                                    CapturedImagesPanel.Children.Remove(border);
                                }
                            }
                            
                            // Edit/Delete 버튼 제거
                            if (i < _thumbnailEditButtons.Count)
                            {
                                var editButton = _thumbnailEditButtons[i];
                                if (editButton != null)
                                {
                                    CapturedImagesPanel.Children.Remove(editButton);
                                }
                            }
                            if (i < _thumbnailDeleteButtons.Count)
                            {
                                var deleteButton = _thumbnailDeleteButtons[i];
                                if (deleteButton != null)
                                {
                                    CapturedImagesPanel.Children.Remove(deleteButton);
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"⚠️ Error removing thumbnail {i}: {ex.Message}");
                        }
                    }
                    
                    // 호버 타이머 정리 (멀티 캡쳐에서 추가된 썸네일의 타이머만)
                    if (_thumbnailHoverShowTimers != null)
                    {
                        var timersToRemove = new List<int>();
                        foreach (var kvp in _thumbnailHoverShowTimers)
                        {
                            if (kvp.Key >= startingCount)
                            {
                                kvp.Value?.Stop();
                                timersToRemove.Add(kvp.Key);
                            }
                        }
                        foreach (var key in timersToRemove)
                        {
                            _thumbnailHoverShowTimers.Remove(key);
                        }
                    }
                    if (_thumbnailHoverHideTimers != null)
                    {
                        var timersToRemove = new List<int>();
                        foreach (var kvp in _thumbnailHoverHideTimers)
                        {
                            if (kvp.Key >= startingCount)
                            {
                                kvp.Value?.Stop();
                                timersToRemove.Add(kvp.Key);
                            }
                        }
                        foreach (var key in timersToRemove)
                        {
                            _thumbnailHoverHideTimers.Remove(key);
                        }
                    }
                    
                    // 멀티 캡쳐에서 추가된 썸네일만 리스트에서 제거 (역순으로 제거해야 인덱스 변경 문제 없음)
                    for (int i = currentThumbnailCount - 1; i >= startingCount; i--)
                    {
                        // 리스트에서 제거
                        if (i < _thumbnailBorders.Count)
                            _thumbnailBorders.RemoveAt(i);
                        if (i < _thumbnailFilePaths.Count)
                            _thumbnailFilePaths.RemoveAt(i);
                        if (i < _thumbnailBitmaps.Count)
                            _thumbnailBitmaps.RemoveAt(i);
                        if (i < _thumbnailEditButtons.Count)
                            _thumbnailEditButtons.RemoveAt(i);
                        if (i < _thumbnailDeleteButtons.Count)
                            _thumbnailDeleteButtons.RemoveAt(i);
                        if (i < _selectionNumberBackgrounds.Count)
                            _selectionNumberBackgrounds.RemoveAt(i);
                        if (i < _selectionNumbers.Count)
                            _selectionNumbers.RemoveAt(i);
                    }
                    
                    // 선택 상태 정리 (멀티 캡쳐 썸네일 인덱스만 제거)
                    var indicesToRemove = _selectedThumbnailIndices.Where(idx => idx >= startingCount).ToList();
                    foreach (var idx in indicesToRemove)
                    {
                        _selectedThumbnailIndices.Remove(idx);
                        _selectionOrder.RemoveAll(i => i == idx);
                    }
                    
                    // 선택 인덱스 재조정 (멀티 캡쳐 썸네일이 삭제되면 이후 인덱스가 변경됨)
                    // 기존 썸네일의 선택 상태는 그대로 유지
                    var adjustedSelectedIndices = new HashSet<int>();
                    var adjustedSelectionOrder = new List<int>();
                    foreach (var idx in _selectedThumbnailIndices)
                    {
                        if (idx < startingCount)
                        {
                            adjustedSelectedIndices.Add(idx);
                        }
                    }
                    foreach (var idx in _selectionOrder)
                    {
                        if (idx < startingCount)
                        {
                            adjustedSelectionOrder.Add(idx);
                        }
                    }
                    _selectedThumbnailIndices.Clear();
                    foreach (var idx in adjustedSelectedIndices)
                    {
                        _selectedThumbnailIndices.Add(idx);
                    }
                    _selectionOrder.Clear();
                    foreach (var idx in adjustedSelectionOrder)
                    {
                        _selectionOrder.Add(idx);
                    }
                    
                    System.Diagnostics.Debug.WriteLine($"✅ Removed {multiCaptureThumbnailCount} multi-capture thumbnails, preserved {startingCount} existing thumbnails");
                }
                
                // 썸네일 위치 업데이트 (삭제 후 재정렬)
                UpdateThumbnailPositions();
                
                // 썸네일 영역 처리 (기존 썸네일이 없으면 숨김)
                if (_thumbnailBorders.Count == 0)
                {
                    ThumbnailContentArea.Visibility = Visibility.Collapsed;
                    this.Height = 300;
                }
                
                // 선택 번호 업데이트
                UpdateSelectionNumbers();
                
                // 멀티캡쳐 모드 종료
                _isContinuousCaptureMode = false;
                System.Diagnostics.Debug.WriteLine("🔄 Multi-capture mode canceled (X button or ESC pressed)");
                
                // ✅ 멀티 캡처 취소 시에도 메모리 정리 (추가된 썸네일 제거 후)
                System.Threading.Tasks.Task.Delay(200).ContinueWith(_ =>
                {
                    var memoryBefore = GC.GetTotalMemory(false) / 1024 / 1024;
                    System.Diagnostics.Debug.WriteLine($"🧹 Multi-capture cancel memory cleanup: {memoryBefore}MB → ...");
                    GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true);
                    GC.WaitForPendingFinalizers();
                    GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true);
                    var memoryAfter = GC.GetTotalMemory(false) / 1024 / 1024;
                    System.Diagnostics.Debug.WriteLine($"✅ Multi-capture cancel memory cleanup: {memoryBefore}MB → {memoryAfter}MB");
                });
                
                // 툴바 숨기기 및 메인 윈도우 복귀
                HideCaptureToolbar();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ Error in CancelMultiCaptureMode: {ex.Message}");
                // 에러가 발생해도 멀티캡쳐 모드는 종료
                _isContinuousCaptureMode = false;
                HideCaptureToolbar();
            }
        }

        public void StartCapture()
        {
            // ✅ 에디터 창이 열려있으면 캡처 차단 (무시)
            if (_editorWindow != null && _editorWindow.IsVisible)
            {
                System.Diagnostics.Debug.WriteLine("⚠️ Cannot start capture - editor window is open");
                return;
            }
            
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
            // 멀티 캡쳐 모드 시작 시점의 썸네일 개수 저장 (취소 시 기존 썸네일 보존)
            _thumbnailCountWhenMultiCaptureStarted = _thumbnailBorders.Count;
            Console.WriteLine($"🔄🔄🔄 CONTINUOUS CAPTURE MODE ENABLED - _isContinuousCaptureMode = true - Starting with {_thumbnailCountWhenMultiCaptureStarted} existing thumbnails");
            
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
            
            // ✅ 캡처 즉시 클립보드 복사 (원본 이미지) - 기존 메서드 사용
            Dispatcher.Invoke(() =>
            {
                try
                {
                    // 1. 기존 클립보드 내용 완전 제거 (이전 캡쳐 이미지 삭제)
                    System.Windows.Clipboard.Clear();
                    
                    // 2. 방금 캡쳐한 이미지를 클립보드에 저장 (기존 검증된 메서드 사용)
                    CopyBitmapToClipboard(bitmap);
                    
                    System.Diagnostics.Debug.WriteLine("✅ Copied captured image to clipboard immediately");
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"⚠️ Failed to copy to clipboard: {ex.Message}");
                    System.Diagnostics.Debug.WriteLine($"Stack trace: {ex.StackTrace}");
                }
            });
            
            // ✅ CPU 스파이크 방지: 무거운 이미지 처리를 백그라운드 스레드로 이동
            System.Threading.Tasks.Task.Run(() =>
            {
                try
                {
                    // Apply resolution resizing if configured (백그라운드 스레드에서 실행)
                    Bitmap? resizedBitmap = ResizeBitmapIfNeeded(bitmap);
                    if (resizedBitmap != null && resizedBitmap != bitmap)
                    {
                        // If bitmap was resized, dispose original
                        if (bitmap != resizedBitmap)
                        {
                            bitmap.Dispose();
                        }
                        System.Diagnostics.Debug.WriteLine($"📐 Resized to: {resizedBitmap.Width}x{resizedBitmap.Height}");
                    }
                    else
                    {
                        resizedBitmap = bitmap; // Use original if no resizing needed
                    }
                    
                    // Apply watermark for Free users (백그라운드 스레드에서 실행)
                    Bitmap? finalBitmap = resizedBitmap;
                    var currentLicense = LicenseManager.GetLicenseType();
                    System.Diagnostics.Debug.WriteLine($"📜 Current License: {currentLicense}");
                    
                    if (currentLicense == LicenseType.Free)
                    {
                        finalBitmap = WatermarkService.AddWatermark(resizedBitmap);
                        if (finalBitmap != resizedBitmap)
                        {
                            resizedBitmap.Dispose();
                        }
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
                    
                    // 폴더에 자동 저장 (백그라운드 스레드에서 실행)
                    string? savedFilePath = null;
                    if (!_isContinuousCaptureMode)
                    {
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
                    }
                    else
                    {
                        System.Diagnostics.Debug.WriteLine("🔄 Multi-capture mode: Skipping auto-save (will save when Done button is clicked)");
                    }
                    
                    // ✅ UI 업데이트만 메인 스레드로 전달
                    Dispatcher.Invoke(() =>
                    {
                        try
                        {
                            // 1. 썸네일 리스트 맨 앞에 추가 (ShowCapturedImage 내부에서 처리됨)
                            ShowCapturedImage(finalBitmap, savedFilePath);
                            
                            // ✅ finalBitmap 즉시 Dispose (ShowCapturedImage 내부에서 썸네일 생성 후 원본 필요 없음)
                            try
                            {
                                finalBitmap?.Dispose();
                                finalBitmap = null;
                            }
                            catch (Exception ex)
                            {
                                System.Diagnostics.Debug.WriteLine($"⚠️ Error disposing finalBitmap: {ex.Message}");
                            }
                            
                            // ✅ 즉시 강력한 GC 실행 (원본 비트맵 메모리 완전 해제)
                            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true);
                            GC.WaitForPendingFinalizers();
                            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true);
                            
                            System.Diagnostics.Debug.WriteLine($"✅ Displayed image ({CapturedImagesPanel.Children.Count} total)");
                            
                            // 2. 방금 추가한 썸네일 자동 선택 (인덱스 0) - 약간의 지연 후 실행 (UI 업데이트 대기)
                            // SelectThumbnail 내부에서 ClearAllSelections를 호출하므로 여기서는 호출 불필요
                            System.Threading.Tasks.Task.Delay(100).ContinueWith(_ =>
                            {
                                Dispatcher.Invoke(() =>
                                {
                                    try
                                    {
                                        if (_thumbnailBorders.Count > 0)
                                        {
                                            SelectThumbnail(0); // 내부에서 ClearAllSelections 호출
                                            System.Diagnostics.Debug.WriteLine("🎯 Auto-selected newest thumbnail (index 0)");
                                        }
                                    }
                                    catch (Exception ex)
                                    {
                                        System.Diagnostics.Debug.WriteLine($"❌ Error selecting thumbnail: {ex.Message}");
                                    }
                                });
                            });
                            
                            // ✅ 멀티 캡처 모드: 각 캡처 후 추가 메모리 정리 (빠른 연속 캡처 대비)
                            if (_isContinuousCaptureMode)
                            {
                                // 멀티 캡처 모드에서는 각 캡처 후 강력한 GC 실행으로 메모리 누적 방지
                                System.Threading.Tasks.Task.Delay(50).ContinueWith(_ =>
                                {
                                    GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true);
                                    GC.WaitForPendingFinalizers();
                                    GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true);
                                    var memoryAfter = GC.GetTotalMemory(false) / 1024 / 1024;
                                    System.Diagnostics.Debug.WriteLine($"🧹 Multi-capture memory cleanup: ~{memoryAfter}MB");
                                });
                            }
                            
                            // If in continuous capture mode, automatically start next capture
                            if (_isContinuousCaptureMode)
                            {
                                System.Diagnostics.Debug.WriteLine("🔄 Continuous capture: Starting next capture");
                                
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
                                
                                // Show toolbar after first capture (check if toolbar is not visible yet)
                                // This prevents toolbar from flickering when multi-capture button is clicked
                                System.Diagnostics.Debug.WriteLine($"🔧 Toolbar check: _captureToolbar == null: {_captureToolbar == null}, IsVisible: {(_captureToolbar?.IsVisible ?? false)}");
                                
                                if (_captureToolbar == null || !_captureToolbar.IsVisible)
                                {
                                    System.Diagnostics.Debug.WriteLine("🔄 Showing toolbar after first capture");
                                    try
                                    {
                                        ShowCaptureToolbar();
                                        System.Diagnostics.Debug.WriteLine($"✅ ShowCaptureToolbar() completed (Toolbar IsVisible: {_captureToolbar?.IsVisible ?? false})");
                                    }
                                    catch (Exception ex)
                                    {
                                        System.Diagnostics.Debug.WriteLine($"❌ Error showing toolbar: {ex.Message}");
                                        System.Diagnostics.Debug.WriteLine($"Stack trace: {ex.StackTrace}");
                                    }
                                }
                                else
                                {
                                    // Toolbar already visible, just update capture count
                                    if (_captureToolbar != null)
                                    {
                                        _captureToolbar.UpdateCaptureCount();
                                        System.Diagnostics.Debug.WriteLine("✅ Toolbar already visible, updated capture count");
                                    }
                                }
                                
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
                                
                                // ✅ 멀티 캡처 모드에서도 최신 썸네일 자동 선택 (인덱스 0)
                                // SelectThumbnail 내부에서 ClearAllSelections를 호출하므로 여기서는 호출 불필요
                                System.Threading.Tasks.Task.Delay(100).ContinueWith(_ =>
                                {
                                    Dispatcher.Invoke(() =>
                                    {
                                        try
                                        {
                                            if (_thumbnailBorders.Count > 0)
                                            {
                                                SelectThumbnail(0); // 내부에서 ClearAllSelections 호출
                                                System.Diagnostics.Debug.WriteLine("🎯 Auto-selected newest thumbnail (index 0) in continuous mode");
                                            }
                                        }
                                        catch (Exception ex)
                                        {
                                            System.Diagnostics.Debug.WriteLine($"❌ Error selecting thumbnail in continuous mode: {ex.Message}");
                                        }
                                    });
                                });
                                
                                System.Diagnostics.Debug.WriteLine("🔄 Waiting for Alt+D or toolbar button click to start next capture");
                            }
                            else
                            {
                                // Single capture mode: Return to main window
                                System.Diagnostics.Debug.WriteLine($"📷 Single capture completed - returning to main window (IsVisible: {this.IsVisible}, WindowState: {this.WindowState})");
                                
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
                                
                                // ✅ 싱글 캡처 완료 후 메인창 복귀는 HideCaptureToolbar()에서 처리
                                // HideCaptureToolbar()가 메인창 표시 및 위치 복원을 담당
                                HideCaptureToolbar();
                                
                                System.Diagnostics.Debug.WriteLine($"✅ Single capture restoration complete (IsVisible: {this.IsVisible})");
                            }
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
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"❌ Background processing error: {ex.Message}");
                    System.Diagnostics.Debug.WriteLine($"Stack trace: {ex.StackTrace}");
                    
                    // 에러 발생 시에도 UI 업데이트는 시도
                    Dispatcher.Invoke(() =>
                    {
                        if (_currentSelectionWindow != null)
                        {
                            try
                            {
                                _currentSelectionWindow.Close();
                            }
                            catch { }
                            _currentSelectionWindow = null;
                        }
                    });
                }
            });
        }

        // ==================== REFACTORED HELPER FUNCTIONS ====================
        
        private System.Windows.Controls.Button CreateSimpleDeleteButton()
        {
            var btn = new System.Windows.Controls.Button
            {
                Content = "✕",
                Width = 26,
                Height = 26,
                FontSize = 16,
                FontWeight = System.Windows.FontWeights.Bold,
                Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(220, 38, 38)), // 진한 빨간색
                Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(230, 255, 255, 255)), // 반투명 흰색 배경
                BorderThickness = new System.Windows.Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand,
                Focusable = false,
                IsHitTestVisible = true
            };
            
            // Modern style with shadow and hover effects
            var style = new System.Windows.Style(typeof(System.Windows.Controls.Button));
            var template = new System.Windows.Controls.ControlTemplate(typeof(System.Windows.Controls.Button));
            var borderElement = new System.Windows.FrameworkElementFactory(typeof(System.Windows.Controls.Border));
            borderElement.SetValue(System.Windows.Controls.Border.CornerRadiusProperty, new System.Windows.CornerRadius(13));
            borderElement.SetValue(System.Windows.Controls.Border.BackgroundProperty, new System.Windows.TemplateBindingExtension(System.Windows.Controls.Button.BackgroundProperty));
            borderElement.SetValue(System.Windows.Controls.Border.IsHitTestVisibleProperty, true);
            
            // 강한 그림자 효과로 가시성 향상
            var shadowEffect = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = System.Windows.Media.Colors.Black,
                Direction = 315,
                ShadowDepth = 2,
                BlurRadius = 5,
                Opacity = 0.5
            };
            borderElement.SetValue(System.Windows.Controls.Border.EffectProperty, shadowEffect);
            
            var contentElement = new System.Windows.FrameworkElementFactory(typeof(System.Windows.Controls.ContentPresenter));
            contentElement.SetValue(System.Windows.Controls.ContentPresenter.HorizontalAlignmentProperty, System.Windows.HorizontalAlignment.Center);
            contentElement.SetValue(System.Windows.Controls.ContentPresenter.VerticalAlignmentProperty, System.Windows.VerticalAlignment.Center);
            contentElement.SetValue(System.Windows.Controls.ContentPresenter.IsHitTestVisibleProperty, true);
            borderElement.AppendChild(contentElement);
            template.VisualTree = borderElement;
            
            // 호버 효과 - 더 밝은 빨간색과 배경
            var hoverTrigger = new System.Windows.Trigger
            {
                Property = System.Windows.Controls.Button.IsMouseOverProperty,
                Value = true
            };
            hoverTrigger.Setters.Add(new System.Windows.Setter(System.Windows.Controls.Button.ForegroundProperty, 
                new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(239, 68, 68)))); // 더 밝은 빨간색
            hoverTrigger.Setters.Add(new System.Windows.Setter(System.Windows.Controls.Button.BackgroundProperty,
                new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(255, 255, 255, 255)))); // 완전히 불투명한 흰색
            style.Triggers.Add(hoverTrigger);
            
            style.Setters.Add(new System.Windows.Setter(System.Windows.Controls.Button.TemplateProperty, template));
            btn.Style = style;
            
            return btn;
        }
        
        // ✏️ 편집 버튼 생성
        private System.Windows.Controls.Button CreateEditButton()
        {
            var btn = new System.Windows.Controls.Button
            {
                Content = "✏️",
                Width = 26,
                Height = 26,
                FontSize = 16,
                Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(5, 150, 105)), // 진한 초록색
                Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(230, 255, 255, 255)), // 반투명 흰색 배경
                BorderThickness = new System.Windows.Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand,
                Focusable = false,
                IsHitTestVisible = true
            };
            
            // Modern style with shadow and hover effects
            var style = new System.Windows.Style(typeof(System.Windows.Controls.Button));
            var template = new System.Windows.Controls.ControlTemplate(typeof(System.Windows.Controls.Button));
            var borderElement = new System.Windows.FrameworkElementFactory(typeof(System.Windows.Controls.Border));
            borderElement.SetValue(System.Windows.Controls.Border.CornerRadiusProperty, new System.Windows.CornerRadius(13));
            borderElement.SetValue(System.Windows.Controls.Border.BackgroundProperty, new System.Windows.TemplateBindingExtension(System.Windows.Controls.Button.BackgroundProperty));
            borderElement.SetValue(System.Windows.Controls.Border.IsHitTestVisibleProperty, true);
            
            // Subtle shadow effect for better visibility
            var shadowEffect = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = System.Windows.Media.Colors.Black,
                Direction = 315,
                ShadowDepth = 1,
                BlurRadius = 3,
                Opacity = 0.2
            };
            borderElement.SetValue(System.Windows.Controls.Border.EffectProperty, shadowEffect);
            
            var contentElement = new System.Windows.FrameworkElementFactory(typeof(System.Windows.Controls.ContentPresenter));
            contentElement.SetValue(System.Windows.Controls.ContentPresenter.HorizontalAlignmentProperty, System.Windows.HorizontalAlignment.Center);
            contentElement.SetValue(System.Windows.Controls.ContentPresenter.VerticalAlignmentProperty, System.Windows.VerticalAlignment.Center);
            contentElement.SetValue(System.Windows.Controls.ContentPresenter.IsHitTestVisibleProperty, true);
            borderElement.AppendChild(contentElement);
            template.VisualTree = borderElement;
            
            // Add hover effect - slightly brighter icon color
            var hoverTrigger = new System.Windows.Trigger
            {
                Property = System.Windows.Controls.Button.IsMouseOverProperty,
                Value = true
            };
            hoverTrigger.Setters.Add(new System.Windows.Setter(System.Windows.Controls.Button.ForegroundProperty, 
                new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(16, 185, 129)))); // 더 밝은 초록색
            hoverTrigger.Setters.Add(new System.Windows.Setter(System.Windows.Controls.Button.BackgroundProperty,
                new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(255, 255, 255, 255)))); // 완전히 불투명한 흰색
            style.Triggers.Add(hoverTrigger);
            
            style.Setters.Add(new System.Windows.Setter(System.Windows.Controls.Button.TemplateProperty, template));
            btn.Style = style;
            
            return btn;
        }
        
        private void ShowCapturedImage(Bitmap bitmap, string? filePath = null)
        {
            // Check capture limit for Free users (allow 8 captures, show popup on 9th attempt)
            var currentLicense = LicenseManager.GetLicenseType();
            
            // Count actual captured images
            int currentCount = _thumbnailBorders.Count;
            
            if (currentLicense == LicenseType.Free)
            {
                int maxCaptures = LicenseManager.GetMaxThumbnails(); // 8
                
                // Show popup when trying to capture the 9th image (currentCount >= 8)
                if (currentCount >= maxCaptures) // Allow exactly 8 captures (0-7 index = 8 items)
                {
                    System.Diagnostics.Debug.WriteLine($"🚫 Free version limit reached: {currentCount}/{maxCaptures} captures");
                    ShowUpgradePopup();
                    return;
                }
            }
            else if (currentLicense == LicenseType.Pro)
            {
                // Check Pro version capture limit
                int maxCaptures = LicenseManager.GetProMaxThumbnails();
                
                // Show popup when trying to capture beyond the limit (currentCount >= maxCaptures)
                if (currentCount >= maxCaptures)
                {
                    System.Diagnostics.Debug.WriteLine($"🚫 Pro version limit reached: {currentCount}/{maxCaptures} captures");
                    ShowProCaptureLimitPopup(maxCaptures);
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
                // ✅ 메모리 최적화: 원본 비트맵을 디스크에 저장하고 메모리에서 해제
                // 1. 원본 비트맵을 설정 경로 또는 임시 파일로 저장
                string? originalFilePath = null;
                try
                {
                    try
                    {
                        if (filePath != null && File.Exists(filePath))
                        {
                            // 이미 설정 경로에 저장된 경우 그 경로 사용
                            originalFilePath = filePath;
                            System.Diagnostics.Debug.WriteLine($"✅ Using existing saved file: {originalFilePath}");
                        }
                    }
                    catch (Exception fileEx)
                    {
                        System.Diagnostics.Debug.WriteLine($"❌ File.Exists 체크 실패: {fileEx.Message}");
                        // 계속 진행 (파일 경로가 없으면 나중에 새로 생성)
                    }
                    
                    if (originalFilePath == null)
                    {
                        // 설정 경로 확인 (우선적으로 설정 경로 사용)
                        var screenshotFolder = SettingsWindow.GetScreenshotFolder();
                        if (!string.IsNullOrEmpty(screenshotFolder))
                        {
                            try
                            {
                                // 설정 경로에 저장
                                // ✅ 파일 이름 단순화: Screenshot_{14자리 역순 타임스탬프}.png
                                long unixTimestampMs = DateTimeOffset.Now.ToUnixTimeMilliseconds();
                                long reverseTimestamp = 99999999999999 - unixTimestampMs; // 14자리 역순
                                var fileName = $"Screenshot_{reverseTimestamp}.png";
                                originalFilePath = Path.Combine(screenshotFolder, fileName);
                                
                                // ★ 디렉토리 생성 (GDI+ 오류 방지)
                                // Directory.CreateDirectory()는 이미 폴더가 있으면 아무것도 하지 않으므로 안전하게 호출 가능
                                try
                                {
                                    Directory.CreateDirectory(screenshotFolder);
                                    System.Diagnostics.Debug.WriteLine($"📁 Screenshot folder ready: {screenshotFolder}");
                                }
                                catch (Exception dirEx)
                                {
                                    System.Diagnostics.Debug.WriteLine($"❌ Failed to create screenshot folder: {dirEx.Message}");
                                    throw; // 상위 catch로 전달
                                }
                                
                                // ★ 파일 경로의 디렉토리도 생성 (중첩 경로 대비)
                                try
                                {
                                    var directory = Path.GetDirectoryName(originalFilePath);
                                    if (!string.IsNullOrEmpty(directory))
                                    {
                                        Directory.CreateDirectory(directory);
                                        System.Diagnostics.Debug.WriteLine($"📁 Directory for file ready: {directory}");
                                    }
                                }
                                catch (Exception dirEx)
                                {
                                    System.Diagnostics.Debug.WriteLine($"❌ Failed to create directory for file: {dirEx.Message}");
                                    throw; // 상위 catch로 전달
                                }
                                
                                // ★ bitmap.Save를 try-catch로 감싸기 (싱글 캡처)
                                try
                                {
                                    bitmap.Save(originalFilePath, System.Drawing.Imaging.ImageFormat.Png);
                                    System.Diagnostics.Debug.WriteLine($"💾 Original bitmap saved to configured folder: {originalFilePath}");
                                }
                                catch (Exception saveEx)
                                {
                                    System.Diagnostics.Debug.WriteLine($"❌ Bitmap.Save in 싱글 캡처 실패:");
                                    System.Diagnostics.Debug.WriteLine($"   경로: {originalFilePath}");
                                    System.Diagnostics.Debug.WriteLine($"   예외 타입: {saveEx.GetType().Name}");
                                    System.Diagnostics.Debug.WriteLine($"   메시지: {saveEx.Message}");
                                    System.Diagnostics.Debug.WriteLine($"   스택 트레이스: {saveEx.StackTrace}");
                                    throw; // 상위 catch로 전달하여 폴백 처리
                                }
                                
                                // ✅ 자동 정리 실행 (AutoCleanup이 활성화되어 있을 때만)
                                try
                                {
                                    // AutoCleanup 설정 확인
                                    bool autoCleanupEnabled = true; // 기본값 true
                                    try
                                    {
                                        using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\CaptureDrag"))
                                        {
                                            if (key != null)
                                            {
                                                var autoCleanupValue = key.GetValue("AutoCleanup");
                                                if (autoCleanupValue != null)
                                                {
                                                    if (autoCleanupValue is int intValue)
                                                        autoCleanupEnabled = intValue != 0;
                                                    else if (autoCleanupValue is bool boolValue)
                                                        autoCleanupEnabled = boolValue;
                                                    else
                                                        autoCleanupEnabled = Convert.ToBoolean(autoCleanupValue);
                                                }
                                            }
                                        }
                                    }
                                    catch { }
                                    
                                    if (autoCleanupEnabled)
                                    {
                                        int deletedCount = ScreenshotDrag.Windows.FolderManagerWindow.PerformCleanup(screenshotFolder);
                                        if (deletedCount > 0)
                                        {
                                            System.Diagnostics.Debug.WriteLine($"🗑️ Auto cleanup: {deletedCount} file(s) deleted");
                                        }
                                    }
                                }
                                catch (Exception cleanupEx)
                                {
                                    System.Diagnostics.Debug.WriteLine($"⚠️ Auto cleanup error: {cleanupEx.Message}");
                                }
                            }
                            catch (Exception ex)
                            {
                                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to save to configured folder: {ex.Message}, falling back to temp file");
                                originalFilePath = null; // 폴백으로 임시 파일 사용
                            }
                        }
                        
                        // 설정 경로가 없거나 저장 실패 시 임시 파일 사용
                        if (originalFilePath == null)
                        {
                            originalFilePath = CreateTempFileFromBitmapFast(bitmap);
                            if (originalFilePath == null)
                            {
                                System.Diagnostics.Debug.WriteLine("⚠️ Failed to save original bitmap to disk");
                                return;
                            }
                            System.Diagnostics.Debug.WriteLine($"💾 Original bitmap saved to temp file: {originalFilePath}");
                        }
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"❌ Error saving original bitmap: {ex.Message}");
                    return;
                }
                
                // 2. 썸네일용 저해상도 비트맵 생성 (메모리 절약)
                var sizeInfo = CalculateThumbnailSize();
                var thumbnailWidth = sizeInfo.ThumbnailWidth;
                var thumbnailHeight = sizeInfo.ThumbnailHeight;
                
                Bitmap thumbnailBitmap;
                try
                {
                    // ✅ 투명도 지원: 썸네일 크기로 리사이즈 (약 150x84px)
                    // Format32bppArgb를 사용하여 투명도 지원 (원본 비트맵이 투명도가 있으면 유지)
                    var thumbnailPixelFormat = bitmap.PixelFormat == System.Drawing.Imaging.PixelFormat.Format32bppArgb 
                        ? System.Drawing.Imaging.PixelFormat.Format32bppArgb 
                        : System.Drawing.Imaging.PixelFormat.Format24bppRgb;
                    
                    thumbnailBitmap = new Bitmap((int)thumbnailWidth, (int)thumbnailHeight, thumbnailPixelFormat);
                    using (var graphics = Graphics.FromImage(thumbnailBitmap))
                    {
                        // 투명 배경을 위해 CompositingMode 설정
                        graphics.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                        BitmapHelper.SetHighQualityGraphics(graphics);
                        graphics.DrawImage(bitmap, 0, 0, (int)thumbnailWidth, (int)thumbnailHeight);
                    }
                    System.Diagnostics.Debug.WriteLine($"📐 Created thumbnail: {thumbnailWidth}x{thumbnailHeight} from {bitmap.Width}x{bitmap.Height} (Format: {thumbnailPixelFormat})");
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"❌ Error creating thumbnail: {ex.Message}");
                    return;
                }
                finally
                {
                    // ✅ 썸네일 생성 직후 원본 비트맵 즉시 해제 (메모리 절약)
                    try
                    {
                        bitmap?.Dispose();
                        // bitmap = null; 제거됨 - nullable 경고 방지
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"⚠️ Error disposing original bitmap: {ex.Message}");
                    }
                }
                
                // ✅ 원본 비트맵 해제 후 강력한 GC 실행 (메모리 완전 해제)
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true);
                GC.WaitForPendingFinalizers();
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true);
                
                // 4. 썸네일 비트맵을 BitmapImage로 변환 (메모리 효율적 방식)
                // ✅ BitmapHelper 사용: MemoryStream 없이 직접 변환 (메모리 절약)
                var bitmapImage = BitmapHelper.ConvertToBitmapSource(thumbnailBitmap);
                
                // ✅ BitmapSource 생성 후 즉시 Freeze (메모리 최적화)
                if (bitmapImage.CanFreeze)
                {
                    bitmapImage.Freeze();
                }
                
                // ✅ 썸네일 Bitmap 즉시 해제 (BitmapSource로 변환 완료 후 메모리 절약)
                try
                {
                    thumbnailBitmap?.Dispose();
                    // thumbnailBitmap = null; 제거됨 - nullable 경고 방지
                    System.Diagnostics.Debug.WriteLine("✅ Thumbnail bitmap disposed after BitmapSource conversion");
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"⚠️ Error disposing thumbnail bitmap: {ex.Message}");
                }
                
                // ✅ 썸네일 Bitmap 해제 후 강력한 GC 실행 (메모리 완전 해제)
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true);
                GC.WaitForPendingFinalizers();
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true);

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

                // Create selection number display - subtitle style with white text and black outline
                // Using Grid with multiple TextBlocks to create proper stroke effect
                // ✅ 배경 제거: 모든 버전에서 투명 배경 사용
                var numberGrid = new Grid
                {
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
                    VerticalAlignment = System.Windows.VerticalAlignment.Bottom,
                    Margin = new System.Windows.Thickness(0, 0, 8, 8),
                    Visibility = System.Windows.Visibility.Collapsed,
                    IsHitTestVisible = false, // 마우스 이벤트를 차단하지 않도록 설정
                    Width = 32,
                    Height = 32,
                    Background = System.Windows.Media.Brushes.Transparent  // 배경 없음 (투명)
                };

                // Create black stroke TextBlocks in 8 directions (to simulate outline)
                var strokeOffsets = new[]
                {
                    new System.Windows.Point(0, -1),   // Top
                    new System.Windows.Point(1, -1),   // Top-Right
                    new System.Windows.Point(1, 0),    // Right
                    new System.Windows.Point(1, 1),     // Bottom-Right
                    new System.Windows.Point(0, 1),     // Bottom
                    new System.Windows.Point(-1, 1),    // Bottom-Left
                    new System.Windows.Point(-1, 0),   // Left
                    new System.Windows.Point(-1, -1)    // Top-Left
                };

                // List to store stroke TextBlocks for later text updates
                var strokeTextBlocks = new List<System.Windows.Controls.TextBlock>();

                foreach (var offset in strokeOffsets)
                {
                    var strokeText = new System.Windows.Controls.TextBlock
                    {
                        Text = "", // Will be set when selected
                        FontSize = 20,
                        FontWeight = System.Windows.FontWeights.Bold,
                        Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0, 0, 0)), // Black outline (#000000)
                        HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                        VerticalAlignment = System.Windows.VerticalAlignment.Center,
                        TextAlignment = System.Windows.TextAlignment.Center,
                        RenderTransform = new TranslateTransform(offset.X, offset.Y),
                        IsHitTestVisible = false
                    };
                    numberGrid.Children.Add(strokeText);
                    strokeTextBlocks.Add(strokeText);
                }

                // Create the main white text on top
                var selectionNumber = new System.Windows.Controls.TextBlock
                {
                    Text = "", // Will be set when selected
                    FontSize = 20,
                    FontWeight = System.Windows.FontWeights.Bold,
                    Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(255, 255, 255)), // White text (#FFFFFF)
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                    VerticalAlignment = System.Windows.VerticalAlignment.Center,
                    TextAlignment = System.Windows.TextAlignment.Center,
                    IsHitTestVisible = false
                };
                numberGrid.Children.Add(selectionNumber);

                // Store Grid as FrameworkElement for later updates
                System.Windows.FrameworkElement numberBackground = numberGrid;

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
                
                // ==================== EDIT BUTTON (PALETTE) - Moved to rename position ====================
                var editBtn = CreateEditButton();
                // Edit 버튼을 Rename 버튼 자리로 이동 (Margin 조정: 0, 5, 75, 0)
                editBtn.Margin = new System.Windows.Thickness(0, 5, 75, 0);
                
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
                // 버튼들은 thumbnailGrid에서 제거하고 Canvas에 직접 배치할 예정

                // Container for thumbnail
                var borderContainer = new System.Windows.Controls.Border
                {
                    Child = thumbnailGrid,
                    BorderBrush = System.Windows.Media.Brushes.Transparent,
                    BorderThickness = new System.Windows.Thickness(1),
                    Margin = new System.Windows.Thickness(0),
                    CornerRadius = new System.Windows.CornerRadius(8),
                    Style = _cachedThumbnailBorderStyle
                };
                
                // No filename label - just the thumbnail with border
                borderContainer.Margin = new System.Windows.Thickness(5, 8, 5, 8);

                // ==================== DELETE BUTTON EVENT (SIMPLE!) ====================
                deleteBtn.PreviewMouseLeftButtonDown += (s, e) => {
                    // ✅ 에디터 창이 열려있으면 삭제 차단 (무시)
                    if (_editorWindow != null && _editorWindow.IsVisible)
                    {
                        e.Handled = true;
                        System.Diagnostics.Debug.WriteLine("⚠️ Cannot delete thumbnail - editor window is open");
                        return;
                    }
                    
                    System.Diagnostics.Debug.WriteLine("🗑️ DELETE PreviewMouseLeftButtonDown");
                    e.Handled = true;
                    
                    var idx = _thumbnailBorders.IndexOf(borderContainer);
                    if (idx >= 0) DeleteThumbnail(idx);
                };
                
                deleteBtn.MouseLeftButtonDown += (s, e) => {
                    // ✅ 에디터 창이 열려있으면 삭제 차단 (무시)
                    if (_editorWindow != null && _editorWindow.IsVisible)
                    {
                        e.Handled = true;
                        System.Diagnostics.Debug.WriteLine("⚠️ Cannot delete thumbnail - editor window is open");
                        return;
                    }
                    
                    System.Diagnostics.Debug.WriteLine("🗑️ DELETE MouseLeftButtonDown");
                    e.Handled = true;
                    
                    var idx = _thumbnailBorders.IndexOf(borderContainer);
                    if (idx >= 0) DeleteThumbnail(idx);
                };
                
                deleteBtn.Click += (s, e) => {
                    // ✅ 에디터 창이 열려있으면 삭제 차단 (무시)
                    if (_editorWindow != null && _editorWindow.IsVisible)
                    {
                        e.Handled = true;
                        System.Diagnostics.Debug.WriteLine("⚠️ Cannot delete thumbnail - editor window is open");
                        return;
                    }
                    
                    System.Diagnostics.Debug.WriteLine("🗑️ DELETE Click");
                    e.Handled = true;
                    
                    var idx = _thumbnailBorders.IndexOf(borderContainer);
                    if (idx >= 0) DeleteThumbnail(idx);
                };
                
                deleteBtn.MouseEnter += (s, e) => {
                    deleteBtn.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(255, 255, 80, 80)); // 더 밝은 빨간색
                    System.Diagnostics.Debug.WriteLine("🖱️ DELETE HOVER");
                };
                
                deleteBtn.MouseLeave += (s, e) => {
                    deleteBtn.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(255, 220, 38, 38)); // 원래 빨간색
                };
                
                // ==================== EDIT BUTTON EVENT ====================
                // PreviewMouseLeftButtonDown은 제거 - Click 이벤트만 사용
                
                editBtn.Click += (s, e) => {
                    // ✅ 에디터 창이 이미 열려있으면 편집 버튼 클릭 차단 (무시)
                    if (_editorWindow != null && _editorWindow.IsVisible)
                    {
                        e.Handled = true;
                        System.Diagnostics.Debug.WriteLine("⚠️ Cannot open editor - editor window is already open");
                        return;
                    }
                    
                    System.Diagnostics.Debug.WriteLine("🎨 EDIT Click");
                    e.Handled = true;
                    
                    // ✅ 썸네일 선택 및 포커스 초기화
                    ClearAllSelections();
                    System.Diagnostics.Debug.WriteLine("🎨 Cleared all thumbnail selections before opening editor");
                    
                    var idx = _thumbnailBorders.IndexOf(borderContainer);
                    if (idx >= 0 && idx < _thumbnailFilePaths.Count)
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
                        
                        // ★★★★★★★★★★★★★★★★★★★★★★★
                        // ★ 파일 잠금 방지: 파일을 전혀 읽지 않고 파일 경로만 전달 ★
                        // ★ EditorWindow가 직접 파일에서 로드하도록 함 ★
                        // ★★★★★★★★★★★★★★★★★★★★★★★
                        string? originalFilePath = _thumbnailFilePaths[idx];
                        
                        // 파일 존재 여부 확인
                        if (string.IsNullOrEmpty(originalFilePath) || !File.Exists(originalFilePath))
                        {
                            System.Diagnostics.Debug.WriteLine($"❌ Original file not found for editor (index {idx})");
                            System.Windows.MessageBox.Show(
                                "원본 이미지 파일을 찾을 수 없습니다. 이미지가 삭제되었거나 이동되었을 수 있습니다.",
                                "파일을 찾을 수 없음",
                                System.Windows.MessageBoxButton.OK,
                                System.Windows.MessageBoxImage.Warning);
                            return;
                        }
                        
                        // 파일 경로만 전달 (EditorWindow가 직접 파일에서 로드)
                        // 임시 Bitmap을 생성하지 않음 (파일 잠금 방지)
                        try
                        {
                            // ★★★★★★★★★★★★★★★★★★★★★★★
                            // ★ 파일 잠금 방지: 파일을 전혀 읽지 않고 파일 경로만 전달 ★
                            // ★ EditorWindow가 직접 파일에서 로드하도록 함 ★
                            // ★★★★★★★★★★★★★★★★★★★★★★★
                            // 임시 Bitmap 생성 (EditorWindow 생성자에서 필요하지만, 파일 경로가 있으면 사용 안 함)
                            // 썸네일 비트맵이 있으면 사용 (메모리에서만), 없으면 더미 생성
                            Bitmap? tempBitmap = null;
                            try
                            {
                                System.Drawing.Bitmap? thumbnailBitmap = idx < _thumbnailBitmaps.Count
                                    ? _thumbnailBitmaps[idx]
                                    : null;

                                if (thumbnailBitmap != null)
                                {
                                    // 썸네일 비트맵 사용 (파일 경로가 있으면 EditorWindow가 파일에서 직접 로드하므로 사용 안 됨)
                                    tempBitmap = (System.Drawing.Bitmap)thumbnailBitmap.Clone();
                                }
                                else
                                {
                                    // 더미 Bitmap 생성 (1x1)
                                    tempBitmap = new Bitmap(1, 1);
                                }
                                
                                // 파일 경로 전달 (EditorWindow가 파일에서 직접 로드)
                                OpenEditorWindow(tempBitmap, originalFilePath);
                                FileLogger.Log($"✅ [OpenEditorWindow] 파일 경로 전달: {originalFilePath}");
                                
                                // 임시 Bitmap 즉시 Dispose (파일 핸들 해제)
                                if (tempBitmap != null)
                                {
                                    tempBitmap.Dispose();
                                    tempBitmap = null;
                                }
                            }
                            catch (Exception ex)
                            {
                                if (tempBitmap != null)
                                {
                                    tempBitmap.Dispose();
                                    tempBitmap = null;
                                }
                                FileLogger.Log($"❌ Failed to prepare temp bitmap: {ex.Message}");
                                throw;
                            }
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"❌ Error opening editor: {ex.Message}");
                            System.Diagnostics.Debug.WriteLine($"   스택 트레이스: {ex.StackTrace}");
                            FileLogger.Log($"❌ Error opening editor: {ex.Message}");
                            return;
                        }
                    }
                };
                
                editBtn.MouseEnter += (s, e) => {
                    editBtn.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(255, 52, 211, 153)); // 더 밝은 초록색
                    
                    // ✅ 에디터 버튼에 마우스를 올리면 썸네일 선택 초기화
                    ClearAllSelections();
                    System.Diagnostics.Debug.WriteLine("🎨 Edit button hovered - cleared thumbnail selections");
                };
                
                editBtn.MouseLeave += (s, e) => {
                    editBtn.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(255, 34, 197, 94)); // 원래 초록색
                };

                // ✅ 썸네일 추가 전에 기존 선택된 Border 객체들을 직접 찾아서 클리어 (인덱스 변경 전)
                // Border 객체의 Style을 확인해서 선택된 스타일인 것들을 클리어
                for (int i = 0; i < _thumbnailBorders.Count; i++)
                {
                    if (_thumbnailBorders[i].Style == _cachedSelectedThumbnailBorderStyle)
                    {
                        _thumbnailBorders[i].Style = _cachedThumbnailBorderStyle;
                        _thumbnailBorders[i].BorderBrush = System.Windows.Media.Brushes.Transparent;
                        _thumbnailBorders[i].BorderThickness = new System.Windows.Thickness(1);
                        _thumbnailBorders[i].Effect = null;
                        System.Diagnostics.Debug.WriteLine($"🧹 Cleared selection for Border object at index {i} before insert");
                    }
                }
                
                // Add borderContainer to the list for selection management (최신 것이 맨 앞에)
                _thumbnailBorders.Insert(0, borderContainer);
                _thumbnailFilePaths.Insert(0, originalFilePath ?? ""); // 원본 파일 경로 저장
                _thumbnailBitmaps.Insert(0, null); // ✅ 메모리 최적화: Bitmap은 해제했으므로 null 저장 (원본 파일에서 필요시 로드)
                
                // Log memory usage after adding new bitmap
                LogMemoryUsage($"After Adding Bitmap #{_thumbnailBitmaps.Count}");
                
                // ✅ 썸네일이 많을 때 주기적 메모리 정리 (10개 이상일 때)
                if (_thumbnailBorders.Count >= 10 && _thumbnailBorders.Count % 10 == 0)
                {
                    System.Threading.Tasks.Task.Delay(100).ContinueWith(_ =>
                    {
                        var memoryBefore = GC.GetTotalMemory(false) / 1024 / 1024;
                        if (memoryBefore > 300) // 300MB 이상일 때만 실행
                        {
                            System.Diagnostics.Debug.WriteLine($"🧹 Periodic cleanup at {_thumbnailBorders.Count} thumbnails: {memoryBefore}MB → ...");
                            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true);
                            GC.WaitForPendingFinalizers();
                            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true);
                            var memoryAfter = GC.GetTotalMemory(false) / 1024 / 1024;
                            System.Diagnostics.Debug.WriteLine($"✅ Periodic cleanup: {memoryBefore}MB → {memoryAfter}MB");
                        }
                    });
                }
                
                // Add selection number controls to the lists (최신 것이 맨 앞에)
                _selectionNumberBackgrounds.Insert(0, numberBackground);
                _selectionNumbers.Insert(0, selectionNumber);
                
                // 버튼들을 Canvas에 직접 추가 (Border 밖으로)
                // 순서: Edit (왼쪽) → Delete (오른쪽)
                _thumbnailEditButtons.Insert(0, editBtn);
                _thumbnailDeleteButtons.Insert(0, deleteBtn);
                
                // 버튼들을 Canvas에 추가 (나중에 위치는 UpdateThumbnailPositions에서 설정)
                CapturedImagesPanel.Children.Add(editBtn);
                CapturedImagesPanel.Children.Add(deleteBtn);
                System.Windows.Controls.Panel.SetZIndex(editBtn, 2000);
                
                // 초기 상태: 버튼들을 숨김
                editBtn.Visibility = System.Windows.Visibility.Collapsed;
                deleteBtn.Visibility = System.Windows.Visibility.Collapsed;
                
                // 썸네일 호버 시 버튼 표시/숨김 (지연 표시)
                borderContainer.MouseEnter += (s, e) => {
                    // ✅ 에디터 창이 열려있으면 호버 기능 차단 (무시)
                    if (_editorWindow != null && _editorWindow.IsVisible)
                    {
                        return;
                    }
                    
                    var idx = _thumbnailBorders.IndexOf(borderContainer);
                    if (idx >= 0 && idx < _thumbnailEditButtons.Count && idx < _thumbnailDeleteButtons.Count)
                    {
                        // 선택된 썸네일이거나 드래그 중이면 호버 버튼 표시하지 않음
                        if (_selectedThumbnailIndices.Contains(idx) || _isDraggingThumbnail)
                        {
                            System.Diagnostics.Debug.WriteLine($"🚫 Hover disabled - Selected: {_selectedThumbnailIndices.Contains(idx)}, Dragging: {_isDraggingThumbnail}");
                            return;
                        }
                        
                        // 숨김 타이머 취소 (호버 중이면 숨김 취소)
                        if (_thumbnailHoverHideTimers.ContainsKey(idx))
                        {
                            _thumbnailHoverHideTimers[idx].Stop();
                            _thumbnailHoverHideTimers[idx].Tick -= (timerSender, timerArgs) => { };
                            _thumbnailHoverHideTimers.Remove(idx);
                        }
                        
                        // 이미 버튼이 표시되어 있으면 추가 작업 불필요
                        if (_thumbnailEditButtons[idx].Visibility == System.Windows.Visibility.Visible &&
                            _thumbnailDeleteButtons[idx].Visibility == System.Windows.Visibility.Visible)
                        {
                            return;
                        }
                        
                        // 기존 표시 타이머가 있으면 취소
                        if (_thumbnailHoverShowTimers.ContainsKey(idx))
                        {
                            _thumbnailHoverShowTimers[idx].Stop();
                            _thumbnailHoverShowTimers[idx].Tick -= (timerSender, timerArgs) => { };
                            _thumbnailHoverShowTimers.Remove(idx);
                        }
                        
                        // 새로운 표시 타이머 시작 (일정 시간 후 표시)
                        var showTimer = new System.Windows.Threading.DispatcherTimer
                        {
                            Interval = System.TimeSpan.FromMilliseconds(HOVER_SHOW_DELAY_MS)
                        };
                        
                        int timerIdx = idx; // 클로저를 위한 로컬 변수
                        showTimer.Tick += (timerSender, timerArgs) => {
                            showTimer.Stop();
                            showTimer.Tick -= (sender, args) => { };
                            
                            // 타이머 완료 시 버튼 표시 (다시 호버되지 않았거나 선택되지 않았으면)
                            if (timerIdx >= 0 && timerIdx < _thumbnailEditButtons.Count && timerIdx < _thumbnailDeleteButtons.Count)
                            {
                                // 다시 확인: 선택되지 않았고 드래그 중이 아니면 표시
                                if (!_selectedThumbnailIndices.Contains(timerIdx) && !_isDraggingThumbnail)
                                {
                                    _thumbnailEditButtons[timerIdx].Visibility = System.Windows.Visibility.Visible;
                                    _thumbnailDeleteButtons[timerIdx].Visibility = System.Windows.Visibility.Visible;
                                    System.Diagnostics.Debug.WriteLine($"✅ Hover buttons shown after {HOVER_SHOW_DELAY_MS}ms delay for thumbnail {timerIdx}");
                                }
                            }
                            
                            _thumbnailHoverShowTimers.Remove(timerIdx);
                        };
                        
                        _thumbnailHoverShowTimers[idx] = showTimer;
                        showTimer.Start();
                    }
                };
                
                borderContainer.MouseLeave += (s, e) => {
                    // ✅ 에디터 창이 열려있으면 호버 기능 차단 (무시)
                    if (_editorWindow != null && _editorWindow.IsVisible)
                    {
                        return;
                    }
                    
                    var idx = _thumbnailBorders.IndexOf(borderContainer);
                    if (idx >= 0 && idx < _thumbnailEditButtons.Count && idx < _thumbnailDeleteButtons.Count)
                    {
                        // 버튼 위에 마우스가 있는지 확인 (버튼 위에 있으면 숨기지 않음)
                        var editBtn = _thumbnailEditButtons[idx];
                        var deleteBtn = _thumbnailDeleteButtons[idx];
                        
                        var mousePos = System.Windows.Input.Mouse.GetPosition(CapturedImagesPanel);
                        var editLeft = System.Windows.Controls.Canvas.GetLeft(editBtn);
                        var editTop = System.Windows.Controls.Canvas.GetTop(editBtn);
                        var deleteLeft = System.Windows.Controls.Canvas.GetLeft(deleteBtn);
                        var deleteTop = System.Windows.Controls.Canvas.GetTop(deleteBtn);
                        
                        var editBtnBounds = new System.Windows.Rect(
                            !double.IsNaN(editLeft) ? editLeft : 0,
                            !double.IsNaN(editTop) ? editTop : 0,
                            editBtn.ActualWidth,
                            editBtn.ActualHeight
                        );
                        var deleteBtnBounds = new System.Windows.Rect(
                            !double.IsNaN(deleteLeft) ? deleteLeft : 0,
                            !double.IsNaN(deleteTop) ? deleteTop : 0,
                            deleteBtn.ActualWidth,
                            deleteBtn.ActualHeight
                        );
                        
                        // 버튼 위에 있으면 즉시 숨기지 않음
                        if (!editBtnBounds.Contains(mousePos) && !deleteBtnBounds.Contains(mousePos))
                        {
                            // 표시 타이머 취소 (마우스가 떠났으므로 더 이상 표시하지 않음)
                            if (_thumbnailHoverShowTimers.ContainsKey(idx))
                            {
                                _thumbnailHoverShowTimers[idx].Stop();
                                _thumbnailHoverShowTimers[idx].Tick -= (timerSender, timerArgs) => { };
                                _thumbnailHoverShowTimers.Remove(idx);
                            }
                            
                            // 버튼이 표시되어 있지 않으면 숨김 타이머 시작 불필요
                            if (_thumbnailEditButtons[idx].Visibility != System.Windows.Visibility.Visible &&
                                _thumbnailDeleteButtons[idx].Visibility != System.Windows.Visibility.Visible)
                            {
                                return; // 이미 숨겨져 있음
                            }
                            
                            // 기존 숨김 타이머가 있으면 취소
                            if (_thumbnailHoverHideTimers.ContainsKey(idx))
                            {
                                _thumbnailHoverHideTimers[idx].Stop();
                                _thumbnailHoverHideTimers[idx].Tick -= (timerSender, timerArgs) => { };
                                _thumbnailHoverHideTimers.Remove(idx);
                            }
                            
                            // 새로운 숨김 타이머 시작 (지연 후 숨김)
                            var hideTimer = new System.Windows.Threading.DispatcherTimer
                            {
                                Interval = System.TimeSpan.FromMilliseconds(HOVER_HIDE_DELAY_MS)
                            };
                            
                            int timerIdx = idx; // 클로저를 위한 로컬 변수
                            hideTimer.Tick += (timerSender, timerArgs) => {
                                hideTimer.Stop();
                                hideTimer.Tick -= (sender, args) => { };
                                
                                // 타이머 완료 시 버튼 숨김 (다시 호버되지 않았으면)
                                if (timerIdx >= 0 && timerIdx < _thumbnailEditButtons.Count && timerIdx < _thumbnailDeleteButtons.Count)
                                {
                                    // 다시 마우스 위치 확인 (타이머 진행 중 다시 호버되었을 수 있음)
                                    var currentMousePos = System.Windows.Input.Mouse.GetPosition(CapturedImagesPanel);
                                    var currentEditLeft = System.Windows.Controls.Canvas.GetLeft(_thumbnailEditButtons[timerIdx]);
                                    var currentEditTop = System.Windows.Controls.Canvas.GetTop(_thumbnailEditButtons[timerIdx]);
                                    var currentDeleteLeft = System.Windows.Controls.Canvas.GetLeft(_thumbnailDeleteButtons[timerIdx]);
                                    var currentDeleteTop = System.Windows.Controls.Canvas.GetTop(_thumbnailDeleteButtons[timerIdx]);
                                    
                                    var currentEditBtnBounds = new System.Windows.Rect(
                                        !double.IsNaN(currentEditLeft) ? currentEditLeft : 0,
                                        !double.IsNaN(currentEditTop) ? currentEditTop : 0,
                                        _thumbnailEditButtons[timerIdx].ActualWidth,
                                        _thumbnailEditButtons[timerIdx].ActualHeight
                                    );
                                    var currentDeleteBtnBounds = new System.Windows.Rect(
                                        !double.IsNaN(currentDeleteLeft) ? currentDeleteLeft : 0,
                                        !double.IsNaN(currentDeleteTop) ? currentDeleteTop : 0,
                                        _thumbnailDeleteButtons[timerIdx].ActualWidth,
                                        _thumbnailDeleteButtons[timerIdx].ActualHeight
                                    );
                                    
                                    var borderLeft = System.Windows.Controls.Canvas.GetLeft(_thumbnailBorders[timerIdx]);
                                    var borderTop = System.Windows.Controls.Canvas.GetTop(_thumbnailBorders[timerIdx]);
                                    var borderContainerBounds = new System.Windows.Rect(
                                        !double.IsNaN(borderLeft) ? borderLeft : 0,
                                        !double.IsNaN(borderTop) ? borderTop : 0,
                                        _thumbnailBorders[timerIdx].ActualWidth,
                                        _thumbnailBorders[timerIdx].ActualHeight
                                    );
                                    
                                    // 썸네일이나 버튼 위에 마우스가 없으면 숨김
                                    if (!borderContainerBounds.Contains(currentMousePos) && 
                                        !currentEditBtnBounds.Contains(currentMousePos) && 
                                        !currentDeleteBtnBounds.Contains(currentMousePos))
                                    {
                                        _thumbnailEditButtons[timerIdx].Visibility = System.Windows.Visibility.Collapsed;
                                        _thumbnailDeleteButtons[timerIdx].Visibility = System.Windows.Visibility.Collapsed;
                                    }
                                }
                                
                                _thumbnailHoverHideTimers.Remove(timerIdx);
                            };
                            
                            _thumbnailHoverHideTimers[idx] = hideTimer;
                            hideTimer.Start();
                        }
                    }
                };
                
                // 버튼 위에 마우스가 있을 때도 호버 효과 유지
                editBtn.MouseEnter += (s, e) => {
                    var idx = _thumbnailEditButtons.IndexOf(editBtn);
                    if (idx >= 0 && idx < _thumbnailDeleteButtons.Count && idx < _thumbnailBorders.Count)
                    {
                        // 선택된 썸네일이거나 드래그 중이면 호버 버튼 표시하지 않음
                        if (_selectedThumbnailIndices.Contains(idx) || _isDraggingThumbnail)
                        {
                            System.Diagnostics.Debug.WriteLine($"🚫 Edit button hover disabled - Selected: {_selectedThumbnailIndices.Contains(idx)}, Dragging: {_isDraggingThumbnail}");
                            return;
                        }
                        
                        // 연한 파란색 호버 효과 유지 (버튼으로 이동해도 호버 효과 유지)
                        if (!_selectedThumbnailIndices.Contains(idx))
                        {
                            var border = _thumbnailBorders[idx];
                            border.BorderBrush = _cachedBlueBrush;
                            border.BorderThickness = _cachedThickness4;
                            border.Effect = new System.Windows.Media.Effects.DropShadowEffect
                            {
                                Color = System.Windows.Media.Color.FromArgb(255, 59, 130, 246),
                                BlurRadius = 8,
                                ShadowDepth = 0,
                                Opacity = 0.7
                            };
                        }
                        // thumbnailGrid에서 hoverOverlay 찾기 (ZIndex 5인 Border)
                        var overlay = thumbnailGrid.Children.Cast<System.Windows.UIElement>()
                            .FirstOrDefault(c => System.Windows.Controls.Panel.GetZIndex(c) == 5 && c is System.Windows.Controls.Border);
                        if (overlay is System.Windows.Controls.Border hoverOverlayBorder)
                        {
                            hoverOverlayBorder.Background = _cachedBlueOverlayBrush;
                        }
                        
                        // 숨김 타이머 취소 (버튼 위에 마우스가 있으면 숨김 취소)
                        if (_thumbnailHoverHideTimers.ContainsKey(idx))
                        {
                            _thumbnailHoverHideTimers[idx].Stop();
                            _thumbnailHoverHideTimers[idx].Tick -= (timerSender, timerArgs) => { };
                            _thumbnailHoverHideTimers.Remove(idx);
                        }
                        
                        // 표시 타이머 취소 (이미 버튼 위에 있으므로)
                        if (_thumbnailHoverShowTimers.ContainsKey(idx))
                        {
                            _thumbnailHoverShowTimers[idx].Stop();
                            _thumbnailHoverShowTimers[idx].Tick -= (timerSender, timerArgs) => { };
                            _thumbnailHoverShowTimers.Remove(idx);
                        }
                        
                        _thumbnailEditButtons[idx].Visibility = System.Windows.Visibility.Visible;
                        _thumbnailDeleteButtons[idx].Visibility = System.Windows.Visibility.Visible;
                    }
                };
                
                deleteBtn.MouseEnter += (s, e) => {
                    var idx = _thumbnailDeleteButtons.IndexOf(deleteBtn);
                    if (idx >= 0 && idx < _thumbnailEditButtons.Count && idx < _thumbnailBorders.Count)
                    {
                        // 선택된 썸네일이거나 드래그 중이면 호버 버튼 표시하지 않음
                        if (_selectedThumbnailIndices.Contains(idx) || _isDraggingThumbnail)
                        {
                            System.Diagnostics.Debug.WriteLine($"🚫 Delete button hover disabled - Selected: {_selectedThumbnailIndices.Contains(idx)}, Dragging: {_isDraggingThumbnail}");
                            return;
                        }
                        
                        // 연한 파란색 호버 효과 유지 (버튼으로 이동해도 호버 효과 유지)
                        if (!_selectedThumbnailIndices.Contains(idx))
                        {
                            var border = _thumbnailBorders[idx];
                            border.BorderBrush = _cachedBlueBrush;
                            border.BorderThickness = _cachedThickness4;
                            border.Effect = new System.Windows.Media.Effects.DropShadowEffect
                            {
                                Color = System.Windows.Media.Color.FromArgb(255, 59, 130, 246),
                                BlurRadius = 8,
                                ShadowDepth = 0,
                                Opacity = 0.7
                            };
                        }
                        // thumbnailGrid에서 hoverOverlay 찾기 (ZIndex 5인 Border)
                        var overlay = thumbnailGrid.Children.Cast<System.Windows.UIElement>()
                            .FirstOrDefault(c => System.Windows.Controls.Panel.GetZIndex(c) == 5 && c is System.Windows.Controls.Border);
                        if (overlay is System.Windows.Controls.Border hoverOverlayBorder)
                        {
                            hoverOverlayBorder.Background = _cachedBlueOverlayBrush;
                        }
                        
                        // 숨김 타이머 취소 (버튼 위에 마우스가 있으면 숨김 취소)
                        if (_thumbnailHoverHideTimers.ContainsKey(idx))
                        {
                            _thumbnailHoverHideTimers[idx].Stop();
                            _thumbnailHoverHideTimers[idx].Tick -= (timerSender, timerArgs) => { };
                            _thumbnailHoverHideTimers.Remove(idx);
                        }
                        
                        // 표시 타이머 취소 (이미 버튼 위에 있으므로)
                        if (_thumbnailHoverShowTimers.ContainsKey(idx))
                        {
                            _thumbnailHoverShowTimers[idx].Stop();
                            _thumbnailHoverShowTimers[idx].Tick -= (timerSender, timerArgs) => { };
                            _thumbnailHoverShowTimers.Remove(idx);
                        }
                        
                        _thumbnailEditButtons[idx].Visibility = System.Windows.Visibility.Visible;
                        _thumbnailDeleteButtons[idx].Visibility = System.Windows.Visibility.Visible;
                    }
                };
                
                // 버튼에서 마우스가 떠날 때 숨김 (썸네일 위에 있지 않으면 지연 후)
                editBtn.MouseLeave += (s, e) => {
                    var idx = _thumbnailEditButtons.IndexOf(editBtn);
                    if (idx >= 0 && idx < _thumbnailBorders.Count)
                    {
                        var mousePos = System.Windows.Input.Mouse.GetPosition(CapturedImagesPanel);
                        var borderLeft = System.Windows.Controls.Canvas.GetLeft(_thumbnailBorders[idx]);
                        var borderTop = System.Windows.Controls.Canvas.GetTop(_thumbnailBorders[idx]);
                        var borderContainerBounds = new System.Windows.Rect(
                            !double.IsNaN(borderLeft) ? borderLeft : 0,
                            !double.IsNaN(borderTop) ? borderTop : 0,
                            _thumbnailBorders[idx].ActualWidth,
                            _thumbnailBorders[idx].ActualHeight
                        );
                        
                        // 썸네일 위에 없으면 지연 후 숨김
                        if (!borderContainerBounds.Contains(mousePos))
                        {
                            // 연한 파란색 호버 효과 제거 (썸네일 위에 없으면)
                            if (!_selectedThumbnailIndices.Contains(idx))
                            {
                                var border = _thumbnailBorders[idx];
                                border.BorderBrush = System.Windows.Media.Brushes.Transparent;
                                border.BorderThickness = _cachedThickness1;
                                border.Effect = null;
                            }
                            // thumbnailGrid에서 hoverOverlay 찾기 (ZIndex 5인 Border)
                            var overlay = thumbnailGrid.Children.Cast<System.Windows.UIElement>()
                                .FirstOrDefault(c => System.Windows.Controls.Panel.GetZIndex(c) == 5 && c is System.Windows.Controls.Border);
                            if (overlay is System.Windows.Controls.Border hoverOverlayBorder)
                            {
                                hoverOverlayBorder.Background = System.Windows.Media.Brushes.Transparent;
                            }
                            
                            // 표시 타이머 취소 (마우스가 떠났으므로 더 이상 표시하지 않음)
                            if (_thumbnailHoverShowTimers.ContainsKey(idx))
                            {
                                _thumbnailHoverShowTimers[idx].Stop();
                                _thumbnailHoverShowTimers[idx].Tick -= (timerSender, timerArgs) => { };
                                _thumbnailHoverShowTimers.Remove(idx);
                            }
                            
                            // 버튼이 표시되어 있지 않으면 숨김 타이머 시작 불필요
                            if (_thumbnailEditButtons[idx].Visibility != System.Windows.Visibility.Visible &&
                                _thumbnailDeleteButtons[idx].Visibility != System.Windows.Visibility.Visible)
                            {
                                return; // 이미 숨겨져 있음
                            }
                            
                            // 기존 숨김 타이머가 있으면 취소
                            if (_thumbnailHoverHideTimers.ContainsKey(idx))
                            {
                                _thumbnailHoverHideTimers[idx].Stop();
                                _thumbnailHoverHideTimers[idx].Tick -= (timerSender, timerArgs) => { };
                                _thumbnailHoverHideTimers.Remove(idx);
                            }
                            
                            // 새로운 숨김 타이머 시작 (지연 후 숨김)
                            var hideTimer = new System.Windows.Threading.DispatcherTimer
                            {
                                Interval = System.TimeSpan.FromMilliseconds(HOVER_HIDE_DELAY_MS)
                            };
                            
                            int timerIdx = idx; // 클로저를 위한 로컬 변수
                            hideTimer.Tick += (timerSender, timerArgs) => {
                                hideTimer.Stop();
                                hideTimer.Tick -= (sender, args) => { };
                                
                                if (timerIdx >= 0 && timerIdx < _thumbnailEditButtons.Count && timerIdx < _thumbnailDeleteButtons.Count)
                                {
                                    // 다시 마우스 위치 확인
                                    var currentMousePos = System.Windows.Input.Mouse.GetPosition(CapturedImagesPanel);
                                    var currentBorderLeft = System.Windows.Controls.Canvas.GetLeft(_thumbnailBorders[timerIdx]);
                                    var currentBorderTop = System.Windows.Controls.Canvas.GetTop(_thumbnailBorders[timerIdx]);
                                    var currentBorderBounds = new System.Windows.Rect(
                                        !double.IsNaN(currentBorderLeft) ? currentBorderLeft : 0,
                                        !double.IsNaN(currentBorderTop) ? currentBorderTop : 0,
                                        _thumbnailBorders[timerIdx].ActualWidth,
                                        _thumbnailBorders[timerIdx].ActualHeight
                                    );
                                    
                                    if (!currentBorderBounds.Contains(currentMousePos))
                                    {
                                        _thumbnailEditButtons[timerIdx].Visibility = System.Windows.Visibility.Collapsed;
                                        _thumbnailDeleteButtons[timerIdx].Visibility = System.Windows.Visibility.Collapsed;
                                        
                                        // 호버 효과도 제거
                                        if (!_selectedThumbnailIndices.Contains(timerIdx))
                                        {
                                            var border = _thumbnailBorders[timerIdx];
                                            border.BorderBrush = System.Windows.Media.Brushes.Transparent;
                                            border.BorderThickness = _cachedThickness1;
                                            border.Effect = null;
                                        }
                                        // thumbnailGrid에서 hoverOverlay 찾기 (ZIndex 5인 Border)
                                        var overlay = thumbnailGrid.Children.Cast<System.Windows.UIElement>()
                                            .FirstOrDefault(c => System.Windows.Controls.Panel.GetZIndex(c) == 5 && c is System.Windows.Controls.Border);
                                        if (overlay is System.Windows.Controls.Border hoverOverlayBorder)
                                        {
                                            hoverOverlayBorder.Background = System.Windows.Media.Brushes.Transparent;
                                        }
                                    }
                                }
                                
                                _thumbnailHoverHideTimers.Remove(timerIdx);
                            };
                            
                            _thumbnailHoverHideTimers[idx] = hideTimer;
                            hideTimer.Start();
                        }
                    }
                };
                
                deleteBtn.MouseLeave += (s, e) => {
                    var idx = _thumbnailDeleteButtons.IndexOf(deleteBtn);
                    if (idx >= 0 && idx < _thumbnailBorders.Count)
                    {
                        var mousePos = System.Windows.Input.Mouse.GetPosition(CapturedImagesPanel);
                        var borderLeft = System.Windows.Controls.Canvas.GetLeft(_thumbnailBorders[idx]);
                        var borderTop = System.Windows.Controls.Canvas.GetTop(_thumbnailBorders[idx]);
                        var borderContainerBounds = new System.Windows.Rect(
                            !double.IsNaN(borderLeft) ? borderLeft : 0,
                            !double.IsNaN(borderTop) ? borderTop : 0,
                            _thumbnailBorders[idx].ActualWidth,
                            _thumbnailBorders[idx].ActualHeight
                        );
                        
                        // 썸네일 위에 없으면 지연 후 숨김
                        if (!borderContainerBounds.Contains(mousePos))
                        {
                            // 연한 파란색 호버 효과 제거 (썸네일 위에 없으면)
                            if (!_selectedThumbnailIndices.Contains(idx))
                            {
                                var border = _thumbnailBorders[idx];
                                border.BorderBrush = System.Windows.Media.Brushes.Transparent;
                                border.BorderThickness = _cachedThickness1;
                                border.Effect = null;
                            }
                            // thumbnailGrid에서 hoverOverlay 찾기 (ZIndex 5인 Border)
                            var overlay = thumbnailGrid.Children.Cast<System.Windows.UIElement>()
                                .FirstOrDefault(c => System.Windows.Controls.Panel.GetZIndex(c) == 5 && c is System.Windows.Controls.Border);
                            if (overlay is System.Windows.Controls.Border hoverOverlayBorder)
                            {
                                hoverOverlayBorder.Background = System.Windows.Media.Brushes.Transparent;
                            }
                            
                            // 표시 타이머 취소 (마우스가 떠났으므로 더 이상 표시하지 않음)
                            if (_thumbnailHoverShowTimers.ContainsKey(idx))
                            {
                                _thumbnailHoverShowTimers[idx].Stop();
                                _thumbnailHoverShowTimers[idx].Tick -= (timerSender, timerArgs) => { };
                                _thumbnailHoverShowTimers.Remove(idx);
                            }
                            
                            // 버튼이 표시되어 있지 않으면 숨김 타이머 시작 불필요
                            if (_thumbnailEditButtons[idx].Visibility != System.Windows.Visibility.Visible &&
                                _thumbnailDeleteButtons[idx].Visibility != System.Windows.Visibility.Visible)
                            {
                                return; // 이미 숨겨져 있음
                            }
                            
                            // 기존 숨김 타이머가 있으면 취소
                            if (_thumbnailHoverHideTimers.ContainsKey(idx))
                            {
                                _thumbnailHoverHideTimers[idx].Stop();
                                _thumbnailHoverHideTimers[idx].Tick -= (timerSender, timerArgs) => { };
                                _thumbnailHoverHideTimers.Remove(idx);
                            }
                            
                            // 새로운 숨김 타이머 시작 (지연 후 숨김)
                            var hideTimer = new System.Windows.Threading.DispatcherTimer
                            {
                                Interval = System.TimeSpan.FromMilliseconds(HOVER_HIDE_DELAY_MS)
                            };
                            
                            int timerIdx = idx; // 클로저를 위한 로컬 변수
                            hideTimer.Tick += (timerSender, timerArgs) => {
                                hideTimer.Stop();
                                hideTimer.Tick -= (sender, args) => { };
                                
                                if (timerIdx >= 0 && timerIdx < _thumbnailEditButtons.Count && timerIdx < _thumbnailDeleteButtons.Count)
                                {
                                    // 다시 마우스 위치 확인
                                    var currentMousePos = System.Windows.Input.Mouse.GetPosition(CapturedImagesPanel);
                                    var currentBorderLeft = System.Windows.Controls.Canvas.GetLeft(_thumbnailBorders[timerIdx]);
                                    var currentBorderTop = System.Windows.Controls.Canvas.GetTop(_thumbnailBorders[timerIdx]);
                                    var currentBorderBounds = new System.Windows.Rect(
                                        !double.IsNaN(currentBorderLeft) ? currentBorderLeft : 0,
                                        !double.IsNaN(currentBorderTop) ? currentBorderTop : 0,
                                        _thumbnailBorders[timerIdx].ActualWidth,
                                        _thumbnailBorders[timerIdx].ActualHeight
                                    );
                                    
                                    if (!currentBorderBounds.Contains(currentMousePos))
                                    {
                                        _thumbnailEditButtons[timerIdx].Visibility = System.Windows.Visibility.Collapsed;
                                        _thumbnailDeleteButtons[timerIdx].Visibility = System.Windows.Visibility.Collapsed;
                                        
                                        // 호버 효과도 제거
                                        if (!_selectedThumbnailIndices.Contains(timerIdx))
                                        {
                                            var border = _thumbnailBorders[timerIdx];
                                            border.BorderBrush = System.Windows.Media.Brushes.Transparent;
                                            border.BorderThickness = _cachedThickness1;
                                            border.Effect = null;
                                        }
                                        // thumbnailGrid에서 hoverOverlay 찾기 (ZIndex 5인 Border)
                                        var overlay = thumbnailGrid.Children.Cast<System.Windows.UIElement>()
                                            .FirstOrDefault(c => System.Windows.Controls.Panel.GetZIndex(c) == 5 && c is System.Windows.Controls.Border);
                                        if (overlay is System.Windows.Controls.Border hoverOverlayBorder)
                                        {
                                            hoverOverlayBorder.Background = System.Windows.Media.Brushes.Transparent;
                                        }
                                    }
                                }
                                
                                _thumbnailHoverHideTimers.Remove(timerIdx);
                            };
                            
                            _thumbnailHoverHideTimers[idx] = hideTimer;
                            hideTimer.Start();
                        }
                    }
                };
                System.Windows.Controls.Panel.SetZIndex(deleteBtn, 2000);
                
#if DEBUG
                // 디버그 정보 출력
                var currentIndex = _selectionNumberBackgrounds.Count - 1;
                System.Diagnostics.Debug.WriteLine($"🔢 Created thumbnail {currentIndex} - Backgrounds: {_selectionNumberBackgrounds.Count}, Numbers: {_selectionNumbers.Count}");
#endif

                // Set cursor to hand to indicate draggable
                newImage.Cursor = System.Windows.Input.Cursors.Hand;
                newImage.AllowDrop = true;
                
                // Create a semi-transparent overlay for hover effect
                var hoverOverlay = new System.Windows.Controls.Border
                {
                    Background = System.Windows.Media.Brushes.Transparent, // Start transparent (reuse static brush)
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch,
                    VerticalAlignment = System.Windows.VerticalAlignment.Stretch,
                    IsHitTestVisible = false,
                    CornerRadius = new System.Windows.CornerRadius(8)
                };
                thumbnailGrid.Children.Add(hoverOverlay);
                System.Windows.Controls.Panel.SetZIndex(hoverOverlay, 5);
                
                // Add visual feedback for better UX - show overlay on hover
                borderContainer.MouseEnter += (s, e) => {
                    // ✅ 에디터 창이 열려있으면 호버 기능 차단 (무시)
                    if (_editorWindow != null && _editorWindow.IsVisible)
                    {
                        return;
                    }
                    
                    var idx = _thumbnailBorders.IndexOf(borderContainer);
                    
                    // ✅ 선택된 썸네일은 호버 시에도 변화 없음 (단순화)
                    if (_selectedThumbnailIndices.Contains(idx))
                    {
                        // 선택된 썸네일은 호버 시에도 기본 선택 상태 유지 (변화 없음)
                        // 이미 SelectThumbnail에서 설정된 상태 그대로 유지
                    }
                    else
                    {
                        // 선택 안 된 썸네일은 파란색으로 표시 (드래그 가능 표시) + 그림자 효과
                        borderContainer.BorderBrush = _cachedBlueBrush; // Reuse cached brush
                        borderContainer.BorderThickness = _cachedThickness4; // Reuse cached thickness
                        borderContainer.Effect = new System.Windows.Media.Effects.DropShadowEffect
                        {
                            Color = System.Windows.Media.Color.FromArgb(255, 59, 130, 246),
                            BlurRadius = 8,
                            ShadowDepth = 0,
                            Opacity = 0.7
                        };
                    }
                    
                    // Show subtle overlay for better visual feedback
                    hoverOverlay.Background = _cachedBlueOverlayBrush; // Reuse cached brush
                    
                    // Change cursor to hand
                    borderContainer.Cursor = System.Windows.Input.Cursors.Hand;
                }; 
                
                borderContainer.MouseLeave += (s, e) => {
                    // ✅ 에디터 창이 열려있으면 호버 기능 차단 (무시)
                    if (_editorWindow != null && _editorWindow.IsVisible)
                    {
                        return;
                    }
                    
                    var idx = _thumbnailBorders.IndexOf(borderContainer);
                    
                    // 버튼 위에 마우스가 있는지 확인 (버튼 위에 있으면 호버 테두리 유지)
                    if (idx >= 0 && idx < _thumbnailEditButtons.Count && idx < _thumbnailDeleteButtons.Count)
                    {
                        var editBtn = _thumbnailEditButtons[idx];
                        var deleteBtn = _thumbnailDeleteButtons[idx];
                        
                        var mousePos = System.Windows.Input.Mouse.GetPosition(CapturedImagesPanel);
                        var editLeft = System.Windows.Controls.Canvas.GetLeft(editBtn);
                        var editTop = System.Windows.Controls.Canvas.GetTop(editBtn);
                        var deleteLeft = System.Windows.Controls.Canvas.GetLeft(deleteBtn);
                        var deleteTop = System.Windows.Controls.Canvas.GetTop(deleteBtn);
                        
                        var editBtnBounds = new System.Windows.Rect(
                            !double.IsNaN(editLeft) ? editLeft : 0,
                            !double.IsNaN(editTop) ? editTop : 0,
                            editBtn.ActualWidth,
                            editBtn.ActualHeight
                        );
                        var deleteBtnBounds = new System.Windows.Rect(
                            !double.IsNaN(deleteLeft) ? deleteLeft : 0,
                            !double.IsNaN(deleteTop) ? deleteTop : 0,
                            deleteBtn.ActualWidth,
                            deleteBtn.ActualHeight
                        );
                        
                        // 버튼 위에 마우스가 있으면 호버 테두리 유지
                        if (editBtnBounds.Contains(mousePos) || deleteBtnBounds.Contains(mousePos))
                        {
                            return; // 테두리 유지
                        }
                    }
                    
                    // ✅ 선택된 썸네일은 호버 시에도 변화 없었으므로 MouseLeave에서도 변화 없음
                    if (!_selectedThumbnailIndices.Contains(idx))
                    {
                        // 선택 안 된 썸네일만 투명하게 복원
                        borderContainer.BorderBrush = System.Windows.Media.Brushes.Transparent;
                        borderContainer.BorderThickness = _cachedThickness1; // Reuse cached thickness
                        borderContainer.Effect = null;
                    }
                    
                    // Remove overlay
                    hoverOverlay.Background = System.Windows.Media.Brushes.Transparent;
                    
                    // Reset cursor
                    borderContainer.Cursor = System.Windows.Input.Cursors.Hand;
                };

                // Track mouse down position and time for click duration
                System.Windows.Point? mouseDownPosition = null;
                System.DateTime? mouseDownTime = null;
                bool dragStarted = false; // Track if drag was started
                bool isDoubleClick = false; // Track if this is a double-click
                
                // Add click event handler for thumbnail selection
                borderContainer.PreviewMouseLeftButtonDown += (s, e) => {
                    // ✅ 에디터 창이 열려있으면 썸네일 클릭 차단 (무시)
                    if (_editorWindow != null && _editorWindow.IsVisible)
                    {
                        e.Handled = true;
                        System.Diagnostics.Debug.WriteLine("⚠️ Cannot interact with thumbnail - editor window is open");
                        return;
                    }
                    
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
                        
                        // Check if this is a child of any button
                        var parent = System.Windows.Media.VisualTreeHelper.GetParent(source);
                        if (parent == deleteBtn || parent == editBtn)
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
                        // ✅ 메모리 최적화: 원본 파일에서 비트맵 로드
                        Bitmap? zoomBitmap = null;
                        try
                        {
                            if (index >= 0 && index < _thumbnailFilePaths.Count)
                            {
                                string? originalFilePath = _thumbnailFilePaths[index];
                                
                                // ★ File.Exists와 new Bitmap을 try-catch로 감싸기
                                try
                                {
                                    bool fileExists = false;
                                    try
                                    {
                                        if (!string.IsNullOrEmpty(originalFilePath))
                                        {
                                            fileExists = File.Exists(originalFilePath);
                                        }
                                    }
                                    catch (Exception fileCheckEx)
                                    {
                                        System.Diagnostics.Debug.WriteLine($"❌ File.Exists 체크 실패 (zoom, index {index}): {fileCheckEx.Message}");
                                        fileExists = false;
                                    }
                                    
                                    if (fileExists)
                                    {
                                        try
                                        {
                                            // ★ 파일 핸들 잠금 방지: LoadThumbnailSafely 사용
                                            zoomBitmap = LoadThumbnailSafely(originalFilePath);
                                            if (zoomBitmap != null)
                                            {
                                                System.Diagnostics.Debug.WriteLine($"📂 Loaded original bitmap for zoom (safe): {originalFilePath}");
                                            }
                                            else
                                            {
                                                System.Diagnostics.Debug.WriteLine($"⚠️ LoadThumbnailSafely returned null for zoom: {originalFilePath}");
                                            }
                                        }
                                        catch (Exception bitmapEx)
                                        {
                                            System.Diagnostics.Debug.WriteLine($"❌ Bitmap 생성 실패 (zoom, index {index}): {bitmapEx.Message}");
                                        }
                                    }
                                }
                                catch (Exception ex)
                                {
                                    System.Diagnostics.Debug.WriteLine($"❌ Error loading bitmap for zoom: {ex.Message}");
                                }
                            }
                            // 폴백: 원본 파일에서 다시 로드 시도 (썸네일 비트맵은 메모리에 저장하지 않음)
                            if (zoomBitmap == null && index >= 0 && index < _thumbnailFilePaths.Count)
                            {
                                string? originalFilePath = _thumbnailFilePaths[index];
                                
                                // ★ File.Exists와 new Bitmap을 try-catch로 감싸기 (폴백)
                                try
                                {
                                    bool fileExists = false;
                                    try
                                    {
                                        if (!string.IsNullOrEmpty(originalFilePath))
                                        {
                                            fileExists = File.Exists(originalFilePath);
                                        }
                                    }
                                    catch (Exception fileCheckEx)
                                    {
                                        System.Diagnostics.Debug.WriteLine($"❌ File.Exists 체크 실패 (zoom fallback, index {index}): {fileCheckEx.Message}");
                                        fileExists = false;
                                    }
                                    
                                    if (fileExists)
                                    {
                                        try
                                        {
                                            // ★ 파일 핸들 잠금 방지: LoadThumbnailSafely 사용
                                            zoomBitmap = LoadThumbnailSafely(originalFilePath);
                                            if (zoomBitmap != null)
                                            {
                                                System.Diagnostics.Debug.WriteLine($"📂 Loaded original bitmap from file for zoom (fallback, safe): {originalFilePath}");
                                            }
                                            else
                                            {
                                                System.Diagnostics.Debug.WriteLine($"⚠️ LoadThumbnailSafely returned null for zoom (fallback): {originalFilePath}");
                                            }
                                        }
                                        catch (Exception bitmapEx)
                                        {
                                            System.Diagnostics.Debug.WriteLine($"❌ Bitmap 생성 실패 (zoom fallback, index {index}):");
                                            System.Diagnostics.Debug.WriteLine($"   경로: {originalFilePath}");
                                            System.Diagnostics.Debug.WriteLine($"   예외 타입: {bitmapEx.GetType().Name}");
                                            System.Diagnostics.Debug.WriteLine($"   메시지: {bitmapEx.Message}");
                                        }
                                    }
                                }
                                catch (Exception ex)
                                {
                                    System.Diagnostics.Debug.WriteLine($"❌ Error loading original bitmap for zoom (fallback): {ex.Message}");
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"❌ Error loading bitmap for zoom: {ex.Message}");
                        }
                        
                        if (zoomBitmap != null)
                        {
                            ShowImageZoom(zoomBitmap);
                        }
                        mouseDownPosition = null;
                        mouseDownTime = null;
                        e.Handled = true;
                        return;
                    }
                    
                    // PreviewMouseLeftButtonDown에서는 드래그를 위한 위치/시간 추적만 하고
                    // 실제 선택은 MouseLeftButtonUp에서 처리 (드래그와 구분하기 위해)
                    // Ctrl 키를 누른 경우에만 즉시 처리 (멀티 선택)
                    if (System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control)
                    {
                        // Multi-selection mode - 즉시 토글
                        ToggleThumbnailSelection(index);
                        mouseDownTime = null; // Don't track time for multi-selection
                        // Don't set e.Handled - allow MouseMove for drag to work
                    }
                    // Single selection mode는 MouseLeftButtonUp에서 처리
                    // (드래그와 클릭을 구분하기 위해)
                    
                    // Always set current bitmap for selected thumbnails - 원본 파일에서 로드
                    if (_selectedThumbnailIndices.Contains(index))
                    {
                        // ✅ 메모리 최적화: 원본 파일에서 비트맵 로드 (메모리에 Bitmap 저장하지 않음)
                        try
                        {
                            if (index >= 0 && index < _thumbnailFilePaths.Count)
                            {
                                string? originalFilePath = _thumbnailFilePaths[index];
                                
                                // ★ File.Exists와 new Bitmap을 try-catch로 감싸기
                                try
                                {
                                    bool fileExists = false;
                                    try
                                    {
                                        if (!string.IsNullOrEmpty(originalFilePath))
                                        {
                                            fileExists = File.Exists(originalFilePath);
                                        }
                                    }
                                    catch (Exception fileCheckEx)
                                    {
                                        System.Diagnostics.Debug.WriteLine($"❌ File.Exists 체크 실패 (drag, index {index}): {fileCheckEx.Message}");
                                        fileExists = false;
                                    }
                                    
                                    if (fileExists)
                                    {
                                        try
                                        {
                                            // ★ 파일 핸들 잠금 방지: LoadThumbnailSafely 사용
                                            _currentBitmap = LoadThumbnailSafely(originalFilePath);
                                            if (_currentBitmap != null)
                                            {
                                                System.Diagnostics.Debug.WriteLine($"📂 Loaded original bitmap from file for drag (safe): {originalFilePath}");
                                            }
                                            else
                                            {
                                                System.Diagnostics.Debug.WriteLine($"⚠️ LoadThumbnailSafely returned null for drag, using fallback: {originalFilePath}");
                                            }
                                        }
                                        catch (Exception bitmapEx)
                                        {
                                            System.Diagnostics.Debug.WriteLine($"❌ Bitmap 생성 실패 (drag, index {index}):");
                                            System.Diagnostics.Debug.WriteLine($"   경로: {originalFilePath}");
                                            System.Diagnostics.Debug.WriteLine($"   예외 타입: {bitmapEx.GetType().Name}");
                                            System.Diagnostics.Debug.WriteLine($"   메시지: {bitmapEx.Message}");
                                        }
                                    }
                                }
                                catch (Exception innerEx)
                                {
                                    System.Diagnostics.Debug.WriteLine($"❌ Error loading original bitmap for drag: {innerEx.Message}");
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"❌ Error loading original bitmap for drag: {ex.Message}");
                            System.Diagnostics.Debug.WriteLine($"   스택 트레이스: {ex.StackTrace}");
                        }
                    }
                    
                    // Don't set e.Handled - allow drag to work after selection
                };
                
                newImage.MouseMove += (s, e) => {
                    // ✅ 에디터 창이 열려있으면 드래그 차단 (무시)
                    if (_editorWindow != null && _editorWindow.IsVisible)
                    {
                        return;
                    }
                    
                    // Early exit checks for performance
                    if (e.LeftButton != System.Windows.Input.MouseButtonState.Pressed || 
                        !mouseDownPosition.HasValue)
                        return;
                    
                    int index = _thumbnailBorders.IndexOf(borderContainer);
                    if (index < 0)
                        return;
                    
                    var currentPosition = e.GetPosition(this);
                    var deltaX = currentPosition.X - mouseDownPosition.Value.X;
                    var deltaY = currentPosition.Y - mouseDownPosition.Value.Y;
                    
                    // Use squared distance to avoid expensive Sqrt calculation
                    var distanceSquared = deltaX * deltaX + deltaY * deltaY;

                    // Calculate time since mouse down (only if tracked)
                    var timeSinceMouseDown = mouseDownTime.HasValue 
                        ? (System.DateTime.Now - mouseDownTime.Value).TotalMilliseconds 
                        : 0;

                    // Drag threshold: 5 pixels (25 squared) and minimum 20ms hold time for lighter, more responsive drag
                    // Reduced thresholds for smoother drag experience
                    const double DRAG_DISTANCE_THRESHOLD_SQUARED = 25.0; // 5 pixels squared (reduced from 10 pixels)
                    const double DRAG_TIME_THRESHOLD_MS = 20.0; // Minimum 20ms before allowing drag (reduced from 50ms)
                    
                    if (distanceSquared > DRAG_DISTANCE_THRESHOLD_SQUARED && 
                        timeSinceMouseDown >= DRAG_TIME_THRESHOLD_MS)
                    {
                        if (!dragStarted)
                        {
                            dragStarted = true;
                            
                            // 썸네일이 선택되지 않았으면 자동으로 선택 (드래그 시작 전)
                            if (!_selectedThumbnailIndices.Contains(index))
                            {
                                ClearAllSelections();
                                SelectThumbnail(index);
                                System.Diagnostics.Debug.WriteLine($"✅ Auto-selected thumbnail {index} before drag start");
                            }
                            
                            // ✅ 메모리 최적화: 원본 파일에서 비트맵 로드 (드래그 시작 시)
                            try
                            {
                                if (index >= 0 && index < _thumbnailFilePaths.Count)
                                {
                                    string? originalFilePath = _thumbnailFilePaths[index];
                                    
                                    // ★ File.Exists와 new Bitmap을 try-catch로 감싸기
                                    bool fileExists = false;
                                    try
                                    {
                                        if (!string.IsNullOrEmpty(originalFilePath))
                                        {
                                            fileExists = File.Exists(originalFilePath);
                                        }
                                    }
                                    catch (Exception fileCheckEx)
                                    {
                                        System.Diagnostics.Debug.WriteLine($"❌ File.Exists 체크 실패 (drag start, index {index}): {fileCheckEx.Message}");
                                        fileExists = false;
                                    }
                                    
                                    if (fileExists)
                                    {
                                        try
                                        {
                                            // ★ 파일 핸들 잠금 방지: LoadThumbnailSafely 사용
                                            _currentBitmap = LoadThumbnailSafely(originalFilePath);
                                            if (_currentBitmap != null)
                                            {
                                                System.Diagnostics.Debug.WriteLine($"📂 Loaded original bitmap from file for drag start (safe): {originalFilePath}");
                                            }
                                            else
                                            {
                                                System.Diagnostics.Debug.WriteLine($"⚠️ LoadThumbnailSafely returned null for drag start, using fallback: {originalFilePath}");
                                                _currentBitmap = bitmap; // 폴백
                                            }
                                        }
                                        catch (Exception bitmapEx)
                                        {
                                            System.Diagnostics.Debug.WriteLine($"❌ Bitmap 생성 실패 (drag start, index {index}):");
                                            System.Diagnostics.Debug.WriteLine($"   경로: {originalFilePath}");
                                            System.Diagnostics.Debug.WriteLine($"   예외 타입: {bitmapEx.GetType().Name}");
                                            System.Diagnostics.Debug.WriteLine($"   메시지: {bitmapEx.Message}");
                                            _currentBitmap = bitmap; // 폴백
                                        }
                                    }
                                    else
                                    {
                                        _currentBitmap = bitmap; // 폴백
                                    }
                                }
                                else
                                {
                                    _currentBitmap = bitmap; // 폴백
                                }
                            }
                            catch (Exception ex)
                            {
                                System.Diagnostics.Debug.WriteLine($"❌ Error loading original bitmap for drag start: {ex.Message}, using fallback");
                                System.Diagnostics.Debug.WriteLine($"   스택 트레이스: {ex.StackTrace}");
                                _currentBitmap = bitmap; // 폴백
                            }
                            
                            // Enhanced visual feedback for drag start
                            borderContainer.BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(255, 255, 165, 0)); // Orange
                            borderContainer.BorderThickness = new System.Windows.Thickness(3);
                            borderContainer.Effect = new System.Windows.Media.Effects.DropShadowEffect
                            {
                                Color = System.Windows.Media.Color.FromArgb(255, 255, 165, 0),
                                BlurRadius = 15,
                                ShadowDepth = 0,
                                Opacity = 0.8
                            };
                            
                            // Start drag operation immediately
                            newImage.Cursor = System.Windows.Input.Cursors.SizeAll;
                            StartDragDrop();
                            newImage.Cursor = System.Windows.Input.Cursors.Hand;
                            
                            // Restore visual state after drag
                            borderContainer.BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(30, 58, 138)); // Dark blue (#1E3A8A - multi-capture color)
                            borderContainer.BorderThickness = new System.Windows.Thickness(4); // Thicker border for clear feedback
                            borderContainer.Effect = new System.Windows.Media.Effects.DropShadowEffect
                            {
                                Color = System.Windows.Media.Color.FromRgb(30, 58, 138), // Dark blue (#1E3A8A - multi-capture color)
                                BlurRadius = 6,
                                ShadowDepth = 0,
                                Opacity = 0.6
                            };
                            
                            e.Handled = true;
                        }
                    }
                };
                
                // Add a separate click event handler for selection toggle
                borderContainer.MouseLeftButtonUp += (s, e) => {
                    // ✅ 에디터 창이 열려있으면 썸네일 선택 차단 (무시)
                    if (_editorWindow != null && _editorWindow.IsVisible)
                    {
                        e.Handled = true;
                        System.Diagnostics.Debug.WriteLine("⚠️ Cannot interact with thumbnail - editor window is open");
                        return;
                    }
                    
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
                    
                    // 드래그가 시작되지 않았고 더블클릭이 아닐 때만 처리
                    if (!dragStarted && !isDoubleClick)
                    {
                        // 선택된 썸네일을 다시 클릭하면 선택 해제 (호버 기능으로 복귀)
                        if (System.Windows.Input.Keyboard.Modifiers != System.Windows.Input.ModifierKeys.Control && 
                            _selectedThumbnailIndices.Contains(index))
                        {
                            // 선택된 썸네일을 다시 클릭 - 선택 해제 (호버 기능 복귀)
                            ToggleThumbnailSelection(index);
                            System.Diagnostics.Debug.WriteLine($"✅ Click on selected item - deselecting index {index} (hover mode restored)");
                            e.Handled = true;
                            
                            // 선택 해제 후 호버 상태로 복귀하기 위해 타이머 정리 및 버튼 표시
                            if (_thumbnailHoverShowTimers.ContainsKey(index))
                            {
                                _thumbnailHoverShowTimers[index].Stop();
                                _thumbnailHoverShowTimers[index].Tick -= (timerSender, timerArgs) => { };
                                _thumbnailHoverShowTimers.Remove(index);
                            }
                            if (_thumbnailHoverHideTimers.ContainsKey(index))
                            {
                                _thumbnailHoverHideTimers[index].Stop();
                                _thumbnailHoverHideTimers[index].Tick -= (timerSender, timerArgs) => { };
                                _thumbnailHoverHideTimers.Remove(index);
                            }
                            
                            // 선택 해제 후 즉시 호버 버튼 표시 (호버 기능 활성화)
                            if (index >= 0 && index < _thumbnailEditButtons.Count && index < _thumbnailDeleteButtons.Count)
                            {
                                _thumbnailEditButtons[index].Visibility = System.Windows.Visibility.Visible;
                                _thumbnailDeleteButtons[index].Visibility = System.Windows.Visibility.Visible;
                            }
                        }
                        // 선택되지 않은 썸네일을 클릭하면 선택
                        else if (System.Windows.Input.Keyboard.Modifiers != System.Windows.Input.ModifierKeys.Control && 
                                 !_selectedThumbnailIndices.Contains(index))
                        {
                            // 선택되지 않은 항목 클릭 - 선택
                            ClearAllSelections();
                            SelectThumbnail(index);
                            System.Diagnostics.Debug.WriteLine($"✅ Click on unselected item - selecting index {index}");
                            e.Handled = true;
                        }
                        // Ctrl 키가 눌린 경우 멀티 선택 토글
                        else if (System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control)
                        {
                            // Ctrl + 클릭 - 멀티 선택 토글
                            ToggleThumbnailSelection(index);
                            System.Diagnostics.Debug.WriteLine($"✅ Ctrl + Click - toggling selection for index {index}");
                            e.Handled = true;
                        }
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
                    // ✅ 에디터 창이 열려있으면 삭제 차단 (무시)
                    if (_editorWindow != null && _editorWindow.IsVisible)
                    {
                        e.Handled = true;
                        return;
                    }
                    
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
                    // ✅ 에디터 창이 열려있으면 선택 해제 차단 (무시)
                    if (_editorWindow != null && _editorWindow.IsVisible)
                    {
                        e.Handled = true;
                        return;
                    }
                    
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
                    // ✅ 에디터 창이 열려있으면 복사 차단 (무시)
                    if (_editorWindow != null && _editorWindow.IsVisible)
                    {
                        e.Handled = true;
                        return;
                    }
                    
                    var idx = _thumbnailBorders.IndexOf(borderContainer);
                    // ✅ 메모리 최적화: 원본 파일에서 비트맵 로드
                    if (idx >= 0 && idx < _thumbnailFilePaths.Count)
                    {
                        try
                        {
                            string? originalFilePath = _thumbnailFilePaths[idx];
                            if (!string.IsNullOrEmpty(originalFilePath) && File.Exists(originalFilePath))
                            {
                                using (var originalBitmap = new Bitmap(originalFilePath))
                                {
                                    CopyBitmapToClipboard(originalBitmap);
                                }
                            }
                            else
                            {
                                // ✅ 메모리 최적화: 원본 파일이 없으면 클립보드 복사 불가 (원본 비트맵은 메모리에 없음)
                                System.Diagnostics.Debug.WriteLine($"⚠️ Cannot copy to clipboard - original file not found for index {idx}");
                            }
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"❌ Error copying to clipboard: {ex.Message}");
                        }
                    }
                };
                
                contextMenu.Items.Add(copyMenuItem);
                
                borderContainer.ContextMenu = contextMenu;

                // Add to the canvas with proper positioning (최신 캡처가 왼쪽 상단에 오도록 맨 앞에 추가)
                CapturedImagesPanel.Children.Insert(0, borderContainer);
                
                // 첫 번째 썸네일이 추가되면 썸네일 영역을 펼침 (즉시 실행)
                if (_thumbnailBorders.Count == 1)
                {
                    ThumbnailContentArea.Visibility = System.Windows.Visibility.Visible;
                    
                    // 창 크기를 자동으로 조정 (원래 크기: 750)
                    this.Dispatcher.InvokeAsync(() =>
                    {
                        if (this.Height < 750)
                        {
                            this.Height = 750;
                        }
                        System.Diagnostics.Debug.WriteLine("✅ Expanded thumbnail area after first capture");
                    }, System.Windows.Threading.DispatcherPriority.Loaded);
                }
                var dragAreaHint = CapturedImagesPanel.FindName("DragAreaHint") as System.Windows.Controls.TextBlock;
                if (dragAreaHint != null)
                {
                    dragAreaHint.Visibility = System.Windows.Visibility.Collapsed;
                }
                
                // Position the thumbnail after loaded
                borderContainer.Loaded += (s, e) => {
                    UpdateThumbnailPositions();
                    
                    // 썸네일이 추가되었으므로 WS_EX_NOACTIVATE 모드 활성화 (포커스를 훔치지 않는 창)
                    EnableNoActivateMode();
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
                    
                    // ✅ 오래된 썸네일 제거 후 강력한 메모리 정리
                    System.Threading.Tasks.Task.Delay(200).ContinueWith(_ =>
                    {
                        var memoryBefore = GC.GetTotalMemory(false) / 1024 / 1024;
                        System.Diagnostics.Debug.WriteLine($"🧹 Memory cleanup after removing old thumbnails: {memoryBefore}MB → ...");
                        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true);
                        GC.WaitForPendingFinalizers();
                        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true);
                        GC.WaitForPendingFinalizers();
                        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true);
                        var memoryAfter = GC.GetTotalMemory(false) / 1024 / 1024;
                        System.Diagnostics.Debug.WriteLine($"✅ Memory cleanup after removing old thumbnails: {memoryBefore}MB → {memoryAfter}MB");
                    });
                }

                // ✅ 메모리 최적화: 원본 비트맵은 메모리에 저장하지 않음 (디스크에만 저장)
                // 드래그나 편집 시 필요하면 원본 파일에서 로드
                _currentBitmap = null; // 원본 비트맵은 메모리에 저장하지 않음
                
                
                // 연속 캡처 모드 체크
                if (_isContinuousCaptureMode)
                {
                    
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

        /// <summary>
        /// 설정된 해상도에 따라 비트맵을 리사이즈합니다.
        /// </summary>
        private Bitmap? ResizeBitmapIfNeeded(Bitmap originalBitmap)
        {
            try
            {
                var resolutionSetting = SettingsWindow.StandardResolution;
                
                // "original"이면 원본 그대로 반환
                if (resolutionSetting == "original" || string.IsNullOrEmpty(resolutionSetting))
                {
                    System.Diagnostics.Debug.WriteLine($"📐 Resolution setting: Original - keeping {originalBitmap.Width}x{originalBitmap.Height}");
                    return originalBitmap;
                }
                
                // "1920x1080" 형식 파싱
                var parts = resolutionSetting.Split('x');
                if (parts.Length != 2)
                {
                    System.Diagnostics.Debug.WriteLine($"⚠️ Invalid resolution format: {resolutionSetting}");
                    return originalBitmap;
                }
                
                if (!int.TryParse(parts[0], out int targetWidth) || !int.TryParse(parts[1], out int targetHeight))
                {
                    System.Diagnostics.Debug.WriteLine($"⚠️ Invalid resolution values: {resolutionSetting}");
                    return originalBitmap;
                }
                
                // 원본 이미지 크기 확인
                int originalWidth = originalBitmap.Width;
                int originalHeight = originalBitmap.Height;
                
                // 타겟 해상도와 동일하면 리사이즈 불필요
                if (originalWidth == targetWidth && originalHeight == targetHeight)
                {
                    System.Diagnostics.Debug.WriteLine($"📐 Image ({originalWidth}x{originalHeight}) matches target ({targetWidth}x{targetHeight}) - keeping original");
                    return originalBitmap;
                }
                
                // 비율 유지하면서 리사이즈 계산 (업스케일/다운스케일 모두 지원)
                double widthRatio = (double)targetWidth / originalWidth;
                double heightRatio = (double)targetHeight / originalHeight;
                double ratio = Math.Min(widthRatio, heightRatio); // 작은 비율 사용하여 비율 유지
                
                int newWidth = (int)(originalWidth * ratio);
                int newHeight = (int)(originalHeight * ratio);
                
                System.Diagnostics.Debug.WriteLine($"📐 Resizing from {originalWidth}x{originalHeight} to {newWidth}x{newHeight} (target: {targetWidth}x{targetHeight}, ratio: {ratio:F3})");
                
                // 고품질 리사이즈 (업스케일/다운스케일 모두 고품질 보간 사용)
                Bitmap resizedBitmap;
                try
                {
                    resizedBitmap = new Bitmap(newWidth, newHeight, originalBitmap.PixelFormat);
                }
                catch (Exception bitmapEx)
                {
                    System.Diagnostics.Debug.WriteLine($"❌ Bitmap 생성 실패 (ResizeBitmapIfNeeded):");
                    System.Diagnostics.Debug.WriteLine($"   크기: {newWidth}x{newHeight}");
                    System.Diagnostics.Debug.WriteLine($"   예외 타입: {bitmapEx.GetType().Name}");
                    System.Diagnostics.Debug.WriteLine($"   메시지: {bitmapEx.Message}");
                    return originalBitmap; // 에러 시 원본 반환
                }
                
                try
                {
                    using (var graphics = Graphics.FromImage(resizedBitmap))
                    {
                        BitmapHelper.SetHighQualityGraphics(graphics);
                        graphics.DrawImage(originalBitmap, 0, 0, newWidth, newHeight);
                    }
                }
                catch (Exception graphicsEx)
                {
                    System.Diagnostics.Debug.WriteLine($"❌ Graphics 작업 실패 (ResizeBitmapIfNeeded): {graphicsEx.Message}");
                    resizedBitmap.Dispose();
                    return originalBitmap; // 에러 시 원본 반환
                }
                
                return resizedBitmap;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to resize bitmap: {ex.Message}");
                return originalBitmap; // 에러 시 원본 반환
            }
        }

        /// <summary>
        /// 파일 경로에서 안전하게 Bitmap을 로드합니다 (파일 핸들 잠금 방지).
        /// File.ReadAllBytes()와 MemoryStream을 사용하여 파일 핸들을 즉시 해제합니다.
        /// </summary>
        private System.Drawing.Bitmap? LoadThumbnailSafely(string filePath)
        {
            try
            {
                if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
                {
                    return null;
                }
                
                // File.ReadAllBytes로 파일을 읽어서 파일 핸들 즉시 해제
                byte[] fileBytes = File.ReadAllBytes(filePath);
                using (MemoryStream memoryStream = new MemoryStream(fileBytes))
                {
                    // MemoryStream에서 Bitmap 생성 (파일 핸들 해제됨)
                    return new System.Drawing.Bitmap(memoryStream);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ LoadThumbnailSafely 실패: {ex.Message}");
                FileLogger.Log($"❌ LoadThumbnailSafely 실패: {ex.Message}");
                return null;
            }
        }
        
        private System.Windows.Media.Imaging.BitmapImage ConvertBitmapToBitmapImage(Bitmap bitmap)
        {
            try
            {
                using var memory = new MemoryStream();
                try
                {
                    bitmap.Save(memory, System.Drawing.Imaging.ImageFormat.Png);
                }
                catch (Exception saveEx)
                {
                    System.Diagnostics.Debug.WriteLine($"❌ Bitmap.Save in ConvertBitmapToBitmapImage 실패:");
                    System.Diagnostics.Debug.WriteLine($"   예외 타입: {saveEx.GetType().Name}");
                    System.Diagnostics.Debug.WriteLine($"   메시지: {saveEx.Message}");
                    throw;
                }
                
                memory.Position = 0;

                var bitmapImage = new System.Windows.Media.Imaging.BitmapImage();
                try
                {
                    bitmapImage.BeginInit();
                    bitmapImage.StreamSource = memory;
                    bitmapImage.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                    bitmapImage.EndInit();
                    bitmapImage.Freeze();
                }
                catch (Exception bitmapEx)
                {
                    System.Diagnostics.Debug.WriteLine($"❌ BitmapImage 생성 실패:");
                    System.Diagnostics.Debug.WriteLine($"   예외 타입: {bitmapEx.GetType().Name}");
                    System.Diagnostics.Debug.WriteLine($"   메시지: {bitmapEx.Message}");
                    throw;
                }

                return bitmapImage;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ ConvertBitmapToBitmapImage 전체 실패: {ex.Message}");
                throw;
            }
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
                // ✅ Windows Forms Clipboard 사용 (더 나은 호환성)
                // WPF Clipboard 대신 Windows Forms Clipboard 사용
                System.Windows.Forms.Clipboard.Clear();
                
                // 원본 비트맵을 직접 클립보드에 설정
                System.Windows.Forms.Clipboard.SetImage(bitmap);
                
                System.Diagnostics.Debug.WriteLine($"✅ Copied bitmap to clipboard: {bitmap.Width}x{bitmap.Height}");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to copy bitmap to clipboard: {ex.Message}");
                System.Diagnostics.Debug.WriteLine($"Stack trace: {ex.StackTrace}");
                
                // Fallback: WPF Clipboard 시도
                try
                {
                    var bitmapSource = BitmapHelper.ConvertToBitmapSource(bitmap);
                    System.Windows.Clipboard.SetImage(bitmapSource);
                    System.Diagnostics.Debug.WriteLine("✅ Fallback: Copied using WPF Clipboard");
                }
                catch (Exception ex2)
                {
                    System.Diagnostics.Debug.WriteLine($"❌ Fallback also failed: {ex2.Message}");
                }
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
                    // ✅ 역순 타임스탬프: 최신 파일이 파일 탐색기에서 맨 위에 오도록
                    long reverseTimestamp = long.MaxValue - now.Ticks;
                    var fileName = $"{reverseTimestamp}_Screenshot_{now:yyyyMMdd_HHmmss}.png";
                    var fullPath = Path.Combine(screenshotFolder, fileName);
                    
                    // ★ 폴더가 존재하지 않으면 생성 (GDI+ 오류 방지)
                    try
                    {
                        if (!Directory.Exists(screenshotFolder))
                        {
                            Directory.CreateDirectory(screenshotFolder);
                            System.Diagnostics.Debug.WriteLine($"📁 Created screenshot folder: {screenshotFolder}");
                        }
                    }
                    catch (Exception dirEx)
                    {
                        System.Diagnostics.Debug.WriteLine($"❌ Failed to create screenshot folder: {dirEx.Message}");
                        return null;
                    }
                    
                    // ★ 파일 경로의 디렉토리도 확인
                    try
                    {
                        var directory = Path.GetDirectoryName(fullPath);
                        if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                        {
                            Directory.CreateDirectory(directory);
                            System.Diagnostics.Debug.WriteLine($"📁 Created directory for file: {directory}");
                        }
                    }
                    catch (Exception dirEx)
                    {
                        System.Diagnostics.Debug.WriteLine($"❌ Failed to create directory for file: {dirEx.Message}");
                        return null;
                    }
                    
                    // Save original bitmap without padding for better compatibility
                    try
                    {
                        bitmap.Save(fullPath, System.Drawing.Imaging.ImageFormat.Png);
                        System.Diagnostics.Debug.WriteLine($"💾 Screenshot saved to: {fullPath}");
                    }
                    catch (Exception saveEx)
                    {
                        System.Diagnostics.Debug.WriteLine($"❌ Bitmap.Save in SaveScreenshotToFolder 실패:");
                        System.Diagnostics.Debug.WriteLine($"   경로: {fullPath}");
                        System.Diagnostics.Debug.WriteLine($"   예외 타입: {saveEx.GetType().Name}");
                        System.Diagnostics.Debug.WriteLine($"   메시지: {saveEx.Message}");
                        System.Diagnostics.Debug.WriteLine($"   스택 트레이스: {saveEx.StackTrace}");
                        return null;
                    }
                    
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

            // ✅ 메모리 최적화: 원본 파일 경로 찾기
            string? originalFilePath = null;
            int? selectedIndex = null;
            
            // 선택된 썸네일 인덱스 찾기
            if (_selectedThumbnailIndices.Count > 0)
            {
                selectedIndex = _selectedThumbnailIndices.First();
            }
            else if (_thumbnailBorders.Count > 0)
            {
                // 선택되지 않았으면 첫 번째 썸네일 사용
                selectedIndex = 0;
            }
            
            if (selectedIndex.HasValue && selectedIndex.Value >= 0 && selectedIndex.Value < _thumbnailFilePaths.Count)
            {
                originalFilePath = _thumbnailFilePaths[selectedIndex.Value];
            }
            
            if (string.IsNullOrEmpty(originalFilePath) || !File.Exists(originalFilePath))
            {
                // ✅ 메모리 최적화: 원본 파일이 없으면 드래그 취소 (원본 비트맵은 메모리에 없음)
                System.Diagnostics.Debug.WriteLine("⚠️ Original file not found for drag, cannot proceed");
                ShowAllWindowsAfterDrag(IntPtr.Zero);
                return;
            }

            try
            {
                // 드래그 시작 - 호버 기능 비활성화
                _isDraggingThumbnail = true;
                System.Diagnostics.Debug.WriteLine("🖱️ Drag started - hover disabled");
                
                // 이전 드롭에서 예약된 SelectTextInTargetWindow 작업 취소 (새로운 드래그 시작 시)
                if (_selectTextCancellationTokenSource != null)
                {
                    _selectTextCancellationTokenSource.Cancel();
                    _selectTextCancellationTokenSource.Dispose();
                    _selectTextCancellationTokenSource = null;
#if DEBUG
                    System.Diagnostics.Debug.WriteLine("🚫 Cancelled previous SelectTextInTargetWindow operation");
#endif
                }
                
                // Hide all windows before drag starts
                HideAllWindowsForDrag();
                
                // ✅ 메모리 최적화: 원본 파일 사용 (비트맵 로드 불필요)
                string? tempFile = null;
                if (!string.IsNullOrEmpty(originalFilePath) && File.Exists(originalFilePath))
                {
                    // 원본 파일을 직접 사용
                    tempFile = originalFilePath;
                    System.Diagnostics.Debug.WriteLine($"✅ Using original file for drag: {originalFilePath}");
                }
                else
                {
                    // ✅ 메모리 최적화: 원본 파일이 없으면 드래그 취소 (원본 비트맵은 메모리에 없음)
                    System.Diagnostics.Debug.WriteLine("⚠️ Original file not found for drag, cannot proceed");
                    ShowAllWindowsAfterDrag(IntPtr.Zero);
                    return;
                }
                
                // Track temp file for cleanup
                lock (_tempFilesToCleanup)
                {
                    _tempFilesToCleanup.Add(tempFile);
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
                
                // 드롭 완료 직후 포그라운드 창 저장 (ShowAllWindowsAfterDrag() 호출 전에)
                IntPtr dropTargetWindow = GetForegroundWindow();
                IntPtr mainWindowHandle = GetMainWindowHandle();
                
                // Show all windows after drag completes (타겟 창을 파라미터로 전달하여 다시 포그라운드로 복원)
                ShowAllWindowsAfterDrag(dropTargetWindow);
                
                // Schedule temp file cleanup after a delay (allows target app to read the file)
                System.Threading.Tasks.Task.Run(async () =>
                {
                    await System.Threading.Tasks.Task.Delay(5000); // 5초 후 정리
                    lock (_tempFilesToCleanup)
                    {
                        if (_tempFilesToCleanup.Contains(tempFile))
                        {
                            try
                            {
                                if (File.Exists(tempFile))
                                {
                                    File.Delete(tempFile);
#if DEBUG
                                    System.Diagnostics.Debug.WriteLine($"🗑️ Cleaned up temp file: {tempFile}");
#endif
                                }
                                _tempFilesToCleanup.Remove(tempFile);
                            }
                            catch
                            {
                                // 파일이 아직 사용 중이면 다음에 다시 시도 (리스트에 유지)
                            }
                        }
                    }
                });
                
                // Tab 키 전송 (저장된 포그라운드 창 사용)
                if (effects != System.Windows.DragDropEffects.None)
                {
                    // ✅ 드래그 앤 드롭 후 클립보드 복사 제거 - 캡처 직후에만 클립보드에 복사됨
                    // 드롭 성공 시 Tab 키만 전송 (클립보드는 캡처 직후에 이미 복사됨)
                    if (dropTargetWindow != IntPtr.Zero && dropTargetWindow != mainWindowHandle)
                    {
                        SelectTextInTargetWindow(dropTargetWindow);
                    }
                    
                    // HWND_TOPMOST 재설정 제거 - Deactivated 이벤트가 자연스럽게 처리
                }
            }
            catch (Exception ex)
            {
                ShowAllWindowsAfterDrag(IntPtr.Zero); // Restore windows even on error
                System.Windows.MessageBox.Show($"Drag failed: {ex.Message}", "Error", 
                    System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            }
        }

        private void StartMultiDragDrop()
        {
            try
            {
                // 드래그 시작 - 호버 기능 비활성화
                _isDraggingThumbnail = true;
                System.Diagnostics.Debug.WriteLine("🖱️ Multi drag started - hover disabled");
                
                // 이전 드롭에서 예약된 SelectTextInTargetWindow 작업 취소 (새로운 드래그 시작 시)
                if (_selectTextCancellationTokenSource != null)
                {
                    _selectTextCancellationTokenSource.Cancel();
                    _selectTextCancellationTokenSource.Dispose();
                    _selectTextCancellationTokenSource = null;
#if DEBUG
                    System.Diagnostics.Debug.WriteLine("🚫 Cancelled previous SelectTextInTargetWindow operation (multi drag)");
#endif
                }
                
#if DEBUG
                // 디버깅: 다중 드래그 시작 상태 출력
                System.Diagnostics.Debug.WriteLine($"🚀 StartMultiDragDrop - SelectedCount: {_selectedThumbnailIndices.Count}, SelectionOrder: [{string.Join(", ", _selectionOrder)}], SelectedIndices: [{string.Join(", ", _selectedThumbnailIndices)}]");
#endif
                
                // Hide all windows before drag starts
                HideAllWindowsForDrag();
                
                var tempFiles = new List<string>();
                var dataObject = new System.Windows.DataObject();

                // ✅ 메모리 최적화: 원본 파일에서 직접 드래그 (비트맵 로드 불필요)
                foreach (int index in _selectionOrder)
                {
                    if (_selectedThumbnailIndices.Contains(index) && 
                        index >= 0 && index < _thumbnailFilePaths.Count)
                    {
                        string? originalFilePath = _thumbnailFilePaths[index];
                        if (!string.IsNullOrEmpty(originalFilePath) && File.Exists(originalFilePath))
                        {
                            // 원본 파일을 직접 사용 (복사 불필요)
                            tempFiles.Add(originalFilePath);
                            // Track temp file for cleanup (임시 파일인 경우만)
                            if (originalFilePath.Contains(Path.GetTempPath()))
                            {
                                lock (_tempFilesToCleanup)
                                {
                                    _tempFilesToCleanup.Add(originalFilePath);
                                }
                            }
#if DEBUG
                            System.Diagnostics.Debug.WriteLine($"✅ Using original file for index {index}: {originalFilePath}");
#endif
                        }
                        else
                        {
                            // ✅ 메모리 최적화: 원본 파일이 없으면 드래그 불가 (원본 비트맵은 메모리에 없음)
                            System.Diagnostics.Debug.WriteLine($"⚠️ Cannot create temp file for drag - original file not found for index {index}");
                        }
                    }
#if DEBUG
                    else
                    {
                        System.Diagnostics.Debug.WriteLine($"⚠️ Skipping index {index} - Selected: {_selectedThumbnailIndices.Contains(index)}, ValidPath: {index >= 0 && index < _thumbnailFilePaths.Count}");
                    }
#endif
                }

                if (tempFiles.Count == 0)
                {
                    ShowAllWindowsAfterDrag(IntPtr.Zero);
                    return;
                }

                // Set multiple files for drag drop
                dataObject.SetData(System.Windows.DataFormats.FileDrop, tempFiles.ToArray());
                
                // Start drag operation
                var effects = System.Windows.DragDrop.DoDragDrop(this, dataObject, 
                    System.Windows.DragDropEffects.Copy | System.Windows.DragDropEffects.Move);
                
                // Schedule temp files cleanup after a delay (allows target app to read the files)
                var filesToCleanup = new List<string>(tempFiles);
                System.Threading.Tasks.Task.Run(async () =>
                {
                    await System.Threading.Tasks.Task.Delay(5000); // 5초 후 정리
                    lock (_tempFilesToCleanup)
                    {
                        foreach (var tempFile in filesToCleanup)
                        {
                            if (_tempFilesToCleanup.Contains(tempFile))
                            {
                                try
                                {
                                    if (File.Exists(tempFile))
                                    {
                                        File.Delete(tempFile);
#if DEBUG
                                        System.Diagnostics.Debug.WriteLine($"🗑️ Cleaned up temp file: {tempFile}");
#endif
                                    }
                                    _tempFilesToCleanup.Remove(tempFile);
                                }
                                catch
                                {
                                    // 파일이 아직 사용 중이면 다음에 다시 시도 (리스트에 유지)
                                }
                            }
                        }
                    }
                });
                
                // 드롭 완료 직후 포그라운드 창 저장 (ShowAllWindowsAfterDrag() 호출 전에)
                IntPtr dropTargetWindow = GetForegroundWindow();
                IntPtr mainWindowHandle = GetMainWindowHandle();
                
                // Show all windows after drag completes (타겟 창을 파라미터로 전달하여 다시 포그라운드로 복원)
                ShowAllWindowsAfterDrag(dropTargetWindow);
                
                // Tab 키 전송 (저장된 포그라운드 창 사용)
                if (effects != System.Windows.DragDropEffects.None)
                {
                    // ✅ 드래그 앤 드롭 후 클립보드 복사 제거 - 캡처 직후에만 클립보드에 복사됨
                    // 드롭 성공 시 Tab 키만 전송 (클립보드는 캡처 직후에 이미 복사됨)
                    if (dropTargetWindow != IntPtr.Zero && dropTargetWindow != mainWindowHandle)
                    {
                        SelectTextInTargetWindow(dropTargetWindow);
                    }
                    
                    // HWND_TOPMOST 재설정 제거 - Deactivated 이벤트가 자연스럽게 처리
                }
                
                // Note: Temp files are not deleted automatically
                // Windows will clean up temp files periodically, and deleting them too early
                // can cause issues with applications (like Slack) that need time to read the files
            }
            catch (Exception ex)
            {
                ShowAllWindowsAfterDrag(IntPtr.Zero); // Restore windows even on error
                System.Windows.MessageBox.Show($"Multi drag failed: {ex.Message}", "Error", 
                    System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            }
        }

        private string? CreateTempFileFromBitmap(System.Drawing.Bitmap bitmap)
        {
            try
            {
                var tempDir = Path.GetTempPath();
                
                // ★ 임시 디렉토리 존재 확인 및 생성
                try
                {
                    if (!Directory.Exists(tempDir))
                    {
                        Directory.CreateDirectory(tempDir);
                        System.Diagnostics.Debug.WriteLine($"📁 Created temp directory: {tempDir}");
                    }
                }
                catch (Exception dirEx)
                {
                    System.Diagnostics.Debug.WriteLine($"❌ Failed to create temp directory: {dirEx.Message}");
                    return null;
                }
                
                // ✅ 파일 이름 단순화: Screenshot_{14자리 역순 타임스탬프}.png
                long unixTimestampMs = DateTimeOffset.Now.ToUnixTimeMilliseconds();
                long reverseTimestamp = 99999999999999 - unixTimestampMs; // 14자리 역순
                var fileName = $"Screenshot_{reverseTimestamp}.png";
                var fullPath = Path.Combine(tempDir, fileName);
                
                // Save original bitmap without padding for better compatibility
                try
                {
                    bitmap.Save(fullPath, System.Drawing.Imaging.ImageFormat.Png);
                    System.Diagnostics.Debug.WriteLine($"💾 Temp file saved: {fullPath}");
                }
                catch (Exception saveEx)
                {
                    System.Diagnostics.Debug.WriteLine($"❌ Bitmap.Save in CreateTempFileFromBitmap 실패:");
                    System.Diagnostics.Debug.WriteLine($"   경로: {fullPath}");
                    System.Diagnostics.Debug.WriteLine($"   예외 타입: {saveEx.GetType().Name}");
                    System.Diagnostics.Debug.WriteLine($"   메시지: {saveEx.Message}");
                    throw;
                }
                
                return fullPath;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ Failed to create temp file from bitmap: {ex.Message}");
                System.Diagnostics.Debug.WriteLine($"   스택 트레이스: {ex.StackTrace}");
                return null;
            }
        }

        // Optimized temp file creation for multi-drag operations
        // ★ 멀티 캡처용 캐시 폴더 사용 (ApplicationData\CaptureDrag\Cache)
        private string? CreateTempFileFromBitmapFast(System.Drawing.Bitmap bitmap)
        {
            try
            {
                // ★ 멀티 캡처용 캐시 폴더 경로 생성 (ApplicationData\CaptureDrag\Cache)
                var appDataPath = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                var cacheDirectory = Path.Combine(appDataPath, "CaptureDrag", "Cache");
                
                // ★★★★★★★★★★★★★★★★
                // ★ 이 코드가 핵심: 폴더가 없으면 생성, 있으면 아무것도 안 함
                // ★ Directory.CreateDirectory()는 이미 폴더가 있으면 아무것도 하지 않습니다
                try
                {
                    Directory.CreateDirectory(cacheDirectory);
                    System.Diagnostics.Debug.WriteLine($"📁 Cache directory ready: {cacheDirectory}");
                }
                catch (Exception dirEx)
                {
                    System.Diagnostics.Debug.WriteLine($"❌ Failed to create cache directory: {dirEx.Message}");
                    return null;
                }
                // ★★★★★★★★★★★★★★★★
                
                var tempDir = cacheDirectory;
                // ✅ 파일 이름 단순화: Screenshot_{14자리 역순 타임스탬프}.png
                long unixTimestampMs = DateTimeOffset.Now.ToUnixTimeMilliseconds();
                long reverseTimestamp = 99999999999999 - unixTimestampMs; // 14자리 역순
                var fileName = $"Screenshot_{reverseTimestamp}.png";
                var fullPath = Path.Combine(tempDir, fileName);
                
                // ★ 파일 경로의 디렉토리도 다시 확인 (Task.Run 내부에서도 확인)
                try
                {
                    var directory = Path.GetDirectoryName(fullPath);
                    if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                    {
                        Directory.CreateDirectory(directory);
                        System.Diagnostics.Debug.WriteLine($"📁 Created directory in CreateTempFileFromBitmapFast: {directory}");
                    }
                }
                catch (Exception dirEx)
                {
                    System.Diagnostics.Debug.WriteLine($"❌ Failed to create directory for file: {dirEx.Message}");
                    return null;
                }
                
                // Save with optimized settings for speed
                try
                {
                    bitmap.Save(fullPath, System.Drawing.Imaging.ImageFormat.Png);
                    System.Diagnostics.Debug.WriteLine($"💾 Temp file saved successfully (multi-capture cache): {fullPath}");
                }
                catch (Exception saveEx)
                {
                    System.Diagnostics.Debug.WriteLine($"❌ Bitmap.Save in CreateTempFileFromBitmapFast 실패:");
                    System.Diagnostics.Debug.WriteLine($"   경로: {fullPath}");
                    System.Diagnostics.Debug.WriteLine($"   예외 타입: {saveEx.GetType().Name}");
                    System.Diagnostics.Debug.WriteLine($"   메시지: {saveEx.Message}");
                    System.Diagnostics.Debug.WriteLine($"   스택 트레이스: {saveEx.StackTrace}");
                    return null;
                }
                
                // ★ 저장된 파일이 실제로 존재하는지 확인
                if (!File.Exists(fullPath))
                {
                    System.Diagnostics.Debug.WriteLine($"❌ Saved file does not exist: {fullPath}");
                    return null;
                }
                
                return fullPath;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ CreateTempFileFromBitmapFast 전체 실패:");
                System.Diagnostics.Debug.WriteLine($"   예외 타입: {ex.GetType().Name}");
                System.Diagnostics.Debug.WriteLine($"   메시지: {ex.Message}");
                System.Diagnostics.Debug.WriteLine($"   스택 트레이스: {ex.StackTrace}");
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
                    
                    // ★ 임시 디렉토리 존재 확인 및 생성
                    try
                    {
                        if (!Directory.Exists(tempPath))
                        {
                            Directory.CreateDirectory(tempPath);
                            System.Diagnostics.Debug.WriteLine($"📁 Created temp directory: {tempPath}");
                        }
                    }
                    catch (Exception dirEx)
                    {
                        System.Diagnostics.Debug.WriteLine($"❌ Failed to create temp directory: {dirEx.Message}");
                        return null;
                    }
                    
                    var fileName = $"Screenshot_{DateTime.Now:yyyyMMdd_HHmmss}.png";
                    var fullPath = Path.Combine(tempPath, fileName);
                    
                    // Save original bitmap without padding for better compatibility
                    try
                    {
                        _currentBitmap.Save(fullPath, System.Drawing.Imaging.ImageFormat.Png);
                        System.Diagnostics.Debug.WriteLine($"💾 Temp file saved: {fullPath}");
                    }
                    catch (Exception saveEx)
                    {
                        System.Diagnostics.Debug.WriteLine($"❌ Bitmap.Save in CreateTempFile (temp) 실패:");
                        System.Diagnostics.Debug.WriteLine($"   경로: {fullPath}");
                        System.Diagnostics.Debug.WriteLine($"   예외 타입: {saveEx.GetType().Name}");
                        System.Diagnostics.Debug.WriteLine($"   메시지: {saveEx.Message}");
                        return null;
                    }
                    
                    return fullPath;
                }

                // ★ 폴더가 존재하지 않으면 생성 (GDI+ 오류 방지)
                try
                {
                    if (!Directory.Exists(screenshotFolder))
                    {
                        Directory.CreateDirectory(screenshotFolder);
                        System.Diagnostics.Debug.WriteLine($"📁 Created screenshot folder: {screenshotFolder}");
                    }
                }
                catch (Exception dirEx)
                {
                    System.Diagnostics.Debug.WriteLine($"❌ Failed to create screenshot folder: {dirEx.Message}");
                    return null;
                }

                // Save to configured folder
                var now2 = DateTime.Now;
                // ✅ 역순 타임스탬프: 최신 파일이 파일 탐색기에서 맨 위에 오도록
                long reverseTimestamp2 = long.MaxValue - now2.Ticks;
                var fileName2 = $"{reverseTimestamp2}_Screenshot_{now2:yyyyMMdd_HHmmss}.png";
                var fullPath2 = Path.Combine(screenshotFolder, fileName2);
                
                // ★ 파일 경로의 디렉토리도 확인
                try
                {
                    var directory = Path.GetDirectoryName(fullPath2);
                    if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                    {
                        Directory.CreateDirectory(directory);
                        System.Diagnostics.Debug.WriteLine($"📁 Created directory for file: {directory}");
                    }
                }
                catch (Exception dirEx)
                {
                    System.Diagnostics.Debug.WriteLine($"❌ Failed to create directory for file: {dirEx.Message}");
                    return null;
                }

                // Save original bitmap without padding for better compatibility
                try
                {
                    _currentBitmap.Save(fullPath2, System.Drawing.Imaging.ImageFormat.Png);
                    System.Diagnostics.Debug.WriteLine($"💾 Screenshot saved to: {fullPath2}");
                }
                catch (Exception saveEx)
                {
                    System.Diagnostics.Debug.WriteLine($"❌ Bitmap.Save in CreateTempFile (folder) 실패:");
                    System.Diagnostics.Debug.WriteLine($"   경로: {fullPath2}");
                    System.Diagnostics.Debug.WriteLine($"   예외 타입: {saveEx.GetType().Name}");
                    System.Diagnostics.Debug.WriteLine($"   메시지: {saveEx.Message}");
                    return null;
                }
                
                return fullPath2;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ CreateTempFile 전체 실패: {ex.Message}");
                System.Diagnostics.Debug.WriteLine($"   스택 트레이스: {ex.StackTrace}");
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
                
                // ★ 임시 디렉토리 존재 확인 및 생성
                try
                {
                    if (!Directory.Exists(tempPath))
                    {
                        Directory.CreateDirectory(tempPath);
                        System.Diagnostics.Debug.WriteLine($"📁 Created temp directory: {tempPath}");
                    }
                }
                catch (Exception dirEx)
                {
                    System.Diagnostics.Debug.WriteLine($"❌ Failed to create temp directory: {dirEx.Message}");
                    return null;
                }
                
                var fileName = $"Screenshot_{Guid.NewGuid():N}.png";
                var fullPath = Path.Combine(tempPath, fileName);
                
                // Save with optimized settings for speed
                try
                {
                    _currentBitmap.Save(fullPath, System.Drawing.Imaging.ImageFormat.Png);
                    System.Diagnostics.Debug.WriteLine($"💾 Temp file saved (fast): {fullPath}");
                }
                catch (Exception saveEx)
                {
                    System.Diagnostics.Debug.WriteLine($"❌ Bitmap.Save in CreateTempFileFast 실패:");
                    System.Diagnostics.Debug.WriteLine($"   경로: {fullPath}");
                    System.Diagnostics.Debug.WriteLine($"   예외 타입: {saveEx.GetType().Name}");
                    System.Diagnostics.Debug.WriteLine($"   메시지: {saveEx.Message}");
                    return null;
                }
                
                return fullPath;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ CreateTempFileFast 전체 실패: {ex.Message}");
                System.Diagnostics.Debug.WriteLine($"   스택 트레이스: {ex.StackTrace}");
                return null;
            }
        }



        private void OpenFolderButton_Click(object sender, RoutedEventArgs e)
        {
            // 메인창을 활성화하여 버튼 이벤트가 제대로 처리되도록 함
            this.Activate();
            
            try
            {
                // Check if folder manager window is already open
                var existingWindow = Application.Current.Windows.OfType<FolderManagerWindow>().FirstOrDefault(w => w.IsVisible);
                
                if (existingWindow != null)
                {
                    // Window is open, close it
                    existingWindow.Close();
                    System.Diagnostics.Debug.WriteLine("📂 Folder Manager window closed");
                }
                else
            {
                // Open the folder manager window
                var folderManagerWindow = new FolderManagerWindow
                {
                    Owner = this
                };
                folderManagerWindow.Show();
                
                System.Diagnostics.Debug.WriteLine("📂 Folder Manager window opened");
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to open/close folder manager: {ex.Message}");
                System.Windows.MessageBox.Show($"폴더 관리 창을 열거나 닫을 수 없습니다: {ex.Message}", "오류", 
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
            
            // 2. ✅ 캐시 파일 청소: 모든 원본 파일 삭제 (임시 파일 + 설정 경로의 캡처 파일)
            int deletedFileCount = 0;
            for (int i = 0; i < _thumbnailFilePaths.Count; i++)
            {
                string? filePath = _thumbnailFilePaths[i];
                if (!string.IsNullOrEmpty(filePath) && File.Exists(filePath))
                {
                    try
                    {
                        // ✅ Clear All 시 모든 캐시 파일 삭제 (임시 파일 + 설정 경로의 캡처 파일 모두 삭제)
                        // 사용자가 명시적으로 저장한 파일도 Clear All 시 삭제 (캐시 파일로 간주)
                        File.Delete(filePath);
                        deletedFileCount++;
                        System.Diagnostics.Debug.WriteLine($"🗑️ Deleted cache file in Clear All: {filePath}");
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"⚠️ Failed to delete file {filePath} in Clear All: {ex.Message}");
                    }
                }
            }
            
            // ✅ _tempFilesToCleanup 목록의 파일도 삭제
            lock (_tempFilesToCleanup)
            {
                foreach (var tempFile in _tempFilesToCleanup.ToList())
                {
                    try
                    {
                        if (File.Exists(tempFile))
                        {
                            File.Delete(tempFile);
                            deletedFileCount++;
                            System.Diagnostics.Debug.WriteLine($"🗑️ Deleted temp file from cleanup list: {tempFile}");
                        }
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"⚠️ Failed to delete temp file {tempFile}: {ex.Message}");
                    }
                }
                _tempFilesToCleanup.Clear();
            }
            
            System.Diagnostics.Debug.WriteLine($"✅ Deleted {deletedFileCount} cache file(s) in Clear All");
            
            // 3. Clear all bitmap resources with proper disposal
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
            
            // 4. Clear all lists and collections
            _thumbnailBorders.Clear();
            _thumbnailFilePaths.Clear();
            _selectedThumbnailIndices.Clear();
            _selectionOrder.Clear();
            _selectionNumberBackgrounds.Clear();
            _selectionNumbers.Clear();
            _thumbnailEditButtons.Clear();
            _thumbnailDeleteButtons.Clear();
            
            // 4. Clear the canvas completely
            CapturedImagesPanel.Children.Clear();
            
            // 5. Reset all state variables
            
            // 6. 썸네일이 모두 사라졌으므로 일반 창으로 복구
            DisableNoActivateMode();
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
            
            // 8. Show drag area hint when no thumbnails are present
            var dragAreaHint = CapturedImagesPanel.FindName("DragAreaHint") as System.Windows.Controls.TextBlock;
            if (dragAreaHint != null)
            {
                dragAreaHint.Visibility = System.Windows.Visibility.Visible;
            }
            
            // 9. 썸네일이 모두 사라졌으므로 썸네일 영역을 숨기고 창 크기 축소
            ThumbnailContentArea.Visibility = System.Windows.Visibility.Collapsed;
            this.Dispatcher.InvokeAsync(() =>
            {
                // 창 크기를 원래 크기로 복귀 (300px)
                if (this.Height > 300)
                {
                    this.Height = 300;
                }
                System.Diagnostics.Debug.WriteLine("✅ Collapsed thumbnail area after clearing all");
            }, System.Windows.Threading.DispatcherPriority.Loaded);
            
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
                        _editorWindow.FilePathChanged -= EditorWindow_FilePathChanged;
                        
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
            
            // 최소화 시에도 작업 표시줄에 남아있음 (일반적인 Windows 앱 동작)
            // Windows 시작 시에만 CheckStartupSettingsAndHideIfNeeded에서 트레이에만 표시됨
            if (this.WindowState == System.Windows.WindowState.Minimized)
            {
                System.Diagnostics.Debug.WriteLine("📦 Window minimized - remains in taskbar");
                
                // Ensure the window stays visible in the taskbar when minimized
                if (!this.ShowInTaskbar)
                {
                    this.ShowInTaskbar = true;
                    System.Diagnostics.Debug.WriteLine("📦 Restored ShowInTaskbar while minimized");
                }
                
                // EditorWindow도 함께 숨기기
                if (_editorWindow != null)
                {
                    _editorWindow.Hide();
                }
                
                // ✅ 메모리 최적화: 트레이로 이동 시 불필요한 리소스 해제
                OptimizeMemoryForTrayMode();
                
                // 작업 표시줄에는 유지 (ShowInTaskbar = true, 기본값)
                // 창만 최소화하고 작업 표시줄에는 표시
                // this.ShowInTaskbar는 기본값인 true로 유지됨
                return;
            }
            
            // Adjust CapturesGroupBox based on window state
            // CapturesContainer 제거됨 - ScrollViewer만 사용
            
            // Update Canvas size after state change
            this.Dispatcher.BeginInvoke(new Action(() => {
                UpdateThumbnailPositions();
            }), System.Windows.Threading.DispatcherPriority.Loaded);
        }
        
        /// <summary>
        /// 트레이 모드로 이동할 때 메모리를 최적화합니다.
        /// 썸네일이 없을 때만 불필요한 리소스를 해제하여 메모리 사용량을 줄입니다.
        /// </summary>
        private void OptimizeMemoryForTrayMode()
        {
            try
            {
                // 썸네일이 없을 때만 최적화 (사용 중인 리소스는 유지)
                if (_thumbnailBitmaps.Count == 0 && _thumbnailBorders.Count == 0)
                {
                    System.Diagnostics.Debug.WriteLine("🧹 Optimizing memory for tray mode (no thumbnails)");
                    
                    // 1. 캐시된 썸네일 크기 정보 초기화
                    _cachedThumbnailSizeInfo = null;
                    
                    // 2. 타이머 정리 (호버 타이머 등)
                    foreach (var timer in _thumbnailHoverShowTimers.Values)
                    {
                        timer?.Stop();
                    }
                    _thumbnailHoverShowTimers.Clear();
                    
                    foreach (var timer in _thumbnailHoverHideTimers.Values)
                    {
                        timer?.Stop();
                    }
                    _thumbnailHoverHideTimers.Clear();
                    
                    // 3. UI 캐시 초기화 (필요시)
                    // _cachedThumbnailBorderStyle 등은 유지 (재사용 가능)
                    
                    // 4. 가비지 컬렉션 강제 실행 (백그라운드에서 실행하여 UI 블로킹 방지)
                    System.Threading.Tasks.Task.Run(() =>
                    {
                        System.Threading.Thread.Sleep(500); // 0.5초 후 실행하여 UI 반응성 유지
                        
                        // 더 적극적인 GC 실행
                        for (int i = 0; i <= GC.MaxGeneration; i++)
                        {
                            GC.Collect(i, GCCollectionMode.Forced, false);
                        }
                        GC.WaitForPendingFinalizers();
                        
                        // 한 번 더 실행하여 완전히 정리
                        for (int i = 0; i <= GC.MaxGeneration; i++)
                        {
                            GC.Collect(i, GCCollectionMode.Forced, false);
                        }
                        
                        var process = System.Diagnostics.Process.GetCurrentProcess();
                        var memoryMB = process.WorkingSet64 / 1024 / 1024;
                        System.Diagnostics.Debug.WriteLine($"🧹 Memory after tray optimization: {memoryMB} MB");
                    });
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine($"🧹 Skipping memory optimization (thumbnails present: {_thumbnailBitmaps.Count})");
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to optimize memory for tray mode: {ex.Message}");
            }
        }

        private void MainWindow_Activated(object? sender, EventArgs e)
        {
            try
            {
                // WS_EX_NOACTIVATE 모드가 활성화되어 있다면 해제 (창이 클릭되었을 때 활성화되도록)
                var mainWindowHandle = GetMainWindowHandle();
                if (mainWindowHandle != IntPtr.Zero)
                {
                    IntPtr currentStyle = GetWindowLong(mainWindowHandle, GWL_EXSTYLE);
                    if ((currentStyle.ToInt64() & WS_EX_NOACTIVATE) != 0)
                    {
                        // WS_EX_NOACTIVATE 모드 해제하여 정상적인 창 활성화 허용
                        DisableNoActivateMode();
                        System.Diagnostics.Debug.WriteLine("✅ Disabled WS_EX_NOACTIVATE mode on activation");
                    }
                }
                
                // 창 상태 복원
                if (this.WindowState == WindowState.Minimized)
                {
                    this.WindowState = WindowState.Normal;
                }
                
                // Topmost 해제 (정상적인 창 동작)
                if (this.Topmost)
                {
                    this.Topmost = false;
                }
                
                // 창을 앞으로 가져오기
                this.Activate();
                this.Focus();
                
                // ✅ 우리 앱 내에서만: EditorWindow가 열려있을 때 MainWindow 활성화 처리
                // - EditorWindow가 활성화되면 MainWindow는 흐리게 표시됨 (EditorWindow_Activated에서 처리)
                // - MainWindow를 클릭하면 EditorWindow를 강제로 활성화하지 않고 MainWindow만 활성화
            if (_currentEditorWindow != null && _currentEditorWindow.IsVisible)
            {
                try
                {
                        // EditorWindow의 Topmost를 명시적으로 해제 (정상적인 창 동작 보장)
                        _currentEditorWindow.Topmost = false;
                        // EditorWindow를 강제로 활성화하지 않음 - 사용자가 선택한 창이 최상단에 오도록 허용
                        // MainWindow가 활성화되면 EditorWindow는 비활성화 상태로 유지 (다른 앱처럼)
                }
                catch (Exception ex)
                {
                        System.Diagnostics.Debug.WriteLine($"⚠️ Failed to update editor window: {ex.Message}");
                    }
                }
                
                System.Diagnostics.Debug.WriteLine("✅ Main window activated (normal behavior)");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Error in MainWindow_Activated: {ex.Message}");
            }
        }

        private void MainWindow_Deactivated(object? sender, EventArgs e)
        {
            // 다른 창이 활성화되면 그 창 바로 뒤로 이동 (한 칸만)
            try
            {
                // 현재 활성화된 창의 핸들을 가져옴
                IntPtr foregroundWindow = GetForegroundWindow();
                IntPtr mainWindowHandle = GetMainWindowHandle();
                
                if (foregroundWindow != IntPtr.Zero && mainWindowHandle != IntPtr.Zero && foregroundWindow != mainWindowHandle)
                {
                    // 활성화된 창 바로 뒤로 배치 (한 칸만 뒤로)
                    SetWindowPos(mainWindowHandle, foregroundWindow, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE);
                    this.Topmost = false;
                }
                else
                {
                    // 폴백: Topmost만 해제
                    this.Topmost = false;
                }
            }
            catch (Exception ex)
            {
                // 에러 발생 시 안전하게 Topmost만 해제
                this.Topmost = false;
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to move window behind: {ex.Message}");
            }
        }

        private void MainWindow_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            // 트레이에서 Exit를 선택한 경우는 그냥 종료
            if (App.IsExitingFromTray)
            {
                // 앱 종료 시 임시 파일 정리
                CleanupTempFiles();
                return; // 그냥 종료
            }
            
            // X 버튼을 눌러도 트레이로 최소화 (완전 종료하지 않음)
            e.Cancel = true;
            this.ShowInTaskbar = false;
            this.Hide();
            
            // EditorWindow도 함께 숨기기
            if (_editorWindow != null)
            {
                _editorWindow.Hide();
            }
            
            // 트레이 아이콘 알림 생략
        }

        /// <summary>
        /// Cleanup temporary files created for drag and drop operations
        /// </summary>
        private void CleanupTempFiles()
        {
            lock (_tempFilesToCleanup)
            {
                foreach (var tempFile in _tempFilesToCleanup.ToList()) // ToList to avoid modification during iteration
        {
            try
            {
                        if (File.Exists(tempFile))
                        {
                            File.Delete(tempFile);
#if DEBUG
                            System.Diagnostics.Debug.WriteLine($"🗑️ Cleaned up temp file on exit: {tempFile}");
#endif
                        }
                    }
                    catch
                    {
                        // 파일이 아직 사용 중이면 무시
                    }
                }
                _tempFilesToCleanup.Clear();
            }
        }

        
        private void SelectTextInTargetWindow(IntPtr targetWindow)
                    {
                        try
                        {
                // 이전 예약된 작업 취소 (새로운 드롭이 시작되면 이전 작업은 무시)
                if (_selectTextCancellationTokenSource != null)
                {
                    _selectTextCancellationTokenSource.Cancel();
                    _selectTextCancellationTokenSource.Dispose();
                }
                
                IntPtr mainWindowHandle = GetMainWindowHandle();
                
                // 우리 앱이 포그라운드면 키 전송하지 않음
                if (targetWindow == IntPtr.Zero || targetWindow == mainWindowHandle)
                {
                    System.Diagnostics.Debug.WriteLine("⚠️ No valid target window to send key (main window or invalid)");
                                return;
                            }
                            
                // 재시도 로직: 드롭된 앱이 포그라운드가 될 때까지 대기 후 키 전송
                System.Threading.Tasks.Task.Run(async () =>
                {
                    bool keySent = false;
                    for (int attempt = 0; attempt < 10 && !keySent; attempt++)
                    {
                        // 각 시도마다 지연 (총 최대 500ms 대기)
                        await System.Threading.Tasks.Task.Delay(50);
                        
                        if (keySent) break; // 이미 성공하면 종료
                        
                        // 포그라운드 창 확인 (GetForegroundWindow는 스레드 안전하므로 Dispatcher 불필요)
                        try
                        {
                            IntPtr currentForeground = GetForegroundWindow();
                            
                            // 포그라운드 창이 타겟 창과 일치하고, 우리 앱이 아니면 키 전송
                            if (currentForeground != IntPtr.Zero && 
                                currentForeground != mainWindowHandle &&
                                currentForeground == targetWindow)
                            {
                                // 모든 앱에 대해 Tab 키만 전송 (웹사이트와 슬랙은 자동 포커스 지원하지 않음)
                                _ = this.Dispatcher.BeginInvoke(new Action(() =>
                                {
                                    // 일반 앱: Tab 키만 전송
                                    SendMultipleTabKeys(targetWindow, 10);
#if DEBUG
                                    System.Diagnostics.Debug.WriteLine($"✅ Sent multiple Tab keys to foreground window (drop target) on attempt {attempt + 1}");
#endif
                                }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                                
                                keySent = true;
                            }
#if DEBUG
                            else if (attempt == 9) // 마지막 시도
                            {
                                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to send key after 10 attempts (current: {currentForeground}, target: {targetWindow}, main: {mainWindowHandle})");
                            }
#endif
                        }
                        catch (Exception ex)
                        {
#if DEBUG
                            System.Diagnostics.Debug.WriteLine($"❌ Failed to send key on attempt {attempt + 1}: {ex.Message}");
#endif
                        }
                        }
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ Failed to send key: {ex.Message}");
            }
        }
        
        // 오버로드: 기존 호출과의 호환성을 위해
        private void SelectTextInTargetWindow()
        {
            IntPtr foregroundWindow = GetForegroundWindow();
            IntPtr mainWindowHandle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            
            if (foregroundWindow != IntPtr.Zero && foregroundWindow != mainWindowHandle)
            {
                SelectTextInTargetWindow(foregroundWindow);
            }
        }

        private void SendTabKey(IntPtr targetWindow)
        {
            SendMultipleTabKeys(targetWindow, 1);
        }
        
        private void SendMultipleTabKeys(IntPtr targetWindow, int count)
        {
            try
            {
                // 현재 포그라운드 창 확인 - 타겟 창과 다르면 탭키 전송하지 않음
                    IntPtr currentForeground = GetForegroundWindow();
                if (currentForeground != IntPtr.Zero && currentForeground != targetWindow)
                {
#if DEBUG
                    System.Diagnostics.Debug.WriteLine($"⚠️ Foreground window is not target window - skipping Tab key (current: {currentForeground}, target: {targetWindow})");
#endif
                    return;
                }
                
                // 포그라운드 창이 타겟 창과 같으면 탭키를 여러 번 전송 (앱마다 텍스트 필드까지 탭 횟수가 다름)
                System.Threading.Tasks.Task.Run(async () =>
                {
                    for (int i = 0; i < count; i++)
                    {
                        // 각 탭 사이에 약간의 지연 (50ms)
                        if (i > 0)
                        {
                            await System.Threading.Tasks.Task.Delay(50);
                        }
                        
                        // 다시 포그라운드 창 확인 (사용자가 다른 창으로 이동했을 수 있음)
                        IntPtr checkForeground = GetForegroundWindow();
                        if (checkForeground != IntPtr.Zero && checkForeground != targetWindow)
                        {
#if DEBUG
                            System.Diagnostics.Debug.WriteLine($"⚠️ Foreground window changed during tab key sending - stopping at {i + 1}/{count}");
#endif
                            break;
                        }
                        
                var tabInput = new INPUT[]
                {
                    new INPUT
                    {
                        type = INPUT_KEYBOARD,
                        union = new INPUTUNION
                        {
                            ki = new KEYBDINPUT
                            {
                                wVk = VK_TAB,
                                wScan = 0,
                                dwFlags = 0,
                                time = 0,
                                dwExtraInfo = IntPtr.Zero
                            }
                        }
                    },
                    new INPUT
                    {
                        type = INPUT_KEYBOARD,
                        union = new INPUTUNION
                        {
                            ki = new KEYBDINPUT
                            {
                                wVk = VK_TAB,
                                wScan = 0,
                                dwFlags = KEYEVENTF_KEYUP,
                                time = 0,
                                dwExtraInfo = IntPtr.Zero
                            }
                        }
                    }
                };
                SendInput(2, tabInput, Marshal.SizeOf(typeof(INPUT)));
                        System.Diagnostics.Debug.WriteLine($"✅ Sent Tab key {i + 1}/{count} to foreground window");
                    }
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ Failed to send Tab key: {ex.Message}");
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
            
            // Initialize cached window handle when window is ready
            if (_cachedMainWindowHandle == null || _cachedMainWindowHandle.Value == IntPtr.Zero)
            {
                _cachedMainWindowHandle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            }
        }

        private IntPtr HwndSourceHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            // Handle WM_MOUSEACTIVATE to allow window activation on click
            const int WM_MOUSEACTIVATE = 0x0021;
            const int MA_ACTIVATE = 1;
            
            if (msg == WM_MOUSEACTIVATE)
            {
                // If WS_EX_NOACTIVATE is set, temporarily remove it and allow activation
                try
                {
                    IntPtr currentStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
                    if ((currentStyle.ToInt64() & WS_EX_NOACTIVATE) != 0)
                    {
                        // Temporarily remove WS_EX_NOACTIVATE
                        IntPtr tempStyle = new IntPtr(currentStyle.ToInt64() & ~WS_EX_NOACTIVATE);
                        SetWindowLong(hwnd, GWL_EXSTYLE, tempStyle);
                        
                        // Allow activation
                        System.Threading.Tasks.Task.Delay(50).ContinueWith(_ =>
                        {
                            this.Dispatcher.Invoke(() =>
                            {
                                // Restore WS_EX_NOACTIVATE only (HWND_TOPMOST 제거 - Deactivated 이벤트가 자연스럽게 처리)
                                SetWindowLong(hwnd, GWL_EXSTYLE, currentStyle);
                            });
                        });
                    }
                    // Return MA_ACTIVATE to allow normal activation
                    return new IntPtr(MA_ACTIVATE);
                }
                catch
                {
                    return new IntPtr(MA_ACTIVATE);
                }
            }
            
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
                try
                {
                    // ★ 파일 경로의 디렉토리 확인 및 생성
                    var directory = Path.GetDirectoryName(tempFile);
                    if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                    {
                        Directory.CreateDirectory(directory);
                        System.Diagnostics.Debug.WriteLine($"📁 Created directory for temp file: {directory}");
                    }
                    
                    bitmap.Save(tempFile, System.Drawing.Imaging.ImageFormat.Png);
                    System.Diagnostics.Debug.WriteLine($"💾 Temp file saved: {tempFile}");
                }
                catch (Exception saveEx)
                {
                    System.Diagnostics.Debug.WriteLine($"❌ Bitmap.Save in ShowImageInDefaultViewer 실패:");
                    System.Diagnostics.Debug.WriteLine($"   경로: {tempFile}");
                    System.Diagnostics.Debug.WriteLine($"   예외 타입: {saveEx.GetType().Name}");
                    System.Diagnostics.Debug.WriteLine($"   메시지: {saveEx.Message}");
                    return;
                }

                // Open with default image viewer
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = tempFile,
                        UseShellExecute = true
                    });
                    System.Diagnostics.Debug.WriteLine($"✅ Image opened in default viewer: {tempFile}");
                }
                catch (Exception processEx)
                {
                    System.Diagnostics.Debug.WriteLine($"❌ Process.Start in ShowImageInDefaultViewer 실패:");
                    System.Diagnostics.Debug.WriteLine($"   파일: {tempFile}");
                    System.Diagnostics.Debug.WriteLine($"   예외 타입: {processEx.GetType().Name}");
                    System.Diagnostics.Debug.WriteLine($"   메시지: {processEx.Message}");
                }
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
                var screen = System.Windows.Forms.Screen.PrimaryScreen;
                if (screen == null) return;
                var workingArea = screen.WorkingArea;
                
                // Position main window at top-left with 40px margin (20px + 20px more down)
                const int margin = 40;
                this.Left = workingArea.Left + margin;
                this.Top = workingArea.Top + margin;
                
                System.Diagnostics.Debug.WriteLine($"🪟 Window positioned at top-left: ({this.Left}, {this.Top})");
                System.Diagnostics.Debug.WriteLine($"📺 Working area: {workingArea}");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ Failed to set window position: {ex.Message}");
                // Fallback to top-left with margin
                const int fallbackLeftMargin = 60;
                const int fallbackTopMargin = 60;
                this.Left = fallbackLeftMargin;
                this.Top = fallbackTopMargin;
            }
        }

        // Windows API for getting system metrics (kept for potential future use)
        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int nIndex);

        // Thumbnail selection methods
        private void SelectThumbnail(int index)
        {
            if (index < 0 || index >= _thumbnailBorders.Count) return;

            // Set new single selection
            _selectedThumbnailIndex = index;
            _selectedThumbnailIndices.Add(index);
            
            // ✅ BorderBrush와 BorderThickness를 명시적으로 설정
            _thumbnailBorders[index].BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(30, 58, 138)); // Dark blue (#1E3A8A - multi-capture color)
            _thumbnailBorders[index].BorderThickness = new System.Windows.Thickness(4); // Thicker border for clear feedback
            _thumbnailBorders[index].Style = _cachedSelectedThumbnailBorderStyle;

            // Add to selection order if not already present
            if (!_selectionOrder.Contains(index))
            {
                _selectionOrder.Add(index);
            }
            
            // 선택된 썸네일에서 호버 버튼 숨김 (선택 상태 강화)
            if (index >= 0 && index < _thumbnailEditButtons.Count && index < _thumbnailDeleteButtons.Count)
            {
                _thumbnailEditButtons[index].Visibility = System.Windows.Visibility.Collapsed;
                _thumbnailDeleteButtons[index].Visibility = System.Windows.Visibility.Collapsed;
                
                // 호버 타이머도 정리
                if (_thumbnailHoverShowTimers.ContainsKey(index))
                {
                    _thumbnailHoverShowTimers[index].Stop();
                    _thumbnailHoverShowTimers[index].Tick -= (timerSender, timerArgs) => { };
                    _thumbnailHoverShowTimers.Remove(index);
                }
                if (_thumbnailHoverHideTimers.ContainsKey(index))
                {
                    _thumbnailHoverHideTimers[index].Stop();
                    _thumbnailHoverHideTimers[index].Tick -= (timerSender, timerArgs) => { };
                    _thumbnailHoverHideTimers.Remove(index);
                }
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
                
                // 선택 해제 후 버튼 즉시 숨김
                if (index >= 0 && index < _thumbnailEditButtons.Count && index < _thumbnailDeleteButtons.Count)
                {
                    // 선택 해제 시 버튼 즉시 숨김 (호버 타이머도 정리)
                    _thumbnailEditButtons[index].Visibility = System.Windows.Visibility.Collapsed;
                    _thumbnailDeleteButtons[index].Visibility = System.Windows.Visibility.Collapsed;
                    
                    // 호버 타이머도 정리
                    if (_thumbnailHoverShowTimers.ContainsKey(index))
                    {
                        _thumbnailHoverShowTimers[index].Stop();
                        _thumbnailHoverShowTimers[index].Tick -= (timerSender, timerArgs) => { };
                        _thumbnailHoverShowTimers.Remove(index);
                    }
                    if (_thumbnailHoverHideTimers.ContainsKey(index))
                    {
                        _thumbnailHoverHideTimers[index].Stop();
                        _thumbnailHoverHideTimers[index].Tick -= (timerSender, timerArgs) => { };
                        _thumbnailHoverHideTimers.Remove(index);
                    }
                }
            }
            else
            {
                // Select
                _selectedThumbnailIndices.Add(index);
                
                // ✅ BorderBrush와 BorderThickness를 명시적으로 설정 (SelectThumbnail과 동일하게)
                _thumbnailBorders[index].BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(30, 58, 138)); // Dark blue (#1E3A8A - multi-capture color)
                _thumbnailBorders[index].BorderThickness = new System.Windows.Thickness(4); // Thicker border for clear feedback
                _thumbnailBorders[index].Style = _cachedSelectedThumbnailBorderStyle;
                
                // Add to selection order if not already present
                if (!_selectionOrder.Contains(index))
                {
                    _selectionOrder.Add(index);
                }
                
                // Update single selection index
                _selectedThumbnailIndex = index;
                
                // 선택된 썸네일에서 호버 버튼 숨김 (선택 상태 강화)
                if (index >= 0 && index < _thumbnailEditButtons.Count && index < _thumbnailDeleteButtons.Count)
                {
                    _thumbnailEditButtons[index].Visibility = System.Windows.Visibility.Collapsed;
                    _thumbnailDeleteButtons[index].Visibility = System.Windows.Visibility.Collapsed;
                    
                    // 호버 타이머도 정리
                    if (_thumbnailHoverShowTimers.ContainsKey(index))
                    {
                        _thumbnailHoverShowTimers[index].Stop();
                        _thumbnailHoverShowTimers[index].Tick -= (timerSender, timerArgs) => { };
                        _thumbnailHoverShowTimers.Remove(index);
                    }
                    if (_thumbnailHoverHideTimers.ContainsKey(index))
                    {
                        _thumbnailHoverHideTimers[index].Stop();
                        _thumbnailHoverHideTimers[index].Tick -= (timerSender, timerArgs) => { };
                        _thumbnailHoverHideTimers.Remove(index);
                    }
                }
            }

            // Update selection numbers
            UpdateSelectionNumbers();
            
            // 디버깅: 다중 선택 상태 출력
            System.Diagnostics.Debug.WriteLine($"🔄 ToggleThumbnailSelection - Index: {index}, SelectedCount: {_selectedThumbnailIndices.Count}, SelectionOrder: [{string.Join(", ", _selectionOrder)}], SelectedIndices: [{string.Join(", ", _selectedThumbnailIndices)}]");
            
            // Open editor window based on selection (only if capture toolbar is not active AND not in continuous mode)
            // ✅ 에디터는 이제 편집 버튼(🎨)으로만 수동으로 열림
            System.Diagnostics.Debug.WriteLine("🎨 Thumbnail toggled - use Edit button (🎨) to open editor");

            // Ensure focus for keyboard input
            this.Focus();
        }

        private void ClearAllSelections()
        {
            System.Diagnostics.Debug.WriteLine($"🧹 ClearAllSelections: Resetting all {_thumbnailBorders.Count} thumbnails (selected: {_selectedThumbnailIndices.Count})");
            
            // ✅ 전체 Border 초기화 (인덱스 시프트 문제 및 잔상 문제 해결)
            for (int i = 0; i < _thumbnailBorders.Count; i++)
            {
                // 모든 Border를 기본 상태로 리셋
                _thumbnailBorders[i].Style = _cachedThumbnailBorderStyle;
                _thumbnailBorders[i].BorderBrush = System.Windows.Media.Brushes.Transparent;
                _thumbnailBorders[i].BorderThickness = new System.Windows.Thickness(1);
                _thumbnailBorders[i].Effect = null;
                
                // 모든 버튼 숨김
                if (i < _thumbnailEditButtons.Count && i < _thumbnailDeleteButtons.Count)
                {
                    _thumbnailEditButtons[i].Visibility = System.Windows.Visibility.Collapsed;
                    _thumbnailDeleteButtons[i].Visibility = System.Windows.Visibility.Collapsed;
                    
                    // 호버 타이머 정리
                    if (_thumbnailHoverShowTimers.ContainsKey(i))
                    {
                        _thumbnailHoverShowTimers[i].Stop();
                        _thumbnailHoverShowTimers[i].Tick -= (timerSender, timerArgs) => { };
                        _thumbnailHoverShowTimers.Remove(i);
                    }
                    if (_thumbnailHoverHideTimers.ContainsKey(i))
                    {
                        _thumbnailHoverHideTimers[i].Stop();
                        _thumbnailHoverHideTimers[i].Tick -= (timerSender, timerArgs) => { };
                        _thumbnailHoverHideTimers.Remove(i);
                    }
                }
            }
            
            // 모델 상태 초기화
            _selectedThumbnailIndices.Clear();
            _selectedThumbnailIndex = -1;
            _selectionOrder.Clear();
            
            // Hide all selection numbers
            UpdateSelectionNumbers();
        }

        private void SelectAllThumbnails()
        {
            ClearAllSelections();
            
            for (int i = 0; i < _thumbnailBorders.Count; i++)
            {
                _selectedThumbnailIndices.Add(i);
                
                // ✅ BorderBrush와 BorderThickness를 명시적으로 설정
                _thumbnailBorders[i].BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(30, 58, 138)); // Dark blue (#1E3A8A - multi-capture color)
                _thumbnailBorders[i].BorderThickness = new System.Windows.Thickness(4); // Thicker border for clear feedback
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

        /// <summary>
        /// 두 색상 사이를 보간합니다 (설정창과 동일한 로직)
        /// </summary>
        private System.Windows.Media.Color InterpolateColor(System.Windows.Media.Color color1, System.Windows.Media.Color color2, double ratio)
        {
            // Clamp ratio between 0 and 1
            ratio = Math.Max(0, Math.Min(1, ratio));
            
            byte r = (byte)(color1.R + (color2.R - color1.R) * ratio);
            byte g = (byte)(color1.G + (color2.G - color1.G) * ratio);
            byte b = (byte)(color1.B + (color2.B - color1.B) * ratio);
            
            return System.Windows.Media.Color.FromRgb(r, g, b);
        }
        

        private void UpdateSelectionNumbers()
        {
            System.Diagnostics.Debug.WriteLine($"🔢 UpdateSelectionNumbers called - SelectionOrder: [{string.Join(", ", _selectionOrder)}], SelectedIndices: [{string.Join(", ", _selectedThumbnailIndices)}], Backgrounds: {_selectionNumberBackgrounds.Count}, Numbers: {_selectionNumbers.Count}");
            
            // ✅ 배경 제거: 모든 버전에서 투명 배경 사용
            var counterBrush = System.Windows.Media.Brushes.Transparent;
            
            // Hide all selection numbers first
            for (int i = 0; i < _selectionNumberBackgrounds.Count; i++)
            {
                if (i < _selectionNumberBackgrounds.Count)
                {
                    _selectionNumberBackgrounds[i].Visibility = System.Windows.Visibility.Collapsed;
                    _selectionNumbers[i].Visibility = System.Windows.Visibility.Collapsed; // TextBlock도 명시적으로 숨김
                    _selectionNumbers[i].Text = ""; // 텍스트도 초기화
                    
                    // Update all TextBlocks in Grid (8 stroke + 1 white)
                    var backgroundElement = _selectionNumberBackgrounds[i];
                    if (backgroundElement is Grid numberGrid)
                    {
                        // 배경색 업데이트 (투명)
                        numberGrid.Background = counterBrush;
                        
                        foreach (var child in numberGrid.Children)
                        {
                            if (child is System.Windows.Controls.TextBlock textBlock)
                            {
                                textBlock.Text = "";
                            }
                        }
                    }
                    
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
                    var numberText = (i + 1).ToString(); // 1, 2, 3, 4...
                    
                    _selectionNumberBackgrounds[index].Visibility = System.Windows.Visibility.Visible;
                    _selectionNumbers[index].Visibility = System.Windows.Visibility.Visible;
                    _selectionNumbers[index].Text = numberText;
                    
                    // Update all TextBlocks in Grid (8 stroke + 1 white) with the same number
                    var backgroundElement = _selectionNumberBackgrounds[index];
                    if (backgroundElement is Grid numberGrid)
                    {
                        // 배경색 업데이트 (투명)
                        numberGrid.Background = counterBrush;
                        
                        foreach (var child in numberGrid.Children)
                        {
                            if (child is System.Windows.Controls.TextBlock textBlock)
                            {
                                textBlock.Text = numberText;
                            }
                        }
                    }
                    else if (backgroundElement is System.Windows.Controls.Border border && border.Child is Grid borderGrid)
                    {
                        foreach (var child in borderGrid.Children)
                        {
                            if (child is System.Windows.Controls.TextBlock textBlock)
                            {
                                textBlock.Text = numberText;
                            }
                        }
                    }
                    
                    System.Diagnostics.Debug.WriteLine($"✅ Showing number {numberText} for thumbnail index {index}");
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

            // ✅ 에디터 창이 열려있으면 삭제 차단 (무시)
            if (_editorWindow != null && _editorWindow.IsVisible)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Cannot delete thumbnail {index} - editor window is open");
                return;
            }

            // Delete immediately without confirmation dialog
            System.Diagnostics.Debug.WriteLine($"🗑️ Deleting thumbnail at index {index}");

            // 호버 타이머 정리
            if (_thumbnailHoverShowTimers.ContainsKey(index))
            {
                _thumbnailHoverShowTimers[index].Stop();
                _thumbnailHoverShowTimers[index].Tick -= (timerSender, timerArgs) => { };
                _thumbnailHoverShowTimers.Remove(index);
            }
            if (_thumbnailHoverHideTimers.ContainsKey(index))
            {
                _thumbnailHoverHideTimers[index].Stop();
                _thumbnailHoverHideTimers[index].Tick -= (timerSender, timerArgs) => { };
                _thumbnailHoverHideTimers.Remove(index);
            }

            // Remove from selection if selected
            if (_selectedThumbnailIndices.Contains(index))
            {
                _selectedThumbnailIndices.Remove(index);
                _selectionOrder.Remove(index);
            }

            // Remove from UI
            if (index < _thumbnailBorders.Count)
            {
                var borderToRemove = _thumbnailBorders[index];
                if (borderToRemove != null)
                {
                    CapturedImagesPanel.Children.Remove(borderToRemove);
                }
            }
            
            // Remove buttons from Canvas
            if (index < _thumbnailEditButtons.Count)
            {
                CapturedImagesPanel.Children.Remove(_thumbnailEditButtons[index]);
            }
            if (index < _thumbnailDeleteButtons.Count)
            {
                CapturedImagesPanel.Children.Remove(_thumbnailDeleteButtons[index]);
            }
            
            // ✅ 메모리 최적화: 원본 파일 삭제 (임시 파일인 경우만)
            if (index < _thumbnailFilePaths.Count)
            {
                string? filePath = _thumbnailFilePaths[index];
                if (!string.IsNullOrEmpty(filePath) && File.Exists(filePath))
                {
                    try
                    {
                        // 임시 파일인 경우에만 삭제 (설정 경로의 파일은 유지)
                        if (filePath.Contains(Path.GetTempPath()))
                        {
                            File.Delete(filePath);
                            System.Diagnostics.Debug.WriteLine($"🗑️ Deleted temp file: {filePath}");
                        }
                        else
                        {
                            System.Diagnostics.Debug.WriteLine($"ℹ️ Keeping configured folder file: {filePath}");
                        }
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"⚠️ Failed to delete file {filePath}: {ex.Message}");
                    }
                }
            }
            
            // Dispose 썸네일 비트맵
            if (index < _thumbnailBitmaps.Count)
            {
                var bitmap = _thumbnailBitmaps[index];
                bitmap?.Dispose();
            }
            
            // Remove from lists
            if (index < _thumbnailBorders.Count) _thumbnailBorders.RemoveAt(index);
            if (index < _thumbnailFilePaths.Count) _thumbnailFilePaths.RemoveAt(index);
            if (index < _thumbnailBitmaps.Count) _thumbnailBitmaps.RemoveAt(index);
            if (index < _selectionNumberBackgrounds.Count) _selectionNumberBackgrounds.RemoveAt(index);
            if (index < _selectionNumbers.Count) _selectionNumbers.RemoveAt(index);
            if (index < _thumbnailEditButtons.Count) _thumbnailEditButtons.RemoveAt(index);
            if (index < _thumbnailDeleteButtons.Count) _thumbnailDeleteButtons.RemoveAt(index);

            // 호버 타이머 인덱스 업데이트 (삭제된 인덱스보다 큰 타이머들의 키를 1씩 감소)
            // 표시 타이머 업데이트
            var showTimersToUpdate = new List<(int oldIdx, System.Windows.Threading.DispatcherTimer timer)>();
            foreach (var kvp in _thumbnailHoverShowTimers.ToList())
            {
                if (kvp.Key > index)
                {
                    showTimersToUpdate.Add((kvp.Key, kvp.Value));
                    _thumbnailHoverShowTimers.Remove(kvp.Key);
                }
            }
            foreach (var (oldIdx, timer) in showTimersToUpdate)
            {
                _thumbnailHoverShowTimers[oldIdx - 1] = timer;
            }
            
            // 숨김 타이머 업데이트
            var hideTimersToUpdate = new List<(int oldIdx, System.Windows.Threading.DispatcherTimer timer)>();
            foreach (var kvp in _thumbnailHoverHideTimers.ToList())
            {
                if (kvp.Key > index)
                {
                    hideTimersToUpdate.Add((kvp.Key, kvp.Value));
                    _thumbnailHoverHideTimers.Remove(kvp.Key);
                }
            }
            foreach (var (oldIdx, timer) in hideTimersToUpdate)
            {
                _thumbnailHoverHideTimers[oldIdx - 1] = timer;
            }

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
            
            // 썸네일이 모두 사라지면 일반 창으로 복구 및 썸네일 영역 숨기기
            if (_thumbnailBorders.Count == 0)
            {
                DisableNoActivateMode();
                
                // 썸네일 영역을 숨기고 창 크기 축소
                ThumbnailContentArea.Visibility = System.Windows.Visibility.Collapsed;
                this.Dispatcher.InvokeAsync(() =>
                {
                    // 창 크기를 원래 크기로 복귀 (300px)
                    if (this.Height > 300)
                    {
                        this.Height = 300;
                    }
                    System.Diagnostics.Debug.WriteLine("✅ Collapsed thumbnail area after deleting last thumbnail");
                }, System.Windows.Threading.DispatcherPriority.Loaded);
            }

            System.Diagnostics.Debug.WriteLine($"✅ Thumbnail deleted. Remaining: {_thumbnailBorders.Count}");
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
            var currentWindowHeight = this.ActualHeight;
            var availableWidth = currentWindowWidth - (padding * 2); // padding 값과 일치
            // ScrollViewer의 실제 높이를 사용 (사용 가능한 높이)
            var availableHeight = CapturesScrollViewer?.ActualHeight ?? (currentWindowHeight - 300); // 대략적인 높이 계산
            
            // Count thumbnails for grid calculation (use _thumbnailBorders list)
            int thumbnailCount = _thumbnailBorders.Count;
            
            var startY = 25.0; // 위쪽 여백
            var startX = 25; // 왼쪽 여백
            
            // 행 간격 설정 (열 간격보다 더 넓게)
            const double ROW_SPACING = 25.0; // 행 간격 (열 간격: 8px, 행 간격: 25px)
            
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
            System.Diagnostics.Debug.WriteLine($"🔧 Size Debug: THUMBNAIL_WIDTH={THUMBNAIL_WIDTH}, COL_SPACING={SPACING}, ROW_SPACING={ROW_SPACING}, startX={startX}, startY={startY}");
            
            // Process thumbnails in 4-column grid layout (Canvas-based)
            // ✅ _thumbnailBorders 순서 기준으로 위치 설정 (인덱스 0 = 최신 캡처 = 왼쪽 상단)
            int currentIndex = 0;
            for (int i = 0; i < _thumbnailBorders.Count; i++)
            {
                var border = _thumbnailBorders[i];
                
                // Canvas에 있는지 확인
                if (!CapturedImagesPanel.Children.Contains(border))
                    continue;
                
                // 동적 그리드 계산 (최신 것부터 순서대로 배치)
                var row = currentIndex / itemsPerRow;
                var col = currentIndex % itemsPerRow;
                
                // 정확한 픽셀 위치 계산
                var x = startX + col * (THUMBNAIL_WIDTH + SPACING);
                var y = startY + row * (THUMBNAIL_HEIGHT + ROW_SPACING);
                
                // Canvas에 정확한 위치 설정
                System.Windows.Controls.Canvas.SetLeft(border, x);
                System.Windows.Controls.Canvas.SetTop(border, y);
                
                // 버튼 위치 업데이트 (Border 상단 외곽 테두리에 배치)
                // 에디터: 썸네일 왼쪽 끝, 삭제: 썸네일 오른쪽 끝
                // 빨간색 Border의 안쪽을 기준으로 배치
                if (i < _thumbnailEditButtons.Count && i < _thumbnailDeleteButtons.Count)
                {
                    var editBtn = _thumbnailEditButtons[i];
                    var deleteBtn = _thumbnailDeleteButtons[i];
                    
                    // 버튼이 Canvas에 있는지 확인하고 없으면 추가
                    if (!CapturedImagesPanel.Children.Contains(editBtn))
                    {
                        CapturedImagesPanel.Children.Add(editBtn);
                        System.Windows.Controls.Panel.SetZIndex(editBtn, 2000);
                    }
                    if (!CapturedImagesPanel.Children.Contains(deleteBtn))
                    {
                        CapturedImagesPanel.Children.Add(deleteBtn);
                        System.Windows.Controls.Panel.SetZIndex(deleteBtn, 2000);
                    }
                    
                    // ❌ Visibility를 여기서 설정하지 않음 - hover 이벤트에서만 관리
                    // editBtn.Visibility와 deleteBtn.Visibility는 CreateThumbnail과 hover 이벤트에서만 변경됨
                    
                    const int BUTTON_SIZE = 26;
                    const double BUTTON_MARGIN = 5.0; // 썸네일 내부 여백
                    const double EDIT_BUTTON_OFFSET_Y = -5.0; // 연필 버튼을 위로 더 올림
                    const double DELETE_BUTTON_OFFSET_X = 5.0; // X 버튼을 오른쪽으로 더 이동
                    
                    // borderContainer의 실제 구조 계산
                    // borderContainer.Margin = (5, 8, 5, 8) - 좌우 5px, 상하 8px
                    // x, y는 borderContainer의 왼쪽 상단 모서리 위치 (Canvas 좌표)
                    const double CONTAINER_MARGIN_LEFT = 5.0;
                    const double CONTAINER_MARGIN_TOP = 8.0;
                    
                    // 썸네일 이미지 영역의 실제 좌표 계산
                    // 썸네일 이미지 영역의 왼쪽 상단 = (x + Margin.Left, y + Margin.Top)
                    double imageAreaLeft = x + CONTAINER_MARGIN_LEFT;
                    double imageAreaTop = y + CONTAINER_MARGIN_TOP;
                    double imageAreaRight = imageAreaLeft + THUMBNAIL_WIDTH;
                    
                    // 버튼 위치: 썸네일 내부 상단 모서리
                    // 에디터 버튼: 왼쪽 상단 (썸네일 내부) - 위로 조금 더 올림
                    double editBtnX = imageAreaLeft + BUTTON_MARGIN;
                    double editBtnY = imageAreaTop + BUTTON_MARGIN + EDIT_BUTTON_OFFSET_Y;
                    System.Windows.Controls.Canvas.SetLeft(editBtn, editBtnX);
                    System.Windows.Controls.Canvas.SetTop(editBtn, editBtnY);
                    
                    // 삭제 버튼: 우측 상단 (썸네일 내부) - 오른쪽으로 조금 더 이동
                    double deleteBtnX = imageAreaRight - BUTTON_SIZE - BUTTON_MARGIN + DELETE_BUTTON_OFFSET_X;
                    double deleteBtnY = imageAreaTop + BUTTON_MARGIN;
                    System.Windows.Controls.Canvas.SetLeft(deleteBtn, deleteBtnX);
                    System.Windows.Controls.Canvas.SetTop(deleteBtn, deleteBtnY);
                    
                    System.Diagnostics.Debug.WriteLine($"✅ Updated button positions for thumbnail {i}: Edit({editBtnX}, {editBtnY}), Delete({deleteBtnX}, {deleteBtnY})");
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine($"⚠️ Missing buttons for thumbnail {i}: EditButtons.Count={_thumbnailEditButtons.Count}, DeleteButtons.Count={_thumbnailDeleteButtons.Count}");
                }
                
                System.Diagnostics.Debug.WriteLine($"📍 Canvas Thumbnail {currentIndex} (list index {i}): row={row}, col={col}, x={x}, y={y}");
                
                // 첫 번째와 마지막 썸네일의 간격 확인
                if (currentIndex == 0)
                {
                    System.Diagnostics.Debug.WriteLine($"🔍 1st Thumbnail (최신 캡처): x={x} (왼쪽 마진: {x}px)");
                }
                if (currentIndex == 3) // 4번째 썸네일 (0-based index)
                {
                    var rightEdge = x + THUMBNAIL_WIDTH;
                    System.Diagnostics.Debug.WriteLine($"🔍 4th Thumbnail: x={x}, rightEdge={rightEdge}, CanvasWidth={CapturedImagesPanel.Width}");
                    System.Diagnostics.Debug.WriteLine($"🔍 오른쪽 마진: {CapturedImagesPanel.Width - rightEdge}px");
                }
                
                currentIndex++;
            }
            
            // Calculate required canvas dimensions based on content
            var requiredHeight = startY + rows * (THUMBNAIL_HEIGHT + ROW_SPACING) + startY; // 하단 여백을 위쪽 여백과 동일하게
            
            // 최소 높이 보장 (적어도 한 행의 썸네일이 보이도록)
            requiredHeight = Math.Max(requiredHeight, THUMBNAIL_HEIGHT + startY * 2);
            
            // ScrollViewer의 실제 높이를 사용하여 Canvas 최소 높이 설정
            var scrollViewerHeight = CapturesScrollViewer?.ActualHeight ?? 0;
            if (scrollViewerHeight > 0)
            {
                // Canvas가 ScrollViewer 높이보다 작으면 최소한 ScrollViewer 높이만큼은 차지하도록
                requiredHeight = Math.Max(requiredHeight, scrollViewerHeight);
            }
            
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
            
            // Canvas 높이를 ScrollViewer 높이 이상으로 설정하여 배경이 전체 영역을 채우도록
            var scrollViewerActualHeight = CapturesScrollViewer?.ActualHeight ?? 0;
            if (scrollViewerActualHeight > 0)
            {
                // Canvas가 최소한 ScrollViewer 높이만큼은 차지하도록 (배경 표시를 위해)
                CapturedImagesPanel.Height = Math.Max(requiredHeight, scrollViewerActualHeight);
            }
            else
            {
                // ScrollViewer 높이를 아직 알 수 없으면 콘텐츠 높이 사용
                CapturedImagesPanel.Height = requiredHeight;
            }
            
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
                
                // ScrollViewer 업데이트 강제
                CapturesScrollViewer.UpdateLayout();
            }
            
            // Border 컨테이너 제거됨 - ScrollViewer만 사용
            
            System.Diagnostics.Debug.WriteLine($"📐 Canvas size: {requiredWidth}x{requiredHeight}, Rows: {rows}, Thumbnails: {thumbnailCount}");
            System.Diagnostics.Debug.WriteLine($"📏 Layout: Window={this.ActualWidth}x{this.ActualHeight}, Available={availableWidth}, StartX={startX}, ItemsPerRow={itemsPerRow}");
            System.Diagnostics.Debug.WriteLine($"🔍 ScrollViewer: Viewport={CapturesScrollViewer?.ActualWidth ?? 0}x{CapturesScrollViewer?.ActualHeight ?? 0}, Extent={CapturesScrollViewer?.ExtentWidth ?? 0}x{CapturesScrollViewer?.ExtentHeight ?? 0}");
        }

        private void CapturedImagesPanel_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            // ✅ 에디터 창이 열려있으면 범위 선택 시작 차단 (무시)
            if (_editorWindow != null && _editorWindow.IsVisible)
            {
                return;
            }
            
            // Check if clicking on empty space (not on any thumbnail)
            var clickedElement = e.OriginalSource as System.Windows.DependencyObject;
            
            if (clickedElement == null)
            {
                return;
            }
            
            // Quick check: if clicking directly on Canvas, start selection immediately
            if (clickedElement == CapturedImagesPanel)
            {
                StartRangeSelection(e);
                e.Handled = true;
                return;
            }
            
            // Optimized ancestor search - only check if needed
            var border = FindAncestor<System.Windows.Controls.Border>(clickedElement);
            var image = FindAncestor<System.Windows.Controls.Image>(clickedElement);
            
            // If clicking on a thumbnail (Border or Image inside it), don't start range selection
            if ((border != null && _thumbnailBorders.Contains(border)) || image != null)
            {
                // Don't handle the event - let it bubble to thumbnail's handler for drag
                return;
            }
            
            // Clicking on empty space - start range selection
            StartRangeSelection(e);
            
            e.Handled = true; // Prevent further processing for range selection
        }
        
        private void StartRangeSelection(System.Windows.Input.MouseButtonEventArgs e)
        {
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
            
            // Capture mouse on the Canvas
            CapturedImagesPanel.CaptureMouse();
            
            // Create selection rectangle
            CreateSelectionRectangle();
        }

        private void CapturedImagesPanel_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
        {
            // ✅ 에디터 창이 열려있으면 범위 선택 이동 차단 (무시)
            if (_editorWindow != null && _editorWindow.IsVisible)
            {
                return;
            }
            
            if (!_isRangeSelecting || e.LeftButton != System.Windows.Input.MouseButtonState.Pressed)
                return;
            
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

        private void CapturedImagesPanel_MouseLeftButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            // ✅ 에디터 창이 열려있으면 범위 선택 차단 (무시)
            if (_editorWindow != null && _editorWindow.IsVisible)
            {
                return;
            }
            
            if (!_isRangeSelecting)
                return;
            
            _isRangeSelecting = false;
            
            // Do final selection update to ensure accuracy
            var currentPosition = e.GetPosition(CapturedImagesPanel);
            UpdateRangeSelection(_rangeSelectionStart, currentPosition);
            
            // Release mouse capture on Canvas if needed
            if (CapturedImagesPanel.IsMouseCaptured)
            {
                CapturedImagesPanel.ReleaseMouseCapture();
            }
            
            RemoveSelectionRectangle();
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
            var fillBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(64, 30, 58, 138)); // Dark blue transparent (#1E3A8A with alpha)
            fillBrush.Freeze(); // Freeze for better performance
            
            var strokeBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(255, 30, 58, 138)); // Dark blue stroke (#1E3A8A - multi-capture color)
            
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

            // Direct update - MouseMove is already on UI thread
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
                        // ✅ BorderBrush와 BorderThickness를 명시적으로 설정
                        _thumbnailBorders[idx].BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(30, 58, 138)); // Dark blue (#1E3A8A - multi-capture color)
                        _thumbnailBorders[idx].BorderThickness = new System.Windows.Thickness(4); // Thicker border for clear feedback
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
                                // ✅ 메모리 최적화: 원본 파일 삭제 (임시 파일인 경우만)
                                if (index < _thumbnailFilePaths.Count)
                                {
                                    string? filePath = _thumbnailFilePaths[index];
                                    if (!string.IsNullOrEmpty(filePath) && File.Exists(filePath))
                                    {
                                        try
                                        {
                                            // 임시 파일인 경우에만 삭제 (설정 경로의 파일은 유지)
                                            if (filePath.Contains(Path.GetTempPath()))
                                            {
                                                File.Delete(filePath);
                                                System.Diagnostics.Debug.WriteLine($"🗑️ Deleted temp file: {filePath}");
                                            }
                                        }
                                        catch (Exception ex)
                                        {
                                            System.Diagnostics.Debug.WriteLine($"⚠️ Failed to delete file {filePath}: {ex.Message}");
                                        }
                                    }
                                }
                                
                                // Dispose 썸네일 비트맵
                                if (index < _thumbnailBitmaps.Count)
                                {
                                    var bitmap = _thumbnailBitmaps[index];
                                    bitmap?.Dispose();
                                }
                                
                                // Remove from UI
                                if (index < _thumbnailBorders.Count)
                                {
                                    var borderToRemove = _thumbnailBorders[index];
                                    if (borderToRemove != null)
                                    {
                                        CapturedImagesPanel.Children.Remove(borderToRemove);
                                    }
                                }
                                
                                // Remove from lists
                                if (index < _thumbnailBorders.Count) _thumbnailBorders.RemoveAt(index);
                                if (index < _thumbnailFilePaths.Count) _thumbnailFilePaths.RemoveAt(index);
                                if (index < _thumbnailBitmaps.Count) _thumbnailBitmaps.RemoveAt(index);
                                if (index < _selectionNumberBackgrounds.Count) _selectionNumberBackgrounds.RemoveAt(index);
                                if (index < _selectionNumbers.Count) _selectionNumbers.RemoveAt(index);
                                if (index < _thumbnailEditButtons.Count) _thumbnailEditButtons.RemoveAt(index);
                                if (index < _thumbnailDeleteButtons.Count) _thumbnailDeleteButtons.RemoveAt(index);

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

                case System.Windows.Input.Key.C:
                    // Ctrl+C: Copy selected thumbnail(s) to clipboard
                    if (System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control)
                    {
                        // ✅ 에디터 창이 열려있으면 복사 차단 (무시)
                        if (_editorWindow != null && _editorWindow.IsVisible)
                        {
                            e.Handled = true;
                            return;
                        }

                        if (_selectedThumbnailIndices.Count > 0)
                        {
                            // 선택된 썸네일이 있으면 첫 번째 선택된 것을 복사
                            var firstSelectedIndex = _selectedThumbnailIndices.OrderBy(i => i).First();
                            CopyThumbnailToClipboard(firstSelectedIndex);
                        }
                        else if (_thumbnailBorders.Count > 0)
                        {
                            // 선택된 썸네일이 없으면 가장 최근 썸네일(인덱스 0) 복사
                            CopyThumbnailToClipboard(0);
                            System.Diagnostics.Debug.WriteLine("📋 Ctrl+C: No selection, copying latest thumbnail (index 0)");
                        }
                        e.Handled = true;
                    }
                    break;
            }
        }

        /// <summary>
        /// 썸네일을 클립보드에 복사합니다.
        /// </summary>
        private void CopyThumbnailToClipboard(int index)
        {
            if (index < 0 || index >= _thumbnailBorders.Count)
                return;

            try
            {
                // ✅ 메모리 최적화: 원본 파일에서 비트맵 로드
                if (index < _thumbnailFilePaths.Count)
                {
                    string? originalFilePath = _thumbnailFilePaths[index];
                    if (!string.IsNullOrEmpty(originalFilePath) && File.Exists(originalFilePath))
                    {
                        using (var originalBitmap = new Bitmap(originalFilePath))
                        {
                            CopyBitmapToClipboard(originalBitmap);
                            System.Diagnostics.Debug.WriteLine($"📋 Copied thumbnail {index} to clipboard from file: {originalFilePath}");
                            return;
                        }
                    }
                }

                // ✅ 메모리 최적화: 원본 파일이 없으면 클립보드 복사 불가 (원본 비트맵은 메모리에 없음)
                System.Diagnostics.Debug.WriteLine($"⚠️ Cannot copy to clipboard - original file not found for index {index}");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ Error copying thumbnail {index} to clipboard: {ex.Message}");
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
        
        /// <summary>
        /// Sets the window title with version information from assembly.
        /// </summary>
        private void SetWindowTitleWithVersion()
        {
            try
            {
                var assembly = System.Reflection.Assembly.GetExecutingAssembly();
                var version = assembly.GetName().Version;
                if (version != null)
                {
                    // Format: "Capture Drag beta 1.0" or "Capture Drag v1.0.0"
                    var versionString = $"beta {version.Major}.{version.Minor}";
                    this.Title = $"Capture Drag {versionString}";
                    System.Diagnostics.Debug.WriteLine($"📌 Window title set to: {this.Title}");
                }
                else
                {
                    this.Title = "Capture Drag";
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to set window title with version: {ex.Message}");
                this.Title = "Capture Drag";
            }
        }

        private void SetWindowPositionImmediate()
        {
            // Set position immediately in constructor using both WPF properties and Windows API
            try
            {
                var screen = System.Windows.Forms.Screen.PrimaryScreen;
                if (screen == null) 
                {
                    const int defaultLeftMargin = 50;
                    const int defaultTopMargin = 100;
                    this.Left = defaultLeftMargin;
                    this.Top = defaultTopMargin;
                    System.Diagnostics.Debug.WriteLine($"📍 SetWindowPositionImmediate: Screen is null, using default position ({this.Left}, {this.Top})");
                    return;
                }
                
                var workingArea = screen.WorkingArea;
                const int leftMargin = 50;
                const int topMargin = 100;
                
                var targetLeft = workingArea.Left + leftMargin;
                var targetTop = workingArea.Top + topMargin;
                
                // Set WPF properties
                this.Left = targetLeft;
                this.Top = targetTop;
                
                // Also use Windows API to force position (after window handle is available)
                this.SourceInitialized += (s, e) =>
                {
                    var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                    if (hwnd != IntPtr.Zero)
                    {
                        const uint SWP_NOSIZE = 0x0001;
                        const uint SWP_NOZORDER = 0x0004;
                        SetWindowPos(hwnd, IntPtr.Zero, (int)targetLeft, (int)targetTop, 0, 0, SWP_NOSIZE | SWP_NOZORDER);
                        System.Diagnostics.Debug.WriteLine($"📍 SetWindowPos API called: Left={targetLeft}, Top={targetTop}");
                    }
                };
                
                // Also set in Loaded event using API
                this.Loaded += (s, e) =>
                {
                    var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                    if (hwnd != IntPtr.Zero)
                    {
                        const uint SWP_NOSIZE = 0x0001;
                        const uint SWP_NOZORDER = 0x0004;
                        SetWindowPos(hwnd, IntPtr.Zero, (int)targetLeft, (int)targetTop, 0, 0, SWP_NOSIZE | SWP_NOZORDER);
                        System.Diagnostics.Debug.WriteLine($"📍 SetWindowPos API called in Loaded: Left={targetLeft}, Top={targetTop}");
                    }
                };
                
                System.Diagnostics.Debug.WriteLine($"📍 SetWindowPositionImmediate: Set position to Left={targetLeft}, Top={targetTop} (workingArea.Left={workingArea.Left}, workingArea.Top={workingArea.Top}, margin={leftMargin})");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ SetWindowPositionImmediate error: {ex.Message}");
            }
        }
        
        private void CalculateAndSetWindowPositions()
        {
            // Position main window at top-left with margin using both WPF and Windows API
            var screen = System.Windows.Forms.Screen.PrimaryScreen;
            if (screen == null) 
            {
                System.Diagnostics.Debug.WriteLine("❌ Screen is null, cannot set window position");
                return;
            }
            var workingArea = screen.WorkingArea;
            
            // Debug: Log window dimensions
            Console.WriteLine($"🔍 APP STARTUP - Window dimensions: Width={this.Width}, Height={this.Height}");
            Console.WriteLine($"🔍 APP STARTUP - WorkingArea: {workingArea.Width}x{workingArea.Height}, Left={workingArea.Left}, Top={workingArea.Top}");
            
            // Position main window at top-left: 50px from left, 100px from top
            const int leftMargin = 60;
            const int topMargin = 60;
            var newLeft = workingArea.Left + leftMargin;
            var newTop = workingArea.Top + topMargin;
            
            // Set WPF properties
            this.Left = newLeft;
            this.Top = newTop;
            
            // Also use Windows API to force position
            var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                const uint SWP_NOSIZE = 0x0001;
                const uint SWP_NOZORDER = 0x0004;
                SetWindowPos(hwnd, IntPtr.Zero, (int)newLeft, (int)newTop, 0, 0, SWP_NOSIZE | SWP_NOZORDER);
                System.Diagnostics.Debug.WriteLine($"📍 SetWindowPos API called in CalculateAndSetWindowPositions: Left={newLeft}, Top={newTop}");
            }
            
            // Force update layout
            this.UpdateLayout();
            
            // Save this position for future use
            _savedEditorModeLeft = this.Left;
            _savedEditorModeTop = this.Top;
            
            Console.WriteLine($"🔍 APP STARTUP - Top-left position: Left={this.Left}, Top={this.Top}");
            System.Diagnostics.Debug.WriteLine($"📍 CalculateAndSetWindowPositions called - Set position to: Left={this.Left}, Top={this.Top} (workingArea.Left={workingArea.Left}, workingArea.Top={workingArea.Top}, margin={leftMargin})");
            
            Console.WriteLine($"📍 App startup position set to top-left ({this.Left}, {this.Top})");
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
            
            // MainWindow 위치와 크기
            var mainWindowWidth = this.ActualWidth;
            var mainWindowHeight = this.Height;
            
            // 편집창을 메인창 바로 옆에 배치 (10px 간격)
            const int gap = 10;
            _editorWindow.Left = this.Left + mainWindowWidth + gap;
            _editorWindow.Top = this.Top; // Same vertical position as main window
            
            System.Diagnostics.Debug.WriteLine($"📍 Windows positioned - Main: ({this.Left}, {this.Top}), Editor: ({_editorWindow.Left}, {_editorWindow.Top})");
            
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
            
            // 위치만 업데이트, 강제 활성화하지 않음 (일반 창처럼 동작)
            // 연속 캡처 모드에서는 창을 활성화하지 않음
            // 일반 모드에서도 강제 활성화 제거 - 사용자가 직접 클릭할 때 활성화되도록
            // if (!_isContinuousCaptureMode)
            // {
            //     _editorWindow.Activate();
            // }
        }
        
        #endregion
        
        #region Editor Window Methods
        
        // 🎨 오버로드: 특정 이미지를 에디터로 열기 (편집 버튼 클릭 시 사용)
        private void OpenEditorWindow(System.Drawing.Bitmap bitmap, string? filePath = null)
        {
            System.Diagnostics.Debug.WriteLine($"🎨 OpenEditorWindow called with specific bitmap: {bitmap.Width}x{bitmap.Height}");
            FileLogger.Log($"🎨 Opening editor for bitmap: {bitmap.Width}x{bitmap.Height}, filePath: {filePath ?? "null"}");
            
            // ✅ 기존 창이 있으면 닫기 (항상 새 창 생성)
            if (_editorWindow != null && _editorWindow.IsVisible)
            {
                _editorWindow.Close();
                _editorWindow = null;
                System.Diagnostics.Debug.WriteLine("🎨 Closed existing editor window");
            }
            
            // 1단계: 에디터 창 생성 (파일 경로 전달)
            System.Diagnostics.Debug.WriteLine("🎨 Step 1: Creating editor window...");
            FileLogger.Log("🎨 Step 1: Creating editor window...");
            _editorWindow = new EditorWindow(bitmap, filePath);
            _currentEditorWindow = _editorWindow; // 레이어 동기화를 위한 참조 저장
            
            // 메인창 비활성화 효과 (약간 흐리게)
            this.Opacity = 0.6;
            this.Topmost = false;  // 메인창을 일반 레이어로
            
            // Subscribe to image change events
            FileLogger.Log("🔗 Subscribing to ImageChanged event...");
            _editorWindow.ImageChanged += EditorWindow_ImageChanged;
            FileLogger.Log("✅ ImageChanged event subscribed");
            
            // Subscribe to file path change events (예: _edited.png로 저장 시)
            _editorWindow.FilePathChanged += EditorWindow_FilePathChanged;
            FileLogger.Log("✅ FilePathChanged event subscribed");
            
            // Handle window close
            _editorWindow.Closed += (s, e) =>
            {
                // 메인창 다시 활성화 (불투명도 복원)
                this.Opacity = 1.0;  // 완전 불투명으로 복원
                this.Activate();  // 메인창 활성화
                this.Focus();
                
                if (_editorWindow != null)
                {
                    _editorWindow.ImageChanged -= EditorWindow_ImageChanged;
                    _editorWindow.FilePathChanged -= EditorWindow_FilePathChanged;
                    _currentEditorWindow = null; // 레이어 동기화 참조 정리
                }
                _editorWindow = null;
                
                // 편집 중인 썸네일 인덱스 리셋
                _editingThumbnailIndex = -1;
                FileLogger.Log("📝 Reset editing thumbnail index");
            };
            
            // ✅ 위치는 생성자에서 이미 중앙으로 설정되었으므로 재설정하지 않음
            // 창이 오른쪽으로 튀었다가 가운데로 오는 현상을 방지하기 위해
            // 생성자에서 CalculateAndSetInitialWindowSizeAndPosition()으로 이미 확정됨
            
            // ✅ 우리 앱 내에서만: EditorWindow를 MainWindow의 Owner로 설정
            // - EditorWindow가 항상 MainWindow보다 앞에 표시됨
            // - MainWindow가 최소화되면 EditorWindow도 함께 최소화됨
            // - 하지만 외부 앱(Word, Chrome 등)을 클릭하면 EditorWindow는 일반 창처럼 전환됨
            _editorWindow.Owner = this;
            
            // ✅ 도구 준비 완료 이벤트 구독
            _editorWindow.ToolsReady += (isReady) =>
            {
                System.Diagnostics.Debug.WriteLine($"🎨 ToolsReady event: isReady={isReady}");
                
                if (isReady)
                {
                    // 도구가 준비되었으면 창만 표시 (일반 창처럼 자연스럽게 동작)
                    _editorWindow.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        System.Diagnostics.Debug.WriteLine("✅ Editor tools are ready, window shown");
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
        
        public void RestoreEditorWindow()
        {
            // 연속 캡처 모드에서는 편집창을 복원하지 않음
            if (_isContinuousCaptureMode)
            {
                System.Diagnostics.Debug.WriteLine("🔄 Continuous mode: preventing editor window restoration");
                return;
            }
            
            // 편집 창이 숨겨져 있으면 복원 (강제 활성화 없이)
            if (_editorWindow != null && !_editorWindow.IsVisible)
            {
                _editorWindow.Show();
                // 강제 활성화 제거 - 일반 창처럼 동작
                // _editorWindow.Activate(); 제거됨
                System.Diagnostics.Debug.WriteLine("🎨 Editor window restored in RestoreEditorWindow (no forced activation)");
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
                
                // ✅ 메모리 최적화: 편집된 이미지를 썸네일 크기로 리사이즈하여 메모리 절약
                var sizeInfo = CalculateThumbnailSize();
                var thumbnailWidth = sizeInfo.ThumbnailWidth;
                var thumbnailHeight = sizeInfo.ThumbnailHeight;
                
                Bitmap thumbnailBitmap;
                try
                {
                    // ✅ 투명도 지원: 썸네일 크기로 리사이즈
                    var thumbnailPixelFormat = updatedBitmap.PixelFormat == System.Drawing.Imaging.PixelFormat.Format32bppArgb 
                        ? System.Drawing.Imaging.PixelFormat.Format32bppArgb 
                        : System.Drawing.Imaging.PixelFormat.Format24bppRgb;
                    
                    thumbnailBitmap = new Bitmap((int)thumbnailWidth, (int)thumbnailHeight, thumbnailPixelFormat);
                    using (var graphics = Graphics.FromImage(thumbnailBitmap))
                    {
                        // 투명 배경을 위해 CompositingMode 설정
                        graphics.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                        BitmapHelper.SetHighQualityGraphics(graphics);
                        graphics.DrawImage(updatedBitmap, 0, 0, (int)thumbnailWidth, (int)thumbnailHeight);
                    }
                    System.Diagnostics.Debug.WriteLine($"📐 Created thumbnail from edited image: {thumbnailWidth}x{thumbnailHeight} (Format: {thumbnailPixelFormat})");
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"❌ Error creating thumbnail from edited image: {ex.Message}");
                    // 폴백: 원본 크기 사용
                    thumbnailBitmap = (System.Drawing.Bitmap)updatedBitmap.Clone();
                }
                
                // ★★★★★★★★★★★★★★★★★★★★★★★
                // ★ 디스크에서 파일을 다시 읽어서 썸네일 업데이트 (저장된 파일 반영) ★
                // ★★★★★★★★★★★★★★★★★★★★★★★
                string? filePath = null;
                if (selectedIndex < _thumbnailFilePaths.Count)
                {
                    filePath = _thumbnailFilePaths[selectedIndex];
                }
                
                // 디스크에서 파일을 안전하게 다시 로드
                if (!string.IsNullOrEmpty(filePath) && File.Exists(filePath))
                {
                    try
                    {
                        // File.ReadAllBytes로 파일을 읽어서 파일 핸들 즉시 해제
                        byte[] fileBytes = File.ReadAllBytes(filePath);
                        using (MemoryStream memoryStream = new MemoryStream(fileBytes))
                        {
                            // 썸네일 크기로 디코딩 (메모리 절약)
                            var reloadSizeInfo = CalculateThumbnailSize();
                            var reloadThumbnailWidth = reloadSizeInfo.ThumbnailWidth;
                            var reloadThumbnailHeight = reloadSizeInfo.ThumbnailHeight;
                            
                            BitmapImage bitmapImage = new BitmapImage();
                            bitmapImage.BeginInit();
                            bitmapImage.DecodePixelWidth = (int)reloadThumbnailWidth; // 썸네일 크기로 디코딩
                            bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
                            bitmapImage.StreamSource = memoryStream;
                            bitmapImage.EndInit();
                            bitmapImage.Freeze();
                            
                            // BitmapImage를 System.Drawing.Bitmap으로 변환
                            using (MemoryStream pngStream = new MemoryStream())
                            {
                                PngBitmapEncoder encoder = new PngBitmapEncoder();
                                encoder.Frames.Add(BitmapFrame.Create(bitmapImage));
                                encoder.Save(pngStream);
                                pngStream.Position = 0;
                                
                                // 기존 썸네일 비트맵 Dispose
                                _thumbnailBitmaps[selectedIndex]?.Dispose();
                                
                                // 디스크에서 로드한 이미지로 썸네일 비트맵 생성
                                _thumbnailBitmaps[selectedIndex] = new Bitmap(pngStream);
                                
                                FileLogger.Log($"📸 Thumbnail {selectedIndex} reloaded from disk: {filePath}");
                            }
                        }
                    }
                    catch (Exception reloadEx)
                    {
                        FileLogger.Log($"⚠️ [Thumbnail Reload] 디스크에서 다시 로드 실패, 메모리 비트맵 사용: {reloadEx.Message}");
                        // 폴백: 메모리 비트맵 사용
                        _thumbnailBitmaps[selectedIndex]?.Dispose();
                        _thumbnailBitmaps[selectedIndex] = thumbnailBitmap;
                    }
                }
                else
                {
                    // 파일 경로가 없으면 메모리 비트맵 사용
                    _thumbnailBitmaps[selectedIndex]?.Dispose();
                    _thumbnailBitmaps[selectedIndex] = thumbnailBitmap;
                    FileLogger.Log($"📸 Thumbnail {selectedIndex} bitmap updated in memory (resized to {thumbnailWidth}x{thumbnailHeight})");
                }
                
                // 썸네일 UI 업데이트 (UI 스레드에서)
                Dispatcher.Invoke(() =>
                {
                    UpdateThumbnailImage(selectedIndex);
                    FileLogger.Log($"✅ Thumbnail {selectedIndex} UI updated");
                });
                
                // 파일에도 저장 (파일 경로가 있는 경우)
                // ★★★★★★★★★★★★★★★★★★★★★★★
                // ★ EditorWindow에서 이미 저장했으므로 여기서는 저장하지 않음 ★
                // ★ (중복 저장 방지 및 파일 잠금 방지) ★
                // ★★★★★★★★★★★★★★★★★★★★★★★
                // EditorWindow의 Save_Click에서 이미 디스크에 저장했으므로
                // 여기서는 썸네일만 업데이트하고 파일 저장은 건너뜀
                
                FileLogger.Log($"✅ EditorWindow_ImageChanged complete for thumbnail {selectedIndex}");
            }
            catch (Exception ex)
            {
                FileLogger.Log($"❌ EditorWindow_ImageChanged error: {ex.Message}\n{ex.StackTrace}");
            }
        }
        
        private void EditorWindow_FilePathChanged(string newFilePath)
        {
            try
            {
                FileLogger.Log($"📂 EditorWindow_FilePathChanged called: {newFilePath}");
                
                // 편집 중인 썸네일 인덱스 사용
                int selectedIndex = _editingThumbnailIndex;
                
                if (selectedIndex < 0)
                {
                    FileLogger.Log($"❌ No editing thumbnail index for FilePathChanged: {selectedIndex}");
                    return;
                }
                
                if (selectedIndex >= _thumbnailFilePaths.Count)
                {
                    FileLogger.Log($"❌ Invalid index for FilePathChanged: {selectedIndex} >= {_thumbnailFilePaths.Count}");
                    return;
                }
                
                // 파일 경로 업데이트
                _thumbnailFilePaths[selectedIndex] = newFilePath;
                FileLogger.Log($"✅ Updated _thumbnailFilePaths[{selectedIndex}] to: {newFilePath}");
            }
            catch (Exception ex)
            {
                FileLogger.Log($"❌ EditorWindow_FilePathChanged error: {ex.Message}\n{ex.StackTrace}");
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
                if (bitmap == null)
                {
                    System.Diagnostics.Debug.WriteLine($"❌ Bitmap is null for index {index}");
                    return;
                }
                
                // ★★★★★★★★★★★★★★★★★★★★★★★
                // ★ MemoryStream을 using 밖에서 생성하여 BitmapImage가 완전히 로드될 때까지 유지 ★
                // ★ CacheOption.OnLoad로 설정해도 스트림이 닫히면 문제가 될 수 있음 ★
                // ★★★★★★★★★★★★★★★★★★★★★★★
                MemoryStream? memory = null;
                try
                {
                    memory = new MemoryStream();
                    try
                    {
                        bitmap.Save(memory, ImageFormat.Png);
                        System.Diagnostics.Debug.WriteLine($"💾 Bitmap saved to memory stream for index {index}");
                        FileLogger.Log($"💾 [UpdateThumbnailImage] Bitmap saved to memory stream for index {index}");
                    }
                    catch (Exception saveEx)
                    {
                        System.Diagnostics.Debug.WriteLine($"❌ Bitmap.Save in UpdateThumbnailImage 실패:");
                        System.Diagnostics.Debug.WriteLine($"   인덱스: {index}");
                        System.Diagnostics.Debug.WriteLine($"   예외 타입: {saveEx.GetType().Name}");
                        System.Diagnostics.Debug.WriteLine($"   메시지: {saveEx.Message}");
                        FileLogger.Log($"❌ [UpdateThumbnailImage] Bitmap.Save 실패: {saveEx.Message}");
                        if (memory != null)
                        {
                            memory.Dispose();
                            memory = null;
                        }
                        return;
                    }
                    
                    memory.Position = 0;
                    
                    var bitmapImage = new BitmapImage();
                    try
                    {
                        bitmapImage.BeginInit();
                        bitmapImage.StreamSource = memory;
                        bitmapImage.CacheOption = BitmapCacheOption.OnLoad; // 메모리에 모두 로드
                        bitmapImage.EndInit();
                        bitmapImage.Freeze(); // 다른 스레드에서 접근 가능하도록 고정
                        
                        // ★★★★★★★★★★★★★★★★★★★★★★★
                        // ★ CacheOption.OnLoad로 설정했으므로 EndInit() 후 메모리에 로드됨 ★
                        // ★ 이제 MemoryStream을 Dispose해도 BitmapImage는 정상 작동함 ★
                        // ★★★★★★★★★★★★★★★★★★★★★★★
                        memory.Dispose();
                        memory = null;
                        
                        FileLogger.Log($"✅ [UpdateThumbnailImage] BitmapImage created and frozen for index {index}");
                    }
                    catch (Exception bitmapEx)
                    {
                        System.Diagnostics.Debug.WriteLine($"❌ BitmapImage 생성 실패:");
                        System.Diagnostics.Debug.WriteLine($"   인덱스: {index}");
                        System.Diagnostics.Debug.WriteLine($"   예외 타입: {bitmapEx.GetType().Name}");
                        System.Diagnostics.Debug.WriteLine($"   메시지: {bitmapEx.Message}");
                        FileLogger.Log($"❌ [UpdateThumbnailImage] BitmapImage 생성 실패: {bitmapEx.Message}");
                        if (memory != null)
                        {
                            memory.Dispose();
                            memory = null;
                        }
                        return;
                    }
                    
                    // ★★★★★★★★★★★★★★★★★★★★★★★
                    // ★ 이미 UI 스레드에서 호출되므로 Dispatcher.Invoke 불필요 ★
                    // ★ EditorWindow_ImageChanged에서 이미 Dispatcher.Invoke()로 호출됨 ★
                    // ★★★★★★★★★★★★★★★★★★★★★★★
                    imageControl.Source = bitmapImage;
                    
                    // ★★★★★★★★★★★★★★★★★★★★★★★
                    // ★ UI 업데이트 강제 (렌더링 보장) ★
                    // ★★★★★★★★★★★★★★★★★★★★★★★
                    imageControl.InvalidateVisual();
                    imageControl.UpdateLayout();
                    
                    // 부모 컨테이너도 업데이트
                    if (grid != null)
                    {
                        grid.InvalidateVisual();
                        grid.UpdateLayout();
                    }
                    if (border != null)
                    {
                        border.InvalidateVisual();
                        border.UpdateLayout();
                    }
                    
                    System.Diagnostics.Debug.WriteLine($"✅ Thumbnail {index} image updated successfully");
                    FileLogger.Log($"✅ [UpdateThumbnailImage] Thumbnail {index} image Source set successfully");
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"❌ UpdateThumbnailImage 전체 실패:");
                    System.Diagnostics.Debug.WriteLine($"   인덱스: {index}");
                    System.Diagnostics.Debug.WriteLine($"   예외 타입: {ex.GetType().Name}");
                    System.Diagnostics.Debug.WriteLine($"   메시지: {ex.Message}");
                    FileLogger.Log($"❌ [UpdateThumbnailImage] 전체 실패: {ex.Message}");
                    if (memory != null)
                    {
                        memory.Dispose();
                        memory = null;
                    }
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
            // 외부에서 이미지 파일을 드래그하는 경우만 허용
            if (e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop))
            {
                string[] files = (string[])e.Data.GetData(System.Windows.DataFormats.FileDrop);
                
                // 이미지 파일인지 확인
                bool hasImageFile = false;
                foreach (string file in files)
                {
                    if (ImageCompressor.IsImageFile(file))
                    {
                        hasImageFile = true;
                        break;
                    }
                }
                
                if (hasImageFile)
                {
                    e.Effects = System.Windows.DragDropEffects.Copy;
                    e.Handled = true;
                    
                    // ✅ Canvas 배경은 Transparent 유지 (부모 Border의 배경이 보이도록)
                    // 드래그 오버 시 배경색 변경 제거 - 부모 Border 배경 유지
                    return;
                }
            }
            
            // 이미지 파일이 아니면 드래그 차단
            e.Effects = System.Windows.DragDropEffects.None;
            e.Handled = true;
        }
        
        private void CapturedImagesPanel_Drop(object sender, System.Windows.DragEventArgs e)
        {
            try
            {
            // ✅ Canvas 배경은 Transparent 유지 (부모 Border의 배경이 보이도록)
            // 드롭 후 배경색 변경 제거 - 부모 Border 배경 유지
                
                if (e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop))
                {
                    string[] files = (string[])e.Data.GetData(System.Windows.DataFormats.FileDrop);
                    
                    // 이미지 파일들만 처리
                    foreach (string file in files)
                    {
                        if (ImageCompressor.IsImageFile(file) && File.Exists(file))
                        {
                            System.Diagnostics.Debug.WriteLine($"📁 Dropped image file: {file}");
                            
                            // 이미지를 썸네일로 추가
                            var bitmap = new System.Drawing.Bitmap(file);
                            ShowCapturedImage(bitmap, file);
                        }
                    }
                }
                
                e.Handled = true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ Error handling dropped files: {ex.Message}");
                e.Handled = true;
            }
        }
        
        // ✅ EditModeCheckBox_Changed 이벤트 핸들러 제거됨 - 체크박스 자체가 제거됨
        
        #endregion

        #region New Design Event Handlers

        // Window Controls (duplicate methods removed - already defined above)
        
        private void SettingsButton_Click(object sender, RoutedEventArgs e)
        {
            // 메인창을 활성화하여 버튼 이벤트가 제대로 처리되도록 함
            this.Activate();
            
            // Open/close settings window (toggle)
            try
            {
                // Check if settings window is already open
                var existingWindow = Application.Current.Windows.OfType<SettingsWindow>().FirstOrDefault(w => w.IsVisible);
                
                if (existingWindow != null)
                {
                    // Window is open, close it
                    existingWindow.Close();
                    System.Diagnostics.Debug.WriteLine("⚙️ Settings window closed");
                }
                else
                {
                    // Open settings window
                var settingsWindow = new SettingsWindow
                {
                    Owner = this
                };
                settingsWindow.Show();
                    System.Diagnostics.Debug.WriteLine("⚙️ Settings window opened");
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ Error opening/closing settings window: {ex.Message}");
                System.Diagnostics.Debug.WriteLine($"❌ Stack trace: {ex.StackTrace}");
                MessageBox.Show($"설정 창을 열거나 닫을 수 없습니다:\n{ex.Message}\n\nStack trace:\n{ex.StackTrace}", 
                    "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }


        private void FeedbackButton_Click(object sender, RoutedEventArgs e)
        {
            // 메인창을 활성화하여 버튼 이벤트가 제대로 처리되도록 함
            this.Activate();
            
            // Open/close feedback window (toggle)
            try
            {
                // Check if feedback window is already open
                var existingWindow = Application.Current.Windows.OfType<FeedbackWindow>().FirstOrDefault(w => w.IsVisible);
                
                if (existingWindow != null)
                {
                    // Window is open, close it
                    existingWindow.Close();
                    System.Diagnostics.Debug.WriteLine("💡 Feedback window closed");
                }
                else
                {
                    // Open feedback window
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
                    System.Diagnostics.Debug.WriteLine("💡 Feedback window opened");
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"피드백 창을 열거나 닫을 수 없습니다: {ex.Message}", "오류", MessageBoxButton.OK, MessageBoxImage.Error);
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
                
                // ✅ DoEvents 제거 - WPF와 Windows Forms 메시지 루프 충돌로 인한 트레이 아이콘 사라짐 문제 해결
                // WPF Dispatcher로 처리하므로 DoEvents 불필요
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Error hiding windows: {ex.Message}");
            }
        }
        
        private void ShowAllWindowsAfterDrag(IntPtr targetWindowToFocus)
        {
            try
            {
                // 드래그 종료 - 호버 기능 활성화
                _isDraggingThumbnail = false;
                System.Diagnostics.Debug.WriteLine("👀 Showing all windows after drag operation (hover enabled)");
                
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
                            System.Diagnostics.Debug.WriteLine($"👀 Restored window: {window.GetType().Name}");
                            
                            // 메인창인 경우, Show() 직후 타겟 앱을 다시 포그라운드로 복원하고 메인창은 뒤로 이동
                            if (window == this && targetWindowToFocus != IntPtr.Zero)
                            {
                                IntPtr mainWindowHandle = GetMainWindowHandle();
                                
                                // 타겟 앱을 다시 포그라운드로 복원 (Show()로 인해 포그라운드가 메인창으로 넘어갔을 수 있음)
                                if (targetWindowToFocus != mainWindowHandle)
                                {
                                    // 즉시 타겟 앱을 포그라운드로 복원 (드롭 후 타겟 앱에 집중)
                                    SetForegroundWindow(targetWindowToFocus);
                                    System.Diagnostics.Debug.WriteLine($"✅ Restored target window to foreground: {targetWindowToFocus}");
                                    
                                    // 약간의 지연 후 메인창을 타겟 앱 뒤로 이동 (타겟 앱이 포그라운드가 된 후)
                                    System.Threading.Tasks.Task.Delay(20).ContinueWith(_ =>
                                    {
                                        this.Dispatcher.InvokeAsync(() =>
                                        {
                                            SetWindowPos(mainWindowHandle, targetWindowToFocus, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE);
                                            this.Topmost = false;
                                            System.Diagnostics.Debug.WriteLine($"✅ Main window moved behind target window");
                                        });
                                    });
                                }
                            }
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
                    feedbackWindow.Activate();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Error showing windows: {ex.Message}");
            }
        }
        
        // 오버로드: 기존 호출과의 호환성을 위해
        private void ShowAllWindowsAfterDrag()
        {
            ShowAllWindowsAfterDrag(IntPtr.Zero);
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


        // Show Pro capture limit popup when limit is reached
        private void ShowProCaptureLimitPopup(int maxLimit)
        {
            try
            {
                int currentCount = _thumbnailBorders.Count;
                
                // Exit continuous capture mode first
                if (_isContinuousCaptureMode)
                {
                    _isContinuousCaptureMode = false;
                    System.Diagnostics.Debug.WriteLine("🔄 Exited continuous capture mode due to Pro limit popup");
                }

                // Hide capture toolbar if visible
                if (_captureToolbar != null && _captureToolbar.IsVisible)
                {
                    _captureToolbar.Hide();
                    System.Diagnostics.Debug.WriteLine("🔧 Hidden capture toolbar due to Pro limit popup");
                }

                var limitWindow = new ProCaptureLimitWindow(currentCount, maxLimit);
                limitWindow.Owner = this;
                var dialogResult = limitWindow.ShowDialog();

                if (dialogResult == true && limitWindow.OpenSettings)
                {
                    var settingsWindow = new SettingsWindow("Capture");
                    settingsWindow.Owner = this;
                    settingsWindow.Show();
                    System.Diagnostics.Debug.WriteLine("⚙️ Pro limit popup - Settings opened to Capture section");
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine("❌ Pro limit popup - User declined");
                }

                // Ensure main window is visible and activated
                this.Show();
                this.WindowState = WindowState.Normal;
                this.Activate();
                System.Diagnostics.Debug.WriteLine("🏠 Main window restored after Pro limit popup");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Error showing Pro limit popup: {ex.Message}");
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
                UpdateBetaButtonVisibility(licenseType);
                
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
        /// Beta 버튼 클릭: 라이선스 키 입력 다이얼로그 표시
        /// </summary>
        private void BetaButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // 라이선스 키 입력 다이얼로그 생성 (Pro 여부와 관계없이 항상 표시)
                var inputDialog = new Window
                {
                    Title = "Activate Pro License",
                    Width = 500,
                    Height = 320,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner,
                    Owner = this,
                    ResizeMode = ResizeMode.NoResize,
                    Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(250, 250, 250))
                };

                var stackPanel = new System.Windows.Controls.StackPanel
                {
                    Margin = new Thickness(25, 25, 25, 25)
                };

                // 제목과 초기화 버튼을 같은 줄에 배치
                var titlePanel = new System.Windows.Controls.Grid
                {
                    Margin = new Thickness(0, 0, 0, 5)
                };
                titlePanel.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new System.Windows.GridLength(1, System.Windows.GridUnitType.Star) });
                titlePanel.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = System.Windows.GridLength.Auto });

                var titleLabel = new System.Windows.Controls.TextBlock
                {
                    Text = "Enter License Key",
                    FontSize = 16,
                    FontWeight = FontWeights.Bold,
                    VerticalAlignment = VerticalAlignment.Center
                };
                System.Windows.Controls.Grid.SetColumn(titleLabel, 0);

                var resetButton = new System.Windows.Controls.Button
                {
                    Content = "🔄 Reset License",
                    FontSize = 11,
                    FontWeight = FontWeights.Medium,
                    Padding = new Thickness(12, 6, 12, 6),
                    Height = 30,
                    Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(239, 68, 68)),
                    Foreground = System.Windows.Media.Brushes.White,
                    BorderThickness = new Thickness(0),
                    Cursor = System.Windows.Input.Cursors.Hand,
                    ToolTip = "Reset to Free version"
                };
                System.Windows.Controls.Grid.SetColumn(resetButton, 1);

                // 초기화 버튼 클릭 이벤트
                resetButton.Click += (s, args) =>
                {
                    var result = MessageBox.Show(
                        "Reset license to Free version?\n\n" +
                        "Pro license will be deactivated and watermark will appear again.",
                        "Reset to Free",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Question);
                    
                    if (result == MessageBoxResult.Yes)
                    {
                        LicenseManager.ResetToFree();
                        LicenseManager.ClearCache();
                        
                        MessageBox.Show(
                            "Reset to Free version complete! 🔄\n\n" +
                            "License has been reset to Free version.",
                            "Reset Complete",
                            MessageBoxButton.OK,
                            MessageBoxImage.Information);
                        
                        // 라이선스 상태 새로고침
                        RefreshLicenseStatus();
                        
                        inputDialog.Close();
                    }
                };

                // 초기화 버튼 호버 효과
                resetButton.MouseEnter += (s, args) => resetButton.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(220, 38, 38));
                resetButton.MouseLeave += (s, args) => resetButton.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(239, 68, 68));

                titlePanel.Children.Add(titleLabel);
                titlePanel.Children.Add(resetButton);

                var label = new System.Windows.Controls.TextBlock
                {
                    Text = "Format: XXXX-XXXX-XXXX-XXXX",
                    FontSize = 12,
                    Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(107, 114, 128)),
                    Margin = new Thickness(0, 0, 0, 10)
                };

                var textBox = new System.Windows.Controls.TextBox
                {
                    FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                    FontSize = 14,
                    Padding = new Thickness(10, 8, 10, 8),
                    MaxLength = 20, // TRIAL-XXXX-XXXX-XXXX (20자) 또는 XXXX-XXXX-XXXX-XXXX (19자)
                    Margin = new Thickness(0, 0, 0, 15)
                };

                // 텍스트 포맷팅 (TRIAL-XXXX-XXXX-XXXX 또는 XXXX-XXXX-XXXX-XXXX)
                textBox.TextChanged += (s, args) =>
                {
                    var text = textBox.Text.Replace("-", "").ToUpper();
                    bool isTrialKey = text.StartsWith("TRIAL");
                    
                    // TRIAL 키: 최대 17자리, 영구 키: 최대 16자리
                    int maxLength = isTrialKey ? 17 : 16;
                    if (text.Length > maxLength) text = text.Substring(0, maxLength);
                    
                    var formatted = "";
                    if (isTrialKey && text.Length >= 5)
                    {
                        // TRIAL-XXXX-XXXX-XXXX 형식 (5-4-4-4)
                        formatted = text.Substring(0, 5); // TRIAL
                        for (int i = 5; i < text.Length; i++)
                        {
                            if ((i - 5) % 4 == 0) formatted += "-";
                            formatted += text[i];
                        }
                    }
                    else
                    {
                        // XXXX-XXXX-XXXX-XXXX 형식 (4-4-4-4)
                        for (int i = 0; i < text.Length; i++)
                        {
                            if (i > 0 && i % 4 == 0) formatted += "-";
                            formatted += text[i];
                        }
                    }
                    
                    if (textBox.Text != formatted)
                    {
                        var selection = textBox.SelectionStart;
                        textBox.Text = formatted;
                        textBox.SelectionStart = Math.Min(selection, formatted.Length);
                    }
                };

                var buttonPanel = new System.Windows.Controls.StackPanel
                {
                    Orientation = System.Windows.Controls.Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Margin = new Thickness(0, 10, 0, 0)
                };

                var okButton = new System.Windows.Controls.Button
                {
                    Content = "Activate",
                    Width = 100,
                    Height = 35,
                    Margin = new Thickness(0, 0, 10, 0),
                    Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(59, 130, 246)),
                    Foreground = System.Windows.Media.Brushes.White,
                    FontWeight = FontWeights.SemiBold,
                    BorderThickness = new Thickness(0),
                    Cursor = System.Windows.Input.Cursors.Hand
                };

                var cancelButton = new System.Windows.Controls.Button
                {
                    Content = "Cancel",
                    Width = 100,
                    Height = 35,
                    Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(243, 244, 246)),
                    Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(107, 114, 128)),
                    BorderThickness = new Thickness(0),
                    Cursor = System.Windows.Input.Cursors.Hand
                };

                okButton.Click += (s, args) =>
                {
                    string licenseKeyInput = textBox.Text.Trim().Replace("-", "").ToUpper();
                    bool isTrialKey = licenseKeyInput.StartsWith("TRIAL");
                    
                    // TRIAL 키: 17자리, 영구 키: 16자리
                    if (isTrialKey && licenseKeyInput.Length != 17)
                    {
                        MessageBox.Show(
                            "Please enter a valid trial license key.\nFormat: TRIAL-XXXX-XXXX-XXXX",
                            "Invalid Format",
                            MessageBoxButton.OK,
                            MessageBoxImage.Warning);
                        return;
                    }
                    else if (!isTrialKey && licenseKeyInput.Length != 16)
                    {
                        MessageBox.Show(
                            "Please enter a valid license key.\nFormat: XXXX-XXXX-XXXX-XXXX\nOr: TRIAL-XXXX-XXXX-XXXX",
                            "Invalid Format",
                            MessageBoxButton.OK,
                            MessageBoxImage.Warning);
                        return;
                    }
                    
                    // 하이픈 추가하여 검증
                    string formattedKey;
                    if (isTrialKey)
                    {
                        // TRIAL-XXXX-XXXX-XXXX 형식
                        formattedKey = "TRIAL-" + licenseKeyInput.Substring(5, 4) + "-" + 
                                      licenseKeyInput.Substring(9, 4) + "-" + 
                                      licenseKeyInput.Substring(13, 4);
                    }
                    else
                    {
                        // XXXX-XXXX-XXXX-XXXX 형식
                        formattedKey = "";
                        for (int i = 0; i < licenseKeyInput.Length; i++)
                        {
                            if (i > 0 && i % 4 == 0) formattedKey += "-";
                            formattedKey += licenseKeyInput[i];
                        }
                    }
                    
                    if (LicenseManager.ActivateLicense(formattedKey))
                    {
                        string message;
                        string title;
                        
                        if (isTrialKey)
                        {
                            message = "🎉 Trial license activated!\n\n" +
                                     "You now have a 20-day Pro license.\n" +
                                     "New captures will be saved without a watermark.\n\n" +
                                     "This license will automatically expire after 20 days.";
                            title = "Trial License Activated";
                        }
                        else
                        {
                            message = "🎉 Pro activated!\n\n" +
                                     "You now have a lifetime Pro license.\n" +
                                     "New captures will be saved without a watermark.\n\n" +
                                     "Note: Existing saved images keep their current watermark.";
                            title = "Pro Activation – Lifetime";
                        }
                        
                        MessageBox.Show(
                            message,
                            title,
                            MessageBoxButton.OK,
                            MessageBoxImage.Information);
                        
                        // 라이선스 상태 새로고침
                        RefreshLicenseStatus();
                        
                        inputDialog.Close();
                    }
                    else
                    {
                        MessageBox.Show(
                            "License activation failed.\n\n" +
                            "Please check your license key and try again.",
                            "Activation Failed",
                            MessageBoxButton.OK,
                            MessageBoxImage.Error);
                    }
                };

                cancelButton.Click += (s, args) => inputDialog.Close();

                // 버튼 호버 효과
                okButton.MouseEnter += (s, args) => okButton.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(37, 99, 235));
                okButton.MouseLeave += (s, args) => okButton.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(59, 130, 246));
                cancelButton.MouseEnter += (s, args) => cancelButton.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(229, 231, 235));
                cancelButton.MouseLeave += (s, args) => cancelButton.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(243, 244, 246));

                buttonPanel.Children.Add(okButton);
                buttonPanel.Children.Add(cancelButton);

                stackPanel.Children.Add(titlePanel);
                stackPanel.Children.Add(label);
                stackPanel.Children.Add(textBox);
                stackPanel.Children.Add(buttonPanel);

                inputDialog.Content = stackPanel;
                
                // Enter 키로 활성화
                textBox.KeyDown += (s, args) =>
                {
                    if (args.Key == System.Windows.Input.Key.Enter)
                    {
                        okButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    }
                };
                
                inputDialog.ShowDialog();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Failed to open license activation dialog: {ex.Message}",
                    "Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                System.Diagnostics.Debug.WriteLine($"❌ BetaButton_Click error: {ex.Message}");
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
                            // ✅ 메모리 최적화: 원본 비트맵은 메모리에 저장하지 않음 (파일에만 저장)
                            // 썸네일만 다시 생성하여 UI에 표시
                            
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
        /// Beta 버튼 표시 여부 업데이트 (Pro 라이선스일 때 숨김)
        /// </summary>
        private void UpdateBetaButtonVisibility(LicenseType licenseType)
        {
            try
            {
                if (BetaButton == null) return;
                
                // Beta 버튼은 항상 표시 및 "BETA" 텍스트 유지 (Pro로 전환되어도)
                var button = BetaButton as System.Windows.Controls.Button;
                if (button != null)
                {
                    button.Visibility = Visibility.Visible;
                    // 항상 "BETA"로 유지 (Pro로 전환되어도 변경하지 않음)
                    button.Content = "BETA";
                    
                    if (licenseType == LicenseType.Pro)
                    {
                        // Pro 활성화 시 스타일은 보라색 유지 (BETA 마크 유지)
                        button.Background = new System.Windows.Media.SolidColorBrush(
                            (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#9C27B0"));
                        button.BorderBrush = new System.Windows.Media.SolidColorBrush(
                            (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#7B1FA2"));
                        button.ToolTip = "Pro license activated - Enter license key to manage";
                    }
                    else
                    {
                        button.Background = new System.Windows.Media.SolidColorBrush(
                            (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#9C27B0"));
                        button.BorderBrush = new System.Windows.Media.SolidColorBrush(
                            (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#7B1FA2"));
                        button.ToolTip = "Enter license key to activate Pro";
                    }
                    System.Diagnostics.Debug.WriteLine($"🔘 Beta button updated: Content={button.Content} for {licenseType} license");
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to update beta button visibility: {ex.Message}");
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
        /// 설정창의 캡처 리미트 색상과 동일한 로직으로 카운터 색상을 계산합니다.
        /// maxCaptures 값을 직접 사용하여 설정창의 슬라이더 값과 동일한 색상을 표시합니다.
        /// </summary>
        private System.Windows.Media.Color GetColorForCaptureLimit(int currentCount, int maxCaptures)
        {
            // ✅ 설정창과 동일: maxCaptures 값 자체를 색상 계산에 사용 (10~100 범위)
            // 설정창의 UpdateCaptureLimitValue와 동일한 로직
            int value = maxCaptures;
            
            // 값 범위를 10~100으로 제한 (설정창과 동일)
            value = Math.Max(10, Math.Min(100, value));
            
            // 색상 계산 (설정창과 완전히 동일한 로직)
            System.Windows.Media.Color currentColor;
            
            if (value <= 10)
            {
                // 초록색
                currentColor = System.Windows.Media.Color.FromRgb(16, 185, 129); // #10B981
            }
            else if (value >= 100)
            {
                // 빨간색 (강도 연하게 조정)
                currentColor = System.Windows.Media.Color.FromRgb(248, 113, 113); // #F87171 (연한 빨강)
            }
            else
            {
                // 중간값: 보간 계산
                // 10 ~ 55: 초록 -> 노란
                // 55 ~ 100: 노란 -> 빨강
                double ratio;
                if (value <= 55)
                {
                    // 초록 -> 노란 (10~55)
                    ratio = (value - 10.0) / 45.0; // 0.0 (value=10) ~ 1.0 (value=55)
                    currentColor = InterpolateColor(
                        System.Windows.Media.Color.FromRgb(16, 185, 129), // 초록
                        System.Windows.Media.Color.FromRgb(245, 158, 11), // 노란
                        ratio);
                }
                else
                {
                    // 노란 -> 빨강 (55~100) (강도 연하게 조정)
                    ratio = (value - 55.0) / 45.0; // 0.0 (value=55) ~ 1.0 (value=100)
                    currentColor = InterpolateColor(
                        System.Windows.Media.Color.FromRgb(245, 158, 11), // 노란
                        System.Windows.Media.Color.FromRgb(248, 113, 113), // 빨강 (연한 빨강)
                        ratio);
                }
            }
            
            return currentColor;
        }
        
        public void UpdateCaptureCountDisplay()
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

                // 카운터 텍스트 업데이트
                CaptureCountText.Text = $"({currentCount}/{maxCaptures})";
                
                // ✅ 설정창과 동일한 색상 로직 적용
                var displayColor = GetColorForCaptureLimit(currentCount, maxCaptures);
                CaptureCountText.Foreground = new System.Windows.Media.SolidColorBrush(displayColor);

                System.Diagnostics.Debug.WriteLine($"📊 Capture count updated: {CaptureCountText.Text} (License: {licenseType}, Color: {displayColor})");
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
                // 모든 모니터를 먼저 확인하여 실제 전체 영역 계산
                var allScreens = System.Windows.Forms.Screen.AllScreens;
                System.Diagnostics.Debug.WriteLine($"🖥️ Found {allScreens.Length} screen(s)");
                
                // 실제 전체 영역 계산 (모든 모니터의 Bounds를 기반으로)
                // Bounds는 작업 표시줄을 포함한 전체 영역
                int minX = int.MaxValue;
                int minY = int.MaxValue;
                int maxX = int.MinValue;
                int maxY = int.MinValue;
                
                foreach (var screen in allScreens)
                {
                    var bounds = screen.Bounds;
                    System.Diagnostics.Debug.WriteLine($"📺 Screen Bounds: {bounds.X},{bounds.Y} - {bounds.Width}x{bounds.Height}");
                    
                    minX = Math.Min(minX, bounds.X);
                    minY = Math.Min(minY, bounds.Y);
                    maxX = Math.Max(maxX, bounds.X + bounds.Width);
                    maxY = Math.Max(maxY, bounds.Y + bounds.Height);
                }
                
                // 실제 전체 화면 크기 계산
                var screenLeft = minX;
                var screenTop = minY;
                var screenWidth = maxX - minX;
                var screenHeight = maxY - minY;
                
                System.Diagnostics.Debug.WriteLine($"🖥️ Calculated bounds: {screenLeft},{screenTop} - {screenWidth}x{screenHeight}");
                System.Diagnostics.Debug.WriteLine($"🖥️ SystemParameters: {SystemParameters.VirtualScreenLeft},{SystemParameters.VirtualScreenTop} - {SystemParameters.VirtualScreenWidth}x{SystemParameters.VirtualScreenHeight}");
                
                // Create bitmap for full screen capture
                var fullScreenBitmap = new System.Drawing.Bitmap(screenWidth, screenHeight, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
                
                // 비트맵을 흰색으로 초기화 (배경색)
                using (var initGraphics = System.Drawing.Graphics.FromImage(fullScreenBitmap))
                {
                    initGraphics.Clear(System.Drawing.Color.White);
                }
                
                // 각 모니터를 개별적으로 캡처하여 합치기
                using (var graphics = System.Drawing.Graphics.FromImage(fullScreenBitmap))
                {
                    BitmapHelper.SetHighQualityGraphics(graphics);
                    
                    // 모든 모니터를 순회하며 캡처
                    foreach (var screen in allScreens)
                    {
                        var bounds = screen.Bounds;
                        System.Diagnostics.Debug.WriteLine($"📺 Capturing screen: {bounds.X},{bounds.Y} - {bounds.Width}x{bounds.Height}");
                        
                        // 비트맵에서의 위치 계산 (계산된 좌표계 기준)
                        int targetX = bounds.X - screenLeft;
                        int targetY = bounds.Y - screenTop;
                        
                        System.Diagnostics.Debug.WriteLine($"📍 Target position: ({targetX},{targetY})");
                        System.Diagnostics.Debug.WriteLine($"📐 Screen: {bounds.Width}x{bounds.Height}, Bitmap: {screenWidth}x{screenHeight}");
                        System.Diagnostics.Debug.WriteLine($"📐 Final bounds check: X={targetX + bounds.Width}/{screenWidth}, Y={targetY + bounds.Height}/{screenHeight}");
                        
                        // 해당 모니터 영역만 캡처
                        try
                        {
                            using (var screenBitmap = new System.Drawing.Bitmap(bounds.Width, bounds.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb))
                            {
                                using (var screenGraphics = System.Drawing.Graphics.FromImage(screenBitmap))
                                {
                                    BitmapHelper.SetHighQualityGraphics(screenGraphics);
                                    
                                    // 화면에서 해당 영역을 캡처
                                    screenGraphics.CopyFromScreen(
                                        bounds.X,
                                        bounds.Y,
                                        0, 0,
                                        new System.Drawing.Size(bounds.Width, bounds.Height),
                        System.Drawing.CopyPixelOperation.SourceCopy
                    );
                                    
                                    System.Diagnostics.Debug.WriteLine($"✅ Screen captured: {bounds.Width}x{bounds.Height} pixels");
                                }
                                
                                // 전체 비트맵의 올바른 위치에 배치
                                // 원본 크기 그대로 전체를 그리기 (크기 조정 없음)
                                graphics.DrawImage(screenBitmap, targetX, targetY);
                                
                                System.Diagnostics.Debug.WriteLine($"✅ Screen drawn at: ({targetX},{targetY}) with size: {bounds.Width}x{bounds.Height}");
                            }
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"⚠️ Failed to capture screen at {bounds.X},{bounds.Y}: {ex.Message}");
                            System.Diagnostics.Debug.WriteLine($"⚠️ Exception: {ex}");
                        }
                    }
                }
                
                // 실제 캡처된 비트맵 크기 확인
                System.Diagnostics.Debug.WriteLine($"📸 Full screen captured successfully: {fullScreenBitmap.Width}x{fullScreenBitmap.Height}");
                
                // 실제 비트맵이 제대로 생성되었는지 확인
                if (fullScreenBitmap.Width != screenWidth || fullScreenBitmap.Height != screenHeight)
                {
                    System.Diagnostics.Debug.WriteLine($"⚠️ WARNING: Bitmap size mismatch! Expected: {screenWidth}x{screenHeight}, Actual: {fullScreenBitmap.Width}x{fullScreenBitmap.Height}");
                }
                
                // 첫 번째 픽셀과 마지막 픽셀 색상 확인 (디버깅용)
                try
                {
                    var firstPixel = fullScreenBitmap.GetPixel(0, 0);
                    var lastPixel = fullScreenBitmap.GetPixel(fullScreenBitmap.Width - 1, fullScreenBitmap.Height - 1);
                    System.Diagnostics.Debug.WriteLine($"🔍 First pixel (0,0): {firstPixel.R},{firstPixel.G},{firstPixel.B}");
                    System.Diagnostics.Debug.WriteLine($"🔍 Last pixel ({fullScreenBitmap.Width-1},{fullScreenBitmap.Height-1}): {lastPixel.R},{lastPixel.G},{lastPixel.B}");
                }
                catch { }
                
                // Show flash effect before processing captured image
                ShowCaptureFlash();
                
                // Process the captured image (same as other capture modes)
                OnCaptureCompleted(this, fullScreenBitmap);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to capture full screen: {ex.Message}");
                System.Diagnostics.Debug.WriteLine($"⚠️ Exception: {ex}");
                MessageBox.Show($"Full screen capture failed: {ex.Message}", "Error", 
                    MessageBoxButton.OK, MessageBoxImage.Error);
                
                // Restore main window on error
                RestoreMainWindow();
            }
        }

        /// <summary>
        /// Shows a flash effect to indicate capture completion
        /// </summary>
        private void ShowCaptureFlash()
        {
            try
            {
                var flashWindow = new CaptureFlashWindow();
                flashWindow.Show();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to show capture flash: {ex.Message}");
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
                
                // Show flash effect before processing captured image
                ShowCaptureFlash();
                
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
                // ✅ 배경 제거: 클라이언트 영역만 캡처 (테두리/타이틀바 제외)
                GetClientRect(hWnd, out RECT clientRect);
                int clientWidth = clientRect.Right - clientRect.Left;
                int clientHeight = clientRect.Bottom - clientRect.Top;
                
                if (clientWidth <= 0 || clientHeight <= 0)
                {
                    System.Diagnostics.Debug.WriteLine("⚠️ Invalid client rect, using window bounds");
                    clientWidth = bounds.Width;
                    clientHeight = bounds.Height;
                }
                
                var bitmap = new Bitmap(clientWidth, clientHeight, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                var hdc = GetDC(hWnd);
                var memdc = CreateCompatibleDC(hdc);
                var hBitmap = CreateCompatibleBitmap(hdc, clientWidth, clientHeight);
                var oldBitmap = SelectObject(memdc, hBitmap);
                
                // ✅ PW_RENDERFULLCONTENT 플래그 사용 (투명도 지원)
                bool success = PrintWindow(hWnd, memdc, 2); // PW_RENDERFULLCONTENT = 2
                
                if (success)
                {
                    using (var graphics = Graphics.FromImage(bitmap))
                    {
                        var hdcBitmap = graphics.GetHdc();
                        BitBlt(hdcBitmap, 0, 0, clientWidth, clientHeight, memdc, 0, 0, 0x00CC0020);
                        graphics.ReleaseHdc(hdcBitmap);
                    }
                    System.Diagnostics.Debug.WriteLine($"✅ Captured client area: {clientWidth}x{clientHeight} (window bounds: {bounds.Width}x{bounds.Height})");
                }
                
                // Cleanup
                SelectObject(memdc, oldBitmap);
                DeleteObject(hBitmap);
                DeleteDC(memdc);
                ReleaseDC(hWnd, hdc);
                
                return success ? bitmap : null;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ CaptureWindowWithPrintWindow error: {ex.Message}");
                return null;
            }
        }

        private Bitmap? CaptureWindowFromScreen(IntPtr hWnd, System.Drawing.Rectangle bounds)
        {
            try
            {
                // ✅ 배경 제거: 클라이언트 영역만 캡처
                GetClientRect(hWnd, out RECT clientRect);
                int clientWidth = clientRect.Right - clientRect.Left;
                int clientHeight = clientRect.Bottom - clientRect.Top;
                
                if (clientWidth <= 0 || clientHeight <= 0)
                {
                    System.Diagnostics.Debug.WriteLine("⚠️ Invalid client rect, using window bounds");
                    clientWidth = bounds.Width;
                    clientHeight = bounds.Height;
                }
                
                // 클라이언트 영역의 화면 좌표 계산
                System.Drawing.Point clientTopLeft = new System.Drawing.Point(0, 0);
                ClientToScreen(hWnd, ref clientTopLeft);
                
                var bitmap = new Bitmap(clientWidth, clientHeight, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using (var graphics = Graphics.FromImage(bitmap))
                {
                    graphics.CopyFromScreen(clientTopLeft.X, clientTopLeft.Y, 0, 0, new System.Drawing.Size(clientWidth, clientHeight));
                }
                System.Diagnostics.Debug.WriteLine($"✅ Captured client area from screen: {clientWidth}x{clientHeight} at ({clientTopLeft.X},{clientTopLeft.Y})");
                return bitmap;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ CaptureWindowFromScreen error: {ex.Message}");
                return null;
            }
        }

        private Bitmap? CaptureWindowWithPrintWindowFlags(IntPtr hWnd, System.Drawing.Rectangle bounds)
        {
            try
            {
                // ✅ 배경 제거: 클라이언트 영역만 캡처
                GetClientRect(hWnd, out RECT clientRect);
                int clientWidth = clientRect.Right - clientRect.Left;
                int clientHeight = clientRect.Bottom - clientRect.Top;
                
                if (clientWidth <= 0 || clientHeight <= 0)
                {
                    System.Diagnostics.Debug.WriteLine("⚠️ Invalid client rect, using window bounds");
                    clientWidth = bounds.Width;
                    clientHeight = bounds.Height;
                }
                
                var bitmap = new Bitmap(clientWidth, clientHeight, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                var hdc = GetDC(hWnd);
                var memdc = CreateCompatibleDC(hdc);
                var hBitmap = CreateCompatibleBitmap(hdc, clientWidth, clientHeight);
                var oldBitmap = SelectObject(memdc, hBitmap);
                
                // ✅ PW_RENDERFULLCONTENT 플래그 사용 (투명도 지원)
                bool success = PrintWindow(hWnd, memdc, 2); // PW_RENDERFULLCONTENT = 2
                
                if (success)
                {
                    using (var graphics = Graphics.FromImage(bitmap))
                    {
                        var hdcBitmap = graphics.GetHdc();
                        BitBlt(hdcBitmap, 0, 0, clientWidth, clientHeight, memdc, 0, 0, 0x00CC0020);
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
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ CaptureWindowWithPrintWindowFlags error: {ex.Message}");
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
        
        /// <summary>
        /// 앱 시작 시 고아 파일(Orphaned files) 정리
        /// 앱이 비정상 종료되었을 때 남은 캐시 파일들을 삭제합니다.
        /// </summary>
        private void CleanupOrphanedCacheFiles()
        {
            try
            {
                int deletedCount = 0;
                
                // 1. 임시 폴더에서 오래된 Screenshot_*.png 파일 삭제 (24시간 이상 된 파일)
                var tempPath = Path.GetTempPath();
                
                // ★ Directory.Exists 체크를 try-catch로 감싸기
                bool tempPathExists = false;
                try
                {
                    tempPathExists = Directory.Exists(tempPath);
                }
                catch (Exception dirCheckEx)
                {
                    System.Diagnostics.Debug.WriteLine($"❌ Directory.Exists 체크 실패 (tempPath): {dirCheckEx.Message}");
                    tempPathExists = false;
                }
                
                if (tempPathExists)
                {
                    try
                    {
                        // ★ Directory.GetFiles를 try-catch로 감싸기
                        string[] tempFiles;
                        try
                        {
                            tempFiles = Directory.GetFiles(tempPath, "Screenshot_*.png", SearchOption.TopDirectoryOnly);
                        }
                        catch (Exception getFilesEx)
                        {
                            System.Diagnostics.Debug.WriteLine($"❌ Directory.GetFiles 실패 (tempPath): {getFilesEx.Message}");
                            tempFiles = Array.Empty<string>();
                        }
                        
                        var cutoffTime = DateTime.Now.AddHours(-24); // 24시간 이상 된 파일만 삭제
                        
                        foreach (var file in tempFiles)
                        {
                            try
                            {
                                var fileInfo = new FileInfo(file);
                                if (fileInfo.LastWriteTime < cutoffTime)
                                {
                                    File.Delete(file);
                                    deletedCount++;
                                    System.Diagnostics.Debug.WriteLine($"🗑️ Deleted orphaned temp file: {file}");
                                }
                            }
                            catch (Exception ex)
                            {
                                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to delete orphaned temp file {file}: {ex.Message}");
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"⚠️ Error scanning temp folder: {ex.Message}");
                    }
                }
                
                // 2. 설정 경로에서 고아 파일 삭제 (_thumbnailFilePaths에 없는 파일)
                var screenshotFolder = SettingsWindow.GetScreenshotFolder();
                
                // ★ Directory.Exists 체크를 try-catch로 감싸기
                bool screenshotFolderExists = false;
                try
                {
                    if (!string.IsNullOrEmpty(screenshotFolder))
                    {
                        screenshotFolderExists = Directory.Exists(screenshotFolder);
                    }
                }
                catch (Exception dirCheckEx)
                {
                    System.Diagnostics.Debug.WriteLine($"❌ Directory.Exists 체크 실패 (screenshotFolder): {dirCheckEx.Message}");
                    screenshotFolderExists = false;
                }
                
                if (screenshotFolderExists)
                {
                    try
                    {
                        // 현재 썸네일 리스트에 있는 파일 경로 집합 생성
                        var validFilePaths = new HashSet<string>(_thumbnailFilePaths.Where(fp => !string.IsNullOrEmpty(fp)), StringComparer.OrdinalIgnoreCase);
                        
                        // ★ Directory.GetFiles를 try-catch로 감싸기
                        string[] folderFiles;
                        try
                        {
                            folderFiles = Directory.GetFiles(screenshotFolder, "*_Screenshot_*.png", SearchOption.TopDirectoryOnly);
                        }
                        catch (Exception getFilesEx)
                        {
                            System.Diagnostics.Debug.WriteLine($"❌ Directory.GetFiles 실패 (screenshotFolder): {getFilesEx.Message}");
                            folderFiles = Array.Empty<string>();
                        }
                        
                        foreach (var file in folderFiles)
                        {
                            // 현재 썸네일 리스트에 없는 파일이면 고아 파일로 간주
                            if (!validFilePaths.Contains(file))
                            {
                                try
                                {
                                    // 24시간 이상 된 파일만 삭제 (최근 파일은 보호)
                                    var fileInfo = new FileInfo(file);
                                    var cutoffTime = DateTime.Now.AddHours(-24);
                                    
                                    if (fileInfo.LastWriteTime < cutoffTime)
                                    {
                                        File.Delete(file);
                                        deletedCount++;
                                        System.Diagnostics.Debug.WriteLine($"🗑️ Deleted orphaned cache file: {file}");
                                    }
                                }
                                catch (Exception ex)
                                {
                                    System.Diagnostics.Debug.WriteLine($"⚠️ Failed to delete orphaned cache file {file}: {ex.Message}");
                                }
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"⚠️ Error scanning screenshot folder: {ex.Message}");
                    }
                }
                
                if (deletedCount > 0)
                {
                    System.Diagnostics.Debug.WriteLine($"✅ Cleanup completed: {deletedCount} orphaned file(s) deleted");
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine($"✅ No orphaned files found");
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ Error in CleanupOrphanedCacheFiles: {ex.Message}");
            }
        }
    }
}


