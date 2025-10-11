using System;
using System.IO;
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
        private const string REGISTRY_VALUE_AUTO_HIDE = "AutoHide";

        public static bool SaveToLocalFolder { get; private set; } = false;
        public static bool StartWithWindows { get; private set; } = false;
        public static bool MinimizeToTray { get; private set; } = true;
        public static bool AutoHide { get; private set; } = true;

        public SettingsWindow()
        {
            System.Diagnostics.Debug.WriteLine("🔧 SettingsWindow constructor called - NEW VERSION");
            InitializeComponent();
            LoadSettings();
            SetupEventHandlers();
            System.Diagnostics.Debug.WriteLine("🔧 SettingsWindow initialized successfully");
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
                        AutoHide = (bool)(key.GetValue(REGISTRY_VALUE_AUTO_HIDE) ?? true);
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
            AutoHideCheckBox.IsChecked = AutoHide;
            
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
            OpenFolderButton.Visibility = isChecked ? Visibility.Visible : Visibility.Collapsed;
        }

        private void OKButton_Click(object sender, RoutedEventArgs e)
        {
            // Save settings
            SaveSettings();
            this.DialogResult = true;
            this.Close();
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            this.DialogResult = false;
            this.Close();
        }

        private void SaveSettings()
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(REGISTRY_KEY))
                {
                    if (key != null)
                    {
                        SaveToLocalFolder = SaveToLocalFolderCheckBox.IsChecked ?? false;
                        StartWithWindows = StartWithWindowsCheckBox.IsChecked ?? false;
                        MinimizeToTray = MinimizeToTrayCheckBox.IsChecked ?? true;
                        AutoHide = AutoHideCheckBox.IsChecked ?? true;

                        key.SetValue(REGISTRY_VALUE_SAVE_TO_FOLDER, SaveToLocalFolder);
                        key.SetValue(REGISTRY_VALUE_START_WITH_WINDOWS, StartWithWindows);
                        key.SetValue(REGISTRY_VALUE_MINIMIZE_TO_TRAY, MinimizeToTray);
                        key.SetValue(REGISTRY_VALUE_AUTO_HIDE, AutoHide);

                        System.Diagnostics.Debug.WriteLine("Settings saved successfully");
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to save settings: {ex.Message}");
                MessageBox.Show($"Failed to save settings: {ex.Message}", "Error", 
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void OpenFolderButton_Click(object sender, RoutedEventArgs e)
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
    }
}
