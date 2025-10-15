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
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;

namespace ScreenshotDrag.Windows
{
    public partial class EditorWindow : Window
    {
        // 편집할 이미지
        private System.Drawing.Bitmap _originalBitmap;
        private System.Drawing.Bitmap _workingBitmap;
        
        // 이미지 변경 이벤트
        public event Action<System.Drawing.Bitmap>? ImageChanged;
        
        // 현재 선택된 도구
        private string _currentTool = "";
        
        // 그리기 상태
        private bool _isDrawing = false;
        private Point _startPoint;
        private Point _endPoint;
        
        // 현재 그리기 요소
        private UIElement? _currentShape = null;
        
        // 편집 이력 (Undo/Redo)
        private Stack<List<UIElement>> _undoStack = new Stack<List<UIElement>>();
        private Stack<List<UIElement>> _redoStack = new Stack<List<UIElement>>();
        
        // 현재 설정
        private System.Windows.Media.Brush _currentBrush = new SolidColorBrush(Colors.Red);
        private double _strokeWidth = 3;
        private double _opacity = 1.0;
        private bool _isFilled = false;
        private string _arrowStyle = "Simple";
        private double _fontSize = 16;
        private bool _isBold = false;
        private bool _isItalic = false;
        private int _effectIntensity = 15;
        
        // 텍스트 입력 상태
        private TextBox? _activeTextBox = null;
        
        // 줌 기능
        private double _zoomLevel = 1.0;
        private const double MIN_ZOOM = 0.1;
        private const double MAX_ZOOM = 5.0;
        private const double ZOOM_STEP = 0.1;
        
        public EditorWindow(System.Drawing.Bitmap bitmap)
        {
            InitializeComponent();
            
            _originalBitmap = (System.Drawing.Bitmap)bitmap.Clone();
            _workingBitmap = (System.Drawing.Bitmap)bitmap.Clone();
            
            LoadImage();
            SetupEventHandlers();
            
            // 초기 상태
        }
        
        public void LoadNewImage(System.Drawing.Bitmap bitmap)
        {
            _originalBitmap?.Dispose();
            _workingBitmap?.Dispose();
            
            _originalBitmap = (System.Drawing.Bitmap)bitmap.Clone();
            _workingBitmap = (System.Drawing.Bitmap)bitmap.Clone();
            
            LoadImage();
            
            // 캔버스 초기화
            EditorCanvas.Children.Clear();
            _undoStack.Clear();
            _redoStack.Clear();
            
            // 도구 선택 해제
            UnhighlightAllTools();
            _currentTool = "";
            CurrentToolText.Text = "Selected tool: None";
            StatusText.Text = "Select a tool";
            UpdatePropertiesPanel();
        }
        
        private void LoadImage()
        {
            // Calculate available canvas size based on current window size
            // Get actual available space (window size - toolbars and padding)
            double maxCanvasWidth = this.ActualWidth > 0 ? this.ActualWidth - 40 : 760;
            double maxCanvasHeight = this.ActualHeight > 0 ? this.ActualHeight - 120 : 580;
            
            // Calculate scale to fit image within canvas
            double scaleX = maxCanvasWidth / _workingBitmap.Width;
            double scaleY = maxCanvasHeight / _workingBitmap.Height;
            double scale = Math.Min(scaleX, scaleY);
            
            // Only scale down if image is larger than canvas
            if (scale < 1.0)
            {
                int newWidth = (int)(_workingBitmap.Width * scale);
                int newHeight = (int)(_workingBitmap.Height * scale);
                
                // Resize the working bitmap to fit canvas
                var resizedBitmap = new System.Drawing.Bitmap(newWidth, newHeight);
                using (var graphics = System.Drawing.Graphics.FromImage(resizedBitmap))
                {
                    graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    graphics.DrawImage(_workingBitmap, 0, 0, newWidth, newHeight);
                }
                
                // Replace working bitmap with resized version
                _workingBitmap.Dispose();
                _workingBitmap = resizedBitmap;
                
                System.Diagnostics.Debug.WriteLine($"📏 Image resized to fit canvas: {newWidth}x{newHeight} (scale: {scale:F2})");
            }
            
            // Bitmap을 BitmapImage로 변환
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
            
            // 캔버스와 이미지 크기 설정
            EditorCanvas.Width = _workingBitmap.Width;
            EditorCanvas.Height = _workingBitmap.Height;
            CanvasContainer.Width = _workingBitmap.Width;
            CanvasContainer.Height = _workingBitmap.Height;
            
            ImageSizeText.Text = $"{_workingBitmap.Width} x {_workingBitmap.Height} px";
        }
        
        private void SetupEventHandlers()
        {
            // 키보드 단축키
            this.KeyDown += EditorWindow_KeyDown;
            
            // 마우스 휠 줌 기능 (Ctrl + Wheel)
            EditorCanvas.MouseWheel += EditorCanvas_MouseWheel;
            
            // 창 크기 변경 이벤트
            this.SizeChanged += EditorWindow_SizeChanged;
        }
        
        private void EditorWindow_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            // 창 크기가 변경되면 이미지를 새 크기에 맞춰서 다시 로드
            if (_originalBitmap != null && e.PreviousSize.Width > 0 && e.PreviousSize.Height > 0)
            {
                // Reset zoom level when resizing
                _zoomLevel = 1.0;
                
                // Reload working bitmap from original
                _workingBitmap?.Dispose();
                _workingBitmap = (System.Drawing.Bitmap)_originalBitmap.Clone();
                
                // Reload image with new window size
                LoadImage();
                
                // Reapply zoom transform
                ApplyZoom();
                
                System.Diagnostics.Debug.WriteLine($"🖼️ Window resized, image reloaded: {e.NewSize.Width}x{e.NewSize.Height}");
            }
        }
        
        private void EditorCanvas_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            // Ctrl 키가 눌려있을 때만 줌 적용
            if (Keyboard.Modifiers == ModifierKeys.Control)
            {
                double delta = e.Delta > 0 ? ZOOM_STEP : -ZOOM_STEP;
                double newZoom = _zoomLevel + delta;
                
                // 줌 레벨 제한
                newZoom = Math.Max(MIN_ZOOM, Math.Min(MAX_ZOOM, newZoom));
                
                if (newZoom != _zoomLevel)
                {
                    _zoomLevel = newZoom;
                    ApplyZoom();
                    System.Diagnostics.Debug.WriteLine($"🔍 Zoom level: {_zoomLevel:F1}x");
                }
                
                e.Handled = true;
            }
        }
        
        private void ApplyZoom()
        {
            // Apply scale transform to canvas container
            var scaleTransform = new ScaleTransform(_zoomLevel, _zoomLevel);
            CanvasContainer.LayoutTransform = scaleTransform;
            
            // Update status
            StatusText.Text = $"Zoom: {_zoomLevel:F1}x (Ctrl+Wheel to adjust)";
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
                // 텍스트 편집 완료
                FinishTextEditing();
                
                // 이전 도구 버튼 선택 해제
                UnhighlightAllTools();
                
                // 새 도구 선택
                _currentTool = button.Tag?.ToString() ?? "";
                button.Background = new SolidColorBrush(Color.FromRgb(227, 242, 253)); // #E3F2FD
                button.BorderBrush = new SolidColorBrush(Color.FromRgb(59, 130, 246)); // #3B82F6
                button.BorderThickness = new Thickness(3);
                
                CurrentToolText.Text = $"Selected tool: {GetToolName(_currentTool)}";
                StatusText.Text = $"Use {GetToolName(_currentTool)} tool to draw";
                
                // 속성 패널 업데이트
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
                tool.BorderBrush = new SolidColorBrush(Color.FromRgb(224, 224, 224)); // #E0E0E0
                tool.BorderThickness = new Thickness(2);
            }
        }
        
        private void UpdatePropertiesPanel()
        {
            // 모든 패널 숨김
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
            if (string.IsNullOrEmpty(_currentTool))
                return;
            
            // 텍스트 도구인 경우
            if (_currentTool == "Text")
            {
                FinishTextEditing();
                StartTextEditing(e.GetPosition(EditorCanvas));
                return;
            }
            
            _isDrawing = true;
            _startPoint = e.GetPosition(EditorCanvas);
            _endPoint = _startPoint;
            
            // 마우스 캡처 - 캔버스 밖으로 나가도 이벤트 받기
            EditorCanvas.CaptureMouse();
            
            SaveState(); // Undo를 위한 상태 저장
        }
        
        private void EditorCanvas_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_isDrawing || string.IsNullOrEmpty(_currentTool))
                return;
            
            _endPoint = e.GetPosition(EditorCanvas);
            
            // 현재 그리기 요소 제거
            if (_currentShape != null)
            {
                EditorCanvas.Children.Remove(_currentShape);
            }
            
            // 새 요소 그리기
            _currentShape = CreateShape();
            if (_currentShape != null)
            {
                EditorCanvas.Children.Add(_currentShape);
            }
        }
        
        private void EditorCanvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isDrawing)
                return;
            
            _isDrawing = false;
            _endPoint = e.GetPosition(EditorCanvas);
            
            // 마우스 캡처 해제
            EditorCanvas.ReleaseMouseCapture();
            
            // 최종 요소 생성
            if (_currentShape != null)
            {
                EditorCanvas.Children.Remove(_currentShape);
            }
            
            var finalShape = CreateShape();
            if (finalShape != null)
            {
                EditorCanvas.Children.Add(finalShape);
                
                // 모자이크/블러 효과는 즉시 이미지에 적용
                if (_currentTool == "Mosaic" || _currentTool == "Blur")
                {
                    ApplyEffectToImage();
                    EditorCanvas.Children.Remove(finalShape);
                }
                
                // 변경 사항을 메인창에 알림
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
                Opacity = _opacity
            };
            
            if (_isFilled)
            {
                ellipse.Fill = _currentBrush;
            }
            
            Canvas.SetLeft(ellipse, x);
            Canvas.SetTop(ellipse, y);
            
            return ellipse;
        }
        
        private UIElement CreateHighlighter()
        {
            var path = new System.Windows.Shapes.Path
            {
                Stroke = _currentBrush,
                StrokeThickness = _strokeWidth * 3, // 하이라이터는 더 두껍게
                Opacity = _opacity * 0.5, // 반투명
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            
            var geometry = new LineGeometry(_startPoint, _endPoint);
            path.Data = geometry;
            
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
            
            // 경계 체크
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
            
            LoadImage(); // 이미지 다시 로드
        }
        
        private void ApplyMosaic(int x, int y, int width, int height)
        {
            int blockSize = _effectIntensity;
            
            for (int i = y; i < y + height; i += blockSize)
            {
                for (int j = x; j < x + width; j += blockSize)
                {
                    int blockWidth = Math.Min(blockSize, x + width - j);
                    int blockHeight = Math.Min(blockSize, y + height - i);
                    
                    // 블록의 평균 색상 계산
                    int r = 0, g = 0, b = 0, count = 0;
                    
                    for (int by = 0; by < blockHeight; by++)
                    {
                        for (int bx = 0; bx < blockWidth; bx++)
                        {
                            if (i + by < _workingBitmap.Height && j + bx < _workingBitmap.Width)
                            {
                                var pixel = _workingBitmap.GetPixel(j + bx, i + by);
                                r += pixel.R;
                                g += pixel.G;
                                b += pixel.B;
                                count++;
                            }
                        }
                    }
                    
                    if (count > 0)
                    {
                        var avgColor = System.Drawing.Color.FromArgb(r / count, g / count, b / count);
                        
                        // 블록을 평균 색상으로 채우기
                        for (int by = 0; by < blockHeight; by++)
                        {
                            for (int bx = 0; bx < blockWidth; bx++)
                            {
                                if (i + by < _workingBitmap.Height && j + bx < _workingBitmap.Width)
                                {
                                    _workingBitmap.SetPixel(j + bx, i + by, avgColor);
                                }
                            }
                        }
                    }
                }
            }
        }
        
        private void ApplyBlur(int x, int y, int width, int height)
        {
            int blurSize = _effectIntensity / 3;
            if (blurSize < 1) blurSize = 1;
            
            var original = (System.Drawing.Bitmap)_workingBitmap.Clone();
            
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
                                var pixel = original.GetPixel(px, py);
                                r += pixel.R;
                                g += pixel.G;
                                b += pixel.B;
                                count++;
                            }
                        }
                    }
                    
                    if (count > 0)
                    {
                        var blurColor = System.Drawing.Color.FromArgb(r / count, g / count, b / count);
                        _workingBitmap.SetPixel(j, i, blurColor);
                    }
                }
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
            
            // 색상 설정
            if (_currentBrush is SolidColorBrush solidBrush)
            {
                _activeTextBox.Foreground = solidBrush;
            }
            
            Canvas.SetLeft(_activeTextBox, position.X);
            Canvas.SetTop(_activeTextBox, position.Y);
            
            EditorCanvas.Children.Add(_activeTextBox);
            _activeTextBox.Focus();
            
            // Enter 키로 완료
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
                // TextBox를 TextBlock으로 변환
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
                
                SaveState(); // Undo를 위한 상태 저장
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
        
        private void SaveState()
        {
            // 현재 캔버스 상태를 저장
            var currentState = new List<UIElement>();
            foreach (UIElement element in EditorCanvas.Children)
            {
                currentState.Add(element);
            }
            _undoStack.Push(currentState);
            _redoStack.Clear();
        }
        
        
        
        private System.Drawing.Bitmap RenderCanvasToBitmap()
        {
            // WPF 캔버스를 렌더링
            var renderBitmap = new RenderTargetBitmap(
                (int)EditorCanvas.Width,
                (int)EditorCanvas.Height,
                96, 96,
                PixelFormats.Pbgra32);
            
            renderBitmap.Render(EditorCanvas);
            
            // RenderTargetBitmap을 System.Drawing.Bitmap으로 변환
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(renderBitmap));
            
            using (var memoryStream = new MemoryStream())
            {
                encoder.Save(memoryStream);
                memoryStream.Position = 0;
                
                var overlayBitmap = new System.Drawing.Bitmap(memoryStream);
                
                // 원본 이미지와 오버레이 합성
                using (var graphics = Graphics.FromImage(_workingBitmap))
                {
                    graphics.DrawImage(overlayBitmap, 0, 0);
                }
            }
            
            return (System.Drawing.Bitmap)_workingBitmap.Clone();
        }
        
        private void NotifyImageChanged()
        {
            try
            {
                // 현재 편집 상태를 비트맵으로 렌더링
                var updatedBitmap = GetCurrentBitmap();
                
                // 이벤트 발생
                ImageChanged?.Invoke(updatedBitmap);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"NotifyImageChanged error: {ex.Message}");
            }
        }
        
        private System.Drawing.Bitmap GetCurrentBitmap()
        {
            // 원본 이미지 복사
            var result = (System.Drawing.Bitmap)_originalBitmap.Clone();
            
            if (EditorCanvas.Children.Count == 0)
            {
                return result;
            }
            
            // 캔버스를 렌더링
            var renderBitmap = new RenderTargetBitmap(
                (int)EditorCanvas.Width,
                (int)EditorCanvas.Height,
                96, 96,
                PixelFormats.Pbgra32);
            
            renderBitmap.Render(EditorCanvas);
            
            // RenderTargetBitmap을 System.Drawing.Bitmap으로 변환
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(renderBitmap));
            
            using (var memoryStream = new MemoryStream())
            {
                encoder.Save(memoryStream);
                memoryStream.Position = 0;
                
                var overlayBitmap = new System.Drawing.Bitmap(memoryStream);
                
                // 원본 이미지와 오버레이 합성
                using (var graphics = Graphics.FromImage(result))
                {
                    graphics.DrawImage(overlayBitmap, 0, 0);
                }
            }
            
            return result;
        }
        
    }
}
