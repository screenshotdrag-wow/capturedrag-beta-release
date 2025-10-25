using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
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
using ScreenshotDrag.Utils;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;

namespace ScreenshotDrag.Windows
{
    public partial class EditorWindow : Window
    {
        private System.Drawing.Bitmap _originalBitmap;
        private System.Drawing.Bitmap _workingBitmap;
        
        public event Action<System.Drawing.Bitmap>? ImageChanged;
        public event Action<bool>? ToolsReady;
        
        // 메인창 참조 (레이어 동기화용)
        private MainWindow? _mainWindow = null;
        
        private string _currentTool = "";
        private bool _isDrawing = false;
        private Point _startPoint;
        private Point _endPoint;
        private UIElement? _currentShape = null;
        
        private Stack<List<UIElement>> _undoStack = new Stack<List<UIElement>>();
        private Stack<List<UIElement>> _redoStack = new Stack<List<UIElement>>();
        private const int MAX_UNDO_STACK_SIZE = 20; // 최대 Undo 스택 크기 제한
        
        private System.Windows.Media.Brush _currentBrush = new SolidColorBrush(Colors.Red);
        private Color _currentColor = Colors.Red;
        private double _strokeWidth = 3;
        private bool _isFilled = false;
        private string _arrowStyle = "Simple";
        private double _fontSize = 16;
        private bool _isBold = false;
        private bool _isItalic = false;
        private int _effectIntensity = 15;
        
        private TextBox? _activeTextBox = null;
        
        private double _zoomLevel = 1.0;
        private bool _isPanning = false;
        private Point _lastPanPosition;
        private Point _panOffset = new Point(0, 0);
        private Point _zoomCenter = new Point(0, 0);
        
        // 펜 그리기를 위한 변수들
        private List<Point> _penPoints = new List<Point>();
        private UIElement? _currentPenPath = null;
        
        public EditorWindow(System.Drawing.Bitmap bitmap)
        {
            InitializeComponent();
            
            _originalBitmap = (System.Drawing.Bitmap)bitmap.Clone();
            _workingBitmap = (System.Drawing.Bitmap)bitmap.Clone();
            
            // 메인창 참조 설정 (레이어 동기화용)
            _mainWindow = Application.Current.Windows.OfType<MainWindow>().FirstOrDefault();
            
            // 창 활성화 시 메인창과 레이어 동기화
            this.Activated += EditorWindow_Activated;
            this.Deactivated += EditorWindow_Deactivated;
            this.IsVisibleChanged += EditorWindow_IsVisibleChanged;
            
            // Show invisible hotspot for Free license
            // var license = LicenseManager.GetLicenseType();
            // ProHotspot.Visibility = license == LicenseType.Free ? Visibility.Visible : Visibility.Collapsed;
            
            // Loaded 이벤트에서 초기화 (더 일찍 실행됨)
            this.Loaded += EditorWindow_Loaded;
            
            // UI가 완전히 렌더링된 후 초기화 (ContentRendered가 Loaded보다 늦음)
            this.ContentRendered += (s, e) => {
                System.Diagnostics.Debug.WriteLine("🎨 EditorWindow ContentRendered event fired");
                try
                {
                    // UI 요소들이 제대로 로드되었는지 확인
                    System.Diagnostics.Debug.WriteLine($"🎨 PenToolButton: {PenToolButton != null}");
                    System.Diagnostics.Debug.WriteLine($"🎨 PenSubPropertiesPopup: {PenSubPropertiesPopup != null}");
                    System.Diagnostics.Debug.WriteLine($"🎨 PenStrokeWidthSlider: {PenStrokeWidthSlider != null}");
                    System.Diagnostics.Debug.WriteLine($"🎨 PenStrokeWidthValue: {PenStrokeWidthValue != null}");
                    System.Diagnostics.Debug.WriteLine($"🎨 PenColorPanel: {PenColorPanel != null}");
                    System.Diagnostics.Debug.WriteLine($"🎨 ColorPanel: {ColorPanel != null}");
                    
                    LoadImage();
                    
                    // 도구 초기화를 한 번 더 시도 (확실하게)
                    if (string.IsNullOrEmpty(_currentTool))
                    {
                        System.Diagnostics.Debug.WriteLine("🎨 ContentRendered: Tool not initialized, calling SetDefaultToolAndColor");
                    SetDefaultToolAndColor();
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"❌ Initialization failed: {ex.Message}");
                    System.Diagnostics.Debug.WriteLine($"❌ Stack trace: {ex.StackTrace}");
                }
            };
        }
        
        private void EditorWindow_Loaded(object sender, RoutedEventArgs e)
        {
            FileLogger.Log("🎨 EditorWindow_Loaded event fired");
            try
            {
                // 이벤트 핸들러 설정 (Loaded에서 한 번만)
                SetupEventHandlers();
                
                // 기본 도구 초기화
                FileLogger.Log("🎨 Loaded: Calling SetDefaultToolAndColor");
                SetDefaultToolAndColor();
                
                // Dispatcher를 사용하여 펜 버튼 클릭 시뮬레이션 (가장 확실한 방법)
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    try
                    {
                        if (PenToolButton != null)
                        {
                            FileLogger.Log("🎨 Simulating PenToolButton click");
                            
                            // 펜 버튼의 Click 이벤트를 발생시킴
                            PenToolButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                            
                            FileLogger.Log("✅ PenToolButton click simulated successfully");
                        }
                        else
                        {
                            FileLogger.Log("❌ PenToolButton is null, cannot simulate click");
                        }
                    }
                    catch (Exception ex)
                    {
                        FileLogger.Log($"❌ Failed to simulate click: {ex.Message}");
                    }
                }), DispatcherPriority.ApplicationIdle);
                
                FileLogger.Log($"🎨 Loaded: Current tool after init: '{_currentTool}'");
                
                // ✅ 도구 준비 완료 확인 및 이벤트 발생
                this.Dispatcher.BeginInvoke(new Action(() =>
                {
                    try
                    {
                        // 도구가 실제로 준비되었는지 확인
                        bool toolsAreReady = CheckToolsReady();
                        
                        if (toolsAreReady)
                        {
                            System.Diagnostics.Debug.WriteLine("✅ Editor tools are ready - invoking ToolsReady event");
                            FileLogger.Log("✅ Editor tools are ready - invoking ToolsReady event");
                            
                            // ToolsReady 이벤트 발생 (활성화는 MainWindow에서 처리)
                            ToolsReady?.Invoke(true);
                        }
                        else
                        {
                            System.Diagnostics.Debug.WriteLine("❌ Editor tools are NOT ready");
                            FileLogger.Log("❌ Editor tools are NOT ready");
                            ToolsReady?.Invoke(false);
                        }
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"❌ Error checking tools readiness: {ex.Message}");
                        FileLogger.Log($"❌ Error checking tools readiness: {ex.Message}");
                        ToolsReady?.Invoke(false);
                    }
                }), System.Windows.Threading.DispatcherPriority.Loaded);
            }
            catch (Exception ex)
            {
                FileLogger.Log($"❌ EditorWindow_Loaded failed: {ex.Message}");
            }
        }
        
        private bool CheckToolsReady()
        {
            // 도구 UI 요소들이 제대로 로드되었는지 확인
            bool penToolReady = PenToolButton != null;
            bool toolsReady = penToolReady;
            
            System.Diagnostics.Debug.WriteLine($"🎨 CheckToolsReady: PenToolButton={penToolReady}, Overall={toolsReady}");
            FileLogger.Log($"🎨 CheckToolsReady: PenToolButton={penToolReady}, Overall={toolsReady}");
            
            return toolsReady;
        }
        
        // Implement IDisposable to properly clean up resources
        protected override void OnClosed(EventArgs e)
        {
            try
            {
                _originalBitmap?.Dispose();
                _workingBitmap?.Dispose();
                _originalBitmap = null!;
                _workingBitmap = null!;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Error disposing bitmaps: {ex.Message}");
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
            _originalBitmap?.Dispose();
            _workingBitmap?.Dispose();
            
            _originalBitmap = (System.Drawing.Bitmap)bitmap.Clone();
            _workingBitmap = (System.Drawing.Bitmap)bitmap.Clone();
            
            // 캔버스의 그리기 요소들만 클리어 (이미지는 유지)
            EditorCanvas.Children.Clear();
            _undoStack.Clear();
            _redoStack.Clear();
            
            // 이미지 로드 (캔버스 클리어 후에)
            LoadImage();
            
            // 펜 도구를 기본으로 초기화
            System.Diagnostics.Debug.WriteLine("🎨 LoadNewImage: Initializing pen tool as default");
            SetDefaultToolAndColor();
        }
        
        public void LoadImage()
        {
            System.Diagnostics.Debug.WriteLine("🎨 LoadImage called");
            FileLogger.Log("🎨 LoadImage called");
            
            // 이미지가 이미 로드되어 있으면 스킵 (테스트를 위해 주석 처리)
            // if (ImageDisplay.Source != null)
            // {
            //     System.Diagnostics.Debug.WriteLine("🎨 Image already loaded, skipping image loading");
            //     return;
            // }
            
            // 에디터창 크기에 딱 맞춰서 이미지 크기 조정
            double targetCanvasWidth = 800;  // 기본 너비
            double targetCanvasHeight = 600; // 기본 높이
            
            // 실제 창 크기가 있으면 그에 맞춰 조정 (더 정확한 계산)
            if (this.ActualWidth > 0 && this.ActualHeight > 0)
            {
                // 에디터창의 실제 캔버스 크기를 고려하여 계산
                targetCanvasWidth = this.ActualWidth - 80;   // 좌우 여백과 스크롤바 고려
                targetCanvasHeight = this.ActualHeight - 180; // 상하 툴바/상태바/제목바 고려
                
                // 최소 크기 보장
                targetCanvasWidth = Math.Max(targetCanvasWidth, 400);
                targetCanvasHeight = Math.Max(targetCanvasHeight, 300);
            }
            else
            {
                // 창 크기가 아직 설정되지 않은 경우, 기본 에디터창 크기 사용
                targetCanvasWidth = 720;  // 800 - 80
                targetCanvasHeight = 520; // 700 - 180
            }
            
            // 원본 이미지 크기
            int originalWidth = _workingBitmap.Width;
            int originalHeight = _workingBitmap.Height;
            
            // 비율을 유지하면서 타겟 크기에 맞춤
            double scaleX = targetCanvasWidth / originalWidth;
            double scaleY = targetCanvasHeight / originalHeight;
            double scale = Math.Min(scaleX, scaleY);
            
            // 너무 작아지지 않도록 최소 스케일 설정
            scale = Math.Max(scale, 0.1);
            
            // 새로운 크기 계산
            int newWidth = (int)(originalWidth * scale);
            int newHeight = (int)(originalHeight * scale);
            
            // 원본과 크기가 다르면 리사이즈
            if (newWidth != originalWidth || newHeight != originalHeight)
            {
                using (var resizedBitmap = new System.Drawing.Bitmap(newWidth, newHeight))
                using (var graphics = System.Drawing.Graphics.FromImage(resizedBitmap))
                {
                    BitmapHelper.SetHighQualityGraphics(graphics);
                    graphics.DrawImage(_workingBitmap, 0, 0, newWidth, newHeight);
                    
                    _workingBitmap.Dispose();
                    _workingBitmap = (System.Drawing.Bitmap)resizedBitmap.Clone();
                }
            }
            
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
            }
            
            // 캔버스와 컨테이너 크기를 조정된 이미지 크기에 맞춤
            EditorCanvas.Width = _workingBitmap.Width;
            EditorCanvas.Height = _workingBitmap.Height;
            
            // CanvasContainer는 XAML에 없을 수 있으므로 FindName으로 찾기
            var canvasContainer = this.FindName("CanvasContainer") as FrameworkElement;
            if (canvasContainer != null)
            {
                canvasContainer.Width = _workingBitmap.Width;
                canvasContainer.Height = _workingBitmap.Height;
            }
            
            // 캔버스 중앙 정렬
            UpdateCanvasSize();
            
            ImageSizeText.Text = $"{_workingBitmap.Width} x {_workingBitmap.Height} px";
            
            // 줌/팬 상태 초기화
            ResetZoomAndPan();
        }

        private void ProHotspot_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            try
            {
                if (LicenseManager.GetLicenseType() == LicenseType.Pro)
                    return;

                var upgrade = new UpgradeWindow();
                upgrade.Owner = this;
                var result = upgrade.ShowDialog();
                if (result == true && upgrade.GoUpgrade)
                {
                    // Open settings for activation
                    var settings = new SettingsWindow();
                    settings.Owner = this;
                    settings.Show();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to show upgrade from editor: {ex.Message}");
            }
        }
        
        private void SetupEventHandlers()
        {
            System.Diagnostics.Debug.WriteLine("🎨 Setting up event handlers");
            
            // UI 요소들 null 체크
            System.Diagnostics.Debug.WriteLine($"🎨 PenToolButton: {PenToolButton != null}");
            System.Diagnostics.Debug.WriteLine($"🎨 PenSubButton: {PenSubButton != null}");
            System.Diagnostics.Debug.WriteLine($"🎨 HighlighterSubButton: {HighlighterSubButton != null}");
            System.Diagnostics.Debug.WriteLine($"🎨 ArrowToolButton: {ArrowToolButton != null}");
            System.Diagnostics.Debug.WriteLine($"🎨 RectangleToolButton: {RectangleToolButton != null}");
            System.Diagnostics.Debug.WriteLine($"🎨 EllipseToolButton: {EllipseToolButton != null}");
            System.Diagnostics.Debug.WriteLine($"🎨 TextToolButton: {TextToolButton != null}");
            System.Diagnostics.Debug.WriteLine($"🎨 MosaicToolButton: {MosaicToolButton != null}");
            System.Diagnostics.Debug.WriteLine($"🎨 BlurToolButton: {BlurToolButton != null}");
            System.Diagnostics.Debug.WriteLine($"🎨 EraserToolButton: {EraserToolButton != null}");
            System.Diagnostics.Debug.WriteLine($"🎨 UndoButton: {UndoButton != null}");
            System.Diagnostics.Debug.WriteLine($"🎨 RedoButton: {RedoButton != null}");
            System.Diagnostics.Debug.WriteLine($"🎨 ClearButton: {ClearButton != null}");
            System.Diagnostics.Debug.WriteLine($"🎨 PenColorPanel: {PenColorPanel != null}");
            System.Diagnostics.Debug.WriteLine($"🎨 ColorPanel: {ColorPanel != null}");
            System.Diagnostics.Debug.WriteLine($"🎨 PenStrokeWidthSlider: {PenStrokeWidthSlider != null}");
            
            // 기본 이벤트 핸들러 (XAML에 없는 것들만)
            this.KeyDown += EditorWindow_KeyDown;
            EditorCanvas.MouseWheel += EditorCanvas_MouseWheel;
            this.SizeChanged += EditorWindow_SizeChanged;
            
            // NOTE: 도구 버튼들의 Click과 MouseEnter 이벤트는 XAML에 이미 연결되어 있으므로
            // 여기서 다시 등록하지 않습니다. (중복 등록 방지)
            
            // 색상 버튼 이벤트 핸들러들 (XAML에 이미 연결되어 있음)
            // NOTE: 색상 버튼의 Click 이벤트도 XAML에 이미 연결되어 있으므로
            // 여기서 다시 등록하지 않습니다.
            
            // 슬라이더 이벤트 핸들러 (XAML에 이미 연결되어 있음)
            // NOTE: 슬라이더의 ValueChanged 이벤트도 XAML에 이미 연결되어 있으므로
            // 여기서 다시 등록하지 않습니다.
            
            System.Diagnostics.Debug.WriteLine("🎨 Event handlers setup completed");
        }
        
        private void EditorWindow_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (_originalBitmap != null && e.PreviousSize.Width > 0 && e.PreviousSize.Height > 0)
            {
                // 창 크기 변경 시 원본 이미지에서 다시 시작
                _zoomLevel = 1.0;
                _panOffset = new Point(0, 0); // 팬 오프셋 초기화
                _zoomCenter = new Point(0, 0); // 줌 중심점 초기화
                _workingBitmap?.Dispose();
                _workingBitmap = (System.Drawing.Bitmap)_originalBitmap.Clone();
                
                // 새로운 창 크기에 맞춰 이미지 크기 조정
                LoadImage();
                ApplyZoom();
                
                // 캔버스 크기도 조정
                UpdateCanvasSize();
            }
        }
        
        private void UpdateCanvasSize()
        {
            if (_workingBitmap != null)
            {
                // 캔버스 크기를 이미지 크기에 맞춤
                EditorCanvas.Width = _workingBitmap.Width;
                EditorCanvas.Height = _workingBitmap.Height;
                
                // 캔버스 중앙 정렬
                Canvas.SetLeft(EditorCanvas, (this.ActualWidth - EditorCanvas.Width) / 2);
                Canvas.SetTop(EditorCanvas, (this.ActualHeight - EditorCanvas.Height) / 2);
            }
        }
        
        private void EditorCanvas_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            // 마우스 커서 위치를 줌 중심점으로 사용
            Point mousePosition = e.GetPosition(EditorCanvas);
            
            // Ctrl + 휠: 정밀 줌 (기존 기능)
            if (Keyboard.Modifiers == ModifierKeys.Control)
            {
                double delta = e.Delta > 0 ? Constants.ZOOM_STEP : -Constants.ZOOM_STEP;
                double newZoom = Math.Max(Constants.MIN_ZOOM, Math.Min(Constants.MAX_ZOOM, _zoomLevel + delta));
                
                if (newZoom != _zoomLevel)
                {
                    _zoomLevel = newZoom;
                    _zoomCenter = mousePosition; // 줌 중심점 저장
                    ApplyZoomAndPan();
                }
                
                e.Handled = true;
            }
            // 휠만: 빠른 줌 (새로운 기능)
            else
            {
                // 더 큰 줌 스텝으로 빠른 조정
                double fastZoomStep = Constants.ZOOM_STEP * 2; // 2배 빠른 줌
                double delta = e.Delta > 0 ? fastZoomStep : -fastZoomStep;
                double newZoom = Math.Max(Constants.MIN_ZOOM, Math.Min(Constants.MAX_ZOOM, _zoomLevel + delta));
                
                if (newZoom != _zoomLevel)
                {
                    _zoomLevel = newZoom;
                    _zoomCenter = mousePosition; // 줌 중심점 저장
                    ApplyZoomAndPan();
                }
                
                e.Handled = true;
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
            StatusText.Text = $"Zoom: {_zoomLevel:F1}x (Wheel: fast zoom, Ctrl+Wheel: precise zoom)";
        }
        
        private void ResetZoomAndPan()
        {
            _zoomLevel = 1.0;
            _panOffset = new Point(0, 0);
            _zoomCenter = new Point(0, 0);
            ApplyZoom();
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
                
                // 줌 중심점 유효성 검사
                if (double.IsNaN(_zoomCenter.X) || double.IsNaN(_zoomCenter.Y) || 
                    double.IsInfinity(_zoomCenter.X) || double.IsInfinity(_zoomCenter.Y))
                {
                    _zoomCenter = new Point(EditorCanvas.Width / 2, EditorCanvas.Height / 2);
                }
                
                // 팬 오프셋 유효성 검사
                if (double.IsNaN(_panOffset.X) || double.IsNaN(_panOffset.Y) || 
                    double.IsInfinity(_panOffset.X) || double.IsInfinity(_panOffset.Y))
                {
                    _panOffset = new Point(0, 0);
                }
                
                // 저장된 줌 중심점과 팬 오프셋을 사용하여 변환 적용
                // TransformGroup을 사용해서 ScaleTransform과 TranslateTransform 조합
                
                var transformGroup = new TransformGroup();
                
                // 1. 먼저 줌 중심점을 원점으로 이동
                var translateToOrigin = new TranslateTransform(-_zoomCenter.X, -_zoomCenter.Y);
                
                // 2. 원점에서 스케일링
                var scaleTransform = new ScaleTransform(_zoomLevel, _zoomLevel);
                
                // 3. 다시 원래 위치로 이동
                var translateBack = new TranslateTransform(_zoomCenter.X, _zoomCenter.Y);
                
                // 4. 팬 오프셋 적용
                var panTransform = new TranslateTransform(_panOffset.X, _panOffset.Y);
                
                transformGroup.Children.Add(translateToOrigin);
                transformGroup.Children.Add(scaleTransform);
                transformGroup.Children.Add(translateBack);
                transformGroup.Children.Add(panTransform);
                
                var canvasContainer = this.FindName("CanvasContainer") as FrameworkElement;
                if (canvasContainer != null)
                {
                    canvasContainer.RenderTransform = transformGroup;
                }
                StatusText.Text = $"Zoom: {_zoomLevel:F1}x (Wheel: fast zoom, Ctrl+Wheel: precise zoom, Drag: pan)";
            }
            catch (Exception ex)
            {
                // 줌 적용 실패 시 기본 상태로 복구
                _zoomLevel = 1.0;
                _zoomCenter = new Point(0, 0);
                _panOffset = new Point(0, 0);
                ApplyZoom();
                System.Diagnostics.Debug.WriteLine($"Zoom apply failed: {ex.Message}");
            }
        }
        
        private void EditorWindow_Activated(object? sender, EventArgs e)
        {
            System.Diagnostics.Debug.WriteLine("🎨 EditorWindow activated");
            FileLogger.Log("🎨 EditorWindow activated");
        }
        
        private void EditorWindow_Deactivated(object? sender, EventArgs e)
        {
            // 편집창이 비활성화될 때 펜 팝업도 함께 숨기기
            if (PenSubPropertiesPopup != null && PenSubPropertiesPopup.IsOpen)
            {
                PenSubPropertiesPopup.IsOpen = false;
            }
        }
        
        private void EditorWindow_MouseDown(object sender, MouseButtonEventArgs e)
        {
            // 창 클릭 시 활성화
            this.Activate();
            this.Focus();
        }
        
        private void ActivateButton_Click(object sender, RoutedEventArgs e)
        {
            System.Diagnostics.Debug.WriteLine("⚡ ActivateButton_Click called");
            FileLogger.Log("⚡ ActivateButton Click - activating window");
            
            this.Activate();
            this.Focus();
            
            if (ActivateButton != null)
            {
                ActivateButton.Visibility = Visibility.Collapsed;
            }
        }
        
        private void ActivateButton_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            System.Diagnostics.Debug.WriteLine("⚡ ActivateButton_PreviewMouseDown called");
            FileLogger.Log("⚡ ActivateButton PreviewMouseDown - activating window");
            
            // 창 강제 활성화
            this.Activate();
            this.Focus();
            
            // 활성화 버튼 숨기기 (한 번만 보이면 됨)
            if (ActivateButton != null)
            {
                ActivateButton.Visibility = Visibility.Collapsed;
            }
            
            System.Diagnostics.Debug.WriteLine("✅ Window activated");
            FileLogger.Log("✅ Window activated");
        }
        
        private void EditorWindow_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            // 에디터창이 보이게 될 때 펜 도구 초기화 확인
            if (e.NewValue is bool isVisible && isVisible)
            {
                System.Diagnostics.Debug.WriteLine("🎨 EditorWindow became visible, ensuring pen tool is initialized");
                
                // 펜 도구가 초기화되지 않았다면 초기화
                if (string.IsNullOrEmpty(_currentTool))
                {
                    System.Diagnostics.Debug.WriteLine("🎨 Pen tool not initialized, calling SetDefaultToolAndColor");
                    SetDefaultToolAndColor();
                }
            }
        }
        
        private void EditorWindow_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                if (_activeTextBox != null)
                {
                    FinishTextEditing();
                }
            }
        }
        
        private void SelectTool_Click(object sender, RoutedEventArgs e)
        {
            System.Diagnostics.Debug.WriteLine("🎨 SelectTool_Click called");
            System.Diagnostics.Debug.WriteLine($"🎨 Sender: {sender?.GetType().Name}");
            
            if (sender is Button button)
            {
                System.Diagnostics.Debug.WriteLine($"🎨 Button Tag: {button.Tag}");
                System.Diagnostics.Debug.WriteLine($"🎨 Button Name: {button.Name}");
                
                FinishTextEditing();
                UnhighlightAllTools();
                
                _currentTool = button.Tag?.ToString() ?? "";
                System.Diagnostics.Debug.WriteLine($"🎨 Current tool set to: '{_currentTool}'");
                
                button.Background = new SolidColorBrush(Color.FromRgb(227, 242, 253));
                button.BorderBrush = new SolidColorBrush(Color.FromRgb(59, 130, 246));
                button.BorderThickness = new Thickness(3);
                
                if (CurrentToolText != null)
                    CurrentToolText.Text = $"Selected tool: {GetToolName(_currentTool)}";
                if (StatusText != null)
                    StatusText.Text = $"Use {GetToolName(_currentTool)} tool to draw";
                
                UpdatePropertiesPanel();
                
                System.Diagnostics.Debug.WriteLine($"🎨 Tool {_currentTool} selected successfully");
            }
            else
            {
                System.Diagnostics.Debug.WriteLine("❌ Sender is not a Button");
            }
        }
        
        private void PenSubButton_Click(object sender, RoutedEventArgs e)
        {
            // 펜 서브 버튼 클릭 시 펜 도구로 변경
            _currentTool = "Pen";
            
            // 상단 펜 버튼의 텍스트를 펜으로 변경
            var penButtonText = PenToolButton.Content as TextBlock;
            if (penButtonText != null)
            {
                penButtonText.Text = "✒"; // 펜 아이콘
            }
            
            // 펜 전용 설정: 빨간색, 적당한 두께
            _currentColor = Color.FromRgb(255, 0, 0); // 빨간색
            _currentBrush = new SolidColorBrush(_currentColor);
            _strokeWidth = 5; // 펜은 적당한 두께
            
            // 슬라이더와 텍스트 업데이트
            PenStrokeWidthSlider.Value = _strokeWidth;
            PenStrokeWidthValue.Text = _strokeWidth.ToString();
            
            // 빨간색 버튼 하이라이트
            foreach (Button colorButton in PenColorPanel.Children.OfType<Button>())
            {
                colorButton.BorderBrush = new SolidColorBrush(Color.FromRgb(229, 231, 235));
                colorButton.BorderThickness = new Thickness(1);
            }
            
            // 빨간색 버튼 찾아서 하이라이트
            foreach (Button colorButton in PenColorPanel.Children.OfType<Button>())
            {
                if (colorButton.Tag?.ToString() == "#FF0000")
                {
                    colorButton.BorderBrush = new SolidColorBrush(Color.FromRgb(59, 130, 246));
                    colorButton.BorderThickness = new Thickness(3);
                    break;
                }
            }
            
            // 서브 버튼들 하이라이트 업데이트
            UpdateSubButtonHighlights();
            
            // 펜 두께 미리보기 업데이트
            UpdatePenStrokePreview();
            
            // 상태 업데이트
            CurrentToolText.Text = "Selected tool: Pen";
            StatusText.Text = "Use Pen tool to draw - Click on image to start drawing";
            
            // 팝업은 열어둠 (이미지 클릭 시 닫히도록)
        }
        
        private void HighlighterSubButton_Click(object sender, RoutedEventArgs e)
        {
            // 하이라이터 서브 버튼 클릭 시 하이라이터 도구로 변경
            _currentTool = "Highlighter";
            
            // 상단 펜 버튼의 텍스트를 하이라이터로 변경
            var penButtonText = PenToolButton.Content as TextBlock;
            if (penButtonText != null)
            {
                penButtonText.Text = "🖊"; // 하이라이터 아이콘
            }
            
            // 하이라이터 전용 설정: 노란색, 더 굵게
            _currentColor = Color.FromRgb(255, 255, 0); // 노란색
            _currentBrush = new SolidColorBrush(_currentColor);
            _strokeWidth = 15; // 하이라이터는 더 굵게
            
            // 슬라이더와 텍스트 업데이트
            PenStrokeWidthSlider.Value = _strokeWidth;
            PenStrokeWidthValue.Text = _strokeWidth.ToString();
            
            // 노란색 버튼 하이라이트
            foreach (Button colorButton in PenColorPanel.Children.OfType<Button>())
            {
                colorButton.BorderBrush = new SolidColorBrush(Color.FromRgb(229, 231, 235));
                colorButton.BorderThickness = new Thickness(1);
            }
            
            // 노란색 버튼 찾아서 하이라이트
            foreach (Button colorButton in PenColorPanel.Children.OfType<Button>())
            {
                if (colorButton.Tag?.ToString() == "#FFFF00")
                {
                    colorButton.BorderBrush = new SolidColorBrush(Color.FromRgb(59, 130, 246));
                    colorButton.BorderThickness = new Thickness(3);
                    break;
                }
            }
            
            // 서브 버튼들 하이라이트 업데이트
            UpdateSubButtonHighlights();
            
            // 펜 두께 미리보기 업데이트
            UpdatePenStrokePreview();
            
            // 상태 업데이트
            CurrentToolText.Text = "Selected tool: Highlighter";
            StatusText.Text = "Use Highlighter tool to draw - Click on image to start drawing";
        }
        
        private void UpdateSubButtonHighlights()
        {
            System.Diagnostics.Debug.WriteLine($"🎨 UpdateSubButtonHighlights called for tool: {_currentTool}");
            
            // 펜 서브 버튼 하이라이트
            if (PenSubButton != null)
            {
                if (_currentTool == "Pen")
                {
                    PenSubButton.Background = new SolidColorBrush(Color.FromRgb(227, 242, 253));
                    PenSubButton.BorderBrush = new SolidColorBrush(Color.FromRgb(59, 130, 246));
                    PenSubButton.BorderThickness = new Thickness(3);
                }
                else
                {
                    PenSubButton.Background = Brushes.White;
                    PenSubButton.BorderBrush = new SolidColorBrush(Color.FromRgb(224, 224, 224));
                    PenSubButton.BorderThickness = new Thickness(2);
                }
            }
            
            // 하이라이터 서브 버튼 하이라이트
            if (HighlighterSubButton != null)
            {
                if (_currentTool == "Highlighter")
                {
                    HighlighterSubButton.Background = new SolidColorBrush(Color.FromRgb(227, 242, 253));
                    HighlighterSubButton.BorderBrush = new SolidColorBrush(Color.FromRgb(59, 130, 246));
                    HighlighterSubButton.BorderThickness = new Thickness(3);
                }
                else
                {
                    HighlighterSubButton.Background = Brushes.White;
                    HighlighterSubButton.BorderBrush = new SolidColorBrush(Color.FromRgb(224, 224, 224));
                    HighlighterSubButton.BorderThickness = new Thickness(2);
                }
            }
        }
        
        private void UnhighlightAllTools()
        {
            System.Diagnostics.Debug.WriteLine("🎨 UnhighlightAllTools called");
            
            var tools = new[] { PenToolButton, PenSubButton, HighlighterSubButton, ArrowToolButton, 
                              RectangleToolButton, EllipseToolButton, TextToolButton, 
                              MosaicToolButton, BlurToolButton, EraserToolButton };
            
            foreach (var tool in tools)
            {
                if (tool == null)
                {
                    System.Diagnostics.Debug.WriteLine($"❌ Tool button is null");
                    continue;
                }
                
                tool.Background = Brushes.White;
                tool.BorderBrush = new SolidColorBrush(Color.FromRgb(224, 224, 224));
                tool.BorderThickness = new Thickness(2);
            }
            
            // 펜 팝업 닫기
            if (PenSubPropertiesPopup != null)
            {
                PenSubPropertiesPopup.IsOpen = false;
            }
            
            System.Diagnostics.Debug.WriteLine("🎨 UnhighlightAllTools completed");
        }
        
        private void UpdatePropertiesPanel()
        {
            // 펜 도구나 하이라이터 도구가 아닐 때 팝업 닫기
            if (_currentTool != "Pen" && _currentTool != "Highlighter")
            {
                PenSubPropertiesPopup.IsOpen = false;
            }
            
            // 도구에 따라 슬라이더 값만 업데이트
            switch (_currentTool)
            {
                case "Pen":
                case "Highlighter":
                    // 펜/하이라이터 도구 - 선 두께 사용
                    break;
                case "Arrow":
                    // 화살표 도구 - 선 두께 사용
                    break;
                case "Rectangle":
                case "Ellipse":
                    // 도형 도구 - 선 두께 사용
                    break;
                case "Text":
                    // 텍스트 도구
                    break;
                case "Mosaic":
                case "Blur":
                    // 효과 도구
                    break;
                case "Eraser":
                    // 지우개 도구 - 선 두께 사용
                    break;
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
                "Rectangle" => "Rectangle",
                "Ellipse" => "Circle",
                "Text" => "Text",
                "Mosaic" => "Mosaic",
                "Blur" => "Blur",
                "Eraser" => "Eraser",
                _ => "None"
            };
        }
        
        private void PenSubPropertiesPopup_MouseLeave(object sender, MouseEventArgs e)
        {
            // 마우스가 팝업을 벗어나면 팝업 닫기 (약간의 지연을 두어 안정성 향상)
            Dispatcher.BeginInvoke(new Action(() => {
                if (PenSubPropertiesPopup != null && PenSubPropertiesPopup.IsOpen)
                {
                    PenSubPropertiesPopup.IsOpen = false;
                }
            }), DispatcherPriority.Background);
        }
        
        private void PenSubPropertiesPopup_Closed(object sender, EventArgs e)
        {
            // 팝업이 닫힐 때 현재 선택된 도구로 상단 버튼 아이콘 업데이트
            var penButtonText = PenToolButton.Content as TextBlock;
            if (penButtonText != null)
            {
                if (_currentTool == "Highlighter")
                {
                    penButtonText.Text = "🖊"; // 하이라이터 아이콘
                }
                else
                {
                    penButtonText.Text = "✒"; // 펜 아이콘
                }
            }
        }
        
        
        private void EditorCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            FileLogger.Log($"🎨 MouseLeftButtonDown - Current tool: '{_currentTool}', Zoom: {_zoomLevel}");
            
            // 팬 기능: 줌이 1.0이 아닐 때 팬 기능 활성화 (줌 인/아웃 모두)
            if (_zoomLevel != 1.0 && string.IsNullOrEmpty(_currentTool))
            {
                FileLogger.Log("🎨 Starting pan mode");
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
                FileLogger.Log("🎨 Attempting to reinitialize tool...");
                SetDefaultToolAndColor();
                if (string.IsNullOrEmpty(_currentTool))
                {
                    FileLogger.Log("❌ Tool initialization failed, still no tool selected");
                    return;
                }
                FileLogger.Log($"🎨 Tool reinitialized: {_currentTool}");
            }
            
            FileLogger.Log($"✅ Using tool: {_currentTool}");
            
            // 이미지 클릭 시 펜 팝업 닫기
            if (PenSubPropertiesPopup != null && PenSubPropertiesPopup.IsOpen)
            {
                PenSubPropertiesPopup.IsOpen = false;
            }
            
            if (_currentTool == "Text")
            {
                FinishTextEditing();
                StartTextEditing(e.GetPosition(EditorCanvas));
                return;
            }
            
            _isDrawing = true;
            _startPoint = e.GetPosition(EditorCanvas);
            _endPoint = _startPoint;
            EditorCanvas.CaptureMouse();
            FileLogger.Log($"🎨 Drawing started at ({_startPoint.X:F1}, {_startPoint.Y:F1})");
            SaveState();
            
            // 펜 도구나 하이라이터 도구인 경우 경로 초기화
            if (_currentTool == "Pen" || _currentTool == "Highlighter")
            {
                _penPoints.Clear();
                _penPoints.Add(_startPoint);
                
                // Ctrl 키가 눌려있으면 직선 모드
                bool isStraightLine = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
                
                if (isStraightLine)
                {
                    // 직선 모드: 단순한 Line 사용
                    _currentPenPath = new Line
                    {
                        X1 = _startPoint.X,
                        Y1 = _startPoint.Y,
                        X2 = _startPoint.X,
                        Y2 = _startPoint.Y,
                        Stroke = _currentBrush,
                        StrokeThickness = _strokeWidth,
                        StrokeLineJoin = PenLineJoin.Round,
                        StrokeEndLineCap = PenLineCap.Round,
                        StrokeStartLineCap = PenLineCap.Round
                    };
                }
                else
                {
                    // 자유 그리기 모드: Polyline 사용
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
        }
        
        private void EditorCanvas_MouseMove(object sender, MouseEventArgs e)
        {
            // 팬 기능 (줌 인/아웃 모두)
            if (_isPanning && _zoomLevel != 1.0)
            {
                Point currentPosition = e.GetPosition(EditorCanvas);
                Point delta = new Point(
                    currentPosition.X - _lastPanPosition.X,
                    currentPosition.Y - _lastPanPosition.Y
                );
                
                // 팬 오프셋 업데이트
                _panOffset.X += delta.X;
                _panOffset.Y += delta.Y;
                
                // 줌과 팬을 함께 적용 (줌 중심점은 고정)
                ApplyZoomAndPan();
                
                _lastPanPosition = currentPosition;
                e.Handled = true;
                return;
            }
            
            // 편집 도구 기능
            if (!_isDrawing || string.IsNullOrEmpty(_currentTool))
                return;
            
            _endPoint = e.GetPosition(EditorCanvas);
            
            // 펜 도구나 하이라이터 도구인 경우 연속된 선 그리기
            if ((_currentTool == "Pen" || _currentTool == "Highlighter") && _currentPenPath != null)
            {
                // Ctrl 키가 눌려있으면 직선 모드
                bool isStraightLine = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
                
                if (isStraightLine && _currentPenPath is Line line)
                {
                    // 직선 모드: 시작점에서 현재 점까지 직선
                    line.X2 = _endPoint.X;
                    line.Y2 = _endPoint.Y;
                }
                else if (!isStraightLine && _currentPenPath is Polyline polyline)
                {
                    // 자유 그리기 모드: 연속된 점들 추가
                    _penPoints.Add(_endPoint);
                    polyline.Points = new PointCollection(_penPoints);
                }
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
            // 팬 기능 종료
            if (_isPanning)
            {
                _isPanning = false;
                EditorCanvas.ReleaseMouseCapture();
                EditorCanvas.Cursor = Cursors.Arrow;
                e.Handled = true;
                return;
            }
            
            // 편집 도구 기능
            if (!_isDrawing)
                return;
            
            _isDrawing = false;
            _endPoint = e.GetPosition(EditorCanvas);
            EditorCanvas.ReleaseMouseCapture();
            
            // 펜 도구나 하이라이터 도구인 경우 경로 완성
            if ((_currentTool == "Pen" || _currentTool == "Highlighter") && _currentPenPath != null)
            {
                // Ctrl 키가 눌려있으면 직선 모드
                bool isStraightLine = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
                
                if (isStraightLine && _currentPenPath is Line line)
                {
                    // 직선 모드: 최종 점 설정
                    line.X2 = _endPoint.X;
                    line.Y2 = _endPoint.Y;
                }
                else if (!isStraightLine && _currentPenPath is Polyline polyline)
                {
                    // 자유 그리기 모드: 마지막 점 추가
                    _penPoints.Add(_endPoint);
                    polyline.Points = new PointCollection(_penPoints);
                }
                
                _currentPenPath = null;
                _penPoints.Clear();
                NotifyImageChanged();
                return;
            }
            
            if (_currentShape != null)
            {
                EditorCanvas.Children.Remove(_currentShape);
            }
            
            var finalShape = CreateShape();
            if (finalShape != null)
            {
                EditorCanvas.Children.Add(finalShape);
                
                if (_currentTool == "Mosaic" || _currentTool == "Blur")
                {
                    ApplyEffectToImage();
                    EditorCanvas.Children.Remove(finalShape);
                }
                
                NotifyImageChanged();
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
                case "Arrow":
                    return CreateArrow();
                case "Rectangle":
                    return CreateRectangle(x, y, width, height);
                case "Ellipse":
                    return CreateEllipse(x, y, width, height);
                case "Highlighter":
                    return CreateHighlighter();
                case "Mosaic":
                case "Blur":
                    return CreateEffectRect(x, y, width, height);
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
        
        private UIElement CreateArrow()
        {
            var line = new Line
            {
                X1 = _startPoint.X,
                Y1 = _startPoint.Y,
                X2 = _endPoint.X,
                Y2 = _endPoint.Y,
                Stroke = _currentBrush,
                StrokeThickness = _strokeWidth
            };
            
            var canvas = new Canvas();
            canvas.Children.Add(line);
            
            // 화살표 머리 그리기
            if (_arrowStyle != "Line")
            {
                double angle = Math.Atan2(_endPoint.Y - _startPoint.Y, _endPoint.X - _startPoint.X);
                double arrowLength = 15;
                double arrowAngle = Math.PI / 6; // 30도
                
                // 끝점 화살표
                var arrow1 = new Line
                {
                    X1 = _endPoint.X,
                    Y1 = _endPoint.Y,
                    X2 = _endPoint.X - arrowLength * Math.Cos(angle - arrowAngle),
                    Y2 = _endPoint.Y - arrowLength * Math.Sin(angle - arrowAngle),
                    Stroke = _currentBrush,
                    StrokeThickness = _strokeWidth
                };
                
                var arrow2 = new Line
                {
                    X1 = _endPoint.X,
                    Y1 = _endPoint.Y,
                    X2 = _endPoint.X - arrowLength * Math.Cos(angle + arrowAngle),
                    Y2 = _endPoint.Y - arrowLength * Math.Sin(angle + arrowAngle),
                    Stroke = _currentBrush,
                    StrokeThickness = _strokeWidth
                };
                
                canvas.Children.Add(arrow1);
                canvas.Children.Add(arrow2);
                
                // 이중 화살표인 경우
                if (_arrowStyle == "Double")
                {
                    var arrow3 = new Line
                    {
                        X1 = _startPoint.X,
                        Y1 = _startPoint.Y,
                        X2 = _startPoint.X + arrowLength * Math.Cos(angle - arrowAngle),
                        Y2 = _startPoint.Y + arrowLength * Math.Sin(angle - arrowAngle),
                        Stroke = _currentBrush,
                        StrokeThickness = _strokeWidth
                    };
                    
                    var arrow4 = new Line
                    {
                        X1 = _startPoint.X,
                        Y1 = _startPoint.Y,
                        X2 = _startPoint.X + arrowLength * Math.Cos(angle + arrowAngle),
                        Y2 = _startPoint.Y + arrowLength * Math.Sin(angle + arrowAngle),
                        Stroke = _currentBrush,
                        StrokeThickness = _strokeWidth
                    };
                    
                    canvas.Children.Add(arrow3);
                    canvas.Children.Add(arrow4);
                }
            }
            
            return canvas;
        }
        
        private UIElement CreateRectangle(double x, double y, double width, double height)
        {
            var rect = new System.Windows.Shapes.Rectangle
            {
                Width = width,
                Height = height,
                Stroke = _currentBrush,
                StrokeThickness = _strokeWidth,
                Opacity = 1.0
            };
            
            if (_isFilled)
            {
                rect.Fill = _currentBrush;
            }
            
            Canvas.SetLeft(rect, x);
            Canvas.SetTop(rect, y);
            
            return rect;
        }
        
        private UIElement CreateEllipse(double x, double y, double width, double height)
        {
            var ellipse = new Ellipse
            {
                Width = width,
                Height = height,
                Stroke = _currentBrush,
                StrokeThickness = _strokeWidth,
                Opacity = 1.0,
                Fill = _isFilled ? _currentBrush : null
            };
            
            Canvas.SetLeft(ellipse, x);
            Canvas.SetTop(ellipse, y);
            
            return ellipse;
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
        
        private UIElement CreateEffectRect(double x, double y, double width, double height)
        {
            var rect = new System.Windows.Shapes.Rectangle
            {
                Width = width,
                Height = height,
                Stroke = new SolidColorBrush(Colors.Red),
                StrokeThickness = 2,
                StrokeDashArray = new DoubleCollection { 5, 5 },
                Fill = new SolidColorBrush(Color.FromArgb(50, 255, 0, 0))
            };
            
            Canvas.SetLeft(rect, x);
            Canvas.SetTop(rect, y);
            
            return rect;
        }
        
        private void ApplyEffectToImage()
        {
            int x = (int)Math.Min(_startPoint.X, _endPoint.X);
            int y = (int)Math.Min(_startPoint.Y, _endPoint.Y);
            int width = (int)Math.Abs(_endPoint.X - _startPoint.X);
            int height = (int)Math.Abs(_endPoint.Y - _startPoint.Y);
            
            if (width <= 0 || height <= 0)
                return;
            
            x = Math.Max(0, Math.Min(x, _workingBitmap.Width - 1));
            y = Math.Max(0, Math.Min(y, _workingBitmap.Height - 1));
            width = Math.Min(width, _workingBitmap.Width - x);
            height = Math.Min(height, _workingBitmap.Height - y);
            
            if (_currentTool == "Mosaic")
            {
                ApplyMosaic(x, y, width, height);
            }
            else if (_currentTool == "Blur")
            {
                ApplyBlur(x, y, width, height);
            }
            
            LoadImage();
        }
        
        private void ApplyMosaic(int x, int y, int width, int height)
        {
            if (_workingBitmap == null) return;
            
            int blockSize = Math.Max(1, _effectIntensity);
            
            // LockBits를 사용하여 성능 향상 (GetPixel/SetPixel보다 훨씬 빠름)
            var rect = new System.Drawing.Rectangle(0, 0, _workingBitmap.Width, _workingBitmap.Height);
            var bitmapData = _workingBitmap.LockBits(rect, ImageLockMode.ReadWrite, _workingBitmap.PixelFormat);
            
            try
            {
                unsafe
                {
                    byte* ptr = (byte*)bitmapData.Scan0;
                    int bytesPerPixel = System.Drawing.Image.GetPixelFormatSize(_workingBitmap.PixelFormat) / 8;
                    int stride = bitmapData.Stride;
                    
                    for (int i = y; i < y + height; i += blockSize)
                    {
                        for (int j = x; j < x + width; j += blockSize)
                        {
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
                                    
                                    if (py < _workingBitmap.Height && px < _workingBitmap.Width)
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
                                        
                                        if (py < _workingBitmap.Height && px < _workingBitmap.Width)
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
                }
            }
            finally
            {
                _workingBitmap.UnlockBits(bitmapData);
            }
        }
        
        private void ApplyBlur(int x, int y, int width, int height)
        {
            if (_workingBitmap == null) return;
            
            int blurSize = Math.Max(1, _effectIntensity / 3);
            
            System.Drawing.Bitmap? original = null;
            try
            {
                original = (System.Drawing.Bitmap)_workingBitmap.Clone();
                
                // LockBits를 사용하여 성능 향상
                var rect = new System.Drawing.Rectangle(0, 0, _workingBitmap.Width, _workingBitmap.Height);
                var originalData = original.LockBits(rect, ImageLockMode.ReadOnly, original.PixelFormat);
                var workingData = _workingBitmap.LockBits(rect, ImageLockMode.WriteOnly, _workingBitmap.PixelFormat);
            
                try
                {
                    unsafe
                    {
                        byte* originalPtr = (byte*)originalData.Scan0;
                        byte* workingPtr = (byte*)workingData.Scan0;
                        int bytesPerPixel = System.Drawing.Image.GetPixelFormatSize(_workingBitmap.PixelFormat) / 8;
                        int stride = originalData.Stride;
                        
                        for (int i = y; i < y + height; i++)
                        {
                            for (int j = x; j < x + width; j++)
                            {
                                if (i < 0 || i >= _workingBitmap.Height || j < 0 || j >= _workingBitmap.Width)
                                    continue;
                                
                                int r = 0, g = 0, b = 0, count = 0;
                                
                                for (int ky = -blurSize; ky <= blurSize; ky++)
                                {
                                    for (int kx = -blurSize; kx <= blurSize; kx++)
                                    {
                                        int py = i + ky;
                                        int px = j + kx;
                                        
                                        if (py >= 0 && py < _workingBitmap.Height && px >= 0 && px < _workingBitmap.Width)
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
                    original.UnlockBits(originalData);
                    _workingBitmap.UnlockBits(workingData);
                }
            }
            finally
            {
                original?.Dispose();
            }
        }
        
        private void StartTextEditing(Point position)
        {
            _activeTextBox = new TextBox
            {
                MinWidth = 100,
                MinHeight = 30,
                Background = new SolidColorBrush(Color.FromArgb(255, 255, 255, 255)),
                FontSize = _fontSize,
                FontWeight = _isBold ? FontWeights.Bold : FontWeights.Normal,
                FontStyle = _isItalic ? FontStyles.Italic : FontStyles.Normal,
                BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(Colors.Gray),
                Padding = new Thickness(5)
            };
            
            if (_currentBrush is SolidColorBrush solidBrush)
            {
                _activeTextBox.Foreground = solidBrush;
            }
            
            Canvas.SetLeft(_activeTextBox, position.X);
            Canvas.SetTop(_activeTextBox, position.Y);
            
            EditorCanvas.Children.Add(_activeTextBox);
            _activeTextBox.Focus();
            
            _activeTextBox.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control)
                {
                    FinishTextEditing();
                }
            };
        }
        
        private void FinishTextEditing()
        {
            if (_activeTextBox == null)
                return;
            
            if (!string.IsNullOrWhiteSpace(_activeTextBox.Text))
            {
                var textBlock = new TextBlock
                {
                    Text = _activeTextBox.Text,
                    FontSize = _activeTextBox.FontSize,
                    FontWeight = _activeTextBox.FontWeight,
                    FontStyle = _activeTextBox.FontStyle,
                    Foreground = _activeTextBox.Foreground,
                    Background = _activeTextBox.Background
                };
                
                Canvas.SetLeft(textBlock, Canvas.GetLeft(_activeTextBox));
                Canvas.SetTop(textBlock, Canvas.GetTop(_activeTextBox));
                
                SaveState();
                EditorCanvas.Children.Add(textBlock);
            }
            
            EditorCanvas.Children.Remove(_activeTextBox);
            _activeTextBox = null;
        }
        
        private void ColorButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.Tag is string colorHex)
            {
                _currentColor = (Color)System.Windows.Media.ColorConverter.ConvertFromString(colorHex);
                _currentBrush = new SolidColorBrush(_currentColor);
                
                // 펜 색상 패널의 모든 버튼 하이라이트 해제
                foreach (Button colorButton in PenColorPanel.Children.OfType<Button>())
                {
                    colorButton.BorderBrush = new SolidColorBrush(Color.FromRgb(224, 224, 224));
                    colorButton.BorderThickness = new Thickness(1);
                }
                
                // 일반 색상 패널의 모든 버튼 하이라이트 해제
                foreach (Button colorButton in ColorPanel.Children.OfType<Button>())
                {
                    colorButton.BorderBrush = new SolidColorBrush(Color.FromRgb(224, 224, 224));
                    colorButton.BorderThickness = new Thickness(1);
                }
                
                // 선택된 버튼 하이라이트
                button.BorderBrush = new SolidColorBrush(Color.FromRgb(59, 130, 246));
                button.BorderThickness = new Thickness(3);
                
                // 펜 두께 미리보기 업데이트
                UpdatePenStrokePreview();
                
                StatusText.Text = $"Color changed: {colorHex}";
            }
        }
        
        private void StrokeWidthSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            _strokeWidth = e.NewValue;
            if (PenStrokeWidthValue != null)
                PenStrokeWidthValue.Text = $"{(int)_strokeWidth}";
            
            // 펜 두께 미리보기 업데이트
            UpdatePenStrokePreview();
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
        }
        
        /// <summary>
        /// Notifies subscribers that the image has been changed.
        /// Safely invokes the ImageChanged event with the current bitmap.
        /// </summary>
        private void NotifyImageChanged()
        {
            try
            {
                var updatedBitmap = GetCurrentBitmap();
                ImageChanged?.Invoke(updatedBitmap);
            }
            catch (Exception ex)
            {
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
            var result = (System.Drawing.Bitmap)_originalBitmap.Clone();
            
            if (EditorCanvas.Children.Count == 0)
            {
                return result;
            }
            
            // RenderTargetBitmap을 사용하여 캔버스 렌더링
            var renderBitmap = new RenderTargetBitmap(
                (int)EditorCanvas.Width,
                (int)EditorCanvas.Height,
                96, 96,
                PixelFormats.Pbgra32);
            
            renderBitmap.Render(EditorCanvas);
            
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(renderBitmap));
            
            using (var memoryStream = new MemoryStream())
            {
                encoder.Save(memoryStream);
                memoryStream.Position = 0;
                
                using (var overlayBitmap = new System.Drawing.Bitmap(memoryStream))
                {
                    using (var graphics = Graphics.FromImage(result))
                    {
                        graphics.DrawImage(overlayBitmap, 0, 0);
                    }
                }
            }
            
            return result;
        }
        
        public void SetDefaultToolAndColor()
        {
            try
            {
                FileLogger.Log("🎨 SetDefaultToolAndColor called");
                
                // 펜 도구를 기본값으로 설정 (UI 업데이트 전에 먼저 설정)
                _currentTool = "Pen";
                _currentColor = Color.FromRgb(255, 0, 0);
                _currentBrush = new SolidColorBrush(_currentColor);
                _strokeWidth = 5;
                
                FileLogger.Log($"🎨 Tool variables set: Tool={_currentTool}, Color={_currentColor}, Width={_strokeWidth}");
                
                // Dispatcher를 사용하여 UI 스레드에서 실행 (UI 업데이트 확실하게)
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    try
                    {
                        FileLogger.Log("🎨 UI update started in Dispatcher");
                        
                        // 펜 도구 버튼 하이라이트
                        if (PenToolButton != null)
                        {
                            PenToolButton.Background = new SolidColorBrush(Color.FromRgb(227, 242, 253));
                            PenToolButton.BorderBrush = new SolidColorBrush(Color.FromRgb(59, 130, 246));
                            PenToolButton.BorderThickness = new Thickness(3);
                            FileLogger.Log("✅ PenToolButton highlighted");
                        }
                        else
                        {
                            FileLogger.Log("❌ PenToolButton is null");
                        }
                        
                        // 다른 도구 버튼들 하이라이트 해제
                        var otherTools = new[] { ArrowToolButton, RectangleToolButton, EllipseToolButton, 
                                               TextToolButton, MosaicToolButton, BlurToolButton, EraserToolButton };
            
            foreach (var tool in otherTools)
            {
                            if (tool != null)
                            {
                tool.Background = Brushes.White;
                                tool.BorderBrush = new SolidColorBrush(Color.FromRgb(229, 231, 235));
                tool.BorderThickness = new Thickness(2);
                            }
                        }
                        
                        // 슬라이더 값 설정
                        if (PenStrokeWidthSlider != null)
                        {
            PenStrokeWidthSlider.Value = _strokeWidth;
                            FileLogger.Log($"✅ PenStrokeWidthSlider set to {_strokeWidth}");
                        }
                        
                        if (PenStrokeWidthValue != null)
                        {
                            PenStrokeWidthValue.Text = _strokeWidth.ToString();
                        }
                        
                        // 팝업은 닫힌 상태
                        if (PenSubPropertiesPopup != null)
                        {
                            PenSubPropertiesPopup.IsOpen = false;
            }
            
            // 펜 두께 미리보기 업데이트
            UpdatePenStrokePreview();
            
                        // 상태 텍스트 업데이트
            if (CurrentToolText != null)
                CurrentToolText.Text = "Selected tool: Pen";
            if (StatusText != null)
                StatusText.Text = "Use Pen tool to draw";
                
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
        
        // 펜 도구 버튼 마우스 진입 이벤트 (더 이상 팝업을 자동으로 열지 않음 - 클릭 시에만 열림)
        private void PenToolButton_MouseEnter(object sender, MouseEventArgs e)
        {
            // 마우스 호버 시에는 아무것도 하지 않음
            // 팝업은 클릭 시에만 열리도록 변경
            System.Diagnostics.Debug.WriteLine("🎨 PenToolButton_MouseEnter called (no action)");
        }
        
        private void PenToolButton_Click(object sender, RoutedEventArgs e)
        {
            System.Diagnostics.Debug.WriteLine("🎨 PenToolButton_Click called");
            
            // 펜 도구를 바로 선택 (팝업과 관계없이)
            _currentTool = "Pen";
            
            // 텍스트 편집 중이면 종료
            FinishTextEditing();
            
            // 모든 도구 하이라이트 해제
            UnhighlightAllTools();
            
            // 펜 도구 하이라이트
            if (PenToolButton != null)
            {
                PenToolButton.Background = new SolidColorBrush(Color.FromRgb(227, 242, 253));
                PenToolButton.BorderBrush = new SolidColorBrush(Color.FromRgb(59, 130, 246));
                PenToolButton.BorderThickness = new Thickness(3);
            }
            
            // 상태 업데이트
                    if (CurrentToolText != null)
                        CurrentToolText.Text = "Selected tool: Pen";
                    if (StatusText != null)
                        StatusText.Text = "Use Pen tool to draw - Click on image to start drawing";
            
            System.Diagnostics.Debug.WriteLine($"🎨 Pen tool selected: {_currentTool}");
            
            // UI 요소 null 체크
            if (PenSubPropertiesPopup == null)
            {
                System.Diagnostics.Debug.WriteLine("❌ PenSubPropertiesPopup is null in Click");
                return;
            }
            
            // 팝업 토글 (열기/닫기)
            if (!PenSubPropertiesPopup.IsOpen)
            {
                System.Diagnostics.Debug.WriteLine("🎨 Opening pen popup via click");
                
                // 펜 아이콘으로 설정
                var penButtonText = PenToolButton?.Content as TextBlock;
                if (penButtonText != null)
                {
                    penButtonText.Text = "✒"; // 펜 아이콘
                }
                
                // 서브 버튼들 하이라이트 업데이트
                UpdateSubButtonHighlights();
                
                // 팝업 열기
                PenSubPropertiesPopup.IsOpen = true;
                
                // 에디터 창을 활성화
                this.Activate();
                    
                System.Diagnostics.Debug.WriteLine("🎨 Pen popup opened via click");
            }
            else
            {
                // 팝업이 열려있으면 닫기
                System.Diagnostics.Debug.WriteLine("🎨 Closing pen popup via click");
                PenSubPropertiesPopup.IsOpen = false;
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
                
                // undo 스택에서 이전 상태 복원
                var previousState = _undoStack.Pop();
                EditorCanvas.Children.Clear();
                foreach (var element in previousState)
                {
                    EditorCanvas.Children.Add(element);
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
                
                // redo 스택에서 다음 상태 복원
                var nextState = _redoStack.Pop();
                EditorCanvas.Children.Clear();
                foreach (var element in nextState)
                {
                    EditorCanvas.Children.Add(element);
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
            var result = MessageBox.Show("모든 편집 내용을 삭제하시겠습니까?", "초기화 확인", 
                                       MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (result == MessageBoxResult.Yes)
            {
                EditorCanvas.Children.Clear();
                _undoStack.Clear();
                _redoStack.Clear();
                StatusText.Text = "모든 편집 내용이 삭제되었습니다.";
            }
        }
        
    }
}
