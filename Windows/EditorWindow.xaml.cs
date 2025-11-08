using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using System.Windows.Documents;
using ScreenshotDrag.Utils;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;
using MediaFontFamily = System.Windows.Media.FontFamily;

namespace ScreenshotDrag.Windows
{
    public partial class EditorWindow : Window
    {
        private System.Drawing.Bitmap _initialBitmap;   // 에디터창 열었을 때의 최초 원본 (초기화용)
        private System.Drawing.Bitmap _originalBitmap;  // 현재 작업 기준 원본 (Undo/Redo용)
        private System.Drawing.Bitmap _workingBitmap;   // 현재 편집 중인 이미지
        
        // ✅ 편집 중인 이미지의 원본 파일 경로 (디스크 저장용)
        private string _currentEditingFilePath = string.Empty;
        
        public event Action<System.Drawing.Bitmap>? ImageChanged;
        public event Action<string>? FilePathChanged; // 파일 경로가 변경되었을 때 (예: _edited.png로 저장)
        public event Action<bool>? ToolsReady;
        
        private MainWindow? _mainWindow = null;
        
        private string _currentTool = "";
        private bool _isDrawing = false;
        private Point _startPoint;
        private Point _endPoint;
        private UIElement? _currentShape = null;
        
        private Stack<List<UIElement>> _undoStack = new Stack<List<UIElement>>();
        private Stack<List<UIElement>> _redoStack = new Stack<List<UIElement>>();
        private Stack<(System.Drawing.Bitmap working, System.Drawing.Bitmap original)> _undoBitmapStack = new Stack<(System.Drawing.Bitmap, System.Drawing.Bitmap)>();
        private Stack<(System.Drawing.Bitmap working, System.Drawing.Bitmap original)> _redoBitmapStack = new Stack<(System.Drawing.Bitmap, System.Drawing.Bitmap)>();
        private const int MAX_UNDO_STACK_SIZE = 20;
        
        private System.Windows.Media.Brush _currentBrush = new SolidColorBrush(Colors.Red);
        private Color _currentColor = Colors.Red;
        private double _strokeWidth = 3; // ✅ 펜 기본 두께: 3px (표준)
        private System.Windows.Media.Brush _currentFillBrush = Brushes.Transparent; // ✅ 네모 도형 채우기 색상 (기본값: 투명)
        private double _strokeOpacity = 1.0; // ✅ 테두리 투명도 (0.0 ~ 1.0)
        private double _fillOpacity = 0.0; // ✅ 채우기 투명도 (0.0 ~ 1.0, 기본값: 0 = Transparent)
        
        // ✅ 색상 팔레트 팝업 관리
        private Popup? _colorPickerPopup = null;
        private Button? _currentColorSwatch = null; // 현재 선택된 스와치 (Stroke 또는 Fill, Button으로 변경됨)
        private double _fontSize = 20; // ✅ 텍스트 기본 크기: 20px (16~24px 범위의 표준값)
        private bool _isBold = false;
        private bool _isItalic = false;
        private int _effectIntensity = 15;
        
        // ✅ 텍스트 Stroke (테두리) 색상 관리 (별도 변수)
        private Color _textStrokeColor = Colors.Black; // 기본값: 검은색 (#000000)
        private System.Windows.Media.Brush _textStrokeBrush = new SolidColorBrush(Colors.Black);
        
        private TextBox? _activeTextBox = null;
        private Border? _selectedTextBorder = null; // 선택된 텍스트 객체
        private Point _textDragStart;
        private bool _isDraggingText = false;
        private bool _ignoreLostFocus = false; // 속성 패널 조작 시 LostFocus 무시 플래그
        
        // ✅ Rectangle 리사이즈 Adorner 관리
        private RectangleResizeAdorner? _currentRectangleAdorner = null;
        private System.Windows.Shapes.Rectangle? _selectedRectangle = null;
        private bool _isMovingRectangle = false; // Rectangle 이동 모드 플래그
        private Point _rectangleDragStart = new Point(); // Rectangle 드래그 시작 위치
        
        // ✅ 활성 도형 관리 (Fill 버튼 적용용)
        private System.Windows.Shapes.Shape? _activeShape = null; // 현재 선택된 도형 (Fill 적용 대상)
        
        // ✅ Inspector Mode: 선택된 객체 (도구 모드와 구분)
        private UIElement? _activeElement = null; // 현재 선택된 객체 (Inspector Mode용)
        private bool _isInspectorMode = false; // Inspector Mode 활성화 여부
        
        // 편집 상태 추적
        private bool _hasUnsavedChanges = false;
        
        // ✅ 자르기 상태 추적 (줌 제한용)
        private bool _isCropped = false;
        
        private double _zoomLevel = 1.0;
        private double _initialZoomLevel = 1.0; // 초기 줌 레벨 (최대 줌 아웃 상태)
        private bool _isPanning = false;
        private Point _lastPanPosition;
        private Point _panOffset = new Point(0, 0);
        private Point _zoomCenter = new Point(0, 0);
        
        // ✅ MatrixTransform 기반 줌/팬 설정값
        private const double ZOOM_FACTOR = 1.1; // 10%씩 줌
        private const double MIN_ZOOM = 0.2;    // 최소 20% (줌 아웃 5배 제한)
        private const double MAX_ZOOM = 10.0;   // 최대 1000%
        private const double PAN_SPEED = 0.2;   // 휠 스크롤 속도 (e.Delta * 0.2)
        
        /// <summary>
        /// 줌 제한 반환 (자르기 후에는 줌 기능 비활성화)
        /// </summary>
        private double GetMinZoom()
        {
            // ✅ 자르기 후에는 줌 기능 완전 비활성화
            if (_isCropped) return double.MaxValue; // 줌 차단
            return MIN_ZOOM;
        }
        
        private double GetMaxZoom()
        {
            // ✅ 자르기 후에는 줌 기능 완전 비활성화
            if (_isCropped) return double.MinValue; // 줌 차단
            return MAX_ZOOM;
        }
        
        // ✅ 휠 클릭(중간 버튼) 패닝용 변수
        private Point _panStartPoint;
        private bool _isMiddleButtonPanning = false;
        
        
        private List<Point> _penPoints = new List<Point>();
        private UIElement? _currentPenPath = null;
        private List<List<Point>> _completedPenPaths = new List<List<Point>>(); // 완료된 펜 경로들
        
        private List<Point> _eraserPoints = new List<Point>();
        private UIElement? _currentEraserPath = null;
        private List<List<Point>> _completedEraserPaths = new List<List<Point>>(); // 완료된 지우개 경로들
        
        public EditorWindow(System.Drawing.Bitmap bitmap, string? filePath = null)
        {
            InitializeComponent();
            
            // ✅ 원본 파일 경로 저장 (디스크 저장용) - LoadImage() 전에 반드시 설정
            _currentEditingFilePath = filePath ?? string.Empty;
            
            // ★★★ 디버그: 파일 경로가 제대로 전달되었는지 확인 ★★★
            System.Diagnostics.Debug.WriteLine($"[EditorWindow Constructor] _currentEditingFilePath = '{_currentEditingFilePath}'");
            FileLogger.Log($"[EditorWindow Constructor] _currentEditingFilePath = '{_currentEditingFilePath}'");
            
            // ★★★★★★★★★★★★★★★★★★★★★★★
            // ★ 파일 잠금 방지: 파일 경로가 있으면 반드시 파일에서 직접 로드 ★
            // ★ (bitmap 파라미터는 파일 경로가 없을 때만 사용) ★
            // ★★★★★★★★★★★★★★★★★★★★★★★
            if (!string.IsNullOrEmpty(_currentEditingFilePath) && File.Exists(_currentEditingFilePath))
            {
                // 파일 경로가 있으면 파일에서 직접 로드 (파일 핸들 즉시 해제)
                try
                {
                    // File.ReadAllBytes는 파일을 읽고 "즉시" 파일 핸들을 닫습니다
                    byte[] fileBytes = File.ReadAllBytes(_currentEditingFilePath);
                    using (MemoryStream memoryStream = new MemoryStream(fileBytes))
                    {
                        _initialBitmap = new System.Drawing.Bitmap(memoryStream);
                        _originalBitmap = (System.Drawing.Bitmap)_initialBitmap.Clone();
                        _workingBitmap = (System.Drawing.Bitmap)_initialBitmap.Clone();
                    }
                    FileLogger.Log($"✅ [Constructor] 파일에서 직접 로드 완료 (파일 핸들 해제됨): {_currentEditingFilePath}");
                }
                catch (Exception ex)
                {
                    FileLogger.Log($"⚠️ [Constructor] 파일 로드 실패, bitmap 사용: {ex.Message}");
                    // 폴백: 전달받은 bitmap 사용
                    _initialBitmap = (System.Drawing.Bitmap)bitmap.Clone();
            _originalBitmap = (System.Drawing.Bitmap)bitmap.Clone();
            _workingBitmap = (System.Drawing.Bitmap)bitmap.Clone();
                }
            }
            else
            {
                // 파일 경로가 없으면 전달받은 bitmap 사용
                FileLogger.Log($"📂 [Constructor] 파일 경로 없음, bitmap 파라미터 사용");
                _initialBitmap = (System.Drawing.Bitmap)bitmap.Clone();
                _originalBitmap = (System.Drawing.Bitmap)bitmap.Clone();
                _workingBitmap = (System.Drawing.Bitmap)bitmap.Clone();
            }
            
            _mainWindow = Application.Current.Windows.OfType<MainWindow>().FirstOrDefault();
            
            // ✅ 창이 화면에 그려지기 전에 크기와 위치를 즉시 확정 (튀는 현상 방지)
            // WindowStartupLocation.Manual로 설정했으므로 수동으로 위치를 설정해야 함
            CalculateAndSetInitialWindowSizeAndPosition();
            
            this.Activated += EditorWindow_Activated;
            this.Deactivated += EditorWindow_Deactivated;
            this.IsVisibleChanged += EditorWindow_IsVisibleChanged;
            this.Loaded += EditorWindow_Loaded;
            
            this.ContentRendered += (s, e) => {
                try
                {
                    // XAML의 MatrixTransform을 초기화
                    if (ImageMatrixTransform != null)
                    {
                        ImageMatrixTransform.Matrix = Matrix.Identity;
                    }
                    
                    LoadImage();
                    
                    if (string.IsNullOrEmpty(_currentTool))
                    {
                        SetDefaultToolAndColor();
                    }
                }
                catch (Exception ex)
                {
                    FileLogger.Log($"❌ ContentRendered initialization failed: {ex.Message}");
                }
            };
        }
        
        private void EditorWindow_Loaded(object sender, RoutedEventArgs e)
        {
            try
            {
                SetupEventHandlers();
                SetDefaultToolAndColor();
                
                // ✅ ImageMatrixTransform 초기화는 ContentRendered에서 수행
                // (이 시점에는 아직 XAML 컨트롤이 완전히 로드되지 않았을 수 있음)
                if (ImageMatrixTransform != null)
                {
                    ImageMatrixTransform.Matrix = Matrix.Identity;
                    System.Diagnostics.Debug.WriteLine("✅ ImageMatrixTransform initialized to Identity matrix in Loaded");
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine("⚠️ ImageMatrixTransform is null in EditorWindow_Loaded (will be initialized in ContentRendered)");
                }
                
                // Step 1: 창 크기 제한 - 주 모니터의 작업 영역으로 최대 크기 제한
                SetMaxWindowSizeToPrimaryScreen();
                
                // ✅ 펜 버튼 자동 클릭 제거 - 사용자가 직접 클릭해야 팝업이 열림
                // 펜 도구는 기본값으로 선택되지만, 팝업은 자동으로 열리지 않음
                
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    ToolsReady?.Invoke(CheckToolsReady());
                }), DispatcherPriority.Loaded);
            }
            catch (Exception ex)
            {
                FileLogger.Log($"❌ EditorWindow_Loaded failed: {ex.Message}");
            }
        }
        
        /// <summary>
        /// 생성자에서 호출: 창이 화면에 그려지기 전에 크기와 위치를 즉시 계산하여 설정합니다.
        /// 이를 통해 창이 오른쪽으로 튀었다가 가운데로 오는 현상을 방지합니다.
        /// </summary>
        private void CalculateAndSetInitialWindowSizeAndPosition()
        {
            if (_workingBitmap == null) return;
            
            try
            {
                // 주 모니터 해상도 가져오기
                var primaryScreen = System.Windows.Forms.Screen.PrimaryScreen;
                if (primaryScreen == null) return;
                
                var workingArea = primaryScreen.WorkingArea;
                double maxWidth = workingArea.Width;
                double maxHeight = workingArea.Height;
                
                // 창 최대 크기 제한 설정 (즉시)
                this.MaxWidth = maxWidth;
                this.MaxHeight = maxHeight;
                
                // 캡처본 크기
                double captureWidth = _workingBitmap.Width;
                double captureHeight = _workingBitmap.Height;
                
                // 여백 계산
                const double MARGIN_RIGHT = 56;
                const double MARGIN_TOP = 50;
                const double MARGIN_BOTTOM = 60;
                const double MARGIN_PADDING = 20;
                
                // 크기 계산 로직 (AdjustWindowSizeForCapture와 동일)
                const double SCREEN_RATIO = 0.60;
                const double MAX_BASE_WIDTH = 1440;
                const double MAX_BASE_HEIGHT = 900;
                
                double maxBaseWidth = Math.Min(maxWidth * SCREEN_RATIO, MAX_BASE_WIDTH);
                double maxBaseHeight = Math.Min(maxHeight * SCREEN_RATIO, MAX_BASE_HEIGHT);
                
                double maxWindowWidth = Math.Min(maxBaseWidth + MARGIN_RIGHT + MARGIN_PADDING, maxWidth);
                double maxWindowHeight = Math.Min(maxBaseHeight + MARGIN_TOP + MARGIN_BOTTOM + MARGIN_PADDING, maxHeight);
                
                const double MIN_WIDTH = 900;
                const double MIN_HEIGHT = 700;
                
                double targetWidth = captureWidth + MARGIN_RIGHT + MARGIN_PADDING;
                double targetHeight = captureHeight + MARGIN_TOP + MARGIN_BOTTOM + MARGIN_PADDING;
                
                double finalWidth = Math.Max(MIN_WIDTH, Math.Min(targetWidth, maxWindowWidth));
                double finalHeight = Math.Max(MIN_HEIGHT, Math.Min(targetHeight, maxWindowHeight));
                
                finalWidth = Math.Min(finalWidth, maxWidth);
                finalHeight = Math.Min(finalHeight, maxHeight);
                
                // ✅ 창 크기를 즉시 설정 (동기적으로)
                this.Width = finalWidth;
                this.Height = finalHeight;
                
                // ✅ 창 위치를 즉시 중앙으로 설정 (동기적으로)
                double left = workingArea.Left + (workingArea.Width - finalWidth) / 2;
                double top = workingArea.Top + (workingArea.Height - finalHeight) / 2;
                
                this.Left = left;
                this.Top = top;
                
                System.Diagnostics.Debug.WriteLine($"📍 Initial window size & position set: {finalWidth:F0}x{finalHeight:F0} at ({left:F0}, {top:F0})");
                FileLogger.Log($"📍 Initial window size & position set: {finalWidth:F0}x{finalHeight:F0} at ({left:F0}, {top:F0})");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to set initial window size/position: {ex.Message}");
                FileLogger.Log($"⚠️ Failed to set initial window size/position: {ex.Message}");
            }
        }
        
        /// <summary>
        /// Step 1: 창 크기 제한
        /// 에디터 창의 최대 크기를 주 모니터의 작업 영역으로 제한합니다.
        /// 창이 주 모니터를 벗어나지 않도록 강제 제한을 설정합니다.
        /// </summary>
        private void SetMaxWindowSizeToPrimaryScreen()
        {
            try
            {
                var primaryScreen = System.Windows.Forms.Screen.PrimaryScreen;
                if (primaryScreen == null) return;
                
                var workingArea = primaryScreen.WorkingArea;
                // 작업 표시줄 영역을 제외한 작업 영역 사용
                double maxWidth = workingArea.Width;
                double maxHeight = workingArea.Height;
                
                // 창의 최대 크기를 주 모니터 작업 영역으로 제한
                this.MaxWidth = maxWidth;
                this.MaxHeight = maxHeight;
                
                System.Diagnostics.Debug.WriteLine($"🔒 Max window size set to primary screen: {maxWidth}x{maxHeight}");
                FileLogger.Log($"🔒 Max window size limited to primary screen: {maxWidth}x{maxHeight}");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to set max window size: {ex.Message}");
                FileLogger.Log($"⚠️ Failed to set max window size: {ex.Message}");
            }
        }
        
        /// <summary>
        /// 창을 주 모니터 화면의 가운데에 배치합니다.
        /// </summary>
        private void CenterWindowOnScreen()
        {
            try
            {
                var primaryScreen = System.Windows.Forms.Screen.PrimaryScreen;
                if (primaryScreen == null) return;
                
                var workingArea = primaryScreen.WorkingArea;
                
                // 현재 창 크기 확인 (아직 설정되지 않았을 수 있으므로 ActualWidth/Height 사용)
                double windowWidth = this.ActualWidth > 0 ? this.ActualWidth : this.Width;
                double windowHeight = this.ActualHeight > 0 ? this.ActualHeight : this.Height;
                
                // 창 크기가 0이면 기본값 사용
                if (windowWidth <= 0) windowWidth = 900;
                if (windowHeight <= 0) windowHeight = 750;
                
                // 중앙 위치 계산
                double left = workingArea.Left + (workingArea.Width - windowWidth) / 2;
                double top = workingArea.Top + (workingArea.Height - windowHeight) / 2;
                
                // 창 위치 설정
                this.Left = left;
                this.Top = top;
                
                System.Diagnostics.Debug.WriteLine($"📍 Window centered: Left={left:F0}, Top={top:F0} (Window: {windowWidth:F0}x{windowHeight:F0}, Screen: {workingArea.Width}x{workingArea.Height})");
                FileLogger.Log($"📍 Window centered: Left={left:F0}, Top={top:F0} (Window: {windowWidth:F0}x{windowHeight:F0})");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to center window: {ex.Message}");
                FileLogger.Log($"⚠️ Failed to center window: {ex.Message}");
            }
        }
        
        private bool CheckToolsReady()
        {
            return PenGroupButton != null;
        }
        
        protected override void OnClosed(EventArgs e)
        {
            try
            {
                // 에디터 창이 닫힐 때 메인 창 Opacity 복원
                if (_mainWindow != null)
                {
                    _mainWindow.Opacity = 1.0;  // 완전 불투명으로 복원
                    System.Diagnostics.Debug.WriteLine("🔓 MainWindow opacity restored when EditorWindow closed");
                    FileLogger.Log("🔓 MainWindow opacity restored when EditorWindow closed");
                }
                
                _initialBitmap?.Dispose();
                _originalBitmap?.Dispose();
                _workingBitmap?.Dispose();
                _initialBitmap = null!;
                _originalBitmap = null!;
                _workingBitmap = null!;
            }
            catch (Exception ex)
            {
                FileLogger.Log($"⚠️ Error disposing bitmaps: {ex.Message}");
            }
            
            base.OnClosed(e);
        }
        
        /// <summary>
        /// Loads a new image into the editor, disposing of previous images.
        /// Clears the undo/redo stacks and resets the editor state.
        /// </summary>
        /// <param name="bitmap">The new bitmap to load</param>
        public void LoadNewImage(System.Drawing.Bitmap bitmap)
        {
            _initialBitmap?.Dispose();
            _originalBitmap?.Dispose();
            _workingBitmap?.Dispose();
            
            _initialBitmap = (System.Drawing.Bitmap)bitmap.Clone();   // 최초 원본 저장
            _originalBitmap = (System.Drawing.Bitmap)bitmap.Clone();
            _workingBitmap = (System.Drawing.Bitmap)bitmap.Clone();
            
            // 캔버스의 그리기 요소들만 클리어 (이미지는 유지)
            EditorCanvas.Children.Clear();
            _undoStack.Clear();
            _redoStack.Clear();
            
            // 이미지 로드 (캔버스 클리어 후에)
            LoadImage();
            
            SetDefaultToolAndColor();
        }
        
        public void LoadImage()
        {
            try
            {
                var workingBitmap = _workingBitmap;
                var imageDisplay = ImageDisplay;
                if (workingBitmap == null || imageDisplay == null)
                {
                    FileLogger.Log("[LoadImage] Working bitmap or ImageDisplay is null. Abort.");
                    return;
                }
                
                // ★★★ 이 로그를 확인하세요. "null"이라고 뜰 겁니다. ★★★
                System.Diagnostics.Debug.WriteLine($"[LoadImage] 시도. 경로: '{_currentEditingFilePath}'");
                FileLogger.Log($"[LoadImage] 시도. 경로: '{_currentEditingFilePath}'");
                
            System.Diagnostics.Debug.WriteLine($"🖼️ LoadImage: Working bitmap size: {workingBitmap.Width}x{workingBitmap.Height}");
                
                // ★★★★★★★★★★★★★★★★★★★★★★★
                // ★ 파일 잠금 방지: _currentEditingFilePath가 있으면 파일에서 직접 로드 ★
                // ★ (파일 핸들을 즉시 해제하여 저장 시 덮어쓰기 가능하도록) ★
                // ★★★★★★★★★★★★★★★★★★★★★★★
                
                BitmapImage bitmapImage;
                int imageWidth;
                int imageHeight;
                
                // ★★★★★★★★★★★★★★★★★★★★★★★
                // ★ 파일 잠금 방지: 파일 경로가 있으면 반드시 File.ReadAllBytes 사용 ★
                // ★ (File.ReadAllBytes는 파일을 읽고 "즉시" 파일 핸들을 닫습니다) ★
                // ★★★★★★★★★★★★★★★★★★★★★★★
                
                if (string.IsNullOrEmpty(_currentEditingFilePath) || !File.Exists(_currentEditingFilePath))
                {
                    // 파일 경로가 없거나 파일이 존재하지 않으면 폴백 사용
                    System.Diagnostics.Debug.WriteLine("[LoadImage] 파일 경로 없음. 메모리 비트맵에서 로드 (폴백)");
                    FileLogger.Log($"📂 [LoadImage] 파일 경로가 없어 메모리 비트맵에서 로드 (경로: '{_currentEditingFilePath}')");
            
            // 원본 이미지 크기 그대로 사용 (리사이즈하지 않음 - 화질 유지)
            using (var memory = new MemoryStream())
            {
                workingBitmap.Save(memory, ImageFormat.Png);
                memory.Position = 0;
                
                        bitmapImage = new BitmapImage();
                bitmapImage.BeginInit();
                bitmapImage.StreamSource = memory;
                bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
                bitmapImage.EndInit();
                bitmapImage.Freeze();
                
                imageDisplay.Source = bitmapImage;
                // ImageDisplay를 원본 이미지 크기로 설정
                        imageWidth = workingBitmap.Width;
                        imageHeight = workingBitmap.Height;
                        imageDisplay.Width = imageWidth;
                        imageDisplay.Height = imageHeight;
                
                System.Diagnostics.Debug.WriteLine($"🖼️ ImageDisplay size set to: {imageDisplay.Width}x{imageDisplay.Height}");
                System.Diagnostics.Debug.WriteLine($"🖼️ BitmapImage size: {bitmapImage.PixelWidth}x{bitmapImage.PixelHeight}");
                    }
                }
                else
                {
                    // ★★★★★★★★★★★★★★★★★★★★★★★
                    // ★ 파일 경로가 있으면 반드시 File.ReadAllBytes 사용 (파일 핸들 즉시 해제) ★
                    // ★★★★★★★★★★★★★★★★★★★★★★★
                    FileLogger.Log($"📂 [LoadImage] 파일에서 직접 로드: {_currentEditingFilePath}");
                    
                    // 1. 파일을 통째로 바이트로 읽어 MemoryStream에 넣습니다.
                    //    (File.ReadAllBytes는 파일을 읽고 "즉시" 닫습니다.)
                    byte[] fileBytes = File.ReadAllBytes(_currentEditingFilePath);
                    
                    using (MemoryStream memoryStream = new MemoryStream(fileBytes))
                    {
                        // 2. MemoryStream을 소스로 BitmapImage를 초기화합니다.
                        bitmapImage = new BitmapImage();
                        bitmapImage.BeginInit();
                        bitmapImage.CacheOption = BitmapCacheOption.OnLoad; // ★ 중요: 메모리에 모두 로드
                        bitmapImage.StreamSource = memoryStream;
                        bitmapImage.EndInit();
                        bitmapImage.Freeze(); // 다른 스레드에서 접근할 수 있도록 고정
                    }
                    
                    // 3. 이제 파일 핸들이 해제된 비트맵을 Image 소스로 사용
                    imageDisplay.Source = bitmapImage;
                    
                    // ImageDisplay를 원본 이미지 크기로 설정
                    imageWidth = bitmapImage.PixelWidth;
                    imageHeight = bitmapImage.PixelHeight;
                    imageDisplay.Width = imageWidth;
                    imageDisplay.Height = imageHeight;
                    
                    System.Diagnostics.Debug.WriteLine($"🖼️ ImageDisplay size set to: {imageDisplay.Width}x{imageDisplay.Height}");
                    System.Diagnostics.Debug.WriteLine($"🖼️ BitmapImage size: {bitmapImage.PixelWidth}x{bitmapImage.PixelHeight}");
                    
                    FileLogger.Log($"✅ [Load Success] 파일 잠금 없이 로드 완료: {_currentEditingFilePath}");
            }
            
            // 캡처본 크기에 따라 에디터 창 크기 및 줌 레벨 자동 조정
            AdjustWindowSizeForCapture();
            
            UpdateCanvasSize();
            
            if (ImageSizeText != null)
            {
                    ImageSizeText.Text = $"{imageWidth} x {imageHeight} px";
            }
            
            ResetZoomAndPan();
            }
            catch (Exception ex)
            {
                FileLogger.Log($"❌ [Load Error] 파일 로드 실패: {ex.ToString()}");
                System.Diagnostics.Debug.WriteLine($"❌ [Load Error] 파일 로드 실패: {ex.Message}");
                
                // 폴백: 기존 방식으로 시도
                try
                {
                    using (var memory = new MemoryStream())
                    {
                        _workingBitmap.Save(memory, ImageFormat.Png);
                        memory.Position = 0;
                        
                        var bitmapImage = new BitmapImage();
                        bitmapImage.BeginInit();
                        bitmapImage.StreamSource = memory;
                        bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
                        bitmapImage.EndInit();
                        bitmapImage.Freeze();
                        
                        ImageDisplay.Source = bitmapImage;
                        ImageDisplay.Width = _workingBitmap.Width;
                        ImageDisplay.Height = _workingBitmap.Height;
                        
                        if (ImageSizeText != null)
                        {
                            ImageSizeText.Text = $"{_workingBitmap.Width} x {_workingBitmap.Height} px";
                        }
                    }
                    FileLogger.Log($"✅ [Load Fallback] 메모리 비트맵에서 로드 성공");
                }
                catch (Exception fallbackEx)
                {
                    FileLogger.Log($"❌ [Load Fallback Error] 폴백 로드도 실패: {fallbackEx.Message}");
                    MessageBox.Show($"이미지를 여는 데 실패했습니다: {ex.Message}", "로드 오류", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }
        
        /// <summary>
        /// 캡처본 크기에 따라 에디터 창 크기 및 줌 레벨을 자동 조정
        /// 비례 확장 방식으로 통일: 모든 경우에 최소/최대 크기 제한을 적용하여 일관된 UX 제공
        /// - 최소 크기 보장: 캡처본이 작아도 최소 크기 이상으로 창이 열림
        /// - 최대 크기 제한: 모니터 해상도의 75% (최대 1920x1080)로 제한
        /// - 비례 확장: 캡처본 크기 + 여백을 기본으로 하되, 최소/최대 범위 내에서 조정
        /// </summary>
        private void AdjustWindowSizeForCapture()
        {
            if (_workingBitmap == null) return;
            
            try
            {
                // 주 모니터 해상도 가져오기 (최대 크기 기준)
                var primaryScreen = System.Windows.Forms.Screen.PrimaryScreen;
                if (primaryScreen == null) return;
                
                var workingArea = primaryScreen.WorkingArea;
                // 캡션 바와 테두리를 제외한 작업 영역 사용
                double maxWidth = workingArea.Width;
                double maxHeight = workingArea.Height;
                
                System.Diagnostics.Debug.WriteLine($"🖥️ Primary screen working area: {maxWidth}x{maxHeight}");
                
                // 캡처본 크기
                double captureWidth = _workingBitmap.Width;
                double captureHeight = _workingBitmap.Height;
                
                System.Diagnostics.Debug.WriteLine($"📐 Capture size: {captureWidth}x{captureHeight}");
                
                // 여백 계산 (도구바, 상태바, 속성 패널 등)
                const double MARGIN_RIGHT = 56;   // 속성 패널
                const double MARGIN_TOP = 50;     // 도구바
                const double MARGIN_BOTTOM = 60;   // 상태바
                const double MARGIN_PADDING = 20;  // 추가 여백
                
                // ✅ Hybrid Approach: 비율과 픽셀 최대값을 동시에 고려
                // - 비율 제한 (60%): 큰 모니터에서 창이 너무 커지는 것을 방지
                // - 픽셀 최대값 (1440×900): 초대형 모니터에서도 일관된 크기 유지
                // 어떤 모니터 환경에서도 일관된 경험을 제공
                const double SCREEN_RATIO = 0.60;  // 60% 비율 (더 작고 적절한 크기)
                const double MAX_BASE_WIDTH = 1440;   // 최대 픽셀 너비 (1920에서 1440으로 조정)
                const double MAX_BASE_HEIGHT = 900;  // 최대 픽셀 높이 (1080에서 900으로 조정)
                
                // 최대 크기 = Min(모니터 60% 크기, 1440×900)
                // 비율과 픽셀 제한 중 작은 값 선택 (Hybrid Approach)
                double maxBaseWidth = Math.Min(maxWidth * SCREEN_RATIO, MAX_BASE_WIDTH);
                double maxBaseHeight = Math.Min(maxHeight * SCREEN_RATIO, MAX_BASE_HEIGHT);
                
                // 최대 창 크기 (여백 포함)
                double maxWindowWidth = Math.Min(maxBaseWidth + MARGIN_RIGHT + MARGIN_PADDING, maxWidth);
                double maxWindowHeight = Math.Min(maxBaseHeight + MARGIN_TOP + MARGIN_BOTTOM + MARGIN_PADDING, maxHeight);
                
                // 최소 창 크기 보장
                const double MIN_WIDTH = 900;  // 최소 너비 (사용자가 충분히 볼 수 있도록)
                const double MIN_HEIGHT = 700;  // 최소 높이
                
                // ✅ 비례 확장: 캡처본 크기 + 여백을 기본으로 하되, 최소/최대 범위 내에서 조정
                // 목표 크기 = 캡처본 크기 + 여백
                double targetWidth = captureWidth + MARGIN_RIGHT + MARGIN_PADDING;
                double targetHeight = captureHeight + MARGIN_TOP + MARGIN_BOTTOM + MARGIN_PADDING;
                
                // 최소 크기 보장 및 최대 크기 제한 적용
                double finalWidth = Math.Max(MIN_WIDTH, Math.Min(targetWidth, maxWindowWidth));
                double finalHeight = Math.Max(MIN_HEIGHT, Math.Min(targetHeight, maxWindowHeight));
                
                // 절대 제한: 주 모니터 최대 크기를 넘지 않도록 강제 제한
                finalWidth = Math.Min(finalWidth, maxWidth);
                finalHeight = Math.Min(finalHeight, maxHeight);
                
                // 에디터 창의 사용 가능한 영역 (최대 크기 기준)
                double availableMaxWidth = maxBaseWidth;
                double availableMaxHeight = maxBaseHeight;
                
                // 실제 모니터 최대 크기를 넘지 않는 최대 사용 가능 영역도 계산 (큰 캡처본용 줌 계산)
                double availableMaxWidthFull = maxWidth - MARGIN_RIGHT - MARGIN_PADDING;
                double availableMaxHeightFull = maxHeight - MARGIN_TOP - MARGIN_BOTTOM - MARGIN_PADDING;
                
                System.Diagnostics.Debug.WriteLine($"📐 Unified sizing: Capture={captureWidth:F0}x{captureHeight:F0}, Target={targetWidth:F0}x{targetHeight:F0}, Final={finalWidth:F0}x{finalHeight:F0}");
                System.Diagnostics.Debug.WriteLine($"📐 Constraints: Min={MIN_WIDTH}x{MIN_HEIGHT}, Max={maxWindowWidth:F0}x{maxWindowHeight:F0}, Screen={maxWidth}x{maxHeight}");
                
                // 창 크기 조정 (이미 생성자에서 초기 크기와 위치가 설정되었으므로, 미세 조정만 수행)
                // 큰 캡처본의 경우 줌 레벨 계산만 수행 (크기/위치는 이미 설정됨)
                if (captureWidth > availableMaxWidth || captureHeight > availableMaxHeight)
                {
                    // 실제 창 크기의 사용 가능 영역으로 줌 계산
                    double actualWindowWidth = this.Width > 0 ? this.Width : finalWidth;
                    double actualWindowHeight = this.Height > 0 ? this.Height : finalHeight;
                    double actualAvailableWidth = actualWindowWidth - MARGIN_RIGHT - MARGIN_PADDING;
                    double actualAvailableHeight = actualWindowHeight - MARGIN_TOP - MARGIN_BOTTOM - MARGIN_PADDING;
                    
                    double zoomX = actualAvailableWidth / captureWidth;
                    double zoomY = actualAvailableHeight / captureHeight;
                    double calculatedZoom = Math.Min(zoomX, zoomY);
                    
                    System.Diagnostics.Debug.WriteLine($"📐 Zoom to Fit calculated: {calculatedZoom:F4} (zoomX={zoomX:F4}, zoomY={zoomY:F4}, available: {actualAvailableWidth:F0}x{actualAvailableHeight:F0})");
                    FileLogger.Log($"📐 Zoom to Fit calculated: {calculatedZoom:F4} for large capture (available: {actualAvailableWidth:F0}x{actualAvailableHeight:F0}, will be applied in ResetZoomAndPan)");
                }
                
                // ✅ 위치는 생성자에서 이미 중앙으로 설정되었으므로, 크기만 미세 조정
                // 위치 재조정을 최소화하여 창이 튀는 현상 방지
                this.Dispatcher.BeginInvoke(new Action(() =>
                {
                    // 현재 창 크기와 계산된 크기 비교
                    double currentWidth = this.Width;
                    double currentHeight = this.Height;
                    double finalWindowWidth = Math.Min(finalWidth, this.MaxWidth);
                    double finalWindowHeight = Math.Min(finalHeight, this.MaxHeight);
                    
                    // 크기가 다른 경우에만 업데이트 (최소 1px 차이 이상)
                    if (Math.Abs(currentWidth - finalWindowWidth) > 1 || Math.Abs(currentHeight - finalWindowHeight) > 1)
                    {
                        // 크기만 조정 (위치는 생성자에서 이미 설정되어 유지)
                        this.Width = finalWindowWidth;
                        this.Height = finalWindowHeight;
                        
                        // ✅ 크기가 크게 변경된 경우에만 위치 재조정 (5px 이상 차이)
                        // 작은 크기 변화는 위치를 유지하여 튀는 현상 방지
                        double sizeChange = Math.Max(Math.Abs(currentWidth - finalWindowWidth), Math.Abs(currentHeight - finalWindowHeight));
                        if (sizeChange > 5)
                        {
                            CenterWindowOnScreen();
                            System.Diagnostics.Debug.WriteLine($"📐 Window size & position adjusted: {finalWindowWidth:F0}x{finalWindowHeight:F0} (size change: {sizeChange:F0}px)");
                            FileLogger.Log($"📐 Window size & position adjusted: {finalWindowWidth:F0}x{finalWindowHeight:F0} (size change: {sizeChange:F0}px)");
                        }
                        else
                        {
                            System.Diagnostics.Debug.WriteLine($"📐 Window size adjusted (position maintained): {finalWindowWidth:F0}x{finalWindowHeight:F0} (small change: {sizeChange:F0}px)");
                            FileLogger.Log($"📐 Window size adjusted (position maintained): {finalWindowWidth:F0}x{finalWindowHeight:F0}");
                        }
                    }
                }), System.Windows.Threading.DispatcherPriority.Loaded);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to adjust window size: {ex.Message}");
                FileLogger.Log($"⚠️ Failed to adjust window size: {ex.Message}");
            }
        }

        private void ProHotspot_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            try
            {
                if (ScreenshotDrag.Utils.LicenseManager.GetLicenseType() == LicenseType.Pro)
                    return;

                var upgrade = new UpgradeWindow();
                upgrade.Owner = this;
                var result = upgrade.ShowDialog();
                if (result == true && upgrade.GoUpgrade)
                {
                    var settings = new SettingsWindow();
                    settings.Owner = this;
                    settings.Show();
                }
            }
            catch (Exception ex)
            {
                FileLogger.Log($"⚠️ Failed to show upgrade from editor: {ex.Message}");
            }
        }
        
        private void SetupEventHandlers()
        {
            this.KeyDown += EditorWindow_KeyDown;
            this.SizeChanged += EditorWindow_SizeChanged;
            
            // ScrollViewer의 PreviewMouseWheel은 XAML에서 이미 연결되어 있음
            // XAML: PreviewMouseWheel="ScrollViewer_PreviewMouseWheel"
        }
        
        private void EditorWindow_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (_originalBitmap != null && e.PreviousSize.Width > 0 && e.PreviousSize.Height > 0)
            {
                // 창 크기 변경 시 동적으로 줌 레벨과 캔버스 크기 재계산
                // 초기 상태인 경우에만 초기 줌 레벨을 재계산
                if (_zoomLevel <= _initialZoomLevel)
                {
                    // 새로운 창 크기에 맞춰 초기 줌 레벨 재계산
                    ResetZoomAndPan();
                }
                else
                {
                    // 줌 인 상태에서는 캔버스 크기만 업데이트
                UpdateCanvasSize();
                    ApplyZoomAndPan();
                }
            }
        }
        
        private void EditorWindow_LocationChanged(object? sender, EventArgs e)
        {
            // 창 위치 변경 시 처리 (필요 시 추가)
        }
        
        private void UpdateCanvasSize()
        {
            if (_workingBitmap != null)
            {
                // 창 크기에서 사용 가능한 영역 계산 (ResetZoomAndPan과 동일한 계산 방식 사용)
                double windowWidth = this.ActualWidth > 0 ? this.ActualWidth : 900;
                double windowHeight = this.ActualHeight > 0 ? this.ActualHeight : 750;
                
                // 여유 마진: 속성 패널(우측), 도구바(상단), 상태바(하단), 패딩 등
                const double MARGIN_RIGHT = 56;  // 속성 패널
                const double MARGIN_TOP = 50;    // 도구바
                const double MARGIN_BOTTOM = 60;  // 상태바
                const double MARGIN_PADDING = 10; // 최소 여유 마진 (이미지를 크게 보이도록)
                
                // 사용 가능한 영역 계산 (여유 마진 적용)
                double availableWidth = windowWidth - MARGIN_RIGHT - MARGIN_PADDING;
                double availableHeight = windowHeight - MARGIN_TOP - MARGIN_BOTTOM - MARGIN_PADDING;
                
                // 최소값 보장 (너무 작아지지 않도록)
                if (availableWidth < 700)
                {
                    availableWidth = 700;
                }
                if (availableHeight < 600)
                {
                    availableHeight = 600;
                }
                
                System.Diagnostics.Debug.WriteLine($"📐 UpdateCanvasSize: Available area: {availableWidth}x{availableHeight}, Image: {_workingBitmap.Width}x{_workingBitmap.Height}, Zoom: {_zoomLevel}");
                
                // 현재 줌된 이미지 크기 계산
                double zoomedWidth = _workingBitmap.Width * _zoomLevel;
                double zoomedHeight = _workingBitmap.Height * _zoomLevel;
                
                System.Diagnostics.Debug.WriteLine($"📐 UpdateCanvasSize: Zoomed size: {zoomedWidth}x{zoomedHeight}");
                
                // 초기 상태에서는 캔버스 크기를 사용 가능한 영역에 맞춤 (스크롤바 없음)
                // 줌 인 상태에서는 줌된 이미지 크기에 맞춤 (스크롤바로 처리)
                var canvasContainer = this.FindName("CanvasContainer") as FrameworkElement;
                
                if (_zoomLevel <= _initialZoomLevel)
                {
                    // 초기 상태: 창에 맞게 표시 (스크롤바 허용, 이미지 전체 표시)
                    // EditorCanvas는 이미지 원본 크기로 설정
                EditorCanvas.Width = _workingBitmap.Width;
                EditorCanvas.Height = _workingBitmap.Height;
                
                    // 스케일링된 Canvas 크기 계산
                    double scaledWidth = _workingBitmap.Width * _zoomLevel;
                    double scaledHeight = _workingBitmap.Height * _zoomLevel;
                    
                    // ✅ 최소 크기 보장 (작은 이미지에서도 화면에 보이도록)
                    const double MIN_CANVAS_SIZE = 100.0; // 최소 100px
                    scaledWidth = Math.Max(scaledWidth, MIN_CANVAS_SIZE);
                    scaledHeight = Math.Max(scaledHeight, MIN_CANVAS_SIZE);
                    
                    // CanvasContainer를 스케일링된 이미지 크기로 설정하여 이미지 전체가 보이도록
                    // 이미지가 한 화면에 꽉 차게 표시되도록 스케일링된 크기 사용
                    if (canvasContainer != null)
                    {
                        // 스케일링된 이미지 크기를 정확히 사용하여 이미지 전체가 보이도록
                        canvasContainer.Width = scaledWidth;
                        canvasContainer.Height = scaledHeight;
                        // CanvasContainer를 중앙 정렬하여 전체 이미지가 보이도록
                        canvasContainer.HorizontalAlignment = HorizontalAlignment.Center;
                        canvasContainer.VerticalAlignment = VerticalAlignment.Center;
                        
                        System.Diagnostics.Debug.WriteLine($"📐 CanvasContainer size set to: {canvasContainer.Width}x{canvasContainer.Height} (scaled)");
                        System.Diagnostics.Debug.WriteLine($"📐 EditorCanvas size: {EditorCanvas.Width}x{EditorCanvas.Height} (original)");
                        System.Diagnostics.Debug.WriteLine($"📐 Available area: {availableWidth}x{availableHeight}");
                        System.Diagnostics.Debug.WriteLine($"📐 Zoom level: {_zoomLevel:F4}");
                        System.Diagnostics.Debug.WriteLine($"📐 Scaled size: {scaledWidth}x{scaledHeight}, Fits in: {scaledWidth <= availableWidth && scaledHeight <= availableHeight}");
                    }
                    
                    // EditorCanvas를 CanvasContainer의 왼쪽 상단에 배치 (Transform 기준점)
                    EditorCanvas.HorizontalAlignment = HorizontalAlignment.Left;
                    EditorCanvas.VerticalAlignment = VerticalAlignment.Top;
                }
                else
                {
                    // 줌 인 상태: 줌된 이미지 크기에 맞춤 (스크롤바로 처리)
                    EditorCanvas.Width = zoomedWidth;
                    EditorCanvas.Height = zoomedHeight;
                    // CanvasContainer 크기는 EditorCanvas 크기와 동일하게 설정
                    if (canvasContainer != null)
                    {
                        canvasContainer.Width = EditorCanvas.Width;
                        canvasContainer.Height = EditorCanvas.Height;
                    }
                    // Canvas 위치 리셋 (Grid 내부에서 왼쪽 상단 정렬)
                    EditorCanvas.HorizontalAlignment = HorizontalAlignment.Left;
                    EditorCanvas.VerticalAlignment = VerticalAlignment.Top;
                }
                
                // 줌 인 상태에서는 스크롤바 표시, 초기 상태에서도 이미지가 크면 스크롤바 표시
                var scrollViewer = this.FindName("ImageScrollViewer") as ScrollViewer;
                if (scrollViewer != null)
                {
                    if (_zoomLevel > _initialZoomLevel)
                    {
                        // 줌 인 상태: 스크롤바 표시
                        scrollViewer.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
                        scrollViewer.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
                    }
                    else
                    {
                        // 초기 상태: 이미지 전체가 한 화면에 보이도록 줌 레벨이 계산되었으므로 스크롤바 숨김
                        // 초기 줌 레벨은 Math.Min(zoomX, zoomY)로 계산되어 이미지가 잘리지 않도록 보장됨
                        scrollViewer.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
                        scrollViewer.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
                        
                        // ScrollViewer 내부 컨텐츠를 중앙 정렬하여 전체 이미지가 보이도록
                        this.Dispatcher.BeginInvoke(new Action(() =>
                        {
                            try
                            {
                                double scaledWidth = _workingBitmap.Width * _zoomLevel;
                                double scaledHeight = _workingBitmap.Height * _zoomLevel;
                                
                                // ScrollViewer를 중앙으로 스크롤 (이미지가 중앙에 보이도록)
                                if (scaledWidth < availableWidth)
                                {
                                    scrollViewer.ScrollToHorizontalOffset((availableWidth - scaledWidth) / 2);
                                }
                                else
                                {
                                    scrollViewer.ScrollToHorizontalOffset(0);
                                }
                                
                                if (scaledHeight < availableHeight)
                                {
                                    scrollViewer.ScrollToVerticalOffset((availableHeight - scaledHeight) / 2);
                                }
                                else
                                {
                                    scrollViewer.ScrollToVerticalOffset(0);
                                }
                                
                                System.Diagnostics.Debug.WriteLine($"📍 ScrollViewer centered: H={(availableWidth - scaledWidth) / 2:F0}, V={(availableHeight - scaledHeight) / 2:F0}");
                            }
                            catch (Exception ex)
                            {
                                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to center ScrollViewer: {ex.Message}");
                            }
                        }), System.Windows.Threading.DispatcherPriority.Loaded);
                    }
                }
            }
        }
        
        /// <summary>
        /// ★★★ 중요: Ctrl + 마우스 휠 줌 기능 (MatrixTransform 방식)
        /// 
        /// [버그 원인 분석 - 2025-11-05]
        /// ============================================
        /// 문제: Ctrl + 마우스 휠을 돌려도 화면에 줌이 보이지 않음
        /// 
        /// 증상:
        /// - ScrollViewer_PreviewMouseWheel 이벤트는 정상적으로 호출됨 (로그 확인)
        /// - Matrix 값도 정상적으로 변경됨 (newScale=1.100, 1.210, 1.331 등)
        /// - 하지만 화면에는 줌이 적용되지 않음
        /// 
        /// 근본 원인:
        /// - ApplyZoomAndPan() 메서드가 1506줄, 1524줄에서
        ///   ImageDisplay.RenderTransform = null; 을 호출하여
        ///   XAML에서 설정한 MatrixTransform을 덮어쓰고 있었음
        /// 
        /// 해결 방법:
        /// - ApplyZoomAndPan() 메서드의 ImageDisplay.RenderTransform = null; 코드를 주석 처리
        /// - 이제 MatrixTransform이 유지되어 줌이 정상 작동함
        /// 
        /// 참고:
        /// - 기존 시스템은 EditorCanvas에 TransformGroup(ScaleTransform + TranslateTransform)을 적용
        /// - 새로운 시스템은 ImageDisplay에 MatrixTransform을 직접 적용
        /// - 두 시스템이 충돌하지 않도록 주의 필요
        /// ============================================
        /// </summary>
        private void ScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            // ✅ ScrollViewer의 PreviewMouseWheel에서 직접 MatrixTransform 처리
            // ScrollViewer가 이벤트를 가로채지 못하도록 각 분기에서 e.Handled = true 필수
            try
            {
                // MatrixTransform이 null이면 아무것도 하지 않음 (초기화 오류 방지)
                if (ImageMatrixTransform == null)
                {
                    return;
                }
                
                var matrix = ImageMatrixTransform.Matrix;
                var mousePos = e.GetPosition(EditorCanvas); // Canvas 기준

                // Ctrl + 휠: 커서 중심 줌
                if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
                {
                    // ✅ 자르기 후에는 줌 기능 완전 비활성화
                    if (_isCropped)
                    {
                        e.Handled = true;
                        return;
                    }
                    
                    // 1. 이번 휠 "틱"의 줌 비율
                    double scale = (e.Delta > 0) ? ZOOM_FACTOR : (1.0 / ZOOM_FACTOR);
                    
                    // 2. (미리 계산) 이번 줌이 적용된 "미래의" 줌 배율
                    double newScale = matrix.M11 * scale;
                    
                    // 3. ★★★★★★★★★★★★★★★★★★★★★★★
                    // ★   줌 한도 설정   ★
                    // ★★★★★★★★★★★★★★★★★★★★★★★
                    double minZoom = GetMinZoom();
                    double maxZoom = GetMaxZoom();
                    
                    // 4. (확인) 미래의 배율이 최소 한도보다 작은가?
                    if (newScale < minZoom)
                    {
                        scale = minZoom / matrix.M11;
                    }
                    // 5. (확인) 미래의 배율이 최대 한도보다 큰가?
                    else if (newScale > maxZoom)
                    {
                        scale = maxZoom / matrix.M11;
                    }
                    // ★★★★★★★★★★★★★★★★★★★★★★★
                    
                    // 6. "보정된" scale 값으로 줌 적용
                    matrix.ScaleAt(scale, scale, mousePos.X, mousePos.Y);
                    ImageMatrixTransform.Matrix = matrix;
                    
                    // ★★★★★★★★★★★★★★★★★★★
                    ConstrainMatrixTranslation(); // ★ 보정 함수 호출
                    // ★★★★★★★★★★★★★★★★★★★
                    
                    e.Handled = true;
                    return;
                }
                
                // 일반 휠 (수정키 없음): 세로 스크롤
                else if (Keyboard.Modifiers == ModifierKeys.None)
                {
                    // ✅ 자르기 후에는 스크롤 기능 완전 비활성화
                    if (_isCropped)
                    {
                        e.Handled = true;
                        return;
                    }
                    
                    double delta = e.Delta * PAN_SPEED;
                    matrix.Translate(0, delta);
                    ImageMatrixTransform.Matrix = matrix;
                    
                    // ★★★★★★★★★★★★★★★★★★★
                    ConstrainMatrixTranslation(); // ★ 보정 함수 호출
                    // ★★★★★★★★★★★★★★★★★★★
                    
                    e.Handled = true;
                    return;
                }
                
                // Shift + 휠: 좌우 스크롤
                else if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
                {
                    // ✅ 자르기 후에는 스크롤 기능 완전 비활성화
                    if (_isCropped)
                    {
                        e.Handled = true;
                        return;
                    }
                    
                    double delta = e.Delta * PAN_SPEED;
                    matrix.Translate(delta, 0);
                    ImageMatrixTransform.Matrix = matrix;
                    
                    // ★★★★★★★★★★★★★★★★★★★
                    ConstrainMatrixTranslation(); // ★ 보정 함수 호출
                    // ★★★★★★★★★★★★★★★★★★★
                    
                    e.Handled = true;
                }
            }
            catch (Exception ex)
            {
                FileLogger.Log($"❌ ScrollViewer_PreviewMouseWheel error: {ex.Message}");
            }
        }
        
        // ✅ MatrixTransform 기반 줌/팬: 휠 클릭(중간 버튼) 드래그 (자유 팬)
        private void EditorCanvas_MouseDown(object sender, MouseButtonEventArgs e)
        {
            try
            {
                // 기존 MouseLeftButtonDown 로직과 충돌 방지
                if (e.ChangedButton == MouseButton.Middle)
                {
                    _panStartPoint = e.GetPosition(EditorCanvas);
                    _isMiddleButtonPanning = true;
                    EditorCanvas.CaptureMouse(); // 마우스가 캔버스 밖으로 나가도 이벤트 받기
                    Cursor = Cursors.Hand; // 패닝 중임을 커서로 표시
                        e.Handled = true;
                }
            }
            catch (Exception ex)
            {
                FileLogger.Log($"❌ EditorCanvas_MouseDown error: {ex.Message}");
            }
        }
        
        // ✅ MatrixTransform 기반 줌/팬: 휠 떼기
        private void EditorCanvas_MouseUp(object sender, MouseButtonEventArgs e)
        {
            try
            {
                if (e.ChangedButton == MouseButton.Middle && _isMiddleButtonPanning)
                {
                    _isMiddleButtonPanning = false;
                    EditorCanvas.ReleaseMouseCapture();
                    Cursor = Cursors.Arrow; // 커서 복원
                e.Handled = true;
                }
            }
            catch (Exception ex)
            {
                FileLogger.Log($"❌ EditorCanvas_MouseUp error: {ex.Message}");
            }
        }
        
        /// <summary>
        /// 터치패드 제스처 시작 시 호출 - 조작 컨테이너 설정
        /// </summary>
        private void EditorCanvas_ManipulationStarting(object sender, ManipulationStartingEventArgs e)
        {
            try
            {
                // 제스처의 기준을 부모인 ScrollViewer로 설정
                e.ManipulationContainer = ImageScrollViewer;
                
                // 줌과 패닝만 허용합니다. (회전은 제외)
                e.Mode = ManipulationModes.Scale | ManipulationModes.Translate;
                
                e.Handled = true;
            }
            catch (Exception ex)
            {
                FileLogger.Log($"❌ ManipulationStarting error: {ex.Message}");
            }
        }
        
        // ---------------------------------------------------------------------
        // ★ 노트북 핀치 줌 & 두 손가락 패닝 ★ (MatrixTransform 방식)
        // ---------------------------------------------------------------------
        private void EditorCanvas_ManipulationDelta(object sender, ManipulationDeltaEventArgs e)
        {
            try
            {
                // 손바닥 툴(휠클릭) 사용 중이면 터치 제스처는 무시
                if (ImageMatrixTransform == null || _isMiddleButtonPanning) return;

                var matrix = ImageMatrixTransform.Matrix;
                var delta = e.DeltaManipulation;    // 이번 "틱"의 변화량
                var origin = e.ManipulationOrigin;  // 제스처의 중심점 (두 손가락 중앙)

                // (2-1) 핀치 줌 (ScaleAt) - 손가락을 벌리거나 오므릴 때
                if (delta.Scale.X != 1.0 || delta.Scale.Y != 1.0)
                {
                    // ✅ 자르기 후에는 줌 기능 완전 비활성화
                    if (_isCropped)
                    {
                        e.Handled = true;
                        return;
                    }
                    
                    double scaleX = delta.Scale.X;
                    double scaleY = delta.Scale.Y;
                    
                    // 줌 한도 체크
                    double newScale = matrix.M11 * scaleX;
                    double minZoom = GetMinZoom();
                    double maxZoom = GetMaxZoom();
                    
                    if (newScale < minZoom)
                    {
                        scaleX = minZoom / matrix.M11;
                        scaleY = minZoom / matrix.M11;
                    }
                    else if (newScale > maxZoom)
                    {
                        scaleX = maxZoom / matrix.M11;
                        scaleY = maxZoom / matrix.M11;
                    }

                    // 제스처 중심(origin)을 기준으로 줌 적용
                    matrix.ScaleAt(scaleX, scaleY, origin.X, origin.Y);
                }

                // (2-2) 두 손가락 패닝 (Translate) - 두 손가락으로 드래그할 때
                if (delta.Translation.X != 0 || delta.Translation.Y != 0)
                {
                    matrix.Translate(delta.Translation.X, delta.Translation.Y);
                }

                ImageMatrixTransform.Matrix = matrix;
                
                // ★★★★★★★★★★★★★★★★★★★
                ConstrainMatrixTranslation(); // ★ 보정 함수 호출
                // ★★★★★★★★★★★★★★★★★★★
                
                e.Handled = true;
            }
            catch (Exception ex)
            {
                FileLogger.Log($"❌ ManipulationDelta error: {ex.Message}");
            }
        }
        
        /// <summary>
        /// 화면 좌표를 원본 이미지 좌표로 변환합니다.
        /// </summary>
        /// <param name="screenPoint">화면 좌표 (EditorCanvas 기준)</param>
        /// <returns>원본 이미지 좌표</returns>
        private Point GetImagePoint(Point screenPoint)
        {
            try
            {
                if (ImageMatrixTransform == null || ImageDisplay?.Source == null)
                {
                    return screenPoint; // 변환 불가 시 원본 반환
                }
                
                // ✅ ImageDisplay의 Canvas 위치 오프셋 고려
                double imageLeft = Canvas.GetLeft(ImageDisplay);
                double imageTop = Canvas.GetTop(ImageDisplay);
                
                // ImageDisplay 기준 좌표로 변환 (Canvas 오프셋 제거)
                Point imageRelativePoint = new Point(screenPoint.X - imageLeft, screenPoint.Y - imageTop);
                
                var matrix = ImageMatrixTransform.Matrix;
                Matrix inverseMatrix = matrix;
                inverseMatrix.Invert();
                
                // ImageDisplay 기준 좌표를 원본 이미지 좌표로 변환
                Point imagePoint = inverseMatrix.Transform(imageRelativePoint);
                
                // ✅ 디버깅 로그 (자르기 시에만)
                if (_currentTool == "Crop")
                {
                    FileLogger.Log($"🔍 GetImagePoint: Screen({screenPoint.X:F2},{screenPoint.Y:F2}) -> ImageRelative({imageRelativePoint.X:F2},{imageRelativePoint.Y:F2}) -> Image({imagePoint.X:F2},{imagePoint.Y:F2})");
                    FileLogger.Log($"🔍 ImageDisplay offset: Left={imageLeft}, Top={imageTop}, Matrix={matrix.M11:F4},{matrix.M12:F4},{matrix.M21:F4},{matrix.M22:F4},{matrix.OffsetX:F2},{matrix.OffsetY:F2}");
                }
                
                return imagePoint;
            }
            catch (Exception ex)
            {
                FileLogger.Log($"❌ GetImagePoint error: {ex.Message}");
                return screenPoint; // 에러 시 원본 반환
            }
        }
        
        private void ConstrainMatrixTranslation()
        {
            try
            {
                if (ImageMatrixTransform == null) return;

                var matrix = ImageMatrixTransform.Matrix;
                
                // 1. 뷰포트(화면)와 이미지 원본 크기를 가져옵니다.
                var viewport = new Rect(0, 0, ImageScrollViewer.ActualWidth, ImageScrollViewer.ActualHeight);
                
                // ImageDisplay.Source가 로드되어야 정확한 원본 크기를 알 수 있습니다.
                var bmp = ImageDisplay.Source as BitmapSource;
                if (bmp == null || viewport.IsEmpty) return; 

                var contentBounds = new Rect(0, 0, bmp.PixelWidth, bmp.PixelHeight);
                
                // 2. 현재 줌/팬이 적용된 이미지의 실제 영역을 계산합니다.
                // Matrix의 TransformBounds는 MatrixTransform을 통해 계산해야 합니다.
                var tempTransform = new MatrixTransform(matrix);
                var transformedBounds = tempTransform.TransformBounds(contentBounds);

                double deltaX = 0;
                double deltaY = 0;

                // 3. --- 가로(X) 한도 보정 ---
                // 이미지가 화면보다 좁을 때 (줌 아웃 상태)
                if (transformedBounds.Width < viewport.Width)
                {
                    // 왼쪽으로 너무 갔으면 -> 오른쪽으로 민다 (왼쪽 정렬)
                    if (transformedBounds.Left < 0)
                        deltaX = -transformedBounds.Left; 
                    // 오른쪽으로 너무 갔으면 -> 왼쪽으로 민다 (오른쪽 정렬)
                    else if (transformedBounds.Right > viewport.Width)
                        deltaX = viewport.Width - transformedBounds.Right; 
                }
                // 이미지가 화면보다 넓을 때 (줌 인 상태)
                        else
                        {
                    // 왼쪽으로 너무 갔으면 (오른쪽에 빈 공간) -> 왼쪽으로 민다
                    if (transformedBounds.Right < viewport.Width)
                        deltaX = viewport.Width - transformedBounds.Right;
                    // 오른쪽으로 너무 갔으면 (왼쪽에 빈 공간) -> 오른쪽으로 민다
                    else if (transformedBounds.Left > 0)
                        deltaX = -transformedBounds.Left;
                }

                // 4. --- 세로(Y) 한도 보정 ---
                // 이미지가 화면보다 짧을 때 (줌 아웃 상태)
                if (transformedBounds.Height < viewport.Height)
                {
                    // 위로 너무 갔으면 -> 아래로 민다 (위쪽 정렬)
                    if (transformedBounds.Top < 0)
                        deltaY = -transformedBounds.Top;
                    // 아래로 너무 갔으면 -> 위로 민다 (아래쪽 정렬)
                    else if (transformedBounds.Bottom > viewport.Height)
                        deltaY = viewport.Height - transformedBounds.Bottom;
                }
                // 이미지가 화면보다 길 때 (줌 인 상태)
                else
                {
                    // 위로 너무 갔으면 (아래에 빈 공간) -> 위로 민다
                    if (transformedBounds.Bottom < viewport.Height)
                        deltaY = viewport.Height - transformedBounds.Bottom;
                    // 아래로 너무 갔으면 (위에 빈 공간) -> 아래로 민다
                    else if (transformedBounds.Top > 0)
                        deltaY = -transformedBounds.Top;
                }

                // 5. 보정값 적용
                if (Math.Abs(deltaX) > 0.01 || Math.Abs(deltaY) > 0.01)
                {
                    matrix.Translate(deltaX, deltaY);
                    ImageMatrixTransform.Matrix = matrix;
                }
            }
            catch (Exception ex)
            {
                FileLogger.Log($"❌ ConstrainMatrixTranslation error: {ex.Message}");
            }
        }
        
        // ---------------------------------------------------------------------
        // ★ 노트북 터치패드 관성 효과 (손가락을 뗐을 때 미끄러지는 효과) ★
        // ---------------------------------------------------------------------
        private void EditorCanvas_ManipulationInertiaStarting(object sender, ManipulationInertiaStartingEventArgs e)
        {
            try
            {
                // 손가락을 뗐을 때 미끄러지는(관성) 효과 설정
                e.TranslationBehavior = new InertiaTranslationBehavior()
                {
                    InitialVelocity = e.InitialVelocities.LinearVelocity,
                    DesiredDeceleration = 0.001
                };
                e.ExpansionBehavior = new InertiaExpansionBehavior()
                {
                    InitialVelocity = e.InitialVelocities.ExpansionVelocity,
                    DesiredDeceleration = 0.001
                };
                e.Handled = true;
            }
            catch (Exception ex)
            {
                FileLogger.Log($"❌ ManipulationInertiaStarting error: {ex.Message}");
            }
        }
        
        private void ApplyZoom()
        {
            // 기본 줌 (중앙 기준) - RenderTransform 사용
            var scaleTransform = new ScaleTransform(_zoomLevel, _zoomLevel);
            scaleTransform.CenterX = EditorCanvas.Width / 2;
            scaleTransform.CenterY = EditorCanvas.Height / 2;
            
            var canvasContainer = this.FindName("CanvasContainer") as FrameworkElement;
            if (canvasContainer != null)
            {
                canvasContainer.RenderTransform = scaleTransform;
            }
            // StatusText는 기본 메시지만 표시 (줌 정보는 제거)
            // StatusText.Text = $"Zoom: {_zoomLevel:F1}x (Wheel: Zoom, Ctrl+Drag: Pan)";
        }
        
        private void ResetZoomAndPan()
        {
            // 초기 상태: 이미지가 창에 맞게 자동으로 줌 아웃되어 전체가 보이도록 설정
            if (_workingBitmap != null)
            {
                // 창 크기에서 사용 가능한 영역 계산 (더 정확한 측정)
                // 실제 창 크기를 사용하고, 여유 마진을 적용
                // 창이 아직 로드되지 않았으면 주 모니터 크기를 기본값으로 사용
                double windowWidth = this.ActualWidth > 0 ? this.ActualWidth : 
                    (System.Windows.Forms.Screen.PrimaryScreen?.WorkingArea.Width ?? 900);
                double windowHeight = this.ActualHeight > 0 ? this.ActualHeight : 
                    (System.Windows.Forms.Screen.PrimaryScreen?.WorkingArea.Height ?? 750);
                
                // 여유 마진: 속성 패널(우측), 도구바(상단), 상태바(하단), 패딩 등
                // 기본 창 크기(900x750)에 맞게 정확한 마진 적용
                // 이미지를 더 크게 보이도록 여유 마진 최소화
                const double MARGIN_RIGHT = 56;  // 속성 패널
                const double MARGIN_TOP = 50;    // 도구바
                const double MARGIN_BOTTOM = 60;  // 상태바
                const double MARGIN_PADDING = 10; // 최소 여유 마진 (이미지를 크게 보이도록)
                
                // 사용 가능한 영역 계산 (여유 마진 적용, 전체 모드는 나중에 별도 처리)
                double availableWidth = windowWidth - MARGIN_RIGHT - MARGIN_PADDING;
                double availableHeight = windowHeight - MARGIN_TOP - MARGIN_BOTTOM - MARGIN_PADDING;
                
                // 최소값 보장 (너무 작아지지 않도록)
                if (availableWidth < 700)
                {
                    availableWidth = 700;
                }
                if (availableHeight < 600)
                {
                    availableHeight = 600;
                }
                
                // 이미지 크기
                double imageWidth = _workingBitmap.Width;
                double imageHeight = _workingBitmap.Height;
                
                if (imageWidth > 0 && imageHeight > 0)
                {
                    // 비율을 유지하면서 창에 꽉 차게 하는 줌 레벨 계산
                    double zoomX = availableWidth / imageWidth;
                    double zoomY = availableHeight / imageHeight;
                    
                    // 이미지가 잘리지 않도록 항상 작은 값 선택 (비율 유지)
                    // 여백은 있지만 이미지 전체가 한 화면에 보이도록 보장
                    double baseZoom = Math.Min(zoomX, zoomY);
                    
                    // 여유 마진 추가 (이미지를 크게 보이도록 최소 여유만 적용)
                    // 영역 모드와 창 모드는 더 크게, 전체 모드는 나중에 별도 처리
                    const double SAFETY_MARGIN = 0.95; // 5% 여유 (이미지를 크게 보이도록 최소 여유)
                    _zoomLevel = baseZoom * SAFETY_MARGIN;
                    
                    // 이미지가 창보다 작으면 1.0을 넘지 않도록 (줌 아웃만 허용)
                    _zoomLevel = Math.Min(1.0, _zoomLevel);
                    
                    // 최소 줌 제한: 5% (캡처본 전체 윤곽은 볼 수 있어야 함)
                    _zoomLevel = Math.Max(Constants.MIN_ZOOM, _zoomLevel);
                    
                    // 초기 줌 레벨 저장 (최대 줌 아웃 상태 - 기본값)
                    _initialZoomLevel = _zoomLevel;
                    
                    // 디버그: 스케일링된 이미지 크기 확인
                    double scaledWidth = imageWidth * _zoomLevel;
                    double scaledHeight = imageHeight * _zoomLevel;
                    bool fitsInWidth = scaledWidth <= availableWidth;
                    bool fitsInHeight = scaledHeight <= availableHeight;
                    
                    System.Diagnostics.Debug.WriteLine($"🔍 ResetZoomAndPan: Window={windowWidth}x{windowHeight}, Image={imageWidth}x{imageHeight}, Available={availableWidth}x{availableHeight}");
                    System.Diagnostics.Debug.WriteLine($"🔍 BaseZoom={baseZoom:F4}, FinalZoom={_zoomLevel:F4} (SafetyMargin={SAFETY_MARGIN})");
                    System.Diagnostics.Debug.WriteLine($"🔍 Scaled size: {scaledWidth:F0}x{scaledHeight:F0}, Fits: W={fitsInWidth} H={fitsInHeight}");
                }
                else
                {
                    _zoomLevel = 1.0;
                    _initialZoomLevel = 1.0;
                }
            }
            else
            {
                _zoomLevel = 1.0;
                _initialZoomLevel = 1.0;
            }
            
            _panOffset = new Point(0, 0);
            _zoomCenter = new Point(0, 0);
            
            // 초기 줌 레벨 계산 후 캔버스 크기 업데이트
            UpdateCanvasSize();
            
            ApplyZoomAndPan();
            
            // ✅ 기본값: 좌측 상단에 붙이기, 작은 이미지일 때만 여백 추가
            this.Dispatcher.BeginInvoke(new Action(() =>
            {
                var scrollViewer = this.FindName("ImageScrollViewer") as ScrollViewer;
                if (scrollViewer != null && _workingBitmap != null)
                {
                    // ✅ ScrollViewer 내용 정렬을 좌측 상단으로 설정
                    scrollViewer.HorizontalContentAlignment = HorizontalAlignment.Left;
                    scrollViewer.VerticalContentAlignment = VerticalAlignment.Top;
                    
                    double availableWidth = Math.Max(this.ActualWidth - 56 - 20, 824);
                    double availableHeight = Math.Max(this.ActualHeight - 110 - 20, 620);
                    if (availableWidth <= 824 || availableHeight <= 620)
                    {
                        availableWidth = 824;
                        availableHeight = 620;
                    }
                    
                    // ScrollViewer의 실제 뷰포트 크기 사용
                    double viewportWidth = scrollViewer.ViewportWidth > 0 ? scrollViewer.ViewportWidth : availableWidth;
                    double viewportHeight = scrollViewer.ViewportHeight > 0 ? scrollViewer.ViewportHeight : availableHeight;
                    
                    // ✅ _workingBitmap의 실제 크기 사용 (EditorCanvas 크기 확인)
                    double scaledWidth = _workingBitmap.Width * _zoomLevel;
                    double scaledHeight = _workingBitmap.Height * _zoomLevel;
                    
                    // EditorCanvas의 실제 크기 확인 (레이아웃 업데이트 후)
                    EditorCanvas.UpdateLayout();
                    if (EditorCanvas.ActualWidth > 0 && EditorCanvas.ActualHeight > 0)
                    {
                        scaledWidth = EditorCanvas.ActualWidth;
                        scaledHeight = EditorCanvas.ActualHeight;
                    }
                    else
                    {
                        // EditorCanvas 크기가 없으면 CanvasContainer 확인
                        var canvasContainerCheck = this.FindName("CanvasContainer") as Grid;
                        if (canvasContainerCheck != null)
                        {
                            canvasContainerCheck.UpdateLayout();
                            if (canvasContainerCheck.ActualWidth > 0 && canvasContainerCheck.ActualHeight > 0)
                            {
                                scaledWidth = canvasContainerCheck.ActualWidth;
                                scaledHeight = canvasContainerCheck.ActualHeight;
                            }
                        }
                    }
                    
                    // ✅ 작은 이미지일 때 여백 추가 (최소 20px 여백)
                    const double MIN_MARGIN = 20;
                    var canvasContainer = this.FindName("CanvasContainer") as Grid;
                    if (canvasContainer != null)
                    {
                        if (scaledWidth < viewportWidth - MIN_MARGIN * 2)
                        {
                            // 작은 이미지: 좌측 상단에 붙이되 여백 추가
                            canvasContainer.Margin = new Thickness(MIN_MARGIN, MIN_MARGIN, 0, 0);
                        }
                        else
                        {
                            // 큰 이미지: 여백 없이 좌측 상단에 붙이기
                            canvasContainer.Margin = new Thickness(0);
                        }
                        canvasContainer.HorizontalAlignment = HorizontalAlignment.Left;
                        canvasContainer.VerticalAlignment = VerticalAlignment.Top;
                        canvasContainer.UpdateLayout();
                    }
                    
                    // ✅ 항상 좌측 상단부터 시작 (스크롤 위치 0, 0)
                    scrollViewer.ScrollToHorizontalOffset(0);
                    scrollViewer.ScrollToVerticalOffset(0);
                    
                    System.Diagnostics.Debug.WriteLine($"📍 ResetZoomAndPan: WorkingBitmap={_workingBitmap.Width}x{_workingBitmap.Height}, Zoom={_zoomLevel:F4}, Viewport: {viewportWidth}x{viewportHeight}, Scaled: {scaledWidth}x{scaledHeight}, Position: Left-Top");
                    FileLogger.Log($"📍 ResetZoomAndPan: WorkingBitmap={_workingBitmap.Width}x{_workingBitmap.Height}, Zoom={_zoomLevel:F4}, Viewport: {viewportWidth}x{viewportHeight}, Scaled: {scaledWidth}x{scaledHeight}, Position: Left-Top (small image margin: {scaledWidth < viewportWidth - MIN_MARGIN * 2})");
                }
            }), System.Windows.Threading.DispatcherPriority.Loaded);
        }
        
        private void ApplyZoomAndPan()
        {
            try
            {
                // 줌 레벨 안전성 검사
                if (_zoomLevel < Constants.MIN_ZOOM || _zoomLevel > Constants.MAX_ZOOM)
                {
                    _zoomLevel = Math.Max(Constants.MIN_ZOOM, Math.Min(Constants.MAX_ZOOM, _zoomLevel));
                }
                
                // 줌 레벨이 정확히 초기 줌 레벨일 때만 팬 오프셋을 원점으로 리셋
                // 초기 줌 레벨보다 작을 때는 커서 중심 줌이 유지되도록 팬 오프셋을 보존
                if (_zoomLevel == _initialZoomLevel)
                {
                    // 초기 상태: 여백 없이 이미지가 EditorCanvas 전체를 채우도록 설정
                    if (_workingBitmap != null)
                    {
                        // EditorCanvas 크기 (사용 가능한 영역 - ResetZoomAndPan과 동일한 계산 방식 사용)
                        double windowWidth = this.ActualWidth > 0 ? this.ActualWidth : 900;
                        double windowHeight = this.ActualHeight > 0 ? this.ActualHeight : 750;
                        
                        // 여유 마진: 속성 패널(우측), 도구바(상단), 상태바(하단), 패딩 등
                        const double MARGIN_RIGHT = 56;  // 속성 패널
                        const double MARGIN_TOP = 50;    // 도구바
                        const double MARGIN_BOTTOM = 60;  // 상태바
                        const double MARGIN_PADDING = 20; // 추가 여유 마진
                        
                        // 사용 가능한 영역 계산 (여유 마진 적용)
                        double availableWidth = Math.Max(windowWidth - MARGIN_RIGHT - MARGIN_PADDING, 824);
                        double availableHeight = Math.Max(windowHeight - MARGIN_TOP - MARGIN_BOTTOM - MARGIN_PADDING, 620);
                        if (availableWidth <= 824 || availableHeight <= 620)
                        {
                            availableWidth = 824;
                            availableHeight = 620;
                        }
                        // 이미지 크기
                        double imageWidth = _workingBitmap.Width;
                        double imageHeight = _workingBitmap.Height;
                        // 줌된 이미지 크기
                        double zoomedWidth = imageWidth * _zoomLevel;
                        double zoomedHeight = imageHeight * _zoomLevel;
                        
                        // 이미지가 EditorCanvas를 완전히 채우도록 팬 오프셋 조정
                        // 이미지를 EditorCanvas의 왼쪽 상단(0,0)에 맞춤
                        _panOffset = new Point(0, 0);
                        // 줌 중심점은 이미지의 왼쪽 상단 (0,0)
                        _zoomCenter = new Point(0, 0);
                    }
                    else
                    {
                        _panOffset = new Point(0, 0);
                        _zoomCenter = new Point(0, 0);
                    }
                }
                
                // 줌 중심점 유효성 검사
                if (double.IsNaN(_zoomCenter.X) || double.IsNaN(_zoomCenter.Y) || 
                    double.IsInfinity(_zoomCenter.X) || double.IsInfinity(_zoomCenter.Y))
                {
                    _zoomCenter = new Point(0, 0);
                }
                
                // 팬 오프셋 유효성 검사
                if (double.IsNaN(_panOffset.X) || double.IsNaN(_panOffset.Y) || 
                    double.IsInfinity(_panOffset.X) || double.IsInfinity(_panOffset.Y))
                {
                    _panOffset = new Point(0, 0);
                }
                
                // 팬 오프셋 제한 적용 (이미지가 너무 멀리 이동하지 않도록)
                if (_workingBitmap != null)
                {
                    // 창 크기에서 사용 가능한 영역 계산
                    double availableWidth = Math.Max(this.ActualWidth - 56 - 20, 824); // 속성 패널 56px + 패딩 20px 제외
                    double availableHeight = Math.Max(this.ActualHeight - 110 - 20, 620); // 도구바/상태바 110px + 패딩 20px 제외
                    
                    // 창이 아직 로드되지 않았으면 기본값 사용
                    if (availableWidth <= 824 || availableHeight <= 620)
                    {
                        availableWidth = 824;
                        availableHeight = 620;
                    }
                    
                    // 이미지 크기
                    double imageWidth = _workingBitmap.Width;
                    double imageHeight = _workingBitmap.Height;
                    
                    if (imageWidth > 0 && imageHeight > 0)
                    {
                        // 줌된 이미지 크기
                        double zoomedWidth = imageWidth * _zoomLevel;
                        double zoomedHeight = imageHeight * _zoomLevel;
                        
                        // 팬 오프셋 제한: 이미지가 화면 밖으로 너무 많이 나가지 않도록
                        // 매우 큰 이미지 처리를 위한 값 제한 추가
                        const double MAX_PAN_OFFSET = 5000000.0; // Transform 정밀도 문제 방지
                        
                        // 이미지가 화면보다 큰 경우에만 팬 제한 적용 (줌 인 상태에서만)
                        if (_zoomLevel > _initialZoomLevel && zoomedWidth > availableWidth)
                        {
                            // 좌우 여백 제한: 이미지 전체를 볼 수 있도록 충분히 큰 범위 허용
                            // 이미지가 화면 밖으로 나갈 수 있는 범위를 이미지 크기만큼 허용
                            double excessWidth = zoomedWidth - availableWidth;
                            double maxPanX = Math.Min(excessWidth * 0.5 + availableWidth * 0.5, MAX_PAN_OFFSET);
                            double minPanX = -Math.Min(excessWidth * 0.5 + availableWidth * 0.5, MAX_PAN_OFFSET);
                            _panOffset.X = Math.Max(minPanX, Math.Min(maxPanX, _panOffset.X));
                        }
                        else if (_zoomLevel > _initialZoomLevel)
                        {
                            // 이미지가 화면보다 작으면 팬 제한 없음 (이미지가 화면 내에 있으므로)
                            // 단, 너무 멀리 이동하지 않도록 최대 100px로 제한
                            _panOffset.X = Math.Max(-100, Math.Min(100, _panOffset.X));
                        }
                        // 초기 상태에서는 팬 오프셋이 이미 0으로 설정되어 있음
                        
                        if (_zoomLevel > _initialZoomLevel && zoomedHeight > availableHeight)
                        {
                            // 상하 여백 제한: 이미지 전체를 볼 수 있도록 충분히 큰 범위 허용
                            double excessHeight = zoomedHeight - availableHeight;
                            double maxPanY = Math.Min(excessHeight * 0.5 + availableHeight * 0.5, MAX_PAN_OFFSET);
                            double minPanY = -Math.Min(excessHeight * 0.5 + availableHeight * 0.5, MAX_PAN_OFFSET);
                            _panOffset.Y = Math.Max(minPanY, Math.Min(maxPanY, _panOffset.Y));
                        }
                        else if (_zoomLevel > _initialZoomLevel)
                        {
                            // 이미지가 화면보다 작으면 팬 제한 없음 (이미지가 화면 내에 있으므로)
                            // 단, 너무 멀리 이동하지 않도록 최대 100px로 제한
                            _panOffset.Y = Math.Max(-100, Math.Min(100, _panOffset.Y));
                        }
                        // 초기 상태에서는 팬 오프셋이 이미 0으로 설정되어 있음
                    }
                }
                
                // 저장된 줌 중심점과 팬 오프셋을 사용하여 변환 적용
                // TransformGroup을 사용해서 ScaleTransform과 TranslateTransform 조합
                
                // 매우 큰 이미지 처리를 위한 값 제한 (WPF Transform 정밀도 문제 방지)
                // Transform 값은 일반적으로 ±10,000,000 범위 내에서 동작해야 함
                const double MAX_TRANSFORM_VALUE = 10000000.0;
                const double MIN_TRANSFORM_VALUE = -10000000.0;
                
                // 줌 중심점 값 제한
                double zoomCenterX = Math.Max(MIN_TRANSFORM_VALUE, Math.Min(MAX_TRANSFORM_VALUE, _zoomCenter.X));
                double zoomCenterY = Math.Max(MIN_TRANSFORM_VALUE, Math.Min(MAX_TRANSFORM_VALUE, _zoomCenter.Y));
                
                // 팬 오프셋 값 제한
                double panOffsetX = Math.Max(MIN_TRANSFORM_VALUE, Math.Min(MAX_TRANSFORM_VALUE, _panOffset.X));
                double panOffsetY = Math.Max(MIN_TRANSFORM_VALUE, Math.Min(MAX_TRANSFORM_VALUE, _panOffset.Y));
                
                // 줌 레벨 값 제한 (너무 큰 줌도 문제)
                // 줌 레벨 범위 제한: 5%~800% (합리적인 범위로 제한)
                double safeZoomLevel = Math.Max(Constants.MIN_ZOOM, Math.Min(Constants.MAX_ZOOM, _zoomLevel));
                
                TransformGroup transformGroup;
                
                // 초기 상태에서는 단순 스케일 Transform만 사용 (여백 없이)
                if (_zoomLevel <= _initialZoomLevel)
                {
                    // 초기 상태: 단순 스케일 Transform만 사용하여 EditorCanvas를 사용 가능한 영역에 맞게 스케일링
                    transformGroup = new TransformGroup();
                    var scaleTransform = new ScaleTransform(safeZoomLevel, safeZoomLevel);
                    transformGroup.Children.Add(scaleTransform);
                }
                else
                {
                    // 줌 인 상태: 기존 Transform 로직 사용 (줌 중심점, 팬 포함)
                    transformGroup = new TransformGroup();
                    
                    // 1. 먼저 줌 중심점을 원점으로 이동 (값 제한 적용)
                    var translateToOrigin = new TranslateTransform(-zoomCenterX, -zoomCenterY);
                    
                    // 2. 원점에서 스케일링 (안전한 줌 레벨 사용)
                    var scaleTransform = new ScaleTransform(safeZoomLevel, safeZoomLevel);
                    
                    // 3. 다시 원래 위치로 이동 (값 제한 적용)
                    var translateBack = new TranslateTransform(zoomCenterX, zoomCenterY);
                    
                    // 4. 팬 오프셋 적용 (값 제한 적용)
                    var panTransform = new TranslateTransform(panOffsetX, panOffsetY);
                
                transformGroup.Children.Add(translateToOrigin);
                transformGroup.Children.Add(scaleTransform);
                transformGroup.Children.Add(translateBack);
                transformGroup.Children.Add(panTransform);
                }
                
                // 초기 상태에서는 EditorCanvas에 Transform 적용하여 Canvas 전체를 스케일링
                // 줌 인 상태에서는 CanvasContainer에 Transform 적용
                if (_zoomLevel <= _initialZoomLevel)
                {
                    // 초기 상태: EditorCanvas에 Transform 적용하여 Canvas 전체를 사용 가능한 영역에 맞게 스케일링
                    // 이미지 전체가 보이도록 왼쪽 상단 기준으로 스케일링 (전체 이미지가 보이도록)
                    // 모든 이미지(큰 이미지 포함)가 전체가 보이도록 보장
                    EditorCanvas.RenderTransformOrigin = new Point(0, 0);
                    
                    EditorCanvas.RenderTransform = transformGroup;
                    // ★★★ 버그 수정 (2025-11-05): MatrixTransform 방식 사용 시 ImageDisplay.RenderTransform을 null로 설정하지 않음
                    // 기존 코드: ImageDisplay.RenderTransform = null;
                    // 문제: 이 코드가 XAML에서 설정한 MatrixTransform(x:Name="ImageMatrixTransform")을 덮어쓰면서
                    //       ScrollViewer_PreviewMouseWheel에서 변경한 Matrix 값이 화면에 반영되지 않았음
                    // 해결: 주석 처리하여 MatrixTransform이 유지되도록 함
                    var canvasContainer = this.FindName("CanvasContainer") as FrameworkElement;
                    if (canvasContainer != null)
                    {
                        canvasContainer.RenderTransform = null;
                        // CanvasContainer를 중앙에 배치하기 위해 CanvasContainer 자체에 정렬 설정 필요
                        // 하지만 Grid 내부에서 정렬은 EditorCanvas에만 적용됨
                    }
                }
                else
                {
                    // 줌 인 상태: CanvasContainer에 Transform 적용
                var canvasContainer = this.FindName("CanvasContainer") as FrameworkElement;
                if (canvasContainer != null)
                {
                    canvasContainer.RenderTransform = transformGroup;
                }
                    EditorCanvas.RenderTransform = null;
                    // ★★★ 버그 수정 (2025-11-05): MatrixTransform 방식 사용 시 ImageDisplay.RenderTransform을 null로 설정하지 않음
                    // 기존 코드: ImageDisplay.RenderTransform = null;
                    // 문제: 이 코드가 XAML에서 설정한 MatrixTransform(x:Name="ImageMatrixTransform")을 덮어쓰면서
                    //       ScrollViewer_PreviewMouseWheel에서 변경한 Matrix 값이 화면에 반영되지 않았음
                    // 해결: 주석 처리하여 MatrixTransform이 유지되도록 함
                }
                
                // 줌 레벨 변경 시 캔버스 크기 업데이트
                UpdateCanvasSize();
                
                // StatusText는 기본 메시지만 표시 (줌 정보는 제거)
                // StatusText.Text = $"Zoom: {_zoomLevel:F1}x (Ctrl+Wheel: Zoom, Wheel Click+Drag: Pan)";
            }
            catch (Exception ex)
            {
                // 줌 적용 실패 시 기본 상태로 복구
                _zoomLevel = 1.0;
                _zoomCenter = new Point(0, 0);
                _panOffset = new Point(0, 0);
                ApplyZoom();
                FileLogger.Log($"Zoom apply failed: {ex.Message}");
            }
        }
        
        private void EditorWindow_Activated(object? sender, EventArgs e)
        {
            // 에디터 창이 활성화되면 메인 창을 흐리게 표시 (Opacity만 사용)
            // Opacity는 MainWindow.OpenEditorWindow에서 이미 0.6으로 설정되지만,
            // 에디터 창이 활성화될 때 다시 한 번 확인하여 적용
            if (_mainWindow != null)
            {
                _mainWindow.Opacity = 0.5;  // 더 흐리게 표시 (에디터에 집중)
                System.Diagnostics.Debug.WriteLine("🔒 MainWindow opacity reduced when EditorWindow activated");
                FileLogger.Log("🔒 MainWindow opacity reduced when EditorWindow activated");
            }
        }
        
        private void EditorWindow_Deactivated(object? sender, EventArgs e)
        {
            // 편집창이 비활성화될 때 (다른 창으로 전환될 때)
            // 에디터 창이 아직 열려있으면 메인 창은 계속 비활성화 상태 유지
            // 에디터 창이 닫히면 OnClosed에서 메인 창 활성화 처리
            // 따라서 여기서는 별도 처리 불필요
        }
        

        
        private void EditorWindow_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (e.NewValue is bool isVisible && isVisible && string.IsNullOrEmpty(_currentTool))
            {
                SetDefaultToolAndColor();
            }
        }
        
        /// <summary>
        /// 색상 팔레트 팝업 닫기
        /// </summary>
        private void CloseColorPickerPopup()
        {
            if (_colorPickerPopup != null && _colorPickerPopup.IsOpen)
            {
                _colorPickerPopup.IsOpen = false;
                _colorPickerPopup = null;
                _currentColorSwatch = null;
            }
        }
        
        /// <summary>
        /// 도형 LostFocus 이벤트 핸들러 (패널 클릭 무시) - 텍스트 편집 모드와 동일한 로직
        /// </summary>
        private void Shape_LostFocus(object sender, RoutedEventArgs e)
        {
            if (sender is System.Windows.Shapes.Shape shape && _activeShape == shape)
            {
                // ✅ LostFocus 이벤트를 지연 처리하여 속성 패널 버튼 클릭인지 확인 (텍스트 편집 모드와 동일)
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    // Dispatcher 지연 처리 중에도 _activeShape가 여전히 같은 shape인지 확인
                    if (_activeShape == shape)
                    {
                        // 1. 포커스가 '어디로' 갔는지 확인
                        var focusedElement = Keyboard.FocusedElement as DependencyObject;
                        bool isPropertiesPanelElement = false;
                        
                        if (focusedElement != null)
                        {
                            // 2. (핵심) 포커스가 '우측 패널' 또는 '색상 팔레트 팝업' 내부인지 확인
                            isPropertiesPanelElement = IsInPanelArea(focusedElement);
                            
                            // 3. 색상 팔레트 팝업 내부인지도 확인
                            if (!isPropertiesPanelElement && _colorPickerPopup != null && _colorPickerPopup.IsOpen)
                            {
                                var popupElement = _colorPickerPopup.Child as FrameworkElement;
                                if (popupElement != null)
                                {
                                    var parent = VisualTreeHelper.GetParent(focusedElement);
                                    while (parent != null)
                                    {
                                        if (parent == popupElement)
                                        {
                                            isPropertiesPanelElement = true;
                                            break;
                                        }
                                        parent = VisualTreeHelper.GetParent(parent);
                                    }
                                }
                            }
                        }
                        
                        // 4. 속성 패널 요소가 아닌 경우에만 활성 해제
                        if (!isPropertiesPanelElement)
                        {
                            System.Diagnostics.Debug.WriteLine("✅ Shape LostFocus: Focus moved away. Deselecting shape.");
                            FileLogger.Log("✅ Shape LostFocus: Focus moved away. Deselecting shape.");
                            _activeShape = null;
                        }
                        else
                        {
                            System.Diagnostics.Debug.WriteLine("✅ Shape LostFocus: Focus moved to panel/popup. NOT deselecting.");
                            FileLogger.Log("✅ Shape LostFocus: Focus moved to panel/popup. NOT deselecting.");
                            // 활성 상태 유지 (_activeShape = null 하지 않음)
                        }
                    }
                }), DispatcherPriority.Loaded);
            }
        }
        
        /// <summary>
        /// 요소가 우측 패널 영역에 있는지 확인
        /// </summary>
        private bool IsInPanelArea(DependencyObject? element)
        {
            if (element == null) return false;
            
            // 우측 패널의 XAML 요소들 찾기 (새로운 패널 이름 사용)
            var penPanel = this.FindName("PenPropertiesPanel") as DependencyObject;
            var textPanel = this.FindName("TextPropertiesPanel") as DependencyObject;
            var shapePanel = this.FindName("ShapePropertiesPanel") as DependencyObject;
            
            // VisualTreeHelper를 사용하여 부모 체인 확인
            var parent = VisualTreeHelper.GetParent(element);
            while (parent != null)
            {
                if (parent == penPanel || parent == textPanel || parent == shapePanel)
                {
                    return true;
                }
                parent = VisualTreeHelper.GetParent(parent);
            }
            
            return false;
        }
        
        private void EditorWindow_KeyDown(object sender, KeyEventArgs e)
        {
            // ✅ ESC 키로 색상 팔레트 팝업 닫기
            if (e.Key == Key.Escape && _colorPickerPopup != null && _colorPickerPopup.IsOpen)
            {
                CloseColorPickerPopup();
                e.Handled = true;
                return;
            }
            
            // Ctrl + Z: Undo
            if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control)
            {
                Undo_Click(sender, e);
                e.Handled = true;
                FileLogger.Log("⌨️ Ctrl+Z pressed - Undo");
            }
            // Ctrl + Y: Redo
            else if (e.Key == Key.Y && Keyboard.Modifiers == ModifierKeys.Control)
            {
                Redo_Click(sender, e);
                e.Handled = true;
                FileLogger.Log("⌨️ Ctrl+Y pressed - Redo");
            }
            // Escape: 텍스트 편집 중이면 종료, 아니면 창 닫기 (편집 상태 확인)
            else if (e.Key == Key.Escape)
            {
                if (_activeTextBox != null)
                {
                    FinishTextEditing();
                    e.Handled = true;
                }
                else if (_hasUnsavedChanges)
                {
                    // 설정에서 확인 대화상자 표시 여부 확인
                    if (SettingsWindow.ConfirmEditorClose)
                    {
                        // 편집된 내용이 있으면 확인 대화상자 표시 (체크박스 포함)
                        var result = ShowConfirmDialogWithCheckbox();
                        
                        // 체크박스가 체크되었으면 설정 업데이트
                        if (result.DontAskAgain)
                        {
                            SettingsWindow.ConfirmEditorClose = false;
                            // 설정을 레지스트리에 저장
                            SaveConfirmEditorCloseSetting(false);
                        }
                        
                        if (result.CloseEditor)
                        {
                            this.Close();
                            e.Handled = true;
                            FileLogger.Log("⌨️ ESC pressed - Closing editor window with unsaved changes");
                        }
                        else
                        {
                            e.Handled = true;
                            FileLogger.Log("⌨️ ESC pressed - User cancelled closing editor window");
                        }
            }
            else
            {
                        // 설정에서 확인 대화상자를 비활성화한 경우 바로 닫기
                        this.Close();
                        e.Handled = true;
                        FileLogger.Log("⌨️ ESC pressed - Closing editor window with unsaved changes (no confirmation)");
                    }
                }
                else
                {
                    // 편집된 내용이 없으면 바로 창 닫기
                    this.Close();
                    e.Handled = true;
                    FileLogger.Log("⌨️ ESC pressed - Closing editor window (no changes)");
                }
            }
        }
        
        /// <summary>
        /// 체크박스가 포함된 확인 대화상자를 표시합니다.
        /// </summary>
        private (bool CloseEditor, bool DontAskAgain) ShowConfirmDialogWithCheckbox()
        {
            var dialog = new Window
            {
                Title = "Unsaved Changes",
                Width = 400,
                Height = 200,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                ResizeMode = ResizeMode.NoResize,
                Topmost = true
            };

            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // 메시지
            var messageText = new TextBlock
            {
                Text = "You have unsaved changes. Close anyway?",
                FontSize = 14,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(20),
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            Grid.SetRow(messageText, 0);

            // 체크박스
            var checkBox = new CheckBox
            {
                Content = "Don't ask again",
                FontSize = 12,
                Margin = new Thickness(20, 0, 20, 0),
                HorizontalAlignment = HorizontalAlignment.Center,
                IsChecked = false
            };
            Grid.SetRow(checkBox, 1);

            // 버튼들
            var buttonPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(20)
            };

            var yesButton = new Button
            {
                Content = "Yes",
                Width = 80,
                Height = 30,
                Margin = new Thickness(0, 0, 10, 0),
                IsDefault = true
            };

            var noButton = new Button
            {
                Content = "No",
                Width = 80,
                Height = 30,
                IsCancel = true
            };

            buttonPanel.Children.Add(yesButton);
            buttonPanel.Children.Add(noButton);
            Grid.SetRow(buttonPanel, 2);

            grid.Children.Add(messageText);
            grid.Children.Add(checkBox);
            grid.Children.Add(buttonPanel);

            dialog.Content = grid;

            bool closeEditor = false;
            bool dontAskAgain = false;

            yesButton.Click += (s, e) =>
            {
                closeEditor = true;
                dontAskAgain = checkBox.IsChecked ?? false;
                dialog.Close();
            };

            noButton.Click += (s, e) =>
            {
                closeEditor = false;
                dontAskAgain = checkBox.IsChecked ?? false;
                dialog.Close();
            };

            dialog.ShowDialog();

            return (closeEditor, dontAskAgain);
        }
        
        /// <summary>
        /// 에디터 닫기 확인 설정을 레지스트리에 저장합니다.
        /// </summary>
        private void SaveConfirmEditorCloseSetting(bool value)
        {
            try
            {
                using (var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Utils.Constants.REGISTRY_KEY))
                {
                    if (key != null)
                    {
                        key.SetValue(Utils.Constants.REGISTRY_VALUE_CONFIRM_EDITOR_CLOSE, value);
                        FileLogger.Log($"💾 Saved ConfirmEditorClose setting: {value}");
                    }
                }
            }
            catch (Exception ex)
            {
                FileLogger.Log($"❌ Failed to save ConfirmEditorClose setting: {ex.Message}");
            }
        }
        
        /// <summary>
        /// 펜 그룹 버튼 클릭 이벤트 핸들러 (도구 상태 관리)
        /// </summary>
        private void PenGroup_Click(object sender, RoutedEventArgs e)
        {
            // 첫 클릭: 기본 도구(Pen) 자동 선택
            // 두 번째 클릭: 팝업 열어서 다른 도구 선택 가능
            if (_currentTool == "Pen" || _currentTool == "Highlighter")
            {
                // 이미 펜 그룹 도구를 사용 중이면 팝업 토글
                PenGroupPopup.IsOpen = !PenGroupPopup.IsOpen;
                FileLogger.Log($"🎨 PenGroup clicked - Popup toggled (already using pen group tool)");
            }
            else
            {
                // ✅ 다른 도구를 사용 중이면 기본 도구(Pen) 선택 (도구 상태 관리 통일)
                FinishTextEditing();
                
                // ✅ Inspector Mode 비활성화 (도구 선택 시)
                _isInspectorMode = false;
                _activeElement = null;
                
                // ✅ (A) 모든 버튼의 활성 스타일 제거
                UnhighlightAllTools();
                
                // ✅ (C) _currentTool 변수를 "Pen"으로 업데이트
                _currentTool = "Pen";
                
                // 그룹 버튼 아이콘 업데이트
                UpdateGroupButtonIcons();
                
                // ✅ (B) 방금 클릭한 버튼에만 활성 스타일 적용
                HighlightGroupButton();
                
                UpdatePropertiesPanel();
                
                System.Diagnostics.Debug.WriteLine($"✅ Tool selected: {_currentTool}");
                FileLogger.Log($"🎨 PenGroup clicked - Auto-selected: Pen");
            }
        }
        
        
        /// <summary>
        /// 도구 버튼 클릭 이벤트 핸들러 (모든 도구 버튼이 공유)
        /// </summary>
        private void SelectTool_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button button)
            {
                FinishTextEditing();
                
                string requestedTool = button.Tag?.ToString() ?? "";
                
                if (string.IsNullOrEmpty(requestedTool))
                {
                    System.Diagnostics.Debug.WriteLine("⚠️ SelectTool_Click: Tool name is empty");
                    return;
                }
                
                // ✅ Inspector Mode 비활성화 (도구 선택 시)
                _isInspectorMode = false;
                _activeElement = null;
                
                // ✅ (A) 모든 버튼의 활성 스타일 제거
                UnhighlightAllTools();
                
                // ✅ (C) _currentTool 변수를 방금 클릭한 도구로 업데이트
                _currentTool = requestedTool;
                
                // 텍스트 도구 특별 처리
                if (requestedTool == "Text")
                {
                    // ✅ 텍스트 도구 기본 색상: 흰색 (#FFFFFF) - 업계 표준
                    _currentColor = Colors.White;
                    _currentBrush = new SolidColorBrush(Colors.White);
                    _currentBrush.Opacity = _strokeOpacity; // 투명도 적용
                    // ✅ Fill 색상 스와치 업데이트 (흰색으로 설정)
                    UpdateFillColorSwatch();
                    
                    // ✅ 텍스트 Stroke (테두리) 기본값: 검은색 (#000000) - 업계 표준
                    _textStrokeColor = Colors.Black;
                    _textStrokeBrush = new SolidColorBrush(Colors.Black);
                    var textStrokeSwatch = this.FindName("TextStrokeColorSwatch") as Button;
                    if (textStrokeSwatch != null)
                    {
                        if (textStrokeSwatch.Background is SolidColorBrush swatchBrush)
                        {
                            swatchBrush.Color = Colors.Black; // 검은색 (#000000)
                            swatchBrush.Opacity = 1.0;
                        }
                        else
                        {
                            textStrokeSwatch.Background = new SolidColorBrush(Colors.Black);
                        }
                    }
                    
                    // ✅ 텍스트 기본 크기: 20px (16~24px 범위의 표준값)
                    _fontSize = 20;
                    if (FontSizeSlider != null)
                    {
                        FontSizeSlider.Value = _fontSize;
                    }
                    if (FontSizeTextBox != null)
                    {
                        FontSizeTextBox.Text = $"{(int)_fontSize}";
                    }
                    
                    // ✅ 폰트 패밀리 콤보박스 초기화
                    InitializeFontFamilyComboBox();
                    
                    // ✅ 폰트 스타일 콤보박스 기본값 설정
                    if (FontStyleComboBox != null)
                    {
                        FontStyleComboBox.SelectedIndex = 0; // Regular
                    }
                }
                
                // ✅ 도형 도구 특별 처리
                if (requestedTool == "Rectangle")
                {
                    // ✅ 도형 기본값: 빨간색 테두리 (#FF0000), 3px 두께, 투명 채우기
                    _currentColor = Color.FromRgb(255, 0, 0); // 빨간색 (#FF0000)
                    _currentBrush = new SolidColorBrush(_currentColor);
                    _strokeWidth = 3; // ✅ 도형 기본 두께: 3px (표준)
                    _currentFillBrush = Brushes.Transparent; // ✅ 채우기: 투명 (기본값)
                    _fillOpacity = 0.0;
                    
                    // ✅ Stroke 색상 스와치 업데이트
                    UpdateStrokeColorSwatch();
                    
                    // ✅ Fill 색상 스와치 업데이트
                    UpdateFillColorSwatch();
                    
                    // ✅ 두께 슬라이더 업데이트
                    var shapeWidthSlider = this.FindName("ShapeStrokeWidthSlider") as Slider;
                    var shapeWidthTextBox = this.FindName("ShapeStrokeWidthTextBox") as TextBox;
                    if (shapeWidthSlider != null)
                    {
                        shapeWidthSlider.Value = _strokeWidth;
                    }
                    if (shapeWidthTextBox != null)
                    {
                        shapeWidthTextBox.Text = $"{(int)_strokeWidth}";
                    }
                }
                
                // 팝업 모두 닫기
                if (PenGroupPopup != null) PenGroupPopup.IsOpen = false;
                
                // 그룹 버튼 아이콘 업데이트
                UpdateGroupButtonIcons();
                
                // ✅ (B) 방금 클릭한 버튼에만 활성 스타일 적용
                HighlightGroupButton();
                
                if (CurrentToolText != null)
                    CurrentToolText.Text = $"Selected tool: {GetToolName(_currentTool)}";
                if (StatusText != null)
                    StatusText.Text = $"Use {GetToolName(_currentTool)} tool to draw";
                
                UpdatePropertiesPanel();
                
                System.Diagnostics.Debug.WriteLine($"✅ Tool selected: {_currentTool}");
                FileLogger.Log($"✅ Tool selected: {_currentTool}");
            }
        }
        
        private void UpdateGroupButtonIcons()
        {
            // 펜 그룹 아이콘 업데이트
            if (PenGroupIcon != null)
            {
                switch (_currentTool)
                {
                    case "Pen":
                        PenGroupIcon.Text = "✒";
                        break;
                    case "Highlighter":
                        PenGroupIcon.Text = "🖊";
                    break;
                }
            }
            
        }
        
        /// <summary>
        /// 현재 선택된 도구에 해당하는 버튼만 하이라이트 (하나의 도구만 활성화)
        /// </summary>
        private void HighlightGroupButton()
        {
            // ✅ (A) 모든 버튼의 활성 스타일 제거
            UnhighlightAllTools();
            
            // ✅ (B) 현재 도구에 해당하는 버튼만 활성 스타일 적용
            Button? groupButton = null;
            
            switch (_currentTool)
            {
                case "Pen":
                case "Highlighter":
                    groupButton = PenGroupButton;
                    break;
                case "Text":
                    groupButton = TextToolButton;
                    break;
                case "Rectangle":
                    groupButton = RectangleToolButton;
                    break;
                case "Mosaic":
                    groupButton = MosaicToolButton;
                    break;
                case "Blur":
                    groupButton = BlurToolButton;
                    break;
                case "Crop":
                    groupButton = CropToolButton;
                    break;
                case "Eraser":
                    groupButton = EraserToolButton;
                    break;
            }
            
            if (groupButton != null)
            {
                // ✅ 활성 스타일: 파란색 배경 + 파란색 테두리
                groupButton.Background = new SolidColorBrush(Color.FromRgb(227, 242, 253));
                groupButton.BorderBrush = new SolidColorBrush(Color.FromRgb(59, 130, 246));
                groupButton.BorderThickness = new Thickness(3);
                System.Diagnostics.Debug.WriteLine($"✅ Highlighted tool button: {_currentTool}");
                FileLogger.Log($"✅ Highlighted tool button: {_currentTool}");
            }
        }
        
        /// <summary>
        /// 모든 도구 버튼의 하이라이트 제거 (하나의 도구만 활성화되도록)
        /// </summary>
        private void UnhighlightAllTools()
        {
            System.Diagnostics.Debug.WriteLine("🎨 UnhighlightAllTools called");
            
            // ✅ 모든 도구 버튼을 배열에 포함 (RectangleToolButton 추가)
            var tools = new[] { PenGroupButton, TextToolButton, RectangleToolButton,
                              MosaicToolButton, BlurToolButton, CropToolButton, EraserToolButton };
            
            foreach (var tool in tools)
            {
                if (tool == null)
                {
                    System.Diagnostics.Debug.WriteLine($"❌ Tool button is null");
                    continue;
                }
                
                // ✅ 모든 버튼의 활성 스타일 제거 (기본 스타일로 복원)
                tool.Background = Brushes.White;
                tool.BorderBrush = new SolidColorBrush(Color.FromRgb(224, 224, 224));
                tool.BorderThickness = new Thickness(2);
            }
            
            System.Diagnostics.Debug.WriteLine("🎨 UnhighlightAllTools completed");
        }
        
        private void UpdatePropertiesPanel()
        {
            // ✅ 모든 패널 숨기기
            var penPanel = this.FindName("PenPropertiesPanel") as StackPanel;
            var textPanel = this.FindName("TextPropertiesPanel") as StackPanel;
            var shapePanel = this.FindName("ShapePropertiesPanel") as StackPanel;
            
            if (penPanel != null) penPanel.Visibility = Visibility.Collapsed;
            if (textPanel != null) textPanel.Visibility = Visibility.Collapsed;
            if (shapePanel != null) shapePanel.Visibility = Visibility.Collapsed;
            if (EmptyPropertiesMessage != null) EmptyPropertiesMessage.Visibility = Visibility.Visible;
            
            // ✅ Inspector Mode: 객체 선택 시 해당 객체 타입에 맞는 패널 표시
            if (_isInspectorMode && _activeElement != null)
            {
                if (EmptyPropertiesMessage != null) EmptyPropertiesMessage.Visibility = Visibility.Collapsed;
                
                // 객체 타입에 따라 패널 표시
                if (_activeElement is System.Windows.Shapes.Rectangle)
                {
                    // 도형 선택: ShapePropertiesPanel 표시
                    if (shapePanel != null) shapePanel.Visibility = Visibility.Visible;
                    // ✅ 현재 속성 읽어서 표시
                    LoadShapeProperties(_activeElement as System.Windows.Shapes.Rectangle);
                }
                else if (_activeElement is Border && _selectedTextBorder != null)
                {
                    // 텍스트 선택: TextPropertiesPanel 표시
                    if (textPanel != null) textPanel.Visibility = Visibility.Visible;
                    // ✅ 현재 속성 읽어서 표시
                    LoadTextProperties(_selectedTextBorder);
                }
                // 다른 객체 타입은 필요시 추가
                
                return; // Inspector Mode에서는 도구 모드 로직 스킵
            }
            
            // ✅ Tool Mode: 도구 선택 시 해당 도구에 맞는 패널 표시
            if (string.IsNullOrEmpty(_currentTool))
            {
                return;
            }
            
            // 빈 메시지 숨기기
            if (EmptyPropertiesMessage != null) EmptyPropertiesMessage.Visibility = Visibility.Collapsed;
            
            // 도구에 따라 필요한 패널 표시
            switch (_currentTool)
            {
                case "Pen":
                case "Highlighter":
                case "Eraser":
                    // 그리기 도구: PenPropertiesPanel 표시
                    if (penPanel != null) penPanel.Visibility = Visibility.Visible;
                    break;
                    
                case "Text":
                    // 텍스트 도구: TextPropertiesPanel 표시
                    if (textPanel != null) textPanel.Visibility = Visibility.Visible;
                    break;
                    
                case "Rectangle":
                    // 도형 도구: ShapePropertiesPanel 표시 (새로 그릴 때)
                    if (shapePanel != null) shapePanel.Visibility = Visibility.Visible;
                    break;
                    
                case "Mosaic":
                case "Blur":
                case "Crop":
                    // 이 도구들은 현재 속성 패널 없음
                    break;
            }
        }
        
        /// <summary>
        /// 도형 객체의 현재 속성을 패널에 로드 (Inspector Mode)
        /// </summary>
        private void LoadShapeProperties(System.Windows.Shapes.Rectangle? rectangle)
        {
            if (rectangle == null) return;
            
            try
            {
                // Stroke 색상 읽기
                if (rectangle.Stroke is SolidColorBrush strokeBrush)
                {
                    var shapeStrokeSwatch = this.FindName("ShapeStrokeColorSwatch") as Button;
                    if (shapeStrokeSwatch != null && shapeStrokeSwatch.Background is SolidColorBrush swatchBrush)
                    {
                        swatchBrush.Color = strokeBrush.Color;
                    }
                }
                
                // Fill 색상 읽기
                if (rectangle.Fill is SolidColorBrush fillBrush)
                {
                    _currentFillBrush = fillBrush;
                    UpdateFillColorSwatch();
                }
                else if (rectangle.Fill == Brushes.Transparent || rectangle.Fill == null)
                {
                    _currentFillBrush = Brushes.Transparent;
                    UpdateFillColorSwatch();
                }
                
                // Stroke 두께 읽기
                if (rectangle.StrokeThickness > 0)
                {
                    var shapeWidthSlider = this.FindName("ShapeStrokeWidthSlider") as Slider;
                    var shapeWidthTextBox = this.FindName("ShapeStrokeWidthTextBox") as TextBox;
                    if (shapeWidthSlider != null)
                    {
                        shapeWidthSlider.Value = rectangle.StrokeThickness;
                    }
                    if (shapeWidthTextBox != null)
                    {
                        shapeWidthTextBox.Text = ((int)rectangle.StrokeThickness).ToString();
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ LoadShapeProperties failed: {ex.Message}");
                FileLogger.Log($"❌ LoadShapeProperties failed: {ex.Message}");
            }
        }
        
        /// <summary>
        /// 텍스트 객체의 현재 속성을 패널에 로드 (Inspector Mode)
        /// </summary>
        private void LoadTextProperties(Border? textBorder)
        {
            if (textBorder == null) return;
            
            try
            {
                // 텍스트 박스 찾기
                var textBox = textBorder.Child as TextBox;
                if (textBox == null) return;
                
                // 글자색 (Foreground) 읽기
                if (textBox.Foreground is SolidColorBrush foregroundBrush)
                {
                    // TextFillColorSwatch 업데이트
                    var textFillSwatch = this.FindName("TextFillColorSwatch") as Button;
                    if (textFillSwatch != null)
                    {
                        var fillBrush = FindVisualChild<Border>(textFillSwatch, "TextFillColorSwatchBrush");
                        if (fillBrush != null && fillBrush.Background is SolidColorBrush brush)
                        {
                            brush.Color = foregroundBrush.Color;
                        }
                    }
                }
                
                // 테두리색 (BorderBrush) 읽기
                if (textBorder.BorderBrush is SolidColorBrush borderBrush)
                {
                    var textStrokeSwatch = this.FindName("TextStrokeColorSwatch") as Button;
                    if (textStrokeSwatch != null && textStrokeSwatch.Background is SolidColorBrush swatchBrush)
                    {
                        swatchBrush.Color = borderBrush.Color;
                    }
                }
                
                // 폰트 크기 읽기
                if (textBox.FontSize > 0)
                {
                    var fontSizeSlider = this.FindName("FontSizeSlider") as Slider;
                    var fontSizeTextBox = this.FindName("FontSizeTextBox") as TextBox;
                    if (fontSizeSlider != null)
                    {
                        fontSizeSlider.Value = textBox.FontSize;
                    }
                    if (fontSizeTextBox != null)
                    {
                        fontSizeTextBox.Text = ((int)textBox.FontSize).ToString();
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ LoadTextProperties failed: {ex.Message}");
                FileLogger.Log($"❌ LoadTextProperties failed: {ex.Message}");
            }
        }
        
        private string GetToolName(string tool)
        {
            return tool switch
            {
                "Pen" => "Pen",
                "Highlighter" => "Highlighter",
                "Line" => "Line",
                "Arrow" => "Arrow",
                "DoubleArrow" => "Double Arrow",
                "Rectangle" => "Rectangle",
                "Ellipse" => "Circle",
                "Triangle" => "Triangle",
                "Text" => "Text",
                "Mosaic" => "Mosaic",
                "Blur" => "Blur",
                "Crop" => "Crop",
                "Eraser" => "Eraser",
                _ => "None"
            };
        }
        
        
        
        private void EditorCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            FileLogger.Log($"🎨 MouseLeftButtonDown - Current tool: '{_currentTool}', Zoom: {_zoomLevel}, Ctrl: {Keyboard.Modifiers.HasFlag(ModifierKeys.Control)}");
            
            // ✅ 색상 팔레트 팝업 외부 클릭 시 닫기
            if (_colorPickerPopup != null && _colorPickerPopup.IsOpen)
            {
                // 클릭한 요소가 팝업 내부인지 확인
                var hitElement = e.OriginalSource as DependencyObject;
                bool isInsidePopup = false;
                if (hitElement != null)
                {
                    var popupElement = _colorPickerPopup.Child as FrameworkElement;
                    if (popupElement != null)
                    {
                        var parent = VisualTreeHelper.GetParent(hitElement);
                        while (parent != null)
                        {
                            if (parent == popupElement)
                            {
                                isInsidePopup = true;
                                break;
                            }
                            parent = VisualTreeHelper.GetParent(parent);
                        }
                    }
                }
                
                // 팝업 외부 클릭이면 닫기
                if (!isInsidePopup)
                {
                    CloseColorPickerPopup();
                }
            }
            
            // ✅ Rectangle 외부 클릭 시 Adorner 제거 + 이동 모드 종료
            // 단, 우측 패널 클릭은 제외 (Fill 적용을 위해 활성 도형 유지)
            if (e.OriginalSource is not System.Windows.Shapes.Rectangle && 
                e.OriginalSource is not System.Windows.Controls.Primitives.Thumb)
            {
                // 우측 패널 클릭인지 확인
                var hitElement = e.OriginalSource as DependencyObject;
                bool isPanelClick = IsInPanelArea(hitElement);
                
                if (!isPanelClick)
                {
                    // 패널 외부 클릭: 활성 도형 해제
                    if (_selectedRectangle != null)
                    {
                        RemoveRectangleAdorner();
                        _selectedRectangle = null;
                    }
                    if (_isMovingRectangle)
                    {
                        _isMovingRectangle = false;
                        if (_selectedRectangle != null)
                        {
                            _selectedRectangle.ReleaseMouseCapture();
                        }
                    }
                    // ✅ 활성 도형도 해제
                    _activeShape = null;
                    
                    // ✅ Inspector Mode 비활성화 (외부 클릭 시)
                    _isInspectorMode = false;
                    _activeElement = null;
                    UpdatePropertiesPanel(); // 패널 업데이트
                }
            }
            
            // 텍스트 입력 중일 때 빈 곳 클릭하면 텍스트 완성 (Enter와 동일)
            if (_activeTextBox != null)
            {
                // 아이콘 제거
                var iconsToRemove = EditorCanvas.Children.OfType<TextBlock>()
                    .Where(tb => tb.Tag == _activeTextBox || (tb.Tag?.ToString() == "DeleteButton_" + _activeTextBox.GetHashCode()))
                    .ToList();
                foreach (var icon in iconsToRemove)
                {
                    EditorCanvas.Children.Remove(icon);
                }
                
                FinishTextEditing();
                e.Handled = true;
                return;
            }
            
            // Ctrl + 드래그: 팬(이동) 기능 (줌 상태에서만 작동)
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control) && _zoomLevel > _initialZoomLevel)
            {
                FileLogger.Log("🎨 Starting pan mode (Ctrl pressed, zoom > 1.0)");
                _isPanning = true;
                _lastPanPosition = e.GetPosition(EditorCanvas);
                EditorCanvas.CaptureMouse();
                EditorCanvas.Cursor = Cursors.Hand;
                e.Handled = true;
                return;
            }
            
            // 편집 도구 기능
            if (string.IsNullOrEmpty(_currentTool))
            {
                FileLogger.Log("❌ No tool selected, ignoring mouse click");
                    return;
            }
            
            FileLogger.Log($"✅ Using tool: {_currentTool}");
            
            // 텍스트 도구도 드래그 방식으로 변경
            if (_currentTool == "Text")
            {
                FinishTextEditing();
            }
            
            _isDrawing = true;
            
            // ★★★★★★★★★★★★★★★★★★★★★★★
            // ★ 화면 좌표를 원본 이미지 좌표로 변환 (줌/팬 보정) ★
            // ★★★★★★★★★★★★★★★★★★★★★★★
            Point screenPoint = e.GetPosition(EditorCanvas);
            Point imagePoint = GetImagePoint(screenPoint);
            _startPoint = ClampToCanvas(imagePoint); // 원본 이미지 좌표로 클램핑
            _endPoint = _startPoint;
            EditorCanvas.CaptureMouse();
            FileLogger.Log($"🎨 Drawing started at screen ({screenPoint.X:F1}, {screenPoint.Y:F1}) -> image ({_startPoint.X:F1}, {_startPoint.Y:F1})");
            
            // 블러/모자이크/자르기는 비트맵도 함께 저장
            if (_currentTool == "Mosaic" || _currentTool == "Blur" || _currentTool == "Crop")
            {
                SaveStateWithBitmap();
            }
            else
            {
            SaveState();
            }
            
            // 펜 도구나 하이라이터 도구인 경우 경로 초기화
            if (_currentTool == "Pen" || _currentTool == "Highlighter")
            {
                _penPoints.Clear();
                _penPoints.Add(_startPoint);
                
                // Ctrl 키가 눌려있으면 직선 모드
                bool isStraightLine = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
                
                // ★★★★★★★★★★★★★★★★★★★★★★★
                // ★ UI 요소는 화면 좌표로 표시 (원본 좌표를 화면 좌표로 변환) ★
                // ★★★★★★★★★★★★★★★★★★★★★★★
                Point screenStartPoint = GetScreenPoint(_startPoint);
                
                if (isStraightLine)
                {
                    // 직선 모드: 단순한 Line 사용 (화면 좌표)
                    _currentPenPath = new Line
                    {
                        X1 = screenStartPoint.X,
                        Y1 = screenStartPoint.Y,
                        X2 = screenStartPoint.X,
                        Y2 = screenStartPoint.Y,
                        Stroke = _currentBrush,
                        StrokeThickness = _strokeWidth,
                        StrokeLineJoin = PenLineJoin.Round,
                        StrokeEndLineCap = PenLineCap.Round,
                        StrokeStartLineCap = PenLineCap.Round
                    };
                }
                else
                {
                    // 자유 그리기 모드: Polyline 사용 (화면 좌표)
                    _currentPenPath = new Polyline
                    {
                        Stroke = _currentBrush,
                        StrokeThickness = _strokeWidth,
                        StrokeLineJoin = PenLineJoin.Round,
                        StrokeEndLineCap = PenLineCap.Round,
                        StrokeStartLineCap = PenLineCap.Round
                    };
                }
                
                // 하이라이터인 경우 투명도 적용 (뒤의 글자가 보이도록)
                if (_currentTool == "Highlighter")
                {
                    if (_currentPenPath is Line line)
                    {
                        line.Opacity = 0.5; // 하이라이터는 50% 투명도
                    }
                    else if (_currentPenPath is Polyline polyline)
                    {
                        polyline.Opacity = 0.5; // 하이라이터는 50% 투명도
                    }
                }
                
                EditorCanvas.Children.Add(_currentPenPath);
            }
            
            // 지우개 도구인 경우 경로 초기화
            if (_currentTool == "Eraser")
            {
                _eraserPoints.Clear();
                _eraserPoints.Add(_startPoint);
                
                // 지우개는 Polyline으로 표시 (드래그 경로) - 반투명 흰색
                // UI는 화면 좌표로 표시
                Point screenStartPoint = GetScreenPoint(_startPoint);
                _currentEraserPath = new Polyline
                {
                    Stroke = new SolidColorBrush(Color.FromArgb(100, 255, 255, 255)), // 더 투명한 흰색 (100)
                    StrokeThickness = _strokeWidth * 1.5, // 실제 지우기 범위와 비슷하게 표시
                    StrokeLineJoin = PenLineJoin.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    StrokeStartLineCap = PenLineCap.Round,
                    Points = new PointCollection(new[] { screenStartPoint }) // 화면 좌표로 초기화
                };
                
                EditorCanvas.Children.Add(_currentEraserPath);
                
                // 시작 지점에서 즉시 지우기 시작 (원본 좌표 사용)
                EraseAtPoint(_startPoint);
            }
        }
        
        // 포인트를 원본 이미지 경계 내로 제한하는 함수
        private Point ClampToCanvas(Point point)
        {
            // ✅ 실제 이미지 영역으로 제한 (원본 이미지 크기 기준)
            // 이미 원본 이미지 좌표이므로 _workingBitmap 또는 ImageDisplay.Source 크기로 제한
            double imageWidth = _workingBitmap != null ? _workingBitmap.Width : (ImageDisplay?.Source as BitmapSource)?.PixelWidth ?? EditorCanvas.ActualWidth;
            double imageHeight = _workingBitmap != null ? _workingBitmap.Height : (ImageDisplay?.Source as BitmapSource)?.PixelHeight ?? EditorCanvas.ActualHeight;
            
            double clampedX = Math.Max(0, Math.Min(point.X, imageWidth));
            double clampedY = Math.Max(0, Math.Min(point.Y, imageHeight));
            return new Point(clampedX, clampedY);
        }
        
        /// <summary>
        /// 원본 이미지 좌표를 화면 좌표로 변환합니다 (UI 요소 표시용).
        /// </summary>
        private Point GetScreenPoint(Point imagePoint)
        {
            try
            {
                if (ImageMatrixTransform == null || ImageDisplay?.Source == null)
                {
                    return imagePoint; // 변환 불가 시 원본 반환
                }
                
                var matrix = ImageMatrixTransform.Matrix;
                
                // 원본 이미지 좌표를 화면 좌표로 변환
                return matrix.Transform(imagePoint);
            }
            catch (Exception ex)
            {
                FileLogger.Log($"❌ GetScreenPoint error: {ex.Message}");
                return imagePoint; // 에러 시 원본 반환
            }
        }
        
        /// <summary>
        /// 이미지 영역 내부인지 확인
        /// </summary>
        private bool IsWithinImageBounds(Point point)
        {
            if (_workingBitmap == null) return false;
            return point.X >= 0 && point.X <= _workingBitmap.Width &&
                   point.Y >= 0 && point.Y <= _workingBitmap.Height;
        }
        
        /// <summary>
        /// 요소가 이미지 영역 내부에 완전히 포함되는지 확인
        /// </summary>
        private bool IsElementWithinImageBounds(double left, double top, double width, double height)
        {
            if (_workingBitmap == null) return false;
            return left >= 0 && left + width <= _workingBitmap.Width &&
                   top >= 0 && top + height <= _workingBitmap.Height;
        }
        
        private void EditorCanvas_MouseMove(object sender, MouseEventArgs e)
        {
            // ✅ MatrixTransform 기반 줌/팬: 휠 누른 채 드래그 (자유 팬)
            if (_isMiddleButtonPanning && ImageMatrixTransform != null)
            {
                Point currentPoint = e.GetPosition(EditorCanvas);
                Vector delta = currentPoint - _panStartPoint; // 마우스가 이동한 거리
                _panStartPoint = currentPoint;

                var matrix = ImageMatrixTransform.Matrix;
                matrix.Translate(delta.X, delta.Y); // 이동한 거리만큼 이미지 평행 이동
                ImageMatrixTransform.Matrix = matrix;
                
                // ★★★★★★★★★★★★★★★★★★★
                ConstrainMatrixTranslation(); // ★ 보정 함수 호출
                // ★★★★★★★★★★★★★★★★★★★
                
                e.Handled = true;
                return;
            }
            
            // Ctrl 키를 누르고 있고 줌 상태일 때만 손바닥 커서로 변경
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control) && _zoomLevel > _initialZoomLevel && !_isPanning && !_isDrawing)
            {
                EditorCanvas.Cursor = Cursors.Hand;
            }
            else if (!_isPanning && !_isDrawing && !_isMiddleButtonPanning)
            {
                EditorCanvas.Cursor = Cursors.Arrow;
            }
            
            // 팬 기능 (Ctrl + 드래그) - 부드럽고 빠른 이동 (줌 상태에서만)
            if (_isPanning && _zoomLevel > _initialZoomLevel)
            {
                Point currentPosition = e.GetPosition(EditorCanvas);
                
                // 부드러운 이동을 위해 바로 마우스 이동 거리를 사용 (줌 레벨 보정)
                // 줌이 클수록 더 빠르게 이동하되, 배수는 적당히 유지
                double speedMultiplier = Math.Max(1.0, (_zoomLevel - 1.0) * 0.5 + 1.0);
                
                Point delta = new Point(
                    (currentPosition.X - _lastPanPosition.X) * speedMultiplier,
                    (currentPosition.Y - _lastPanPosition.Y) * speedMultiplier
                );
                
                // 팬 오프셋 업데이트 (부드러운 이동)
                _panOffset.X += delta.X;
                _panOffset.Y += delta.Y;
                
                // 부드러운 이동을 위해 CompositionTarget을 사용하여 프레임 단위로 업데이트
                // 하지만 즉시 업데이트도 필요하므로 직접 Transform 업데이트
                try
                {
                    var canvasContainer = this.FindName("CanvasContainer") as FrameworkElement;
                    if (canvasContainer != null && canvasContainer.RenderTransform is TransformGroup transformGroup && transformGroup.Children.Count >= 4)
                    {
                        // 팬 오프셋 제한 적용 (간단한 체크만)
                        if (_workingBitmap != null)
                        {
                            double availableWidth = Math.Max(this.ActualWidth - 56 - 20, 824);
                            double availableHeight = Math.Max(this.ActualHeight - 110 - 20, 620);
                            double imageWidth = _workingBitmap.Width;
                            double imageHeight = _workingBitmap.Height;
                            
                            if (imageWidth > 0 && imageHeight > 0)
                            {
                                double zoomedWidth = imageWidth * _zoomLevel;
                                double zoomedHeight = imageHeight * _zoomLevel;
                                
                                // 매우 큰 이미지 처리를 위한 값 제한
                                const double MAX_PAN_OFFSET = 5000000.0;
                                
                                if (zoomedWidth > availableWidth)
                                {
                                    double maxPanX = Math.Min((zoomedWidth - availableWidth) * 0.3, MAX_PAN_OFFSET);
                                    _panOffset.X = Math.Max(-maxPanX, Math.Min(maxPanX, _panOffset.X));
                                }
                                else
                                {
                                    _panOffset.X = Math.Max(-100, Math.Min(100, _panOffset.X));
                                }
                                
                                if (zoomedHeight > availableHeight)
                                {
                                    double maxPanY = Math.Min((zoomedHeight - availableHeight) * 0.3, MAX_PAN_OFFSET);
                                    _panOffset.Y = Math.Max(-maxPanY, Math.Min(maxPanY, _panOffset.Y));
                                }
                                else
                                {
                                    _panOffset.Y = Math.Max(-100, Math.Min(100, _panOffset.Y));
                                }
                            }
                        }
                        
                        // Transform만 업데이트 (즉시 렌더링으로 부드러운 이동)
                        // TransformGroup의 마지막 TranslateTransform(팬 Transform)만 업데이트
                        if (transformGroup.Children[transformGroup.Children.Count - 1] is TranslateTransform panTransform)
                        {
                            // 직접 업데이트 (Dispatcher 없이 즉시 적용)
                            panTransform.X = _panOffset.X;
                            panTransform.Y = _panOffset.Y;
                        }
                        else
                        {
                            // TransformGroup이 없으면 전체 업데이트
                ApplyZoomAndPan();
                        }
                    }
                    else
                    {
                        // TransformGroup이 없으면 전체 업데이트
                        ApplyZoomAndPan();
                    }
                }
                catch
                {
                    // 오류 발생 시 전체 업데이트
                    ApplyZoomAndPan();
                }
                
                _lastPanPosition = currentPosition;
                e.Handled = true;
                return;
            }
            else if (_isPanning && _zoomLevel <= _initialZoomLevel)
            {
                // 줌이 초기 줌 레벨(기본값) 이하일 때 팬 모드 종료
                _isPanning = false;
                EditorCanvas.ReleaseMouseCapture();
                EditorCanvas.Cursor = Cursors.Arrow;
                e.Handled = true;
                return;
            }
            
            // 편집 도구 기능
            if (!_isDrawing || string.IsNullOrEmpty(_currentTool))
                return;
            
            // ★★★★★★★★★★★★★★★★★★★★★★★
            // ★ 화면 좌표를 원본 이미지 좌표로 변환 (줌/팬 보정) ★
            // ★★★★★★★★★★★★★★★★★★★★★★★
            Point screenPoint = e.GetPosition(EditorCanvas);
            Point imagePoint = GetImagePoint(screenPoint);
            _endPoint = ClampToCanvas(imagePoint); // 원본 이미지 좌표로 클램핑
            
            // 펜 도구나 하이라이터 도구인 경우 연속된 선 그리기
            if ((_currentTool == "Pen" || _currentTool == "Highlighter") && _currentPenPath != null)
            {
                // Ctrl 키가 눌려있으면 직선 모드
                bool isStraightLine = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
                
                // ★★★★★★★★★★★★★★★★★★★★★★★
                // ★ UI 요소는 화면 좌표로 표시 (원본 좌표를 화면 좌표로 변환) ★
                // ★★★★★★★★★★★★★★★★★★★★★★★
                Point screenEndPoint = GetScreenPoint(_endPoint);
                
                if (isStraightLine && _currentPenPath is Line line)
                {
                    // 직선 모드: 시작점에서 현재 점까지 직선 (화면 좌표)
                    line.X2 = screenEndPoint.X;
                    line.Y2 = screenEndPoint.Y;
                }
                else if (!isStraightLine && _currentPenPath is Polyline polyline)
                {
                    // 자유 그리기 모드: 연속된 점들 추가 (원본 좌표 저장 + 화면 좌표로 UI 표시)
                    _penPoints.Add(_endPoint); // ★★★ 원본 이미지 좌표 저장 (MouseMove에서도 추가) ★★★
                    
                    // 화면 좌표로 변환하여 UI에 표시
                    var screenPoints = new List<Point>();
                    foreach (var point in _penPoints)
                    {
                        screenPoints.Add(GetScreenPoint(point));
                    }
                    polyline.Points = new PointCollection(screenPoints);
                }
                return;
            }
            
            // 지우개 도구인 경우 연속된 경로 그리기 + 실시간 지우기
            if (_currentTool == "Eraser" && _currentEraserPath != null)
            {
                _eraserPoints.Add(_endPoint); // 원본 이미지 좌표 저장
                
                if (_currentEraserPath is Polyline eraserPolyline)
                {
                    // UI는 화면 좌표로 표시
                    var screenEraserPoints = new List<Point>();
                    foreach (var point in _eraserPoints)
                    {
                        screenEraserPoints.Add(GetScreenPoint(point));
                    }
                    eraserPolyline.Points = new PointCollection(screenEraserPoints);
                }
                
                // 마우스가 지나가는 경로를 따라 실시간으로 지우기 (원본 좌표 사용)
                EraseAtPoint(_endPoint);
                
                return;
            }
            
            if (_currentShape != null)
            {
                EditorCanvas.Children.Remove(_currentShape);
            }
            
            _currentShape = CreateShape();
            if (_currentShape != null)
            {
                EditorCanvas.Children.Add(_currentShape);
            }
        }
        
        private void EditorCanvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            FileLogger.Log($"🎨 [MouseUp] 이벤트 발생 - Tool: {_currentTool}, _isDrawing: {_isDrawing}, _isPanning: {_isPanning}");
            
            // 팬 기능 종료
            if (_isPanning)
            {
                _isPanning = false;
                EditorCanvas.ReleaseMouseCapture();
                // Ctrl 키가 아직 눌려있으면 손바닥 커서 유지, 아니면 화살표로
                EditorCanvas.Cursor = Keyboard.Modifiers.HasFlag(ModifierKeys.Control) ? Cursors.Hand : Cursors.Arrow;
                FileLogger.Log("🎨 Pan mode ended");
                e.Handled = true;
                return;
            }
            
            // 편집 도구 기능
            if (!_isDrawing)
            {
                FileLogger.Log($"❌ [MouseUp] _isDrawing이 false이므로 종료. Tool: {_currentTool}");
                return;
            }
            
            _isDrawing = false;
            
            // ★★★★★★★★★★★★★★★★★★★★★★★
            // ★ 화면 좌표를 원본 이미지 좌표로 변환 (줌/팬 보정) ★
            // ★★★★★★★★★★★★★★★★★★★★★★★
            Point screenPoint = e.GetPosition(EditorCanvas);
            Point imagePoint = GetImagePoint(screenPoint);
            _endPoint = ClampToCanvas(imagePoint); // 원본 이미지 좌표로 클램핑
            
            EditorCanvas.ReleaseMouseCapture();
            
            // 펜 도구나 하이라이터 도구인 경우 경로 완성
            if ((_currentTool == "Pen" || _currentTool == "Highlighter") && _currentPenPath != null)
            {
                // Ctrl 키가 눌려있으면 직선 모드
                bool isStraightLine = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
                
                // ★★★★★★★★★★★★★★★★★★★★★★★
                // ★ UI 요소는 화면 좌표로 표시 (원본 좌표를 화면 좌표로 변환) ★
                // ★★★★★★★★★★★★★★★★★★★★★★★
                Point screenEndPoint = GetScreenPoint(_endPoint);
                
                if (isStraightLine && _currentPenPath is Line line)
                {
                    // 직선 모드: 최종 점 설정 (화면 좌표)
                    line.X2 = screenEndPoint.X;
                    line.Y2 = screenEndPoint.Y;
                }
                else if (!isStraightLine && _currentPenPath is Polyline polyline)
                {
                    // 자유 그리기 모드: 마지막 점 추가 (원본 좌표는 _penPoints에 저장, UI는 화면 좌표로 표시)
                    _penPoints.Add(_endPoint); // 원본 이미지 좌표 저장
                    
                    // 화면 좌표로 변환하여 UI에 표시
                    var screenPoints = new List<Point>();
                    foreach (var point in _penPoints)
                    {
                        screenPoints.Add(GetScreenPoint(point));
                    }
                    polyline.Points = new PointCollection(screenPoints);
                }
                
                // ★★★ 완료된 펜 경로 저장 (깊은 복사) ★★★
                if (_penPoints.Count > 0)
                {
                    _completedPenPaths.Add(new List<Point>(_penPoints));
                    FileLogger.Log($"✅ [MouseUp] 펜 경로 저장 완료: {_penPoints.Count}개 점");
                }
                
                _currentPenPath = null;
                _penPoints.Clear(); // 현재 작업용 리스트만 초기화
                // NotifyImageChanged(); // ❌ 실시간 반영 제거 - Save 버튼만 사용
                return;
            }
            
            // 지우개 도구인 경우 경로를 따라 요소들 지우기
            if (_currentTool == "Eraser" && _currentEraserPath != null)
            {
                // 지우개 경로 표시 제거
                EditorCanvas.Children.Remove(_currentEraserPath);
                
                // ★★★ 완료된 지우개 경로 저장 (깊은 복사) ★★★
                if (_eraserPoints.Count > 0)
                {
                    _completedEraserPaths.Add(new List<Point>(_eraserPoints));
                    FileLogger.Log($"✅ [MouseUp] 지우개 경로 저장 완료: {_eraserPoints.Count}개 점");
                }
                
                _currentEraserPath = null;
                _eraserPoints.Clear(); // 현재 작업용 리스트만 초기화
                
                if (StatusText != null)
                    StatusText.Text = "지우개 사용 완료";
                
                return;
            }
            
            if (_currentShape != null)
            {
                EditorCanvas.Children.Remove(_currentShape);
            }
            
            // Crop은 특별 처리
            if (_currentTool == "Crop")
            {
                ApplyCrop();
                _currentShape = null;
                return;
            }
            
            // 블러/모자이크는 사각형을 캔버스에 추가하지 않고 바로 이미지에 적용
            if (_currentTool == "Mosaic" || _currentTool == "Blur")
            {
                FileLogger.Log($"✅ [MouseUp] 모자이크/블러 적용 시작 - startPoint: ({_startPoint.X:F1}, {_startPoint.Y:F1}), endPoint: ({_endPoint.X:F1}, {_endPoint.Y:F1})");
                ApplyEffectToImage();
                _currentShape = null;
                return;
            }
            
            // 텍스트 도구: 드래그한 영역으로 텍스트박스 생성
            if (_currentTool == "Text")
            {
                double x = Math.Min(_startPoint.X, _endPoint.X);
                double y = Math.Min(_startPoint.Y, _endPoint.Y);
                double width = Math.Abs(_endPoint.X - _startPoint.X);
                double height = Math.Abs(_endPoint.Y - _startPoint.Y);
                
                // 최소 크기 보장
                if (width < 50) width = 100;
                if (height < 20) height = 30;
                
                // ✅ 이미지 영역 내부로 위치 제한
                if (_workingBitmap != null)
                {
                    x = Math.Max(0, Math.Min(x, _workingBitmap.Width - width));
                    y = Math.Max(0, Math.Min(y, _workingBitmap.Height - height));
                }
                else
                {
                    x = Math.Max(0, Math.Min(x, EditorCanvas.ActualWidth - width));
                    y = Math.Max(0, Math.Min(y, EditorCanvas.ActualHeight - height));
                }
                
                StartTextEditingWithSize(new Point(x, y), width, height);
                _currentShape = null;
                return;
            }
            
            // ✅ 네모 도형: 최종 Rectangle 생성 및 스타일 적용
            if (_currentTool == "Rectangle")
            {
                // 임시 미리보기 제거
                if (_currentShape != null)
                {
                    EditorCanvas.Children.Remove(_currentShape);
                }
                
                // 최종 크기 계산 (반전 방지)
                double x = Math.Min(_startPoint.X, _endPoint.X);
                double y = Math.Min(_startPoint.Y, _endPoint.Y);
                double width = Math.Abs(_endPoint.X - _startPoint.X);
                double height = Math.Abs(_endPoint.Y - _startPoint.Y);
                
                // ✅ 최소 크기 체크: 10픽셀 미만이면 사각형 생성하지 않음
                if (width < 10 || height < 10)
                {
                    _currentShape = null;
                    return;
                }
                
                // ✅ 이미지 영역 내부로 제한
                if (_workingBitmap != null)
                {
                    if (x < 0) x = 0;
                    if (y < 0) y = 0;
                    if (x + width > _workingBitmap.Width) width = _workingBitmap.Width - x;
                    if (y + height > _workingBitmap.Height) height = _workingBitmap.Height - y;
                    if (width < 0) width = 0;
                    if (height < 0) height = 0;
                }
                else
                {
                    if (x < 0) x = 0;
                    if (y < 0) y = 0;
                    if (x + width > EditorCanvas.ActualWidth) width = EditorCanvas.ActualWidth - x;
                    if (y + height > EditorCanvas.ActualHeight) height = EditorCanvas.ActualHeight - y;
                    if (width < 0) width = 0;
                    if (height < 0) height = 0;
                }
                
           // 최종 Rectangle 생성 및 스타일 적용
           var finalRect = new System.Windows.Shapes.Rectangle
           {
               Width = width,
               Height = height,
               Stroke = _currentBrush,          // ✅ 테두리 색상
               StrokeThickness = _strokeWidth, // ✅ 테두리 두께
               Fill = _currentFillBrush,        // ✅ 채우기 색상
               SnapsToDevicePixels = true       // ✅ 최적화 1: 소수점 픽셀 정렬로 렌더링 부드럽게
           };
           
           Canvas.SetLeft(finalRect, Math.Round(x));  // ✅ 최적화 4: 정수 좌표로 번쩍임 방지
           Canvas.SetTop(finalRect, Math.Round(y));   // ✅ 최적화 4: 정수 좌표로 번쩍임 방지
                
                // ✅ 이동 가능하도록 설정 (기존 텍스트 박스처럼)
                MakeShapeMovable(finalRect);
                
                EditorCanvas.Children.Add(finalRect);
                
                _currentShape = null;
                
                // NotifyImageChanged(); // ❌ 실시간 반영 제거 - Save 버튼만 사용
                return;
            }
            
            var finalShape = CreateShape();
            if (finalShape != null)
            {
                // 도형을 이동 가능하게 만들기
                MakeShapeMovable(finalShape);
                
                EditorCanvas.Children.Add(finalShape);
                
                // 도형 생성 직후 회전 아이콘 및 리사이즈 핸들 표시 (Line과 Canvas(화살표)는 렌더링 후 위치 확정을 위해 Dispatcher 사용)
                if (finalShape is Line || finalShape is Canvas)
                {
                    Dispatcher.InvokeAsync(() => 
                    {
                        ShowRotationIndicator(finalShape);
                    }, System.Windows.Threading.DispatcherPriority.Loaded);
                }
                else
                {
                    ShowRotationIndicator(finalShape);
                    // ShowResizeHandles(finalShape); // 도형 제거로 주석 처리
                }
                
                // NotifyImageChanged(); // ❌ 실시간 반영 제거 - Save 버튼만 사용
            }
            
            _currentShape = null;
        }
        
        private UIElement? CreateShape()
        {
            double x = Math.Min(_startPoint.X, _endPoint.X);
            double y = Math.Min(_startPoint.Y, _endPoint.Y);
            double width = Math.Abs(_endPoint.X - _startPoint.X);
            double height = Math.Abs(_endPoint.Y - _startPoint.Y);
            
            switch (_currentTool)
            {
                case "Pen":
                    return CreatePenLine();
                case "Highlighter":
                    return CreateHighlighter();
                case "Mosaic":
                    return CreateMosaicRect(x, y, width, height);
                case "Blur":
                    return CreateBlurRect(x, y, width, height);
                case "Crop":
                    return CreateCropRect(x, y, width, height);
                case "Text":
                    return CreateTextRect(x, y, width, height);
                case "Rectangle":
                    return CreateRectangle(x, y, width, height);
                default:
                    return null;
            }
        }
        
        private UIElement CreatePenLine()
        {
            // 펜 도구는 이미 Polyline으로 처리되므로 여기서는 단순한 선을 반환
            var line = new Line
            {
                X1 = _startPoint.X,
                Y1 = _startPoint.Y,
                X2 = _endPoint.X,
                Y2 = _endPoint.Y,
                Stroke = _currentBrush,
                StrokeThickness = _strokeWidth,
                StrokeLineJoin = PenLineJoin.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeStartLineCap = PenLineCap.Round
            };
            return line;
        }
        
        
        
        private UIElement CreateHighlighter()
        {
            var path = new System.Windows.Shapes.Path
            {
                Stroke = _currentBrush,
                StrokeThickness = _strokeWidth * 3,
                Opacity = 0.5,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Data = new LineGeometry(_startPoint, _endPoint)
            };
            
            return path;
        }
        
        /// <summary>
        /// 네모 도형 생성 (임시 미리보기용)
        /// </summary>
        private UIElement CreateRectangle(double x, double y, double width, double height)
        {
            var rect = new System.Windows.Shapes.Rectangle
            {
                Width = width,
                Height = height,
                Stroke = _currentBrush,          // 테두리 색상
                StrokeThickness = _strokeWidth,  // 테두리 두께
                Fill = _currentFillBrush         // 채우기 색상
            };
            
            Canvas.SetLeft(rect, x);
            Canvas.SetTop(rect, y);
            
            return rect;
        }
        
        private UIElement CreateMosaicRect(double x, double y, double width, double height)
        {
            // ✅ 원본 이미지 좌표를 화면 좌표로 변환
            Point screenTopLeft = GetScreenPoint(new Point(x, y));
            Point screenBottomRight = GetScreenPoint(new Point(x + width, y + height));
            
            double screenWidth = Math.Abs(screenBottomRight.X - screenTopLeft.X);
            double screenHeight = Math.Abs(screenBottomRight.Y - screenTopLeft.Y);
            
            var rect = new System.Windows.Shapes.Rectangle
            {
                Width = screenWidth,
                Height = screenHeight,
                Stroke = new SolidColorBrush(Colors.Orange),
                StrokeThickness = 2,
                StrokeDashArray = new DoubleCollection { 5, 5 },
                Fill = new SolidColorBrush(Color.FromArgb(50, 255, 165, 0))
            };
            
            Canvas.SetLeft(rect, screenTopLeft.X);
            Canvas.SetTop(rect, screenTopLeft.Y);
            
            return rect;
        }
        
        private UIElement CreateBlurRect(double x, double y, double width, double height)
        {
            // ✅ 원본 이미지 좌표를 화면 좌표로 변환
            Point screenTopLeft = GetScreenPoint(new Point(x, y));
            Point screenBottomRight = GetScreenPoint(new Point(x + width, y + height));
            
            double screenWidth = Math.Abs(screenBottomRight.X - screenTopLeft.X);
            double screenHeight = Math.Abs(screenBottomRight.Y - screenTopLeft.Y);
            
            var rect = new System.Windows.Shapes.Rectangle
            {
                Width = screenWidth,
                Height = screenHeight,
                Stroke = new SolidColorBrush(Colors.DarkOrange),
                StrokeThickness = 2,
                StrokeDashArray = new DoubleCollection { 5, 5 },
                Fill = new SolidColorBrush(Color.FromArgb(50, 255, 140, 0))
            };
            
            Canvas.SetLeft(rect, screenTopLeft.X);
            Canvas.SetTop(rect, screenTopLeft.Y);
            
            return rect;
        }
        
        private void ApplyEffectToImage()
        {
            FileLogger.Log($"🎯 [ApplyEffectToImage] 시작 - Tool: {_currentTool}");
            
            int x = (int)Math.Min(_startPoint.X, _endPoint.X);
            int y = (int)Math.Min(_startPoint.Y, _endPoint.Y);
            int width = (int)Math.Abs(_endPoint.X - _startPoint.X);
            int height = (int)Math.Abs(_endPoint.Y - _startPoint.Y);
            
            FileLogger.Log($"🎯 [ApplyEffectToImage] 계산된 크기 - x: {x}, y: {y}, width: {width}, height: {height}");
            
            // ✅ 최소 크기 체크: 10픽셀 미만이면 효과 적용하지 않음
            if (width < 10 || height < 10)
            {
                FileLogger.Log($"❌ [ApplyEffectToImage] 크기가 너무 작음 - width: {width}, height: {height} (최소 10픽셀 필요)");
                return;
            }
            
            x = Math.Max(0, Math.Min(x, _workingBitmap.Width - 1));
            y = Math.Max(0, Math.Min(y, _workingBitmap.Height - 1));
            width = Math.Min(width, _workingBitmap.Width - x);
            height = Math.Min(height, _workingBitmap.Height - y);
            
            if (_currentTool == "Mosaic")
            {
                FileLogger.Log($"🎯 [ApplyEffectToImage] 모자이크 적용 시작 - x: {x}, y: {y}, width: {width}, height: {height}");
                ApplyMosaic(x, y, width, height);
                FileLogger.Log($"✅ [ApplyEffectToImage] 모자이크 적용 완료");
            }
            else if (_currentTool == "Blur")
            {
                FileLogger.Log($"🎯 [ApplyEffectToImage] 블러 적용 시작 - x: {x}, y: {y}, width: {width}, height: {height}");
                ApplyBlur(x, y, width, height);
                FileLogger.Log($"✅ [ApplyEffectToImage] 블러 적용 완료");
            }
            
            // ✅ 메모리 비트맵에서 직접 이미지 반영 (파일에서 다시 로드하지 않음)
            FileLogger.Log($"🔄 [ApplyEffectToImage] 이미지 새로고침 시작");
            RefreshImageFromWorkingBitmap();
            FileLogger.Log($"✅ [ApplyEffectToImage] 이미지 새로고침 완료");
        }
        
        /// <summary>
        /// _workingBitmap을 ImageDisplay에 직접 반영 (파일에서 다시 로드하지 않음)
        /// </summary>
        private void RefreshImageFromWorkingBitmap()
        {
            if (_workingBitmap == null) return;
            
            try
            {
                // 원본 이미지 크기 그대로 사용 (리사이즈하지 않음 - 화질 유지)
                using (var memory = new MemoryStream())
                {
                    _workingBitmap.Save(memory, ImageFormat.Png);
                    memory.Position = 0;
                    
                    var bitmapImage = new BitmapImage();
                    bitmapImage.BeginInit();
                    bitmapImage.StreamSource = memory;
                    bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
                    bitmapImage.EndInit();
                    bitmapImage.Freeze();
                    
                    ImageDisplay.Source = bitmapImage;
                    // ImageDisplay를 원본 이미지 크기로 설정
                    ImageDisplay.Width = _workingBitmap.Width;
                    ImageDisplay.Height = _workingBitmap.Height;
                    
                    FileLogger.Log($"✅ [RefreshImageFromWorkingBitmap] 이미지 반영 완료: {_workingBitmap.Width}x{_workingBitmap.Height}");
                }
            }
            catch (Exception ex)
            {
                FileLogger.Log($"❌ [RefreshImageFromWorkingBitmap] 오류: {ex.Message}");
            }
        }
        
        private void ApplyMosaic(int x, int y, int width, int height)
        {
            FileLogger.Log($"🔧 [ApplyMosaic] 시작 - x: {x}, y: {y}, width: {width}, height: {height}");
            
            var workingBitmap = _workingBitmap;
            if (workingBitmap == null)
            {
                FileLogger.Log("❌ [ApplyMosaic] _workingBitmap is null");
                return;
            }
            
            FileLogger.Log($"🔧 [ApplyMosaic] _workingBitmap 크기: {workingBitmap.Width}x{workingBitmap.Height}, PixelFormat: {workingBitmap.PixelFormat}");
            
            // ✅ 비트맵을 완전히 새로운 비트맵으로 복사 (LockBits 충돌 방지)
            System.Drawing.Bitmap? workingCopy = null;
            try
            {
                // Clone() 대신 새로운 비트맵 생성 후 Graphics로 복사 (완전한 독립 복사본)
                workingCopy = new System.Drawing.Bitmap(workingBitmap.Width, workingBitmap.Height, workingBitmap.PixelFormat);
                using (var graphics = System.Drawing.Graphics.FromImage(workingCopy))
                {
                    graphics.DrawImage(workingBitmap, 0, 0);
                }
                FileLogger.Log($"🔧 [ApplyMosaic] 비트맵 복사 완료 (새 비트맵 생성)");
            }
            catch (Exception cloneEx)
            {
                FileLogger.Log($"❌ [ApplyMosaic] 비트맵 복사 실패: {cloneEx.Message}\n스택: {cloneEx.StackTrace}");
                return;
            }
            
            int blockSize = Math.Max(1, _effectIntensity);
            FileLogger.Log($"🔧 [ApplyMosaic] blockSize: {blockSize}, _effectIntensity: {_effectIntensity}");
            
            // LockBits를 사용하여 성능 향상 (GetPixel/SetPixel보다 훨씬 빠름)
            var rect = new System.Drawing.Rectangle(0, 0, workingCopy.Width, workingCopy.Height);
            FileLogger.Log($"🔧 [ApplyMosaic] LockBits 시작 - rect: {rect}");
            
            System.Drawing.Imaging.BitmapData? bitmapData = null;
            try
            {
                bitmapData = workingCopy.LockBits(rect, ImageLockMode.ReadWrite, workingCopy.PixelFormat);
                FileLogger.Log($"🔧 [ApplyMosaic] LockBits 완료 - bitmapData: {bitmapData != null}");
            }
            catch (Exception lockEx)
            {
                FileLogger.Log($"❌ [ApplyMosaic] LockBits 실패: {lockEx.Message}\n스택: {lockEx.StackTrace}");
                workingCopy?.Dispose();
                return;
            }
            
            if (bitmapData == null)
            {
                FileLogger.Log("❌ [ApplyMosaic] bitmapData is null after LockBits.");
                workingCopy.Dispose();
                return;
            }
            
            var lockedData = bitmapData;
            
            try
            {
                FileLogger.Log($"🔧 [ApplyMosaic] unsafe 블록 시작");
                unsafe
                {
                    byte* ptr = (byte*)lockedData.Scan0;
                    int bytesPerPixel = System.Drawing.Image.GetPixelFormatSize(workingCopy.PixelFormat) / 8;
                    int stride = lockedData.Stride;
                    
                    FileLogger.Log($"🔧 [ApplyMosaic] bytesPerPixel: {bytesPerPixel}, stride: {stride}");
                    
                    int blockCount = 0;
                    FileLogger.Log($"🔧 [ApplyMosaic] 반복문 시작 - y: {y} ~ {y + height}, x: {x} ~ {x + width}");
                    
                    for (int i = y; i < y + height; i += blockSize)
                    {
                        for (int j = x; j < x + width; j += blockSize)
                        {
                            blockCount++;
                            int blockWidth = Math.Min(blockSize, x + width - j);
                            int blockHeight = Math.Min(blockSize, y + height - i);
                            
                            int r = 0, g = 0, b = 0, count = 0;
                            
                            // 평균 색상 계산
                            for (int by = 0; by < blockHeight; by++)
                            {
                                for (int bx = 0; bx < blockWidth; bx++)
                                {
                                    int py = i + by;
                                    int px = j + bx;
                                    
                                    if (py < workingCopy.Height && px < workingCopy.Width)
                                    {
                                        byte* pixel = ptr + py * stride + px * bytesPerPixel;
                                        b += pixel[0];
                                        g += pixel[1];
                                        r += pixel[2];
                                        count++;
                                    }
                                }
                            }
                            
                            if (count > 0)
                            {
                                byte avgR = (byte)(r / count);
                                byte avgG = (byte)(g / count);
                                byte avgB = (byte)(b / count);
                                
                                // 평균 색상 적용
                                for (int by = 0; by < blockHeight; by++)
                                {
                                    for (int bx = 0; bx < blockWidth; bx++)
                                    {
                                        int py = i + by;
                                        int px = j + bx;
                                        
                                        if (py < workingCopy.Height && px < workingCopy.Width)
                                        {
                                            byte* pixel = ptr + py * stride + px * bytesPerPixel;
                                            pixel[0] = avgB;
                                            pixel[1] = avgG;
                                            pixel[2] = avgR;
                                        }
                                    }
                                }
                            }
                        }
                    }
                    
                    FileLogger.Log($"🔧 [ApplyMosaic] 처리된 블록 수: {blockCount}");
                }
                FileLogger.Log($"🔧 [ApplyMosaic] unsafe 블록 완료");
            }
            catch (Exception ex)
            {
                FileLogger.Log($"❌ [ApplyMosaic] 예외 발생: {ex.Message}\n스택 트레이스: {ex.StackTrace}");
                throw;
            }
            finally
            {
                if (lockedData != null && workingCopy != null)
                {
                    try
                    {
                        FileLogger.Log($"🔧 [ApplyMosaic] UnlockBits 시작");
                        workingCopy.UnlockBits(lockedData);
                        FileLogger.Log($"✅ [ApplyMosaic] UnlockBits 완료");
                    }
                    catch (Exception unlockEx)
                    {
                        FileLogger.Log($"❌ [ApplyMosaic] UnlockBits 실패: {unlockEx.Message}");
                    }
                }
                
                // ✅ 복사본을 원본에 적용
                if (workingCopy != null)
                {
                    try
                    {
                        FileLogger.Log($"🔧 [ApplyMosaic] 원본 비트맵 교체 시작");
                        workingBitmap.Dispose();
                        _workingBitmap = workingCopy;
                        FileLogger.Log($"✅ [ApplyMosaic] 원본 비트맵 교체 완료");
                    }
                    catch (Exception replaceEx)
                    {
                        FileLogger.Log($"❌ [ApplyMosaic] 원본 비트맵 교체 실패: {replaceEx.Message}");
                        workingCopy?.Dispose();
                    }
                }
                
                FileLogger.Log($"✅ [ApplyMosaic] 완료");
            }
        }
        
        private void ApplyBlur(int x, int y, int width, int height)
        {
            FileLogger.Log($"🔧 [ApplyBlur] 시작 - x: {x}, y: {y}, width: {width}, height: {height}");
            
            if (_workingBitmap == null)
            {
                FileLogger.Log($"❌ [ApplyBlur] _workingBitmap이 null입니다");
                return;
            }
            
            int blurSize = Math.Max(1, _effectIntensity / 3);
            FileLogger.Log($"🔧 [ApplyBlur] blurSize: {blurSize}, _effectIntensity: {_effectIntensity}");
            
            // ✅ 비트맵을 완전히 새로운 비트맵으로 복사 (LockBits 충돌 방지)
            System.Drawing.Bitmap? original = null;
            System.Drawing.Bitmap? workingCopy = null;
            try
            {
                // 원본 읽기용 복사본
                original = new System.Drawing.Bitmap(_workingBitmap.Width, _workingBitmap.Height, _workingBitmap.PixelFormat);
                using (var graphics = System.Drawing.Graphics.FromImage(original))
                {
                    graphics.DrawImage(_workingBitmap, 0, 0);
                }
                FileLogger.Log($"🔧 [ApplyBlur] 원본 비트맵 복사 완료");
                
                // 작업용 복사본
                workingCopy = new System.Drawing.Bitmap(_workingBitmap.Width, _workingBitmap.Height, _workingBitmap.PixelFormat);
                using (var graphics = System.Drawing.Graphics.FromImage(workingCopy))
                {
                    graphics.DrawImage(_workingBitmap, 0, 0);
                }
                FileLogger.Log($"🔧 [ApplyBlur] 작업 비트맵 복사 완료");
                
                // LockBits를 사용하여 성능 향상
                var rect = new System.Drawing.Rectangle(0, 0, workingCopy.Width, workingCopy.Height);
                FileLogger.Log($"🔧 [ApplyBlur] LockBits 시작");
                
                var originalData = original.LockBits(rect, ImageLockMode.ReadOnly, original.PixelFormat);
                var workingData = workingCopy.LockBits(rect, ImageLockMode.WriteOnly, workingCopy.PixelFormat);
                FileLogger.Log($"🔧 [ApplyBlur] LockBits 완료");
            
                try
                {
                    unsafe
                    {
                        byte* originalPtr = (byte*)originalData.Scan0;
                        byte* workingPtr = (byte*)workingData.Scan0;
                        int bytesPerPixel = System.Drawing.Image.GetPixelFormatSize(workingCopy.PixelFormat) / 8;
                        int stride = originalData.Stride;
                        
                        FileLogger.Log($"🔧 [ApplyBlur] bytesPerPixel: {bytesPerPixel}, stride: {stride}");
                        FileLogger.Log($"🔧 [ApplyBlur] 반복문 시작 - y: {y} ~ {y + height}, x: {x} ~ {x + width}");
                        
                        for (int i = y; i < y + height; i++)
                        {
                            for (int j = x; j < x + width; j++)
                            {
                                if (i < 0 || i >= workingCopy.Height || j < 0 || j >= workingCopy.Width)
                                    continue;
                                
                                int r = 0, g = 0, b = 0, count = 0;
                                
                                for (int ky = -blurSize; ky <= blurSize; ky++)
                                {
                                    for (int kx = -blurSize; kx <= blurSize; kx++)
                                    {
                                        int py = i + ky;
                                        int px = j + kx;
                                        
                                        if (py >= 0 && py < workingCopy.Height && px >= 0 && px < workingCopy.Width)
                                        {
                                            byte* pixel = originalPtr + py * stride + px * bytesPerPixel;
                                            b += pixel[0];
                                            g += pixel[1];
                                            r += pixel[2];
                                            count++;
                                        }
                                    }
                                }
                                
                                if (count > 0)
                                {
                                    byte* targetPixel = workingPtr + i * stride + j * bytesPerPixel;
                                    targetPixel[0] = (byte)(b / count);
                                    targetPixel[1] = (byte)(g / count);
                                    targetPixel[2] = (byte)(r / count);
                                }
                            }
                        }
                    }
                }
                finally
                {
                    try
                    {
                        FileLogger.Log($"🔧 [ApplyBlur] UnlockBits 시작");
                        original.UnlockBits(originalData);
                        workingCopy.UnlockBits(workingData);
                        FileLogger.Log($"✅ [ApplyBlur] UnlockBits 완료");
                    }
                    catch (Exception unlockEx)
                    {
                        FileLogger.Log($"❌ [ApplyBlur] UnlockBits 실패: {unlockEx.Message}");
                    }
                }
                
                // ✅ 작업 복사본을 원본에 적용
                if (workingCopy != null)
                {
                    try
                    {
                        FileLogger.Log($"🔧 [ApplyBlur] 원본 비트맵 교체 시작");
                        _workingBitmap?.Dispose();
                        _workingBitmap = workingCopy;
                        workingCopy = null; // Dispose 방지
                        FileLogger.Log($"✅ [ApplyBlur] 원본 비트맵 교체 완료");
                    }
                    catch (Exception replaceEx)
                    {
                        FileLogger.Log($"❌ [ApplyBlur] 원본 비트맵 교체 실패: {replaceEx.Message}");
                        workingCopy?.Dispose();
                    }
                }
            }
            catch (Exception ex)
            {
                FileLogger.Log($"❌ [ApplyBlur] 예외 발생: {ex.Message}\n스택 트레이스: {ex.StackTrace}");
            }
            finally
            {
                original?.Dispose();
                workingCopy?.Dispose(); // 교체되지 않은 경우에만 Dispose
                FileLogger.Log($"✅ [ApplyBlur] 완료");
            }
        }
        
        // FontSize 속성 변경을 감지하여 텍스트 박스 크기 조절
        private void AttachFontSizeChangeHandler(TextBox textBox)
        {
            var dpd = DependencyPropertyDescriptor.FromProperty(TextBox.FontSizeProperty, typeof(TextBox));
            if (dpd != null)
            {
                dpd.AddValueChanged(textBox, (s, e) =>
                {
                    if (textBox != null && !string.IsNullOrEmpty(textBox.Text))
                    {
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            var formattedText = new FormattedText(
                                textBox.Text,
                                System.Globalization.CultureInfo.CurrentCulture,
                                FlowDirection.LeftToRight,
                                new Typeface(textBox.FontFamily, textBox.FontStyle, textBox.FontWeight, textBox.FontStretch),
                                textBox.FontSize,
                                textBox.Foreground,
                                VisualTreeHelper.GetDpi(this).PixelsPerDip);
                            
                            textBox.Width = Math.Max(textBox.MinWidth, formattedText.Width + 20);
                            textBox.Height = Math.Max(textBox.MinHeight, formattedText.Height + 20);
                            
                            // 아이콘 위치도 업데이트 (회전 아이콘 제거)
                            var deleteBtn = EditorCanvas.Children.OfType<TextBlock>()
                                .FirstOrDefault(tb => tb.Tag?.ToString() == "DeleteButton_" + textBox.GetHashCode());
                            
                            if (deleteBtn != null)
                            {
                                UpdateTextBoxIconsPosition(textBox, null, deleteBtn);
                            }
                        }), DispatcherPriority.Render);
                    }
                });
            }
        }
        
        private void StartTextEditingWithSize(Point position, double width, double height)
        {
            // ✅ 텍스트 기본 크기: 38px (업계 표준 - 흰색 + 검은색 테두리 조합)
            // 드래그한 박스 크기와 상관없이 기본값 38px 사용 (사용자가 직접 크기 조절 가능)
            double calculatedFontSize = _fontSize; // ✅ 항상 기본값 38px 사용
            
            _activeTextBox = new TextBox
            {
                Width = double.NaN, // Auto 크기로 시작
                Height = double.NaN, // Auto 크기로 시작
                MinWidth = Math.Max(100, width),  // 드래그한 크기를 최소값으로
                MinHeight = Math.Max(30, height),
                MaxWidth = (_workingBitmap != null ? _workingBitmap.Width : EditorCanvas.ActualWidth) - position.X - 20, // ✅ 이미지 영역을 벗어나지 않도록
                Background = null, // 배경 완전히 제거
                FontSize = _fontSize, // ✅ 기본값 38px 직접 적용 (박스 크기와 무관)
                FontWeight = _isBold ? FontWeights.Bold : FontWeights.Normal,
                FontStyle = _isItalic ? FontStyles.Italic : FontStyles.Normal,
                BorderThickness = new Thickness(2),
                BorderBrush = new SolidColorBrush(Color.FromArgb(150, 59, 130, 246)), // 반투명 파란색 테두리
                Padding = new Thickness(5),
                Cursor = Cursors.IBeam, // 텍스트 입력 커서
                TextWrapping = TextWrapping.Wrap, // 자동 줄바꿈
                AcceptsReturn = false, // Enter는 확정, Shift+Enter만 줄바꿈
                VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
                Foreground = _currentBrush // ✅ 텍스트 도구 선택 시 흰색으로 설정됨
            };
            
            FileLogger.Log($"📝 TextBox created with calculated FontSize: {calculatedFontSize}px (from box height: {height}px)");
            
            // 색상 도구를 사용하지 않았다면 검정색 유지
            // _currentBrush가 설정되어 있고 검정색이 아닌 경우에만 적용
            // 그렇지 않으면 기본 검정색 유지
            
            // FontSize 변경 감지 핸들러 연결
            AttachFontSizeChangeHandler(_activeTextBox);
            
            Canvas.SetLeft(_activeTextBox, position.X);
            Canvas.SetTop(_activeTextBox, position.Y);
            
            // 키보드 이벤트: Enter로 확정, Shift+Enter로 줄바꿈, ESC로 취소
            _activeTextBox.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
                    {
                        // Shift+Enter: 줄바꿈
                        var textBox = s as TextBox;
                        if (textBox != null)
                        {
                            int caretIndex = textBox.CaretIndex;
                            textBox.Text = textBox.Text.Insert(caretIndex, "\n");
                            textBox.CaretIndex = caretIndex + 1;
                            
                            // 줄바꿈 후 즉시 박스 크기 업데이트 (Dispatcher를 통해 UI 업데이트 보장)
                            Dispatcher.Invoke(() =>
                            {
                                if (!string.IsNullOrEmpty(textBox.Text))
                                {
                                    var typeface = new Typeface(textBox.FontFamily, textBox.FontStyle, textBox.FontWeight, textBox.FontStretch);
                                    var formattedText = new FormattedText(
                                        textBox.Text,
                                        System.Globalization.CultureInfo.CurrentCulture,
                                        System.Windows.FlowDirection.LeftToRight,
                                        typeface,
                                        textBox.FontSize,
                                        textBox.Foreground,
                                        VisualTreeHelper.GetDpi(textBox).PixelsPerDip);
                                    
                                    double newWidth = Math.Max(textBox.MinWidth, formattedText.Width + 20);
                                    double newHeight = Math.Max(textBox.MinHeight, formattedText.Height + 20);
                                    
                                    if (!double.IsNaN(textBox.MaxWidth))
                                    {
                                        newWidth = Math.Min(newWidth, textBox.MaxWidth);
                                    }
                                    
                                    textBox.Width = newWidth;
                                    textBox.Height = newHeight;
                                    
                                    // 아이콘 위치도 즉시 업데이트
                                    // 아이콘 위치도 업데이트 (회전 아이콘 제거)
                                    var deleteBtn = EditorCanvas.Children.OfType<TextBlock>()
                                        .FirstOrDefault(tb => tb.Tag?.ToString() == "DeleteButton_" + textBox.GetHashCode());
                                    
                                    if (deleteBtn != null)
                                    {
                                        UpdateTextBoxIconsPosition(textBox, null, deleteBtn);
                                    }
                                }
                            }, System.Windows.Threading.DispatcherPriority.Render);
                            
                            e.Handled = true;
                        }
                    }
                    else
                    {
                        // Enter: 텍스트 확정 전에 아이콘 제거
                        if (_activeTextBox != null)
                        {
                            var iconsToRemove = EditorCanvas.Children.OfType<TextBlock>()
                                .Where(tb => tb.Tag == _activeTextBox || (tb.Tag?.ToString() == "DeleteButton_" + _activeTextBox.GetHashCode()))
                                .ToList();
                            foreach (var icon in iconsToRemove)
                            {
                                EditorCanvas.Children.Remove(icon);
                            }
                        }
                        FinishTextEditing();
                        e.Handled = true;
                    }
                }
                else if (e.Key == Key.Escape)
                {
                    // ESC: 텍스트 박스 및 아이콘 취소
                    if (_activeTextBox != null)
                    {
                        var iconsToRemove = EditorCanvas.Children.OfType<TextBlock>()
                            .Where(tb => tb.Tag == _activeTextBox || (tb.Tag?.ToString() == "DeleteButton_" + _activeTextBox.GetHashCode()))
                            .ToList();
                        foreach (var icon in iconsToRemove)
                        {
                            EditorCanvas.Children.Remove(icon);
                        }
                        
                        EditorCanvas.Children.Remove(_activeTextBox);
                        _activeTextBox = null;
                        
                        // 텍스트 편집 취소
                        
                        // 텍스트 도구를 1회용으로: 취소 후에도 자동으로 선택 모드로 전환
                        SwitchToSelectionMode();
                    }
                    e.Handled = true;
                }
            };
            
            // 텍스트박스 이동 가능하게 만들기
            Point dragStart = new Point();
            bool isDragging = false;
            
            _activeTextBox.PreviewMouseLeftButtonDown += (s, e) =>
            {
                // TextBox의 테두리 영역을 클릭했을 때만 드래그 시작
                var textBox = s as TextBox;
                if (textBox != null)
                {
                    var pos = e.GetPosition(textBox);
                    // 테두리 영역 체크 (좌우상하 5px)
                    if (pos.X < 5 || pos.X > textBox.ActualWidth - 5 || 
                        pos.Y < 5 || pos.Y > textBox.ActualHeight - 5)
                    {
                        isDragging = true;
                        dragStart = e.GetPosition(EditorCanvas);
                        textBox.CaptureMouse();
                        e.Handled = true;
                    }
                }
            };
            
            _activeTextBox.PreviewMouseMove += (s, e) =>
            {
                var textBox = s as TextBox;
                if (textBox != null)
                {
                    var pos = e.GetPosition(textBox);
                    // 테두리 영역에 마우스가 있으면 십자가 커서로 변경
                    if (pos.X < 5 || pos.X > textBox.ActualWidth - 5 || 
                        pos.Y < 5 || pos.Y > textBox.ActualHeight - 5)
                    {
                        textBox.Cursor = Cursors.SizeAll; // 십자가 이동 커서
                    }
                    else
                    {
                        textBox.Cursor = Cursors.IBeam; // 텍스트 입력 커서
                    }
                    
                    if (isDragging)
                {
                    Point currentPos = e.GetPosition(EditorCanvas);
                    double deltaX = currentPos.X - dragStart.X;
                    double deltaY = currentPos.Y - dragStart.Y;
                    
                    double currentLeft = Canvas.GetLeft(textBox);
                    double currentTop = Canvas.GetTop(textBox);
                    if (double.IsNaN(currentLeft)) currentLeft = 0;
                    if (double.IsNaN(currentTop)) currentTop = 0;
                    
                    double newLeft = currentLeft + deltaX;
                    double newTop = currentTop + deltaY;
                    
                    // ✅ 이미지 영역 밖으로 나가지 못하도록 제한
                    double textWidth = textBox.ActualWidth > 0 ? textBox.ActualWidth : textBox.Width;
                    double textHeight = textBox.ActualHeight > 0 ? textBox.ActualHeight : textBox.Height;
                    
                    if (textWidth <= 0) textWidth = 100; // 기본값
                    if (textHeight <= 0) textHeight = 30; // 기본값
                    
                    // ✅ 각 방향을 개별적으로 체크하여 가능한 방향으로는 이동 허용
                    double imageWidth = _workingBitmap != null ? _workingBitmap.Width : EditorCanvas.ActualWidth;
                    double imageHeight = _workingBitmap != null ? _workingBitmap.Height : EditorCanvas.ActualHeight;
                    
                    // X 방향 이동 가능 여부 체크
                    bool canMoveX = (newLeft >= 0 && newLeft + textWidth <= imageWidth);
                    // Y 방향 이동 가능 여부 체크
                    bool canMoveY = (newTop >= 0 && newTop + textHeight <= imageHeight);
                    
                    // 현재 위치를 기준으로 각 방향을 개별적으로 업데이트
                    double finalLeft = currentLeft;
                    double finalTop = currentTop;
                    
                    if (canMoveX)
                    {
                        finalLeft = newLeft;
                    }
                    else
                    {
                        // 경계를 벗어나면 경계에 맞춤
                        if (newLeft < 0) finalLeft = 0;
                        else if (newLeft + textWidth > imageWidth) finalLeft = imageWidth - textWidth;
                    }
                    
                    if (canMoveY)
                    {
                        finalTop = newTop;
                    }
                    else
                    {
                        // 경계를 벗어나면 경계에 맞춤
                        if (newTop < 0) finalTop = 0;
                        else if (newTop + textHeight > imageHeight) finalTop = imageHeight - textHeight;
                    }
                    
                    Canvas.SetLeft(textBox, finalLeft);
                    Canvas.SetTop(textBox, finalTop);
                    
                    dragStart = currentPos;
                    e.Handled = true;
                    }
                }
            };
            
            _activeTextBox.PreviewMouseLeftButtonUp += (s, e) =>
            {
                if (isDragging && s is TextBox textBox)
                {
                    isDragging = false;
                    textBox.ReleaseMouseCapture();
                    e.Handled = true;
                }
            };
            
            // 텍스트 변경 시 크기 자동 조정
            _activeTextBox.TextChanged += (s, e) =>
            {
                var textBox = s as TextBox;
                if (textBox != null && !string.IsNullOrEmpty(textBox.Text))
                {
                    // FormattedText를 사용하여 정확한 텍스트 크기 측정
                    var typeface = new Typeface(textBox.FontFamily, textBox.FontStyle, textBox.FontWeight, textBox.FontStretch);
                    var formattedText = new FormattedText(
                        textBox.Text,
                        System.Globalization.CultureInfo.CurrentCulture,
                        System.Windows.FlowDirection.LeftToRight,
                        typeface,
                        textBox.FontSize,
                        textBox.Foreground,
                        VisualTreeHelper.GetDpi(textBox).PixelsPerDip);
                    
                    // 여유 공간 추가 (패딩 + 약간의 여백)
                    double newWidth = Math.Max(textBox.MinWidth, formattedText.Width + 20);
                    double newHeight = Math.Max(textBox.MinHeight, formattedText.Height + 20);
                    
                    // ✅ 이미지 영역을 벗어나지 않도록 MaxWidth 자동 조정 (자동 줄바꿈)
                    double textLeft = Canvas.GetLeft(textBox);
                    double textTop = Canvas.GetTop(textBox);
                    if (double.IsNaN(textLeft)) textLeft = 0;
                    if (double.IsNaN(textTop)) textTop = 0;
                    
                    double imageWidth = _workingBitmap != null ? _workingBitmap.Width : EditorCanvas.ActualWidth;
                    double imageHeight = _workingBitmap != null ? _workingBitmap.Height : EditorCanvas.ActualHeight;
                    
                    // 텍스트가 이미지 경계를 넘으면 MaxWidth를 조정하여 자동 줄바꿈 발생
                    double maxAvailableWidth = imageWidth - textLeft - 20; // 여유 공간 20px
                    if (maxAvailableWidth > 0)
                    {
                        textBox.MaxWidth = maxAvailableWidth;
                        // TextWrapping이 이미 Wrap로 설정되어 있으므로 자동으로 줄바꿈됨
                    }
                    
                    // 최대 크기 제한 적용
                    if (!double.IsNaN(textBox.MaxWidth))
                    {
                        newWidth = Math.Min(newWidth, textBox.MaxWidth);
                    }
                    
                    textBox.Width = newWidth;
                    textBox.Height = newHeight;
                }
            };
            
            EditorCanvas.Children.Add(_activeTextBox);
            
            // 텍스트 박스에 자동으로 포커스하여 바로 입력 가능하게
            _activeTextBox.Focus();
            Keyboard.Focus(_activeTextBox);
            
            // 텍스트 더블클릭 시 전체 선택
            _activeTextBox.MouseDoubleClick += (s, e) =>
            {
                if (_activeTextBox != null)
                {
                    _activeTextBox.SelectAll();
                    e.Handled = true;
                }
            };
            
            // X 표시와 회전 아이콘을 처음부터 표시
            ShowTextBoxIcons(_activeTextBox);
        }
        
        /// <summary>
        /// 텍스트 박스에 X 표시와 회전 아이콘 표시
        /// </summary>
        private void ShowTextBoxIcons(TextBox textBox)
        {
            if (textBox == null) return;
            
            // 기존 아이콘 제거 (중복 방지)
            var existingIcons = EditorCanvas.Children.OfType<TextBlock>()
                .Where(tb => tb.Tag?.ToString() == "DeleteButton_" + textBox.GetHashCode())
                .ToList();
            foreach (var icon in existingIcons)
            {
                EditorCanvas.Children.Remove(icon);
            }
            
            // 삭제 버튼 생성
            var deleteButton = new TextBlock
            {
                Text = "✕",
                FontSize = 20,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.Red,
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                Tag = "DeleteButton_" + textBox.GetHashCode()
            };
            
            // 아이콘 위치 업데이트 (회전 아이콘 없이)
            UpdateTextBoxIconsPosition(textBox, null, deleteButton);
            
            // 텍스트 박스 크기/위치 변경 시 아이콘도 업데이트
            textBox.SizeChanged += (s, e) => UpdateTextBoxIconsPosition(textBox, null, deleteButton);
            textBox.LayoutUpdated += (s, e) => UpdateTextBoxIconsPosition(textBox, null, deleteButton);
            
            // 삭제 버튼 클릭 이벤트
            deleteButton.MouseLeftButtonDown += (s, e) =>
            {
                EditorCanvas.Children.Remove(textBox);
                EditorCanvas.Children.Remove(deleteButton);
                if (_activeTextBox == textBox)
                {
                    // 텍스트 박스 삭제 후 선택 모드로 전환
                    _activeTextBox = null;
                    
                    // 텍스트 삭제
                    
                    SwitchToSelectionMode();
                }
                e.Handled = true;
            };
            
            // Canvas에 삭제 버튼만 추가
            EditorCanvas.Children.Add(deleteButton);
            Canvas.SetZIndex(deleteButton, 9999);
        }
        
        /// <summary>
        /// 텍스트 박스 아이콘 위치 업데이트
        /// </summary>
        private void UpdateTextBoxIconsPosition(TextBox textBox, TextBlock? rotationIcon, TextBlock? deleteButton)
        {
            if (deleteButton == null)
            {
                return;
            }
            
            // Layout이 완료된 후 위치 계산
            Dispatcher.InvokeAsync(() =>
            {
                double left = Canvas.GetLeft(textBox);
                double top = Canvas.GetTop(textBox);
                if (double.IsNaN(left)) left = 0;
                if (double.IsNaN(top)) top = 0;
                
                // 회전 아이콘이 있는 경우에만 위치 설정
                if (rotationIcon != null)
                {
                    // 회전 아이콘: 상단 중앙 위
                    double rotationX = left + textBox.ActualWidth / 2 - 12;
                    double rotationY = top - 30;
                    
                    Canvas.SetLeft(rotationIcon, rotationX);
                    Canvas.SetTop(rotationIcon, rotationY);
                }
                
                // 삭제 버튼: 우측 상단
                double deleteX = left + textBox.ActualWidth - 5;
                double deleteY = top - 25;
                
                Canvas.SetLeft(deleteButton, deleteX);
                Canvas.SetTop(deleteButton, deleteY);
            });
        }
        
        /// <summary>
        /// 도형에 회전 아이콘을 표시
        /// </summary>
        private void ShowRotationIndicator(UIElement shape)
        {
            if (shape is FrameworkElement element)
            {
                // 회전 아이콘 생성 및 표시 (크고 잘 보이게)
                TextBlock rotationIndicator = new TextBlock
                {
                    Text = "⟲",  // 회전 심볼
                    FontSize = 24,  // 더 크게
                    FontWeight = FontWeights.Bold,  // 굵게
                    Foreground = new SolidColorBrush(Color.FromArgb(255, 59, 130, 246)), // 파란색
                    Background = Brushes.Transparent,
                    Cursor = Cursors.Hand,
                    Tag = shape // 어떤 도형에 연결되어 있는지 저장
                };
                
                // 도형의 상단 중앙에 위치 설정
                double iconX = 0, iconY = 0;
                
                if (element is Line line)
                {
                    // 선의 상단 중앙점
                    iconX = (line.X1 + line.X2) / 2 - 8;
                    iconY = Math.Min(line.Y1, line.Y2) - 25;
                }
                else if (element is Canvas canvas && canvas.Children.Count > 0 && canvas.Children[0] is Line arrowLine)
                {
                    // 화살표 (Canvas 안에 Line이 있는 경우)
                    iconX = (arrowLine.X1 + arrowLine.X2) / 2 - 8;
                    iconY = Math.Min(arrowLine.Y1, arrowLine.Y2) - 25;
                }
                else
                {
                    double left = Canvas.GetLeft(element);
                    double top = Canvas.GetTop(element);
                    if (double.IsNaN(left)) left = 0;
                    if (double.IsNaN(top)) top = 0;
                    
                    double width = element.ActualWidth > 0 ? element.ActualWidth : element.Width;
                    
                    // 도형의 상단 중앙 (위쪽으로 25px 떨어진 위치)
                    iconX = left + width / 2 - 8;
                    iconY = top - 25;
                }
                
                Canvas.SetLeft(rotationIndicator, iconX);
                Canvas.SetTop(rotationIndicator, iconY);
                Canvas.SetZIndex(rotationIndicator, 9999);
                
                // 회전 기능 구현
                Point rotationStartPoint = new Point();
                bool isRotating = false;
                Point shapeCenter = new Point();
                double currentRotation = 0;
                
                rotationIndicator.MouseLeftButtonDown += (rs, re) =>
                {
                    isRotating = true;
                    rotationStartPoint = re.GetPosition(EditorCanvas);
                    
                    // 도형 중심점 계산
                    if (element is Line l)
                    {
                        shapeCenter.X = (l.X1 + l.X2) / 2;
                        shapeCenter.Y = (l.Y1 + l.Y2) / 2;
                    }
                    else if (element is Canvas canvas && canvas.Children.Count > 0 && canvas.Children[0] is Line arrowLine)
                    {
                        // 화살표 (Canvas 안에 Line이 있는 경우)
                        shapeCenter.X = (arrowLine.X1 + arrowLine.X2) / 2;
                        shapeCenter.Y = (arrowLine.Y1 + arrowLine.Y2) / 2;
                    }
                    else
                    {
                        double left = Canvas.GetLeft(element);
                        double top = Canvas.GetTop(element);
                        if (double.IsNaN(left)) left = 0;
                        if (double.IsNaN(top)) top = 0;
                        shapeCenter.X = left + element.ActualWidth / 2;
                        shapeCenter.Y = top + element.ActualHeight / 2;
                    }
                    
                    rotationIndicator.CaptureMouse();
                    re.Handled = true;
                };
                
                rotationIndicator.MouseMove += (rs, re) =>
                {
                    if (isRotating)
                    {
                        Point currentPoint = re.GetPosition(EditorCanvas);
                        
                        // 각도 계산
                        double startAngle = Math.Atan2(rotationStartPoint.Y - shapeCenter.Y, rotationStartPoint.X - shapeCenter.X) * 180 / Math.PI;
                        double currentAngle = Math.Atan2(currentPoint.Y - shapeCenter.Y, currentPoint.X - shapeCenter.X) * 180 / Math.PI;
                        double deltaAngle = currentAngle - startAngle;
                        
                        currentRotation += deltaAngle;
                        rotationStartPoint = currentPoint;
                        
                        // 회전 적용
                        double centerX = 0, centerY = 0;
                        if (element is Line ln)
                        {
                            centerX = (ln.X1 + ln.X2) / 2;
                            centerY = (ln.Y1 + ln.Y2) / 2;
                        }
                        else if (element is Canvas canvas && canvas.Children.Count > 0 && canvas.Children[0] is Line arrowLine)
                        {
                            // 화살표 (Canvas 안에 Line이 있는 경우) - Line의 중심점을 회전 중심으로 사용
                            centerX = (arrowLine.X1 + arrowLine.X2) / 2;
                            centerY = (arrowLine.Y1 + arrowLine.Y2) / 2;
                        }
                        else
                        {
                            centerX = element.ActualWidth / 2;
                            centerY = element.ActualHeight / 2;
                        }
                        
                        if (element.RenderTransform == null || element.RenderTransform is MatrixTransform)
                        {
                            element.RenderTransform = new RotateTransform(currentRotation, centerX, centerY);
                        }
                        else if (element.RenderTransform is RotateTransform rt)
                        {
                            rt.Angle = currentRotation;
                            rt.CenterX = centerX;
                            rt.CenterY = centerY;
                        }
                        
                        // 각도 표시 제거 - 아이콘만 유지
                        re.Handled = true;
                    }
                };
                
                rotationIndicator.MouseLeftButtonUp += (rs, re) =>
                {
                    if (isRotating)
                    {
                        isRotating = false;
                        rotationIndicator.ReleaseMouseCapture();
                        re.Handled = true;
                    }
                };
                
                EditorCanvas.Children.Add(rotationIndicator);
            }
        }
        
        /// <summary>
        /// 도형 크기 조절 핸들 표시
        /// </summary>
        private void ShowResizeHandles(UIElement shape)
        {
            if (shape is FrameworkElement element && !(element is Line) && !(element is Canvas))
            {
                // 도형의 위치와 크기 가져오기
                double left = Canvas.GetLeft(element);
                double top = Canvas.GetTop(element);
                if (double.IsNaN(left)) left = 0;
                if (double.IsNaN(top)) top = 0;
                
                double width = element.ActualWidth > 0 ? element.ActualWidth : element.Width;
                double height = element.ActualHeight > 0 ? element.ActualHeight : element.Height;
                
                // 8개의 리사이즈 핸들 위치 (좌상, 상, 우상, 좌, 우, 좌하, 하, 우하)
                var handlePositions = new[]
                {
                    new { X = left, Y = top, Cursor = Cursors.SizeNWSE, Tag = "TopLeft" },
                    new { X = left + width / 2, Y = top, Cursor = Cursors.SizeNS, Tag = "Top" },
                    new { X = left + width, Y = top, Cursor = Cursors.SizeNESW, Tag = "TopRight" },
                    new { X = left, Y = top + height / 2, Cursor = Cursors.SizeWE, Tag = "Left" },
                    new { X = left + width, Y = top + height / 2, Cursor = Cursors.SizeWE, Tag = "Right" },
                    new { X = left, Y = top + height, Cursor = Cursors.SizeNESW, Tag = "BottomLeft" },
                    new { X = left + width / 2, Y = top + height, Cursor = Cursors.SizeNS, Tag = "Bottom" },
                    new { X = left + width, Y = top + height, Cursor = Cursors.SizeNWSE, Tag = "BottomRight" }
                };
                
                foreach (var pos in handlePositions)
                {
                    // 작은 원형 핸들 생성
                    Ellipse handle = new Ellipse
                    {
                        Width = 8,
                        Height = 8,
                        Fill = Brushes.White,
                        Stroke = new SolidColorBrush(Color.FromArgb(255, 59, 130, 246)),
                        StrokeThickness = 2,
                        Cursor = pos.Cursor,
                        Tag = new { Shape = shape, Position = pos.Tag }
                    };
                    
                    Canvas.SetLeft(handle, pos.X - 4);
                    Canvas.SetTop(handle, pos.Y - 4);
                    Canvas.SetZIndex(handle, 10000);
                    
                    // 리사이즈 기능 구현
                    Point resizeStart = new Point();
                    bool isResizing = false;
                    double originalLeft = 0, originalTop = 0, originalWidth = 0, originalHeight = 0;
                    
                    handle.MouseLeftButtonDown += (hs, he) =>
                    {
                        isResizing = true;
                        resizeStart = he.GetPosition(EditorCanvas);
                        originalLeft = Canvas.GetLeft(element);
                        originalTop = Canvas.GetTop(element);
                        if (double.IsNaN(originalLeft)) originalLeft = 0;
                        if (double.IsNaN(originalTop)) originalTop = 0;
                        originalWidth = element.ActualWidth > 0 ? element.ActualWidth : element.Width;
                        originalHeight = element.ActualHeight > 0 ? element.ActualHeight : element.Height;
                        
                        handle.CaptureMouse();
                        he.Handled = true;
                    };
                    
                    handle.MouseMove += (hs, he) =>
                    {
                        if (isResizing)
                        {
                            Point currentPoint = he.GetPosition(EditorCanvas);
                            double deltaX = currentPoint.X - resizeStart.X;
                            double deltaY = currentPoint.Y - resizeStart.Y;
                            
                            string position = pos.Tag;
                            double newLeft = originalLeft;
                            double newTop = originalTop;
                            double newWidth = originalWidth;
                            double newHeight = originalHeight;
                            
                            // 핸들 위치에 따라 크기 조절
                            switch (position)
                            {
                                case "TopLeft":
                                    newLeft = originalLeft + deltaX;
                                    newTop = originalTop + deltaY;
                                    newWidth = originalWidth - deltaX;
                                    newHeight = originalHeight - deltaY;
                                    break;
                                case "Top":
                                    newTop = originalTop + deltaY;
                                    newHeight = originalHeight - deltaY;
                                    break;
                                case "TopRight":
                                    newTop = originalTop + deltaY;
                                    newWidth = originalWidth + deltaX;
                                    newHeight = originalHeight - deltaY;
                                    break;
                                case "Left":
                                    newLeft = originalLeft + deltaX;
                                    newWidth = originalWidth - deltaX;
                                    break;
                                case "Right":
                                    newWidth = originalWidth + deltaX;
                                    break;
                                case "BottomLeft":
                                    newLeft = originalLeft + deltaX;
                                    newWidth = originalWidth - deltaX;
                                    newHeight = originalHeight + deltaY;
                                    break;
                                case "Bottom":
                                    newHeight = originalHeight + deltaY;
                                    break;
                                case "BottomRight":
                                    newWidth = originalWidth + deltaX;
                                    newHeight = originalHeight + deltaY;
                                    break;
                            }
                            
                            // 최소 크기 제한
                            if (newWidth < 10) newWidth = 10;
                            if (newHeight < 10) newHeight = 10;
                            
                            // 도형 크기 및 위치 업데이트
                            Canvas.SetLeft(element, newLeft);
                            Canvas.SetTop(element, newTop);
                            
                            if (element is System.Windows.Shapes.Rectangle rect)
                            {
                                rect.Width = newWidth;
                                rect.Height = newHeight;
                            }
                            else if (element is Ellipse ellipse)
                            {
                                ellipse.Width = newWidth;
                                ellipse.Height = newHeight;
                            }
                            else if (element is Polygon polygon)
                            {
                                // 삼각형 크기 조절
                                polygon.Points.Clear();
                                polygon.Points.Add(new Point(newWidth / 2, 0));
                                polygon.Points.Add(new Point(newWidth, newHeight));
                                polygon.Points.Add(new Point(0, newHeight));
                            }
                            
                            // 핸들과 회전 아이콘 위치 업데이트
                            UpdateResizeHandles(shape);
                            if (element is FrameworkElement fe)
                            {
                                UpdateRotationIndicatorPosition(fe);
                            }
                            
                            he.Handled = true;
                        }
                    };
                    
                    handle.MouseLeftButtonUp += (hs, he) =>
                    {
                        if (isResizing)
                        {
                            isResizing = false;
                            handle.ReleaseMouseCapture();
                            he.Handled = true;
                        }
                    };
                    
                    EditorCanvas.Children.Add(handle);
                }
            }
        }
        
        /// <summary>
        /// 리사이즈 핸들 위치 업데이트
        /// </summary>
        private void UpdateResizeHandles(UIElement shape)
        {
            if (shape is FrameworkElement element)
            {
                // 기존 핸들 찾아서 제거
                var existingHandles = EditorCanvas.Children.OfType<Ellipse>()
                    .Where(e => {
                        if (e.Tag == null) return false;
                        var tagType = e.Tag.GetType();
                        var shapeProperty = tagType.GetProperty("Shape");
                        return shapeProperty != null && shapeProperty.GetValue(e.Tag) == shape;
                    })
                    .ToList();
                
                foreach (var handle in existingHandles)
                {
                    EditorCanvas.Children.Remove(handle);
                }
                
                // 새 핸들 표시
                ShowResizeHandles(shape);
            }
        }
        
        /// <summary>
        /// 도형을 드래그로 이동할 수 있도록 만듦
        /// </summary>
        private void MakeShapeMovable(UIElement shape)
        {
            // ✅ Rectangle인 경우 리사이즈 Adorner 표시
            if (shape is System.Windows.Shapes.Rectangle rectangle)
            {
                SetupRectangleResizeAdorner(rectangle);
                return; // Rectangle은 리사이즈 Adorner가 이동도 처리
            }
            
            Point dragStart = new Point();
            bool isDragging = false;
            
            // 마우스 오버 시 이동 커서로 변경
            shape.MouseEnter += (s, e) =>
            {
                if (s is FrameworkElement element)
                {
                    element.Cursor = Cursors.SizeAll; // 이동 커서
                }
            };
            
            shape.MouseLeave += (s, e) =>
            {
                if (!isDragging && s is FrameworkElement element)
                {
                    element.Cursor = Cursors.Arrow;
                }
            };
            
            shape.MouseLeftButtonDown += (s, e) =>
            {
                isDragging = true;
                dragStart = e.GetPosition(EditorCanvas);
                
                if (s is UIElement element)
                {
                    element.CaptureMouse();
                    e.Handled = true;
                }
            };
            
            shape.MouseMove += (s, e) =>
            {
                if (isDragging && s is UIElement element)
                {
                    Point currentPos = e.GetPosition(EditorCanvas);
                    double deltaX = currentPos.X - dragStart.X;
                    double deltaY = currentPos.Y - dragStart.Y;
                    
                    // Line 도형은 X1, Y1, X2, Y2로 이동
                    if (element is Line line)
                    {
                        // ✅ 이미지 영역 경계 체크: Line의 모든 점이 이미지 내부에 있어야 함
                        // 각 방향을 개별적으로 체크하여 가능한 방향으로는 이동 허용
                        double imageWidth = _workingBitmap != null ? _workingBitmap.Width : EditorCanvas.ActualWidth;
                        double imageHeight = _workingBitmap != null ? _workingBitmap.Height : EditorCanvas.ActualHeight;
                        
                        // X 방향 이동 가능 여부 체크
                        double testX1 = line.X1 + deltaX;
                        double testX2 = line.X2 + deltaX;
                        bool canMoveX = testX1 >= 0 && testX1 <= imageWidth &&
                                       testX2 >= 0 && testX2 <= imageWidth;
                        
                        // Y 방향 이동 가능 여부 체크
                        double testY1 = line.Y1 + deltaY;
                        double testY2 = line.Y2 + deltaY;
                        bool canMoveY = testY1 >= 0 && testY1 <= imageHeight &&
                                       testY2 >= 0 && testY2 <= imageHeight;
                        
                        // 가능한 방향으로만 이동
                        if (canMoveX)
                        {
                            line.X1 += deltaX;
                            line.X2 += deltaX;
                        }
                        if (canMoveY)
                        {
                            line.Y1 += deltaY;
                            line.Y2 += deltaY;
                        }
                    }
                    // Canvas(화살표)는 내부 Line들의 좌표도 함께 업데이트
                    else if (element is Canvas canvas)
                    {
                        // ✅ 이미지 영역 경계 체크: 각 방향을 개별적으로 체크
                        double imageWidth = _workingBitmap != null ? _workingBitmap.Width : EditorCanvas.ActualWidth;
                        double imageHeight = _workingBitmap != null ? _workingBitmap.Height : EditorCanvas.ActualHeight;
                        
                        // X 방향 이동 가능 여부 체크 (모든 Line들이 X 방향으로 이동 가능한지)
                        bool canMoveX = true;
                        foreach (var child in canvas.Children)
                        {
                            if (child is Line arrowLine)
                            {
                                double testX1 = arrowLine.X1 + deltaX;
                                double testX2 = arrowLine.X2 + deltaX;
                                if (testX1 < 0 || testX1 > imageWidth || testX2 < 0 || testX2 > imageWidth)
                                {
                                    canMoveX = false;
                                    break;
                                }
                            }
                        }
                        
                        // Y 방향 이동 가능 여부 체크 (모든 Line들이 Y 방향으로 이동 가능한지)
                        bool canMoveY = true;
                        foreach (var child in canvas.Children)
                        {
                            if (child is Line arrowLine)
                            {
                                double testY1 = arrowLine.Y1 + deltaY;
                                double testY2 = arrowLine.Y2 + deltaY;
                                if (testY1 < 0 || testY1 > imageHeight || testY2 < 0 || testY2 > imageHeight)
                                {
                                    canMoveY = false;
                                    break;
                                }
                            }
                        }
                        
                        // 가능한 방향으로만 이동
                        if (canMoveX || canMoveY)
                        {
                            foreach (var child in canvas.Children)
                            {
                                if (child is Line arrowLine)
                                {
                                    if (canMoveX)
                                    {
                                        arrowLine.X1 += deltaX;
                                        arrowLine.X2 += deltaX;
                                    }
                                    if (canMoveY)
                                    {
                                        arrowLine.Y1 += deltaY;
                                        arrowLine.Y2 += deltaY;
                                    }
                                }
                            }
                        }
                    }
                    // 다른 도형은 Canvas.Left, Canvas.Top으로 이동
                    else
                    {
                        double currentLeft = Canvas.GetLeft(element);
                        double currentTop = Canvas.GetTop(element);
                        
                        // NaN 체크 (Canvas.Left/Top이 설정되지 않은 경우)
                        if (double.IsNaN(currentLeft)) currentLeft = 0;
                        if (double.IsNaN(currentTop)) currentTop = 0;
                        
                        double newLeft = currentLeft + deltaX;
                        double newTop = currentTop + deltaY;
                        
                        // ✅ 이미지 영역 경계 제한: 각 방향을 개별적으로 체크하여 가능한 방향으로는 이동 허용
                        double elementWidth = 0;
                        double elementHeight = 0;
                        
                        if (element is FrameworkElement fwElement)
                        {
                            elementWidth = fwElement.ActualWidth > 0 ? fwElement.ActualWidth : fwElement.Width;
                            elementHeight = fwElement.ActualHeight > 0 ? fwElement.ActualHeight : fwElement.Height;
                        }
                        
                        // 실제 이미지 크기 기준으로 경계 제한
                        double imageWidth = _workingBitmap != null ? _workingBitmap.Width : EditorCanvas.ActualWidth;
                        double imageHeight = _workingBitmap != null ? _workingBitmap.Height : EditorCanvas.ActualHeight;
                        
                        // 각 방향 개별 체크 및 적용
                        if (elementWidth > 0 && elementHeight > 0)
                        {
                            // X 방향 이동 가능 여부 체크
                            bool canMoveX = (newLeft >= 0 && newLeft + elementWidth <= imageWidth);
                            // Y 방향 이동 가능 여부 체크
                            bool canMoveY = (newTop >= 0 && newTop + elementHeight <= imageHeight);
                            
                            // 현재 위치를 기준으로 각 방향을 개별적으로 업데이트
                            double finalLeft = currentLeft;
                            double finalTop = currentTop;
                            
                            if (canMoveX)
                            {
                                finalLeft = newLeft;
                            }
                            else
                            {
                                // 경계를 벗어나면 경계에 맞춤
                                if (newLeft < 0) finalLeft = 0;
                                else if (newLeft + elementWidth > imageWidth) finalLeft = imageWidth - elementWidth;
                            }
                            
                            if (canMoveY)
                            {
                                finalTop = newTop;
                            }
                            else
                            {
                                // 경계를 벗어나면 경계에 맞춤
                                if (newTop < 0) finalTop = 0;
                                else if (newTop + elementHeight > imageHeight) finalTop = imageHeight - elementHeight;
                            }
                            
                            // 가능한 방향으로 이동 적용
                            Canvas.SetLeft(element, finalLeft);
                            Canvas.SetTop(element, finalTop);
                        }
                        else
                        {
                            // 크기를 알 수 없는 경우 각 방향 개별 체크
                            double finalLeft = currentLeft;
                            double finalTop = currentTop;
                            
                            if (newLeft >= 0 && newLeft <= imageWidth)
                                finalLeft = newLeft;
                            
                            if (newTop >= 0 && newTop <= imageHeight)
                                finalTop = newTop;
                            
                            Canvas.SetLeft(element, finalLeft);
                            Canvas.SetTop(element, finalTop);
                        }
                    }
                    
                    // 회전 아이콘도 함께 이동
                    if (element is FrameworkElement frameworkElement)
                    {
                        UpdateRotationIndicatorPosition(frameworkElement);
                        // UpdateResizeHandles(element); // 도형 제거로 주석 처리
                    }
                    
                    dragStart = currentPos;
                    e.Handled = true;
                }
            };
            
            shape.MouseLeftButtonUp += (s, e) =>
            {
                if (isDragging && s is UIElement element)
                {
                    isDragging = false;
                    element.ReleaseMouseCapture();
                    
                    if (s is FrameworkElement fe)
                    {
                        fe.Cursor = Cursors.SizeAll; // 마우스가 여전히 도형 위에 있으면 이동 커서 유지
                    }
                    
                    e.Handled = true;
                }
            };
        }
        
        /// <summary>
        /// Rectangle에 리사이즈 Adorner 설정 및 클릭 이벤트 처리
        /// </summary>
        private void SetupRectangleResizeAdorner(System.Windows.Shapes.Rectangle rectangle)
        {
            // 마우스 오버 시 이동 커서로 변경
            rectangle.MouseEnter += (s, e) =>
            {
                // ✅ Thumb 핸들 위에 있지 않을 때만 이동 커서 표시
                if (e.OriginalSource is System.Windows.Shapes.Rectangle && s is FrameworkElement element)
                {
                    element.Cursor = Cursors.SizeAll; // 이동 커서
                }
            };
            
            rectangle.MouseLeave += (s, e) =>
            {
                if (!_isMovingRectangle && s is FrameworkElement element)
                {
                    element.Cursor = Cursors.Arrow;
                }
            };
            
            // ✅ Rectangle 본체 클릭 시: Adorner 표시 + 이동 모드 시작
            rectangle.MouseLeftButtonDown += (s, e) =>
            {
                // ✅ Thumb 핸들을 클릭한 경우는 리사이즈 모드이므로 이동 모드로 진입하지 않음
                // (Thumb의 DragStarted 이벤트가 처리됨)
                if (e.OriginalSource is System.Windows.Controls.Primitives.Thumb)
                {
                    // 핸들 클릭은 리사이즈 모드 - 이벤트를 처리하지 않고 전달
                    return;
                }
                
                // ✅ Rectangle 본체 클릭: 이동 모드 시작
                _isMovingRectangle = true;
                _rectangleDragStart = e.GetPosition(EditorCanvas);
                
                // ✅ (필수) 이 도형을 '활성 도형'으로 등록 (Fill 버튼 적용용)
                _activeShape = rectangle;
                System.Diagnostics.Debug.WriteLine($"✅ Shape Activated: {_activeShape.GetType().Name}");
                FileLogger.Log($"✅ Shape Activated: {_activeShape.GetType().Name}");
                
                // ✅ Inspector Mode 활성화: 객체 선택 시 해당 객체 타입에 맞는 패널 표시
                _activeElement = rectangle;
                _isInspectorMode = true;
                UpdatePropertiesPanel(); // 패널 업데이트
                
                // 이미 선택된 Rectangle을 다시 클릭하면 Adorner 제거
                if (_selectedRectangle == rectangle && _currentRectangleAdorner != null)
                {
                    RemoveRectangleAdorner();
                    _selectedRectangle = null;
                    e.Handled = true;
                    return;
                }
                
                // 다른 Rectangle 선택 또는 새로 선택
                RemoveRectangleAdorner(); // 기존 Adorner 제거
                
                _selectedRectangle = rectangle;
                ShowRectangleAdorner(rectangle);
                
                // 마우스 캡처하여 이동 모드 유지
                rectangle.CaptureMouse();
                
                // ✅ LostFocus 이벤트 연결 (이미 연결되어 있으면 중복 방지)
                rectangle.LostFocus -= Shape_LostFocus;
                rectangle.LostFocus += Shape_LostFocus;
                
                // 포커스 설정 (LostFocus 이벤트가 발생하도록)
                rectangle.Focusable = true;
                rectangle.Focus();
                
                e.Handled = true;
            };
            
            // ✅ Rectangle 본체 드래그: 이동 처리
            rectangle.MouseMove += (s, e) =>
            {
                if (_isMovingRectangle && e.LeftButton == MouseButtonState.Pressed)
                {
                    Point currentPos = e.GetPosition(EditorCanvas);
                    double deltaX = currentPos.X - _rectangleDragStart.X;
                    double deltaY = currentPos.Y - _rectangleDragStart.Y;
                    
                    // 현재 위치 가져오기
                    double currentLeft = Canvas.GetLeft(rectangle);
                    double currentTop = Canvas.GetTop(rectangle);
                    
                    if (double.IsNaN(currentLeft)) currentLeft = 0;
                    if (double.IsNaN(currentTop)) currentTop = 0;
                    
                    double newLeft = currentLeft + deltaX;
                    double newTop = currentTop + deltaY;
                    
                    // ✅ 이미지 영역 경계 제한
                    double elementWidth = rectangle.ActualWidth > 0 ? rectangle.ActualWidth : rectangle.Width;
                    double elementHeight = rectangle.ActualHeight > 0 ? rectangle.ActualHeight : rectangle.Height;
                    
                    double imageWidth = _workingBitmap != null ? _workingBitmap.Width : EditorCanvas.ActualWidth;
                    double imageHeight = _workingBitmap != null ? _workingBitmap.Height : EditorCanvas.ActualHeight;
                    
                    // 각 방향 개별 체크
                    bool canMoveX = (newLeft >= 0 && newLeft + elementWidth <= imageWidth);
                    bool canMoveY = (newTop >= 0 && newTop + elementHeight <= imageHeight);
                    
                    double finalLeft = currentLeft;
                    double finalTop = currentTop;
                    
                    if (canMoveX)
                    {
                        finalLeft = newLeft;
                    }
                    else
                    {
                        if (newLeft < 0) finalLeft = 0;
                        else if (newLeft + elementWidth > imageWidth) finalLeft = imageWidth - elementWidth;
                    }
                    
                    if (canMoveY)
                    {
                        finalTop = newTop;
                    }
                    else
                    {
                        if (newTop < 0) finalTop = 0;
                        else if (newTop + elementHeight > imageHeight) finalTop = imageHeight - elementHeight;
                    }
                    
                    // ✅ 최적화 4: Math.Round 적용 (정수 좌표로 번쩍임 방지)
                    double roundedLeft = Math.Round(finalLeft);
                    double roundedTop = Math.Round(finalTop);
                    Canvas.SetLeft(rectangle, roundedLeft);
                    Canvas.SetTop(rectangle, roundedTop);
                    
                    // ✅ Adorner도 함께 업데이트 (도형과 핸들을 동일 프레임에 동시 업데이트)
                    if (_currentRectangleAdorner != null)
                    {
                        double rectWidth = rectangle.ActualWidth > 0 ? rectangle.ActualWidth : rectangle.Width;
                        double rectHeight = rectangle.ActualHeight > 0 ? rectangle.ActualHeight : rectangle.Height;
                        _currentRectangleAdorner.UpdatePositionsForNewBounds(new Rect(roundedLeft, roundedTop, Math.Round(rectWidth), Math.Round(rectHeight)));
                    }
                    
                    _rectangleDragStart = currentPos;
                    e.Handled = true;
                }
            };
            
            // ✅ Rectangle 본체 마우스 업: 이동 모드 종료
            rectangle.MouseLeftButtonUp += (s, e) =>
            {
                if (_isMovingRectangle)
                {
                    _isMovingRectangle = false;
                    rectangle.ReleaseMouseCapture();
                    
                    if (s is FrameworkElement element)
                    {
                        element.Cursor = Cursors.SizeAll; // 마우스가 여전히 Rectangle 위에 있으면 이동 커서 유지
                    }
                    
                    e.Handled = true;
                }
            };
        }
        
        /// <summary>
        /// Rectangle에 리사이즈 Adorner 표시
        /// </summary>
        private void ShowRectangleAdorner(System.Windows.Shapes.Rectangle rectangle)
        {
            var adornerLayer = AdornerLayer.GetAdornerLayer(EditorCanvas);
            if (adornerLayer == null) return;
            
            _currentRectangleAdorner = new RectangleResizeAdorner(rectangle, EditorCanvas);
            adornerLayer.Add(_currentRectangleAdorner);
        }
        
        /// <summary>
        /// Rectangle 리사이즈 Adorner 제거
        /// </summary>
        private void RemoveRectangleAdorner()
        {
            if (_currentRectangleAdorner != null)
            {
                var adornerLayer = AdornerLayer.GetAdornerLayer(EditorCanvas);
                if (adornerLayer != null)
                {
                    adornerLayer.Remove(_currentRectangleAdorner);
                }
                _currentRectangleAdorner = null;
            }
        }
        
        /// <summary>
        /// 이미지 경계 크기 반환 (RectangleResizeAdorner에서 사용)
        /// </summary>
        public System.Windows.Size GetImageBounds()
        {
            if (_workingBitmap != null)
            {
                return new System.Windows.Size(_workingBitmap.Width, _workingBitmap.Height);
            }
            return new System.Windows.Size(EditorCanvas.ActualWidth, EditorCanvas.ActualHeight);
        }
        
        /// <summary>
        /// Rectangle 이동 모드 종료 (리사이즈 모드 시작 시 호출)
        /// </summary>
        public void EndRectangleMoveMode()
        {
            _isMovingRectangle = false;
            if (_selectedRectangle != null)
            {
                _selectedRectangle.ReleaseMouseCapture();
            }
        }
        
        /// <summary>
        /// 텍스트 박스에 삭제 버튼 표시
        /// </summary>
        private void ShowDeleteButton(UIElement shape, TextBlock deleteButton)
        {
            if (shape is FrameworkElement element)
            {
                // Dispatcher를 사용하여 레이아웃이 완료된 후 위치 설정
                Dispatcher.InvokeAsync(() =>
                {
                    double left = Canvas.GetLeft(element);
                    double top = Canvas.GetTop(element);
                    if (double.IsNaN(left)) left = 0;
                    if (double.IsNaN(top)) top = 0;
                    
                    // 우측 상단 꼭짓점에 배치 (약간 밖으로)
                    double iconX = left + element.ActualWidth - 5;
                    double iconY = top - 25;
                    
                    Canvas.SetLeft(deleteButton, iconX);
                    Canvas.SetTop(deleteButton, iconY);
                }, System.Windows.Threading.DispatcherPriority.Loaded);
                
                EditorCanvas.Children.Add(deleteButton);
            }
        }
        
        /// <summary>
        /// 회전 아이콘의 위치를 도형에 맞춰 업데이트
        /// </summary>
        private void UpdateRotationIndicatorPosition(FrameworkElement shape)
        {
            // 이 도형에 연결된 회전 아이콘 찾기
            var rotationIndicator = EditorCanvas.Children.OfType<TextBlock>()
                .FirstOrDefault(tb => tb.Tag == shape && tb.Text.Contains("⟲"));
            
            if (rotationIndicator != null)
            {
                double iconX = 0, iconY = 0;
                
                if (shape is Line line)
                {
                    // 선의 중앙점 (회전 고려)
                    double centerX = (line.X1 + line.X2) / 2;
                    double centerY = (line.Y1 + line.Y2) / 2;
                    
                    // 회전 변환을 고려하여 상단 위치 계산
                    var transform = line.RenderTransform as RotateTransform;
                    if (transform != null)
                    {
                        double angle = transform.Angle * Math.PI / 180.0;
                        // 중앙에서 위쪽으로 25px 떨어진 위치 (회전 적용)
                        iconX = centerX - 25 * Math.Sin(angle) - 8;
                        iconY = centerY - 25 * Math.Cos(angle) - 8;
                    }
                    else
                    {
                        iconX = centerX - 8;
                        iconY = Math.Min(line.Y1, line.Y2) - 25;
                    }
                }
                else if (shape is Canvas canvas && canvas.Children.Count > 0 && canvas.Children[0] is Line arrowLine)
                {
                    // 화살표 (Canvas 안에 Line이 있는 경우)
                    double centerX = (arrowLine.X1 + arrowLine.X2) / 2;
                    double centerY = (arrowLine.Y1 + arrowLine.Y2) / 2;
                    
                    // 회전 변환을 고려하여 상단 위치 계산
                    var transform = canvas.RenderTransform as RotateTransform;
                    if (transform != null)
                    {
                        double angle = transform.Angle * Math.PI / 180.0;
                        // 중앙에서 위쪽으로 25px 떨어진 위치 (회전 적용)
                        iconX = centerX - 25 * Math.Sin(angle) - 8;
                        iconY = centerY - 25 * Math.Cos(angle) - 8;
                    }
                    else
                    {
                        iconX = centerX - 8;
                        iconY = Math.Min(arrowLine.Y1, arrowLine.Y2) - 25;
                    }
                }
                else
                {
                    double left = Canvas.GetLeft(shape);
                    double top = Canvas.GetTop(shape);
                    if (double.IsNaN(left)) left = 0;
                    if (double.IsNaN(top)) top = 0;
                    
                    double width = shape.ActualWidth > 0 ? shape.ActualWidth : shape.Width;
                    double height = shape.ActualHeight > 0 ? shape.ActualHeight : shape.Height;
                    
                    // 도형의 중앙점
                    double centerX = left + width / 2;
                    double centerY = top + height / 2;
                    
                    // 회전 변환을 고려하여 상단 위치 계산
                    var transform = shape.RenderTransform as RotateTransform;
                    if (transform != null)
                    {
                        double angle = transform.Angle * Math.PI / 180.0;
                        // 중앙에서 위쪽으로 25px 떨어진 위치 (회전 적용)
                        iconX = centerX - 25 * Math.Sin(angle) - 8;
                        iconY = centerY - 25 * Math.Cos(angle) - 8;
                    }
                    else
                    {
                        iconX = centerX - 8;
                        iconY = top - 25;
                    }
                }
                
                Canvas.SetLeft(rotationIndicator, iconX);
                Canvas.SetTop(rotationIndicator, iconY);
                
                // 삭제 버튼 위치도 업데이트 (우측 상단 꼭짓점)
                var deleteButton = EditorCanvas.Children.OfType<TextBlock>()
                    .FirstOrDefault(tb => tb.Tag?.ToString() == "DeleteButton" && 
                                         EditorCanvas.Children.OfType<TextBlock>()
                                         .Any(r => r.Tag == shape && r.Text.Contains("⟲")));
                
                if (deleteButton != null)
                {
                    double left = Canvas.GetLeft(shape);
                    double top = Canvas.GetTop(shape);
                    if (double.IsNaN(left)) left = 0;
                    if (double.IsNaN(top)) top = 0;
                    
                    // 우측 상단 꼭짓점에 배치
                    Canvas.SetLeft(deleteButton, left + shape.ActualWidth - 5);
                    Canvas.SetTop(deleteButton, top - 25);
                }
            }
        }
        
        private void FinishTextEditing()
        {
            if (_activeTextBox == null)
                return;
            
            if (!string.IsNullOrWhiteSpace(_activeTextBox.Text))
            {
                // TextBlock을 Border로 감싸서 이동 가능하게 만들기
                var textBlock = new TextBlock
                {
                    Text = _activeTextBox.Text,
                    FontSize = _activeTextBox.FontSize,
                    FontWeight = _activeTextBox.FontWeight,
                    FontStyle = _activeTextBox.FontStyle,
                    Foreground = _activeTextBox.Foreground,  // 텍스트 박스의 색상 유지 (기본값은 흰색)
                    Background = null,
                    Padding = new Thickness(5),
                    TextWrapping = TextWrapping.Wrap
                };
                
                // ✅ 텍스트 Stroke (테두리) 효과 추가 (업계 표준 - 흰색 글자 + 검은색 테두리 조합)
                // 이 조합은 방송 자막의 국제 표준으로, 모든 배경에서 100% 가독성 보장
                // Stroke 색상은 _textStrokeColor 변수에서 가져옴 (기본값: 검은색 #000000)
                textBlock.Effect = new System.Windows.Media.Effects.DropShadowEffect
                {
                    Color = _textStrokeColor,       // Stroke 색상 (기본값: 검은색 #000000)
                    Direction = 0,                   // 방향 (사용하지 않음)
                    ShadowDepth = 0,                 // 오프셋 없음 (테두리만)
                    BlurRadius = 1.0,                // 1px 블러 (테두리 두께)
                    Opacity = 1.0                    // 완전 불투명
                };
                
                // ✅ 텍스트 위치 가져오기
                double textLeft = Canvas.GetLeft(_activeTextBox);
                double textTop = Canvas.GetTop(_activeTextBox);
                if (double.IsNaN(textLeft)) textLeft = 0;
                if (double.IsNaN(textTop)) textTop = 0;
                
                // 실제 이미지 크기 기준으로 경계 제한
                double imageWidth = _workingBitmap != null ? _workingBitmap.Width : EditorCanvas.ActualWidth;
                double imageHeight = _workingBitmap != null ? _workingBitmap.Height : EditorCanvas.ActualHeight;
                
                // ✅ 사용 가능한 최대 너비 계산 (이미지 경계 고려)
                double maxAvailableWidth = imageWidth - textLeft - 10; // 여유 공간 10px
                if (maxAvailableWidth < 100) maxAvailableWidth = 100; // 최소 너비 보장
                
                // ✅ 이미지 경계 내에서 텍스트 크기 측정 (줄바꿈 고려)
                textBlock.Measure(new System.Windows.Size(maxAvailableWidth, double.PositiveInfinity));
                double textWidth = Math.Min(textBlock.DesiredSize.Width, maxAvailableWidth);
                double textHeight = textBlock.DesiredSize.Height;
                
                // ✅ 텍스트가 이미지 경계를 넘지 않도록 크기 제한
                if (textWidth > maxAvailableWidth) textWidth = maxAvailableWidth;
                if (textLeft + textWidth > imageWidth)
                {
                    textWidth = imageWidth - textLeft;
                    if (textWidth < 0) textWidth = 0;
                }
                if (textTop + textHeight > imageHeight)
                {
                    textHeight = imageHeight - textTop;
                    if (textHeight < 0) textHeight = 0;
                }
                
                // Grid로 텍스트를 배치
                var grid = new Grid
                {
                    Width = textWidth,
                    Height = textHeight,
                    Background = Brushes.Transparent
                };
                
                // TextBlock을 Grid에 직접 추가
                grid.Children.Add(textBlock);
                
                // 삭제 버튼 (회전 아이콘 옆, 상단 가로 배치)
                var deleteButton = new TextBlock
                {
                    Text = "✕",
                    FontSize = 24,  // 회전 아이콘과 같은 크기
                    FontWeight = FontWeights.Bold,
                    Foreground = Brushes.Red,
                    Background = Brushes.Transparent,
                    Cursor = Cursors.Hand,
                    Tag = "DeleteButton"  // 구분용 태그
                };
                
                // 삭제 버튼 클릭 이벤트
                deleteButton.MouseLeftButtonDown += (s, e) =>
                {
                    EditorCanvas.Children.Remove(grid);
                    // 회전 아이콘도 제거
                    var rotationIcon = EditorCanvas.Children.OfType<TextBlock>()
                        .FirstOrDefault(tb => tb.Tag == grid && tb.Text.Contains("⟲"));
                    if (rotationIcon != null)
                    {
                        EditorCanvas.Children.Remove(rotationIcon);
                    }
                    SaveState();
                    e.Handled = true;
                };
                
                // deleteButton은 Canvas에 직접 추가됨 (ShowDeleteButton에서 처리)
                
                // Grid 호버 시 이동 커서
                grid.MouseEnter += (s, e) =>
                {
                    grid.Cursor = Cursors.SizeAll;
                };
                
                grid.MouseLeave += (s, e) =>
                {
                    grid.Cursor = Cursors.Arrow;
                };
                
                // 텍스트 더블클릭 시 수정 모드
                textBlock.MouseLeftButtonDown += (s, e) =>
                {
                    if (e.ClickCount == 2)
                    {
                        // 텍스트 수정 모드 진입 - 오른쪽 패널 표시
                        System.Diagnostics.Debug.WriteLine("🔄 Text double-click: Entering edit mode");
                        FileLogger.Log("🔄 Text double-click: Entering edit mode");
                        _currentTool = "Text";
                        
                        // ✅ 텍스트의 실제 속성을 속성 패널에 반영
                        _fontSize = textBlock.FontSize;
                        if (FontSizeSlider != null)
                        {
                            FontSizeSlider.Value = _fontSize;
                        }
                        if (FontSizeTextBox != null)
                        {
                            FontSizeTextBox.Text = $"{(int)_fontSize}";
                        }
                        // FontPreview 제거됨
                        
                        // ✅ 텍스트의 실제 색상을 현재 색상으로 설정
                        if (textBlock.Foreground is SolidColorBrush brush)
                        {
                            _currentColor = brush.Color;
                            _currentBrush = brush;
                            
                            // ✅ Stroke 색상 스와치 업데이트
                            UpdateStrokeColorSwatch();
                        }
                        
                        UpdatePropertiesPanel();
                        
                        // 수정 모드로 전환
                        var editBox = new TextBox
                        {
                            Text = textBlock.Text,
                            Width = double.NaN,  // Auto 크기
                            Height = double.NaN,  // Auto 크기
                            MinWidth = Math.Max(100, grid.ActualWidth),  // Grid 크기를 최소값으로
                            MinHeight = Math.Max(30, grid.ActualHeight),
                            FontSize = textBlock.FontSize,
                            FontWeight = textBlock.FontWeight,
                            FontStyle = textBlock.FontStyle,
                            Foreground = textBlock.Foreground,
                            Background = null,
                    BorderThickness = new Thickness(2),
                            BorderBrush = new SolidColorBrush(Color.FromArgb(150, 59, 130, 246)),
                            Padding = new Thickness(5),
                            TextWrapping = TextWrapping.Wrap,
                            AcceptsReturn = false, // Enter로 확정
                            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
                            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
                            Cursor = Cursors.IBeam
                        };
                        
                        // ✅ 활성 텍스트박스 설정 (색상/크기 변경이 작동하도록)
                        _activeTextBox = editBox;
                        System.Diagnostics.Debug.WriteLine($"✅ Edit mode activated: _activeTextBox set, FontSize={_fontSize}, Color={_currentColor}");
                        FileLogger.Log($"✅ Edit mode activated: _activeTextBox set, FontSize={_fontSize}, Color={_currentColor}");
                        
                        double left = Canvas.GetLeft(grid);
                        double top = Canvas.GetTop(grid);
                        if (double.IsNaN(left)) left = 0;
                        if (double.IsNaN(top)) top = 0;
                        
                        Canvas.SetLeft(editBox, left);
                        Canvas.SetTop(editBox, top);
                        
                        // 키보드 이벤트 추가
                        editBox.PreviewKeyDown += (sender, keyArgs) =>
                        {
                            if (keyArgs.Key == Key.Enter)
                            {
                                if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
                                {
                                    // Shift+Enter: 줄바꿈
                                    int caretIndex = editBox.CaretIndex;
                                    editBox.Text = editBox.Text.Insert(caretIndex, Environment.NewLine);
                                    editBox.CaretIndex = caretIndex + Environment.NewLine.Length;
                                    
                                    // 줄바꿈 후 즉시 박스 크기 업데이트 (Dispatcher를 통해 UI 업데이트 보장)
                                    Dispatcher.Invoke(() =>
                                    {
                                        if (!string.IsNullOrEmpty(editBox.Text))
                                        {
                                            var formattedText = new FormattedText(
                                                editBox.Text,
                                                System.Globalization.CultureInfo.CurrentCulture,
                                                FlowDirection.LeftToRight,
                                                new Typeface(editBox.FontFamily, editBox.FontStyle, editBox.FontWeight, editBox.FontStretch),
                                                editBox.FontSize,
                                                editBox.Foreground,
                                                VisualTreeHelper.GetDpi(this).PixelsPerDip);
                                            
                                            editBox.Width = Math.Max(editBox.MinWidth, formattedText.Width + 20);
                                            editBox.Height = Math.Max(editBox.MinHeight, formattedText.Height + 20);
                                            
                                            // 아이콘 위치도 즉시 업데이트
                                            // 아이콘 위치도 업데이트 (회전 아이콘 제거)
                                            var deleteBtn = EditorCanvas.Children.OfType<TextBlock>()
                                                .FirstOrDefault(tb => tb.Tag?.ToString() == "DeleteButton_" + editBox.GetHashCode());
                                            
                                            if (deleteBtn != null)
                                            {
                                                UpdateTextBoxIconsPosition(editBox, null, deleteBtn);
                                            }
                                        }
                                    }, System.Windows.Threading.DispatcherPriority.Render);
                                    
                                    keyArgs.Handled = true;
                                }
                                else
                                {
                                    // Enter: 확정 전에 아이콘 제거
                                    var iconsToRemove = EditorCanvas.Children.OfType<TextBlock>()
                                        .Where(tb => tb.Tag == editBox || (tb.Tag?.ToString() == "DeleteButton_" + editBox.GetHashCode()))
                                        .ToList();
                                    foreach (var icon in iconsToRemove)
                                    {
                                        EditorCanvas.Children.Remove(icon);
                                    }
                                    FinishTextEditing();
                                    // 텍스트 수정 완료 후 도구 초기화
                                    _currentTool = "";
                                    UpdatePropertiesPanel();
                                    keyArgs.Handled = true;
                                }
                            }
                            else if (keyArgs.Key == Key.Escape)
                            {
                                // ESC: 원래 텍스트로 복구하고 아이콘 제거
                                var iconsToRemove = EditorCanvas.Children.OfType<TextBlock>()
                                    .Where(tb => tb.Tag == editBox || (tb.Tag?.ToString() == "DeleteButton_" + editBox.GetHashCode()))
                                    .ToList();
                                foreach (var icon in iconsToRemove)
                                {
                                    EditorCanvas.Children.Remove(icon);
                                }
                                editBox.Text = textBlock.Text;
                                FinishTextEditing();
                                // 텍스트 수정 취소 후 도구 초기화
                                _currentTool = "";
                                UpdatePropertiesPanel();
                                keyArgs.Handled = true;
                            }
                        };
                        
                        // 텍스트 변경 시 크기 자동 조정
                        editBox.TextChanged += (sender, args) =>
                        {
                            var tb = sender as TextBox;
                            if (tb != null && !string.IsNullOrEmpty(tb.Text))
                            {
                                var formattedText = new FormattedText(
                                    tb.Text,
                                    System.Globalization.CultureInfo.CurrentCulture,
                                    FlowDirection.LeftToRight,
                                    new Typeface(tb.FontFamily, tb.FontStyle, tb.FontWeight, tb.FontStretch),
                                    tb.FontSize,
                                    tb.Foreground,
                                    VisualTreeHelper.GetDpi(this).PixelsPerDip);
                                
                                // ✅ 이미지 영역을 벗어나지 않도록 MaxWidth 자동 조정 (자동 줄바꿈)
                                double textLeft = Canvas.GetLeft(tb);
                                double textTop = Canvas.GetTop(tb);
                                if (double.IsNaN(textLeft)) textLeft = 0;
                                if (double.IsNaN(textTop)) textTop = 0;
                                
                                double imageWidth = _workingBitmap != null ? _workingBitmap.Width : EditorCanvas.ActualWidth;
                                double imageHeight = _workingBitmap != null ? _workingBitmap.Height : EditorCanvas.ActualHeight;
                                
                                // 텍스트가 이미지 경계를 넘으면 MaxWidth를 조정하여 자동 줄바꿈 발생
                                double maxAvailableWidth = imageWidth - textLeft - 20; // 여유 공간 20px
                                if (maxAvailableWidth > 0)
                                {
                                    tb.MaxWidth = maxAvailableWidth;
                                    // TextWrapping이 이미 Wrap로 설정되어 있으므로 자동으로 줄바꿈됨
                                }
                                
                                tb.Width = Math.Max(tb.MinWidth, formattedText.Width + 20);
                                tb.Height = Math.Max(tb.MinHeight, formattedText.Height + 20);
                            }
                        };
                        
                        EditorCanvas.Children.Remove(grid);
                        EditorCanvas.Children.Add(editBox);
                        // ✅ _activeTextBox는 이미 위에서 설정됨 (라인 3877)
                        
                        // FontSize 변경 감지 핸들러 연결
                        AttachFontSizeChangeHandler(editBox);
                        
                        editBox.Focus();
                        editBox.SelectAll();
                        
                        // 텍스트 더블클릭 시 전체 선택
                        editBox.MouseDoubleClick += (sender, args) =>
                        {
                            if (editBox != null)
                            {
                                editBox.SelectAll();
                                args.Handled = true;
                            }
                        };
                        
                        // X 표시와 회전 아이콘 표시
                        ShowTextBoxIcons(editBox);
                        
                        // 다른 곳 클릭 시 확정
                        editBox.LostFocus += (sender, args) =>
                        {
                            // ✅ 플래그가 설정되어 있으면 LostFocus 무시 (속성 패널 조작 중)
                            if (_ignoreLostFocus)
                            {
                                // 플래그 유지 (속성 패널 이벤트 핸들러에서 해제)
                                // 포커스는 속성 패널 이벤트 핸들러에서 복원됨
                                System.Diagnostics.Debug.WriteLine("🔇 LostFocus ignored due to _ignoreLostFocus flag");
                                FileLogger.Log("🔇 LostFocus ignored due to _ignoreLostFocus flag");
                                return;
                            }
                            
                            // ✅ LostFocus 이벤트를 지연 처리하여 속성 패널 버튼 클릭인지 확인
                            Dispatcher.BeginInvoke(new Action(() =>
                            {
                                // Dispatcher 지연 처리 중에도 _activeTextBox가 여전히 같은 editBox인지 확인
                                if (_activeTextBox == editBox)
                                {
                                    // 포커스를 받을 새 요소가 있는지 확인 (속성 패널 버튼 등)
                                    var focusedElement = Keyboard.FocusedElement as DependencyObject;
                                    bool isPropertiesPanelElement = false;
                                    
                                    if (focusedElement != null)
                                    {
                                        // VisualTreeHelper를 사용하여 PenColorPanel, FontSizeSlider, PenStrokeWidthSlider의 자식인지 확인
                                        var parent = VisualTreeHelper.GetParent(focusedElement);
                                        while (parent != null)
                                        {
                                            // 새로운 패널 이름 사용
                                            var penPanel = this.FindName("PenPropertiesPanel") as DependencyObject;
                                            var textPanel = this.FindName("TextPropertiesPanel") as DependencyObject;
                                            var shapePanel = this.FindName("ShapePropertiesPanel") as DependencyObject;
                                            if (parent == penPanel || parent == textPanel || parent == shapePanel || 
                                                parent == FontSizeSlider || parent == PenStrokeWidthSlider)
                                            {
                                                isPropertiesPanelElement = true;
                                                break;
                                            }
                                            parent = VisualTreeHelper.GetParent(parent);
                                        }
                                    }
                                    
                                    // 속성 패널 요소가 아닌 경우에만 편집 종료
                                    if (!isPropertiesPanelElement)
                                    {
                                        // 아이콘 제거
                                        var iconsToRemove = EditorCanvas.Children.OfType<TextBlock>()
                                            .Where(tb => tb.Tag == editBox || (tb.Tag?.ToString() == "DeleteButton_" + editBox.GetHashCode()))
                                            .ToList();
                                        foreach (var icon in iconsToRemove)
                                        {
                                            EditorCanvas.Children.Remove(icon);
                                        }
                                        
                                        FinishTextEditing();
                                    }
                                    else
                                    {
                                        // 속성 패널 버튼 클릭 시 포커스를 다시 editBox로 복원하여 편집 모드 유지
                                        editBox.Focus();
                                    }
                                }
                            }), DispatcherPriority.Loaded);
                        };
                        
                        e.Handled = true;
                    }
                };
                
                // Grid에 이동 가능하도록 설정
                MakeShapeMovable(grid);
                
                // ✅ 텍스트 완성 시 위치를 이미지 영역 내부로 조정 (위에서 계산된 textWidth, textHeight, textLeft, textTop 사용)
                // 텍스트가 이미지 영역을 벗어나지 않도록 위치 최종 조정
                if (textLeft + textWidth > imageWidth)
                {
                    textLeft = Math.Max(0, imageWidth - textWidth);
                }
                if (textTop + textHeight > imageHeight)
                {
                    textTop = Math.Max(0, imageHeight - textHeight);
                }
                if (textLeft < 0) textLeft = 0;
                if (textTop < 0) textTop = 0;
                
                Canvas.SetLeft(grid, textLeft);
                Canvas.SetTop(grid, textTop);
                
                SaveState();
                EditorCanvas.Children.Add(grid);
                
                // 완성된 텍스트는 회전 아이콘과 X 표시를 표시하지 않음
                // 더블클릭으로 수정 모드에 진입할 때만 표시
            }
            
            EditorCanvas.Children.Remove(_activeTextBox);
            _activeTextBox = null;
            
            // 텍스트 편집 완료
            
            // 텍스트 도구를 1회용으로: 텍스트 완성 후 자동으로 선택 모드로 전환
            SwitchToSelectionMode();
        }
        
        /// <summary>
        /// 선택 모드로 전환 (아무 도구도 선택하지 않은 상태)
        /// </summary>
        private void SwitchToSelectionMode()
        {
            UnhighlightAllTools();
            _currentTool = "";
            
            if (CurrentToolText != null)
                CurrentToolText.Text = "Selected tool: None";
            if (StatusText != null)
                StatusText.Text = "Select a tool to start editing";
            
            UpdatePropertiesPanel();
        }
        
        private void TextBorder_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_currentTool == "Text" || string.IsNullOrEmpty(_currentTool))
            {
                var border = sender as Border;
                if (border != null)
                {
                    // 이전 선택 해제
                    if (_selectedTextBorder != null)
                    {
                        _selectedTextBorder.BorderBrush = Brushes.Transparent;
                    }
                    
                    // 새로운 텍스트 선택
                    _selectedTextBorder = border;
                    _selectedTextBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(59, 130, 246));
                    
                    // ✅ Inspector Mode 활성화: 텍스트 객체 선택 시 TextPropertiesPanel 표시
                    _activeElement = border;
                    _isInspectorMode = true;
                    UpdatePropertiesPanel(); // 패널 업데이트
                    
                    // 드래그 시작
                    _isDraggingText = true;
                    _textDragStart = e.GetPosition(EditorCanvas);
                    border.CaptureMouse();
                    e.Handled = true;
                    
                    // 선택된 텍스트의 속성 반영
                    var textBlock = border.Child as TextBlock;
                    if (textBlock != null && FontSizeSlider != null)
                    {
                        FontSizeSlider.Value = textBlock.FontSize;
                        if (textBlock.Foreground is SolidColorBrush brush)
                        {
                            _currentBrush = brush;
                            _currentColor = brush.Color;
                        }
                    }
                }
            }
        }
        
        private void TextBorder_MouseMove(object sender, MouseEventArgs e)
        {
            if (_isDraggingText && sender is Border border)
            {
                Point currentPos = e.GetPosition(EditorCanvas);
                double deltaX = currentPos.X - _textDragStart.X;
                double deltaY = currentPos.Y - _textDragStart.Y;
                
                double currentLeft = Canvas.GetLeft(border);
                double currentTop = Canvas.GetTop(border);
                if (double.IsNaN(currentLeft)) currentLeft = 0;
                if (double.IsNaN(currentTop)) currentTop = 0;
                
                double newLeft = currentLeft + deltaX;
                double newTop = currentTop + deltaY;
                
                // ✅ 이미지 영역 밖으로 나가지 못하도록 제한
                double borderWidth = border.ActualWidth > 0 ? border.ActualWidth : border.Width;
                double borderHeight = border.ActualHeight > 0 ? border.ActualHeight : border.Height;
                
                if (borderWidth <= 0) borderWidth = 100; // 기본값
                if (borderHeight <= 0) borderHeight = 30; // 기본값
                
                // ✅ 각 방향을 개별적으로 체크하여 가능한 방향으로는 이동 허용
                double imageWidth = _workingBitmap != null ? _workingBitmap.Width : EditorCanvas.ActualWidth;
                double imageHeight = _workingBitmap != null ? _workingBitmap.Height : EditorCanvas.ActualHeight;
                
                // X 방향 이동 가능 여부 체크
                bool canMoveX = (newLeft >= 0 && newLeft + borderWidth <= imageWidth);
                // Y 방향 이동 가능 여부 체크
                bool canMoveY = (newTop >= 0 && newTop + borderHeight <= imageHeight);
                
                // 현재 위치를 기준으로 각 방향을 개별적으로 업데이트
                double finalLeft = currentLeft;
                double finalTop = currentTop;
                
                if (canMoveX)
                {
                    finalLeft = newLeft;
                }
                else
                {
                    // 경계를 벗어나면 경계에 맞춤
                    if (newLeft < 0) finalLeft = 0;
                    else if (newLeft + borderWidth > imageWidth) finalLeft = imageWidth - borderWidth;
                }
                
                if (canMoveY)
                {
                    finalTop = newTop;
                }
                else
                {
                    // 경계를 벗어나면 경계에 맞춤
                    if (newTop < 0) finalTop = 0;
                    else if (newTop + borderHeight > imageHeight) finalTop = imageHeight - borderHeight;
                }
                
                Canvas.SetLeft(border, finalLeft);
                Canvas.SetTop(border, finalTop);
                
                _textDragStart = currentPos;
                e.Handled = true;
            }
        }
        
        private void TextBorder_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (_isDraggingText && sender is Border border)
            {
                _isDraggingText = false;
                border.ReleaseMouseCapture();
                SaveState();
                e.Handled = true;
            }
        }
        
        private void FontSizeSlider_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            // ✅ PreviewMouseDown에서 플래그를 먼저 설정하여 LostFocus가 발생하기 전에 무시하도록 함
            if (_activeTextBox != null)
            {
                System.Diagnostics.Debug.WriteLine("📏 FontSizeSlider PreviewMouseDown: Setting _ignoreLostFocus flag");
                FileLogger.Log("📏 FontSizeSlider PreviewMouseDown: Setting _ignoreLostFocus flag");
                _ignoreLostFocus = true;
            }
        }
        
        private void FontSizeSlider_MouseUp(object sender, MouseButtonEventArgs e)
        {
            // ✅ 드래그가 끝나면 포커스를 복원하고 플래그 해제
            if (_activeTextBox != null)
            {
                System.Diagnostics.Debug.WriteLine("📏 FontSizeSlider MouseUp: Restoring focus and clearing flag");
                FileLogger.Log("📏 FontSizeSlider MouseUp: Restoring focus and clearing flag");
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (_activeTextBox != null && _activeTextBox.IsLoaded)
                    {
                        _activeTextBox.Focus();
                    }
                    // 플래그는 포커스 복원 후 약간 지연해서 해제 (LostFocus 이벤트가 처리될 시간 확보)
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        _ignoreLostFocus = false;
                    }), DispatcherPriority.Input);
                }), DispatcherPriority.Input);
            }
        }
        
        private void FontSizeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            _fontSize = e.NewValue;
            
            // ✅ TextBox 업데이트 (양방향 바인딩)
            if (FontSizeTextBox != null)
            {
                FontSizeTextBox.TextChanged -= FontSizeTextBox_TextChanged; // 이벤트 무한 루프 방지
                FontSizeTextBox.Text = $"{(int)_fontSize}";
                FontSizeTextBox.TextChanged += FontSizeTextBox_TextChanged;
            }
            
            // FontPreview 제거됨
            
            // 선택된 텍스트가 있으면 크기 변경
            if (_selectedTextBorder != null && _selectedTextBorder.Child is TextBlock textBlock)
            {
                textBlock.FontSize = e.NewValue;
            }
            
            // 활성 텍스트박스가 있으면 크기 변경
            if (_activeTextBox != null)
            {
                System.Diagnostics.Debug.WriteLine($"📏 FontSizeSlider changed: _activeTextBox exists, setting size to {e.NewValue}");
                FileLogger.Log($"📏 FontSizeSlider changed: _activeTextBox exists, setting size to {e.NewValue}");
                // ✅ PreviewMouseDown에서 이미 플래그가 설정되어 있음
                _activeTextBox.FontSize = e.NewValue;
            }
        }
        
        private void ColorButton_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            // ✅ PreviewMouseDown에서 플래그를 먼저 설정하여 LostFocus가 발생하기 전에 무시하도록 함
            if (_activeTextBox != null)
            {
                System.Diagnostics.Debug.WriteLine("🎨 ColorButton PreviewMouseDown: Setting _ignoreLostFocus flag");
                FileLogger.Log("🎨 ColorButton PreviewMouseDown: Setting _ignoreLostFocus flag");
                _ignoreLostFocus = true;
            }
        }
        
        private void ColorButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.Tag is string colorHex)
            {
                _currentColor = (Color)System.Windows.Media.ColorConverter.ConvertFromString(colorHex);
                _currentBrush = new SolidColorBrush(_currentColor);
                _currentBrush.Opacity = _strokeOpacity;
                
                // ✅ Stroke 색상 스와치 업데이트
                UpdateStrokeColorSwatch();
                
                // 선택된 버튼 하이라이트
                button.BorderBrush = new SolidColorBrush(Color.FromRgb(59, 130, 246));
                button.BorderThickness = new Thickness(3);
                
                // ✅ Stroke 색상 스와치 업데이트
                UpdateStrokeColorSwatch();
                
                // 펜 두께 미리보기 업데이트
                UpdatePenStrokePreview();
                
                // FontPreview 제거됨
                
                // 선택된 텍스트가 있으면 색상 변경
                if (_selectedTextBorder != null && _selectedTextBorder.Child is TextBlock textBlock)
                {
                    textBlock.Foreground = _currentBrush;
                }
                
                // 활성 텍스트박스가 있으면 색상 변경
                if (_activeTextBox != null)
                {
                    System.Diagnostics.Debug.WriteLine($"🎨 ColorButton clicked: _activeTextBox exists, setting color to {colorHex}");
                    FileLogger.Log($"🎨 ColorButton clicked: _activeTextBox exists, setting color to {colorHex}");
                    // ✅ PreviewMouseDown에서 이미 플래그가 설정되어 있음
                    _activeTextBox.Foreground = _currentBrush;
                    
                    // ✅ 속성 패널 버튼 클릭 후에도 편집 모드 유지를 위해 포커스 복원
                    // Input 우선순위로 더 빠르게 처리
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (_activeTextBox != null && _activeTextBox.IsLoaded)
                        {
                            _activeTextBox.Focus();
                        }
                        // 플래그는 포커스 복원 후 약간 지연해서 해제 (LostFocus 이벤트가 처리될 시간 확보)
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            _ignoreLostFocus = false;
                        }), DispatcherPriority.Input);
                    }), DispatcherPriority.Input);
                }
                
                StatusText.Text = $"Color changed: {colorHex}";
            }
        }
        
        /// <summary>
        /// Fill Color 버튼 클릭 이벤트 핸들러 (채우기 색상 변경)
        /// </summary>
        private void FillColorButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.Tag is string colorTag)
            {
                // Transparent 처리
                if (colorTag == "Transparent")
                {
                    _currentFillBrush = Brushes.Transparent;
                }
                else
                {
                    // Hex 색상 문자열을 Color로 변환
                    Color fillColor = (Color)System.Windows.Media.ColorConverter.ConvertFromString(colorTag);
                    _currentFillBrush = new SolidColorBrush(fillColor);
                }
                
                // Fill 색상 패널의 모든 버튼 하이라이트 해제
                var fillColorPanel = this.FindName("FillColorButtonsPanel") as StackPanel;
                if (fillColorPanel != null)
                {
                    foreach (Button fillButton in fillColorPanel.Children.OfType<Button>())
                    {
                        fillButton.BorderBrush = new SolidColorBrush(Color.FromRgb(224, 224, 224));
                        fillButton.BorderThickness = new Thickness(1);
                    }
                }
                
                // 선택된 버튼 하이라이트
                button.BorderBrush = new SolidColorBrush(Color.FromRgb(59, 130, 246));
                button.BorderThickness = new Thickness(3);
                
                // ✅ Fill 색상 스와치 업데이트
                UpdateFillColorSwatch();
                
                // ✅ 투명도 슬라이더 업데이트
                if (FillOpacitySlider != null)
                {
                    FillOpacitySlider.Value = _fillOpacity * 100;
                }
                
                // ✅ 자르기 도구: 미리보기 사각형(_currentShape)의 Fill 업데이트
                if (_currentTool == "Crop" && _currentShape is System.Windows.Shapes.Rectangle cropRect)
                {
                    try
                    {
                        if (_currentFillBrush is SolidColorBrush sourceBrush)
                        {
                            var clonedBrush = new SolidColorBrush(sourceBrush.Color);
                            clonedBrush.Opacity = _fillOpacity;
                            cropRect.Fill = clonedBrush;
                        }
                        else if (_currentFillBrush == Brushes.Transparent)
                        {
                            cropRect.Fill = Brushes.Transparent;
                        }
                        else
                        {
                            cropRect.Fill = _currentFillBrush;
                        }
                        cropRect.InvalidateVisual();
                        System.Diagnostics.Debug.WriteLine($"✅ FillColorButton_Click: Applied Fill to crop preview rectangle.");
                        FileLogger.Log($"✅ FillColorButton_Click: Applied Fill to crop preview rectangle.");
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"❌ FillColorButton_Click: Failed to apply Fill to crop preview: {ex.Message}");
                        FileLogger.Log($"❌ FillColorButton_Click: Failed to apply Fill to crop preview: {ex.Message}");
                    }
                }
                
                // ✅ (핵심) 활성 도형이 있으면 Fill 색상 직접 적용
                if (_activeShape != null)
                {
                    try
                    {
                        // ✅ Brush 인스턴스를 복제하여 사용 (투명도 적용)
                        if (_currentFillBrush is SolidColorBrush sourceBrush)
                        {
                            var clonedBrush = new SolidColorBrush(sourceBrush.Color);
                            clonedBrush.Opacity = _fillOpacity;
                            _activeShape.Fill = clonedBrush;
                        }
                        else if (_currentFillBrush == Brushes.Transparent)
                        {
                            _activeShape.Fill = Brushes.Transparent;
                        }
                        else
                        {
                            _activeShape.Fill = _currentFillBrush;
                        }
                        _activeShape.InvalidateVisual();
                        System.Diagnostics.Debug.WriteLine($"✅✅✅ FillColorButton_Click: Applied Fill {_currentFillBrush} to _activeShape.");
                        FileLogger.Log($"✅✅✅ FillColorButton_Click: Applied Fill {_currentFillBrush} to _activeShape.");
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"❌ FillColorButton_Click: Failed to apply Fill: {ex.Message}\n{ex.StackTrace}");
                        FileLogger.Log($"❌ FillColorButton_Click: Failed to apply Fill: {ex.Message}\n{ex.StackTrace}");
                    }
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine("⚠️ FillColorButton_Click: _activeShape is NULL.");
                    FileLogger.Log("⚠️ FillColorButton_Click: _activeShape is NULL.");
                }
                
                StatusText.Text = $"Fill color changed: {colorTag}";
                FileLogger.Log($"🎨 Fill color changed to: {colorTag}");
            }
        }
        
        /// <summary>
        /// Stroke 색상 스와치 클릭: 팔레트 팝업 표시 (Click 이벤트 사용)
        /// </summary>
        private void StrokeColorSwatch_Click(object sender, RoutedEventArgs e)
        {
            _currentColorSwatch = sender as Button;
            ShowColorPickerPopup(_currentColorSwatch, true); // true = Stroke
            e.Handled = true;
        }
        
        /// <summary>
        /// Fill 색상 스와치 클릭: 팔레트 팝업 표시 (Click 이벤트 사용)
        /// </summary>
        private void FillColorSwatch_Click(object sender, RoutedEventArgs e)
        {
            _currentColorSwatch = sender as Button; // Button으로 변경됨
            ShowColorPickerPopup(_currentColorSwatch, false); // false = Fill
            e.Handled = true;
        }
        
        /// <summary>
        /// 색상 팔레트 팝업 표시
        /// </summary>
        private void ShowColorPickerPopup(FrameworkElement? placementTarget, bool isStroke)
        {
            if (placementTarget == null) return;
            
            // 기존 팝업 닫기
            if (_colorPickerPopup != null)
            {
                _colorPickerPopup.IsOpen = false;
                _colorPickerPopup = null;
            }
            
            // 팔레트 그리드 생성
            var colorGrid = new UniformGrid
            {
                Columns = 3,
                Rows = 3,
                Margin = new Thickness(0)
            };
            
            // Border로 감싸서 스타일 적용
            var border = new Border
            {
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(229, 231, 235)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(4),
                CornerRadius = new CornerRadius(4),
                Child = colorGrid
            };
            
            // 색상 배열 (9개 기본 색상)
            string[] colors = { "#FF0000", "#0000FF", "#00FF00", "#FFFF00", "#000000", "#FFFFFF", "#FF00FF", "#00FFFF", "#FFA500" };
            
            foreach (string colorHex in colors)
            {
                var colorButton = new Button
                {
                    Width = 24,
                    Height = 24,
                    Margin = new Thickness(2),
                    Background = new SolidColorBrush((Color)System.Windows.Media.ColorConverter.ConvertFromString(colorHex)),
                    BorderBrush = new SolidColorBrush(Color.FromRgb(224, 224, 224)),
                    BorderThickness = new Thickness(1),
                    Cursor = Cursors.Hand,
                    Tag = colorHex
                };
                
                colorButton.Click += (s, e) =>
                {
                    e.Handled = true; // ✅ 이벤트 전파 방지
                    
                    if (s is Button btn && btn.Tag is string hex)
                    {
                        if (isStroke)
                        {
                            Color selectedColor = (Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
                            
                            // ✅ 텍스트 도구인 경우: 텍스트 Stroke 색상 업데이트
                            if (_currentTool == "Text")
                            {
                                _textStrokeColor = selectedColor;
                                _textStrokeBrush = new SolidColorBrush(_textStrokeColor);
                                
                                // ✅ TextStrokeColorSwatch 업데이트
                                var textStrokeSwatch = this.FindName("TextStrokeColorSwatch") as Button;
                                if (textStrokeSwatch != null)
                                {
                                    if (textStrokeSwatch.Background is SolidColorBrush swatchBrush)
                                    {
                                        swatchBrush.Color = _textStrokeColor;
                                    }
                                    else
                                    {
                                        textStrokeSwatch.Background = new SolidColorBrush(_textStrokeColor);
                                    }
                                }
                                
                                // ✅ 활성 텍스트가 있으면 Stroke 색상 즉시 적용
                                if (_activeTextBox != null)
                                {
                                    // TextBox에서는 Stroke가 Effect로 구현되므로, 
                                    // FinishTextEditing에서 적용되도록 _textStrokeColor만 업데이트
                                }
                                else if (_selectedTextBorder != null && _selectedTextBorder.Child is TextBlock textBlock)
                                {
                                    // 선택된 텍스트의 Stroke 색상 즉시 업데이트
                                    if (textBlock.Effect is System.Windows.Media.Effects.DropShadowEffect effect)
                                    {
                                        effect.Color = _textStrokeColor;
                                    }
                                }
                            }
                            else
                            {
                                // ✅ 펜/도형 도구인 경우: 일반 Stroke 색상 업데이트
                                _currentColor = selectedColor;
                                _currentBrush = new SolidColorBrush(_currentColor);
                                _currentBrush.Opacity = _strokeOpacity;
                                UpdateStrokeColorSwatch();
                                
                                // ✅ 투명도 슬라이더 업데이트
                                if (StrokeOpacitySlider != null)
                                {
                                    StrokeOpacitySlider.Value = _strokeOpacity * 100;
                                }
                            }
                        }
                        else
                        {
                            Color fillColor = (Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
                            _currentFillBrush = new SolidColorBrush(fillColor);
                            _fillOpacity = 1.0;
                            UpdateFillColorSwatch();
                            
                            // ✅ 투명도 슬라이더 업데이트
                            if (FillOpacitySlider != null)
                            {
                                FillOpacitySlider.Value = _fillOpacity * 100;
                            }
                            
                            // ✅ 자르기 도구: 미리보기 사각형(_currentShape)의 Fill 업데이트
                            if (_currentTool == "Crop" && _currentShape is System.Windows.Shapes.Rectangle cropRect)
                            {
                                try
                                {
                                    if (_currentFillBrush is SolidColorBrush sourceBrush)
                                    {
                                        var clonedBrush = new SolidColorBrush(sourceBrush.Color);
                                        clonedBrush.Opacity = _fillOpacity;
                                        cropRect.Fill = clonedBrush;
                                    }
                                    else if (_currentFillBrush == Brushes.Transparent)
                                    {
                                        cropRect.Fill = Brushes.Transparent;
                                    }
                                    else
                                    {
                                        cropRect.Fill = _currentFillBrush;
                                    }
                                    cropRect.InvalidateVisual();
                                    System.Diagnostics.Debug.WriteLine($"✅ ColorPicker Fill: Applied Fill to crop preview rectangle.");
                                    FileLogger.Log($"✅ ColorPicker Fill: Applied Fill to crop preview rectangle.");
                                }
                                catch (Exception ex)
                                {
                                    System.Diagnostics.Debug.WriteLine($"❌ ColorPicker Fill: Failed to apply Fill to crop preview: {ex.Message}");
                                    FileLogger.Log($"❌ ColorPicker Fill: Failed to apply Fill to crop preview: {ex.Message}");
                                }
                            }
                            
                            // ✅ (핵심) 활성 도형이 있으면 Fill 색상 직접 적용
                            if (_activeShape != null)
                            {
                                try
                                {
                                    // ✅ Brush 인스턴스를 복제하여 사용 (투명도 적용)
                                    if (_currentFillBrush is SolidColorBrush sourceBrush)
                                    {
                                        var clonedBrush = new SolidColorBrush(sourceBrush.Color);
                                        clonedBrush.Opacity = _fillOpacity;
                                        _activeShape.Fill = clonedBrush;
                                    }
                                    else if (_currentFillBrush == Brushes.Transparent)
                                    {
                                        _activeShape.Fill = Brushes.Transparent;
                                    }
                                    else
                                    {
                                        _activeShape.Fill = _currentFillBrush;
                                    }
                                    _activeShape.InvalidateVisual();
                                    System.Diagnostics.Debug.WriteLine($"✅✅✅ ColorPicker Fill: Applied Fill {_currentFillBrush} to _activeShape.");
                                    FileLogger.Log($"✅✅✅ ColorPicker Fill: Applied Fill {_currentFillBrush} to _activeShape.");
                                }
                                catch (Exception ex)
                                {
                                    System.Diagnostics.Debug.WriteLine($"❌ ColorPicker Fill: Failed to apply Fill: {ex.Message}\n{ex.StackTrace}");
                                    FileLogger.Log($"❌ ColorPicker Fill: Failed to apply Fill: {ex.Message}\n{ex.StackTrace}");
                                }
                            }
                        }
                        
                        // ✅ 팝업 닫기 (색상 선택 후 즉시 닫기)
                        CloseColorPickerPopup();
                    }
                };
                
                colorGrid.Children.Add(colorButton);
            }
            
            // Transparent 버튼 추가 (Fill만)
            if (!isStroke)
            {
                var transparentButton = new Button
                {
                    Width = 24,
                    Height = 24,
                    Margin = new Thickness(2),
                    Background = new DrawingBrush
                    {
                        TileMode = TileMode.Tile,
                        Viewport = new Rect(0, 0, 8, 8),
                        ViewportUnits = BrushMappingMode.Absolute,
                        Drawing = new GeometryDrawing(
                            new SolidColorBrush(Color.FromRgb(229, 231, 235)),
                            null,
                            new RectangleGeometry(new Rect(0, 0, 8, 8))
                        )
                    },
                    BorderBrush = new SolidColorBrush(Color.FromRgb(224, 224, 224)),
                    BorderThickness = new Thickness(1),
                    Cursor = Cursors.Hand,
                    Tag = "Transparent",
                    ToolTip = "Transparent"
                };
                
                transparentButton.Click += (s, e) =>
                {
                    e.Handled = true; // ✅ 이벤트 전파 방지
                    
                    _currentFillBrush = Brushes.Transparent;
                    _fillOpacity = 0.0;
                    UpdateFillColorSwatch();
                    
                    // ✅ 투명도 슬라이더 업데이트
                    if (FillOpacitySlider != null)
                    {
                        FillOpacitySlider.Value = 0;
                    }
                    
                    // ✅ (핵심) 활성 도형이 있으면 Fill 색상 직접 적용
                    if (_activeShape != null)
                    {
                        try
                        {
                            // Transparent는 그대로 적용
                            _activeShape.Fill = Brushes.Transparent;
                            _activeShape.InvalidateVisual();
                            System.Diagnostics.Debug.WriteLine($"✅✅✅ ColorPicker Transparent: Applied Fill Transparent to _activeShape.");
                            FileLogger.Log($"✅✅✅ ColorPicker Transparent: Applied Fill Transparent to _activeShape.");
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"❌ ColorPicker Transparent: Failed to apply Fill: {ex.Message}\n{ex.StackTrace}");
                            FileLogger.Log($"❌ ColorPicker Transparent: Failed to apply Fill: {ex.Message}\n{ex.StackTrace}");
                        }
                    }
                    
                    // ✅ 팝업 닫기 (Transparent 선택 후 즉시 닫기)
                    CloseColorPickerPopup();
                };
                
                colorGrid.Children.Add(transparentButton);
            }
            
            // 팝업 생성
            _colorPickerPopup = new Popup
            {
                Child = border,  // Border로 감싼 팔레트
                Placement = PlacementMode.Bottom,
                PlacementTarget = placementTarget,
                StaysOpen = false,  // ✅ 외부 클릭 시 자동으로 닫히도록 false로 설정
                AllowsTransparency = true
            };
            
            // ✅ ESC 키로 팝업 닫기 (EditorWindow_KeyDown에서 처리)
            
            _colorPickerPopup.Closed += (s, e) =>
            {
                _colorPickerPopup = null;
                _currentColorSwatch = null;
            };
            
            _colorPickerPopup.IsOpen = true;
        }
        
        /// <summary>
        /// Stroke 색상 스와치 업데이트 (Button으로 변경됨)
        /// </summary>
        private void UpdateStrokeColorSwatch()
        {
            // 현재 도구에 따라 적절한 스와치 업데이트
            Button? targetSwatch = null;
            
            if (_currentTool == "Pen" || _currentTool == "Highlighter" || _currentTool == "Eraser")
            {
                // 펜 도구: PenColorSwatch 업데이트
                targetSwatch = this.FindName("PenColorSwatch") as Button;
            }
            else if (_currentTool == "Text")
            {
                // 텍스트 도구: TextStrokeColorSwatch 업데이트
                targetSwatch = this.FindName("TextStrokeColorSwatch") as Button;
            }
            else if (_currentTool == "Rectangle" || _isInspectorMode)
            {
                // 도형 도구 또는 Inspector Mode: ShapeStrokeColorSwatch 업데이트
                targetSwatch = this.FindName("ShapeStrokeColorSwatch") as Button;
            }
            
            // 기본값: 펜 도구 스와치 사용
            if (targetSwatch == null)
            {
                targetSwatch = this.FindName("PenColorSwatch") as Button;
            }
            
            if (targetSwatch != null)
            {
                // Button의 Background를 직접 업데이트
                if (targetSwatch.Background is SolidColorBrush brush)
                {
                    brush.Color = _currentColor;
                    brush.Opacity = _strokeOpacity;
                }
                else
                {
                    // Background가 없으면 새로 생성
                    targetSwatch.Background = new SolidColorBrush(_currentColor)
                    {
                        Opacity = _strokeOpacity
                    };
                }
            }
        }
        
        /// <summary>
        /// 폰트 패밀리 콤보박스 초기화
        /// </summary>
        private void InitializeFontFamilyComboBox()
        {
            try
            {
                var fontFamilyComboBox = this.FindName("FontFamilyComboBox") as ComboBox;
                if (fontFamilyComboBox != null)
                {
                    fontFamilyComboBox.Items.Clear();
                    
                    // 시스템 폰트 목록 가져오기
                    var fontFamilies = Fonts.SystemFontFamilies.OrderBy(f => f.Source);
                    
                    foreach (MediaFontFamily fontFamily in fontFamilies)
                    {
                        var item = new ComboBoxItem
                        {
                            Content = fontFamily.Source,
                            Tag = fontFamily
                        };
                        fontFamilyComboBox.Items.Add(item);
                    }
                    
                    // 기본 폰트 선택 (Segoe UI 또는 첫 번째)
                    var defaultFont = fontFamilies.FirstOrDefault(f => f.Source.Contains("Segoe UI")) ?? fontFamilies.FirstOrDefault();
                    if (defaultFont != null)
                    {
                        var defaultItem = fontFamilyComboBox.Items.OfType<ComboBoxItem>()
                            .FirstOrDefault(i => i.Tag == defaultFont);
                        if (defaultItem != null)
                        {
                            fontFamilyComboBox.SelectedItem = defaultItem;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ InitializeFontFamilyComboBox failed: {ex.Message}");
                FileLogger.Log($"❌ InitializeFontFamilyComboBox failed: {ex.Message}");
            }
        }
        
        /// <summary>
        /// 폰트 패밀리 선택 변경 이벤트 핸들러
        /// </summary>
        private void FontFamilyComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            try
            {
                if (sender is ComboBox comboBox && comboBox.SelectedItem is ComboBoxItem selectedItem)
                {
                    if (selectedItem.Tag is MediaFontFamily fontFamily && _activeTextBox != null)
                    {
                        _activeTextBox.FontFamily = fontFamily;
                        System.Diagnostics.Debug.WriteLine($"✅ Font Family changed to: {fontFamily.Source}");
                        FileLogger.Log($"✅ Font Family changed to: {fontFamily.Source}");
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ FontFamilyComboBox_SelectionChanged failed: {ex.Message}");
                FileLogger.Log($"❌ FontFamilyComboBox_SelectionChanged failed: {ex.Message}");
            }
        }
        
        /// <summary>
        /// 폰트 스타일 선택 변경 이벤트 핸들러
        /// </summary>
        private void FontStyleComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            try
            {
                if (sender is ComboBox comboBox && comboBox.SelectedItem is ComboBoxItem selectedItem)
                {
                    string? styleTag = selectedItem.Tag?.ToString();
                    if (_activeTextBox != null)
                    {
                        switch (styleTag)
                        {
                            case "Bold":
                                _activeTextBox.FontWeight = FontWeights.Bold;
                                _activeTextBox.FontStyle = FontStyles.Normal;
                                break;
                            case "Italic":
                                _activeTextBox.FontWeight = FontWeights.Normal;
                                _activeTextBox.FontStyle = FontStyles.Italic;
                                break;
                            case "BoldItalic":
                                _activeTextBox.FontWeight = FontWeights.Bold;
                                _activeTextBox.FontStyle = FontStyles.Italic;
                                break;
                            default: // Regular
                                _activeTextBox.FontWeight = FontWeights.Normal;
                                _activeTextBox.FontStyle = FontStyles.Normal;
                                break;
                        }
                        System.Diagnostics.Debug.WriteLine($"✅ Font Style changed to: {styleTag}");
                        FileLogger.Log($"✅ Font Style changed to: {styleTag}");
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ FontStyleComboBox_SelectionChanged failed: {ex.Message}");
                FileLogger.Log($"❌ FontStyleComboBox_SelectionChanged failed: {ex.Message}");
            }
        }
        
        /// <summary>
        /// Fill 색상 스와치 업데이트 (Button으로 변경됨)
        /// </summary>
        private void UpdateFillColorSwatch()
        {
            try
            {
                var fillSwatch = this.FindName("FillColorSwatch") as Button;
                if (fillSwatch != null)
                {
                    // Button의 Template 내부에서 FillColorSwatchBrush Border 찾기
                    Border? fillBrushBorder = null;
                    try
                    {
                        fillBrushBorder = fillSwatch.Template?.FindName("FillColorSwatchBrush", fillSwatch) as Border;
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"⚠️ Template.FindName failed: {ex.Message}");
                        FileLogger.Log($"⚠️ Template.FindName failed: {ex.Message}");
                    }
                    
                    if (fillBrushBorder != null && fillBrushBorder.Background is SolidColorBrush brush)
                    {
                        if (_currentFillBrush is SolidColorBrush fillBrush2)
                        {
                            brush.Color = fillBrush2.Color;
                            brush.Opacity = _fillOpacity;
                        }
                        else if (_currentFillBrush == Brushes.Transparent)
                        {
                            brush.Color = Colors.Transparent;
                            brush.Opacity = 0.0;
                        }
                    }
                    else
                    {
                        // VisualTreeHelper를 사용하여 FillColorSwatchBrush 찾기 (fallback)
                        var fillBrush = FindVisualChild<Border>(fillSwatch, "FillColorSwatchBrush");
                        if (fillBrush != null)
                        {
                            // Background가 없으면 새로 생성
                            if (fillBrush.Background is not SolidColorBrush)
                            {
                                fillBrush.Background = new SolidColorBrush();
                            }
                            
                            if (fillBrush.Background is SolidColorBrush brush2)
                            {
                                if (_currentFillBrush is SolidColorBrush fillBrush3)
                                {
                                    brush2.Color = fillBrush3.Color;
                                    brush2.Opacity = _fillOpacity;
                                }
                                else if (_currentFillBrush == Brushes.Transparent)
                                {
                                    brush2.Color = Colors.Transparent;
                                    brush2.Opacity = 0.0;
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ UpdateFillColorSwatch failed: {ex.Message}");
                FileLogger.Log($"❌ UpdateFillColorSwatch failed: {ex.Message}");
            }
        }
        
        /// <summary>
        /// VisualTreeHelper를 사용하여 자식 요소 찾기 (헬퍼 메서드)
        /// </summary>
        private T? FindVisualChild<T>(DependencyObject parent, string name) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T && ((FrameworkElement)child).Name == name)
                {
                    return (T)child;
                }
                var childOfChild = FindVisualChild<T>(child, name);
                if (childOfChild != null)
                {
                    return childOfChild;
                }
            }
            return null;
        }
        
        /// <summary>
        /// Stroke 투명도 슬라이더 변경
        /// </summary>
        private void StrokeOpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            _strokeOpacity = e.NewValue / 100.0;
            
            if (StrokeOpacityValue != null)
            {
                StrokeOpacityValue.Text = $"{(int)e.NewValue}%";
            }
            
            UpdateStrokeColorSwatch();
            
            // ✅ 현재 Brush에 투명도 적용
            if (_currentBrush is SolidColorBrush brush)
            {
                brush.Opacity = _strokeOpacity;
            }
        }
        
        /// <summary>
        /// Fill 투명도 슬라이더 변경
        /// </summary>
        private void FillOpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            _fillOpacity = e.NewValue / 100.0;
            
            if (FillOpacityValue != null)
            {
                FillOpacityValue.Text = $"{(int)e.NewValue}%";
            }
            
            UpdateFillColorSwatch();
            
            // ✅ 현재 Fill Brush에 투명도 적용
            if (_currentFillBrush is SolidColorBrush fillBrush)
            {
                fillBrush.Opacity = _fillOpacity;
            }
            
            // ✅ 자르기 도구: 미리보기 사각형(_currentShape)의 Fill 투명도 업데이트
            if (_currentTool == "Crop" && _currentShape is System.Windows.Shapes.Rectangle cropRect)
            {
                try
                {
                    if (cropRect.Fill is SolidColorBrush cropFillBrush)
                    {
                        cropFillBrush.Opacity = _fillOpacity;
                    }
                    else if (_currentFillBrush is SolidColorBrush sourceBrush)
                    {
                        var clonedBrush = new SolidColorBrush(sourceBrush.Color);
                        clonedBrush.Opacity = _fillOpacity;
                        cropRect.Fill = clonedBrush;
                    }
                    cropRect.InvalidateVisual();
                    System.Diagnostics.Debug.WriteLine($"✅ FillOpacitySlider: Applied opacity to crop preview rectangle.");
                    FileLogger.Log($"✅ FillOpacitySlider: Applied opacity to crop preview rectangle.");
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"❌ FillOpacitySlider: Failed to apply opacity to crop preview: {ex.Message}");
                    FileLogger.Log($"❌ FillOpacitySlider: Failed to apply opacity to crop preview: {ex.Message}");
                }
            }
            
            // ✅ (핵심) 활성 도형이 있으면 Fill 투명도 직접 적용
            if (_activeShape != null)
            {
                try
                {
                    // ✅ Brush 인스턴스를 복제하여 사용 (다른 곳에 영향 없도록)
                    if (_activeShape.Fill is SolidColorBrush activeFillBrush)
                    {
                        // 기존 Brush의 색상 유지하고 Opacity만 변경
                        var clonedBrush = new SolidColorBrush(activeFillBrush.Color);
                        clonedBrush.Opacity = _fillOpacity;
                        _activeShape.Fill = clonedBrush;
                    }
                    else if (_activeShape.Fill == Brushes.Transparent || _activeShape.Fill == null)
                    {
                        // Transparent 또는 null인 경우: _currentFillBrush를 복제하여 적용
                        if (_currentFillBrush is SolidColorBrush sourceBrush)
                        {
                            var clonedBrush = new SolidColorBrush(sourceBrush.Color);
                            clonedBrush.Opacity = _fillOpacity;
                            _activeShape.Fill = clonedBrush;
                        }
                        else if (_currentFillBrush == Brushes.Transparent)
                        {
                            // Transparent는 Opacity와 무관하게 유지
                            _activeShape.Fill = Brushes.Transparent;
                        }
                    }
                    _activeShape.InvalidateVisual();
                    System.Diagnostics.Debug.WriteLine($"✅ FillOpacitySlider: Applied opacity {_fillOpacity} to _activeShape.");
                    FileLogger.Log($"✅ FillOpacitySlider: Applied opacity {_fillOpacity} to _activeShape.");
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"❌ FillOpacitySlider: Failed to apply opacity: {ex.Message}\n{ex.StackTrace}");
                    FileLogger.Log($"❌ FillOpacitySlider: Failed to apply opacity: {ex.Message}\n{ex.StackTrace}");
                }
            }
        }
        
        /// <summary>
        /// Width TextBox 텍스트 변경 (슬라이더와 동기화)
        /// </summary>
        private void StrokeWidthTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (sender is TextBox textBox)
            {
                if (int.TryParse(textBox.Text, out int value))
                {
                    if (value >= 1 && value <= 20)
                    {
                        _strokeWidth = value;
                        
                        // ✅ 선택된 도형이 있으면 도형의 StrokeThickness 업데이트
                        if (_selectedRectangle != null)
                        {
                            _selectedRectangle.StrokeThickness = _strokeWidth;
                            System.Diagnostics.Debug.WriteLine($"✅ Selected rectangle stroke thickness updated (from textbox) to: {_strokeWidth}");
                            FileLogger.Log($"✅ Selected rectangle stroke thickness updated (from textbox) to: {_strokeWidth}");
                        }
                        
                        // 어떤 TextBox인지 확인하여 해당 슬라이더 업데이트
                        if (textBox.Name == "PenStrokeWidthTextBox" && PenStrokeWidthSlider != null)
                        {
                            // 슬라이더 업데이트 (이벤트 무한 루프 방지)
                            PenStrokeWidthSlider.ValueChanged -= StrokeWidthSlider_ValueChanged;
                            PenStrokeWidthSlider.Value = value;
                            PenStrokeWidthSlider.ValueChanged += StrokeWidthSlider_ValueChanged;
                        }
                        else if (textBox.Name == "ShapeStrokeWidthTextBox")
                        {
                            var shapeWidthSlider = this.FindName("ShapeStrokeWidthSlider") as Slider;
                            if (shapeWidthSlider != null)
                            {
                                // 슬라이더 업데이트 (이벤트 무한 루프 방지)
                                shapeWidthSlider.ValueChanged -= StrokeWidthSlider_ValueChanged;
                                shapeWidthSlider.Value = value;
                                shapeWidthSlider.ValueChanged += StrokeWidthSlider_ValueChanged;
                            }
                        }
                        
                        UpdatePenStrokePreview();
                    }
                    else
                    {
                        // 범위를 벗어나면 이전 값으로 복원
                        textBox.Text = $"{(int)_strokeWidth}";
                    }
                }
                else if (!string.IsNullOrEmpty(textBox.Text))
                {
                    // 숫자가 아니면 이전 값으로 복원
                    textBox.Text = $"{(int)_strokeWidth}";
                }
            }
        }
        
        /// <summary>
        /// Width TextBox 키 입력 (숫자만 허용)
        /// </summary>
        private void StrokeWidthTextBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (sender is TextBox textBox)
            {
                // Enter 키: 포커스 해제하여 값 확정
                if (e.Key == Key.Enter)
                {
                    textBox.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
                    e.Handled = true;
                }
            }
        }
        
        /// <summary>
        /// Font Size TextBox 텍스트 변경 (슬라이더와 동기화)
        /// </summary>
        private void FontSizeTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (sender is TextBox textBox && FontSizeSlider != null)
            {
                if (int.TryParse(textBox.Text, out int value))
                {
                    if (value >= 8 && value <= 72)
                    {
                        // 슬라이더 업데이트 (이벤트 무한 루프 방지)
                        FontSizeSlider.ValueChanged -= FontSizeSlider_ValueChanged;
                        FontSizeSlider.Value = value;
                        FontSizeSlider.ValueChanged += FontSizeSlider_ValueChanged;
                        
                        _fontSize = value;
                        
                        // FontPreview 제거됨
                    }
                    else
                    {
                        // 범위를 벗어나면 이전 값으로 복원
                        textBox.Text = $"{(int)_fontSize}";
                    }
                }
                else if (!string.IsNullOrEmpty(textBox.Text))
                {
                    // 숫자가 아니면 이전 값으로 복원
                    textBox.Text = $"{(int)_fontSize}";
                }
            }
        }
        
        /// <summary>
        /// Font Size TextBox 키 입력 (숫자만 허용)
        /// </summary>
        private void FontSizeTextBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (sender is TextBox textBox)
            {
                // Enter 키: 포커스 해제하여 값 확정
                if (e.Key == Key.Enter)
                {
                    textBox.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
                    e.Handled = true;
                }
            }
        }
        
        private void StrokeWidthSlider_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            // ✅ PreviewMouseDown에서 플래그를 먼저 설정하여 LostFocus가 발생하기 전에 무시하도록 함
            if (_activeTextBox != null)
            {
                System.Diagnostics.Debug.WriteLine("📏 StrokeWidthSlider PreviewMouseDown: Setting _ignoreLostFocus flag");
                FileLogger.Log("📏 StrokeWidthSlider PreviewMouseDown: Setting _ignoreLostFocus flag");
                _ignoreLostFocus = true;
            }
        }
        
        private void StrokeWidthSlider_MouseUp(object sender, MouseButtonEventArgs e)
        {
            // ✅ 드래그가 끝나면 포커스를 복원하고 플래그 해제
            if (_activeTextBox != null)
            {
                System.Diagnostics.Debug.WriteLine("📏 StrokeWidthSlider MouseUp: Restoring focus and clearing flag");
                FileLogger.Log("📏 StrokeWidthSlider MouseUp: Restoring focus and clearing flag");
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (_activeTextBox != null && _activeTextBox.IsLoaded)
                    {
                        _activeTextBox.Focus();
                    }
                    // 플래그는 포커스 복원 후 약간 지연해서 해제 (LostFocus 이벤트가 처리될 시간 확보)
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        _ignoreLostFocus = false;
                    }), DispatcherPriority.Input);
                }), DispatcherPriority.Input);
            }
        }
        
        private void StrokeWidthSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            _strokeWidth = e.NewValue;
            
            // ✅ 선택된 도형이 있으면 도형의 StrokeThickness 업데이트
            if (_selectedRectangle != null)
            {
                _selectedRectangle.StrokeThickness = _strokeWidth;
                System.Diagnostics.Debug.WriteLine($"✅ Selected rectangle stroke thickness updated to: {_strokeWidth}");
                FileLogger.Log($"✅ Selected rectangle stroke thickness updated to: {_strokeWidth}");
            }
            
            // ✅ TextBox 업데이트 (양방향 바인딩)
            // 어떤 슬라이더인지 확인하여 해당 TextBox 업데이트
            if (sender == PenStrokeWidthSlider && PenStrokeWidthTextBox != null)
            {
                PenStrokeWidthTextBox.TextChanged -= StrokeWidthTextBox_TextChanged; // 이벤트 무한 루프 방지
                PenStrokeWidthTextBox.Text = $"{(int)_strokeWidth}";
                PenStrokeWidthTextBox.TextChanged += StrokeWidthTextBox_TextChanged;
            }
            else
            {
                // ShapeStrokeWidthSlider인지 확인
                var shapeWidthSlider = this.FindName("ShapeStrokeWidthSlider") as Slider;
                if (sender == shapeWidthSlider || (sender is Slider slider && slider.Name == "ShapeStrokeWidthSlider"))
                {
                    var shapeWidthTextBox = this.FindName("ShapeStrokeWidthTextBox") as TextBox;
                    if (shapeWidthTextBox != null)
                    {
                        shapeWidthTextBox.TextChanged -= StrokeWidthTextBox_TextChanged; // 이벤트 무한 루프 방지
                        shapeWidthTextBox.Text = $"{(int)_strokeWidth}";
                        shapeWidthTextBox.TextChanged += StrokeWidthTextBox_TextChanged;
                    }
                }
            }
            
            // 펜 두께 미리보기 업데이트
            UpdatePenStrokePreview();
            
            // ✅ PreviewMouseDown에서 이미 플래그가 설정되어 있음
            // 드래그 중에는 ValueChanged가 계속 발생하므로 여기서는 플래그를 해제하지 않음
            // MouseUp에서 플래그를 해제함
        }
        
        private void UpdatePenStrokePreview()
        {
            if (PenStrokePreview != null)
            {
                // 현재 색상으로 미리보기 업데이트
                PenStrokePreview.Background = new SolidColorBrush(_currentColor);
                
                // 두께에 따라 높이 조정 (최소 2px, 최대 20px)
                double previewHeight = Math.Max(2, Math.Min(20, _strokeWidth));
                PenStrokePreview.Height = previewHeight;
                
                // 하이라이터인 경우 투명도 적용
                if (_currentTool == "Highlighter")
                {
                    var brush = new SolidColorBrush(_currentColor);
                    brush.Opacity = 0.5;
                    PenStrokePreview.Background = brush;
                }
                
                System.Diagnostics.Debug.WriteLine($"🎨 Pen stroke preview updated: color={_currentColor}, width={_strokeWidth}");
            }
            else
            {
                System.Diagnostics.Debug.WriteLine("❌ PenStrokePreview is null");
            }
        }
        
        
        // 제거된 컨트롤들에 대한 이벤트 핸들러들은 주석 처리
        // 필요시 나중에 다시 구현할 수 있음
        
        // private void ArrowStyleComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        // {
        //     if (ArrowStyleComboBox.SelectedItem is ComboBoxItem item && item.Tag is string style)
        //     {
        //         _arrowStyle = style;
        //     }
        // }
        
        // private void FillCheckBox_Changed(object sender, RoutedEventArgs e)
        // {
        //     _isFilled = FillCheckBox.IsChecked ?? false;
        // }
        
        // private void FontSizeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        // {
        //     _fontSize = e.NewValue;
        //     if (FontSizeValue != null)
        //         FontSizeValue.Text = $"{(int)_fontSize} pt";
        // }
        
        // private void TextStyle_Changed(object sender, RoutedEventArgs e)
        // {
        //     _isBold = BoldCheckBox.IsChecked ?? false;
        //     _isItalic = ItalicCheckBox.IsChecked ?? false;
        // }
        
        // private void EffectIntensitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        // {
        //     _effectIntensity = (int)e.NewValue;
        //     if (EffectIntensityValue != null)
        //         EffectIntensityValue.Text = $"{_effectIntensity}";
        // }
        
        /// <summary>
        /// Saves the current state of the canvas for undo functionality.
        /// Limits the undo stack size to prevent excessive memory usage.
        /// </summary>
        private void SaveState()
        {
            var currentState = new List<UIElement>();
            foreach (UIElement element in EditorCanvas.Children)
            {
                currentState.Add(element);
            }
            
            _undoStack.Push(currentState);
            
            // 스택 크기 제한 - 메모리 사용량 방지
            while (_undoStack.Count > MAX_UNDO_STACK_SIZE)
            {
                _undoStack.Pop();
            }
            
            _redoStack.Clear();
            
            // 편집 상태 표시
            _hasUnsavedChanges = true;
        }

        /// <summary>
        /// 이미지 변경 작업(블러/모자이크/자르기)을 위한 상태 저장
        /// 비트맵과 캔버스 상태를 모두 저장
        /// </summary>
        private void SaveStateWithBitmap()
        {
            // 캔버스 상태 저장
            var currentState = new List<UIElement>();
            foreach (UIElement element in EditorCanvas.Children)
            {
                currentState.Add(element);
            }
            _undoStack.Push(currentState);
            
            // 비트맵 상태 저장 (working과 original 모두 복사본 생성)
            if (_workingBitmap != null && _originalBitmap != null)
            {
                _undoBitmapStack.Push(((System.Drawing.Bitmap)_workingBitmap.Clone(), (System.Drawing.Bitmap)_originalBitmap.Clone()));
            }
            
            // 스택 크기 제한
            while (_undoStack.Count > MAX_UNDO_STACK_SIZE)
            {
                _undoStack.Pop();
            }
            while (_undoBitmapStack.Count > MAX_UNDO_STACK_SIZE)
            {
                var oldBitmaps = _undoBitmapStack.Pop();
                oldBitmaps.working?.Dispose();
                oldBitmaps.original?.Dispose();
            }
            
            // Redo 스택 초기화
            _redoStack.Clear();
            while (_redoBitmapStack.Count > 0)
            {
                var oldBitmaps = _redoBitmapStack.Pop();
                oldBitmaps.working?.Dispose();
                oldBitmaps.original?.Dispose();
            }
        }
        
        /// <summary>
        /// Notifies subscribers that the image has been changed.
        /// Safely invokes the ImageChanged event with the current bitmap.
        /// </summary>
        private void NotifyImageChanged()
        {
            try
            {
                FileLogger.Log("🔔 NotifyImageChanged called - getting current bitmap...");
                var updatedBitmap = GetCurrentBitmap();
                
                if (ImageChanged != null)
                {
                    FileLogger.Log($"🔔 Invoking ImageChanged event with bitmap {updatedBitmap.Width}x{updatedBitmap.Height}");
                    ImageChanged.Invoke(updatedBitmap);
                    FileLogger.Log("✅ ImageChanged event invoked successfully");
                }
                else
                {
                    FileLogger.Log("⚠️ ImageChanged event has no subscribers");
                }
            }
            catch (Exception ex)
            {
                FileLogger.Log($"❌ Error in NotifyImageChanged: {ex.Message}\n{ex.StackTrace}");
                System.Diagnostics.Debug.WriteLine($"⚠️ Error in NotifyImageChanged: {ex.Message}");
            }
        }
        
        /// <summary>
        /// Gets the current bitmap with all canvas overlays rendered.
        /// Combines the original image with all drawing elements on the canvas.
        /// </summary>
        /// <returns>A new bitmap containing the original image with all overlays</returns>
        private System.Drawing.Bitmap GetCurrentBitmap()
        {
            List<TextBlock> iconsToHide = new List<TextBlock>();
            
            try
            {
                // 원본 이미지의 실제 크기를 사용
                int width = _originalBitmap.Width;
                int height = _originalBitmap.Height;
                
                FileLogger.Log($"🎨 GetCurrentBitmap starting: Original = {width}x{height}, Canvas = {EditorCanvas.Width}x{EditorCanvas.Height}, Working = {_workingBitmap.Width}x{_workingBitmap.Height}");
                
                // 편집 요소가 있는지 확인
                int editElementsCount = EditorCanvas.Children.Count - 1; // ImageDisplay 제외
                
                if (editElementsCount == 0)
                {
                    // 편집 요소가 없으면 _originalBitmap을 그대로 반환
                    FileLogger.Log($"🎨 No edit elements, returning original bitmap");
                    return (System.Drawing.Bitmap)_originalBitmap.Clone();
                }
                
                // 저장 전에 회전 아이콘과 X 표시 숨기기
                iconsToHide = EditorCanvas.Children.OfType<TextBlock>()
                    .Where(tb => (tb.Text == "⟲" || tb.Text == "✕") && tb.Tag != null)
                    .ToList();
                
                foreach (var icon in iconsToHide)
                {
                    icon.Visibility = Visibility.Collapsed;
                }
                
                FileLogger.Log($"🎨 Hidden {iconsToHide.Count} icons before rendering");
                
                // UI 업데이트 강제 적용 (모든 변경사항이 렌더링되도록)
                EditorCanvas.UpdateLayout();
                
                // 캔버스 크기와 원본 이미지 크기의 비율 계산
                double scaleX = width / EditorCanvas.Width;
                double scaleY = height / EditorCanvas.Height;
                
                FileLogger.Log($"🎨 Scale factors: X={scaleX:F3}, Y={scaleY:F3}");
                
                // RenderTargetBitmap을 사용하여 캔버스 렌더링 (캔버스 크기로)
                var renderBitmap = new RenderTargetBitmap(
                    (int)EditorCanvas.Width,
                    (int)EditorCanvas.Height,
                    96, 96,
                    PixelFormats.Pbgra32);
                
                // 캔버스 전체를 렌더링 (ImageDisplay와 모든 편집 요소 포함)
                renderBitmap.Render(EditorCanvas);
                
                FileLogger.Log($"🎨 Canvas rendered, children count: {EditorCanvas.Children.Count}");
                
                // PNG 인코더로 변환
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(renderBitmap));
                
                System.Drawing.Bitmap canvasBitmap;
                using (var memoryStream = new MemoryStream())
                {
                    encoder.Save(memoryStream);
                    memoryStream.Position = 0;
                    canvasBitmap = new System.Drawing.Bitmap(memoryStream);
                }
                
                // 원본 크기로 스케일링 (필요한 경우)
                System.Drawing.Bitmap result;
                if (Math.Abs(scaleX - 1.0) > 0.01 || Math.Abs(scaleY - 1.0) > 0.01)
                {
                    FileLogger.Log($"🎨 Scaling rendered canvas from {canvasBitmap.Width}x{canvasBitmap.Height} to {width}x{height}");
                    result = new System.Drawing.Bitmap(width, height);
                    using (var graphics = Graphics.FromImage(result))
                    {
                        BitmapHelper.SetHighQualityGraphics(graphics);
                        graphics.DrawImage(canvasBitmap, 0, 0, width, height);
                    }
                    canvasBitmap.Dispose();
                }
                else
                {
                    result = canvasBitmap;
                }
                
                FileLogger.Log($"✅ GetCurrentBitmap complete: Result = {result.Width}x{result.Height}");
                
                // 렌더링 완료 후 아이콘들 다시 표시
                foreach (var icon in iconsToHide)
                {
                    icon.Visibility = Visibility.Visible;
                }
                
                FileLogger.Log($"🎨 Restored {iconsToHide.Count} icons after rendering");
                
                return result;
            }
            catch (Exception ex)
            {
                FileLogger.Log($"❌ GetCurrentBitmap error: {ex.Message}\n{ex.StackTrace}");
                
                // 오류 발생 시에도 아이콘 복원 시도
                try
                {
                    var iconsToRestore = EditorCanvas.Children.OfType<TextBlock>()
                        .Where(tb => (tb.Text == "⟲" || tb.Text == "✕") && tb.Tag != null && tb.Visibility == Visibility.Collapsed)
                        .ToList();
                    
                    foreach (var icon in iconsToRestore)
                    {
                        icon.Visibility = Visibility.Visible;
                    }
                }
                catch { }
                
                // 오류 발생 시 원본 반환
                return (System.Drawing.Bitmap)_originalBitmap.Clone();
            }
        }
        
        public void SetDefaultToolAndColor()
        {
            try
            {
                FileLogger.Log("🎨 SetDefaultToolAndColor called");
                
                // ✅ 기본 도구를 "Pen"으로 설정 (에디터 창 시작 시)
                _currentTool = "Pen";
                _currentColor = Color.FromRgb(255, 0, 0); // 빨간색 (#FF0000)
                _currentBrush = new SolidColorBrush(_currentColor);
                _strokeWidth = 3; // ✅ 펜 기본 두께: 3px (표준)
                
                FileLogger.Log($"🎨 Tool variables set: Tool={_currentTool}, Color={_currentColor}, Width={_strokeWidth}");
                
                // Dispatcher를 사용하여 UI 스레드에서 실행 (UI 업데이트 확실하게)
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    try
                    {
                        FileLogger.Log("🎨 UI update started in Dispatcher");
                        
                        // 모든 도구 버튼들 하이라이트 해제
                        var allTools = new[] { PenGroupButton, TextToolButton, RectangleToolButton, MosaicToolButton, BlurToolButton, CropToolButton, EraserToolButton };
                        
                        foreach (var tool in allTools)
            {
                            if (tool != null)
                            {
                tool.Background = Brushes.White;
                                tool.BorderBrush = new SolidColorBrush(Color.FromRgb(229, 231, 235));
                tool.BorderThickness = new Thickness(2);
                            }
                        }
                        
                        // Pen 버튼 하이라이트 (에디터 창 시작 시 기본)
                        if (PenGroupButton != null)
                        {
                            var gradient = new System.Windows.Media.LinearGradientBrush();
                            gradient.StartPoint = new Point(0, 0);
                            gradient.EndPoint = new Point(1, 1);
                            gradient.GradientStops.Add(new GradientStop(Color.FromRgb(238, 242, 255), 0));
                            gradient.GradientStops.Add(new GradientStop(Color.FromRgb(224, 231, 255), 1));
                            PenGroupButton.Background = gradient;
                            PenGroupButton.BorderBrush = new SolidColorBrush(Color.FromRgb(99, 102, 241));
                            PenGroupButton.BorderThickness = new Thickness(3);
                            FileLogger.Log("✅ PenGroupButton highlighted");
                        }
                        
                        FileLogger.Log("✅ All tool buttons unhighlighted");
                        
                        // ✅ Stroke 투명도 초기화
                        _strokeOpacity = 1.0;
                        if (StrokeOpacitySlider != null)
                        {
                            StrokeOpacitySlider.Value = 100;
                        }
                        if (StrokeOpacityValue != null)
                        {
                            StrokeOpacityValue.Text = "100%";
                        }
                        
                        // ✅ Fill 투명도 초기화 (기본값: Transparent = 0%)
                        _fillOpacity = 0.0;
                        if (FillOpacitySlider != null)
                        {
                            FillOpacitySlider.Value = 0;
                        }
                        if (FillOpacityValue != null)
                        {
                            FillOpacityValue.Text = "0%";
                        }
                        
                        // ✅ Stroke 색상 스와치 초기화
                        UpdateStrokeColorSwatch();
                        
                        // ✅ Fill 색상 스와치 초기화
                        UpdateFillColorSwatch();
                        
                        // 슬라이더 값 설정 (기본값으로)
                        if (PenStrokeWidthSlider != null)
                        {
                            PenStrokeWidthSlider.Value = _strokeWidth;
                            // ✅ PreviewMouseDown과 MouseUp 이벤트 추가 (편집 모드에서 LostFocus 방지)
                            PenStrokeWidthSlider.PreviewMouseDown += StrokeWidthSlider_PreviewMouseDown;
                            PenStrokeWidthSlider.MouseUp += StrokeWidthSlider_MouseUp;
                            FileLogger.Log($"✅ PenStrokeWidthSlider set to {_strokeWidth}");
                        }
                        
                        // ✅ Width TextBox 초기화
                        if (PenStrokeWidthTextBox != null)
                        {
                            PenStrokeWidthTextBox.Text = $"{(int)_strokeWidth}";
                        }
                        
                        // ✅ FontSizeSlider에도 이벤트 추가
                        if (FontSizeSlider != null)
                        {
                            FontSizeSlider.PreviewMouseDown += FontSizeSlider_PreviewMouseDown;
                            FontSizeSlider.MouseUp += FontSizeSlider_MouseUp;
                            FileLogger.Log("✅ FontSizeSlider events connected");
                        }
                        
                        // ✅ Font Size TextBox 초기화
                        if (FontSizeTextBox != null)
                        {
                            FontSizeTextBox.Text = $"{(int)_fontSize}";
                        }
            
            // 펜 두께 미리보기 업데이트
            UpdatePenStrokePreview();
            
                        // 상태 텍스트 업데이트
            if (CurrentToolText != null)
                CurrentToolText.Text = "Selected tool: Pen";
            if (StatusText != null)
                            StatusText.Text = "Red Pen (5px) - Ready to draw";
            
                        // 오른쪽 속성 패널 표시 (펜 도구 선택됨)
            UpdatePropertiesPanel();
                
                        FileLogger.Log("✅ SetDefaultToolAndColor UI update completed");
                    }
                    catch (Exception ex)
                    {
                        FileLogger.Log($"❌ Error in UI update: {ex.Message}");
                    }
                }), DispatcherPriority.Loaded);
                
            }
            catch (Exception ex)
            {
                FileLogger.Log($"❌ SetDefaultToolAndColor failed: {ex.Message}");
            }
        }
        
        // 새로운 도구들에 대한 이벤트 핸들러
        private void Undo_Click(object sender, RoutedEventArgs e)
        {
            if (_undoStack.Count > 0)
            {
                // 현재 상태를 redo 스택에 저장
                var currentState = new List<UIElement>();
                foreach (UIElement child in EditorCanvas.Children)
                {
                    currentState.Add(child);
                }
                _redoStack.Push(currentState);
                
                // 현재 비트맵을 redo 스택에 저장
                if (_workingBitmap != null && _originalBitmap != null)
                {
                    _redoBitmapStack.Push(((System.Drawing.Bitmap)_workingBitmap.Clone(), (System.Drawing.Bitmap)_originalBitmap.Clone()));
                }
                
                // undo 스택에서 이전 상태 복원
                var previousState = _undoStack.Pop();
                EditorCanvas.Children.Clear();
                foreach (var element in previousState)
                {
                    EditorCanvas.Children.Add(element);
                }
                
                // 비트맵 상태도 복원 (있는 경우)
                if (_undoBitmapStack.Count > 0)
                {
                    var previousBitmaps = _undoBitmapStack.Pop();
                    _workingBitmap?.Dispose();
                    _originalBitmap?.Dispose();
                    _workingBitmap = previousBitmaps.working;
                    _originalBitmap = previousBitmaps.original;
                    LoadImage();
                    
                    // ✅ 자르기 상태 플래그 업데이트 (원본 크기와 비교)
                    var restoredRedoBitmap = _workingBitmap;
                    var initialBitmap = _initialBitmap;
                    _isCropped = initialBitmap != null && restoredRedoBitmap != null &&
                                 (restoredRedoBitmap.Width != initialBitmap.Width ||
                                  restoredRedoBitmap.Height != initialBitmap.Height);
                    
                    // ✅ 비트맵 복원 후 줌/팬 초기화 및 중앙 정렬
                    if (_isCropped)
                    {
                        // 자르기 상태면 자르기 후 중앙 정렬 로직 적용
                        if (ImageMatrixTransform != null)
                        {
                            ImageMatrixTransform.Matrix = Matrix.Identity;
                        }
                        _zoomLevel = 1.0;
                        _initialZoomLevel = 1.0;
                        _panOffset = new Point(0, 0);
                        _zoomCenter = new Point(0, 0);
                        
                        var restoredWorkingBitmap = _workingBitmap;
                        if (restoredWorkingBitmap != null)
                        {
                            EditorCanvas.Width = restoredWorkingBitmap.Width;
                            EditorCanvas.Height = restoredWorkingBitmap.Height;
                        }
                        
                        this.Dispatcher.Invoke(() =>
                        {
                            var scrollViewer = this.FindName("ImageScrollViewer") as ScrollViewer;
                            if (scrollViewer != null)
                            {
                                scrollViewer.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
                                scrollViewer.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
                                scrollViewer.HorizontalContentAlignment = HorizontalAlignment.Center;
                                scrollViewer.VerticalContentAlignment = VerticalAlignment.Center;
                                scrollViewer.ScrollToHorizontalOffset(0);
                                scrollViewer.ScrollToVerticalOffset(0);
                            }
                            
                            var canvasContainer = this.FindName("CanvasContainer") as Grid;
                            if (canvasContainer != null && restoredWorkingBitmap != null)
                            {
                                canvasContainer.Width = restoredWorkingBitmap.Width;
                                canvasContainer.Height = restoredWorkingBitmap.Height;
                                canvasContainer.MaxWidth = restoredWorkingBitmap.Width;
                                canvasContainer.MaxHeight = restoredWorkingBitmap.Height;
                                canvasContainer.MinWidth = restoredWorkingBitmap.Width;
                                canvasContainer.MinHeight = restoredWorkingBitmap.Height;
                                canvasContainer.HorizontalAlignment = HorizontalAlignment.Center;
                                canvasContainer.VerticalAlignment = VerticalAlignment.Center;
                                
                                EditorCanvas.HorizontalAlignment = HorizontalAlignment.Left;
                                EditorCanvas.VerticalAlignment = VerticalAlignment.Top;
                                Canvas.SetLeft(EditorCanvas, 0);
                                Canvas.SetTop(EditorCanvas, 0);
                                
                                var imageDisplay = ImageDisplay;
                                if (imageDisplay != null)
                                {
                                    Canvas.SetLeft(imageDisplay, 0);
                                    Canvas.SetTop(imageDisplay, 0);
                                }
                            }
                            
                            this.UpdateLayout();
                            if (scrollViewer != null)
                            {
                                scrollViewer.UpdateLayout();
                                scrollViewer.ScrollToHorizontalOffset(0);
                                scrollViewer.ScrollToVerticalOffset(0);
                            }
                            if (canvasContainer != null) canvasContainer.UpdateLayout();
                            EditorCanvas.UpdateLayout();
                            
                            // 한 번 더 레이아웃 업데이트
                            this.Dispatcher.BeginInvoke(() =>
                            {
                                if (scrollViewer != null)
                                {
                                    scrollViewer.ScrollToHorizontalOffset(0);
                                    scrollViewer.ScrollToVerticalOffset(0);
                                }
                            }, System.Windows.Threading.DispatcherPriority.Loaded);
                        }, System.Windows.Threading.DispatcherPriority.Loaded);
                    }
                    else
                    {
                        // 자르기 전 상태면 일반 초기화
                        ResetZoomAndPan();
                    }
                }
                
                StatusText.Text = "실행 취소되었습니다.";
            }
            else
            {
                StatusText.Text = "실행 취소할 내용이 없습니다.";
            }
        }
        
        private void Redo_Click(object sender, RoutedEventArgs e)
        {
            if (_redoStack.Count > 0)
            {
                // 현재 상태를 undo 스택에 저장
                var currentState = new List<UIElement>();
                foreach (UIElement child in EditorCanvas.Children)
                {
                    currentState.Add(child);
                }
                _undoStack.Push(currentState);
                
                // 현재 비트맵을 undo 스택에 저장
                if (_workingBitmap != null && _originalBitmap != null)
                {
                    _undoBitmapStack.Push(((System.Drawing.Bitmap)_workingBitmap.Clone(), (System.Drawing.Bitmap)_originalBitmap.Clone()));
                }
                
                // redo 스택에서 다음 상태 복원
                var nextState = _redoStack.Pop();
                EditorCanvas.Children.Clear();
                foreach (var element in nextState)
                {
                    EditorCanvas.Children.Add(element);
                }
                
                // 비트맵 상태도 복원 (있는 경우)
                if (_redoBitmapStack.Count > 0)
                {
                    var nextBitmaps = _redoBitmapStack.Pop();
                    _workingBitmap?.Dispose();
                    _originalBitmap?.Dispose();
                    _workingBitmap = nextBitmaps.working;
                    _originalBitmap = nextBitmaps.original;
                    LoadImage();
                    
                    var restoredRedoBitmap = _workingBitmap;
                    var initialRedoBitmap = _initialBitmap;
                    // ✅ 자르기 상태 플래그 업데이트 (원본 크기와 비교)
                    _isCropped = initialRedoBitmap != null && restoredRedoBitmap != null &&
                                 (restoredRedoBitmap.Width != initialRedoBitmap.Width ||
                                  restoredRedoBitmap.Height != initialRedoBitmap.Height);
                    
                    // ✅ 비트맵 복원 후 줌/팬 초기화 및 중앙 정렬
                    if (_isCropped)
                    {
                        // 자르기 상태면 자르기 후 중앙 정렬 로직 적용
                        if (ImageMatrixTransform != null)
                        {
                            ImageMatrixTransform.Matrix = Matrix.Identity;
                        }
                        _zoomLevel = 1.0;
                        _initialZoomLevel = 1.0;
                        _panOffset = new Point(0, 0);
                        _zoomCenter = new Point(0, 0);
                        
                        if (restoredRedoBitmap != null)
                        {
                            EditorCanvas.Width = restoredRedoBitmap.Width;
                            EditorCanvas.Height = restoredRedoBitmap.Height;
                        }
                        
                        this.Dispatcher.Invoke(() =>
                        {
                            var scrollViewer = this.FindName("ImageScrollViewer") as ScrollViewer;
                            if (scrollViewer != null)
                            {
                                scrollViewer.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
                                scrollViewer.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
                                scrollViewer.HorizontalContentAlignment = HorizontalAlignment.Center;
                                scrollViewer.VerticalContentAlignment = VerticalAlignment.Center;
                                scrollViewer.ScrollToHorizontalOffset(0);
                                scrollViewer.ScrollToVerticalOffset(0);
                            }
                            
                            var canvasContainer = this.FindName("CanvasContainer") as Grid;
                            if (canvasContainer != null && restoredRedoBitmap != null)
                            {
                                canvasContainer.Width = restoredRedoBitmap.Width;
                                canvasContainer.Height = restoredRedoBitmap.Height;
                                canvasContainer.MaxWidth = restoredRedoBitmap.Width;
                                canvasContainer.MaxHeight = restoredRedoBitmap.Height;
                                canvasContainer.MinWidth = restoredRedoBitmap.Width;
                                canvasContainer.MinHeight = restoredRedoBitmap.Height;
                                canvasContainer.HorizontalAlignment = HorizontalAlignment.Center;
                                canvasContainer.VerticalAlignment = VerticalAlignment.Center;
                                
                                EditorCanvas.HorizontalAlignment = HorizontalAlignment.Left;
                                EditorCanvas.VerticalAlignment = VerticalAlignment.Top;
                                Canvas.SetLeft(EditorCanvas, 0);
                                Canvas.SetTop(EditorCanvas, 0);
                                
                                var imageDisplay = ImageDisplay;
                                if (imageDisplay != null)
                                {
                                    Canvas.SetLeft(imageDisplay, 0);
                                    Canvas.SetTop(imageDisplay, 0);
                                }
                            }
                            
                            this.UpdateLayout();
                            if (scrollViewer != null)
                            {
                                scrollViewer.UpdateLayout();
                                scrollViewer.ScrollToHorizontalOffset(0);
                                scrollViewer.ScrollToVerticalOffset(0);
                            }
                            if (canvasContainer != null) canvasContainer.UpdateLayout();
                            EditorCanvas.UpdateLayout();
                            
                            // 한 번 더 레이아웃 업데이트
                            this.Dispatcher.BeginInvoke(() =>
                            {
                                if (scrollViewer != null)
                                {
                                    scrollViewer.ScrollToHorizontalOffset(0);
                                    scrollViewer.ScrollToVerticalOffset(0);
                                }
                            }, System.Windows.Threading.DispatcherPriority.Loaded);
                        }, System.Windows.Threading.DispatcherPriority.Loaded);
                    }
                    else
                    {
                        // 자르기 전 상태면 일반 초기화
                        ResetZoomAndPan();
                    }
                }
                
                StatusText.Text = "다시 실행되었습니다.";
            }
            else
            {
                StatusText.Text = "다시 실행할 내용이 없습니다.";
            }
        }
        
        private void Clear_Click(object sender, RoutedEventArgs e)
        {
            // 확인 팝업 없이 바로 초기화
            // 이미지를 제외한 모든 편집 요소 삭제
            var elementsToRemove = EditorCanvas.Children.Cast<UIElement>()
                .Where(e => e != ImageDisplay)
                .ToList();
            
            foreach (var element in elementsToRemove)
            {
                EditorCanvas.Children.Remove(element);
            }
            
            // Undo/Redo 스택 초기화
            _undoStack.Clear();
            _redoStack.Clear();
            
            // 비트맵 스택도 초기화하고 메모리 해제
            while (_undoBitmapStack.Count > 0)
            {
                var bitmaps = _undoBitmapStack.Pop();
                bitmaps.working?.Dispose();
                bitmaps.original?.Dispose();
            }
            while (_redoBitmapStack.Count > 0)
            {
                var bitmaps = _redoBitmapStack.Pop();
                bitmaps.working?.Dispose();
                bitmaps.original?.Dispose();
            }
            
            // 완료된 그리기 경로 초기화
            _completedPenPaths.Clear();
            _completedEraserPaths.Clear();
            _penPoints.Clear();
            _eraserPoints.Clear();
            
            _selectedTextBorder = null;
            
            // 에디터창을 처음 열었을 때의 상태로 복원 (_initialBitmap 사용)
            if (_initialBitmap != null)
            {
                _originalBitmap?.Dispose();
                _workingBitmap?.Dispose();
                _originalBitmap = (System.Drawing.Bitmap)_initialBitmap.Clone();
                _workingBitmap = (System.Drawing.Bitmap)_initialBitmap.Clone();
                LoadImage(); // 이미지 다시 로드
                
                // ✅ 이미지 로드 후 레이아웃 업데이트 보장 (비동기)
                this.Dispatcher.BeginInvoke(() =>
                {
                    this.UpdateLayout();
                    EditorCanvas.UpdateLayout();
                    var canvasContainer = this.FindName("CanvasContainer") as Grid;
                    if (canvasContainer != null)
                    {
                        canvasContainer.UpdateLayout();
                    }
                }, System.Windows.Threading.DispatcherPriority.Loaded);
            }
            
            // ✅ 자르기 상태 플래그 리셋
            _isCropped = false;
            
            // ✅ 초기화 후 줌/팬 초기화 (원래 화면으로 복원)
            ResetZoomAndPan();
            
            // ✅ 초기화 후 원래 위치(중앙 정렬)로 복원
            // ResetZoomAndPan()의 Dispatcher.BeginInvoke가 완료된 후 실행되도록 더 낮은 우선순위 사용
            this.Dispatcher.BeginInvoke(() =>
            {
                var scrollViewer = this.FindName("ImageScrollViewer") as ScrollViewer;
                if (scrollViewer != null)
                {
                    // 스크롤바 복원 (자르기 상태에서 Disabled였던 것을 복원)
                    scrollViewer.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
                    scrollViewer.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
                    
                    // ✅ ScrollViewer의 내용 정렬을 좌측 상단으로 설정
                    scrollViewer.HorizontalContentAlignment = HorizontalAlignment.Left;
                    scrollViewer.VerticalContentAlignment = VerticalAlignment.Top;
                }
                
                var canvasContainer = this.FindName("CanvasContainer") as Grid;
                if (canvasContainer != null)
                {
                    // ✅ CanvasContainer도 좌측 상단 정렬로 설정
                    canvasContainer.HorizontalAlignment = HorizontalAlignment.Left;
                    canvasContainer.VerticalAlignment = VerticalAlignment.Top;
                }
                
                // 레이아웃 강제 업데이트
                this.UpdateLayout();
                if (scrollViewer != null) scrollViewer.UpdateLayout();
                if (canvasContainer != null) canvasContainer.UpdateLayout();
                EditorCanvas.UpdateLayout();
            }, System.Windows.Threading.DispatcherPriority.ContextIdle);
            
            // ✅ ResetZoomAndPan() 완료 후 좌측 상단 정렬 재확인
            this.Dispatcher.BeginInvoke(() =>
            {
                var scrollViewer = this.FindName("ImageScrollViewer") as ScrollViewer;
                if (scrollViewer != null && _workingBitmap != null)
                {
                    // ✅ ScrollViewer 내용 정렬을 좌측 상단으로 재확인
                    scrollViewer.HorizontalContentAlignment = HorizontalAlignment.Left;
                    scrollViewer.VerticalContentAlignment = VerticalAlignment.Top;
                    
                    // 사용 가능한 영역 계산
                    double windowWidth = this.ActualWidth > 0 ? this.ActualWidth : 900;
                    double windowHeight = this.ActualHeight > 0 ? this.ActualHeight : 750;
                    double availableWidth = Math.Max(windowWidth - 56 - 20, 824);
                    double availableHeight = Math.Max(windowHeight - 110 - 20, 620);
                    if (availableWidth <= 824 || availableHeight <= 620)
                    {
                        availableWidth = 824;
                        availableHeight = 620;
                    }
                    
                    // ScrollViewer의 실제 뷰포트 크기 가져오기
                    double viewportWidth = scrollViewer.ViewportWidth > 0 ? scrollViewer.ViewportWidth : availableWidth;
                    double viewportHeight = scrollViewer.ViewportHeight > 0 ? scrollViewer.ViewportHeight : availableHeight;
                    
                    // ✅ EditorCanvas의 실제 크기 확인 (레이아웃 업데이트 후)
                    EditorCanvas.UpdateLayout();
                    double containerWidth = _workingBitmap.Width * _zoomLevel;
                    double containerHeight = _workingBitmap.Height * _zoomLevel;
                    
                    if (EditorCanvas.ActualWidth > 0 && EditorCanvas.ActualHeight > 0)
                    {
                        containerWidth = EditorCanvas.ActualWidth;
                        containerHeight = EditorCanvas.ActualHeight;
                    }
                    else
                    {
                        // EditorCanvas 크기가 없으면 CanvasContainer 확인
                        var canvasContainer = this.FindName("CanvasContainer") as Grid;
                        if (canvasContainer != null)
                        {
                            canvasContainer.UpdateLayout();
                            if (canvasContainer.ActualWidth > 0 && canvasContainer.ActualHeight > 0)
                            {
                                containerWidth = canvasContainer.ActualWidth;
                                containerHeight = canvasContainer.ActualHeight;
                            }
                        }
                    }
                    
                    // ✅ 작은 이미지일 때 여백 추가 (최소 20px 여백)
                    const double MIN_MARGIN = 20;
                    var canvasContainer2 = this.FindName("CanvasContainer") as Grid;
                    if (canvasContainer2 != null)
                    {
                        if (containerWidth < viewportWidth - MIN_MARGIN * 2)
                        {
                            // 작은 이미지: 좌측 상단에 붙이되 여백 추가
                            canvasContainer2.Margin = new Thickness(MIN_MARGIN, MIN_MARGIN, 0, 0);
                        }
                        else
                        {
                            // 큰 이미지: 여백 없이 좌측 상단에 붙이기
                            canvasContainer2.Margin = new Thickness(0);
                        }
                        canvasContainer2.HorizontalAlignment = HorizontalAlignment.Left;
                        canvasContainer2.VerticalAlignment = VerticalAlignment.Top;
                        canvasContainer2.UpdateLayout();
                    }
                    
                    // ✅ 항상 좌측 상단부터 시작 (스크롤 위치 0, 0)
                    scrollViewer.ScrollToHorizontalOffset(0);
                    scrollViewer.ScrollToVerticalOffset(0);
                    
                    scrollViewer.UpdateLayout();
                    this.UpdateLayout();
                    
                    FileLogger.Log($"📍 Clear: WorkingBitmap={_workingBitmap.Width}x{_workingBitmap.Height}, Zoom={_zoomLevel:F4}, Viewport: {viewportWidth}x{viewportHeight}, Container: {containerWidth}x{containerHeight}, Position: Left-Top (small image margin: {containerWidth < viewportWidth - MIN_MARGIN * 2})");
                }
            }, System.Windows.Threading.DispatcherPriority.Loaded);
            
            // ✅ 도구 선택도 기본값으로 리셋 (Pen 도구로, 기본 색상/두께로)
            SetDefaultToolAndColor();
            
            StatusText.Text = "모든 편집 내용이 삭제되었습니다.";
            FileLogger.Log("🧹 Clear all edits (including mosaic/blur/crop) - no confirmation popup");
        }
        
        // Save 버튼 클릭 이벤트 핸들러
        private void Save_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                FileLogger.Log("💾 Save button clicked");
                
                // 텍스트 편집 중이면 완료 처리
                FinishTextEditing();
                
                // ★★★★★★★★★★★★★★★★★★★★★★★
                // ★ RenderTargetBitmap으로 캔버스 직접 캡처 (버그 수정) ★
                // ★★★★★★★★★★★★★★★★★★★★★★★
                
                if (string.IsNullOrEmpty(_currentEditingFilePath))
                {
                    FileLogger.Log("❌ [Save Error] _currentEditingFilePath가 null입니다.");
                    if (StatusText != null)
                        StatusText.Text = "저장 실패: 파일 경로를 찾을 수 없습니다.";
                    return;
                }
                
                // ★★★★★★★★★★★★★★★★★★★★★★★
                // ★ 레이어 병합: 원본 이미지 + 편집 내용 병합 ★
                // ★★★★★★★★★★★★★★★★★★★★★★★
                
                // --- 1. 원본 이미지 정보 가져오기 (렌더링 전에) ---
                BitmapSource? originalImage = null;
                int imageWidth = 0;
                int imageHeight = 0;
                double dpiX = 96;
                double dpiY = 96;
                
                // 원본 이미지 정보만 가져오기 (렌더링을 위해 ImageDisplay.Source는 유지)
                if (ImageDisplay != null && ImageDisplay.Source != null)
                {
                    var sourceBitmap = ImageDisplay.Source as BitmapSource;
                    if (sourceBitmap != null)
                    {
                        imageWidth = sourceBitmap.PixelWidth;
                        imageHeight = sourceBitmap.PixelHeight;
                        dpiX = sourceBitmap.DpiX;
                        dpiY = sourceBitmap.DpiY;
                        originalImage = sourceBitmap; // 참조만 저장 (렌더링 후에 복사)
                        FileLogger.Log($"✅ [Save] 원본 이미지 정보 가져오기: {imageWidth}x{imageHeight}, DPI: {dpiX}x{dpiY}");
                    }
                }
                
                // 원본 이미지가 없으면 _workingBitmap에서 가져오기 시도
                if (originalImage == null && _workingBitmap != null)
                {
                    imageWidth = _workingBitmap.Width;
                    imageHeight = _workingBitmap.Height;
                    FileLogger.Log($"✅ [Save] _workingBitmap에서 원본 이미지 크기 가져오기: {imageWidth}x{imageHeight}");
                }
                
                if (imageWidth == 0 || imageHeight == 0)
                {
                    FileLogger.Log("❌ [Save Error] 원본 이미지 크기를 찾을 수 없습니다.");
                    if (StatusText != null)
                        StatusText.Text = "저장 실패: 원본 이미지 크기를 찾을 수 없습니다.";
                    return;
                }
                
                // --- 2. EditorCanvas 전체를 렌더링 (모든 편집 요소 포함) - ImageDisplay.Source가 아직 설정되어 있을 때 ---
                
                // 저장 전에 회전 아이콘과 X 표시 숨기기
                var iconsToHide = EditorCanvas.Children.OfType<TextBlock>()
                    .Where(tb => (tb.Text == "⟲" || tb.Text == "✕") && tb.Tag != null)
                    .ToList();
                
                foreach (var icon in iconsToHide)
                {
                    icon.Visibility = Visibility.Collapsed;
                }
                
                // UI 업데이트 강제 적용
                EditorCanvas.UpdateLayout();
                
                // 캔버스 크기 가져오기
                var canvas = this.EditorCanvas;
                System.Windows.Size canvasSize = new System.Windows.Size(canvas.ActualWidth, canvas.ActualHeight);
                
                FileLogger.Log($"💾 Canvas size: {canvasSize.Width}x{canvasSize.Height}");
                
                // 캔버스 전체를 렌더링
                RenderTargetBitmap canvasBitmap = new RenderTargetBitmap(
                    (int)canvasSize.Width,
                    (int)canvasSize.Height,
                    96d, 96d,
                    PixelFormats.Pbgra32);
                
                canvasBitmap.Render(canvas);
                canvasBitmap.Freeze();
                
                FileLogger.Log($"💾 Canvas rendered: {canvasBitmap.PixelWidth}x{canvasBitmap.PixelHeight}");
                
                // 렌더링 완료 후 아이콘들 다시 표시
                foreach (var icon in iconsToHide)
                {
                    icon.Visibility = Visibility.Visible;
                }
                
                // --- 3. 원본 이미지 영역만 잘라내기 및 리사이징 ---
                
                BitmapSource finalBitmapSource;
                
                if (ImageMatrixTransform != null && originalImage != null)
                {
                    // 화면 좌표를 원본 이미지 좌표로 변환
                    Point imageOrigin = GetImagePoint(new Point(0, 0));
                    Point imageOneX = GetImagePoint(new Point(1, 0));
                    double pixelScale = (imageOneX - imageOrigin).Length;
                    
                    if (pixelScale <= 0)
                    {
                        pixelScale = 1.0;
                    }
                    
                    FileLogger.Log($"💾 Image origin: ({imageOrigin.X:F2}, {imageOrigin.Y:F2}), Pixel scale: {pixelScale:F4}");
                    
                    // 렌더링된 비트맵에서 원본 이미지 영역만 잘라내기
                    int cropX = (int)(imageOrigin.X / pixelScale);
                    int cropY = (int)(imageOrigin.Y / pixelScale);
                    int cropWidth = (int)(imageWidth / pixelScale);
                    int cropHeight = (int)(imageHeight / pixelScale);
                    
                    // 클리핑
                    cropX = Math.Max(0, Math.Min(cropX, canvasBitmap.PixelWidth - 1));
                    cropY = Math.Max(0, Math.Min(cropY, canvasBitmap.PixelHeight - 1));
                    cropWidth = Math.Min(cropWidth, canvasBitmap.PixelWidth - cropX);
                    cropHeight = Math.Min(cropHeight, canvasBitmap.PixelHeight - cropY);
                    
                    FileLogger.Log($"💾 Cropping: X={cropX}, Y={cropY}, W={cropWidth}, H={cropHeight} (original: {imageWidth}x{imageHeight})");
                    
                    if (cropWidth > 0 && cropHeight > 0)
                    {
                        finalBitmapSource = new CroppedBitmap(
                            canvasBitmap,
                            new Int32Rect(cropX, cropY, cropWidth, cropHeight));
                        
                        // 원본 크기로 리사이징
                        if (finalBitmapSource.PixelWidth != imageWidth || 
                            finalBitmapSource.PixelHeight != imageHeight)
                        {
                            FileLogger.Log($"⚠️ Cropped size mismatch: {finalBitmapSource.PixelWidth}x{finalBitmapSource.PixelHeight} vs {imageWidth}x{imageHeight}, resizing...");
                            
                            var scaleTransform = new ScaleTransform(
                                (double)imageWidth / finalBitmapSource.PixelWidth,
                                (double)imageHeight / finalBitmapSource.PixelHeight);
                            
                            finalBitmapSource = new TransformedBitmap(finalBitmapSource, scaleTransform);
                            FileLogger.Log($"✅ Resized to original size: {finalBitmapSource.PixelWidth}x{finalBitmapSource.PixelHeight}");
                        }
                    }
                    else
                    {
                        FileLogger.Log($"⚠️ Invalid crop area, using full canvas bitmap");
                        finalBitmapSource = canvasBitmap;
                    }
                }
                else
                {
                    // MatrixTransform이 없으면 전체 캔버스 비트맵 사용
                    finalBitmapSource = canvasBitmap;
                }
                
                finalBitmapSource.Freeze();
                
                FileLogger.Log($"✅ [Save] 레이어 병합 완료: {finalBitmapSource.PixelWidth}x{finalBitmapSource.PixelHeight}");
                
                // --- 파일 잠금 방지: ImageDisplay.Source를 null로 설정하여 파일 핸들 해제 (렌더링 후) ---
                try
                {
                    if (ImageDisplay != null)
                    {
                        ImageDisplay.Source = null;
                        System.GC.Collect();
                        System.GC.WaitForPendingFinalizers();
                        FileLogger.Log("✅ [Save] ImageDisplay.Source 해제 완료 (파일 핸들 해제)");
                    }
                }
                catch (Exception sourceEx)
                {
                    FileLogger.Log($"⚠️ [Save] ImageDisplay.Source 해제 실패 (무시): {sourceEx.Message}");
                }
                
                // --- 3. 디스크의 원본 파일에 덮어쓰기 ---
                
                try
                {
                    // 폴더가 없으면 생성
                    string? directory = System.IO.Path.GetDirectoryName(_currentEditingFilePath);
                    if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                    {
                        Directory.CreateDirectory(directory);
                        FileLogger.Log($"💾 Created directory: {directory}");
                    }
                    
                    // ★★★ 핵심: 디스크에 덮어쓰기 (파일 잠금 방지: 임시 파일로 저장 후 교체) ★★★
                    string tempFilePath = _currentEditingFilePath + ".tmp";
                    
                    try
                    {
                        // 1. 임시 파일로 저장 (원본 파일을 건드리지 않음)
                        using (var fileStream = new FileStream(tempFilePath, FileMode.Create, FileAccess.Write, FileShare.None))
                        {
                            BitmapEncoder encoder = new PngBitmapEncoder();
                            
                            // '캔버스 렌더샷'이 아닌 '잘라낸 최종본'을 저장합니다.
                            encoder.Frames.Add(BitmapFrame.Create(finalBitmapSource));
                            encoder.Save(fileStream);
                        }
                        
                        // ★★★★★★★★★★★★★★★★★★★★★★★
                        // ★ 파일 잠금 해제: GC 강제 실행 (파일 삭제/이동 직전) ★
                        // ★★★★★★★★★★★★★★★★★★★★★★★
                        System.GC.Collect();
                        System.GC.WaitForPendingFinalizers();
                        FileLogger.Log("✅ [Save] GC 강제 실행으로 파일 핸들 해제 시도");
                        
                        // 짧은 지연 (GC가 파일 핸들을 완전히 해제할 시간 확보)
                        System.Threading.Thread.Sleep(100);
                        
                        // 2. 원본 파일을 백업 파일로 이름 변경 (삭제 대신)
                        // 파일이 잠겨있어도 이름 변경은 가능할 수 있음
                        string backupFilePath = _currentEditingFilePath + ".bak";
                        bool renamed = false;
                        
                        try
                        {
                            // 기존 백업 파일이 있으면 삭제
                            if (File.Exists(backupFilePath))
                            {
                                File.Delete(backupFilePath);
                            }
                            
                            // 원본 파일을 백업 파일로 이름 변경 시도
                            if (File.Exists(_currentEditingFilePath))
                            {
                                File.Move(_currentEditingFilePath, backupFilePath);
                                renamed = true;
                                FileLogger.Log($"✅ [Save] 원본 파일을 백업 파일로 이름 변경: {backupFilePath}");
                            }
                            else
                            {
                                renamed = true; // 파일이 없으면 이미 삭제된 상태
                            }
                        }
                        catch (IOException ioEx)
                        {
                            FileLogger.Log($"⚠️ [Save] 파일 이름 변경 실패: {ioEx.Message}");
                            // 이름 변경 실패 시 삭제 시도
                            try
                            {
                                if (File.Exists(_currentEditingFilePath))
                                {
                                    File.Delete(_currentEditingFilePath);
                                    renamed = true;
                                    FileLogger.Log($"✅ [Save] 파일 삭제 성공");
                                }
                                else
                                {
                                    renamed = true;
                                }
                            }
                            catch (Exception delEx)
                            {
                                FileLogger.Log($"❌ [Save] 파일 삭제도 실패: {delEx.Message}");
                                // 삭제 실패 시에도 계속 진행 (임시 파일을 새 이름으로 저장)
                                renamed = false;
                            }
                        }
                        
                        // 3. 임시 파일을 원본 파일로 교체 (Atomic operation)
                        if (renamed || !File.Exists(_currentEditingFilePath))
                        {
                            File.Move(tempFilePath, _currentEditingFilePath);
                            FileLogger.Log($"✅ [Save] 임시 파일을 원본 파일로 교체 완료");
                            
                            // 백업 파일 정리 (성공 후)
                            try
                            {
                                if (File.Exists(backupFilePath))
                                {
                                    File.Delete(backupFilePath);
                                    FileLogger.Log($"✅ [Save] 백업 파일 정리 완료");
                                }
                            }
                            catch { }
                        }
                        else
                        {
                            // 파일 이름 변경/삭제 실패 시 임시 파일을 새 이름으로 저장 (성공으로 처리)
                            string newFilePath = _currentEditingFilePath.Replace(".png", "_edited.png");
                            try
                            {
                                // 기존 _edited.png 파일이 있으면 먼저 삭제
                                if (File.Exists(newFilePath))
                                {
                                    try
                                    {
                                        File.Delete(newFilePath);
                                        FileLogger.Log($"✅ [Save] 기존 _edited.png 파일 삭제 완료: {newFilePath}");
                                    }
                                    catch (Exception delEx)
                                    {
                                        FileLogger.Log($"⚠️ [Save] 기존 _edited.png 파일 삭제 실패 (무시): {delEx.Message}");
                                    }
                                }
                                
                                File.Move(tempFilePath, newFilePath);
                                FileLogger.Log($"⚠️ [Save] 원본 파일이 잠겨있어 새 파일로 저장: {newFilePath}");
                                
                                // 새 파일 경로로 업데이트
                                _currentEditingFilePath = newFilePath;
                                FileLogger.Log($"✅ [Save] 새 파일로 저장 완료: {newFilePath}");
                                
                                // MainWindow에 파일 경로 변경 알림
                                if (FilePathChanged != null)
                                {
                                    FilePathChanged.Invoke(newFilePath);
                                    FileLogger.Log($"✅ [Save] FilePathChanged event fired: {newFilePath}");
                                }
                                
                                // 사용자에게 알림 (성공 메시지)
                                System.Windows.MessageBox.Show(
                                    $"원본 파일이 사용 중이어서 새 파일로 저장했습니다:\n{newFilePath}",
                                    "저장 완료",
                                    System.Windows.MessageBoxButton.OK,
                                    System.Windows.MessageBoxImage.Information);
                            }
                            catch (Exception moveEx)
                            {
                                // 새 파일로 저장도 실패한 경우에만 예외 throw
                                FileLogger.Log($"❌ [Save Error] 새 파일로 저장 실패: {moveEx.Message}");
                                throw;
                            }
                        }
                    }
                    catch (Exception saveEx)
                    {
                        // 임시 파일 정리
                        try 
                        { 
                            if (File.Exists(tempFilePath)) 
                                File.Delete(tempFilePath); 
                        } 
                        catch { }
                        
                        FileLogger.Log($"❌ [Save Error] 파일 저장 중 예외 발생: {saveEx.Message}");
                        throw;
                    }
                    
                    FileLogger.Log($"✅ [Save Success] 파일 덮어쓰기 완료: {_currentEditingFilePath}");
                    
                    // 상태 메시지 업데이트
                    if (StatusText != null)
                        StatusText.Text = "변경사항이 저장되었습니다.";
                    
                    // 편집 상태 초기화 (저장 완료)
                    _hasUnsavedChanges = false;
                    
                    // 이미지 변경 이벤트 발생 (썸네일 갱신을 위해)
                    // BitmapSource를 System.Drawing.Bitmap으로 변환
                    System.Drawing.Bitmap? savedBitmap = null;
                    try
                    {
                        // BitmapSource를 MemoryStream으로 인코딩한 후 Bitmap으로 변환
                        var encoder = new PngBitmapEncoder();
                        encoder.Frames.Add(BitmapFrame.Create(finalBitmapSource));
                        
                        using (var memoryStream = new MemoryStream())
                        {
                            encoder.Save(memoryStream);
                            memoryStream.Position = 0;
                            savedBitmap = new System.Drawing.Bitmap(memoryStream);
                        }
                        
                        if (ImageChanged != null && savedBitmap != null)
                        {
                            FileLogger.Log("💾 Invoking ImageChanged event from Save_Click");
                            ImageChanged.Invoke(savedBitmap);
                            FileLogger.Log("✅ ImageChanged event invoked from Save_Click");
                        }
                    }
                    catch (Exception convertEx)
                    {
                        FileLogger.Log($"⚠️ BitmapSource to Bitmap conversion failed: {convertEx.Message}");
                    }
                    
                    // 저장 성공 시 에디터 창 자동으로 닫기
                    _ = Dispatcher.BeginInvoke(new Action(() =>
                    {
                        FileLogger.Log("💾 Closing editor window after save");
                    
                    // ★★★★★★★★★★★★★★★★★★★★★★★
                    // ★ 저장 성공 시 DialogResult 설정 (MainWindow에서 저장 여부 확인용) ★
                    // ★★★★★★★★★★★★★★★★★★★★★★★
                    // 주의: ShowDialog()로 열었을 때만 DialogResult가 의미가 있음
                    // 현재는 Show()로 열고 있지만, 향후 ShowDialog() 전환 시 대비
                    try
                    {
                        this.DialogResult = true;
                        FileLogger.Log("✅ [Save] DialogResult = true 설정 완료");
                    }
                    catch (Exception dialogEx)
                    {
                        // Show()로 열린 창에서는 DialogResult를 설정할 수 없음 (예외 발생 가능)
                        FileLogger.Log($"⚠️ [Save] DialogResult 설정 실패 (무시): {dialogEx.Message}");
                    }
                    
                        this.Close();
                    }), System.Windows.Threading.DispatcherPriority.Normal);
                }
                catch (Exception ex)
                {
                    FileLogger.Log($"❌ [Save Error] 파일 덮어쓰기 실패: {ex.ToString()}");
                    System.Diagnostics.Debug.WriteLine($"❌ [Save Error] 파일 덮어쓰기 실패: {ex.Message}");
                    
                    if (StatusText != null)
                        StatusText.Text = "저장 중 오류가 발생했습니다.";
                    
                    MessageBox.Show($"이미지 저장에 실패했습니다: {ex.Message}", "저장 오류", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            catch (Exception ex)
            {
                FileLogger.Log($"❌ Save_Click 오류: {ex.Message}\n{ex.StackTrace}");
                if (StatusText != null)
                    StatusText.Text = "저장 중 오류가 발생했습니다.";
            }
        }
        
        #region Crop and Eraser Tools
        
        private UIElement CreateCropRect(double x, double y, double width, double height)
        {
            // ✅ 원본 이미지 좌표를 화면 좌표로 변환
            Point screenTopLeft = GetScreenPoint(new Point(x, y));
            Point screenBottomRight = GetScreenPoint(new Point(x + width, y + height));
            
            double screenWidth = Math.Abs(screenBottomRight.X - screenTopLeft.X);
            double screenHeight = Math.Abs(screenBottomRight.Y - screenTopLeft.Y);
            
            var rect = new System.Windows.Shapes.Rectangle
            {
                Width = screenWidth,
                Height = screenHeight,
                Stroke = new SolidColorBrush(Colors.Red), // 붉은 계열로 변경
                StrokeThickness = 2,
                StrokeDashArray = new DoubleCollection { 5, 5 },
                Fill = new SolidColorBrush(Color.FromArgb(30, 255, 0, 0)) // 붉은 계열 반투명
            };
            
            Canvas.SetLeft(rect, screenTopLeft.X);
            Canvas.SetTop(rect, screenTopLeft.Y);
            
            return rect;
        }
        
        private UIElement CreateTextRect(double x, double y, double width, double height)
        {
            // ✅ 원본 이미지 좌표를 화면 좌표로 변환
            Point screenTopLeft = GetScreenPoint(new Point(x, y));
            Point screenBottomRight = GetScreenPoint(new Point(x + width, y + height));
            
            double screenWidth = Math.Abs(screenBottomRight.X - screenTopLeft.X);
            double screenHeight = Math.Abs(screenBottomRight.Y - screenTopLeft.Y);
            
            var rect = new System.Windows.Shapes.Rectangle
            {
                Width = screenWidth,
                Height = screenHeight,
                Stroke = new SolidColorBrush(Color.FromArgb(150, 59, 130, 246)), // 반투명 파란색
                StrokeThickness = 2,
                StrokeDashArray = new DoubleCollection { 5, 5 },
                Fill = new SolidColorBrush(Color.FromArgb(20, 59, 130, 246)) // 매우 연한 파란색
            };
            
            Canvas.SetLeft(rect, screenTopLeft.X);
            Canvas.SetTop(rect, screenTopLeft.Y);
            
            return rect;
        }
        
        
        private void ApplyCrop()
        {
            try
            {
                var workingBitmap = _workingBitmap;
                var originalBitmap = _originalBitmap;
                if (workingBitmap == null || originalBitmap == null)
                {
                    FileLogger.Log("❌ [ApplyCrop] Working or original bitmap is null.");
                    return;
                }
                
                // ✅ _startPoint와 _endPoint는 이미 원본 이미지 좌표로 변환된 상태
                // (GetImagePoint()를 통해 변환됨)
                double imageX = Math.Min(_startPoint.X, _endPoint.X);
                double imageY = Math.Min(_startPoint.Y, _endPoint.Y);
                double imageWidth = Math.Abs(_endPoint.X - _startPoint.X);
                double imageHeight = Math.Abs(_endPoint.Y - _startPoint.Y);
                
                if (imageWidth <= 10 || imageHeight <= 10)
                {
                    if (StatusText != null)
                        StatusText.Text = "자르기 영역이 너무 작습니다.";
                    return;
                }
                
                // 정수 좌표로 변환 (픽셀 단위 정확도)
                int x = (int)Math.Round(imageX);
                int y = (int)Math.Round(imageY);
                int width = (int)Math.Round(imageWidth);
                int height = (int)Math.Round(imageHeight);
                
                FileLogger.Log($"✂️ Crop: StartPoint({_startPoint.X:F2},{_startPoint.Y:F2}), EndPoint({_endPoint.X:F2},{_endPoint.Y:F2})");
                FileLogger.Log($"✂️ Crop: Image coordinates ({imageX:F2},{imageY:F2} {imageWidth:F2}x{imageHeight:F2}) -> Pixel ({x},{y} {width}x{height})");
                FileLogger.Log($"✂️ Working bitmap size: {workingBitmap.Width}x{workingBitmap.Height}");
                FileLogger.Log($"✂️ Crop bounds check: x={x}, y={y}, width={width}, height={height}, maxX={workingBitmap.Width}, maxY={workingBitmap.Height}");
                
                // 범위 확인 및 클리핑
                x = Math.Max(0, Math.Min(x, workingBitmap.Width - 1));
                y = Math.Max(0, Math.Min(y, workingBitmap.Height - 1));
                width = Math.Min(width, workingBitmap.Width - x);
                height = Math.Min(height, workingBitmap.Height - y);
                
                if (width <= 0 || height <= 0)
                {
                    if (StatusText != null)
                        StatusText.Text = "유효하지 않은 자르기 영역입니다.";
                    FileLogger.Log($"❌ Invalid crop dimensions: {width}x{height}");
                    return;
                }
                
                // 새로운 자른 이미지 생성 (_workingBitmap에서 자르기 - 블러/모자이크 포함)
                System.Drawing.Bitmap croppedWorkingBitmap = new System.Drawing.Bitmap(width, height, workingBitmap.PixelFormat);
                using (Graphics g = Graphics.FromImage(croppedWorkingBitmap))
                {
                    BitmapHelper.SetHighQualityGraphics(g);
                    g.DrawImage(workingBitmap, 
                        new System.Drawing.Rectangle(0, 0, width, height),
                        new System.Drawing.Rectangle(x, y, width, height),
                        GraphicsUnit.Pixel);
                }
                
                // _originalBitmap도 같은 영역에서 자르기
                System.Drawing.Bitmap croppedOriginalBitmap = new System.Drawing.Bitmap(width, height, originalBitmap.PixelFormat);
                using (Graphics g = Graphics.FromImage(croppedOriginalBitmap))
                {
                    BitmapHelper.SetHighQualityGraphics(g);
                    g.DrawImage(originalBitmap, 
                        new System.Drawing.Rectangle(0, 0, width, height),
                        new System.Drawing.Rectangle(x, y, width, height),
                        GraphicsUnit.Pixel);
                }
                
                FileLogger.Log($"✂️ Cropped bitmap created: {croppedWorkingBitmap.Width}x{croppedWorkingBitmap.Height}");
                
                // 기존 비트맵 교체
                originalBitmap.Dispose();
                _originalBitmap = croppedOriginalBitmap;
                
                workingBitmap.Dispose();
                _workingBitmap = croppedWorkingBitmap;
                
                // 캔버스 모든 요소 제거 (이미지는 유지)
                var imageCopy = ImageDisplay;
                EditorCanvas.Children.Clear();
                EditorCanvas.Children.Add(imageCopy);
                
                // 이미지 다시 표시
                using (var memory = new MemoryStream())
                {
                    croppedWorkingBitmap.Save(memory, ImageFormat.Png);
                    memory.Position = 0;
                    
                    var bitmapImage = new BitmapImage();
                    bitmapImage.BeginInit();
                    bitmapImage.StreamSource = memory;
                    bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
                    bitmapImage.EndInit();
                    bitmapImage.Freeze();
                    
                    ImageDisplay.Source = bitmapImage;
                    ImageDisplay.Width = _workingBitmap.Width;
                    ImageDisplay.Height = _workingBitmap.Height;
                }
                
                // ✅ 자르기 상태 플래그 설정
                _isCropped = true;
                
                // ✅ 자르기 후 줌/팬 완전 초기화
                if (ImageMatrixTransform != null)
                {
                    ImageMatrixTransform.Matrix = Matrix.Identity;
                }
                _zoomLevel = 1.0;
                _initialZoomLevel = 1.0;
                _panOffset = new Point(0, 0);
                _zoomCenter = new Point(0, 0);
                
                // ✅ 캔버스 크기 조정 및 중앙 정렬
                EditorCanvas.Width = _workingBitmap.Width;
                EditorCanvas.Height = _workingBitmap.Height;
                
                // 즉시 레이아웃 업데이트
                this.Dispatcher.Invoke(() =>
                {
                    // 창 크기에서 사용 가능한 영역 계산
                    double windowWidth = this.ActualWidth > 0 ? this.ActualWidth : 900;
                    double windowHeight = this.ActualHeight > 0 ? this.ActualHeight : 750;
                    const double MARGIN_RIGHT = 56;
                    const double MARGIN_TOP = 50;
                    const double MARGIN_BOTTOM = 60;
                    const double MARGIN_PADDING = 10;
                    
                    double availableWidth = windowWidth - MARGIN_RIGHT - MARGIN_PADDING;
                    double availableHeight = windowHeight - MARGIN_TOP - MARGIN_BOTTOM - MARGIN_PADDING;
                    
                    // ✅ 스크롤 완전 비활성화
                    var scrollViewer = this.FindName("ImageScrollViewer") as ScrollViewer;
                    if (scrollViewer != null)
                    {
                        scrollViewer.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
                        scrollViewer.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
                        scrollViewer.HorizontalContentAlignment = HorizontalAlignment.Center;
                        scrollViewer.VerticalContentAlignment = VerticalAlignment.Center;
                        scrollViewer.ScrollToHorizontalOffset(0);
                        scrollViewer.ScrollToVerticalOffset(0);
                    }
                    
                    // CanvasContainer를 이미지 크기로 설정하고 중앙 정렬
                    var canvasContainer = this.FindName("CanvasContainer") as Grid;
                    if (canvasContainer != null && _workingBitmap != null)
                    {
                        // CanvasContainer를 명확하게 중앙 정렬
                        canvasContainer.Width = _workingBitmap.Width;
                        canvasContainer.Height = _workingBitmap.Height;
                        canvasContainer.MaxWidth = _workingBitmap.Width;
                        canvasContainer.MaxHeight = _workingBitmap.Height;
                        canvasContainer.MinWidth = _workingBitmap.Width;
                        canvasContainer.MinHeight = _workingBitmap.Height;
                        canvasContainer.HorizontalAlignment = HorizontalAlignment.Center;
                        canvasContainer.VerticalAlignment = VerticalAlignment.Center;
                        
                        // EditorCanvas도 명확하게 위치 설정
                        EditorCanvas.HorizontalAlignment = HorizontalAlignment.Left;
                        EditorCanvas.VerticalAlignment = VerticalAlignment.Top;
                        Canvas.SetLeft(EditorCanvas, 0);
                        Canvas.SetTop(EditorCanvas, 0);
                        
                        // ImageDisplay도 명확하게 위치 설정
                        Canvas.SetLeft(ImageDisplay, 0);
                        Canvas.SetTop(ImageDisplay, 0);
                    }
                    
                    // 레이아웃 강제 업데이트 (여러 번 호출하여 확실히 적용)
                    this.UpdateLayout();
                    if (scrollViewer != null)
                    {
                        scrollViewer.UpdateLayout();
                        scrollViewer.ScrollToHorizontalOffset(0);
                        scrollViewer.ScrollToVerticalOffset(0);
                    }
                    if (canvasContainer != null)
                    {
                        canvasContainer.UpdateLayout();
                    }
                    EditorCanvas.UpdateLayout();
                    
                    // 한 번 더 레이아웃 업데이트 (중앙 정렬 확실히 적용)
                    this.Dispatcher.BeginInvoke(() =>
                    {
                        if (scrollViewer != null)
                        {
                            scrollViewer.ScrollToHorizontalOffset(0);
                            scrollViewer.ScrollToVerticalOffset(0);
                            
                            // ScrollViewer의 내용 정렬 재확인
                            scrollViewer.HorizontalContentAlignment = HorizontalAlignment.Center;
                            scrollViewer.VerticalContentAlignment = VerticalAlignment.Center;
                        }
                        
                        if (canvasContainer != null && _workingBitmap != null)
                        {
                            // CanvasContainer 정렬 재확인
                            canvasContainer.HorizontalAlignment = HorizontalAlignment.Center;
                            canvasContainer.VerticalAlignment = VerticalAlignment.Center;
                            canvasContainer.UpdateLayout();
                        }
                        
                        // 최종 레이아웃 업데이트
                        this.UpdateLayout();
                    }, System.Windows.Threading.DispatcherPriority.Loaded);
                    
                    if (_workingBitmap != null)
                    {
                        FileLogger.Log($"✅ Crop: Image centered, scroll disabled. Size: {_workingBitmap.Width}x{_workingBitmap.Height}");
                    }
                }, System.Windows.Threading.DispatcherPriority.Loaded);
                
                if (ImageSizeText != null && _workingBitmap != null)
                {
                    ImageSizeText.Text = $"{_workingBitmap.Width} x {_workingBitmap.Height} px";
                }
                
                if (StatusText != null)
                    StatusText.Text = $"이미지가 {width}x{height}로 잘렸습니다.";
                
                FileLogger.Log($"✅ Image cropped successfully to {width}x{height}");
                
                // ✅ 자르기 완료 후 도구 자동 해제 (1회용)
                this.Dispatcher.BeginInvoke(() =>
                {
                    // 모든 도구 버튼 하이라이트 제거
                    UnhighlightAllTools();
                    
                    // 기본 도구(Pen)로 변경
                    _currentTool = "Pen";
                    
                    // Pen 도구 버튼 하이라이트
                    if (PenGroupButton != null)
                    {
                        PenGroupButton.Background = new SolidColorBrush(Color.FromRgb(227, 242, 253));
                        PenGroupButton.BorderBrush = new SolidColorBrush(Color.FromRgb(59, 130, 246));
                        PenGroupButton.BorderThickness = new Thickness(3);
                    }
                    
                    // 속성 패널 업데이트
                    UpdatePropertiesPanel();
                    
                    FileLogger.Log($"✅ Crop tool automatically deselected after crop completion");
                }, System.Windows.Threading.DispatcherPriority.Loaded);
            }
            catch (Exception ex)
            {
                FileLogger.Log($"❌ Crop error: {ex.Message}\n{ex.StackTrace}");
                if (StatusText != null)
                    StatusText.Text = "자르기 중 오류가 발생했습니다.";
                    
                // ✅ 오류 발생 시에도 도구 해제
                this.Dispatcher.BeginInvoke(() =>
                {
                    UnhighlightAllTools();
                    _currentTool = "Pen";
                    if (PenGroupButton != null)
                    {
                        PenGroupButton.Background = new SolidColorBrush(Color.FromRgb(227, 242, 253));
                        PenGroupButton.BorderBrush = new SolidColorBrush(Color.FromRgb(59, 130, 246));
                        PenGroupButton.BorderThickness = new Thickness(3);
                    }
                    UpdatePropertiesPanel();
                }, System.Windows.Threading.DispatcherPriority.Loaded);
            }
        }
        
        private void EraseAtPoint(Point eraserPoint)
        {
            try
            {
                var elementsToRemove = new List<UIElement>();
                double eraserRadius = _strokeWidth * 0.6; // 지우개 범위를 좁게 (정확하게 그린 부분만)
                
                // 현재 지점에서 겹치는 요소들 찾기
                // Children을 역순으로 순회하면서 즉시 제거 (ConcurrentModificationException 방지)
                for (int i = EditorCanvas.Children.Count - 1; i >= 0; i--)
                {
                    UIElement element = EditorCanvas.Children[i];
                    
                    // ImageDisplay와 현재 지우개 경로는 건드리지 않음
                    if (element == ImageDisplay || element == _currentEraserPath)
                        continue;
                    
                    Rect elementBounds = GetElementBounds(element);
                    
                    // 빈 Rect가 아닌지 확인
                    if (elementBounds.IsEmpty || (elementBounds.Width == 0 && elementBounds.Height == 0))
                        continue;
                    
                    // 지우개 원형 영역 생성
                    Rect eraserCircle = new Rect(
                        eraserPoint.X - eraserRadius,
                        eraserPoint.Y - eraserRadius,
                        eraserRadius * 2,
                        eraserRadius * 2
                    );
                    
                    // 지우개 영역과 겹치는지 확인
                    if (eraserCircle.IntersectsWith(elementBounds))
                    {
                        // Grid (텍스트 박스)를 지울 때는 연관된 아이콘도 제거
                        if (element is Grid grid)
                        {
                            // 이 Grid에 연결된 회전 아이콘과 X 표시 찾아서 제거
                            var relatedIcons = EditorCanvas.Children.OfType<TextBlock>()
                                .Where(tb => tb.Tag == grid && (tb.Text == "⟲" || tb.Text == "✕"))
                                .ToList();
                            
                            foreach (var icon in relatedIcons)
                            {
                                EditorCanvas.Children.Remove(icon);
                                FileLogger.Log($"🧽 Erased related icon for Grid: {icon.Text}");
                            }
                        }
                        
                        EditorCanvas.Children.RemoveAt(i);
                        FileLogger.Log($"🧽 Erased element at index {i}, type: {element.GetType().Name}");
                    }
                }
            }
            catch (Exception ex)
            {
                FileLogger.Log($"❌ EraseAtPoint error: {ex.Message}\n{ex.StackTrace}");
            }
        }
        
        private Rect GetElementBounds(UIElement element)
        {
            try
            {
                if (element is Line line)
                {
                    double minX = Math.Min(line.X1, line.X2);
                    double minY = Math.Min(line.Y1, line.Y2);
                    double maxX = Math.Max(line.X1, line.X2);
                    double maxY = Math.Max(line.Y1, line.Y2);
                    
                    // Line의 StrokeThickness를 고려한 여유 범위
                    double thickness = line.StrokeThickness / 2.0;
                    
                    // 최소 크기 보장 (점처럼 작은 선도 지울 수 있도록)
                    double width = Math.Max(maxX - minX, thickness * 2);
                    double height = Math.Max(maxY - minY, thickness * 2);
                    
                    return new Rect(
                        minX - thickness, 
                        minY - thickness, 
                        width + thickness * 2, 
                        height + thickness * 2
                    );
                }
                else if (element is Polyline polyline)
                {
                    if (polyline.Points.Count == 0)
                        return Rect.Empty;
                    
                    double minX = polyline.Points.Min(p => p.X);
                    double minY = polyline.Points.Min(p => p.Y);
                    double maxX = polyline.Points.Max(p => p.X);
                    double maxY = polyline.Points.Max(p => p.Y);
                    
                    // StrokeThickness를 고려
                    double thickness = polyline.StrokeThickness / 2.0;
                    
                    return new Rect(
                        minX - thickness, 
                        minY - thickness, 
                        (maxX - minX) + thickness * 2, 
                        (maxY - minY) + thickness * 2
                    );
                }
                else if (element is Polygon polygon)
                {
                    if (polygon.Points.Count == 0)
                        return Rect.Empty;
                    
                    double minX = polygon.Points.Min(p => p.X);
                    double minY = polygon.Points.Min(p => p.Y);
                    double maxX = polygon.Points.Max(p => p.X);
                    double maxY = polygon.Points.Max(p => p.Y);
                    
                    return new Rect(minX, minY, maxX - minX, maxY - minY);
                }
                else if (element is System.Windows.Shapes.Shape shape)
                {
                    double left = Canvas.GetLeft(shape);
                    double top = Canvas.GetTop(shape);
                    
                    if (double.IsNaN(left)) left = 0;
                    if (double.IsNaN(top)) top = 0;
                    
                    double width = !double.IsNaN(shape.Width) ? shape.Width : shape.ActualWidth;
                    double height = !double.IsNaN(shape.Height) ? shape.Height : shape.ActualHeight;
                    
                    return new Rect(left, top, width, height);
                }
                else if (element is Border border)
                {
                    double left = Canvas.GetLeft(border);
                    double top = Canvas.GetTop(border);
                    
                    if (double.IsNaN(left)) left = 0;
                    if (double.IsNaN(top)) top = 0;
                    
                    return new Rect(left, top, border.ActualWidth, border.ActualHeight);
                }
                else if (element is Grid grid)
                {
                    // 텍스트 박스 (Grid)도 지울 수 있도록
                    double left = Canvas.GetLeft(grid);
                    double top = Canvas.GetTop(grid);
                    
                    if (double.IsNaN(left)) left = 0;
                    if (double.IsNaN(top)) top = 0;
                    
                    return new Rect(left, top, grid.ActualWidth, grid.ActualHeight);
                }
                else if (element is System.Windows.Shapes.Path path)
                {
                    return path.Data.Bounds;
                }
            }
            catch (Exception ex)
            {
                FileLogger.Log($"⚠️ GetElementBounds error for {element.GetType().Name}: {ex.Message}");
            }
            
            return Rect.Empty;
        }
        
        #endregion
        
    }
}
