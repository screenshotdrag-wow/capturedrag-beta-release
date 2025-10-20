using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using Microsoft.Win32;
using ScreenshotDrag.Utils;

namespace ScreenshotDrag.Windows
{
    public partial class SettingsWindow : Window
    {

        public static bool SaveToLocalFolder { get; private set; } = true;
        public static bool StartWithWindows { get; private set; } = true;
        public static bool MinimizeToTray { get; private set; } = true;
        public static bool AutoCleanup { get; private set; } = true;
        public static string StandardResolution { get; private set; } = "1920x1080";

        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        public SettingsWindow()
        {
            InitializeComponent();
            LoadSettings();
            SetupEventHandlers();
            SetupHotkeySupport();
            SetWindowPosition();
            UpdateLicenseStatus();
            UpdateCaptureInformation();

            // Show/Hide banner upgrade button depending on license
            try
            {
                var type = LicenseManager.GetLicenseType();
                if (type == LicenseType.Free && BannerUpgradeButton != null)
                    BannerUpgradeButton.Visibility = Visibility.Visible;
                else if (BannerUpgradeButton != null)
                    BannerUpgradeButton.Visibility = Visibility.Collapsed;
            }
            catch { }
        }

        private void SetWindowPosition()
        {
            // Use Owner window if available, otherwise fall back to main window
            var targetWindow = this.Owner ?? Application.Current.MainWindow;
            if (targetWindow != null)
            {
                // Calculate position relative to the target window
                var leftPosition = targetWindow.Left + (targetWindow.Width - this.Width) / 2; // Center horizontally
                var topPosition = targetWindow.Top + (targetWindow.Height - this.Height) / 2; // Center vertically
                
                // Get screen dimensions to ensure window stays within bounds
                var screenWidth = SystemParameters.VirtualScreenWidth;
                var screenHeight = SystemParameters.VirtualScreenHeight;
                
                // Ensure window doesn't go off screen horizontally
                if (leftPosition + this.Width > screenWidth)
                {
                    leftPosition = screenWidth - this.Width - 50;
                }
                
                // Ensure window doesn't go off screen vertically
                if (topPosition + this.Height > screenHeight)
                {
                    // If it would go off screen, position it above the target window instead
                    topPosition = targetWindow.Top - this.Height - 50;
                    
                    // If still off screen, center it on screen
                    if (topPosition < 50)
                    {
                        leftPosition = (screenWidth - this.Width) / 2;
                        topPosition = (screenHeight - this.Height) / 2;
                    }
                }
                
                // Ensure minimum margins from screen edges
                leftPosition = Math.Max(50, leftPosition);
                topPosition = Math.Max(50, topPosition);
                
                this.Left = leftPosition;
                this.Top = topPosition;
            }
            else
            {
                this.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }
        }

        private void LoadSettings()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(Constants.REGISTRY_KEY))
                {
                    if (key != null)
                    {
                        // SaveToLocalFolder - default true for new users
                        var saveToFolderValue = key.GetValue(Constants.REGISTRY_VALUE_SAVE_TO_FOLDER);
                        if (saveToFolderValue == null)
                        {
                            SaveToLocalFolder = true;
                            using (var writeKey = Registry.CurrentUser.CreateSubKey(Constants.REGISTRY_KEY))
                            {
                                writeKey?.SetValue(Constants.REGISTRY_VALUE_SAVE_TO_FOLDER, true);
                            }
                        }
                        else
                        {
                            SaveToLocalFolder = (bool)saveToFolderValue;
                        }

                        // StartWithWindows - default true for new users
                        var startWithWindowsValue = key.GetValue(Constants.REGISTRY_VALUE_START_WITH_WINDOWS);
                        if (startWithWindowsValue == null)
                        {
                            StartWithWindows = true;
                            using (var writeKey = Registry.CurrentUser.CreateSubKey(Constants.REGISTRY_KEY))
                            {
                                writeKey?.SetValue(Constants.REGISTRY_VALUE_START_WITH_WINDOWS, true);
                            }
                        }
                        else
                        {
                            StartWithWindows = (bool)startWithWindowsValue;
                        }

                        // MinimizeToTray - default true for new users
                        var minimizeToTrayValue = key.GetValue(Constants.REGISTRY_VALUE_MINIMIZE_TO_TRAY);
                        if (minimizeToTrayValue == null)
                        {
                            MinimizeToTray = true;
                            using (var writeKey = Registry.CurrentUser.CreateSubKey(Constants.REGISTRY_KEY))
                            {
                                writeKey?.SetValue(Constants.REGISTRY_VALUE_MINIMIZE_TO_TRAY, true);
                            }
                        }
                        else
                        {
                            MinimizeToTray = (bool)minimizeToTrayValue;
                        }

                        // AutoCleanup - default true for new users
                        var autoCleanupValue = key.GetValue(Constants.REGISTRY_VALUE_AUTO_CLEANUP);
                        if (autoCleanupValue == null)
                        {
                            AutoCleanup = true;
                            using (var writeKey = Registry.CurrentUser.CreateSubKey(Constants.REGISTRY_KEY))
                            {
                                writeKey?.SetValue(Constants.REGISTRY_VALUE_AUTO_CLEANUP, true);
                            }
                        }
                        else
                        {
                            AutoCleanup = (bool)autoCleanupValue;
                        }

                        StandardResolution = (string)(key.GetValue(Constants.REGISTRY_VALUE_STANDARD_RESOLUTION) ?? "1920x1080");
                    }
                }
            }
            catch
            {
            }

            // Update UI
            StartWithWindowsCheckBox.IsChecked = StartWithWindows;
            MinimizeToTrayCheckBox.IsChecked = MinimizeToTray;
            
            // Set resolution combo box
            foreach (System.Windows.Controls.ComboBoxItem item in ResolutionComboBox.Items)
            {
                if (item.Tag?.ToString() == StandardResolution)
                {
                    ResolutionComboBox.SelectedItem = item;
                    break;
                }
            }
            // Default to first item if not found
            if (ResolutionComboBox.SelectedItem == null && ResolutionComboBox.Items.Count > 0)
            {
                ResolutionComboBox.SelectedIndex = 1; // Default to 1920x1080
            }
        }

        private void SetupEventHandlers()
        {
            // Event handlers for other controls can be added here
        }

        private void OKButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // Save settings
                SaveSettings();
                this.Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to save settings: {ex.Message}", "Error", 
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }

        private void SaveSettings()
        {
            try
            {
                // Update static properties first
                StartWithWindows = StartWithWindowsCheckBox.IsChecked ?? false;
                MinimizeToTray = MinimizeToTrayCheckBox.IsChecked ?? true;
                
                // Get selected resolution
                if (ResolutionComboBox.SelectedItem is System.Windows.Controls.ComboBoxItem selectedItem)
                {
                    StandardResolution = selectedItem.Tag?.ToString() ?? "1920x1080";
                }
                else
                {
                    // Fallback if no item selected
                    StandardResolution = "1920x1080";
                }

                // Save to registry
                using (var key = Registry.CurrentUser.CreateSubKey(Constants.REGISTRY_KEY))
                {
                    if (key != null)
                    {
                        key.SetValue(Constants.REGISTRY_VALUE_SAVE_TO_FOLDER, SaveToLocalFolder);
                        key.SetValue(Constants.REGISTRY_VALUE_START_WITH_WINDOWS, StartWithWindows);
                        key.SetValue(Constants.REGISTRY_VALUE_MINIMIZE_TO_TRAY, MinimizeToTray);
                        key.SetValue(Constants.REGISTRY_VALUE_STANDARD_RESOLUTION, StandardResolution);
                    }
                    else
                    {
                        throw new InvalidOperationException("Failed to create registry key");
                    }
                }
                
                try
                {
                    SetStartupWithWindows(StartWithWindows);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"⚠️ Failed to set startup with Windows: {ex.Message}");
                }
            }
            catch
            {
                throw;
            }
        }
        
        private void SetStartupWithWindows(bool enable)
        {
            const string startupKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
            const string appName = "ScreenshotDrag";
            
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(startupKeyPath, true))
                {
                    if (key == null)
                    {
                        return;
                    }
                    
                    if (enable)
                    {
                        var exePath = System.Environment.ProcessPath ?? 
                                     System.IO.Path.Combine(AppContext.BaseDirectory, "ScreenshotDrag.exe");
                        
                        if (string.IsNullOrEmpty(exePath) || !System.IO.File.Exists(exePath))
                        {
                            return;
                        }
                        
                        key.SetValue(appName, $"\"{exePath}\"");
                    }
                    else
                    {
                        if (key.GetValue(appName) != null)
                        {
                            key.DeleteValue(appName);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to remove startup registry entry: {ex.Message}");
            }
        }

        private void FolderPathTextBlock_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            try
            {
                var documentsPath = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                var screenshotFolder = Path.Combine(documentsPath, "ScreenshotDrag");
                
                // Create folder if it doesn't exist
                if (!Directory.Exists(screenshotFolder))
                {
                    Directory.CreateDirectory(screenshotFolder);
                }

                // Open folder in Windows Explorer
                System.Diagnostics.Process.Start("explorer.exe", screenshotFolder);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to open folder: {ex.Message}", "Error", 
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        public static string GetScreenshotFolder()
        {
            if (!SaveToLocalFolder)
                return string.Empty;

            var documentsPath = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            var screenshotFolder = Path.Combine(documentsPath, "ScreenshotDrag");
            
            if (!Directory.Exists(screenshotFolder))
            {
                Directory.CreateDirectory(screenshotFolder);
            }

            return screenshotFolder;
        }

        private void SetupHotkeySupport()
        {
            // Settings window initialization
        }

        protected override void OnClosed(EventArgs e)
        {
            base.OnClosed(e);
        }

        private void UpdateLicenseStatus()
        {
            var info = LicenseManager.GetLicenseInfo();
            LicenseStatusText.Text = info;
            if (LicenseBannerText != null)
            {
                var type = LicenseManager.GetLicenseType();
                LicenseBannerText.Text = $"License: {type}";
                if (BannerUpgradeButton != null)
                    BannerUpgradeButton.Visibility = type == LicenseType.Free ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private void BannerUpgradeButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (LicenseManager.GetLicenseType() == LicenseType.Pro) return;
                var win = new UpgradeWindow { Owner = this };
                var result = win.ShowDialog();
                if (result == true && win.GoUpgrade)
                {
                    // Open activation section
                    ActivateLicenseButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to open upgrade: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ActivateLicenseButton_Click(object sender, RoutedEventArgs e)
        {
            // 간단한 입력 다이얼로그
            var inputDialog = new Window
            {
                Title = "Activate Pro License",
                Width = 400,
                Height = 200,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                ResizeMode = ResizeMode.NoResize
            };

            var stackPanel = new System.Windows.Controls.StackPanel
            {
                Margin = new Thickness(20)
            };

            var label = new System.Windows.Controls.TextBlock
            {
                Text = "Enter License Key (XXXX-XXXX-XXXX-XXXX):",
                Margin = new Thickness(0, 0, 0, 10)
            };

            var textBox = new System.Windows.Controls.TextBox
            {
                FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                FontSize = 14,
                Padding = new Thickness(5),
                MaxLength = 19
            };

            var buttonPanel = new System.Windows.Controls.StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 20, 0, 0)
            };

            var okButton = new System.Windows.Controls.Button
            {
                Content = "Activate",
                Width = 80,
                Height = 30,
                Margin = new Thickness(0, 0, 10, 0)
            };

            var cancelButton = new System.Windows.Controls.Button
            {
                Content = "Cancel",
                Width = 80,
                Height = 30
            };

            okButton.Click += (s, args) =>
            {
                string licenseKey = textBox.Text.Trim();
                if (LicenseManager.ActivateLicense(licenseKey))
                {
                    MessageBox.Show(
                        "🎉 Pro activated!\n\n" +
                        "You now have a lifetime Pro license.\n" +
                        "New captures will be saved without a watermark.\n\n" +
                        "Note: Existing saved images keep their current watermark.",
                        "Pro Activation – Lifetime",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                    
                    UpdateLicenseStatus();
                    
                    // Notify main window to refresh
                    if (Owner is MainWindow mainWindow)
                    {
                        mainWindow.RefreshLicenseStatus();
                    }
                    
                    inputDialog.Close();
                }
                else
                {
                    MessageBox.Show(
                        "License activation failed.\n\n" +
                        "Please check your license key and try again.",
                        "Activation Failed",
                        MessageBoxButton.OK,
                        MessageBoxImage.Error);
                }
            };

            cancelButton.Click += (s, args) => inputDialog.Close();

            buttonPanel.Children.Add(okButton);
            buttonPanel.Children.Add(cancelButton);

            stackPanel.Children.Add(label);
            stackPanel.Children.Add(textBox);
            stackPanel.Children.Add(buttonPanel);

            inputDialog.Content = stackPanel;
            inputDialog.ShowDialog();
        }

        private void GenerateTestKeyButton_Click(object sender, RoutedEventArgs e)
        {
            // 테스트 키 생성
            string testKey = LicenseKeyGenerator.GenerateValidKey();
            
            // 클립보드에 복사
            try
            {
                Clipboard.SetText(testKey);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to copy test key to clipboard: {ex.Message}");
            }
            
            // 화면에 표시
            TestKeyText.Text = $"테스트 키 생성됨 (클립보드에 복사됨):\n{testKey}\n\n" +
                              "이 키를 위의 'Activate Pro License' 버튼으로 활성화할 수 있습니다.";
            TestKeyText.Visibility = Visibility.Visible;
            
            MessageBox.Show(
                $"테스트 라이선스 키가 생성되었습니다!\n\n" +
                $"키: {testKey}\n\n" +
                "클립보드에 복사되었습니다.\n" +
                "'Activate Pro License' 버튼을 눌러 활성화하세요.",
                "테스트 키 생성",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }

        private void ResetToFreeButton_Click(object sender, RoutedEventArgs e)
        {
            var result = MessageBox.Show(
                "Reset license to Free version?\n\n" +
                "This is for testing purposes only.\n" +
                "Pro license will be deactivated and watermark will appear again.",
                "Reset to Free",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (result == MessageBoxResult.Yes)
            {
                LicenseManager.ResetToFree();
                UpdateLicenseStatus();
                
                // Notify main window to refresh
                if (Owner is MainWindow mainWindow)
                {
                    mainWindow.RefreshLicenseStatus();
                }
                
                MessageBox.Show(
                    "Reset to Free version complete! 🔄\n\n" +
                    "Watermark will appear on next capture.",
                    "Reset Complete",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
        }

        private void RefreshCaptureInfoButton_Click(object sender, RoutedEventArgs e)
        {
            UpdateCaptureInformation();
        }

        private void UpdateCaptureInformation()
        {
            try
            {
                // Get screen resolution information
                var screenWidth = (int)SystemParameters.VirtualScreenWidth;
                var screenHeight = (int)SystemParameters.VirtualScreenHeight;
                var screenLeft = (int)SystemParameters.VirtualScreenLeft;
                var screenTop = (int)SystemParameters.VirtualScreenTop;

                // Update resolution text
                CurrentResolutionText.Text = $"{screenWidth} × {screenHeight} pixels";

                // Update format text (PNG is always used)
                CurrentFormatText.Text = "PNG (Lossless Compression)";

                // Update quality text
                CurrentQualityText.Text = "Maximum (Lossless)";

                // Calculate estimated file size
                // PNG typically uses 3-4 bytes per pixel for RGB images
                var estimatedBytesPerPixel = 3.5; // Average for PNG compression
                var totalPixels = screenWidth * screenHeight;
                var estimatedBytes = totalPixels * estimatedBytesPerPixel;
                var estimatedMB = estimatedBytes / (1024.0 * 1024.0);
                
                if (estimatedMB >= 1.0)
                {
                    CurrentFileSizeText.Text = $"{estimatedMB:F1} MB (estimated)";
                }
                else
                {
                    var estimatedKB = estimatedBytes / 1024.0;
                    CurrentFileSizeText.Text = $"{estimatedKB:F0} KB (estimated)";
                }

                // Update monitor information
                var screens = System.Windows.Forms.Screen.AllScreens;
                if (screens.Length == 1)
                {
                    var screen = screens[0];
                    CurrentMonitorText.Text = $"1 Monitor: {screen.Bounds.Width}×{screen.Bounds.Height} @ {screen.Bounds.X},{screen.Bounds.Y}";
                }
                else
                {
                    var monitorInfo = $"{screens.Length} Monitors: ";
                    for (int i = 0; i < screens.Length; i++)
                    {
                        var screen = screens[i];
                        var isPrimary = screen.Primary ? " (Primary)" : "";
                        monitorInfo += $"{screen.Bounds.Width}×{screen.Bounds.Height}{isPrimary}";
                        if (i < screens.Length - 1) monitorInfo += ", ";
                    }
                    CurrentMonitorText.Text = monitorInfo;
                }
            }
            catch (Exception ex)
            {
                // Fallback values if there's an error
                CurrentResolutionText.Text = "Unable to detect";
                CurrentFormatText.Text = "PNG (Lossless)";
                CurrentQualityText.Text = "Maximum (Lossless)";
                CurrentFileSizeText.Text = "Unknown";
                CurrentMonitorText.Text = "Unable to detect";
                
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to update capture information: {ex.Message}");
            }
        }
    }
}



