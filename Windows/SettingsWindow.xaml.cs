using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using Microsoft.Win32;

namespace ScreenshotDrag.Windows
{
    public partial class SettingsWindow : Window
    {
        private const string REGISTRY_KEY = @"Software\ScreenshotDrag";
        private const string REGISTRY_VALUE_SAVE_TO_FOLDER = "SaveToLocalFolder";
        private const string REGISTRY_VALUE_START_WITH_WINDOWS = "StartWithWindows";
        private const string REGISTRY_VALUE_MINIMIZE_TO_TRAY = "MinimizeToTray";
        private const string REGISTRY_VALUE_STANDARD_RESOLUTION = "StandardResolution";

        public static bool SaveToLocalFolder { get; private set; } = false;
        public static bool StartWithWindows { get; private set; } = false;
        public static bool MinimizeToTray { get; private set; } = false;
        public static string StandardResolution { get; private set; } = "1920x1080";

        // Hotkey support
        private const int WM_HOTKEY = 0x0312;
        private const int HOTKEY_ID = 9001;
        private const uint MOD_CONTROL = 0x0002;
        private const uint MOD_SHIFT = 0x0004;
        private const uint VK_S = 0x53;

        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        public SettingsWindow()
        {
            System.Diagnostics.Debug.WriteLine("🔧 SettingsWindow constructor called - NEW VERSION");
            InitializeComponent();
            LoadSettings();
            SetupEventHandlers();
            SetupHotkeySupport();
            
            // Set window position below the main window (not covering capture buttons)
            SetWindowPosition();
            
            System.Diagnostics.Debug.WriteLine("🔧 SettingsWindow initialized successfully");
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
                
                System.Diagnostics.Debug.WriteLine($"📍 Settings window positioned at: Left={this.Left}, Top={this.Top}");
            }
            else
            {
                // Fallback to center screen if main window not available
                this.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }
        }

        private void LoadSettings()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(REGISTRY_KEY))
                {
                    if (key != null)
                    {
                        SaveToLocalFolder = (bool)(key.GetValue(REGISTRY_VALUE_SAVE_TO_FOLDER) ?? false);
                        StartWithWindows = (bool)(key.GetValue(REGISTRY_VALUE_START_WITH_WINDOWS) ?? false);
                        MinimizeToTray = (bool)(key.GetValue(REGISTRY_VALUE_MINIMIZE_TO_TRAY) ?? true);
                        StandardResolution = (string)(key.GetValue(REGISTRY_VALUE_STANDARD_RESOLUTION) ?? "1920x1080");
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to load settings: {ex.Message}");
                // Use default values
            }

            // Update UI
            SaveToLocalFolderCheckBox.IsChecked = SaveToLocalFolder;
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
            
            UpdateFolderVisibility();
        }

        private void SetupEventHandlers()
        {
            SaveToLocalFolderCheckBox.Checked += (s, e) => UpdateFolderVisibility();
            SaveToLocalFolderCheckBox.Unchecked += (s, e) => UpdateFolderVisibility();
        }

        private void UpdateFolderVisibility()
        {
            bool isChecked = SaveToLocalFolderCheckBox.IsChecked ?? false;
            FolderPathTextBlock.Visibility = isChecked ? Visibility.Visible : Visibility.Collapsed;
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
                System.Diagnostics.Debug.WriteLine($"Error in OKButton_Click: {ex.Message}");
                MessageBox.Show($"Failed to save settings: {ex.Message}", "Error", 
                    MessageBoxButton.OK, MessageBoxImage.Error);
                // Don't close the window if there's an error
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
                SaveToLocalFolder = SaveToLocalFolderCheckBox.IsChecked ?? false;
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
                using (var key = Registry.CurrentUser.CreateSubKey(REGISTRY_KEY))
                {
                    if (key != null)
                    {
                        key.SetValue(REGISTRY_VALUE_SAVE_TO_FOLDER, SaveToLocalFolder);
                        key.SetValue(REGISTRY_VALUE_START_WITH_WINDOWS, StartWithWindows);
                        key.SetValue(REGISTRY_VALUE_MINIMIZE_TO_TRAY, MinimizeToTray);
                        key.SetValue(REGISTRY_VALUE_STANDARD_RESOLUTION, StandardResolution);

                        System.Diagnostics.Debug.WriteLine("Settings saved successfully");
                    }
                    else
                    {
                        throw new InvalidOperationException("Failed to create registry key");
                    }
                }
                
                // Handle Windows startup registration (separate try-catch to not fail entire save)
                try
                {
                    SetStartupWithWindows(StartWithWindows);
                }
                catch (Exception startupEx)
                {
                    System.Diagnostics.Debug.WriteLine($"Failed to set startup (non-critical): {startupEx.Message}");
                    // Don't throw - startup setting is not critical
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to save settings: {ex.Message}");
                throw; // Re-throw to be handled by OKButton_Click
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
                        System.Diagnostics.Debug.WriteLine("Failed to open startup registry key");
                        return;
                    }
                    
                    if (enable)
                    {
                        // Get the executable path (compatible with single-file deployment)
                        var exePath = System.Environment.ProcessPath ?? 
                                     System.IO.Path.Combine(AppContext.BaseDirectory, "ScreenshotDrag.exe");
                        
                        // Validate path exists
                        if (string.IsNullOrEmpty(exePath) || !System.IO.File.Exists(exePath))
                        {
                            System.Diagnostics.Debug.WriteLine($"Invalid executable path: {exePath}");
                            return;
                        }
                        
                        key.SetValue(appName, $"\"{exePath}\"");
                        System.Diagnostics.Debug.WriteLine($"Added to startup: {exePath}");
                    }
                    else
                    {
                        // Remove from startup
                        if (key.GetValue(appName) != null)
                        {
                            key.DeleteValue(appName);
                            System.Diagnostics.Debug.WriteLine("Removed from startup");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to set startup: {ex.Message}");
                // Don't throw - this is not critical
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
                return null;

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
            // Register hotkey when window is loaded
            this.SourceInitialized += (s, e) =>
            {
                var windowHandle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                
                // Add hook for WM_HOTKEY messages
                var source = System.Windows.Interop.HwndSource.FromHwnd(windowHandle);
                source?.AddHook(WndProc);
                
                // Register the hotkey
                bool success = RegisterHotKey(windowHandle, HOTKEY_ID, MOD_CONTROL | MOD_SHIFT, VK_S);
                System.Diagnostics.Debug.WriteLine($"Settings Window Hotkey registration: {(success ? "Success" : "Failed")}");
            };
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_HOTKEY && wParam.ToInt32() == HOTKEY_ID)
            {
                System.Diagnostics.Debug.WriteLine("Hotkey pressed in Settings Window: Ctrl+Shift+S");
                
                // Start capture from settings window
                Dispatcher.Invoke(() =>
                {
                    if (Application.Current.MainWindow is MainWindow mainWindow)
                    {
                        mainWindow.StartCapture();
                    }
                });
                
                handled = true;
            }
            return IntPtr.Zero;
        }

        protected override void OnClosed(EventArgs e)
        {
            // Unregister hotkey when window is closed
            var windowHandle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            if (windowHandle != IntPtr.Zero)
            {
                UnregisterHotKey(windowHandle, HOTKEY_ID);
                System.Diagnostics.Debug.WriteLine("Settings Window Hotkey unregistered");
            }
            
            base.OnClosed(e);
        }
    }
}
