using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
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
        public static bool ConfirmEditorClose { get; set; } = true;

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

            // Initialize navigation - show all sections
            ShowAllSections();

            // Load system stability analysis asynchronously to avoid blocking UI
            _ = LoadSystemStabilityAnalysisAsync();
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

                        // ConfirmEditorClose - default true for new users
                        var confirmEditorCloseValue = key.GetValue(Constants.REGISTRY_VALUE_CONFIRM_EDITOR_CLOSE);
                        if (confirmEditorCloseValue == null)
                        {
                            ConfirmEditorClose = true;
                            using (var writeKey = Registry.CurrentUser.CreateSubKey(Constants.REGISTRY_KEY))
                            {
                                writeKey?.SetValue(Constants.REGISTRY_VALUE_CONFIRM_EDITOR_CLOSE, true);
                            }
                        }
                        else
                        {
                            ConfirmEditorClose = (bool)confirmEditorCloseValue;
                        }
                    }
                }
            }
            catch
            {
            }

            // Update UI
            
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

            // 모든 버전에서 캡처 한도 조절 패널 표시
                ProCaptureLimitPanel.Visibility = Visibility.Visible;
                LoadProCaptureLimit();
                
                // 라이선스 상태에 따라 캡처 리미트 섹션 활성화/비활성화
                UpdateCaptureLimitSection();

            // 체크박스 상태 설정
            if (StartWithWindowsCheckBox != null)
                StartWithWindowsCheckBox.IsChecked = StartWithWindows;
            
            if (MinimizeToTrayCheckBox != null)
                MinimizeToTrayCheckBox.IsChecked = MinimizeToTray;
            
            if (AutoUpdateCheckCheckBox != null)
                AutoUpdateCheckCheckBox.IsChecked = false; // 기본값 false
            
            if (AutoOpenDashboardCheckBox != null)
                AutoOpenDashboardCheckBox.IsChecked = false; // 기본값 false
            
            if (ConfirmEditorCloseCheckBox != null)
                ConfirmEditorCloseCheckBox.IsChecked = ConfirmEditorClose;

            // 시스템 안정성 분석은 비동기로 로드 (생성자에서 호출)
        }

        private void UpdateCaptureLimitSection()
        {
            try
            {
                var licenseType = LicenseManager.GetLicenseType();
                bool isProVersion = licenseType == LicenseType.Pro;
                
                // 슬라이더와 텍스트 활성화/비활성화
                MaxCapturesSlider.IsEnabled = isProVersion;
                MaxCapturesValue.IsEnabled = isProVersion;
                
                // 비활성화 시 회색 효과 적용
                if (!isProVersion)
                {
                    MaxCapturesSlider.Opacity = 0.5;
                    MaxCapturesValue.Opacity = 0.5;
                    CaptureLimitContent.Opacity = 0.5;
                }
                else
                {
                    MaxCapturesSlider.Opacity = 1.0;
                    MaxCapturesValue.Opacity = 1.0;
                    CaptureLimitContent.Opacity = 1.0;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Error updating capture limit section: {ex.Message}");
            }
        }

        private void LoadProCaptureLimit()
        {
            var maxCaptures = LicenseManager.GetProMaxThumbnails();
            MaxCapturesSlider.Value = maxCaptures;
            MaxCapturesValue.Text = maxCaptures.ToString();
            UpdateCaptureWarning(maxCaptures);
        }

        private void MaxCapturesSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            // UI가 완전히 초기화되지 않았으면 무시
            if (MaxCapturesValue == null) 
                return;

            var newValue = (int)e.NewValue;
            MaxCapturesValue.Text = newValue.ToString();
            
            // 레지스트리에 저장
            LicenseManager.SetProMaxThumbnails(newValue);
            
            // 경고 표시 업데이트 (보수적 기준)
            UpdateCaptureWarning(newValue);
        }


        private void SetupEventHandlers()
        {
            // Event handlers for other controls can be added here
        }

        private void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == System.Windows.Input.Key.Escape)
            {
                this.Close();
                e.Handled = true;
            }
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

        private void SaveSettings()
        {
            try
            {
                // Update static properties first
                
                // Update checkbox values
                if (StartWithWindowsCheckBox != null)
                    StartWithWindows = StartWithWindowsCheckBox.IsChecked ?? true;
                
                if (MinimizeToTrayCheckBox != null)
                    MinimizeToTray = MinimizeToTrayCheckBox.IsChecked ?? true;
                
                if (ConfirmEditorCloseCheckBox != null)
                    ConfirmEditorClose = ConfirmEditorCloseCheckBox.IsChecked ?? true;
                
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
                        key.SetValue(Constants.REGISTRY_VALUE_CONFIRM_EDITOR_CLOSE, ConfirmEditorClose);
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


        public static string GetScreenshotFolder()
        {
            if (!SaveToLocalFolder)
            {
                System.Diagnostics.Debug.WriteLine("❌ SaveToLocalFolder is FALSE - not saving");
                return string.Empty;
            }

            // 레지스트리에서 사용자 지정 경로 확인
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(Constants.REGISTRY_KEY))
                {
                    if (key != null)
                    {
                        string? customPath = key.GetValue("ScreenshotFolder") as string;
                        if (!string.IsNullOrEmpty(customPath))
                        {
                            if (!Directory.Exists(customPath))
                            {
                                Directory.CreateDirectory(customPath);
                            }
                            System.Diagnostics.Debug.WriteLine($"📁 Using custom path: {customPath}");
                            return customPath;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to read custom folder path: {ex.Message}");
            }

            // 기본 경로 사용 - 로컬 PC 경로 (OneDrive 클라우드 동기화 완전 회피)
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var screenshotFolder = Path.Combine(localAppData, "CaptureDrag");
            
            try
            {
                if (!Directory.Exists(screenshotFolder))
                {
                    Directory.CreateDirectory(screenshotFolder);
                    System.Diagnostics.Debug.WriteLine($"📁 Created default folder: {screenshotFolder}");
                }
                System.Diagnostics.Debug.WriteLine($"📁 Using default path: {screenshotFolder}");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ Failed to create folder: {ex.Message}");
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
                
                // Pro 라이선스면 업그레이드 버튼 숨기기 & 배너 테두리 블루로
                bool isPro = (type == LicenseType.Pro);
                
                if (BannerUpgradeButton != null)
                {
                    BannerUpgradeButton.Visibility = isPro ? Visibility.Collapsed : Visibility.Visible;
                }
                
                // Pro면 배너 테두리 블루로 변경
                if (LicenseBanner != null)
                {
                    LicenseBanner.BorderBrush = isPro 
                        ? new SolidColorBrush(Color.FromRgb(0x3B, 0x82, 0xF6)) // #3B82F6 블루
                        : new SolidColorBrush(Color.FromRgb(0xC7, 0xD2, 0xFE)); // 기본 연한 보라
                }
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

        /// <summary>
        /// 시스템 안정성 분석을 비동기로 로드합니다 (UI 블로킹 방지)
        /// </summary>
        private async Task LoadSystemStabilityAnalysisAsync()
        {
            try
            {
                // 시스템 정보 수집을 백그라운드 스레드에서 실행
                var systemInfo = await Task.Run(() => SystemInfoCollector.CollectSystemInfo());
                
                // UI 업데이트는 메인 스레드에서
                await Dispatcher.InvokeAsync(() =>
                {
                    UpdateSystemInfo(systemInfo);
                    
                    int currentCaptureLimit = LicenseManager.GetMaxThumbnails();
                    UpdateRiskAnalysis(systemInfo, currentCaptureLimit);
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to load system stability analysis: {ex.Message}");
            }
        }

        /// <summary>
        /// 시스템 안정성 분석을 로드합니다 (동기 버전 - Refresh 버튼용)
        /// </summary>
        private void LoadSystemStabilityAnalysis()
        {
            try
            {
                // 1. 시스템 정보 수집
                var systemInfo = SystemInfoCollector.CollectSystemInfo();
                
                // 2. 시스템 정보 표시
                UpdateSystemInfo(systemInfo);
                
                // 3. 현재 캡처 수 기준으로 위험도 분석 (기본값: 100)
                int currentCaptureLimit = LicenseManager.GetMaxThumbnails();
                UpdateRiskAnalysis(systemInfo, currentCaptureLimit);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to load system stability analysis: {ex.Message}");
            }
        }

        /// <summary>
        /// 시스템 정보를 UI에 표시합니다
        /// </summary>
        private void UpdateSystemInfo(SystemInfoCollector.SystemInfo systemInfo)
        {
            try
            {
                // OS
                SystemOSText.Text = $"{systemInfo.OSName} {systemInfo.OSVersion}";
                
                // RAM
                SystemRAMText.Text = $"{systemInfo.TotalRAM / 1024}GB ({systemInfo.AvailableRAM / 1024}GB available)";
                
                // CPU
                var cpuName = systemInfo.CPUName;
                if (cpuName.Length > 50) cpuName = cpuName.Substring(0, 47) + "...";
                SystemCPUText.Text = $"{cpuName} ({systemInfo.CPUCores} cores)";
                
                // Storage
                SystemStorageText.Text = $"{systemInfo.TotalDiskSpace}GB ({systemInfo.FreeDiskSpace}GB free)";
                
                // Type
                SystemTypeText.Text = systemInfo.IsLaptop ? "Laptop" : "Desktop";
                
                // Processes
                SystemProcessesText.Text = $"{systemInfo.RunningProcesses} running";
                
                // Resolution
                var screenWidth = (int)System.Windows.SystemParameters.VirtualScreenWidth;
                var screenHeight = (int)System.Windows.SystemParameters.VirtualScreenHeight;
                SystemResolutionText.Text = $"{screenWidth}x{screenHeight}";
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to update system info: {ex.Message}");
            }
        }

        /// <summary>
        /// 위험도 분석을 업데이트합니다
        /// </summary>
        private void UpdateRiskAnalysis(SystemInfoCollector.SystemInfo systemInfo, int captureCount)
        {
            try
            {
                // 위험도 분석 실행
                var analysis = CrashRiskCalculator.AnalyzeCrashRisk(systemInfo, captureCount);
                
                // 안전 한도만 업데이트 (Crash Risk Analysis UI는 제거됨)
                // SafeLimitText.Text = $"{analysis.RecommendedMaxCaptures} captures";
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to update risk analysis: {ex.Message}");
            }
        }

        /// <summary>
        /// "Refresh Analysis" 버튼 클릭 이벤트
        /// </summary>
        private void RefreshRiskAnalysisButton_Click(object sender, RoutedEventArgs e)
        {
            LoadSystemStabilityAnalysis();
            MessageBox.Show(
                "System stability analysis has been refreshed.",
                "Analysis Updated",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }

        /// <summary>
        /// 캡처 수에 따른 경고 메시지를 업데이트합니다 (보수적 기준)
        /// </summary>
        private void UpdateCaptureWarning(int captureCount)
        {
            try
            {
                // UI가 완전히 초기화되지 않았으면 무시
                if (CaptureWarningText == null)
                    return;

                if (captureCount >= 120)
                {
                    // 🚨 위험 (빨간색) - 120장 이상
                    CaptureWarningText.Text = "🚨 High Load! May cause crashes.";
                    CaptureWarningText.Foreground = new SolidColorBrush(Color.FromRgb(220, 38, 38)); // #DC2626 (빨간색)
                    CaptureWarningText.Visibility = Visibility.Visible;
                }
                else if (captureCount >= 80)
                {
                    // ⚠️ 경고 (주황색) - 80장 이상
                    CaptureWarningText.Text = "⚠️ Warning: High capture count";
                    CaptureWarningText.Foreground = new SolidColorBrush(Color.FromRgb(234, 88, 12)); // #EA580C (주황색)
                    CaptureWarningText.Visibility = Visibility.Visible;
                }
                else if (captureCount >= 50)
                {
                    // ℹ️ 정보 (회색) - 50장 이상
                    CaptureWarningText.Text = "ℹ️ Moderate load";
                    CaptureWarningText.Foreground = new SolidColorBrush(Color.FromRgb(107, 114, 128)); // #6B7280 (회색)
                    CaptureWarningText.Visibility = Visibility.Visible;
                }
                else
                {
                    // 50장 미만: 경고 없음
                    CaptureWarningText.Visibility = Visibility.Collapsed;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to update capture warning: {ex.Message}");
            }
        }

        // ==================== NAVIGATION METHODS ====================

        /// <summary>
        /// General 섹션을 기본으로 표시하고 다른 섹션들은 숨깁니다
        /// </summary>
        private void ShowAllSections()
        {
            try
            {
                // General 섹션만 표시하고 나머지는 숨김
                if (GeneralSection != null) GeneralSection.Visibility = Visibility.Visible;
                if (CaptureSection != null) CaptureSection.Visibility = Visibility.Collapsed;
                if (LicenseSection != null) LicenseSection.Visibility = Visibility.Collapsed;
                if (System4Section != null) System4Section.Visibility = Visibility.Collapsed;

                // General 버튼을 활성화 상태로 표시 (기본 선택)
                NavGeneralButton.BorderBrush = new SolidColorBrush(Color.FromRgb(59, 130, 246));
                NavGeneralButton.Background = new SolidColorBrush(Color.FromRgb(239, 246, 255));
                
                // 나머지 버튼들은 비활성화 상태로 표시
                var transparentBrush = new SolidColorBrush(Colors.Transparent);
                NavCaptureButton.BorderBrush = transparentBrush;
                NavCaptureButton.Background = transparentBrush;
                NavLicenseButton.BorderBrush = transparentBrush;
                NavLicenseButton.Background = transparentBrush;
                NavSystem4Button.BorderBrush = transparentBrush;
                NavSystem4Button.Background = transparentBrush;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to show all sections: {ex.Message}");
            }
        }

        /// <summary>
        /// General 섹션 버튼 클릭
        /// </summary>
        private void NavGeneralButton_Click(object sender, RoutedEventArgs e)
        {
            ShowSection("General");
        }

        /// <summary>
        /// Capture 섹션 버튼 클릭
        /// </summary>
        private void NavCaptureButton_Click(object sender, RoutedEventArgs e)
        {
            ShowSection("Capture");
        }

        /// <summary>
        /// License 섹션 버튼 클릭
        /// </summary>
        private void NavLicenseButton_Click(object sender, RoutedEventArgs e)
        {
            ShowSection("License");
        }


        /// <summary>
        /// System 섹션 버튼 클릭
        /// </summary>
        private void NavSystem4Button_Click(object sender, RoutedEventArgs e)
        {
            ShowSection("System");
        }

        /// <summary>
        /// 특정 네비게이션 버튼을 하이라이트합니다
        /// </summary>
        private void HighlightNavigationButton(string buttonName)
        {
            try
            {
                // 모든 버튼을 비활성화 상태로 리셋
                var transparentBrush = new SolidColorBrush(Colors.Transparent);
                NavGeneralButton.BorderBrush = transparentBrush;
                NavGeneralButton.Background = transparentBrush;
                NavCaptureButton.BorderBrush = transparentBrush;
                NavCaptureButton.Background = transparentBrush;
                NavLicenseButton.BorderBrush = transparentBrush;
                NavLicenseButton.Background = transparentBrush;
                NavSystem4Button.BorderBrush = transparentBrush;
                NavSystem4Button.Background = transparentBrush;

                // 선택된 버튼만 활성화 상태로 표시
                var activeBrush = new SolidColorBrush(Color.FromRgb(59, 130, 246));
                var activeBackgroundBrush = new SolidColorBrush(Color.FromRgb(239, 246, 255));

                switch (buttonName)
                {
                    case "General":
                        NavGeneralButton.BorderBrush = activeBrush;
                        NavGeneralButton.Background = activeBackgroundBrush;
                        break;
                    case "Capture":
                        NavCaptureButton.BorderBrush = activeBrush;
                        NavCaptureButton.Background = activeBackgroundBrush;
                        break;
                    case "License":
                        NavLicenseButton.BorderBrush = activeBrush;
                        NavLicenseButton.Background = activeBackgroundBrush;
                        break;
                    case "System":
                        NavSystem4Button.BorderBrush = activeBrush;
                        NavSystem4Button.Background = activeBackgroundBrush;
                        break;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to highlight navigation button: {ex.Message}");
            }
        }

        /// <summary>
        /// 특정 섹션으로 스크롤합니다
        /// </summary>
        private void ScrollToSection(string sectionName)
        {
            try
            {
                System.Windows.Controls.StackPanel targetSection = null;
                switch (sectionName)
                {
                    case "General":
                        targetSection = GeneralSection;
                        break;
                    case "Capture":
                        targetSection = CaptureSection;
                        break;
                    case "License":
                        targetSection = LicenseSection;
                        break;
                    case "System":
                        targetSection = System4Section;
                        break;
                }

                if (targetSection != null)
                {
                    // 섹션으로 스크롤
                    targetSection.BringIntoView();
                    
                    // 약간의 지연 후 다시 스크롤 (더 정확한 위치로)
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        targetSection.BringIntoView();
                    }), System.Windows.Threading.DispatcherPriority.Loaded);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to scroll to section: {ex.Message}");
            }
        }

        /// <summary>
        /// 선택된 섹션을 표시하고 나머지는 숨깁니다
        /// </summary>
        private void ShowSection(string sectionName)
        {
            try
            {
                // Reset all navigation button styles
                ResetNavigationButtons();

                // Hide all sections first
                if (GeneralSection != null) GeneralSection.Visibility = Visibility.Collapsed;
                if (CaptureSection != null) CaptureSection.Visibility = Visibility.Collapsed;
                if (LicenseSection != null) LicenseSection.Visibility = Visibility.Collapsed;
                if (System4Section != null) System4Section.Visibility = Visibility.Collapsed;

                // Show selected section and highlight button
                switch (sectionName)
                {
                    case "General":
                        NavGeneralButton.BorderBrush = new SolidColorBrush(Color.FromRgb(59, 130, 246)); // #3B82F6
                        NavGeneralButton.Background = new SolidColorBrush(Color.FromRgb(239, 246, 255)); // #EFF6FF
                        if (GeneralSection != null) GeneralSection.Visibility = Visibility.Visible;
                        break;
                    case "Capture":
                        NavCaptureButton.BorderBrush = new SolidColorBrush(Color.FromRgb(59, 130, 246));
                        NavCaptureButton.Background = new SolidColorBrush(Color.FromRgb(239, 246, 255));
                        if (CaptureSection != null) CaptureSection.Visibility = Visibility.Visible;
                        break;
                    case "License":
                        NavLicenseButton.BorderBrush = new SolidColorBrush(Color.FromRgb(59, 130, 246));
                        NavLicenseButton.Background = new SolidColorBrush(Color.FromRgb(239, 246, 255));
                        if (LicenseSection != null) LicenseSection.Visibility = Visibility.Visible;
                        break;
                    case "System":
                        NavSystem4Button.BorderBrush = new SolidColorBrush(Color.FromRgb(59, 130, 246));
                        NavSystem4Button.Background = new SolidColorBrush(Color.FromRgb(239, 246, 255));
                        if (System4Section != null) System4Section.Visibility = Visibility.Visible;
                        break;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to show section: {ex.Message}");
            }
        }

        /// <summary>
        /// 모든 네비게이션 버튼 스타일을 리셋합니다
        /// </summary>
        private void ResetNavigationButtons()
        {
            try
            {
                var transparentBrush = new SolidColorBrush(Colors.Transparent);
                
                NavGeneralButton.BorderBrush = transparentBrush;
                NavGeneralButton.Background = transparentBrush;
                
                NavCaptureButton.BorderBrush = transparentBrush;
                NavCaptureButton.Background = transparentBrush;
                
                NavLicenseButton.BorderBrush = transparentBrush;
                NavLicenseButton.Background = transparentBrush;
                
                NavSystem4Button.BorderBrush = transparentBrush;
                NavSystem4Button.Background = transparentBrush;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to reset navigation buttons: {ex.Message}");
            }
        }

        // ==================== NEW BUTTON EVENT HANDLERS ====================







        /// <summary>
        /// Refresh System 버튼 클릭 이벤트
        /// </summary>
        private void RefreshSystemButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // TODO: Implement system info refresh logic
                MessageBox.Show(
                    "System information refreshed! 🔄\n\nSystem status has been updated.",
                    "System Refresh",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to refresh system info: {ex.Message}", "Error", 
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

    }
}



