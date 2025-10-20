using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Forms;
using Microsoft.Win32;
using MessageBox = System.Windows.MessageBox;
using MessageBoxButton = System.Windows.MessageBoxButton;
using MessageBoxImage = System.Windows.MessageBoxImage;
using MessageBoxResult = System.Windows.MessageBoxResult;

namespace ScreenshotDrag.Windows
{
    public partial class FolderManagerWindow : Window
    {
        private const string REGISTRY_KEY = @"Software\CaptureDrag";
        private long _maxFolderSize = 500 * 1024 * 1024; // 500MB
        private int _maxFileCount = 1000;

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        private const int SW_RESTORE = 9;

        public FolderManagerWindow()
        {
            InitializeComponent();
            LoadSettings();
            UpdateFolderInfo();
        }

        private void LoadSettings()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(REGISTRY_KEY))
                {
                    if (key != null)
                    {
                        // Check if SaveToLocalFolder value exists in registry
                        var autoSaveValue = key.GetValue("SaveToLocalFolder");
                        if (autoSaveValue == null)
                        {
                            // First time - set default to true and save it
                            AutoSaveCheckBox.IsChecked = true;
                            // Save the new default value
                            using (var writeKey = Registry.CurrentUser.CreateSubKey(REGISTRY_KEY))
                            {
                                writeKey?.SetValue("SaveToLocalFolder", true);
                            }
                        }
                        else
                        {
                            // Use existing value (respect user's previous choice)
                            AutoSaveCheckBox.IsChecked = (bool)autoSaveValue;
                        }
                        
                        // Always set AutoCleanup to true by default for better user experience
                        AutoCleanupCheckBox.IsChecked = true;
                        
                        // Save the default value to registry
                        using (var writeKey = Registry.CurrentUser.CreateSubKey(REGISTRY_KEY))
                        {
                            writeKey?.SetValue("AutoCleanup", true);
                        }
                        
                        _maxFileCount = (int)(key.GetValue("MaxFileCount") ?? 1000);
                        _maxFolderSize = (long)(key.GetValue("MaxFolderSize") ?? (500L * 1024 * 1024));
                        
                        MaxFileCountTextBox.Text = _maxFileCount.ToString();
                        MaxFolderSizeTextBox.Text = (_maxFolderSize / (1024 * 1024)).ToString();
                        
                        string? folderPath = key.GetValue("ScreenshotFolder") as string;
                        if (!string.IsNullOrEmpty(folderPath))
                        {
                            CurrentPathText.Text = folderPath;
                        }
                        else
                        {
                            CurrentPathText.Text = GetDefaultScreenshotFolder();
                        }
                    }
                    else
                    {
                        CurrentPathText.Text = GetDefaultScreenshotFolder();
                    }
                }
            }
            catch
            {
                CurrentPathText.Text = GetDefaultScreenshotFolder();
            }
        }

        private string GetDefaultScreenshotFolder()
        {
            var documentsPath = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            return Path.Combine(documentsPath, "CaptureDrag");
        }

        private void UpdateFolderInfo()
        {
            try
            {
                var folderPath = CurrentPathText.Text;
                
                if (!Directory.Exists(folderPath))
                {
                    Directory.CreateDirectory(folderPath);
                }

                var files = Directory.GetFiles(folderPath, "*.png");
                var totalSize = files.Sum(f => new FileInfo(f).Length);

                FileCountText.Text = $"{files.Length} files";
                FolderSizeText.Text = $"{totalSize / (1024.0 * 1024.0):F2} MB";
            }
            catch (Exception)
            {
                FileCountText.Text = "Error";
                FolderSizeText.Text = "Error";
            }
        }

        private void AutoSaveCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(REGISTRY_KEY))
                {
                    if (key != null)
                    {
                        key.SetValue("SaveToLocalFolder", AutoSaveCheckBox.IsChecked ?? true);
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to save auto save setting: {ex.Message}");
            }
        }

        private void AutoCleanupCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(REGISTRY_KEY))
                {
                    if (key != null)
                    {
                        key.SetValue("AutoCleanup", AutoCleanupCheckBox.IsChecked ?? false);
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to save auto cleanup setting: {ex.Message}");
            }
        }

        private void CurrentPathText_MouseLeftButtonDown(object sender, RoutedEventArgs e)
        {
            try
            {
                using (var dialog = new FolderBrowserDialog())
                {
                    dialog.Description = "Select folder to save screenshots";
                    dialog.SelectedPath = CurrentPathText.Text;
                    dialog.ShowNewFolderButton = true;

                    var dialogResult = dialog.ShowDialog();
                    if (dialogResult == System.Windows.Forms.DialogResult.OK)
                    {
                        var selectedPath = dialog.SelectedPath;
                        
                        // 선택한 폴더 안에 "Screenshots" 폴더 생성
                        var newPath = Path.Combine(selectedPath, "Screenshots");
                        
                        // 폴더 생성
                        if (!Directory.Exists(newPath))
                        {
                            Directory.CreateDirectory(newPath);
                        }

                        // 레지스트리에 저장
                        using (var key = Registry.CurrentUser.CreateSubKey(REGISTRY_KEY))
                        {
                            if (key != null)
                            {
                                key.SetValue("ScreenshotFolder", newPath);
                            }
                        }

                        CurrentPathText.Text = newPath;
                        UpdateFolderInfo();

                        MessageBox.Show(
                            $"Save location changed to:\n{newPath}",
                            "Settings Updated",
                            MessageBoxButton.OK,
                            MessageBoxImage.Information);
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Error changing folder:\n{ex.Message}",
                    "Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private void OpenFolderButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var folderPath = CurrentPathText.Text;
                
                if (!Directory.Exists(folderPath))
                {
                    Directory.CreateDirectory(folderPath);
                }
                
                // 폴더 안으로 직접 들어가기
                var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"\"{folderPath}\"",
                    UseShellExecute = true,
                    WindowStyle = System.Diagnostics.ProcessWindowStyle.Normal
                });
                
                // 탐색기 창을 최상단으로 강제 이동
                if (process != null)
                {
                    System.Threading.Tasks.Task.Delay(300).ContinueWith(_ =>
                    {
                        try
                        {
                            var handle = process.MainWindowHandle;
                            if (handle != IntPtr.Zero)
                            {
                                ShowWindow(handle, SW_RESTORE);
                                SetForegroundWindow(handle);
                            }
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"⚠️ Failed to show/activate folder window: {ex.Message}");
                        }
                    });
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Cannot open folder:\n{ex.Message}",
                    "Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private void FolderInfoBorder_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var folderPath = CurrentPathText.Text;
                
                if (!Directory.Exists(folderPath))
                {
                    Directory.CreateDirectory(folderPath);
                }
                
                // 폴더 안으로 직접 들어가기
                var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"\"{folderPath}\"",
                    UseShellExecute = true,
                    WindowStyle = System.Diagnostics.ProcessWindowStyle.Normal
                });
                
                // 탐색기 창을 최상단으로 강제 이동
                if (process != null)
                {
                    System.Threading.Tasks.Task.Delay(300).ContinueWith(_ =>
                    {
                        try
                        {
                            var handle = process.MainWindowHandle;
                            if (handle != IntPtr.Zero)
                            {
                                ShowWindow(handle, SW_RESTORE);
                                SetForegroundWindow(handle);
                            }
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"⚠️ Failed to show/activate folder window: {ex.Message}");
                        }
                    });
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Cannot open folder:\n{ex.Message}",
                    "Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private void MaxFileCountTextBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            try
            {
                if (int.TryParse(MaxFileCountTextBox.Text, out int count) && count > 0)
                {
                    _maxFileCount = count;
                    
                    using (var key = Registry.CurrentUser.CreateSubKey(REGISTRY_KEY))
                    {
                        if (key != null)
                        {
                            key.SetValue("MaxFileCount", _maxFileCount);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to save max file count setting: {ex.Message}");
            }
        }

        private void MaxFolderSizeTextBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            try
            {
                if (int.TryParse(MaxFolderSizeTextBox.Text, out int sizeMB) && sizeMB > 0)
                {
                    _maxFolderSize = (long)sizeMB * 1024 * 1024;
                    
                    using (var key = Registry.CurrentUser.CreateSubKey(REGISTRY_KEY))
                    {
                        if (key != null)
                        {
                            key.SetValue("MaxFolderSize", _maxFolderSize);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to save max file count setting: {ex.Message}");
            }
        }

        public static int PerformCleanup(string folderPath)
        {
            try
            {
                if (!Directory.Exists(folderPath))
                    return 0;

                // 레지스트리에서 설정값 읽기
                int maxFileCount = 1000;
                long maxFolderSize = 500L * 1024 * 1024;
                
                try
                {
                    using (var key = Registry.CurrentUser.OpenSubKey(REGISTRY_KEY))
                    {
                        if (key != null)
                        {
                            maxFileCount = (int)(key.GetValue("MaxFileCount") ?? 1000);
                            maxFolderSize = (long)(key.GetValue("MaxFolderSize") ?? (500L * 1024 * 1024));
                        }
                    }
                }
                catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to save max file count setting: {ex.Message}");
            }

                var files = Directory.GetFiles(folderPath, "*.png")
                    .Select(f => new FileInfo(f))
                    .OrderBy(f => f.CreationTime)
                    .ToList();

                int deletedCount = 0;
                long totalSize = files.Sum(f => f.Length);
                int fileCount = files.Count;

                // 파일 개수 제한 초과 시
                while (fileCount > maxFileCount && files.Count > 0)
                {
                    var fileToDelete = files[0];
                    fileToDelete.Delete();
                    files.RemoveAt(0);
                    deletedCount++;
                    fileCount--;
                    totalSize -= fileToDelete.Length;
                }

                // 폴더 크기 제한 초과 시
                while (totalSize > maxFolderSize && files.Count > 0)
                {
                    var fileToDelete = files[0];
                    totalSize -= fileToDelete.Length;
                    fileToDelete.Delete();
                    files.RemoveAt(0);
                    deletedCount++;
                }

                return deletedCount;
            }
            catch
            {
                return 0;
            }
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }
    }
}

