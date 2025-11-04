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
            UpdateFolderInfoFromActualPath();
        }

        private void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == System.Windows.Input.Key.Escape)
            {
                this.Close();
                e.Handled = true;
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
                        // Check if SaveToLocalFolder value exists in registry
                        var autoSaveValue = key.GetValue("SaveToLocalFolder");
                        if (autoSaveValue == null)
                        {
                            // First time - set default to true and save it
                            AutoSaveCheckBox.IsChecked = true;
                            // Save the new default value
                            using (var writeKey = Registry.CurrentUser.CreateSubKey(REGISTRY_KEY))
                            {
                                writeKey?.SetValue("SaveToLocalFolder", 1, RegistryValueKind.DWord);
                            }
                        }
                        else
                        {
                            // Use existing value (respect user's previous choice)
                            // DWORD (0 or 1) or bool 모두 처리
                            if (autoSaveValue is int intValue)
                            {
                                AutoSaveCheckBox.IsChecked = intValue != 0;
                            }
                            else if (autoSaveValue is bool boolValue)
                            {
                                AutoSaveCheckBox.IsChecked = boolValue;
                            }
                            else
                            {
                                AutoSaveCheckBox.IsChecked = Convert.ToBoolean(autoSaveValue);
                            }
                        }
                        
                        // AutoCleanup 설정 읽기 (레지스트리에서 저장된 값 사용)
                        var autoCleanupValue = key.GetValue("AutoCleanup");
                        if (autoCleanupValue == null)
                        {
                            // First time - set default to true
                            AutoCleanupCheckBox.IsChecked = true;
                            // Save the default value to registry
                            using (var writeKey = Registry.CurrentUser.CreateSubKey(REGISTRY_KEY))
                            {
                                writeKey?.SetValue("AutoCleanup", 1, RegistryValueKind.DWord);
                            }
                        }
                        else
                        {
                            // Use existing value (respect user's previous choice)
                            // DWORD (0 or 1) or bool 모두 처리
                            if (autoCleanupValue is int intValue)
                            {
                                AutoCleanupCheckBox.IsChecked = intValue != 0;
                            }
                            else if (autoCleanupValue is bool boolValue)
                            {
                                AutoCleanupCheckBox.IsChecked = boolValue;
                            }
                            else
                            {
                                AutoCleanupCheckBox.IsChecked = Convert.ToBoolean(autoCleanupValue);
                            }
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
            var picturesFolder = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            return Path.Combine(picturesFolder, "CaptureDrag");
        }

        private void UpdateFolderInfoFromActualPath()
        {
            try
            {
                // 실제 저장 경로 가져오기 (SettingsWindow에서)
                var actualPath = ScreenshotDrag.Windows.SettingsWindow.GetScreenshotFolder();
                
                if (string.IsNullOrEmpty(actualPath))
                {
                    FileCountText.Text = "Auto-save disabled";
                    FolderSizeText.Text = "N/A";
                    return;
                }
                
                // UI에 실제 경로 표시
                CurrentPathText.Text = actualPath;
                
                if (!Directory.Exists(actualPath))
                {
                    Directory.CreateDirectory(actualPath);
                }

                var files = Directory.GetFiles(actualPath, "*.png");
                var totalSize = files.Sum(f => new FileInfo(f).Length);

                FileCountText.Text = $"{files.Length} files";
                FolderSizeText.Text = $"{totalSize / (1024.0 * 1024.0):F2} MB";
                
                System.Diagnostics.Debug.WriteLine($"📊 Folder Info Updated - Path: {actualPath}, Files: {files.Length}");
            }
            catch (Exception ex)
            {
                FileCountText.Text = "Error";
                FolderSizeText.Text = "Error";
                System.Diagnostics.Debug.WriteLine($"❌ UpdateFolderInfo error: {ex.Message}");
            }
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
            // Save 버튼에서만 저장하도록 변경 - 즉시 저장 비활성화
            // 변경 사항은 Save 버튼 클릭 시 저장됨
        }

        private void AutoCleanupCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            // Save 버튼에서만 저장하도록 변경 - 즉시 저장 비활성화
            // 변경 사항은 Save 버튼 클릭 시 저장됨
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
                        var oldPath = CurrentPathText.Text;
                        
                        // 중복 폴더명 처리 - Capture Drag, Capture Drag 2, 3...
                        string finalPath = GetUniqueScreenshotFolderPath(selectedPath);
                        
                        // 폴더 생성
                        if (!Directory.Exists(finalPath))
                        {
                            Directory.CreateDirectory(finalPath);
                        }

                        // 기존 데이터 이동 여부 묻기
                        if (Directory.Exists(oldPath))
                        {
                            var moveResult = MessageBox.Show(
                                $"Move existing screenshots from old location?\n\nFrom: {oldPath}\nTo: {finalPath}",
                                "Move Existing Files?",
                                MessageBoxButton.YesNo,
                                MessageBoxImage.Question);
                            
                            if (moveResult == MessageBoxResult.Yes)
                            {
                                MoveScreenshots(oldPath, finalPath);
                            }
                        }

                        // 레지스트리에 저장
                        using (var key = Registry.CurrentUser.CreateSubKey(REGISTRY_KEY))
                        {
                            if (key != null)
                            {
                                key.SetValue("ScreenshotFolder", finalPath);
                            }
                        }

                        CurrentPathText.Text = finalPath;
                        UpdateFolderInfo();

                        MessageBox.Show(
                            $"Save location changed to:\n{finalPath}",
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
            // Save 버튼에서만 저장하도록 변경 - 즉시 저장 비활성화
            // 변경 사항은 Save 버튼 클릭 시 저장됨
            // 값만 메모리에 저장
            if (int.TryParse(MaxFileCountTextBox.Text, out int count) && count > 0)
            {
                _maxFileCount = count;
            }
        }

        private void MaxFolderSizeTextBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            // Save 버튼에서만 저장하도록 변경 - 즉시 저장 비활성화
            // 변경 사항은 Save 버튼 클릭 시 저장됨
            // 값만 메모리에 저장
            if (int.TryParse(MaxFolderSizeTextBox.Text, out int sizeMB) && sizeMB > 0)
            {
                _maxFolderSize = (long)sizeMB * 1024 * 1024;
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

                // ✅ 파일 정렬: LastWriteTime 기준 (더 정확한 수정 시간)
                var files = Directory.GetFiles(folderPath, "*.png")
                    .Select(f => new FileInfo(f))
                    .OrderBy(f => f.LastWriteTime) // CreationTime 대신 LastWriteTime 사용 (더 정확)
                    .ToList();

                int deletedCount = 0;
                long totalSize = files.Sum(f => f.Length);
                int fileCount = files.Count;

                System.Diagnostics.Debug.WriteLine($"📊 Cleanup check - Files: {fileCount} (limit: {maxFileCount}), Size: {totalSize / (1024.0 * 1024.0):F2}MB (limit: {maxFolderSize / (1024.0 * 1024.0)}MB)");

                // ✅ OR 조건: 파일 개수 또는 폴더 크기 중 하나라도 초과하면 정리 실행
                bool shouldCleanup = fileCount > maxFileCount || totalSize > maxFolderSize;
                
                if (!shouldCleanup)
                {
                    System.Diagnostics.Debug.WriteLine("✅ No cleanup needed - limits not exceeded");
                    return 0;
                }

                // 파일 개수 제한 초과 시 삭제
                while (fileCount > maxFileCount && files.Count > 0)
                {
                    var fileToDelete = files[0];
                    try
                    {
                        fileToDelete.Delete();
                        deletedCount++;
                        totalSize -= fileToDelete.Length;
                        System.Diagnostics.Debug.WriteLine($"🗑️ Deleted file (count limit): {fileToDelete.Name}");
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"⚠️ Failed to delete file: {fileToDelete.Name}, Error: {ex.Message}");
                    }
                    files.RemoveAt(0);
                    fileCount--;
                }

                // 폴더 크기 제한 초과 시 삭제 (파일 개수 정리 후에도 크기가 초과하면 계속 삭제)
                while (totalSize > maxFolderSize && files.Count > 0)
                {
                    var fileToDelete = files[0];
                    try
                    {
                        long fileSize = fileToDelete.Length;
                        fileToDelete.Delete();
                        deletedCount++;
                        totalSize -= fileSize;
                        System.Diagnostics.Debug.WriteLine($"🗑️ Deleted file (size limit): {fileToDelete.Name}");
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"⚠️ Failed to delete file: {fileToDelete.Name}, Error: {ex.Message}");
                    }
                    files.RemoveAt(0);
                }
                
                System.Diagnostics.Debug.WriteLine($"✅ Cleanup completed - Deleted: {deletedCount} file(s), Remaining: {files.Count} file(s), Size: {totalSize / (1024.0 * 1024.0):F2}MB");

                return deletedCount;
            }
            catch
            {
                return 0;
            }
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // 모든 설정을 레지스트리에 저장
                using (var key = Registry.CurrentUser.CreateSubKey(REGISTRY_KEY))
                {
                    if (key != null)
                    {
                        // Auto Save 설정 저장 (명시적으로 bool 값 저장)
                        bool autoSaveValue = AutoSaveCheckBox.IsChecked ?? false;
                        key.SetValue("SaveToLocalFolder", autoSaveValue ? 1 : 0, RegistryValueKind.DWord);
                        
                        // Auto Cleanup 설정 저장 (명시적으로 bool 값 저장)
                        bool autoCleanupValue = AutoCleanupCheckBox.IsChecked ?? false;
                        key.SetValue("AutoCleanup", autoCleanupValue ? 1 : 0, RegistryValueKind.DWord);
                        
                        // Max File Count 저장
                        if (int.TryParse(MaxFileCountTextBox.Text, out int count) && count > 0)
                        {
                            _maxFileCount = count;
                            key.SetValue("MaxFileCount", _maxFileCount);
                        }
                        
                        // Max Folder Size 저장
                        if (int.TryParse(MaxFolderSizeTextBox.Text, out int sizeMB) && sizeMB > 0)
                        {
                            _maxFolderSize = (long)sizeMB * 1024 * 1024;
                            key.SetValue("MaxFolderSize", _maxFolderSize);
                        }
                        
                        // Screenshot Folder 경로 저장
                        if (!string.IsNullOrEmpty(CurrentPathText.Text))
                        {
                            key.SetValue("ScreenshotFolder", CurrentPathText.Text);
                        }
                    }
                }
                
                // 폴더 정보 업데이트
                UpdateFolderInfo();
                
                // 창 닫기 (팝업 제거)
                this.Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Failed to save settings:\n{ex.Message}",
                    "Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        /// <summary>
        /// 중복 폴더명 처리 - Capture Drag, Capture Drag 2, Capture Drag 3...
        /// </summary>
        private string GetUniqueScreenshotFolderPath(string basePath)
        {
            string folderName = "Capture Drag";
            string fullPath = Path.Combine(basePath, folderName);
            
            // 이미 존재하지 않으면 그대로 반환
            if (!Directory.Exists(fullPath))
            {
                return fullPath;
            }
            
            // 중복 시 번호 붙이기
            int counter = 2;
            while (Directory.Exists(fullPath))
            {
                folderName = $"Capture Drag {counter}";
                fullPath = Path.Combine(basePath, folderName);
                counter++;
                
                // 무한 루프 방지
                if (counter > 100)
                {
                    fullPath = Path.Combine(basePath, $"Capture Drag {DateTime.Now:yyyyMMddHHmmss}");
                    break;
                }
            }
            
            System.Diagnostics.Debug.WriteLine($"📁 Unique folder path: {fullPath}");
            return fullPath;
        }

        /// <summary>
        /// 기존 스크린샷을 새 위치로 이동
        /// </summary>
        private void MoveScreenshots(string oldPath, string newPath)
        {
            try
            {
                if (!Directory.Exists(oldPath))
                {
                    System.Diagnostics.Debug.WriteLine($"❌ Old path does not exist: {oldPath}");
                    return;
                }
                
                if (!Directory.Exists(newPath))
                {
                    Directory.CreateDirectory(newPath);
                }
                
                var files = Directory.GetFiles(oldPath, "*.png");
                int movedCount = 0;
                int errorCount = 0;
                
                foreach (var file in files)
                {
                    try
                    {
                        var fileName = Path.GetFileName(file);
                        var destFile = Path.Combine(newPath, fileName);
                        
                        // 대상 파일이 이미 존재하면 건너뛰기
                        if (!File.Exists(destFile))
                        {
                            File.Move(file, destFile);
                            movedCount++;
                        }
                    }
                    catch (Exception ex)
                    {
                        errorCount++;
                        System.Diagnostics.Debug.WriteLine($"❌ Failed to move file: {file}, Error: {ex.Message}");
                    }
                }
                
                System.Diagnostics.Debug.WriteLine($"✅ Moved {movedCount} files, {errorCount} errors");
                
                MessageBox.Show(
                    $"Successfully moved {movedCount} screenshot(s) to new location.\n" + 
                    (errorCount > 0 ? $"{errorCount} file(s) could not be moved." : ""),
                    "Files Moved",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ MoveScreenshots error: {ex.Message}");
                MessageBox.Show(
                    $"Error moving files:\n{ex.Message}",
                    "Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }
    }
}

