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
        
        private MainWindow? _mainWindow = null;
        
        private string _currentTool = "";
        private bool _isDrawing = false;
        private Point _startPoint;
        private Point _endPoint;
        private UIElement? _currentShape = null;
        
        private Stack<List<UIElement>> _undoStack = new Stack<List<UIElement>>();
        private Stack<List<UIElement>> _redoStack = new Stack<List<UIElement>>();
        private const int MAX_UNDO_STACK_SIZE = 20;
        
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
        private Border? _selectedTextBorder = null; // 선택된 텍스트 객체
        private Point _textDragStart;
        private bool _isDraggingText = false;
        
        private double _zoomLevel = 1.0;
        private bool _isPanning = false;
        private Point _lastPanPosition;
        private Point _panOffset = new Point(0, 0);
        private Point _zoomCenter = new Point(0, 0);
        
        private List<Point> _penPoints = new List<Point>();
        private UIElement? _currentPenPath = null;
        
        public EditorWindow(System.Drawing.Bitmap bitmap)
        {
            InitializeComponent();
            
            _originalBitmap = (System.Drawing.Bitmap)bitmap.Clone();
            _workingBitmap = (System.Drawing.Bitmap)bitmap.Clone();
            
            _mainWindow = Application.Current.Windows.OfType<MainWindow>().FirstOrDefault();
            
            this.Activated += EditorWindow_Activated;
            this.Deactivated += EditorWindow_Deactivated;
            this.IsVisibleChanged += EditorWindow_IsVisibleChanged;
            this.Loaded += EditorWindow_Loaded;
            
            this.ContentRendered += (s, e) => {
                try
                {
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
        
        private bool CheckToolsReady()
        {
            return PenGroupButton != null;
        }
        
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
            
            SetDefaultToolAndColor();
        }
        
        public void LoadImage()
        {
            double targetCanvasWidth = 800;
            double targetCanvasHeight = 600;
            
            if (this.ActualWidth > 0 && this.ActualHeight > 0)
            {
                targetCanvasWidth = Math.Max(this.ActualWidth - 80, 400);
                targetCanvasHeight = Math.Max(this.ActualHeight - 180, 300);
            }
            else
            {
                targetCanvasWidth = 720;
                targetCanvasHeight = 520;
            }
            
            int originalWidth = _workingBitmap.Width;
            int originalHeight = _workingBitmap.Height;
            
            double scaleX = targetCanvasWidth / originalWidth;
            double scaleY = targetCanvasHeight / originalHeight;
            double scale = Math.Min(scaleX, scaleY);
            scale = Math.Max(scale, 0.1);
            
            int newWidth = (int)(originalWidth * scale);
            int newHeight = (int)(originalHeight * scale);
            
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
            
            EditorCanvas.Width = _workingBitmap.Width;
            EditorCanvas.Height = _workingBitmap.Height;
            
            var canvasContainer = this.FindName("CanvasContainer") as FrameworkElement;
            if (canvasContainer != null)
            {
                canvasContainer.Width = _workingBitmap.Width;
                canvasContainer.Height = _workingBitmap.Height;
            }
            
            UpdateCanvasSize();
            
            if (ImageSizeText != null)
            {
                ImageSizeText.Text = $"{_workingBitmap.Width} x {_workingBitmap.Height} px";
            }
            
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
            EditorCanvas.MouseWheel += EditorCanvas_MouseWheel;
            this.SizeChanged += EditorWindow_SizeChanged;
            this.LocationChanged += EditorWindow_LocationChanged;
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
        
        private void EditorWindow_LocationChanged(object? sender, EventArgs e)
        {
            // 창 위치 변경 시 처리 (필요 시 추가)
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
                FileLogger.Log($"Zoom apply failed: {ex.Message}");
            }
        }
        
        private void EditorWindow_Activated(object? sender, EventArgs e)
        {
        }
        
        private void EditorWindow_Deactivated(object? sender, EventArgs e)
        {
            // 편집창이 비활성화될 때 처리 (필요 시 추가)
        }
        

        
        private void EditorWindow_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (e.NewValue is bool isVisible && isVisible && string.IsNullOrEmpty(_currentTool))
            {
                SetDefaultToolAndColor();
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
        
        private void PenGroup_Click(object sender, RoutedEventArgs e)
        {
            PenGroupPopup.IsOpen = !PenGroupPopup.IsOpen;
        }
        
        private void ArrowGroup_Click(object sender, RoutedEventArgs e)
        {
            ArrowGroupPopup.IsOpen = !ArrowGroupPopup.IsOpen;
        }
        
        private void ShapeGroup_Click(object sender, RoutedEventArgs e)
        {
            ShapeGroupPopup.IsOpen = !ShapeGroupPopup.IsOpen;
        }
        
        private void SelectTool_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button button)
            {
                FinishTextEditing();
                UnhighlightAllTools();
                
                _currentTool = button.Tag?.ToString() ?? "";
                
                // 팝업 모두 닫기
                if (PenGroupPopup != null) PenGroupPopup.IsOpen = false;
                if (ArrowGroupPopup != null) ArrowGroupPopup.IsOpen = false;
                if (ShapeGroupPopup != null) ShapeGroupPopup.IsOpen = false;
                
                // 그룹 버튼 아이콘 업데이트
                UpdateGroupButtonIcons();
                
                // 그룹 버튼 하이라이트
                HighlightGroupButton();
                
                if (CurrentToolText != null)
                    CurrentToolText.Text = $"Selected tool: {GetToolName(_currentTool)}";
                if (StatusText != null)
                    StatusText.Text = $"Use {GetToolName(_currentTool)} tool to draw";
                
                UpdatePropertiesPanel();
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
            
            // 화살표 그룹 아이콘 업데이트
            if (ArrowGroupIcon != null)
            {
                switch (_currentTool)
                {
                    case "Line":
                        ArrowGroupIcon.Text = "─";
                        break;
                    case "Arrow":
                        ArrowGroupIcon.Text = "→";
                        break;
                    case "DoubleArrow":
                        ArrowGroupIcon.Text = "↔";
                        break;
                }
            }
            
            // 도형 그룹 아이콘 업데이트
            if (ShapeGroupIcon != null)
            {
                switch (_currentTool)
                {
                    case "Rectangle":
                        ShapeGroupIcon.Text = "□";
                        break;
                    case "Ellipse":
                        ShapeGroupIcon.Text = "○";
                        break;
                    case "Triangle":
                        ShapeGroupIcon.Text = "△";
                    break;
                }
            }
        }
        
        private void HighlightGroupButton()
        {
            // 모든 그룹 버튼 하이라이트 해제
            if (PenGroupButton != null)
            {
                PenGroupButton.Background = Brushes.White;
                PenGroupButton.BorderBrush = new SolidColorBrush(Color.FromRgb(224, 224, 224));
                PenGroupButton.BorderThickness = new Thickness(2);
            }
            if (ArrowGroupButton != null)
            {
                ArrowGroupButton.Background = Brushes.White;
                ArrowGroupButton.BorderBrush = new SolidColorBrush(Color.FromRgb(224, 224, 224));
                ArrowGroupButton.BorderThickness = new Thickness(2);
            }
            if (ShapeGroupButton != null)
            {
                ShapeGroupButton.Background = Brushes.White;
                ShapeGroupButton.BorderBrush = new SolidColorBrush(Color.FromRgb(224, 224, 224));
                ShapeGroupButton.BorderThickness = new Thickness(2);
            }
            
            // 현재 도구에 해당하는 그룹 버튼 하이라이트
            Button? groupButton = null;
            
            switch (_currentTool)
            {
                case "Pen":
                case "Highlighter":
                    groupButton = PenGroupButton;
                    break;
                case "Line":
                case "Arrow":
                case "DoubleArrow":
                    groupButton = ArrowGroupButton;
                    break;
                case "Rectangle":
                case "Ellipse":
                case "Triangle":
                    groupButton = ShapeGroupButton;
                    break;
                case "Text":
                    groupButton = TextToolButton;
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
                groupButton.Background = new SolidColorBrush(Color.FromRgb(227, 242, 253));
                groupButton.BorderBrush = new SolidColorBrush(Color.FromRgb(59, 130, 246));
                groupButton.BorderThickness = new Thickness(3);
            }
        }
        
        private void UnhighlightAllTools()
        {
            System.Diagnostics.Debug.WriteLine("🎨 UnhighlightAllTools called");
            
            var tools = new[] { PenGroupButton, ArrowGroupButton, ShapeGroupButton, TextToolButton, 
                              MosaicToolButton, BlurToolButton, CropToolButton, EraserToolButton };
            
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
            
            System.Diagnostics.Debug.WriteLine("🎨 UnhighlightAllTools completed");
        }
        
        private void UpdatePropertiesPanel()
        {
            // 모든 패널 숨기기
            if (ColorPropertyPanel != null) ColorPropertyPanel.Visibility = Visibility.Collapsed;
            if (StrokeWidthPanel != null) StrokeWidthPanel.Visibility = Visibility.Collapsed;
            if (FontSizePanel != null) FontSizePanel.Visibility = Visibility.Collapsed;
            if (EmptyPropertiesMessage != null) EmptyPropertiesMessage.Visibility = Visibility.Visible;
            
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
                case "Line":
                case "Arrow":
                case "DoubleArrow":
                case "Rectangle":
                case "Ellipse":
                case "Triangle":
                    // 그리기 도구: 색상 + 굵기
                    if (ColorPropertyPanel != null) ColorPropertyPanel.Visibility = Visibility.Visible;
                    if (StrokeWidthPanel != null) StrokeWidthPanel.Visibility = Visibility.Visible;
                    break;
                    
                case "Eraser":
                    // 지우개: 굵기만
                    if (StrokeWidthPanel != null) StrokeWidthPanel.Visibility = Visibility.Visible;
                    break;
                    
                case "Text":
                    // 텍스트: 색상 + 폰트 크기
                    if (ColorPropertyPanel != null) ColorPropertyPanel.Visibility = Visibility.Visible;
                    if (FontSizePanel != null) FontSizePanel.Visibility = Visibility.Visible;
                    break;
                    
                case "Mosaic":
                case "Blur":
                case "Crop":
                    // 이 도구들은 현재 속성 패널 없음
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
                case "Line":
                    return CreateLine();
                case "Arrow":
                    return CreateArrow();
                case "DoubleArrow":
                    return CreateDoubleArrow();
                case "Rectangle":
                    return CreateRectangle(x, y, width, height);
                case "Ellipse":
                    return CreateEllipse(x, y, width, height);
                case "Triangle":
                    return CreateTriangle(x, y, width, height);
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
        
        private UIElement CreateLine()
        {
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
                
            return canvas;
        }
        
        private UIElement CreateDoubleArrow()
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
            
            // 시작점 화살표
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
        
        private UIElement CreateTriangle(double x, double y, double width, double height)
        {
            var polygon = new Polygon
            {
                Stroke = _currentBrush,
                StrokeThickness = _strokeWidth,
                Fill = _isFilled ? _currentBrush : null,
                Points = new PointCollection
                {
                    new Point(x + width / 2, y),           // 상단 중앙
                    new Point(x, y + height),              // 좌측 하단
                    new Point(x + width, y + height)       // 우측 하단
                }
            };
            
            return polygon;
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
                Background = null, // 배경 완전히 제거
                FontSize = _fontSize,
                FontWeight = _isBold ? FontWeights.Bold : FontWeights.Normal,
                FontStyle = _isItalic ? FontStyles.Italic : FontStyles.Normal,
                BorderThickness = new Thickness(2),
                BorderBrush = new SolidColorBrush(Color.FromArgb(150, 59, 130, 246)), // 반투명 파란색 테두리
                Padding = new Thickness(5),
                Cursor = Cursors.Hand // 손 모양 커서
            };
            
            if (_currentBrush is SolidColorBrush solidBrush)
            {
                _activeTextBox.Foreground = solidBrush;
            }
            
            Canvas.SetLeft(_activeTextBox, position.X);
            Canvas.SetTop(_activeTextBox, position.Y);
            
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
                if (isDragging && s is TextBox textBox)
                {
                    Point currentPos = e.GetPosition(EditorCanvas);
                    double deltaX = currentPos.X - dragStart.X;
                    double deltaY = currentPos.Y - dragStart.Y;
                    
                    double newLeft = Canvas.GetLeft(textBox) + deltaX;
                    double newTop = Canvas.GetTop(textBox) + deltaY;
                    
                    Canvas.SetLeft(textBox, newLeft);
                    Canvas.SetTop(textBox, newTop);
                    
                    dragStart = currentPos;
                    e.Handled = true;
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
                // TextBlock을 Border로 감싸서 이동 가능하게 만들기
                var textBlock = new TextBlock
                {
                    Text = _activeTextBox.Text,
                    FontSize = _activeTextBox.FontSize,
                    FontWeight = _activeTextBox.FontWeight,
                    FontStyle = _activeTextBox.FontStyle,
                    Foreground = _activeTextBox.Foreground,
                    Background = null, // 배경 완전히 제거
                    Padding = new Thickness(0) // 패딩 제거
                };
                
                var border = new Border
                {
                    Child = textBlock,
                    Background = null, // 배경 완전히 제거
                    BorderBrush = Brushes.Transparent,
                    BorderThickness = new Thickness(2),
                    Padding = new Thickness(5), // Border에만 패딩 (클릭 영역 확보)
                    Cursor = Cursors.Hand // 손 모양 커서
                };
                
                // 마우스 이벤트 추가 (텍스트 이동)
                border.MouseLeftButtonDown += TextBorder_MouseLeftButtonDown;
                border.MouseMove += TextBorder_MouseMove;
                border.MouseLeftButtonUp += TextBorder_MouseLeftButtonUp;
                border.MouseEnter += (s, e) =>
                {
                    if (_currentTool == "Text" || string.IsNullOrEmpty(_currentTool))
                    {
                        border.BorderBrush = new SolidColorBrush(Color.FromArgb(100, 59, 130, 246));
                    }
                };
                border.MouseLeave += (s, e) =>
                {
                    if (_selectedTextBorder != border)
                    {
                        border.BorderBrush = Brushes.Transparent;
                    }
                };
                
                Canvas.SetLeft(border, Canvas.GetLeft(_activeTextBox));
                Canvas.SetTop(border, Canvas.GetTop(_activeTextBox));
                
                SaveState();
                EditorCanvas.Children.Add(border);
            }
            
            EditorCanvas.Children.Remove(_activeTextBox);
            _activeTextBox = null;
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
                
                double newLeft = Canvas.GetLeft(border) + deltaX;
                double newTop = Canvas.GetTop(border) + deltaY;
                
                Canvas.SetLeft(border, newLeft);
                Canvas.SetTop(border, newTop);
                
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
        
        private void FontSizeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (FontSizeValue != null)
            {
                FontSizeValue.Text = $"{(int)e.NewValue}";
            }
            
            if (FontPreview != null)
            {
                FontPreview.FontSize = e.NewValue;
            }
            
            _fontSize = e.NewValue;
            
            // 선택된 텍스트가 있으면 크기 변경
            if (_selectedTextBorder != null && _selectedTextBorder.Child is TextBlock textBlock)
            {
                textBlock.FontSize = e.NewValue;
            }
            
            // 활성 텍스트박스가 있으면 크기 변경
            if (_activeTextBox != null)
            {
                _activeTextBox.FontSize = e.NewValue;
            }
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
                
                // 폰트 미리보기 업데이트
                if (FontPreview != null)
                {
                    FontPreview.Foreground = _currentBrush;
                }
                
                // 선택된 텍스트가 있으면 색상 변경
                if (_selectedTextBorder != null && _selectedTextBorder.Child is TextBlock textBlock)
                {
                    textBlock.Foreground = _currentBrush;
                }
                
                // 활성 텍스트박스가 있으면 색상 변경
                if (_activeTextBox != null)
                {
                    _activeTextBox.Foreground = _currentBrush;
                }
                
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
                        if (PenGroupButton != null)
                        {
                            PenGroupButton.Background = new SolidColorBrush(Color.FromRgb(227, 242, 253));
                            PenGroupButton.BorderBrush = new SolidColorBrush(Color.FromRgb(59, 130, 246));
                            PenGroupButton.BorderThickness = new Thickness(3);
                            FileLogger.Log("✅ PenGroupButton highlighted");
                        }
                        else
                        {
                            FileLogger.Log("❌ PenGroupButton is null");
                        }
                        
                        // 다른 도구 버튼들 하이라이트 해제
                        var otherTools = new[] { ArrowGroupButton, ShapeGroupButton, 
                                               TextToolButton, MosaicToolButton, BlurToolButton, CropToolButton, EraserToolButton };
            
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
                            PenStrokeWidthValue.Text = _strokeWidth.ToString() + " px";
            }
            
            // 펜 두께 미리보기 업데이트
            UpdatePenStrokePreview();
            
                        // 상태 텍스트 업데이트
            if (CurrentToolText != null)
                CurrentToolText.Text = "Selected tool: Pen";
            if (StatusText != null)
                StatusText.Text = "Use Pen tool to draw";
            
            // 오른쪽 속성 패널 자동으로 열기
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
                // 이미지를 제외한 모든 편집 요소 삭제
                var elementsToRemove = EditorCanvas.Children.Cast<UIElement>()
                    .Where(e => e != ImageDisplay)
                    .ToList();
                
                foreach (var element in elementsToRemove)
                {
                    EditorCanvas.Children.Remove(element);
                }
                
                _undoStack.Clear();
                _redoStack.Clear();
                _selectedTextBorder = null;
                
                StatusText.Text = "모든 편집 내용이 삭제되었습니다.";
            }
        }
        
        // Save 버튼 클릭 이벤트 핸들러
        private void Save_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // 현재 비트맵을 가져와서 저장
                var savedBitmap = GetCurrentBitmap();
                
                if (savedBitmap != null)
                {
                    // 원본 비트맵 업데이트
                    _originalBitmap?.Dispose();
                    _originalBitmap = (System.Drawing.Bitmap)savedBitmap.Clone();
                    
                    // 작업 비트맵 업데이트
                    _workingBitmap?.Dispose();
                    _workingBitmap = (System.Drawing.Bitmap)savedBitmap.Clone();
                    
                    // 이미지 변경 이벤트 발생 (썸네일 업데이트를 위해)
                    ImageChanged?.Invoke(savedBitmap);
                    
                    // 상태 메시지 업데이트
                    if (StatusText != null)
                        StatusText.Text = "변경사항이 저장되었습니다.";
                    
                    FileLogger.Log("✅ 이미지 저장 완료");
                }
                else
                {
                    if (StatusText != null)
                        StatusText.Text = "저장에 실패했습니다.";
                    
                    FileLogger.Log("❌ 이미지 저장 실패");
                }
            }
            catch (Exception ex)
            {
                FileLogger.Log($"❌ Save_Click 오류: {ex.Message}");
                if (StatusText != null)
                    StatusText.Text = "저장 중 오류가 발생했습니다.";
            }
        }
        
    }
}
