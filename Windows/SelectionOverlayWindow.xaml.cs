using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace ScreenshotDrag.Windows
{
    public partial class SelectionOverlayWindow : Window
    {
        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        private bool _isSelecting;
        private System.Windows.Point _startPoint;
        private System.Windows.Point _endPoint;
        private System.Windows.Rect _selectionRect;
        private System.Drawing.Bitmap _screenCapture;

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
            
            // Capture the entire screen for frozen background
            CaptureFullScreen();
            SetFrozenScreenBackground();
            
            // Focus the window but don't steal focus from main window
            this.Focus();
            this.Activate();
        }

        public void SetToolbarBounds(System.Windows.Rect toolbarRect)
        {
            _toolbarRect = toolbarRect;
            System.Diagnostics.Debug.WriteLine($"🎯 Toolbar bounds set: {toolbarRect}");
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
                // Capture the entire virtual screen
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
                
                System.Diagnostics.Debug.WriteLine($"📸 Full screen captured: {screenWidth}x{screenHeight}");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ Failed to capture full screen: {ex.Message}");
            }
        }

        private void SetFrozenScreenBackground()
        {
            try
            {
                if (_screenCapture == null) return;
                
                // Convert captured bitmap to BitmapSource for WPF
                var hBitmap = _screenCapture.GetHbitmap();
                try
                {
                    var bitmapSource = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(
                        hBitmap, IntPtr.Zero, System.Windows.Int32Rect.Empty,
                        System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
                    
                    // Set as frozen screen background
                    FrozenScreenImage.Source = bitmapSource;
                    
                    // Position the frozen screen image to match virtual screen coordinates
                    FrozenScreenImage.Margin = new Thickness(
                        SystemParameters.VirtualScreenLeft,
                        SystemParameters.VirtualScreenTop,
                        0, 0);
                    
                    System.Diagnostics.Debug.WriteLine($"❄️ Frozen screen set: {SystemParameters.VirtualScreenLeft},{SystemParameters.VirtualScreenTop}");
                }
                finally
                {
                    DeleteObject(hBitmap);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ Failed to set frozen screen: {ex.Message}");
            }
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

        private void Overlay_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            // 더블클릭 감지 (연속 캡처 모드에서 취소)
            if (e.ClickCount == 2 && IsContinuousMode)
            {
                System.Diagnostics.Debug.WriteLine("🔄 Double-click detected in continuous mode - cancelling");
                CaptureCancelled?.Invoke(this, EventArgs.Empty);
                this.Close();
                return;
            }
            
            // Notify first click to hide toolbar
            if (_isFirstClick)
            {
                _isFirstClick = false;
                FirstClickDetected?.Invoke(this, EventArgs.Empty);
                System.Diagnostics.Debug.WriteLine("👆 First click detected - toolbar should hide now");
            }
            
            _isSelecting = true;
            _startPoint = e.GetPosition(this);
            _endPoint = _startPoint;
            SelectionRectangle.Visibility = Visibility.Visible;
            SelectionPreviewImage.Visibility = Visibility.Collapsed; // Hide preview initially
            
            System.Diagnostics.Debug.WriteLine($"🖱️ Mouse Down at: ({_startPoint.X:F0}, {_startPoint.Y:F0})");
        }

        private void Overlay_MouseMove(object sender, MouseEventArgs e)
        {
            // Check if mouse is over toolbar area and change cursor accordingly
            var mousePos = e.GetPosition(this);
            if (!_toolbarRect.IsEmpty && _toolbarRect.Contains(mousePos))
            {
                this.Cursor = Cursors.Arrow;
            }
            else
            {
                this.Cursor = Cursors.Cross;
            }
            
            // Only update if left button is pressed
            if (e.LeftButton != MouseButtonState.Pressed || !_isSelecting)
            {
                return;
            }
            
            _endPoint = e.GetPosition(this);
            
            // Calculate selection rectangle
            var left = Math.Min(_startPoint.X, _endPoint.X);
            var top = Math.Min(_startPoint.Y, _endPoint.Y);
            var width = Math.Abs(_endPoint.X - _startPoint.X);
            var height = Math.Abs(_endPoint.Y - _startPoint.Y);
            
            // Update selection rectangle
            Canvas.SetLeft(SelectionRectangle, left);
            Canvas.SetTop(SelectionRectangle, top);
            SelectionRectangle.Width = width;
            SelectionRectangle.Height = height;
            
            // Update selection area with original screen preview
            UpdateSelectionPreview(left, top, width, height);
            
            // Store selection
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
                
                // Calculate the crop area on the captured bitmap
                var cropX = (int)left;
                var cropY = (int)top;
                var cropWidth = Math.Min((int)width, _screenCapture.Width - cropX);
                var cropHeight = Math.Min((int)height, _screenCapture.Height - cropY);
                
                if (cropWidth <= 0 || cropHeight <= 0) 
                {
                    SelectionPreviewImage.Visibility = Visibility.Collapsed;
                    return;
                }
                
                // Create a cropped bitmap
                var cropRect = new System.Drawing.Rectangle(cropX, cropY, cropWidth, cropHeight);
                using (var croppedBitmap = _screenCapture.Clone(cropRect, _screenCapture.PixelFormat))
                {
                    // Convert to BitmapSource for WPF
                    var hBitmap = croppedBitmap.GetHbitmap();
                    try
                    {
                        var bitmapSource = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(
                            hBitmap, IntPtr.Zero, System.Windows.Int32Rect.Empty,
                            System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
                        
                        // Update the preview image
                        SelectionPreviewImage.Source = bitmapSource;
                        Canvas.SetLeft(SelectionPreviewImage, left);
                        Canvas.SetTop(SelectionPreviewImage, top);
                        SelectionPreviewImage.Width = width;
                        SelectionPreviewImage.Height = height;
                        SelectionPreviewImage.Visibility = Visibility.Visible;
                    }
                    finally
                    {
                        DeleteObject(hBitmap);
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ Failed to update selection preview: {ex.Message}");
                SelectionPreviewImage.Visibility = Visibility.Collapsed;
            }
        }

        private void Overlay_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isSelecting) return;
            
            // Get final position and calculate immediately
            _endPoint = e.GetPosition(this);
            var left = Math.Min(_startPoint.X, _endPoint.X);
            var top = Math.Min(_startPoint.Y, _endPoint.Y);
            var width = Math.Abs(_endPoint.X - _startPoint.X);
            var height = Math.Abs(_endPoint.Y - _startPoint.Y);
            
            // Store selection
            _selectionRect = new System.Windows.Rect(left, top, width, height);
            _isSelecting = false;
            
            System.Diagnostics.Debug.WriteLine($"📐 Final: {width:F0}x{height:F0}");
            
            // Validate and capture
            if (width > 10 && height > 10)
            {
                // Quick fade out for seamless transition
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
                // 작은 영역 선택시 연속 캡처 모드도 취소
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
                // Hide selection rectangle before capture to avoid border in final image
                SelectionRectangle.Visibility = Visibility.Collapsed;
                SelectionPreviewImage.Visibility = Visibility.Collapsed;
                
                // Use Dispatcher to ensure UI rendering is completely finished before capture
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    try
                    {
                        // Calculate screen coordinates
                        var screenX = (int)(_selectionRect.Left + this.Left);
                        var screenY = (int)(_selectionRect.Top + this.Top);
                        var width = (int)_selectionRect.Width;
                        var height = (int)_selectionRect.Height;
                        
                        System.Diagnostics.Debug.WriteLine($"📸 Capturing: {width}x{height} at ({screenX}, {screenY})");

                        if (width > 0 && height > 0)
                        {
                            // Direct screen capture
                            var originalBitmap = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                            using (var graphics = Graphics.FromImage(originalBitmap))
                            {
                                graphics.CopyFromScreen(screenX, screenY, 0, 0, new System.Drawing.Size(width, height));
                            }
                            
                            System.Diagnostics.Debug.WriteLine($"✅ Original captured: {originalBitmap.Width}x{originalBitmap.Height}");
                            
                            // Temporarily disable resize to test basic capture
                            // var resizedBitmap = ResizeToStandardResolution(originalBitmap);
                            // originalBitmap.Dispose();
                            // CaptureCompleted?.Invoke(this, resizedBitmap);
                            
                            // Use original bitmap directly for now
                            CaptureCompleted?.Invoke(this, originalBitmap);
                        }
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"❌ Capture failed in dispatcher: {ex.Message}");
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
                System.Diagnostics.Debug.WriteLine($"❌ Capture failed: {ex.Message}");
                System.Windows.MessageBox.Show($"Capture failed: {ex.Message}", "Error", 
                    System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            }
            finally
            {
                this.Close();
            }
        }

        private Bitmap ResizeToStandardResolution(Bitmap originalBitmap)
        {
            try
            {
                // Validate input bitmap
                if (originalBitmap == null || originalBitmap.Width <= 0 || originalBitmap.Height <= 0)
                {
                    System.Diagnostics.Debug.WriteLine("❌ Invalid original bitmap");
                    return originalBitmap;
                }

                // Get resolution setting from SettingsWindow
                var resolutionSetting = SettingsWindow.StandardResolution;
                
                // If "original" is selected, don't resize
                if (resolutionSetting == "original")
                {
                    return originalBitmap;
                }
                
                // Parse resolution (e.g., "1920x1080")
                var parts = resolutionSetting.Split('x');
                if (parts.Length != 2 || 
                    !int.TryParse(parts[0], out int standardWidth) || 
                    !int.TryParse(parts[1], out int standardHeight) ||
                    standardWidth <= 0 || standardHeight <= 0)
                {
                    // Fallback to default if parsing fails
                    standardWidth = 1920;
                    standardHeight = 1080;
                }
                
                // If already at standard resolution or smaller, return original
                if (originalBitmap.Width <= standardWidth && originalBitmap.Height <= standardHeight)
                {
                    return originalBitmap;
                }
                
                // Calculate scaling factor to fit within standard resolution while maintaining aspect ratio
                double scaleX = (double)standardWidth / originalBitmap.Width;
                double scaleY = (double)standardHeight / originalBitmap.Height;
                double scale = Math.Min(scaleX, scaleY);
                
                int newWidth = Math.Max(1, (int)(originalBitmap.Width * scale));
                int newHeight = Math.Max(1, (int)(originalBitmap.Height * scale));
                
                System.Diagnostics.Debug.WriteLine($"🔄 Resizing from {originalBitmap.Width}x{originalBitmap.Height} to {newWidth}x{newHeight}");
                
                // Create resized bitmap with high quality interpolation
                var resizedBitmap = new Bitmap(newWidth, newHeight, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using (var graphics = Graphics.FromImage(resizedBitmap))
                {
                    graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
                    graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                    graphics.CompositingQuality = System.Drawing.Drawing2D.CompositingQuality.HighQuality;
                    
                    graphics.DrawImage(originalBitmap, 0, 0, newWidth, newHeight);
                }
                
                return resizedBitmap;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ Resize failed: {ex.Message}");
                // Return original if resize fails
                return originalBitmap;
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            // Clean up resources
            _screenCapture?.Dispose();
            base.OnClosed(e);
        }

    }
}
