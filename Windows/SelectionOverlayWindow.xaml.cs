using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ScreenshotDrag.Utils;

namespace ScreenshotDrag.Windows
{
    public partial class SelectionOverlayWindow : Window
    {

        private bool _isSelecting;
        private System.Windows.Point _startPoint;
        private System.Windows.Point _endPoint;
        private System.Windows.Rect _selectionRect;
        private System.Drawing.Bitmap? _screenCapture;

        public event EventHandler<Bitmap>? CaptureCompleted;
        public event EventHandler? CaptureCancelled;
        public event EventHandler? FirstClickDetected;
        
        public bool IsContinuousMode { get; set; } = false;
        private bool _isFirstClick = true;
        private System.Windows.Rect _toolbarRect = System.Windows.Rect.Empty;

        public SelectionOverlayWindow()
        {
            InitializeComponent();
            this.Cursor = Cursors.Cross;
            
            // Set window properties first
            this.WindowStyle = WindowStyle.None;
            this.AllowsTransparency = true;
            this.Background = System.Windows.Media.Brushes.Transparent;
            this.Topmost = true;
            this.ShowInTaskbar = false;
            this.WindowState = WindowState.Normal;
            
            // 키보드 입력을 받을 수 있도록 설정
            this.Focusable = true;
            this.KeyDown += Window_KeyDown;
            
            // Loaded 이벤트에서 포커스 강제 설정
            this.Loaded += (s, e) => {
                this.Focus();
                this.Activate();
                System.Diagnostics.Debug.WriteLine("✅ SelectionOverlayWindow Loaded - Focus set");
            };
            
            // ContentRendered 이벤트에서도 포커스 강제 설정 (더 확실하게)
            this.ContentRendered += (s, e) => {
                this.Focus();
                Keyboard.Focus(this);
                System.Diagnostics.Debug.WriteLine("✅ SelectionOverlayWindow ContentRendered - Focus forced");
            };
            
            // Set window to cover all screens with proper multi-monitor support
            SetupMultiMonitorWindow();
            
            // Clear any previous frozen screen image
            FrozenScreenImage.Source = null;
            
            // Capture screen SYNCHRONOUSLY in constructor - no flicker!
            CaptureFullScreen();
            SetFrozenScreenBackground();
            
            this.Focus();
            this.Activate();
            
            System.Diagnostics.Debug.WriteLine("✅ SelectionOverlayWindow created - ESC key enabled");
        }

        public void SetToolbarBounds(System.Windows.Rect toolbarRect)
        {
            _toolbarRect = toolbarRect;
        }

        private void SetupMultiMonitorWindow()
        {
            // Cover all screens
            this.Left = SystemParameters.VirtualScreenLeft;
            this.Top = SystemParameters.VirtualScreenTop;
            this.Width = SystemParameters.VirtualScreenWidth;
            this.Height = SystemParameters.VirtualScreenHeight;
        }

        private void CaptureFullScreen()
        {
            try
            {
                var screenWidth = (int)SystemParameters.VirtualScreenWidth;
                var screenHeight = (int)SystemParameters.VirtualScreenHeight;
                
                _screenCapture = new System.Drawing.Bitmap(screenWidth, screenHeight);
                using (var graphics = System.Drawing.Graphics.FromImage(_screenCapture))
                {
                    graphics.CopyFromScreen(
                        (int)SystemParameters.VirtualScreenLeft,
                        (int)SystemParameters.VirtualScreenTop,
                        0, 0,
                        new System.Drawing.Size(screenWidth, screenHeight)
                    );
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to capture full screen: {ex.Message}");
            }
        }

        private void SetFrozenScreenBackground()
        {
            try
            {
                if (_screenCapture == null) return;
                
                var bitmapSource = BitmapHelper.ConvertToBitmapSource(_screenCapture);
                FrozenScreenImage.Source = bitmapSource;
                FrozenScreenImage.Margin = new Thickness(
                    SystemParameters.VirtualScreenLeft,
                    SystemParameters.VirtualScreenTop,
                    0, 0);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to set frozen screen background: {ex.Message}");
            }
        }

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            System.Diagnostics.Debug.WriteLine($"⌨️ Key pressed in SelectionOverlay: {e.Key}");
            
            if (e.Key == Key.Escape)
            {
                System.Diagnostics.Debug.WriteLine("🚫 ESC pressed - Cancelling capture");
                
                // ESC 키로 캡쳐 취소 (싱글/멀티 모두)
                // 연속 캡처 모드가 아니어도 취소 이벤트 발생
                CaptureCancelled?.Invoke(this, EventArgs.Empty);
                
                // 이벤트 처리 완료 표시
                e.Handled = true;
                
                // 창을 즉시 닫기
                this.Close();
            }
            else if (e.Key == Key.Enter)
            {
                System.Diagnostics.Debug.WriteLine("✅ Enter pressed - Confirming selection");
                ConfirmSelection();
            }
        }

        private void Overlay_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2 && IsContinuousMode)
            {
                CaptureCancelled?.Invoke(this, EventArgs.Empty);
                this.Close();
                return;
            }
            
            if (_isFirstClick)
            {
                _isFirstClick = false;
                FirstClickDetected?.Invoke(this, EventArgs.Empty);
            }
            
            _isSelecting = true;
            _startPoint = e.GetPosition(this);
            _endPoint = _startPoint;
            SelectionRectangle.Visibility = Visibility.Visible;
            SelectionPreviewImage.Visibility = Visibility.Collapsed;
        }

        private void Overlay_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            System.Diagnostics.Debug.WriteLine("🚫 Right click detected - Cancelling capture");
            
            // 우클릭 시 캡쳐 취소 (싱글/멀티 모두)
            // 연속 캡처 모드가 아니어도 취소 이벤트 발생
            CaptureCancelled?.Invoke(this, EventArgs.Empty);
            
            e.Handled = true;
            this.Close();
        }

        private void Overlay_MouseMove(object sender, MouseEventArgs e)
        {
            var mousePos = e.GetPosition(this);
            if (!_toolbarRect.IsEmpty && _toolbarRect.Contains(mousePos))
            {
                this.Cursor = Cursors.Arrow;
            }
            else
            {
                this.Cursor = Cursors.Cross;
            }
            
            if (e.LeftButton != MouseButtonState.Pressed || !_isSelecting)
            {
                return;
            }
            
            _endPoint = e.GetPosition(this);
            
            var left = Math.Min(_startPoint.X, _endPoint.X);
            var top = Math.Min(_startPoint.Y, _endPoint.Y);
            var width = Math.Abs(_endPoint.X - _startPoint.X);
            var height = Math.Abs(_endPoint.Y - _startPoint.Y);
            
            Canvas.SetLeft(SelectionRectangle, left);
            Canvas.SetTop(SelectionRectangle, top);
            SelectionRectangle.Width = width;
            SelectionRectangle.Height = height;
            
            UpdateSelectionPreview(left, top, width, height);
            _selectionRect = new System.Windows.Rect(left, top, width, height);
        }

        private void UpdateSelectionPreview(double left, double top, double width, double height)
        {
            try
            {
                if (_screenCapture == null || width < 10 || height < 10) 
                {
                    SelectionPreviewImage.Visibility = Visibility.Collapsed;
                    return;
                }
                
                int cropX = Math.Max(0, (int)left);
                int cropY = Math.Max(0, (int)top);
                int cropWidth = Math.Min((int)width, _screenCapture.Width - cropX);
                int cropHeight = Math.Min((int)height, _screenCapture.Height - cropY);
                
                if (cropWidth <= 0 || cropHeight <= 0) 
                {
                    SelectionPreviewImage.Visibility = Visibility.Collapsed;
                    return;
                }
                
                var cropRect = new System.Drawing.Rectangle(cropX, cropY, cropWidth, cropHeight);
                using (var croppedBitmap = _screenCapture.Clone(cropRect, _screenCapture.PixelFormat))
                {
                    var bitmapSource = BitmapHelper.ConvertToBitmapSource(croppedBitmap);
                    SelectionPreviewImage.Source = bitmapSource;
                    Canvas.SetLeft(SelectionPreviewImage, left);
                    Canvas.SetTop(SelectionPreviewImage, top);
                    SelectionPreviewImage.Width = width;
                    SelectionPreviewImage.Height = height;
                    SelectionPreviewImage.Visibility = Visibility.Visible;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ UpdateSelectionPreview error: {ex.Message}");
                SelectionPreviewImage.Visibility = Visibility.Collapsed;
            }
        }

        private void Overlay_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isSelecting) return;
            
            _endPoint = e.GetPosition(this);
            var left = Math.Min(_startPoint.X, _endPoint.X);
            var top = Math.Min(_startPoint.Y, _endPoint.Y);
            var width = Math.Abs(_endPoint.X - _startPoint.X);
            var height = Math.Abs(_endPoint.Y - _startPoint.Y);
            
            _selectionRect = new System.Windows.Rect(left, top, width, height);
            _isSelecting = false;
            
            if (width > 10 && height > 10)
            {
                var fadeOut = new System.Windows.Media.Animation.DoubleAnimation
                {
                    To = 0,
                    Duration = TimeSpan.FromMilliseconds(100)
                };
                
                fadeOut.Completed += (s, args) =>
                {
                    ConfirmSelection();
                };
                
                this.BeginAnimation(OpacityProperty, fadeOut);
            }
            else
            {
                if (IsContinuousMode)
                {
                    CaptureCancelled?.Invoke(this, EventArgs.Empty);
                }
                this.Close();
            }
        }

        private void ConfirmSelection()
        {
            try
            {
                SelectionRectangle.Visibility = Visibility.Collapsed;
                SelectionPreviewImage.Visibility = Visibility.Collapsed;
                
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    try
                    {
                        var screenX = (int)(_selectionRect.Left + this.Left);
                        var screenY = (int)(_selectionRect.Top + this.Top);
                        var width = (int)_selectionRect.Width;
                        var height = (int)_selectionRect.Height;

                        if (width > 0 && height > 0)
                        {
                            // Use Format24bppRgb for better quality and smaller file size
                            var originalBitmap = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
                            using (var graphics = Graphics.FromImage(originalBitmap))
                            {
                                // Set high quality rendering
                                graphics.CompositingQuality = System.Drawing.Drawing2D.CompositingQuality.HighQuality;
                                graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                                graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
                                graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                                
                                // Capture with CopyPixelOperation for exact pixel copy
                                graphics.CopyFromScreen(screenX, screenY, 0, 0, new System.Drawing.Size(width, height), System.Drawing.CopyPixelOperation.SourceCopy);
                            }
                            
                            CaptureCompleted?.Invoke(this, originalBitmap);
                        }
                    }
                    catch (Exception ex)
                    {
                        System.Windows.MessageBox.Show($"Capture failed: {ex.Message}", "Error", 
                            System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
                    }
                    finally
                    {
                        this.Close();
                    }
                }), System.Windows.Threading.DispatcherPriority.Render);
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show($"Capture failed: {ex.Message}", "Error", 
                    System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            }
            finally
            {
                this.Close();
            }
        }


        protected override void OnClosed(EventArgs e)
        {
            try
            {
                if (FrozenScreenImage != null)
                {
                    FrozenScreenImage.Source = null;
                }
                
                _screenCapture?.Dispose();
                _screenCapture = null;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to dispose resources in OnClosed: {ex.Message}");
            }
            
            base.OnClosed(e);
        }

    }
}
