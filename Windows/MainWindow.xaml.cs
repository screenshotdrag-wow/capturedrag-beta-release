using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Shell;

namespace ScreenshotDrag.Windows
{
    public partial class MainWindow : Window
    {
        // Windows API for hotkey messages

        private const int WM_HOTKEY = 0x0312;

        public event Action? HotKeyPressed;

        public MainWindow()
        {
            InitializeComponent();
            
            InitializeJumpList();
            RegisterGlobalHotkey();
            
            // Add size changed event for responsive thumbnail sizing
            this.SizeChanged += MainWindow_SizeChanged;
            
            // Pre-warm JIT for SelectionOverlayWindow to avoid first-capture lag
            this.Loaded += (s, e) =>
            {
                System.Threading.Tasks.Task.Run(() =>
                {
                    // Force JIT compilation in background
                    var warmup = new SelectionOverlayWindow();
                    Dispatcher.Invoke(() => warmup.Close());
                });
            };
        }

        private void MainWindow_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateThumbnailSizes();
        }

        private void UpdateThumbnailSizes()
        {
            var availableWidth = CapturesScrollViewer.ActualWidth - 20;
            var availableHeight = CapturesGroupBox.ActualHeight - 40;
            
            double itemsPerRow = availableWidth > 600 ? 5 : availableWidth > 450 ? 4 : 3;
            var thumbnailWidth = Math.Max(60, Math.Min(200, (availableWidth - 30) / itemsPerRow));
            var thumbnailHeight = Math.Min(Math.Max(45, Math.Min(150, availableHeight * 0.85)), thumbnailWidth * 0.75);
            
            // Batch update for performance
            foreach (System.Windows.Controls.Border border in CapturedImagesPanel.Children)
            {
                if (border.Child is System.Windows.Controls.Image image)
                {
                    image.Width = thumbnailWidth;
                    image.Height = thumbnailHeight;
                }
            }
        }

        private const int HOTKEY_ID = 9000;
        private const uint MOD_CONTROL = 0x0002;
        private const uint MOD_SHIFT = 0x0004;
        private const uint VK_S = 0x53;

        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        private void RegisterGlobalHotkey()
        {
            // Register global hotkey after window is loaded
            this.SourceInitialized += (s, e) =>
            {
                var windowHandle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                
                // Add hook for WM_HOTKEY messages
                var source = System.Windows.Interop.HwndSource.FromHwnd(windowHandle);
                source?.AddHook(WndProc);
                
                // Register the hotkey
                bool success = RegisterHotKey(windowHandle, HOTKEY_ID, MOD_CONTROL | MOD_SHIFT, VK_S);
                System.Diagnostics.Debug.WriteLine($"Hotkey registration: {(success ? "Success" : "Failed")}");
            };
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_HOTKEY && wParam.ToInt32() == HOTKEY_ID)
            {
                System.Diagnostics.Debug.WriteLine("Hotkey pressed: Ctrl+Shift+S");
                OnHotKeyPressed();
                handled = true;
            }
            return IntPtr.Zero;
        }

        private void OnHotKeyPressed()
        {
            System.Diagnostics.Debug.WriteLine("Starting capture from hotkey");
            StartCapture();
        }

        private void InitializeJumpList()
        {
            var jumpList = new JumpList();
            
            // New capture task
            var newCaptureTask = new JumpTask
            {
                Title = "New capture",
                Arguments = "--new-capture",
                IconResourcePath = System.Reflection.Assembly.GetExecutingAssembly().Location,
                IconResourceIndex = 0
            };
            jumpList.JumpItems.Add(newCaptureTask);

            // Open captures folder task
            var openFolderTask = new JumpTask
            {
                Title = "Open captures folder",
                Arguments = "--open-folder",
                IconResourcePath = System.Reflection.Assembly.GetExecutingAssembly().Location,
                IconResourceIndex = 1
            };
            jumpList.JumpItems.Add(openFolderTask);

            // Settings task
            var settingsTask = new JumpTask
            {
                Title = "Settings",
                Arguments = "--settings",
                IconResourcePath = System.Reflection.Assembly.GetExecutingAssembly().Location,
                IconResourceIndex = 2
            };
            jumpList.JumpItems.Add(settingsTask);

            jumpList.ShowFrequentCategory = false;
            jumpList.ShowRecentCategory = false;
            JumpList.SetJumpList(Application.Current, jumpList);
        }


        private void NewCaptureButton_Click(object sender, RoutedEventArgs e)
        {
            StartCapture();
        }

        private void StartCapture()
        {
            var selectionWindow = new SelectionOverlayWindow();
            selectionWindow.CaptureCompleted += OnCaptureCompleted;
            selectionWindow.Show();
        }

        private void OnCaptureCompleted(object? sender, Bitmap bitmap)
        {
            if (bitmap == null)
            {
                System.Diagnostics.Debug.WriteLine("❌ Bitmap is NULL!");
                return;
            }
            
            System.Diagnostics.Debug.WriteLine($"📥 Received: {bitmap.Width}x{bitmap.Height}");
            
            Dispatcher.Invoke(() =>
            {
                try
                {
                    ShowCapturedImage(bitmap);
                    System.Diagnostics.Debug.WriteLine($"✅ Displayed ({CapturedImagesPanel.Children.Count} total)");
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"❌ Display error: {ex.Message}");
                }
            });
        }

        private void ShowCapturedImage(Bitmap bitmap)
        {
            try
            {
                var bitmapImage = ConvertBitmapToBitmapImage(bitmap);

                // Calculate thumbnail size
                var availableWidth = CapturesScrollViewer.ActualWidth - 20;
                var availableHeight = CapturesGroupBox.ActualHeight - 40;
                double itemsPerRow = availableWidth > 600 ? 5 : availableWidth > 450 ? 4 : 3;
                var thumbnailWidth = Math.Max(60, Math.Min(200, (availableWidth - 30) / itemsPerRow));
                var thumbnailHeight = Math.Min(Math.Max(45, Math.Min(150, availableHeight * 0.85)), thumbnailWidth * 0.75);

                // Create a new image control for this capture
                var newImage = new System.Windows.Controls.Image
                {
                    Source = bitmapImage,
                    Stretch = System.Windows.Media.Stretch.Uniform,
                    Width = thumbnailWidth,
                    Height = thumbnailHeight,
                    Margin = new System.Windows.Thickness(5, 0, 5, 0),
                    Cursor = System.Windows.Input.Cursors.Hand,
                    FocusVisualStyle = null
                };

                // Wrap the image in a border to control border properties
                var borderContainer = new System.Windows.Controls.Border
                {
                    Child = newImage,
                    BorderBrush = System.Windows.Media.Brushes.Transparent,
                    BorderThickness = new System.Windows.Thickness(0),
                    Margin = new System.Windows.Thickness(0)
                };

                // Set cursor immediately - no restrictions
                newImage.Cursor = System.Windows.Input.Cursors.Hand;
                newImage.AllowDrop = true;
                
                // Add visual feedback for better UX
                newImage.MouseEnter += (s, e) => {
                    newImage.Opacity = 0.9;
                    // Keep Hand cursor for better UX
                }; 
                
                newImage.MouseLeave += (s, e) => {
                    // Only reset if not dragging
                    if (newImage.RenderTransform == null || !(newImage.RenderTransform is System.Windows.Media.ScaleTransform))
                    {
                        newImage.Opacity = 1.0;
                    }
                };

                // Add drag and drop event handlers
                newImage.MouseLeftButtonDown += (s, e) => {
                    _currentBitmap = bitmap;
                    
                    // Change cursor IMMEDIATELY
                    newImage.Cursor = System.Windows.Input.Cursors.SizeAll;
                    
                    newImage.CaptureMouse();
                    
                    // Quick, snappy animation for better feel
                    var scaleTransform = new System.Windows.Media.ScaleTransform(1.0, 1.0);
                    newImage.RenderTransform = scaleTransform;
                    newImage.RenderTransformOrigin = new System.Windows.Point(0.5, 0.5);
                    
                    var scaleAnimation = new System.Windows.Media.Animation.DoubleAnimation
                    {
                        To = 0.95,
                        Duration = TimeSpan.FromMilliseconds(50), // Faster = more responsive
                        EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut }
                    };
                    
                    scaleTransform.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, scaleAnimation);
                    scaleTransform.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, scaleAnimation);
                    
                    // Lighter glow effect
                    newImage.Effect = new System.Windows.Media.Effects.DropShadowEffect
                    {
                        Color = System.Windows.Media.Colors.DeepSkyBlue,
                        BlurRadius = 10,
                        ShadowDepth = 0,
                        Opacity = 0.6
                    };
                    
                    e.Handled = true;
                };
                
                newImage.MouseMove += (s, e) => {
                    if (e.LeftButton == System.Windows.Input.MouseButtonState.Pressed && _currentBitmap == bitmap)
                    {
                        var currentPosition = e.GetPosition(this);
                        var deltaX = currentPosition.X - 5;
                        var deltaY = currentPosition.Y - 5;

                        // Reduced threshold for better responsiveness
                        if (Math.Abs(deltaX) > 2 || Math.Abs(deltaY) > 2)
                        {
                            // Change cursor to indicate drag operation
                            newImage.Cursor = System.Windows.Input.Cursors.SizeAll;
                            StartDragDrop();
                            newImage.ReleaseMouseCapture();
                            // Reset cursor
                            newImage.Cursor = System.Windows.Input.Cursors.Hand;
                            e.Handled = true;
                        }
                    }
                };
                
                newImage.MouseLeftButtonUp += (s, e) => {
                    newImage.ReleaseMouseCapture();
                    newImage.Cursor = System.Windows.Input.Cursors.Hand;
                    
                    // Quick bounce back
                    var restoreAnimation = new System.Windows.Media.Animation.DoubleAnimation
                    {
                        To = 1.0,
                        Duration = TimeSpan.FromMilliseconds(100),
                        EasingFunction = new System.Windows.Media.Animation.BackEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut, Amplitude = 0.3 }
                    };
                    
                    if (newImage.RenderTransform is System.Windows.Media.ScaleTransform scaleTransform)
                    {
                        scaleTransform.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, restoreAnimation);
                        scaleTransform.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, restoreAnimation);
                    }
                    
                    // Quick fade out
                    var fadeAnimation = new System.Windows.Media.Animation.DoubleAnimation
                    {
                        To = 0.0,
                        Duration = TimeSpan.FromMilliseconds(150)
                    };
                    fadeAnimation.Completed += (sender, args) => {
                        newImage.Effect = null;
                        newImage.Opacity = 1.0;
                    };
                    
                    if (newImage.Effect is System.Windows.Media.Effects.DropShadowEffect effect)
                        effect.BeginAnimation(System.Windows.Media.Effects.DropShadowEffect.OpacityProperty, fadeAnimation);
                    
                    e.Handled = true;
                };

                // Add to the horizontal panel (newest first)
                CapturedImagesPanel.Children.Insert(0, borderContainer);

                // Store current bitmap for drag operation
                _currentBitmap = bitmap;
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show($"Failed to display captured image: {ex.Message}", "Error", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            }
        }

        private System.Windows.Media.Imaging.BitmapImage ConvertBitmapToBitmapImage(Bitmap bitmap)
        {
            using var memory = new MemoryStream();
            bitmap.Save(memory, System.Drawing.Imaging.ImageFormat.Png);
            memory.Position = 0;

            var bitmapImage = new System.Windows.Media.Imaging.BitmapImage();
            bitmapImage.BeginInit();
            bitmapImage.StreamSource = memory;
            bitmapImage.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            bitmapImage.EndInit();
            bitmapImage.Freeze();

            return bitmapImage;
        }


        private Bitmap? _currentBitmap;

        private void StartDragDrop()
        {
            if (_currentBitmap == null) return;

            try
            {
                System.Diagnostics.Debug.WriteLine("=== Starting Drag & Drop ===");
                
                // Method 1: FileDrop (Most reliable for Cursor AI)
                var tempFile = CreateTempFile();
                if (string.IsNullOrEmpty(tempFile))
                {
                    System.Diagnostics.Debug.WriteLine("ERROR: Failed to create temp file");
                    return;
                }
                
                System.Diagnostics.Debug.WriteLine($"Temp file: {tempFile}");
                
                var dataObject = new System.Windows.DataObject();
                
                // Primary format: FileDrop (most reliable)
                dataObject.SetData(System.Windows.DataFormats.FileDrop, new[] { tempFile });
                
                // Secondary format: Bitmap
                dataObject.SetData(System.Windows.DataFormats.Bitmap, _currentBitmap);
                
                // Tertiary format: PNG stream
                var pngStream = new MemoryStream();
                _currentBitmap.Save(pngStream, System.Drawing.Imaging.ImageFormat.Png);
                pngStream.Position = 0;
                dataObject.SetData("PNG", pngStream);
                
                System.Diagnostics.Debug.WriteLine("Data formats added: FileDrop, Bitmap, PNG");
                
                // Start drag operation
                var effects = DragDrop.DoDragDrop(this, dataObject, 
                    System.Windows.DragDropEffects.Copy | 
                    System.Windows.DragDropEffects.Move);

                System.Diagnostics.Debug.WriteLine($"Drag completed with effect: {effects}");
                
                // Don't delete temp file immediately - keep it for compatibility
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"ERROR in StartDragDrop: {ex.Message}");
                System.Windows.MessageBox.Show($"Drag failed: {ex.Message}", "Error", 
                    System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            }
        }

        private string? CreateTempFile()
        {
            try
            {
                // Check if saving to local folder is enabled
                var screenshotFolder = SettingsWindow.GetScreenshotFolder();
                if (screenshotFolder == null)
                {
                    // Create temporary file in temp directory
                    var tempPath = Path.GetTempPath();
                    var fileName = $"Screenshot_{DateTime.Now:yyyyMMdd_HHmmss}.png";
                    var fullPath = Path.Combine(tempPath, fileName);
                    
                    _currentBitmap?.Save(fullPath, System.Drawing.Imaging.ImageFormat.Png);
                    return fullPath;
                }

                // Save to configured folder
                var fileName2 = $"Screenshot_{DateTime.Now:yyyyMMdd_HHmmss}.png";
                var fullPath2 = Path.Combine(screenshotFolder, fileName2);

                _currentBitmap?.Save(fullPath2, System.Drawing.Imaging.ImageFormat.Png);
                return fullPath2;
            }
            catch
            {
                return null;
            }
        }

        private MemoryStream? CreateDIBStream(Bitmap bitmap)
        {
            try
            {
                // Convert bitmap to DIB format for better Office compatibility
                var stream = new MemoryStream();
                
                // Create a 32-bit ARGB bitmap
                var dibBitmap = new Bitmap(bitmap.Width, bitmap.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(dibBitmap))
                {
                    g.DrawImage(bitmap, 0, 0);
                }
                
                // Convert to DIB format
                var dibData = BitmapToDIB(dibBitmap);
                stream.Write(dibData, 0, dibData.Length);
                stream.Position = 0;
                
                dibBitmap.Dispose();
                return stream;
            }
            catch
            {
                return null;
            }
        }

        private MemoryStream? CreateBase64Stream(Bitmap bitmap)
        {
            try
            {
                var stream = new MemoryStream();
                var pngStream = new MemoryStream();
                bitmap.Save(pngStream, System.Drawing.Imaging.ImageFormat.Png);
                var base64 = Convert.ToBase64String(pngStream.ToArray());
                var base64Text = $"data:image/png;base64,{base64}";
                
                var writer = new StreamWriter(stream);
                writer.Write(base64Text);
                writer.Flush();
                stream.Position = 0;
                
                return stream;
            }
            catch
            {
                return null;
            }
        }

        private MemoryStream? CreateHTMLStream(Bitmap bitmap)
        {
            try
            {
                var stream = new MemoryStream();
                var pngStream = new MemoryStream();
                bitmap.Save(pngStream, System.Drawing.Imaging.ImageFormat.Png);
                var base64 = Convert.ToBase64String(pngStream.ToArray());
                
                var htmlContent = $@"
<html>
<body>
<img src=""data:image/png;base64,{base64}"" alt=""Screenshot"" />
</body>
</html>";
                
                var writer = new StreamWriter(stream);
                writer.Write(htmlContent);
                writer.Flush();
                stream.Position = 0;
                
                return stream;
            }
            catch
            {
                return null;
            }
        }

        private MemoryStream? CreateURLStream(Bitmap bitmap)
        {
            try
            {
                // Create a temporary file and return its URL
                var tempFile = CreateTempFile();
                if (!string.IsNullOrEmpty(tempFile))
                {
                    var stream = new MemoryStream();
                    var writer = new StreamWriter(stream);
                    writer.Write($"file:///{tempFile.Replace("\\", "/")}");
                    writer.Flush();
                    stream.Position = 0;
                    return stream;
                }
                return null;
            }
            catch
            {
                return null;
            }
        }

        private MemoryStream? CreateBase64Text(Bitmap bitmap)
        {
            try
            {
                var stream = new MemoryStream();
                var pngStream = new MemoryStream();
                bitmap.Save(pngStream, System.Drawing.Imaging.ImageFormat.Png);
                var base64 = Convert.ToBase64String(pngStream.ToArray());
                
                var writer = new StreamWriter(stream);
                writer.Write($"data:image/png;base64,{base64}");
                writer.Flush();
                stream.Position = 0;
                
                return stream;
            }
            catch
            {
                return null;
            }
        }

        private MemoryStream? CreateJPEGStream(Bitmap bitmap)
        {
            try
            {
                var stream = new MemoryStream();
                bitmap.Save(stream, System.Drawing.Imaging.ImageFormat.Jpeg);
                stream.Position = 0;
                return stream;
            }
            catch
            {
                return null;
            }
        }

        private MemoryStream? CreateFileReference(Bitmap bitmap)
        {
            try
            {
                var tempFile = CreateTempFile();
                if (!string.IsNullOrEmpty(tempFile))
                {
                    var stream = new MemoryStream();
                    var writer = new StreamWriter(stream);
                    writer.Write(tempFile);
                    writer.Flush();
                    stream.Position = 0;
                    return stream;
                }
                return null;
            }
            catch
            {
                return null;
            }
        }

        private Dictionary<string, object> CreateWebFormats(Bitmap bitmap)
        {
            var formats = new Dictionary<string, object>();
            
            try
            {
                // Create base64 data URL
                var pngStream = new MemoryStream();
                bitmap.Save(pngStream, System.Drawing.Imaging.ImageFormat.Png);
                var base64 = Convert.ToBase64String(pngStream.ToArray());
                var dataUrl = $"data:image/png;base64,{base64}";
                
                // Add various web formats
                formats["text/html"] = $"<img src=\"{dataUrl}\" alt=\"Screenshot\" />";
                formats["text/url"] = dataUrl;
                formats["text/uri-list"] = dataUrl;
                formats["application/x-moz-url"] = dataUrl;
                formats["text/x-moz-url"] = dataUrl;
                formats["text/x-moz-url-data"] = dataUrl;
                
                // Add clipboard formats
                formats["CF_TEXT"] = dataUrl;
                formats["CF_UNICODETEXT"] = dataUrl;
                
                return formats;
            }
            catch
            {
                return formats;
            }
        }

        private MemoryStream? CreateCFDIB(Bitmap bitmap)
        {
            try
            {
                // Create CF_DIB format for clipboard compatibility
                var stream = new MemoryStream();
                var dibData = BitmapToDIB(bitmap);
                stream.Write(dibData, 0, dibData.Length);
                stream.Position = 0;
                return stream;
            }
            catch
            {
                return null;
            }
        }

        private byte[] BitmapToDIB(Bitmap bitmap)
        {
            // Simplified DIB conversion - this is a basic implementation
            // For full DIB support, more complex header creation would be needed
            var width = bitmap.Width;
            var height = bitmap.Height;
            
            // DIB header size + bitmap data
            var headerSize = 40; // BITMAPINFOHEADER size
            var dataSize = width * height * 4; // 32-bit ARGB
            var totalSize = headerSize + dataSize;
            
            var dib = new byte[totalSize];
            
            // Write BITMAPINFOHEADER
            var writer = new BinaryWriter(new MemoryStream(dib));
            writer.Write((uint)headerSize); // biSize
            writer.Write(width); // biWidth
            writer.Write(height); // biHeight
            writer.Write((ushort)1); // biPlanes
            writer.Write((ushort)32); // biBitCount
            writer.Write((uint)0); // biCompression (BI_RGB)
            writer.Write((uint)dataSize); // biSizeImage
            writer.Write(0); // biXPelsPerMeter
            writer.Write(0); // biYPelsPerMeter
            writer.Write((uint)0); // biClrUsed
            writer.Write((uint)0); // biClrImportant
            
            // Write bitmap data (bottom-up)
            for (int y = height - 1; y >= 0; y--)
            {
                for (int x = 0; x < width; x++)
                {
                    var pixel = bitmap.GetPixel(x, y);
                    writer.Write(pixel.B); // Blue
                    writer.Write(pixel.G); // Green
                    writer.Write(pixel.R); // Red
                    writer.Write(pixel.A); // Alpha
                }
            }
            
            return dib;
        }

        private void AlwaysOnTopCheckBox_Checked(object sender, RoutedEventArgs e)
        {
            this.Topmost = true;
        }

        private void AlwaysOnTopCheckBox_Unchecked(object sender, RoutedEventArgs e)
        {
            this.Topmost = false;
        }

        private void OpenFolderButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // Get the screenshots folder path
                var screenshotsFolder = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                    "ScreenshotDrag"
                );
                
                // Create folder if it doesn't exist
                if (!Directory.Exists(screenshotsFolder))
                {
                    Directory.CreateDirectory(screenshotsFolder);
                }
                
                // Open the folder in Windows Explorer
                System.Diagnostics.Process.Start("explorer.exe", screenshotsFolder);
                System.Diagnostics.Debug.WriteLine($"Opened folder: {screenshotsFolder}");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to open folder: {ex.Message}");
                System.Windows.MessageBox.Show($"Failed to open folder: {ex.Message}", "Error", 
                    System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            }
        }

        private void SettingsButton_Click(object sender, RoutedEventArgs e)
        {
            var settingsWindow = new SettingsWindow();
            settingsWindow.Owner = this;
            settingsWindow.ShowDialog();
        }

        private void ExitButton_Click(object sender, RoutedEventArgs e)
        {
            Application.Current.Shutdown();
        }

        private void MainWindow_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            e.Cancel = true;
            this.Hide();
            
            // Show tray icon notification
            if (Application.Current is App app)
            {
                // This will be handled by TrayIcon
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            // Unregister hotkey when window is actually closed
            var windowHandle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            if (windowHandle != IntPtr.Zero)
            {
                UnregisterHotKey(windowHandle, HOTKEY_ID);
                System.Diagnostics.Debug.WriteLine("Hotkey unregistered");
            }
            
            // Dispose resources
            
            base.OnClosed(e);
        }

        // Handle hotkey messages
        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            var source = PresentationSource.FromVisual(this) as System.Windows.Interop.HwndSource;
            source?.AddHook(HwndSourceHook);
        }

        private IntPtr HwndSourceHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_HOTKEY)
            {
                HotKeyPressed?.Invoke();
                handled = true;
                return IntPtr.Zero;
            }
            return IntPtr.Zero;
        }
    }
}
