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
                // Continuous Capture mode - show next capture and done buttons
                NextCaptureButton.Visibility = Visibility.Visible;
                DoneButton.Visibility = Visibility.Visible;
                // Update capture count when entering multi-capture mode
                UpdateCaptureCount();
            }
            else
            {
                // Single mode - hide next capture and done buttons
                NextCaptureButton.Visibility = Visibility.Collapsed;
                DoneButton.Visibility = Visibility.Collapsed;
            }
        }
        
        /// <summary>
        /// Updates the capture count display in the toolbar.
        /// Shows current capture count / max limit below the Next Capture button.
        /// </summary>
        public void UpdateCaptureCount()
        {
            try
            {
                if (CaptureCountText == null) return;
                
                // Get current capture count from MainWindow
                int currentCount = 0;
                int maxCount = 8; // Default
                
                if (_mainWindow != null)
                {
                    // Get current count from MainWindow's thumbnail list
                    _mainWindow.Dispatcher.Invoke(() =>
                    {
                        try
                        {
                            // Use reflection or public method to get count
                            var thumbnailBordersField = _mainWindow.GetType().GetField("_thumbnailBorders", 
                                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                            if (thumbnailBordersField != null)
                            {
                                var thumbnailBorders = thumbnailBordersField.GetValue(_mainWindow) as System.Collections.ICollection;
                                if (thumbnailBorders != null)
                                {
                                    currentCount = thumbnailBorders.Count;
                                }
                            }
                            
                            // Get max count from LicenseManager
                            var licenseType = ScreenshotDrag.Utils.LicenseManager.GetLicenseType();
                            if (licenseType == ScreenshotDrag.Utils.LicenseType.Free)
                            {
                                maxCount = ScreenshotDrag.Utils.LicenseManager.GetMaxThumbnails(); // 8
                            }
                            else if (licenseType == ScreenshotDrag.Utils.LicenseType.Pro)
                            {
                                maxCount = ScreenshotDrag.Utils.LicenseManager.GetProMaxThumbnails(); // 10-150
                            }
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"⚠️ Error getting capture count: {ex.Message}");
                        }
                    });
                }
                else
                {
                    // No main window reference - count will remain 0
                    currentCount = 0;
                }
                
                // Update text
                CaptureCountText.Text = $"({currentCount}/{maxCount})";
                
                System.Diagnostics.Debug.WriteLine($"📊 Updated capture count display: {currentCount}/{maxCount}");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Error updating capture count: {ex.Message}");
            }
        }

        public void PositionToolbar()
        {
            var primaryScreen = System.Windows.Forms.Screen.PrimaryScreen;
            if (primaryScreen == null) return;
            var workingArea = primaryScreen.WorkingArea;
            
            // 툴바 크기를 먼저 설정 (XAML에서 정의된 크기 사용)
            this.Width = 750; // XAML에서 설정한 Width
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
            
            // Add click animation feedback
            var button = sender as Border;
            if (button != null)
            {
                // Create scale transform for animation
                var scaleTransform = new ScaleTransform(1.0, 1.0);
                button.RenderTransformOrigin = new System.Windows.Point(0.5, 0.5);
                button.RenderTransform = scaleTransform;
                
                // Scale down animation
                var scaleDownX = new DoubleAnimation
                {
                    To = 0.92,
                    Duration = TimeSpan.FromMilliseconds(100),
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                
                var scaleDownY = new DoubleAnimation
                {
                    To = 0.92,
                    Duration = TimeSpan.FromMilliseconds(100),
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                
                // Scale up animation
                var scaleUpX = new DoubleAnimation
                {
                    To = 1.0,
                    Duration = TimeSpan.FromMilliseconds(100),
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                
                var scaleUpY = new DoubleAnimation
                {
                    To = 1.0,
                    Duration = TimeSpan.FromMilliseconds(100),
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                
                // Set targets
                Storyboard.SetTarget(scaleDownX, scaleTransform);
                Storyboard.SetTargetProperty(scaleDownX, new PropertyPath("ScaleX"));
                Storyboard.SetTarget(scaleDownY, scaleTransform);
                Storyboard.SetTargetProperty(scaleDownY, new PropertyPath("ScaleY"));
                Storyboard.SetTarget(scaleUpX, scaleTransform);
                Storyboard.SetTargetProperty(scaleUpX, new PropertyPath("ScaleX"));
                Storyboard.SetTarget(scaleUpY, scaleTransform);
                Storyboard.SetTargetProperty(scaleUpY, new PropertyPath("ScaleY"));
                
                // Set timing
                scaleUpX.BeginTime = TimeSpan.FromMilliseconds(100);
                scaleUpY.BeginTime = TimeSpan.FromMilliseconds(100);
                
                // Create and start storyboard
                var storyboard = new Storyboard();
                storyboard.Children.Add(scaleDownX);
                storyboard.Children.Add(scaleDownY);
                storyboard.Children.Add(scaleUpX);
                storyboard.Children.Add(scaleUpY);
                storyboard.Begin();
            }
            
            TriggerNextCapture();
            e.Handled = true;
        }

        private void DoneButton_Click(object sender, MouseButtonEventArgs e)
        {
            System.Diagnostics.Debug.WriteLine("✓ Done button clicked - saving all thumbnails and exiting multi-capture mode");
            
            // Add click animation feedback
            var button = sender as Border;
            if (button != null)
            {
                // Create scale transform for animation
                var scaleTransform = new ScaleTransform(1.0, 1.0);
                button.RenderTransformOrigin = new System.Windows.Point(0.5, 0.5);
                button.RenderTransform = scaleTransform;
                
                // Scale down animation
                var scaleDownX = new DoubleAnimation
                {
                    To = 0.92,
                    Duration = TimeSpan.FromMilliseconds(100),
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                
                var scaleDownY = new DoubleAnimation
                {
                    To = 0.92,
                    Duration = TimeSpan.FromMilliseconds(100),
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                
                // Scale up animation
                var scaleUpX = new DoubleAnimation
                {
                    To = 1.0,
                    Duration = TimeSpan.FromMilliseconds(100),
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                
                var scaleUpY = new DoubleAnimation
                {
                    To = 1.0,
                    Duration = TimeSpan.FromMilliseconds(100),
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                
                // Set targets
                Storyboard.SetTarget(scaleDownX, scaleTransform);
                Storyboard.SetTargetProperty(scaleDownX, new PropertyPath("ScaleX"));
                Storyboard.SetTarget(scaleDownY, scaleTransform);
                Storyboard.SetTargetProperty(scaleDownY, new PropertyPath("ScaleY"));
                Storyboard.SetTarget(scaleUpX, scaleTransform);
                Storyboard.SetTargetProperty(scaleUpX, new PropertyPath("ScaleX"));
                Storyboard.SetTarget(scaleUpY, scaleTransform);
                Storyboard.SetTargetProperty(scaleUpY, new PropertyPath("ScaleY"));
                
                // Set timing
                scaleUpX.BeginTime = TimeSpan.FromMilliseconds(100);
                scaleUpY.BeginTime = TimeSpan.FromMilliseconds(100);
                
                // Create and start storyboard
                var storyboard = new Storyboard();
                storyboard.Children.Add(scaleDownX);
                storyboard.Children.Add(scaleDownY);
                storyboard.Children.Add(scaleUpX);
                storyboard.Children.Add(scaleUpY);
                storyboard.Begin();
            }
            
            if (_mainWindow != null)
            {
                // Done 버튼 클릭 시: 모든 썸네일 저장 후 멀티캡쳐 모드 종료
                _mainWindow.FinishMultiCaptureMode();
            }
            
            this.Close();
            e.Handled = true;
        }

        private void CloseButton_Click(object sender, MouseButtonEventArgs e)
        {
            System.Diagnostics.Debug.WriteLine("✕ Close button clicked - canceling multi-capture mode");
            
            // Add click animation feedback
            var button = sender as Border;
            if (button != null)
            {
                // Create scale transform for animation
                var scaleTransform = new ScaleTransform(1.0, 1.0);
                button.RenderTransformOrigin = new System.Windows.Point(0.5, 0.5);
                button.RenderTransform = scaleTransform;
                
                // Scale down animation
                var scaleDownX = new DoubleAnimation
                {
                    To = 0.90,
                    Duration = TimeSpan.FromMilliseconds(80),
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                
                var scaleDownY = new DoubleAnimation
                {
                    To = 0.90,
                    Duration = TimeSpan.FromMilliseconds(80),
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                
                // Scale up animation
                var scaleUpX = new DoubleAnimation
                {
                    To = 1.0,
                    Duration = TimeSpan.FromMilliseconds(80),
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                
                var scaleUpY = new DoubleAnimation
                {
                    To = 1.0,
                    Duration = TimeSpan.FromMilliseconds(80),
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                
                // Set targets
                Storyboard.SetTarget(scaleDownX, scaleTransform);
                Storyboard.SetTargetProperty(scaleDownX, new PropertyPath("ScaleX"));
                Storyboard.SetTarget(scaleDownY, scaleTransform);
                Storyboard.SetTargetProperty(scaleDownY, new PropertyPath("ScaleY"));
                Storyboard.SetTarget(scaleUpX, scaleTransform);
                Storyboard.SetTargetProperty(scaleUpX, new PropertyPath("ScaleX"));
                Storyboard.SetTarget(scaleUpY, scaleTransform);
                Storyboard.SetTargetProperty(scaleUpY, new PropertyPath("ScaleY"));
                
                // Set timing
                scaleUpX.BeginTime = TimeSpan.FromMilliseconds(80);
                scaleUpY.BeginTime = TimeSpan.FromMilliseconds(80);
                
                // Create and start storyboard
                var storyboard = new Storyboard();
                storyboard.Children.Add(scaleDownX);
                storyboard.Children.Add(scaleDownY);
                storyboard.Children.Add(scaleUpX);
                storyboard.Children.Add(scaleUpY);
                storyboard.Begin();
            }
            
            if (_mainWindow != null)
            {
                // X 버튼 클릭 시: 멀티캡쳐 모드 취소 (썸네일 저장 안 함)
                _mainWindow.CancelMultiCaptureMode();
            }
            
            this.Close();
            e.Handled = true;
        }

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                // ESC 키를 누르면 멀티캡쳐 모드 취소
                System.Diagnostics.Debug.WriteLine("⌨️ ESC key pressed - canceling multi-capture mode");
                if (_mainWindow != null)
                {
                    _mainWindow.CancelMultiCaptureMode();
                }
                
                this.Close();
                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                // Enter 키를 누르면 Done 버튼과 동일한 동작
                System.Diagnostics.Debug.WriteLine("⌨️ Enter key pressed - finishing multi-capture mode");
                if (_mainWindow != null)
                {
                    // Done 버튼 클릭 시: 모든 썸네일 저장 후 멀티캡쳐 모드 종료
                    _mainWindow.FinishMultiCaptureMode();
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

        // Thumbnail preview functionality removed - using counter display instead
        // public void AddImagePreview(System.Drawing.Bitmap bitmap) { ... }
        
        public void ClearImagePreviews()
        {
            // Thumbnail preview removed - only update counter
            UpdateCaptureCount(); // Update count display after clearing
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
                // Thumbnail preview removed - use fixed width
                this.Width = 750;
                System.Diagnostics.Debug.WriteLine($"🔧 Toolbar width set to default: {this.Width}px");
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

