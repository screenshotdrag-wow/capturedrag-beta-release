using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;

namespace ScreenshotDrag.Windows
{
    public partial class CaptureToolbarWindow : Window
    {
        private MainWindow? _mainWindow;
        private bool _isContinuousMode = false;

        public CaptureToolbarWindow()
        {
            InitializeComponent();
            
            // Ensure window is always on top and visible
            this.Topmost = true;
            this.ShowInTaskbar = false;
            this.WindowStyle = WindowStyle.None;
            this.AllowsTransparency = true;
            this.Background = System.Windows.Media.Brushes.Transparent;
            
            // Force window to be visible immediately
            this.Visibility = Visibility.Visible;
            this.IsEnabled = true;
            
            // Position at top center of primary screen after window is loaded
            this.Loaded += (s, e) => PositionAtTopCenter();
            
            // Also position when window is shown
            this.IsVisibleChanged += (s, e) => {
                if (this.IsVisible)
                {
                    PositionAtTopCenter();
                }
            };
        }

        public void SetMainWindow(MainWindow mainWindow)
        {
            _mainWindow = mainWindow;
        }

        public void UpdateStatus(bool isContinuousMode)
        {
            _isContinuousMode = isContinuousMode;
            
            // Update button styles based on current mode
            if (isContinuousMode)
            {
                // Multi mode active
                SingleCaptureButton.Background = new System.Windows.Media.SolidColorBrush(
                    (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#E5E7EB"));
                MultiCaptureButton.Background = new System.Windows.Media.SolidColorBrush(
                    (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#10B981"));
            }
            else
            {
                // Single mode active
                SingleCaptureButton.Background = new System.Windows.Media.SolidColorBrush(
                    (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#3B82F6"));
                MultiCaptureButton.Background = new System.Windows.Media.SolidColorBrush(
                    (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#E5E7EB"));
            }
        }

        private void PositionAtTopCenter()
        {
            // Get primary screen dimensions
            var primaryScreen = System.Windows.Forms.Screen.PrimaryScreen;
            var workingArea = primaryScreen.WorkingArea;
            
            // Force window size to be set (refined compact size)
            this.Width = 280;
            this.Height = 55;
            
            // Position at top center with safe margin
            this.Left = workingArea.Left + (workingArea.Width - this.Width) / 2;
            this.Top = workingArea.Top + 20;
            
            // Ensure window doesn't go beyond screen boundaries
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
            
            // Ensure window is visible and on top
            this.WindowStartupLocation = WindowStartupLocation.Manual;
            this.Topmost = true;
            this.Show();
            this.Activate();
            this.Focus();
            
            // Force window to be above overlay window using Windows API
            SetWindowPos();
            
            System.Diagnostics.Debug.WriteLine($"📍 Clean compact toolbar positioned at ({this.Left}, {this.Top})");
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

        private void SingleCaptureButton_Click(object sender, MouseButtonEventArgs e)
        {
            System.Diagnostics.Debug.WriteLine("📷 Single capture mode activated from toolbar");
            
            if (_mainWindow != null)
            {
                // Switch to single capture mode
                _mainWindow.SwitchToSingleCaptureMode();
                UpdateStatus(false);
            }
        }

        private void MultiCaptureButton_Click(object sender, MouseButtonEventArgs e)
        {
            System.Diagnostics.Debug.WriteLine("🔄 Multi capture mode activated from toolbar");
            
            if (_mainWindow != null)
            {
                // Switch to continuous capture mode
                _mainWindow.SwitchToMultiCaptureMode();
                UpdateStatus(true);
            }
        }

        private void CloseButton_Click(object sender, MouseButtonEventArgs e)
        {
            System.Diagnostics.Debug.WriteLine("❌ Close button clicked - exiting capture mode");
            
            if (_mainWindow != null)
            {
                // Hide the capture toolbar and return to main window
                _mainWindow.HideCaptureToolbar();
            }
            
            // Close this toolbar window
            this.Close();
        }

        private void Window_MouseEnter(object sender, MouseEventArgs e)
        {
            // Force cursor to be normal arrow when mouse enters the toolbar window
            this.Cursor = Cursors.Arrow;
            Mouse.OverrideCursor = Cursors.Arrow;
            System.Diagnostics.Debug.WriteLine("🖱️ Mouse entered toolbar window - setting Arrow cursor");
        }

        private void Window_MouseLeave(object sender, MouseEventArgs e)
        {
            // Restore cursor to default when mouse leaves the toolbar window
            Mouse.OverrideCursor = null;
            System.Diagnostics.Debug.WriteLine("🖱️ Mouse left toolbar window - restoring cursor");
        }

        private void Toolbar_MouseEnter(object sender, MouseEventArgs e)
        {
            // Force cursor to be normal arrow when mouse enters the toolbar border
            Mouse.OverrideCursor = Cursors.Arrow;
            System.Diagnostics.Debug.WriteLine("🖱️ Mouse entered toolbar border - forcing Arrow cursor");
        }

        private void Toolbar_MouseLeave(object sender, MouseEventArgs e)
        {
            // Restore to cross cursor when mouse leaves the toolbar
            Mouse.OverrideCursor = Cursors.Cross;
            System.Diagnostics.Debug.WriteLine("🖱️ Mouse left toolbar border - restoring Cross cursor");
        }

        private int _totalCaptureCount = 0; // Track total captures, not just visible previews
        
        public void AddImagePreview(System.Drawing.Bitmap bitmap)
        {
            try
            {
                // Increment total capture count
                _totalCaptureCount++;
                
                // Show preview panel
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
                
                // Create overlay number text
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
                
                // Add to preview container (at the beginning for newest first)
                PreviewImagesContainer.Children.Insert(0, imageBorder);
                
                // Limit to 5 preview images
                while (PreviewImagesContainer.Children.Count > 5)
                {
                    PreviewImagesContainer.Children.RemoveAt(PreviewImagesContainer.Children.Count - 1);
                }
                
                // Reposition window to accommodate new height
                PositionAtTopCenter();
                
                System.Diagnostics.Debug.WriteLine($"🖼️ Added image preview. Total captures: {_totalCaptureCount}, Visible: {PreviewImagesContainer.Children.Count}");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ Error adding image preview: {ex.Message}");
            }
        }
        
        public void ClearImagePreviews()
        {
            PreviewImagesContainer.Children.Clear();
            ImagePreviewPanel.Visibility = Visibility.Collapsed;
            _totalCaptureCount = 0;
            PositionAtTopCenter();
            System.Diagnostics.Debug.WriteLine("🗑️ Cleared image previews and reset count");
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            System.Diagnostics.Debug.WriteLine("🪟 Clean compact toolbar closing");
            base.OnClosing(e);
        }
    }
}

