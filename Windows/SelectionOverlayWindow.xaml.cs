using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ScreenshotDrag.Utils;

namespace ScreenshotDrag.Windows
{
    public partial class SelectionOverlayWindow : Window
    {
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(POINT Point);

        [DllImport("user32.dll")]
        private static extern bool SendMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        private const uint WM_MOUSEWHEEL = 0x020A;
        private const uint WM_VSCROLL = 0x0115;
        private const uint SB_LINEDOWN = 1;
        private const uint SB_LINEUP = 0;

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
            
            // Set window to cover all screens with proper multi-monitor support
            SetupMultiMonitorWindow();
            
            // Clear any previous frozen screen image
            FrozenScreenImage.Source = null;
            
            // Capture screen SYNCHRONOUSLY in constructor - no flicker!
            CaptureFullScreen();
            SetFrozenScreenBackground();
            
            this.Focus();
            this.Activate();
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
            catch { }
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
            catch { }
        }

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                // 연속 캡처 모드인 경우 취소 이벤트 발생
                if (IsContinuousMode)
                {
                    CaptureCancelled?.Invoke(this, EventArgs.Empty);
                }
                this.Close();
            }
            else if (e.Key == Key.Enter)
            {
                ConfirmSelection();
            }
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            base.OnMouseWheel(e);

            // 멀티 캡처 모드에서만 스크롤 허용
            if (!IsContinuousMode)
                return;

            try
            {
                // 마우스 위치 가져오기
                var mousePos = PointToScreen(Mouse.GetPosition(this));
                var point = new POINT { X = (int)mousePos.X, Y = (int)mousePos.Y };

                // 마우스 위치의 윈도우 찾기
                IntPtr hWnd = WindowFromPoint(point);
                
                if (hWnd == IntPtr.Zero)
                    return;

                // 휠 델타 값 (양수: 위로, 음수: 아래로)
                int delta = e.Delta;
                
                // WPARAM 생성: 상위 워드에 델타, 하위 워드에 키 상태
                IntPtr wParam = (IntPtr)((delta << 16) | 0);
                
                // LPARAM 생성: 마우스 위치
                IntPtr lParam = (IntPtr)((point.Y << 16) | (point.X & 0xFFFF));

                // 휠 메시지 전송
                SendMessage(hWnd, WM_MOUSEWHEEL, wParam, lParam);

                System.Diagnostics.Debug.WriteLine($"🖱️ Scroll: Delta={delta}, Window={hWnd}");

                // 스크롤 후 화면 다시 캡처
                System.Threading.Tasks.Task.Delay(100).ContinueWith(_ =>
                {
                    Dispatcher.Invoke(() =>
                    {
                        try
                        {
                            // 화면 다시 캡처
                            _screenCapture?.Dispose();
                            CaptureFullScreen();
                            SetFrozenScreenBackground();
                            System.Diagnostics.Debug.WriteLine("✅ Screen recaptured after scroll");
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"❌ Error recapturing screen: {ex.Message}");
                        }
                    });
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ Scroll error: {ex.Message}");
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
                
                var cropX = (int)left;
                var cropY = (int)top;
                var cropWidth = Math.Min((int)width, _screenCapture.Width - cropX);
                var cropHeight = Math.Min((int)height, _screenCapture.Height - cropY);
                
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
            catch
            {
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
                // 멀티 캡처 모드에서는 페이드 아웃 없이 바로 캡처
                if (IsContinuousMode)
                {
                    ConfirmSelection();
                }
                else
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
                            var originalBitmap = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                            using (var graphics = Graphics.FromImage(originalBitmap))
                            {
                                graphics.CopyFromScreen(screenX, screenY, 0, 0, new System.Drawing.Size(width, height));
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
                        // 항상 창 닫기 (멀티 캡처 모드에서도)
                        this.Close();
                        System.Diagnostics.Debug.WriteLine("✅ Overlay closed, waiting for scroll...");
                    }
                }), System.Windows.Threading.DispatcherPriority.Render);
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show($"Capture failed: {ex.Message}", "Error", 
                    System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
                
                // 에러 발생 시에도 멀티 캡처 모드가 아닐 때만 창 닫기
                if (!IsContinuousMode)
                {
                    this.Close();
                }
            }
        }

        private Bitmap ResizeToStandardResolution(Bitmap originalBitmap)
        {
            try
            {
                if (originalBitmap == null || originalBitmap.Width <= 0 || originalBitmap.Height <= 0)
                {
                    return originalBitmap ?? new System.Drawing.Bitmap(1, 1);
                }

                var resolutionSetting = SettingsWindow.StandardResolution;
                
                if (resolutionSetting == "original")
                {
                    return originalBitmap;
                }
                
                var parts = resolutionSetting.Split('x');
                if (parts.Length != 2 || 
                    !int.TryParse(parts[0], out int standardWidth) || 
                    !int.TryParse(parts[1], out int standardHeight) ||
                    standardWidth <= 0 || standardHeight <= 0)
                {
                    standardWidth = 1920;
                    standardHeight = 1080;
                }
                
                if (originalBitmap.Width <= standardWidth && originalBitmap.Height <= standardHeight)
                {
                    return originalBitmap;
                }
                
                double scaleX = (double)standardWidth / originalBitmap.Width;
                double scaleY = (double)standardHeight / originalBitmap.Height;
                double scale = Math.Min(scaleX, scaleY);
                
                int newWidth = Math.Max(1, (int)(originalBitmap.Width * scale));
                int newHeight = Math.Max(1, (int)(originalBitmap.Height * scale));
                
                var resizedBitmap = new Bitmap(newWidth, newHeight, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using (var graphics = Graphics.FromImage(resizedBitmap))
                {
                    BitmapHelper.SetHighQualityGraphics(graphics);
                    graphics.DrawImage(originalBitmap, 0, 0, newWidth, newHeight);
                }
                
                return resizedBitmap;
            }
            catch
            {
                return originalBitmap;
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
            catch { }
            
            base.OnClosed(e);
        }

    }
}
