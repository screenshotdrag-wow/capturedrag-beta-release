using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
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
        
        private string _currentTool = "";
        private bool _isDrawing = false;
        private Point _startPoint;
        private Point _endPoint;
        private UIElement? _currentShape = null;
        
        private Stack<List<UIElement>> _undoStack = new Stack<List<UIElement>>();
        private Stack<List<UIElement>> _redoStack = new Stack<List<UIElement>>();
        private const int MAX_UNDO_STACK_SIZE = 20; // 최대 Undo 스택 크기 제한
        
        private System.Windows.Media.Brush _currentBrush = new SolidColorBrush(Colors.Red);
        private double _strokeWidth = 3;
        private double _opacity = 1.0;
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
        
        public EditorWindow(System.Drawing.Bitmap bitmap)
        {
            InitializeComponent();
            
            _originalBitmap = (System.Drawing.Bitmap)bitmap.Clone();
            _workingBitmap = (System.Drawing.Bitmap)bitmap.Clone();
            
            LoadImage();
            SetupEventHandlers();

            // Show invisible hotspot for Free license
            var license = LicenseManager.GetLicenseType();
            ProHotspot.Visibility = license == LicenseType.Free ? Visibility.Visible : Visibility.Collapsed;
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
            
            LoadImage();
            
            EditorCanvas.Children.Clear();
            _undoStack.Clear();
            _redoStack.Clear();
            
            UnhighlightAllTools();
            _currentTool = "";
            CurrentToolText.Text = "Selected tool: None";
            StatusText.Text = "Select a tool";
            UpdatePropertiesPanel();
        }
        
        private void LoadImage()
        {
            // 편집창의 기본 크기에 맞춰서 이미지 크기 조정
            double targetCanvasWidth = 800;  // 편집창 기본 너비
            double targetCanvasHeight = 600; // 편집창 기본 높이
            
            // 실제 창 크기가 있으면 그에 맞춰 조정
            if (this.ActualWidth > 0 && this.ActualHeight > 0)
            {
                targetCanvasWidth = this.ActualWidth - 40;   // 여백 고려
                targetCanvasHeight = this.ActualHeight - 120; // 툴바/상태바 고려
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
            CanvasContainer.Width = _workingBitmap.Width;
            CanvasContainer.Height = _workingBitmap.Height;
            
            // 캔버스 중앙 정렬
            UpdateCanvasSize();
            
            ImageSizeText.Text = $"{_workingBitmap.Width} x {_workingBitmap.Height} px";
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
            this.KeyDown += EditorWindow_KeyDown;
            EditorCanvas.MouseWheel += EditorCanvas_MouseWheel;
            this.SizeChanged += EditorWindow_SizeChanged;
            
            // 팬(이동) 기능을 위한 마우스 이벤트
            EditorCanvas.MouseLeftButtonDown += EditorCanvas_MouseLeftButtonDown;
            EditorCanvas.MouseLeftButtonUp += EditorCanvas_MouseLeftButtonUp;
            EditorCanvas.MouseMove += EditorCanvas_MouseMove;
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
            
            CanvasContainer.RenderTransform = scaleTransform;
            StatusText.Text = $"Zoom: {_zoomLevel:F1}x (Wheel: fast zoom, Ctrl+Wheel: precise zoom)";
        }
        
        private void ApplyZoomAndPan()
        {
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
            
            CanvasContainer.RenderTransform = transformGroup;
            StatusText.Text = $"Zoom: {_zoomLevel:F1}x (Wheel: fast zoom, Ctrl+Wheel: precise zoom, Drag: pan)";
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
            if (sender is Button button)
            {
                FinishTextEditing();
                UnhighlightAllTools();
                
                _currentTool = button.Tag?.ToString() ?? "";
                button.Background = new SolidColorBrush(Color.FromRgb(227, 242, 253));
                button.BorderBrush = new SolidColorBrush(Color.FromRgb(59, 130, 246));
                button.BorderThickness = new Thickness(3);
                
                CurrentToolText.Text = $"Selected tool: {GetToolName(_currentTool)}";
                StatusText.Text = $"Use {GetToolName(_currentTool)} tool to draw";
                
                UpdatePropertiesPanel();
            }
        }
        
        private void UnhighlightAllTools()
        {
            var tools = new[] { ArrowToolButton, RectangleToolButton, EllipseToolButton, 
                              HighlighterToolButton, MosaicToolButton, BlurToolButton, TextToolButton };
            
            foreach (var tool in tools)
            {
                tool.Background = Brushes.White;
                tool.BorderBrush = new SolidColorBrush(Color.FromRgb(224, 224, 224));
                tool.BorderThickness = new Thickness(2);
            }
        }
        
        private void UpdatePropertiesPanel()
        {
            StrokeWidthPanel.Visibility = Visibility.Collapsed;
            OpacityPanel.Visibility = Visibility.Collapsed;
            ArrowStylePanel.Visibility = Visibility.Collapsed;
            FillPanel.Visibility = Visibility.Collapsed;
            TextPanel.Visibility = Visibility.Collapsed;
            EffectIntensityPanel.Visibility = Visibility.Collapsed;
            
            switch (_currentTool)
            {
                case "Arrow":
                    StrokeWidthPanel.Visibility = Visibility.Visible;
                    ArrowStylePanel.Visibility = Visibility.Visible;
                    break;
                case "Rectangle":
                case "Ellipse":
                    StrokeWidthPanel.Visibility = Visibility.Visible;
                    OpacityPanel.Visibility = Visibility.Visible;
                    FillPanel.Visibility = Visibility.Visible;
                    break;
                case "Highlighter":
                    StrokeWidthPanel.Visibility = Visibility.Visible;
                    OpacityPanel.Visibility = Visibility.Visible;
                    break;
                case "Mosaic":
                case "Blur":
                    EffectIntensityPanel.Visibility = Visibility.Visible;
                    break;
                case "Text":
                    TextPanel.Visibility = Visibility.Visible;
                    OpacityPanel.Visibility = Visibility.Visible;
                    break;
            }
        }
        
        private string GetToolName(string tool)
        {
            return tool switch
            {
                "Arrow" => "Arrow",
                "Rectangle" => "Rectangle",
                "Ellipse" => "Circle",
                "Highlighter" => "Highlighter",
                "Mosaic" => "Mosaic",
                "Blur" => "Blur",
                "Text" => "Text",
                _ => "None"
            };
        }
        
        private void EditorCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            // 팬 기능: 줌이 1.0이 아닐 때 팬 기능 활성화 (줌 인/아웃 모두)
            if (_zoomLevel != 1.0 && string.IsNullOrEmpty(_currentTool))
            {
                _isPanning = true;
                _lastPanPosition = e.GetPosition(EditorCanvas);
                EditorCanvas.CaptureMouse();
                EditorCanvas.Cursor = Cursors.Hand;
                e.Handled = true;
                return;
            }
            
            // 편집 도구 기능
            if (string.IsNullOrEmpty(_currentTool))
                return;
            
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
            SaveState();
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
                Opacity = _opacity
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
                Opacity = _opacity,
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
                Opacity = _opacity * 0.5,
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
                Background = new SolidColorBrush(Color.FromArgb((byte)(_opacity * 255), 255, 255, 255)),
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
                _currentBrush = new SolidColorBrush((Color)System.Windows.Media.ColorConverter.ConvertFromString(colorHex));
                StatusText.Text = $"Color changed: {colorHex}";
            }
        }
        
        private void StrokeWidthSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            _strokeWidth = e.NewValue;
            if (StrokeWidthValue != null)
                StrokeWidthValue.Text = $"{(int)_strokeWidth} px";
        }
        
        private void OpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            _opacity = e.NewValue;
            if (OpacityValue != null)
                OpacityValue.Text = $"{(int)(_opacity * 100)}%";
        }
        
        private void ArrowStyleComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ArrowStyleComboBox.SelectedItem is ComboBoxItem item && item.Tag is string style)
            {
                _arrowStyle = style;
            }
        }
        
        private void FillCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            _isFilled = FillCheckBox.IsChecked ?? false;
        }
        
        private void FontSizeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            _fontSize = e.NewValue;
            if (FontSizeValue != null)
                FontSizeValue.Text = $"{(int)_fontSize} pt";
        }
        
        private void TextStyle_Changed(object sender, RoutedEventArgs e)
        {
            _isBold = BoldCheckBox.IsChecked ?? false;
            _isItalic = ItalicCheckBox.IsChecked ?? false;
        }
        
        private void EffectIntensitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            _effectIntensity = (int)e.NewValue;
            if (EffectIntensityValue != null)
                EffectIntensityValue.Text = $"{_effectIntensity}";
        }
        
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
        
    }
}
