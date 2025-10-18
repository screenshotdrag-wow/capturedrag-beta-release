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
        private const string REGISTRY_KEY = @"Software\ScreenshotDrag";
        private const string REGISTRY_VALUE_SAVE_TO_FOLDER = "SaveToLocalFolder";
        private const string REGISTRY_VALUE_START_WITH_WINDOWS = "StartWithWindows";
        private const string REGISTRY_VALUE_MINIMIZE_TO_TRAY = "MinimizeToTray";
        private const string REGISTRY_VALUE_STANDARD_RESOLUTION = "StandardResolution";

        public static bool SaveToLocalFolder { get; private set; } = false;
        public static bool StartWithWindows { get; private set; } = false;
        public static bool MinimizeToTray { get; private set; } = false;
        public static bool AutoCleanup { get; private set; } = false;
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
                using (var key = Registry.CurrentUser.OpenSubKey(REGISTRY_KEY))
                {
                    if (key != null)
                    {
                        SaveToLocalFolder = (bool)(key.GetValue(REGISTRY_VALUE_SAVE_TO_FOLDER) ?? false);
                        StartWithWindows = (bool)(key.GetValue(REGISTRY_VALUE_START_WITH_WINDOWS) ?? false);
                        MinimizeToTray = (bool)(key.GetValue(REGISTRY_VALUE_MINIMIZE_TO_TRAY) ?? true);
                        AutoCleanup = (bool)(key.GetValue("AutoCleanup") ?? false);
                        StandardResolution = (string)(key.GetValue(REGISTRY_VALUE_STANDARD_RESOLUTION) ?? "1920x1080");
                    }
                }
            }
            catch
            {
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
                catch { }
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
            catch { }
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
    }
}



