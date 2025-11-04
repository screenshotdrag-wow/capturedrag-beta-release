using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Microsoft.Win32;
using ScreenshotDrag.Utils;

namespace ScreenshotDrag.Windows
{
    public partial class SettingsWindow : Window
    {

        public static bool SaveToLocalFolder { get; private set; } = true;
        public static bool StartWithWindows { get; private set; } = true;
        public static bool MinimizeToTray { get; private set; } = true;
        public static bool AutoUpdateCheck { get; private set; } = true;
        public static bool AutoOpenDashboard { get; private set; } = false;
        public static bool AutoCleanup { get; private set; } = true;
        public static string StandardResolution { get; private set; } = "original";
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
        
        /// <summary>
        /// 특정 섹션을 표시하도록 설정창을 엽니다
        /// </summary>
        /// <param name="sectionName">표시할 섹션 이름 ("General", "Capture", "License", "System")</param>
        public SettingsWindow(string sectionName) : this()
        {
            // 창이 로드된 후 섹션 전환
            this.Loaded += (s, e) =>
            {
                ShowSection(sectionName);
            };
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
                            // DWORD (0 or 1) or bool 모두 처리
                            if (minimizeToTrayValue is int intValue)
                            {
                                MinimizeToTray = intValue != 0;
                            }
                            else if (minimizeToTrayValue is bool boolValue)
                            {
                                MinimizeToTray = boolValue;
                            }
                            else
                            {
                                MinimizeToTray = (bool)minimizeToTrayValue;
                            }
                        }

                        // AutoUpdateCheck - default true for new users
                        var autoUpdateCheckValue = key.GetValue(Constants.REGISTRY_VALUE_AUTO_UPDATE_CHECK);
                        if (autoUpdateCheckValue == null)
                        {
                            AutoUpdateCheck = true;
                            using (var writeKey = Registry.CurrentUser.CreateSubKey(Constants.REGISTRY_KEY))
                            {
                                writeKey?.SetValue(Constants.REGISTRY_VALUE_AUTO_UPDATE_CHECK, true);
                            }
                        }
                        else
                        {
                            // DWORD (0 or 1) or bool 모두 처리
                            if (autoUpdateCheckValue is int intValue)
                            {
                                AutoUpdateCheck = intValue != 0;
                            }
                            else if (autoUpdateCheckValue is bool boolValue)
                            {
                                AutoUpdateCheck = boolValue;
                            }
                            else
                            {
                                AutoUpdateCheck = Convert.ToBoolean(autoUpdateCheckValue);
                            }
                        }

                        // AutoOpenDashboard - default false for new users
                        var autoOpenDashboardValue = key.GetValue(Constants.REGISTRY_VALUE_AUTO_OPEN_DASHBOARD);
                        if (autoOpenDashboardValue == null)
                        {
                            AutoOpenDashboard = false;
                            using (var writeKey = Registry.CurrentUser.CreateSubKey(Constants.REGISTRY_KEY))
                            {
                                writeKey?.SetValue(Constants.REGISTRY_VALUE_AUTO_OPEN_DASHBOARD, false);
                            }
                        }
                        else
                        {
                            // DWORD (0 or 1) or bool 모두 처리
                            if (autoOpenDashboardValue is int intValue)
                            {
                                AutoOpenDashboard = intValue != 0;
                            }
                            else if (autoOpenDashboardValue is bool boolValue)
                            {
                                AutoOpenDashboard = boolValue;
                            }
                            else
                            {
                                AutoOpenDashboard = Convert.ToBoolean(autoOpenDashboardValue);
                            }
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

                        StandardResolution = (string)(key.GetValue(Constants.REGISTRY_VALUE_STANDARD_RESOLUTION) ?? "original");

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
                            // DWORD (0 or 1) or bool 모두 처리
                            if (confirmEditorCloseValue is int intValue)
                            {
                                ConfirmEditorClose = intValue != 0;
                            }
                            else if (confirmEditorCloseValue is bool boolValue)
                            {
                                ConfirmEditorClose = boolValue;
                            }
                            else
                            {
                                ConfirmEditorClose = (bool)confirmEditorCloseValue;
                            }
                        }
                    }
                }
            }
            catch
            {
            }

            // Update UI
            
            // Resolution is always "original" - no combo box needed
            StandardResolution = "original";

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
                AutoUpdateCheckCheckBox.IsChecked = AutoUpdateCheck;
            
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
            // ValueChanged 이벤트가 발생하지 않도록 하기 위해 ValueChanged 핸들러를 일시적으로 제거
            MaxCapturesSlider.ValueChanged -= MaxCapturesSlider_ValueChanged;
            MaxCapturesSlider.Value = maxCaptures;
            MaxCapturesSlider.ValueChanged += MaxCapturesSlider_ValueChanged;
            
            UpdateCaptureLimitValue(maxCaptures);
            UpdateCaptureWarning(maxCaptures);
        }

        private void MaxCapturesSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            // UI가 완전히 초기화되지 않았으면 무시
            if (MaxCapturesValue == null) 
                return;

            var newValue = (int)e.NewValue;
            UpdateCaptureLimitValue(newValue);
            
            // 자동 저장 제거 - Save 버튼을 눌러야만 저장됨
            // LicenseManager.SetProMaxThumbnails(newValue); // 주석 처리
            
            // 경고 표시 업데이트 (보수적 기준)
            UpdateCaptureWarning(newValue);
            
            // ActiveTrack 너비 업데이트
            UpdateActiveTrackWidth();
            
            // Tooltip 업데이트
            if (MaxCapturesSlider != null)
            {
                MaxCapturesSlider.ToolTip = $"Capture Limit: {newValue}";
            }
            
            // 메인 윈도우의 카운팅 즉시 업데이트하지 않음 - Save 버튼 클릭 시에만 업데이트
            // UpdateMainWindowCaptureCount(); // 주석 처리
        }

        private void UpdateCaptureLimitValue(int value)
        {
            if (MaxCapturesValue != null)
            {
                MaxCapturesValue.Text = value.ToString();
            }
            
            // 초록색에서 빨간색으로 점진적으로 변경 (10 = 초록, 100 = 빨강)
            // 색상 보간: 초록색 (#10B981) -> 노란색 (#F59E0B) -> 빨간색 (#EF4444)
            Color currentColor;
            Color currentColor2;
            Color currentLight;
            Color currentBorder;
            
            // 값 범위: 10 (최소) ~ 100 (최대)
            // 10: 초록색, 55: 노란색, 100: 빨간색
            if (value <= 10)
                {
                // 초록색
                currentColor = Color.FromRgb(16, 185, 129); // #10B981
                currentColor2 = Color.FromRgb(5, 150, 105); // #059669
                currentLight = Color.FromRgb(236, 253, 245); // #ECFDF5
                currentBorder = Color.FromRgb(16, 185, 129); // #10B981
                }
            else if (value >= 100)
                {
                // 빨간색 (강도 연하게 조정)
                currentColor = Color.FromRgb(248, 113, 113); // #F87171 (연한 빨강)
                currentColor2 = Color.FromRgb(239, 68, 68); // #EF4444 (중간 빨강)
                currentLight = Color.FromRgb(254, 242, 242); // #FEF2F2
                currentBorder = Color.FromRgb(248, 113, 113); // #F87171 (연한 빨강)
                }
            else
            {
                // 중간값: 보간 계산
                // 10 ~ 55: 초록 -> 노란
                // 55 ~ 100: 노란 -> 빨강
                double ratio;
                if (value <= 55)
                {
                    // 초록 -> 노란 (10~55)
                    ratio = (value - 10.0) / 45.0; // 0.0 (value=10) ~ 1.0 (value=55)
                    currentColor = InterpolateColor(
                        Color.FromRgb(16, 185, 129), // 초록
                        Color.FromRgb(245, 158, 11), // 노란
                        ratio);
                    currentColor2 = InterpolateColor(
                        Color.FromRgb(5, 150, 105), // 초록 어두운
                        Color.FromRgb(217, 119, 6), // 노란 어두운
                        ratio);
                    currentLight = InterpolateColor(
                        Color.FromRgb(236, 253, 245), // 초록 밝은
                        Color.FromRgb(255, 251, 235), // 노란 밝은
                        ratio);
                    currentBorder = currentColor;
                }
                else
                {
                    // 노란 -> 빨강 (55~100) (강도 연하게 조정)
                    ratio = (value - 55.0) / 45.0; // 0.0 (value=55) ~ 1.0 (value=100)
                    currentColor = InterpolateColor(
                        Color.FromRgb(245, 158, 11), // 노란
                        Color.FromRgb(248, 113, 113), // 빨강 (연한 빨강)
                        ratio);
                    currentColor2 = InterpolateColor(
                        Color.FromRgb(217, 119, 6), // 노란 어두운
                        Color.FromRgb(239, 68, 68), // 빨강 (중간 빨강)
                        ratio);
                    currentLight = InterpolateColor(
                        Color.FromRgb(255, 251, 235), // 노란 밝은
                        Color.FromRgb(254, 242, 242), // 빨강 밝은
                        ratio);
                    currentBorder = currentColor;
                }
            }
            
            // 슬라이더 색상 업데이트
            if (MaxCapturesSlider != null)
            {
                MaxCapturesSlider.Foreground = new SolidColorBrush(currentColor);
                // Thumb 색상도 업데이트
                UpdateSliderThumbColor(currentColor, currentColor2);
            }
            
            // 숫자 박스와 +/- 버튼 색상 업데이트
            if (MaxCapturesValueBorder != null)
            {
                // 숫자 박스 배경과 테두리
                MaxCapturesValueBorder.Background = new SolidColorBrush(currentLight);
                MaxCapturesValueBorder.BorderBrush = new SolidColorBrush(currentBorder);
                MaxCapturesValue.Foreground = new SolidColorBrush(currentColor);
                
                // +/- 버튼 색상 (그라데이션 배경)
                var buttonGradient = new LinearGradientBrush();
                buttonGradient.StartPoint = new System.Windows.Point(0, 0);
                buttonGradient.EndPoint = new System.Windows.Point(1, 0);
                buttonGradient.GradientStops.Add(new GradientStop(currentColor, 0));
                buttonGradient.GradientStops.Add(new GradientStop(currentColor2, 1));
                
                    if (DecreaseCaptureButton != null)
                    {
                    DecreaseCaptureButton.Background = buttonGradient;
                        DecreaseCaptureButton.Foreground = new SolidColorBrush(Colors.White);
                    DecreaseCaptureButton.BorderBrush = new SolidColorBrush(currentBorder);
                    }
                    if (IncreaseCaptureButton != null)
                    {
                    IncreaseCaptureButton.Background = buttonGradient;
                        IncreaseCaptureButton.Foreground = new SolidColorBrush(Colors.White);
                    IncreaseCaptureButton.BorderBrush = new SolidColorBrush(currentBorder);
                }
            }
            
            // +/- 버튼 활성화 상태 업데이트
                    if (DecreaseCaptureButton != null)
                    {
                DecreaseCaptureButton.IsEnabled = value > 10;
                    }
                    if (IncreaseCaptureButton != null)
                    {
                IncreaseCaptureButton.IsEnabled = value < 150;
            }
        }
        
        /// <summary>
        /// 두 색상 사이를 보간합니다
        /// </summary>
        private Color InterpolateColor(Color color1, Color color2, double ratio)
                {
            // Clamp ratio between 0 and 1
            ratio = Math.Max(0, Math.Min(1, ratio));
            
            byte r = (byte)(color1.R + (color2.R - color1.R) * ratio);
            byte g = (byte)(color1.G + (color2.G - color1.G) * ratio);
            byte b = (byte)(color1.B + (color2.B - color1.B) * ratio);
            
            return Color.FromRgb(r, g, b);
        }
        
        /// <summary>
        /// 슬라이더의 Thumb와 ActiveTrack 색상을 업데이트합니다
        /// </summary>
        private void UpdateSliderThumbColor(Color fillColor, Color strokeColor)
        {
            try
            {
                if (MaxCapturesSlider == null) return;
                
                // Slider의 Template을 적용해야 FindName이 작동함
                MaxCapturesSlider.ApplyTemplate();
                
                // Track 찾기
                var track = MaxCapturesSlider.Template?.FindName("PART_Track", MaxCapturesSlider) as System.Windows.Controls.Primitives.Track;
                if (track?.Thumb != null)
                {
                    // Thumb의 Template 적용
                    track.Thumb.ApplyTemplate();
                    
                    // Ellipse 찾기
                    var ellipse = track.Thumb.Template?.FindName("ThumbEllipse", track.Thumb) as System.Windows.Shapes.Ellipse;
                    if (ellipse != null)
                    {
                        // 색상 애니메이션으로 부드럽게 전환
                        var fillBrush = ellipse.Fill as SolidColorBrush;
                        if (fillBrush != null)
                        {
                            var colorAnimation = new ColorAnimation(fillColor, TimeSpan.FromMilliseconds(200));
                            fillBrush.BeginAnimation(SolidColorBrush.ColorProperty, colorAnimation);
                        }
                        else
                    {
                        ellipse.Fill = new SolidColorBrush(fillColor);
                        }
                        
                        var strokeBrush = ellipse.Stroke as SolidColorBrush;
                        if (strokeBrush != null)
                        {
                            var strokeAnimation = new ColorAnimation(strokeColor, TimeSpan.FromMilliseconds(200));
                            strokeBrush.BeginAnimation(SolidColorBrush.ColorProperty, strokeAnimation);
                        }
                        else
                        {
                        ellipse.Stroke = new SolidColorBrush(strokeColor);
                        }
                        
                        // DropShadowEffect도 색상에 맞게 업데이트 (애니메이션 없이)
                        if (ellipse.Effect is System.Windows.Media.Effects.DropShadowEffect shadow)
                        {
                            shadow.Color = fillColor;
                        }
                    }
                }
                
                // ActiveTrack 색상 업데이트 (애니메이션 적용)
                var activeTrack = MaxCapturesSlider.Template?.FindName("ActiveTrack", MaxCapturesSlider) as System.Windows.Controls.Border;
                if (activeTrack != null)
                {
                    var activeBrush = activeTrack.Background as SolidColorBrush;
                    if (activeBrush != null)
                    {
                        var colorAnimation = new ColorAnimation(fillColor, TimeSpan.FromMilliseconds(200));
                        activeBrush.BeginAnimation(SolidColorBrush.ColorProperty, colorAnimation);
                    }
                    else
                    {
                        activeTrack.Background = new SolidColorBrush(fillColor);
                    }
                    
                    // ActiveTrack의 그림자 효과 색상도 업데이트
                    if (activeTrack.Effect is System.Windows.Media.Effects.DropShadowEffect activeShadow)
                    {
                        activeShadow.Color = fillColor;
                    }
                    
                    // ActiveTrack의 너비를 값에 맞게 업데이트
                    UpdateActiveTrackWidth();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to update slider thumb color: {ex.Message}");
            }
        }
        
        /// <summary>
        /// ActiveTrack의 너비를 현재 슬라이더 값에 맞게 업데이트합니다
        /// </summary>
        private void UpdateActiveTrackWidth()
        {
            try
            {
                if (MaxCapturesSlider == null) return;
                
                MaxCapturesSlider.ApplyTemplate();
                
                var activeTrack = MaxCapturesSlider.Template?.FindName("ActiveTrack", MaxCapturesSlider) as System.Windows.Controls.Border;
                var activeTrackClip = MaxCapturesSlider.Template?.FindName("ActiveTrackClip", MaxCapturesSlider) as System.Windows.Media.RectangleGeometry;
                
                if (activeTrack != null && activeTrackClip != null)
                {
                    // 슬라이더의 실제 너비 계산
                    var sliderWidth = MaxCapturesSlider.ActualWidth;
                    if (sliderWidth > 0)
                    {
                        // 현재 값에 따른 비율 계산
                        var min = MaxCapturesSlider.Minimum;
                        var max = MaxCapturesSlider.Maximum;
                        var value = MaxCapturesSlider.Value;
                        var ratio = (value - min) / (max - min);
                        var activeWidth = sliderWidth * ratio;
                        
                        // ActiveTrack Clip 업데이트
                        activeTrackClip.Rect = new System.Windows.Rect(0, 0, activeWidth, activeTrack.Height);
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to update active track width: {ex.Message}");
            }
        }
        
        private void DecreaseCaptureButton_Click(object sender, RoutedEventArgs e)
        {
            if (MaxCapturesSlider == null) return;
            
            int currentValue = (int)MaxCapturesSlider.Value;
            if (currentValue > 10)
            {
                MaxCapturesSlider.Value = currentValue - 1;
                // 자동 저장 제거 - Save 버튼을 눌러야만 저장됨
                // UpdateMainWindowCaptureCount(); // 주석 처리
            }
        }
        
        private void IncreaseCaptureButton_Click(object sender, RoutedEventArgs e)
        {
            if (MaxCapturesSlider == null) return;
            
            int currentValue = (int)MaxCapturesSlider.Value;
            if (currentValue < 150)
            {
                MaxCapturesSlider.Value = currentValue + 1;
                // 자동 저장 제거 - Save 버튼을 눌러야만 저장됨
                // UpdateMainWindowCaptureCount(); // 주석 처리
            }
        }
        
        /// <summary>
        /// 메인 윈도우의 캡처 카운팅을 즉시 업데이트합니다
        /// </summary>
        private void UpdateMainWindowCaptureCount()
        {
            try
            {
                // Application.Current.Windows를 통해 MainWindow 찾기
                foreach (Window window in Application.Current.Windows)
                {
                    if (window is MainWindow mainWindow)
                    {
                        // MainWindow의 UpdateCaptureCountDisplay 메서드 직접 호출
                        mainWindow.UpdateCaptureCountDisplay();
                        System.Diagnostics.Debug.WriteLine($"✅ Main window capture count updated immediately");
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to update main window capture count: {ex.Message}");
            }
        }
        
        /// <summary>
        /// 메인 윈도우와 멀티캡쳐 툴바의 캡처 카운팅을 업데이트합니다
        /// </summary>
        private void UpdateMainWindowAndToolbarCaptureCount()
        {
            try
            {
                // Application.Current.Windows를 통해 MainWindow 찾기
                foreach (Window window in Application.Current.Windows)
                {
                    if (window is MainWindow mainWindow)
                    {
                        // MainWindow의 UpdateCaptureCountDisplay 메서드 직접 호출
                        mainWindow.UpdateCaptureCountDisplay();
                        System.Diagnostics.Debug.WriteLine($"✅ Main window capture count updated from Save button");
                        
                        // 멀티캡쳐 툴바 업데이트 (리플렉션 사용)
                        var captureToolbarField = typeof(MainWindow).GetField("_captureToolbar", 
                            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                        if (captureToolbarField != null)
                        {
                            var captureToolbar = captureToolbarField.GetValue(mainWindow);
                            if (captureToolbar != null)
                            {
                                var updateCaptureCountMethod = captureToolbar.GetType().GetMethod("UpdateCaptureCount");
                                if (updateCaptureCountMethod != null)
                                {
                                    updateCaptureCountMethod.Invoke(captureToolbar, null);
                                    System.Diagnostics.Debug.WriteLine($"✅ Multi-capture toolbar capture count updated from Save button");
                                }
                            }
                        }
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to update main window and toolbar capture count: {ex.Message}");
            }
        }


        private void SetupEventHandlers()
        {
            // 슬라이더 크기 변경 시 ActiveTrack 업데이트
            if (MaxCapturesSlider != null)
            {
                MaxCapturesSlider.SizeChanged += (s, e) =>
                {
                    UpdateActiveTrackWidth();
                };
                
                MaxCapturesSlider.Loaded += (s, e) =>
                {
                    UpdateActiveTrackWidth();
                };
            }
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

        private void GeneralSaveButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // Save settings without closing window
                SaveSettings();
                // 팝업 없이 저장만 수행
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to save settings: {ex.Message}", "Error", 
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void CaptureSaveButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // Save all settings including capture limit without showing popup
                SaveSettings();
                // 팝업 없이 저장만 수행
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to save settings: {ex.Message}", "Error", 
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void LicenseSaveButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // Save settings without showing popup
                SaveSettings();
                // 팝업 없이 저장만 수행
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
                
                if (AutoUpdateCheckCheckBox != null)
                    AutoUpdateCheck = AutoUpdateCheckCheckBox.IsChecked ?? true;
                
                if (ConfirmEditorCloseCheckBox != null)
                    ConfirmEditorClose = ConfirmEditorCloseCheckBox.IsChecked ?? true;
                
                // Resolution is always "original"
                StandardResolution = "original";
                
                // 캡처 리미트 저장 (Pro 버전인 경우)
                if (MaxCapturesSlider != null && LicenseManager.GetLicenseType() == LicenseType.Pro)
                {
                    var currentValue = (int)MaxCapturesSlider.Value;
                    LicenseManager.SetProMaxThumbnails(currentValue);
                    
                    // 메인 윈도우와 멀티캡쳐 툴바 카운터 업데이트
                    UpdateMainWindowAndToolbarCaptureCount();
                }

                // Save to registry
                using (var key = Registry.CurrentUser.CreateSubKey(Constants.REGISTRY_KEY))
                {
                    if (key != null)
                    {
                        key.SetValue(Constants.REGISTRY_VALUE_SAVE_TO_FOLDER, SaveToLocalFolder);
                        key.SetValue(Constants.REGISTRY_VALUE_START_WITH_WINDOWS, StartWithWindows);
                        key.SetValue(Constants.REGISTRY_VALUE_MINIMIZE_TO_TRAY, MinimizeToTray);
                        key.SetValue(Constants.REGISTRY_VALUE_AUTO_UPDATE_CHECK, AutoUpdateCheck ? 1 : 0, RegistryValueKind.DWord);
                        key.SetValue(Constants.REGISTRY_VALUE_AUTO_OPEN_DASHBOARD, AutoOpenDashboard ? 1 : 0, RegistryValueKind.DWord);
                        key.SetValue(Constants.REGISTRY_VALUE_CONFIRM_EDITOR_CLOSE, ConfirmEditorClose ? 1 : 0, RegistryValueKind.DWord);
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

            // 기본 경로 사용 - Pictures 폴더
            var picturesFolder = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            var screenshotFolder = Path.Combine(picturesFolder, "CaptureDrag");
            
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
                bool isPro = (type == LicenseType.Pro);
                
                // 라이선스 타입에 따른 배너 텍스트 설정
                LicenseBannerText.Text = isPro ? "Pro" : "Free";
                
                // 아이콘 설정
                var bannerIcon = this.FindName("LicenseBannerIcon") as System.Windows.Controls.TextBlock;
                if (bannerIcon != null)
                {
                    bannerIcon.Text = isPro ? "✨" : "🔒";
                    bannerIcon.Opacity = isPro ? 1.0 : 0.6;
                }
                
                // 메인 텍스트 색상 설정
                LicenseBannerText.Foreground = isPro 
                    ? new SolidColorBrush(Color.FromRgb(0x1E, 0x40, 0xAF)) // 진한 파란색
                    : new SolidColorBrush(Color.FromRgb(0x6B, 0x72, 0x80)); // 회색
                
                if (BannerUpgradeButton != null)
                {
                    BannerUpgradeButton.Visibility = isPro ? Visibility.Collapsed : Visibility.Visible;
                }
                
                // 배너 배경 및 테두리 설정
                if (LicenseBanner != null)
                {
                    if (isPro)
                    {
                        // Pro 버전: 파란색 그라데이션 배경
                        var gradientBrush = new LinearGradientBrush();
                        gradientBrush.StartPoint = new System.Windows.Point(0, 0);
                        gradientBrush.EndPoint = new System.Windows.Point(1, 1);
                        gradientBrush.GradientStops.Add(new GradientStop(Color.FromRgb(0xDB, 0xEA, 0xFE), 0)); // #DBEAFE
                        gradientBrush.GradientStops.Add(new GradientStop(Color.FromRgb(0xBF, 0xDB, 0xFE), 0.5)); // #BFDBFE
                        gradientBrush.GradientStops.Add(new GradientStop(Color.FromRgb(0x93, 0xC5, 0xFD), 1)); // #93C5FD
                        LicenseBanner.Background = gradientBrush;
                        LicenseBanner.BorderBrush = new SolidColorBrush(Color.FromRgb(0x3B, 0x82, 0xF6)); // #3B82F6
                        LicenseBanner.BorderThickness = new System.Windows.Thickness(2);
                    }
                    else
                    {
                        // Free 버전: 회색 배경 (비활성 느낌)
                        LicenseBanner.Background = new SolidColorBrush(Color.FromRgb(0xF3, 0xF4, 0xF6)); // #F3F4F6
                        LicenseBanner.BorderBrush = new SolidColorBrush(Color.FromRgb(0xD1, 0xD5, 0xDB)); // #D1D5DB
                        LicenseBanner.BorderThickness = new System.Windows.Thickness(2);
                    }
                }
            }
        }

        private void BannerUpgradeButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (LicenseManager.GetLicenseType() == LicenseType.Pro) return;
                
                // 라이선스 섹션으로 이동
                ShowSection("License");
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
            // 팝업 없이 자동으로 업데이트만 수행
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

                // 경고 메시지 비활성화 - 항상 숨김
                CaptureWarningText.Visibility = Visibility.Collapsed;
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
                // 멀티캡쳐 색상: #1E3A8A → #1E40AF
                var multiCaptureGradient = new LinearGradientBrush
                {
                    StartPoint = new System.Windows.Point(0, 0),
                    EndPoint = new System.Windows.Point(1, 0)
                };
                multiCaptureGradient.GradientStops.Add(new GradientStop(Color.FromRgb(30, 58, 138), 0)); // #1E3A8A
                multiCaptureGradient.GradientStops.Add(new GradientStop(Color.FromRgb(30, 64, 175), 1)); // #1E40AF
                
                // 선택된 버튼 (General) - 약간의 배경색과 굵은 텍스트
                NavGeneralButton.BorderBrush = new SolidColorBrush(Colors.Transparent);
                NavGeneralButton.Background = new SolidColorBrush(Color.FromRgb(243, 244, 246)); // #F3F4F6 연한 회색
                NavGeneralButton.FontWeight = FontWeights.Bold;
                
                // 나머지 버튼들은 비활성화 상태로 표시 (검정색 텍스트)
                var transparentBrush = new SolidColorBrush(Colors.Transparent);
                var inactiveForeground = new SolidColorBrush(Color.FromRgb(31, 41, 55)); // #1F2937
                NavCaptureButton.BorderBrush = transparentBrush;
                NavCaptureButton.Background = transparentBrush;
                NavCaptureButton.Foreground = inactiveForeground;
                NavCaptureButton.FontWeight = FontWeights.Normal;
                NavLicenseButton.BorderBrush = transparentBrush;
                NavLicenseButton.Background = transparentBrush;
                NavLicenseButton.Foreground = inactiveForeground;
                NavLicenseButton.FontWeight = FontWeights.Normal;
                NavSystem4Button.BorderBrush = transparentBrush;
                NavSystem4Button.Background = transparentBrush;
                NavSystem4Button.Foreground = inactiveForeground;
                NavSystem4Button.FontWeight = FontWeights.Normal;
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
                // 멀티캡쳐 색상 그라데이션
                var multiCaptureGradient = new LinearGradientBrush
                {
                    StartPoint = new System.Windows.Point(0, 0),
                    EndPoint = new System.Windows.Point(1, 0)
                };
                multiCaptureGradient.GradientStops.Add(new GradientStop(Color.FromRgb(30, 58, 138), 0)); // #1E3A8A
                multiCaptureGradient.GradientStops.Add(new GradientStop(Color.FromRgb(30, 64, 175), 1)); // #1E40AF
                
                var activeBorderBrush = new SolidColorBrush(Color.FromRgb(30, 58, 138)); // #1E3A8A
                
                var inactiveForeground = new SolidColorBrush(Color.FromRgb(31, 41, 55)); // #1F2937
                NavGeneralButton.BorderBrush = transparentBrush;
                NavGeneralButton.Background = transparentBrush;
                NavGeneralButton.Foreground = inactiveForeground;
                NavGeneralButton.FontWeight = FontWeights.Normal;
                NavCaptureButton.BorderBrush = transparentBrush;
                NavCaptureButton.Background = transparentBrush;
                NavCaptureButton.Foreground = inactiveForeground;
                NavCaptureButton.FontWeight = FontWeights.Normal;
                NavLicenseButton.BorderBrush = transparentBrush;
                NavLicenseButton.Background = transparentBrush;
                NavLicenseButton.Foreground = inactiveForeground;
                NavLicenseButton.FontWeight = FontWeights.Normal;
                NavSystem4Button.BorderBrush = transparentBrush;
                NavSystem4Button.Background = transparentBrush;
                NavSystem4Button.Foreground = inactiveForeground;
                NavSystem4Button.FontWeight = FontWeights.Normal;

                // 선택된 버튼만 활성화 상태로 표시 (연한 회색 배경과 굵은 텍스트)
                var selectedBackground = new SolidColorBrush(Color.FromRgb(243, 244, 246)); // #F3F4F6
                switch (buttonName)
                {
                    case "General":
                        NavGeneralButton.BorderBrush = new SolidColorBrush(Colors.Transparent);
                        NavGeneralButton.Background = selectedBackground;
                        NavGeneralButton.FontWeight = FontWeights.Bold;
                        break;
                    case "Capture":
                        NavCaptureButton.BorderBrush = new SolidColorBrush(Colors.Transparent);
                        NavCaptureButton.Background = selectedBackground;
                        NavCaptureButton.FontWeight = FontWeights.Bold;
                        break;
                    case "License":
                        NavLicenseButton.BorderBrush = new SolidColorBrush(Colors.Transparent);
                        NavLicenseButton.Background = selectedBackground;
                        NavLicenseButton.FontWeight = FontWeights.Bold;
                        break;
                    case "System":
                        NavSystem4Button.BorderBrush = new SolidColorBrush(Colors.Transparent);
                        NavSystem4Button.Background = selectedBackground;
                        NavSystem4Button.FontWeight = FontWeights.Bold;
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
                System.Windows.Controls.StackPanel? targetSection = null;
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

                // 멀티캡쳐 색상 그라데이션
                var multiCaptureGradient = new LinearGradientBrush
                {
                    StartPoint = new System.Windows.Point(0, 0),
                    EndPoint = new System.Windows.Point(1, 0)
                };
                multiCaptureGradient.GradientStops.Add(new GradientStop(Color.FromRgb(30, 58, 138), 0)); // #1E3A8A
                multiCaptureGradient.GradientStops.Add(new GradientStop(Color.FromRgb(30, 64, 175), 1)); // #1E40AF
                var activeBorderBrush = new SolidColorBrush(Color.FromRgb(30, 58, 138)); // #1E3A8A
                
                // Show selected section and highlight button (연한 회색 배경과 굵은 텍스트)
                var selectedBackground = new SolidColorBrush(Color.FromRgb(243, 244, 246)); // #F3F4F6
                var transparentBrush = new SolidColorBrush(Colors.Transparent);
                var inactiveForeground = new SolidColorBrush(Color.FromRgb(31, 41, 55)); // #1F2937
                
                // 모든 버튼 먼저 리셋
                NavGeneralButton.BorderBrush = transparentBrush;
                NavGeneralButton.Background = transparentBrush;
                NavGeneralButton.Foreground = inactiveForeground;
                NavGeneralButton.FontWeight = FontWeights.Normal;
                NavCaptureButton.BorderBrush = transparentBrush;
                NavCaptureButton.Background = transparentBrush;
                NavCaptureButton.Foreground = inactiveForeground;
                NavCaptureButton.FontWeight = FontWeights.Normal;
                NavLicenseButton.BorderBrush = transparentBrush;
                NavLicenseButton.Background = transparentBrush;
                NavLicenseButton.Foreground = inactiveForeground;
                NavLicenseButton.FontWeight = FontWeights.Normal;
                NavSystem4Button.BorderBrush = transparentBrush;
                NavSystem4Button.Background = transparentBrush;
                NavSystem4Button.Foreground = inactiveForeground;
                NavSystem4Button.FontWeight = FontWeights.Normal;
                
                switch (sectionName)
                {
                    case "General":
                        NavGeneralButton.Background = selectedBackground;
                        NavGeneralButton.FontWeight = FontWeights.Bold;
                        if (GeneralSection != null) GeneralSection.Visibility = Visibility.Visible;
                        break;
                    case "Capture":
                        NavCaptureButton.Background = selectedBackground;
                        NavCaptureButton.FontWeight = FontWeights.Bold;
                        if (CaptureSection != null) CaptureSection.Visibility = Visibility.Visible;
                        break;
                    case "License":
                        NavLicenseButton.Background = selectedBackground;
                        NavLicenseButton.FontWeight = FontWeights.Bold;
                        if (LicenseSection != null) LicenseSection.Visibility = Visibility.Visible;
                        break;
                    case "System":
                        NavSystem4Button.Background = selectedBackground;
                        NavSystem4Button.FontWeight = FontWeights.Bold;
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
                var inactiveForeground = new SolidColorBrush(Color.FromRgb(31, 41, 55)); // #1F2937
                NavGeneralButton.BorderBrush = transparentBrush;
                NavGeneralButton.Background = transparentBrush;
                NavGeneralButton.Foreground = inactiveForeground;
                
                NavCaptureButton.BorderBrush = transparentBrush;
                NavCaptureButton.Background = transparentBrush;
                NavCaptureButton.Foreground = inactiveForeground;
                
                NavLicenseButton.BorderBrush = transparentBrush;
                NavLicenseButton.Background = transparentBrush;
                NavLicenseButton.Foreground = inactiveForeground;
                
                NavSystem4Button.BorderBrush = transparentBrush;
                NavSystem4Button.Background = transparentBrush;
                NavSystem4Button.Foreground = inactiveForeground;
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
                LoadSystemStabilityAnalysis();
                // 팝업 없이 자동으로 업데이트만 수행
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to refresh system information: {ex.Message}");
                // 에러도 팝업 없이 디버그 로그만 남김
            }
        }

    }
}




