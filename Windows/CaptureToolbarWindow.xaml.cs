using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace ScreenshotDrag.Windows
{
    public partial class CaptureToolbarWindow : Window
    {
        private MainWindow? _mainWindow;
        private bool _isContinuousMode = false;
        private static double _savedLeft = -1; // 저장된 X 위치 (-1이면 기본값)
        private static double _savedTop = -1;  // 저장된 Y 위치 (-1이면 기본값)
        private MainWindow.CaptureMode _currentCaptureMode = MainWindow.CaptureMode.Area;

        public CaptureToolbarWindow()
        {
            InitializeComponent();
            
            this.Topmost = true;
            this.ShowInTaskbar = false;
            this.WindowStyle = WindowStyle.None;
            this.AllowsTransparency = true;
            this.Background = System.Windows.Media.Brushes.Transparent;
            this.Visibility = Visibility.Visible;
            this.IsEnabled = true;
            
            // Add keyboard event handler for Alt+D
            this.KeyDown += CaptureToolbarWindow_KeyDown;
            this.Focusable = true;
            
            this.Loaded += (s, e) => PositionToolbar();
            this.IsVisibleChanged += (s, e) => {
                if (this.IsVisible)
                {
                    PositionToolbar();
                }
            };
        }

        private void CaptureToolbarWindow_KeyDown(object sender, KeyEventArgs e)
        {
            // ESC로 툴바 닫기
            if (e.Key == Key.Escape)
            {
                System.Diagnostics.Debug.WriteLine("⌨️ ESC key pressed - closing toolbar!");
                if (_mainWindow != null)
                {
                    _mainWindow.HideCaptureToolbar();
                }
                this.Close();
                e.Handled = true;
                return;
            }
        }

        /// <summary>
        /// Triggers the next capture in continuous mode.
        /// Safely invokes the MainWindow's TriggerNextCapture method on the UI thread.
        /// </summary>
        private void TriggerNextCapture()
        {
            if (_mainWindow != null)
            {
                // MainWindow의 public 메서드를 직접 호출
                _mainWindow.Dispatcher.Invoke(() =>
                {
                    _mainWindow.TriggerNextCapture();
                });
            }
        }

        /// <summary>
        /// Sets the reference to the main window for communication.
        /// </summary>
        /// <param name="mainWindow">The main window instance</param>
        public void SetMainWindow(MainWindow mainWindow)
        {
            _mainWindow = mainWindow;
        }

        public void UpdateStatus(bool isContinuousMode)
        {
            _isContinuousMode = isContinuousMode;
            
            if (isContinuousMode)
            {
                // Continuous Capture mode - show next capture button
                NextCaptureButton.Visibility = Visibility.Visible;
            }
            else
            {
                // Single mode - hide next capture button
                NextCaptureButton.Visibility = Visibility.Collapsed;
            }
        }
        
        /// <summary>
        /// Updates the capture count display in the toolbar.
        /// Currently disabled per user request - no count display shown.
        /// </summary>
        public void UpdateCaptureCount()
        {
            // Count display functionality removed per user request
            // This method is kept for API compatibility
        }

        public void PositionToolbar()
        {
            var primaryScreen = System.Windows.Forms.Screen.PrimaryScreen;
            if (primaryScreen == null) return;
            var workingArea = primaryScreen.WorkingArea;
            
            // 툴바 크기를 먼저 설정 (XAML에서 정의된 크기 사용)
            this.Width = 600; // XAML에서 설정한 Width
            this.Height = 70; // 기본 높이
            
            // 실제 툴바 컨텐츠 크기 계산
            this.UpdateLayout(); // 레이아웃 업데이트
            this.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var desiredSize = this.DesiredSize;
            
            // 실제 크기가 계산되면 그것을 사용, 아니면 기본값 사용
            if (desiredSize.Width > 0 && desiredSize.Height > 0)
            {
                this.Width = desiredSize.Width;
                this.Height = desiredSize.Height;
            }
            
            // 저장된 위치가 있으면 사용, 없으면 기본 위치 (화면 상단 중앙)
            if (_savedLeft >= 0 && _savedTop >= 0)
            {
                // 저장된 위치 사용 (화면 경계 내에 있는지 확인)
                this.Left = Math.Max(workingArea.Left, Math.Min(_savedLeft, workingArea.Right - this.Width));
                this.Top = Math.Max(workingArea.Top, Math.Min(_savedTop, workingArea.Bottom - this.Height));
                System.Diagnostics.Debug.WriteLine($"📍 Toolbar positioned at saved location: ({this.Left}, {this.Top})");
            }
            else
            {
                // 기본 위치 (화면 상단 중앙) - 툴바의 중앙을 화면 중앙에 맞춤
                this.Left = workingArea.Left + (workingArea.Width / 2) - (this.Width / 2);
                this.Top = workingArea.Top + 20;
                System.Diagnostics.Debug.WriteLine($"📍 Toolbar positioned at default location: ({this.Left}, {this.Top}) - Size: {this.Width}x{this.Height}");
            }
            
            if (this.Top + this.Height > workingArea.Bottom)
            {
                this.Top = workingArea.Bottom - this.Height - 10;
            }
            
            if (this.Left < workingArea.Left)
            {
                this.Left = workingArea.Left + 10;
            }
            if (this.Left + this.Width > workingArea.Right)
            {
                this.Left = workingArea.Right - this.Width - 10;
            }
            
            this.WindowStartupLocation = WindowStartupLocation.Manual;
            this.Topmost = true;
            
            // Prevent flicker by setting opacity before showing
            this.Opacity = 1.0;
            this.Visibility = Visibility.Visible;
            
            this.Show();
            this.Activate();
            this.Focus();
            this.BringIntoView();
            this.WindowState = WindowState.Normal;
            
            SetWindowPos();
        }
        
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
        
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private static readonly uint SWP_NOMOVE = 0x0002;
        private static readonly uint SWP_NOSIZE = 0x0001;
        private static readonly uint SWP_SHOWWINDOW = 0x0040;
        
        private void SetWindowPos()
        {
            var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
        }

        private void NextCaptureButton_Click(object sender, MouseButtonEventArgs e)
        {
            System.Diagnostics.Debug.WriteLine("🖱️ Next Capture button clicked in toolbar!");
            
            // Add simple "click" feedback - lightweight and fast
            var button = sender as Border;
            if (button != null)
            {
                // Simple scale transform for quick feedback
                var scaleTransform = new ScaleTransform(1.0, 1.0);
                button.RenderTransform = scaleTransform;
                
                // Quick scale down and up for "click" feel
                var scaleDownAnimation = new DoubleAnimation
                {
                    To = 0.95,
                    Duration = TimeSpan.FromMilliseconds(50),
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                
                var scaleUpAnimation = new DoubleAnimation
                {
                    To = 1.0,
                    Duration = TimeSpan.FromMilliseconds(50),
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                
                // Set targets
                Storyboard.SetTarget(scaleDownAnimation, scaleTransform);
                Storyboard.SetTargetProperty(scaleDownAnimation, new PropertyPath("ScaleX"));
                Storyboard.SetTarget(scaleUpAnimation, scaleTransform);
                Storyboard.SetTargetProperty(scaleUpAnimation, new PropertyPath("ScaleX"));
                
                // Set timing
                scaleUpAnimation.BeginTime = TimeSpan.FromMilliseconds(50);
                
                // Create and start simple storyboard
                var storyboard = new Storyboard();
                storyboard.Children.Add(scaleDownAnimation);
                storyboard.Children.Add(scaleUpAnimation);
                storyboard.Begin();
            }
            
            TriggerNextCapture();
            e.Handled = true;
        }

        private void CloseButton_Click(object sender, MouseButtonEventArgs e)
        {
            if (_mainWindow != null)
            {
                _mainWindow.HideCaptureToolbar();
            }
            
            this.Close();
        }

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                // ESC 키를 누르면 멀티캡쳐 모드 종료
                if (_mainWindow != null)
                {
                    _mainWindow.HideCaptureToolbar();
                }
                
                this.Close();
                e.Handled = true;
            }
        }

        private void Window_MouseEnter(object sender, MouseEventArgs e)
        {
            this.Cursor = Cursors.Arrow;
            Mouse.OverrideCursor = Cursors.Arrow;
        }

        private void Window_MouseLeave(object sender, MouseEventArgs e)
        {
            Mouse.OverrideCursor = null;
        }

        private void Toolbar_MouseEnter(object sender, MouseEventArgs e)
        {
            // 툴바 영역에서는 커서 오버라이드 하지 않음 (XAML의 Cursor="Hand" 사용)
            Mouse.OverrideCursor = null;
        }

        private void Toolbar_MouseLeave(object sender, MouseEventArgs e)
        {
            // 툴바에서 벗어나도 커서 오버라이드 하지 않음
            Mouse.OverrideCursor = null;
        }

        private void Toolbar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            // 툴바 드래그 기능
            try
            {
                this.DragMove();
                
                // 드래그 후 위치 저장
                _savedLeft = this.Left;
                _savedTop = this.Top;
                
                System.Diagnostics.Debug.WriteLine($"🖱️ Toolbar dragged to new position: ({_savedLeft}, {_savedTop})");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to drag toolbar: {ex.Message}");
            }
        }

        private int _totalCaptureCount = 0;
        
        public void AddImagePreview(System.Drawing.Bitmap bitmap)
        {
            try
            {
                // Increment count FIRST (so first capture shows 1, second shows 2, etc.)
                _totalCaptureCount++;
                
                ImagePreviewPanel.Visibility = Visibility.Visible;
                
                // Convert bitmap to BitmapImage
                var bitmapImage = new System.Windows.Media.Imaging.BitmapImage();
                using (var ms = new System.IO.MemoryStream())
                {
                    bitmap.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                    ms.Position = 0;
                    bitmapImage.BeginInit();
                    bitmapImage.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                    bitmapImage.StreamSource = ms;
                    bitmapImage.EndInit();
                    bitmapImage.Freeze();
                }
                
                // Create image container with overlay number
                var imageBorder = new Border
                {
                    Width = 50,
                    Height = 40,
                    Margin = new Thickness(2),
                    CornerRadius = new CornerRadius(4),
                    BorderBrush = System.Windows.Media.Brushes.LightGray,
                    BorderThickness = new Thickness(1)
                };
                
                // Create grid to hold image and overlay number
                var grid = new Grid();
                
                var image = new System.Windows.Controls.Image
                {
                    Source = bitmapImage,
                    Stretch = System.Windows.Media.Stretch.UniformToFill
                };
                
                // Create overlay number background
                var numberBackground = new Border
                {
                    Background = new System.Windows.Media.SolidColorBrush(
                        System.Windows.Media.Color.FromArgb(200, 59, 130, 246)), // Semi-transparent blue
                    CornerRadius = new CornerRadius(8),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Padding = new Thickness(6, 3, 6, 3),
                    MinWidth = 20
                };
                
                // Create overlay number text (show count after incrementing)
                var numberText = new TextBlock
                {
                    Text = _totalCaptureCount.ToString(),
                    Foreground = System.Windows.Media.Brushes.White,
                    FontSize = 14,
                    FontWeight = FontWeights.Bold,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                
                numberBackground.Child = numberText;
                
                grid.Children.Add(image);
                grid.Children.Add(numberBackground);
                
                imageBorder.Child = grid;
                
                PreviewImagesContainer.Children.Insert(0, imageBorder);
                
                // Update the count display in toolbar
                UpdateCaptureCount();
                
                // Dynamically adjust toolbar size based on thumbnail count
                AdjustToolbarSize();
                
                PositionToolbar();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Error in AddImagePreview: {ex.Message}");
            }
        }
        
        public void ClearImagePreviews()
        {
            PreviewImagesContainer.Children.Clear();
            ImagePreviewPanel.Visibility = Visibility.Collapsed;
            _totalCaptureCount = 0;
            PositionToolbar();
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            base.OnClosing(e);
        }

        private void AdjustToolbarSize()
        {
            try
            {
                var thumbnailCount = PreviewImagesContainer.Children.Count;
                if (thumbnailCount == 0)
                {
                    // No thumbnails - use default size
                    this.Width = 450;
                    return;
                }

                // Calculate required width based on thumbnail count
                var thumbnailWidth = 60; // Each thumbnail width
                var thumbnailSpacing = 4; // Spacing between thumbnails
                var toolbarPadding = 20; // Toolbar padding
                var buttonsWidth = 200; // Width for buttons (Multi + Next Capture + Close)
                
                var thumbnailsWidth = (thumbnailCount * thumbnailWidth) + ((thumbnailCount - 1) * thumbnailSpacing);
                var totalWidth = Math.Max(450, buttonsWidth + thumbnailsWidth + toolbarPadding);
                
                // Limit maximum width to prevent toolbar from becoming too wide
                var maxWidth = SystemParameters.WorkArea.Width * 0.8; // Max 80% of screen width
                this.Width = Math.Min(totalWidth, maxWidth);
                
                System.Diagnostics.Debug.WriteLine($"🔧 Adjusted toolbar width: {this.Width}px for {thumbnailCount} thumbnails");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Error adjusting toolbar size: {ex.Message}");
            }
        }
        
        private void CaptureMode_Changed(object sender, RoutedEventArgs e)
        {
            if (AreaModeRadio?.IsChecked == true)
            {
                _currentCaptureMode = MainWindow.CaptureMode.Area;
                Console.WriteLine("🎯 Toolbar: 영역 모드 선택");
            }
            else if (FullModeRadio?.IsChecked == true)
            {
                _currentCaptureMode = MainWindow.CaptureMode.FullScreen;
                Console.WriteLine("🎯 Toolbar: 전체 화면 모드 선택");
            }
            else if (WindowModeRadio?.IsChecked == true)
            {
                _currentCaptureMode = MainWindow.CaptureMode.Window;
                Console.WriteLine("🎯 Toolbar: 창 모드 선택");
            }
        }
        
        public MainWindow.CaptureMode GetCurrentCaptureMode()
        {
            return _currentCaptureMode;
        }
        
        public void SetCaptureMode(MainWindow.CaptureMode mode)
        {
            _currentCaptureMode = mode;
            
            Dispatcher.Invoke(() =>
            {
                switch (mode)
                {
                    case MainWindow.CaptureMode.Area:
                        AreaModeRadio.IsChecked = true;
                        break;
                    case MainWindow.CaptureMode.FullScreen:
                        FullModeRadio.IsChecked = true;
                        break;
                    case MainWindow.CaptureMode.Window:
                        WindowModeRadio.IsChecked = true;
                        break;
                }
            });
        }
    }
}

