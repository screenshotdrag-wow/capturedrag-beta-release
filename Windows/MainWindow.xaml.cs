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

        // Continuous capture mode
        private bool _isContinuousCaptureMode = false;
        
        // Thumbnail selection
        private int _selectedThumbnailIndex = -1;
        private List<System.Windows.Controls.Border> _thumbnailBorders = new List<System.Windows.Controls.Border>();
        private List<string> _thumbnailFilePaths = new List<string>();
        private List<System.Drawing.Bitmap> _thumbnailBitmaps = new List<System.Drawing.Bitmap>();
        private HashSet<int> _selectedThumbnailIndices = new HashSet<int>();
        
        // Range selection
        private bool _isRangeSelecting = false;
        private System.Windows.Point _rangeSelectionStart;
        private System.Windows.Shapes.Rectangle _selectionRectangle;

        private void UpdateStatusMessage(bool showMessage = true)
        {
            if (showMessage)
            {
                StatusMessageArea.Visibility = Visibility.Visible;
                
                if (_isContinuousCaptureMode)
                {
                    StatusMessageArea.Background = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#FEF3C7"));
                    StatusMessageArea.BorderBrush = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#F59E0B"));
                    StatusTitle.Text = "🔄 Continuous Capture Mode Active";
                    StatusTitle.Foreground = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#92400E"));
                    StatusDescription.Text = "Next capture will start automatically. Press ESC to stop.";
                    StatusDescription.Foreground = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#92400E"));
                }
                else
                {
                    StatusMessageArea.Background = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#F8F9FA"));
                    StatusMessageArea.BorderBrush = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#E9ECEF"));
                    StatusTitle.Text = "📷 Capture Mode Active";
                    StatusTitle.Foreground = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#495057"));
                    StatusDescription.Text = "Select the capture area on your screen. Press ESC to cancel.";
                    StatusDescription.Foreground = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#6C757D"));
                }
            }
            else
            {
                StatusMessageArea.Visibility = Visibility.Collapsed;
            }
        }

        public MainWindow()
        {
            InitializeComponent();
            
            // Set window position to center-left-top
            SetWindowPositionToCenterLeftTop();
            
            // Initialize status message (hidden by default)
            UpdateStatusMessage(false);
            
            // Ensure window shows in taskbar
            this.ShowInTaskbar = true;
            
            InitializeJumpList();
            RegisterGlobalHotkey();
            
            // Add size changed event for responsive thumbnail sizing
            this.SizeChanged += MainWindow_SizeChanged;
            
            // 최소화 버튼을 누르면 트레이로 최소화
            this.StateChanged += MainWindow_StateChanged;
            
            // Add horizontal scroll wheel support for captures panel
            CapturesScrollViewer.PreviewMouseWheel += CapturesScrollViewer_PreviewMouseWheel;
            
            // Improve scrollbar dragging behavior
            CapturesScrollViewer.CanContentScroll = false;
            CapturesScrollViewer.PanningMode = System.Windows.Controls.PanningMode.HorizontalOnly;
            CapturesScrollViewer.IsManipulationEnabled = true;
            
            // Add keyboard event handlers for thumbnail navigation
            this.KeyDown += MainWindow_KeyDown;
            this.Focusable = true;
            
            // Add mouse events to ScrollViewer for range selection (using Preview events for higher priority)
            CapturesScrollViewer.PreviewMouseLeftButtonDown += CapturedImagesPanel_MouseLeftButtonDown;
            CapturesScrollViewer.PreviewMouseMove += CapturedImagesPanel_MouseMove;
            CapturesScrollViewer.PreviewMouseLeftButtonUp += CapturedImagesPanel_MouseLeftButtonUp;
            CapturesScrollViewer.MouseLeave += CapturedImagesPanel_MouseLeave;
            
            // Update Canvas size when ScrollViewer size changes
            CapturesScrollViewer.SizeChanged += (s, e) => {
                UpdateThumbnailPositions();
            };
            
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
            
            // 고정된 썸네일 크기로 안정적인 표시
            double itemsPerRow = availableWidth > 450 ? 4 : 3;
            var thumbnailWidth = 150; // 더 큰 크기
            var thumbnailHeight = 120; // 더 큰 크기
            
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
            
            // Get executable path (compatible with single-file deployment)
            var exePath = System.Environment.ProcessPath ?? System.AppContext.BaseDirectory;
            
            // New capture task
            var newCaptureTask = new JumpTask
            {
                Title = "New capture",
                Arguments = "--new-capture",
                IconResourcePath = exePath,
                IconResourceIndex = 0
            };
            jumpList.JumpItems.Add(newCaptureTask);

            // Open captures folder task
            var openFolderTask = new JumpTask
            {
                Title = "Open captures folder",
                Arguments = "--open-folder",
                IconResourcePath = exePath,
                IconResourceIndex = 1
            };
            jumpList.JumpItems.Add(openFolderTask);

            // Settings task
            var settingsTask = new JumpTask
            {
                Title = "Settings",
                Arguments = "--settings",
                IconResourcePath = exePath,
                IconResourceIndex = 2
            };
            jumpList.JumpItems.Add(settingsTask);

            jumpList.ShowFrequentCategory = false;
            jumpList.ShowRecentCategory = false;
            JumpList.SetJumpList(Application.Current, jumpList);
        }


        private void NewCaptureButton_Click(object sender, RoutedEventArgs e)
        {
            // Show capture mode message immediately when button is clicked
            _isContinuousCaptureMode = false;
            UpdateStatusMessage(true);
            StartCapture();
        }

        private void ContinuousCaptureButton_Click(object sender, RoutedEventArgs e)
        {
            // Switch to continuous capture mode and update message
            _isContinuousCaptureMode = true;
            UpdateStatusMessage(true);
            StartContinuousCapture();
        }

        public void StartCapture()
        {
            // Show status message first and keep main window on top
            this.ShowInTaskbar = true;
            this.Topmost = true;
            this.Activate();
            this.Focus();
            
            // 잠시 대기 후 캡처 창 열기
            System.Threading.Tasks.Task.Delay(100).ContinueWith(_ =>
            {
                Dispatcher.Invoke(() =>
        {
            var selectionWindow = new SelectionOverlayWindow();
            selectionWindow.CaptureCompleted += OnCaptureCompleted;
                    selectionWindow.CaptureCancelled += OnCaptureCancelled;
            selectionWindow.Show();
                    
                    // 메인 창을 더 오래 최상위로 유지
                    this.Topmost = true;
                    
                    // 500ms 후에만 Topmost 해제
                    System.Threading.Tasks.Task.Delay(500).ContinueWith(__ =>
                    {
                        Dispatcher.Invoke(() =>
                        {
                            this.Topmost = false;
                        });
                    });
                });
            });
        }

        private void StartContinuousCapture()
        {
            System.Diagnostics.Debug.WriteLine("🔄 Starting continuous capture mode");
            
            // Show status message first and keep main window on top
            this.ShowInTaskbar = true;
            this.Topmost = true;
            this.Activate();
            this.Focus();
            
            // 잠시 대기 후 캡처 창 열기
            System.Threading.Tasks.Task.Delay(100).ContinueWith(_ =>
            {
                Dispatcher.Invoke(() =>
                {
                    var selectionWindow = new SelectionOverlayWindow();
                    selectionWindow.IsContinuousMode = true;
                    selectionWindow.CaptureCompleted += OnCaptureCompleted;
                    selectionWindow.CaptureCancelled += OnCaptureCancelled;
                    selectionWindow.Show();
                    
                    // 메인 창을 더 오래 최상위로 유지
                    this.Topmost = true;
                    
                    // 500ms 후에만 Topmost 해제
                    System.Threading.Tasks.Task.Delay(500).ContinueWith(__ =>
                    {
                        Dispatcher.Invoke(() =>
                        {
                            this.Topmost = false;
                        });
                    });
                });
            });
        }

        private void OnCaptureCancelled(object? sender, EventArgs e)
        {
            // End continuous capture mode
            if (_isContinuousCaptureMode)
            {
                _isContinuousCaptureMode = false;
                Dispatcher.Invoke(() =>
                {
                    UpdateStatusMessage(false);
                });
                System.Diagnostics.Debug.WriteLine("🔄 Continuous capture mode ended (ESC)");
            }
            else
            {
                // 일반 캡처 취소시에도 메시지 숨기기
                Dispatcher.Invoke(() =>
                {
                    UpdateStatusMessage(false);
                });
            }
        }

        public void OnCaptureCompleted(object? sender, Bitmap bitmap)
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
                    // 폴더에 자동 저장 (설정이 활성화된 경우)
                    string? savedFilePath = null;
                    if (SettingsWindow.SaveToLocalFolder)
                    {
                        savedFilePath = SaveScreenshotToFolder(bitmap);
                    }
                    
                    ShowCapturedImage(bitmap, savedFilePath);
                    
                    // 클립보드에 자동으로 복사
                    CopyBitmapToClipboard(bitmap);
                    
                    System.Diagnostics.Debug.WriteLine($"✅ Displayed and copied to clipboard ({CapturedImagesPanel.Children.Count} total)");
                    
                    // If in continuous capture mode, automatically start next capture
                    if (_isContinuousCaptureMode)
                    {
                        System.Diagnostics.Debug.WriteLine("🔄 Continuous capture: Starting next capture");
                        // 최소한의 딜레이로 빠르게 다음 캡처 시작
                        System.Threading.Tasks.Task.Delay(50).ContinueWith(_ =>
                        {
                            Dispatcher.Invoke(() =>
                            {
                                if (_isContinuousCaptureMode) // 다시 확인
                                {
                                    var selectionWindow = new SelectionOverlayWindow();
                                    selectionWindow.IsContinuousMode = true;
                                    selectionWindow.CaptureCompleted += OnCaptureCompleted;
                                    selectionWindow.CaptureCancelled += OnCaptureCancelled;
                                    selectionWindow.Show();
                                }
                            });
                        });
                    }
                    // 일반 캡처 완료시에도 메시지 유지 (숨기지 않음)
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"❌ Display error: {ex.Message}");
                }
            });
        }

        private void ShowCapturedImage(Bitmap bitmap, string? filePath = null)
        {
            try
            {
                var bitmapImage = ConvertBitmapToBitmapImage(bitmap);

                // 고정된 썸네일 크기로 안정적인 표시
                var thumbnailWidth = 150; // 더 큰 크기
                var thumbnailHeight = 120; // 더 큰 크기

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
                    BorderThickness = new System.Windows.Thickness(2),
                    Margin = new System.Windows.Thickness(5),
                    CornerRadius = new System.Windows.CornerRadius(8),
                    Style = (System.Windows.Style)this.FindResource("ThumbnailBorderStyle")
                };

                // Add border to the list for selection management
                _thumbnailBorders.Insert(0, borderContainer);
                _thumbnailFilePaths.Insert(0, filePath ?? "");
                _thumbnailBitmaps.Insert(0, bitmap);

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

                // Track mouse down position for drag threshold
                System.Windows.Point? mouseDownPosition = null;
                
                // Add click event handler for thumbnail selection
                borderContainer.PreviewMouseLeftButtonDown += (s, e) => {
                    int index = _thumbnailBorders.IndexOf(borderContainer);
                    
                    // Track mouse position for drag threshold
                    mouseDownPosition = e.GetPosition(this);
                    
                    System.Diagnostics.Debug.WriteLine($"📷 Thumbnail clicked - Index: {index}, Selected count: {_selectedThumbnailIndices.Count}");
                    
                    // Check if Ctrl key is held down for multi-selection
                    if (System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control)
                    {
                        // Multi-selection mode
                        ToggleThumbnailSelection(index);
                        // Don't set e.Handled - allow MouseMove for drag to work
                    }
                    else
                    {
                        // If clicking on already selected item, keep selection (for dragging multiple items)
                        // Only clear and select new if clicking on unselected item
                        if (!_selectedThumbnailIndices.Contains(index))
                        {
                            // Single selection mode - only clear if clicking unselected item
                            ClearAllSelections();
                            SelectThumbnail(index);
                        }
                        else
                        {
                            // Clicking on already selected item - keep multi-selection for drag
                            System.Diagnostics.Debug.WriteLine($"✅ Clicking on already selected item - keeping {_selectedThumbnailIndices.Count} selections");
                        }
                    }
                    
                    if (e.ClickCount == 2) // Double click
                    {
                        ShowImageZoom(bitmap);
                        mouseDownPosition = null; // Cancel drag for double-click
                        e.Handled = true;
                        return; // Don't proceed with drag logic
                    }
                    
                    // Always set current bitmap for selected thumbnails
                    if (_selectedThumbnailIndices.Contains(index))
                    {
                        _currentBitmap = bitmap;
                    }
                    
                    // Don't set e.Handled - allow drag to work after selection
                };
                
                newImage.MouseMove += (s, e) => {
                    int index = _thumbnailBorders.IndexOf(borderContainer);
                    
                    // Only allow drag if this thumbnail is selected and mouse button is pressed
                    if (e.LeftButton == System.Windows.Input.MouseButtonState.Pressed && 
                        _selectedThumbnailIndices.Contains(index) && 
                        mouseDownPosition.HasValue)
                    {
                        var currentPosition = e.GetPosition(this);
                        var deltaX = currentPosition.X - mouseDownPosition.Value.X;
                        var deltaY = currentPosition.Y - mouseDownPosition.Value.Y;
                        var distance = Math.Sqrt(deltaX * deltaX + deltaY * deltaY);

                        // Drag threshold: 5 pixels to avoid accidental drags
                        if (distance > 5)
                        {
                            System.Diagnostics.Debug.WriteLine($"🎯 Starting drag for {_selectedThumbnailIndices.Count} selected item(s)");
                            
                            // Set current bitmap for the dragged item
                            _currentBitmap = bitmap;
                            
                            // Change cursor to indicate drag operation
                            newImage.Cursor = System.Windows.Input.Cursors.SizeAll;
                            StartDragDrop();
                            
                            // Reset mouse down position to prevent multiple drag starts
                            mouseDownPosition = null;
                            
                            // Reset cursor
                            newImage.Cursor = System.Windows.Input.Cursors.Hand;
                            e.Handled = true;
                        }
                    }
                };
                
                borderContainer.PreviewMouseLeftButtonUp += (s, e) => {
                    mouseDownPosition = null;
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

                // Add to the canvas with proper positioning
                CapturedImagesPanel.Children.Insert(0, borderContainer);
                
                // Position the thumbnail horizontally after it's loaded
                borderContainer.Loaded += (s, e) => {
                    UpdateThumbnailPositions();
                };

                // Limit the number of displayed captures to prevent memory issues
                const int MAX_CAPTURES = 10; // 최대 10개까지만 표시
                if (CapturedImagesPanel.Children.Count > MAX_CAPTURES)
                {
                    // Remove the oldest captures (last items in the list)
                    var itemsToRemove = CapturedImagesPanel.Children.Count - MAX_CAPTURES;
                    for (int i = 0; i < itemsToRemove; i++)
                    {
                        var lastIndex = CapturedImagesPanel.Children.Count - 1;
                        if (lastIndex >= 0)
                        {
                            CapturedImagesPanel.Children.RemoveAt(lastIndex);
                            // Also remove from our tracking lists
                            if (_thumbnailBorders.Count > lastIndex)
                                _thumbnailBorders.RemoveAt(lastIndex);
                            if (_thumbnailFilePaths.Count > lastIndex)
                                _thumbnailFilePaths.RemoveAt(lastIndex);
                            if (_thumbnailBitmaps.Count > lastIndex)
                            {
                                _thumbnailBitmaps[lastIndex]?.Dispose(); // Dispose bitmap to free memory
                                _thumbnailBitmaps.RemoveAt(lastIndex);
                            }
                        }
                    }
                    System.Diagnostics.Debug.WriteLine($"🗑️ Removed {itemsToRemove} old captures, keeping {MAX_CAPTURES} most recent");
                }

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

        private void CopyBitmapToClipboard(Bitmap bitmap)
        {
            try
            {
                // Bitmap을 BitmapSource로 변환
                var hBitmap = bitmap.GetHbitmap();
                try
                {
                    var bitmapSource = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(
                        hBitmap,
                        IntPtr.Zero,
                        System.Windows.Int32Rect.Empty,
                        System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());

                    // 클립보드에 복사
                    System.Windows.Clipboard.SetImage(bitmapSource);
                    System.Diagnostics.Debug.WriteLine("📋 클립보드에 복사됨");
                }
                finally
                {
                    DeleteObject(hBitmap);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ 클립보드 복사 실패: {ex.Message}");
            }
        }

        private string? SaveScreenshotToFolder(Bitmap bitmap)
        {
            try
            {
                var screenshotFolder = SettingsWindow.GetScreenshotFolder();
                if (screenshotFolder != null)
                {
                    // Use reverse timestamp to make newest files appear first in Windows Explorer
                    // Format: Screenshot_99999999999999_YYYYMMDD_HHMMSS.png
                    var now = DateTime.Now;
                    var reverseTimestamp = (DateTime.MaxValue.Ticks - now.Ticks).ToString("D19");
                    var fileName = $"Screenshot_{reverseTimestamp}_{now:yyyyMMdd_HHmmss}.png";
                    var fullPath = Path.Combine(screenshotFolder, fileName);
                    
                    bitmap.Save(fullPath, System.Drawing.Imaging.ImageFormat.Png);
                    System.Diagnostics.Debug.WriteLine($"💾 스크린샷이 폴더에 저장됨: {fullPath}");
                    return fullPath;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ 폴더 저장 실패: {ex.Message}");
            }
            return null;
        }


        private Bitmap? _currentBitmap;

        private void StartDragDrop()
        {
            // Check if we have multiple selections
            if (_selectedThumbnailIndices.Count > 1)
            {
                StartMultiDragDrop();
                return;
            }

            if (_currentBitmap == null) return;

            try
            {
                System.Diagnostics.Debug.WriteLine("=== Starting Single Drag & Drop ===");
                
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

        private void StartMultiDragDrop()
        {
            try
            {
                System.Diagnostics.Debug.WriteLine($"=== Starting Multi Drag & Drop ({_selectedThumbnailIndices.Count} files) ===");
                
                var tempFiles = new List<string>();
                var dataObject = new System.Windows.DataObject();

                // Create temp files for all selected images
                foreach (int index in _selectedThumbnailIndices)
                {
                    if (index >= 0 && index < _thumbnailBitmaps.Count && _thumbnailBitmaps[index] != null)
                    {
                        var tempFile = CreateTempFileFromBitmap(_thumbnailBitmaps[index]);
                        if (!string.IsNullOrEmpty(tempFile))
                        {
                            tempFiles.Add(tempFile);
                        }
                    }
                }

                if (tempFiles.Count == 0)
                {
                    System.Diagnostics.Debug.WriteLine("❌ Failed to create any temp files");
                    return;
                }

                // Set multiple files for drag drop
                dataObject.SetData(System.Windows.DataFormats.FileDrop, tempFiles.ToArray());
                
                System.Diagnostics.Debug.WriteLine($"🎯 Starting Multi DoDragDrop with {tempFiles.Count} files...");
                var effects = System.Windows.DragDrop.DoDragDrop(this, dataObject, 
                    System.Windows.DragDropEffects.Copy | System.Windows.DragDropEffects.Move);
                System.Diagnostics.Debug.WriteLine($"✅ Multi Drag & Drop completed with effect: {effects}");
                
                // Clean up temp files after a delay
                System.Threading.Tasks.Task.Delay(2000).ContinueWith(_ => {
                    foreach (var tempFile in tempFiles)
                    {
                        try
                        {
                            if (File.Exists(tempFile))
                            {
                                File.Delete(tempFile);
                                System.Diagnostics.Debug.WriteLine($"🗑️ Cleaned up temp file: {tempFile}");
                            }
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"⚠️ Failed to clean up temp file {tempFile}: {ex.Message}");
                        }
                    }
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"ERROR in StartMultiDragDrop: {ex.Message}");
                System.Windows.MessageBox.Show($"Multi drag failed: {ex.Message}", "Error", 
                    System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            }
        }

        private string? CreateTempFileFromBitmap(System.Drawing.Bitmap bitmap)
        {
            try
            {
                var tempDir = Path.GetTempPath();
                var fileName = $"Screenshot_{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid():N}.png";
                var fullPath = Path.Combine(tempDir, fileName);
                
                bitmap.Save(fullPath, System.Drawing.Imaging.ImageFormat.Png);
                return fullPath;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ Failed to create temp file from bitmap: {ex.Message}");
                return null;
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
            settingsWindow.Show(); // ShowDialog() 대신 Show() 사용 (비모달)
        }


        private void MainWindow_StateChanged(object sender, EventArgs e)
        {
            System.Diagnostics.Debug.WriteLine($"🪟 Window state changed to: {this.WindowState}");
            
            // Handle minimize to tray
            if (this.WindowState == System.Windows.WindowState.Minimized && SettingsWindow.MinimizeToTray)
            {
                System.Diagnostics.Debug.WriteLine("📦 Minimizing to tray");
                this.Hide();
                return;
            }
            
            // Adjust CapturesGroupBox based on window state
            if (this.WindowState == System.Windows.WindowState.Maximized)
            {
                // When maximized, remove MinHeight to allow it to expand
                CapturesGroupBox.MinHeight = 0;
                CapturesGroupBox.Height = double.NaN; // Auto height
                System.Diagnostics.Debug.WriteLine("📐 Maximized - CapturesGroupBox expanded");
            }
            else
            {
                // When normal, set MinHeight for consistent layout
                CapturesGroupBox.MinHeight = 260;
                CapturesGroupBox.Height = double.NaN; // Auto height
                System.Diagnostics.Debug.WriteLine("📐 Normal - CapturesGroupBox min height set");
            }
            
            // Update Canvas size after state change
            this.Dispatcher.BeginInvoke(new Action(() => {
                UpdateThumbnailPositions();
            }), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        private void MainWindow_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            // X 버튼은 완전 종료 (MinimizeToTray 설정 무시)
            // 최소화 버튼만 트레이로 최소화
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

        // Handle hotkey messages and inter-process communication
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
            
            // Handle inter-process message for capture
            if (App.WM_SHOW_CAPTURE != 0 && msg == App.WM_SHOW_CAPTURE)
            {
                System.Diagnostics.Debug.WriteLine("Received capture message from another instance");
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    System.Diagnostics.Debug.WriteLine("Starting capture from inter-process message");
                    StartCapture();
                }), System.Windows.Threading.DispatcherPriority.Normal);
                handled = true;
                return IntPtr.Zero;
            }
            
            return IntPtr.Zero;
        }

        private void ShowImageZoom(Bitmap bitmap)
        {
            try
            {
                // Create temporary file for the zoom window
                var tempFile = CreateTempFile();
                if (string.IsNullOrEmpty(tempFile))
                {
                    System.Diagnostics.Debug.WriteLine("ERROR: Failed to create temp file for zoom");
                    return;
                }

                // Save bitmap to temp file
                bitmap.Save(tempFile, System.Drawing.Imaging.ImageFormat.Png);

                // Open with default image viewer
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = tempFile,
                    UseShellExecute = true
                });

                System.Diagnostics.Debug.WriteLine($"✅ Image opened in default viewer: {tempFile}");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ Failed to show image: {ex.Message}");
                MessageBox.Show($"이미지를 열 수 없습니다: {ex.Message}", "오류", 
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void SetWindowPositionToCenterLeftTop()
        {
            try
            {
                // Get working area (excluding taskbar)
                var workingArea = SystemParameters.WorkArea;
                var screenWidth = workingArea.Width;
                var screenHeight = workingArea.Height;
                
                // Calculate center-left-top position
                // Position window so its left-top corner is at center-left-top of screen
                var left = workingArea.Left + (screenWidth / 2) - (this.Width / 2);
                var top = workingArea.Top + (screenHeight / 2) - (this.Height / 2);
                
                // Adjust for better positioning (slightly more to left and top)
                left -= this.Width / 4;  // Move more to the left
                top -= this.Height / 4;  // Move more to the top
                
                // Ensure window is not positioned off-screen
                left = Math.Max(workingArea.Left, left);
                top = Math.Max(workingArea.Top, top);
                
                this.Left = left;
                this.Top = top;
                
                System.Diagnostics.Debug.WriteLine($"🪟 Window positioned at center-left-top: ({left}, {top})");
                System.Diagnostics.Debug.WriteLine($"📺 Working area: {workingArea}");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ Failed to set window position: {ex.Message}");
                // Fallback to center screen if positioning fails
                this.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }
        }

        // Windows API for getting system metrics (kept for potential future use)
        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int nIndex);

        // Thumbnail selection methods
        private void SelectThumbnail(int index)
        {
            if (index < 0 || index >= _thumbnailBorders.Count) return;

            // Clear previous single selection
            if (_selectedThumbnailIndex >= 0 && _selectedThumbnailIndex < _thumbnailBorders.Count)
            {
                if (!_selectedThumbnailIndices.Contains(_selectedThumbnailIndex))
                {
                    _thumbnailBorders[_selectedThumbnailIndex].Style = (System.Windows.Style)this.FindResource("ThumbnailBorderStyle");
                }
            }

            // Set new single selection
            _selectedThumbnailIndex = index;
            _selectedThumbnailIndices.Add(index);
            _thumbnailBorders[index].Style = (System.Windows.Style)this.FindResource("SelectedThumbnailBorderStyle");

            // Ensure focus for keyboard input
            this.Focus();
        }

        private void ToggleThumbnailSelection(int index)
        {
            if (index < 0 || index >= _thumbnailBorders.Count) return;

            if (_selectedThumbnailIndices.Contains(index))
            {
                // Deselect
                _selectedThumbnailIndices.Remove(index);
                _thumbnailBorders[index].Style = (System.Windows.Style)this.FindResource("ThumbnailBorderStyle");
                
                // Update single selection index
                if (_selectedThumbnailIndex == index)
                {
                    _selectedThumbnailIndex = _selectedThumbnailIndices.Count > 0 ? _selectedThumbnailIndices.First() : -1;
                }
            }
            else
            {
                // Select
                _selectedThumbnailIndices.Add(index);
                _thumbnailBorders[index].Style = (System.Windows.Style)this.FindResource("SelectedThumbnailBorderStyle");
                
                // Update single selection index
                _selectedThumbnailIndex = index;
            }

            // Ensure focus for keyboard input
            this.Focus();
        }

        private void ClearAllSelections()
        {
            foreach (int index in _selectedThumbnailIndices)
            {
                if (index >= 0 && index < _thumbnailBorders.Count)
                {
                    _thumbnailBorders[index].Style = (System.Windows.Style)this.FindResource("ThumbnailBorderStyle");
                }
            }
            _selectedThumbnailIndices.Clear();
            _selectedThumbnailIndex = -1;
        }

        private void SelectAllThumbnails()
        {
            ClearAllSelections();
            
            for (int i = 0; i < _thumbnailBorders.Count; i++)
            {
                _selectedThumbnailIndices.Add(i);
                _thumbnailBorders[i].Style = (System.Windows.Style)this.FindResource("SelectedThumbnailBorderStyle");
            }
            
            if (_thumbnailBorders.Count > 0)
            {
                _selectedThumbnailIndex = 0;
            }
            
            System.Diagnostics.Debug.WriteLine($"✅ Selected all {_thumbnailBorders.Count} thumbnails");
        }

        private void UpdateThumbnailPositions()
        {
            var leftPosition = 0.0;
            var maxHeight = 0.0;
            
            // Process thumbnails in forward order (newest first - index 0 is newest)
            for (int i = 0; i < CapturedImagesPanel.Children.Count; i++)
            {
                // Skip selection rectangle if present
                if (CapturedImagesPanel.Children[i] is System.Windows.Shapes.Rectangle)
                    continue;
                
                var child = CapturedImagesPanel.Children[i] as System.Windows.Controls.Border;
                if (child != null)
                {
                    System.Windows.Controls.Canvas.SetLeft(child, leftPosition);
                    System.Windows.Controls.Canvas.SetTop(child, 0);
                    leftPosition += child.ActualWidth + 10; // 10px spacing
                    
                    if (child.ActualHeight > maxHeight)
                    {
                        maxHeight = child.ActualHeight;
                    }
                }
            }
            
            // Update Canvas size to ensure it fills the available space and receives mouse events
            var minCanvasHeight = this.WindowState == System.Windows.WindowState.Maximized ? 
                CapturesScrollViewer.ActualHeight - 30 : 180; // Expand when maximized
            
            CapturedImagesPanel.Width = Math.Max(leftPosition, CapturesScrollViewer.ActualWidth - 30); // -30 for padding
            CapturedImagesPanel.Height = Math.Max(Math.Max(maxHeight + 20, minCanvasHeight), CapturesScrollViewer.ActualHeight - 30);
        }

        private void CapturedImagesPanel_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            System.Diagnostics.Debug.WriteLine($"🖱️ MouseLeftButtonDown - Sender: {sender?.GetType().Name}, OriginalSource: {e.OriginalSource?.GetType().Name}");
            
            // Check if clicking on empty space (not on any thumbnail)
            var clickedElement = e.OriginalSource as System.Windows.DependencyObject;
            
            if (clickedElement == null)
            {
                System.Diagnostics.Debug.WriteLine("⚠️ Clicked element is null");
                return;
            }
            
            var border = FindAncestor<System.Windows.Controls.Border>(clickedElement);
            var image = FindAncestor<System.Windows.Controls.Image>(clickedElement);
            
            System.Diagnostics.Debug.WriteLine($"🔍 Found Border: {border != null}, Is in list: {(border != null && _thumbnailBorders.Contains(border))}, Found Image: {image != null}");
            
            // If clicking on a thumbnail (Border or Image inside it), don't start range selection
            if ((border != null && _thumbnailBorders.Contains(border)) || image != null)
            {
                System.Diagnostics.Debug.WriteLine("👆 Clicked on thumbnail - skipping range selection, allowing thumbnail drag");
                // Don't handle the event - let it bubble to thumbnail's handler for drag
                return;
            }
            
            // Clicking on empty space - start range selection
            System.Diagnostics.Debug.WriteLine("🎯 Starting range selection on empty space");
            
            if (System.Windows.Input.Keyboard.Modifiers != System.Windows.Input.ModifierKeys.Control)
            {
                ClearAllSelections();
            }
            
            _isRangeSelecting = true;
            // Get position relative to Canvas (content of ScrollViewer)
            _rangeSelectionStart = e.GetPosition(CapturedImagesPanel);
            
            // Capture mouse on the ScrollViewer
            var scrollViewer = sender as System.Windows.Controls.ScrollViewer;
            if (scrollViewer != null)
            {
                scrollViewer.CaptureMouse();
                System.Diagnostics.Debug.WriteLine($"🎯 Mouse captured on ScrollViewer, start position: {_rangeSelectionStart}");
            }
            else
            {
                System.Diagnostics.Debug.WriteLine("⚠️ Sender is not a ScrollViewer!");
            }
            
            // Create selection rectangle
            CreateSelectionRectangle();
            
            e.Handled = true; // Prevent further processing for range selection
        }

        private void CapturedImagesPanel_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (_isRangeSelecting && e.LeftButton == System.Windows.Input.MouseButtonState.Pressed)
            {
                var currentPosition = e.GetPosition(CapturedImagesPanel);
                System.Diagnostics.Debug.WriteLine($"🖱️ MouseMove - Position: {currentPosition}");
                UpdateSelectionRectangle(_rangeSelectionStart, currentPosition);
                UpdateRangeSelection(_rangeSelectionStart, currentPosition);
            }
        }

        private void CapturedImagesPanel_MouseLeftButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (_isRangeSelecting)
            {
                _isRangeSelecting = false;
                
                // Release mouse capture on ScrollViewer
                var scrollViewer = sender as System.Windows.Controls.ScrollViewer;
                if (scrollViewer != null)
                {
                    scrollViewer.ReleaseMouseCapture();
                }
                
                RemoveSelectionRectangle();
                
                System.Diagnostics.Debug.WriteLine($"✅ Finished range selection. Selected: {_selectedThumbnailIndices.Count} items");
            }
        }

        private void CapturedImagesPanel_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
        {
            // Don't cancel range selection on mouse leave - let user continue outside panel
        }

        private void CreateSelectionRectangle()
        {
            _selectionRectangle = new System.Windows.Shapes.Rectangle
            {
                Fill = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(30, 0, 123, 255)), // Semi-transparent blue
                Stroke = System.Windows.Media.Brushes.DodgerBlue,
                StrokeThickness = 2,
                StrokeDashArray = new System.Windows.Media.DoubleCollection { 4, 4 },
                Visibility = System.Windows.Visibility.Visible
            };
            
            // Set ZIndex to ensure it's on top of thumbnails
            System.Windows.Controls.Panel.SetZIndex(_selectionRectangle, 9999);
            
            CapturedImagesPanel.Children.Add(_selectionRectangle);
        }

        private void UpdateSelectionRectangle(System.Windows.Point start, System.Windows.Point end)
        {
            if (_selectionRectangle == null) return;

            var left = Math.Min(start.X, end.X);
            var top = Math.Min(start.Y, end.Y);
            var width = Math.Abs(end.X - start.X);
            var height = Math.Abs(end.Y - start.Y);

            System.Windows.Controls.Canvas.SetLeft(_selectionRectangle, left);
            System.Windows.Controls.Canvas.SetTop(_selectionRectangle, top);
            _selectionRectangle.Width = width;
            _selectionRectangle.Height = height;
        }

        private void RemoveSelectionRectangle()
        {
            if (_selectionRectangle != null)
            {
                CapturedImagesPanel.Children.Remove(_selectionRectangle);
                _selectionRectangle = null;
            }
        }

        private void UpdateRangeSelection(System.Windows.Point start, System.Windows.Point end)
        {
            var left = Math.Min(start.X, end.X);
            var right = Math.Max(start.X, end.X);
            var top = Math.Min(start.Y, end.Y);
            var bottom = Math.Max(start.Y, end.Y);

            // Store initial selections if holding Ctrl
            var initialSelections = new HashSet<int>(_selectedThumbnailIndices);
            
            // Clear all selections first (we'll restore Ctrl selections)
            foreach (int idx in _selectedThumbnailIndices.ToList())
            {
                if (idx >= 0 && idx < _thumbnailBorders.Count)
                {
                    _thumbnailBorders[idx].Style = (System.Windows.Style)this.FindResource("ThumbnailBorderStyle");
                }
            }
            _selectedThumbnailIndices.Clear();

            // Restore initial selections if holding Ctrl
            if (System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control)
            {
                foreach (int idx in initialSelections)
                {
                    _selectedThumbnailIndices.Add(idx);
                }
            }

            // Check which thumbnails are within the selection rectangle
            for (int i = 0; i < _thumbnailBorders.Count; i++)
            {
                var border = _thumbnailBorders[i];
                
                try
                {
                    var borderPosition = border.TranslatePoint(new System.Windows.Point(0, 0), CapturedImagesPanel);
                    
                    // Check if thumbnail intersects with selection rectangle
                    if (borderPosition.X < right && 
                        borderPosition.X + border.ActualWidth > left &&
                        borderPosition.Y < bottom && 
                        borderPosition.Y + border.ActualHeight > top)
                    {
                        _selectedThumbnailIndices.Add(i);
                    }
                }
                catch
                {
                    // TranslatePoint might fail if elements are not in visual tree
                    // Use Canvas position instead
                    var canvasLeft = System.Windows.Controls.Canvas.GetLeft(border);
                    var canvasTop = System.Windows.Controls.Canvas.GetTop(border);
                    
                    if (!double.IsNaN(canvasLeft) && !double.IsNaN(canvasTop))
                    {
                        if (canvasLeft < right && 
                            canvasLeft + border.ActualWidth > left &&
                            canvasTop < bottom && 
                            canvasTop + border.ActualHeight > top)
                        {
                            _selectedThumbnailIndices.Add(i);
                        }
                    }
                }
            }

            // Apply visual style to all selected items
            foreach (int idx in _selectedThumbnailIndices)
            {
                if (idx >= 0 && idx < _thumbnailBorders.Count)
                {
                    _thumbnailBorders[idx].Style = (System.Windows.Style)this.FindResource("SelectedThumbnailBorderStyle");
                    
                    // Update active selection index
                    if (_selectedThumbnailIndex == -1 || idx < _selectedThumbnailIndex)
                    {
                        _selectedThumbnailIndex = idx;
                    }
                }
            }
        }

        private T FindAncestor<T>(System.Windows.DependencyObject current) where T : System.Windows.DependencyObject
        {
            do
            {
                if (current is T)
                {
                    return (T)current;
                }
                current = System.Windows.Media.VisualTreeHelper.GetParent(current);
            }
            while (current != null);
            return null;
        }

        private void MainWindow_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (_thumbnailBorders.Count == 0) return;

            switch (e.Key)
            {
                case System.Windows.Input.Key.Left:
                    // Move to previous thumbnail (single selection mode)
                    if (System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control)
                    {
                        // Ctrl+Left: Add previous thumbnail to selection
                        if (_selectedThumbnailIndex > 0)
                        {
                            ToggleThumbnailSelection(_selectedThumbnailIndex - 1);
                        }
                    }
                    else
                    {
                        // Normal Left: Move single selection
                        if (_selectedThumbnailIndex > 0)
                        {
                            ClearAllSelections();
                            SelectThumbnail(_selectedThumbnailIndex - 1);
                        }
                        else if (_selectedThumbnailIndex == -1)
                        {
                            // Select last thumbnail if none selected
                            SelectThumbnail(_thumbnailBorders.Count - 1);
                        }
                    }
                    e.Handled = true;
                    break;

                case System.Windows.Input.Key.Right:
                    // Move to next thumbnail (single selection mode)
                    if (System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control)
                    {
                        // Ctrl+Right: Add next thumbnail to selection
                        if (_selectedThumbnailIndex >= 0 && _selectedThumbnailIndex < _thumbnailBorders.Count - 1)
                        {
                            ToggleThumbnailSelection(_selectedThumbnailIndex + 1);
                        }
                    }
                    else
                    {
                        // Normal Right: Move single selection
                        if (_selectedThumbnailIndex >= 0 && _selectedThumbnailIndex < _thumbnailBorders.Count - 1)
                        {
                            ClearAllSelections();
                            SelectThumbnail(_selectedThumbnailIndex + 1);
                        }
                        else if (_selectedThumbnailIndex == -1)
                        {
                            // Select first thumbnail if none selected
                            SelectThumbnail(0);
                        }
                    }
                    e.Handled = true;
                    break;

                case System.Windows.Input.Key.Enter:
                    // Open selected thumbnail
                    if (_selectedThumbnailIndex >= 0 && _selectedThumbnailIndex < _thumbnailBorders.Count)
                    {
                        var filePath = _thumbnailFilePaths[_selectedThumbnailIndex];
                        if (!string.IsNullOrEmpty(filePath) && File.Exists(filePath))
                        {
                            // Open the saved file directly
                            System.Diagnostics.Debug.WriteLine($"🖼️ Opening selected thumbnail file: {filePath}");
                            try
                            {
                                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                                {
                                    FileName = filePath,
                                    UseShellExecute = true
                                });
                            }
                            catch (Exception ex)
                            {
                                System.Diagnostics.Debug.WriteLine($"❌ Failed to open file: {ex.Message}");
                            }
                        }
                        else
                        {
                            // Fallback: trigger double-click on the selected image
                            var selectedBorder = _thumbnailBorders[_selectedThumbnailIndex];
                            var image = selectedBorder.Child as System.Windows.Controls.Image;
                            if (image != null)
                            {
                                System.Diagnostics.Debug.WriteLine($"🖼️ Opening selected thumbnail at index {_selectedThumbnailIndex} (fallback)");
                                var mouseEvent = new System.Windows.Input.MouseButtonEventArgs(
                                    System.Windows.Input.Mouse.PrimaryDevice, 
                                    Environment.TickCount, 
                                    System.Windows.Input.MouseButton.Left)
                                {
                                    RoutedEvent = System.Windows.Controls.Image.MouseLeftButtonDownEvent,
                                    Source = image
                                };
                                image.RaiseEvent(mouseEvent);
                            }
                        }
                    }
                    e.Handled = true;
                    break;

                case System.Windows.Input.Key.Escape:
                    // Clear all selections
                    ClearAllSelections();
                    e.Handled = true;
                    break;

                case System.Windows.Input.Key.A:
                    // Ctrl+A: Select all thumbnails
                    if (System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control)
                    {
                        SelectAllThumbnails();
                        e.Handled = true;
                    }
                    break;
            }
        }

        // Horizontal scroll wheel handler for captures panel
        private void CapturesScrollViewer_PreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e)
        {
            if (sender is System.Windows.Controls.ScrollViewer scrollViewer)
            {
                // Always use horizontal scroll behavior
                if (e.Delta > 0)
                {
                    scrollViewer.LineLeft();
                    scrollViewer.LineLeft();
                    scrollViewer.LineLeft();
                }
                else
                {
                    scrollViewer.LineRight();
                    scrollViewer.LineRight();
                    scrollViewer.LineRight();
                }
                e.Handled = true;
            }
        }
    }
}

