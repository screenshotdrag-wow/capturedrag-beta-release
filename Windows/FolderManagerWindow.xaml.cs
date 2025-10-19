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
        private const string REGISTRY_KEY = @"Software\ScreenshotDrag";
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
                        AutoSaveCheckBox.IsChecked = (bool)(key.GetValue("SaveToLocalFolder") ?? true);
                        AutoCleanupCheckBox.IsChecked = (bool)(key.GetValue("AutoCleanup") ?? false);
                        
                        _maxFileCount = (int)(key.GetValue("MaxFileCount") ?? 1000);
                        _maxFolderSize = (long)(key.GetValue("MaxFolderSize") ?? (500L * 1024 * 1024));
                        
                        MaxFileCountTextBox.Text = _maxFileCount.ToString();
                        MaxFolderSizeTextBox.Text = (_maxFolderSize / (1024 * 1024)).ToString();
                        
                        string folderPath = key.GetValue("ScreenshotFolder") as string;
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
            return Path.Combine(documentsPath, "ScreenshotDrag");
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

                FileCountText.Text = $"{files.Length} 媛?;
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
            catch { }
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
            catch { }
        }

        private void ChangeFolderButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                using (var dialog = new FolderBrowserDialog())
                {
                    dialog.Description = "?ㅽ겕由곗꺑????ν븷 ?대뜑瑜??좏깮?섏꽭??;
                    dialog.SelectedPath = CurrentPathText.Text;
                    dialog.ShowNewFolderButton = true;

                    var dialogResult = dialog.ShowDialog();
                    if (dialogResult == System.Windows.Forms.DialogResult.OK)
                    {
                        var selectedPath = dialog.SelectedPath;
                        
                        // ?좏깮???대뜑 ?덉뿉 "Screenshots" ?대뜑 ?앹꽦
                        var newPath = Path.Combine(selectedPath, "Screenshots");
                        
                        // ?대뜑 ?앹꽦
                        if (!Directory.Exists(newPath))
                        {
                            Directory.CreateDirectory(newPath);
                        }

                        // ?덉??ㅽ듃由ъ뿉 ???                        using (var key = Registry.CurrentUser.CreateSubKey(REGISTRY_KEY))
                        {
                            if (key != null)
                            {
                                key.SetValue("ScreenshotFolder", newPath);
                            }
                        }

                        CurrentPathText.Text = newPath;
                        UpdateFolderInfo();

                        MessageBox.Show(
                            $"????꾩튂媛 蹂寃쎈릺?덉뒿?덈떎:\n{newPath}",
                            "?ㅼ젙 ?꾨즺",
                            MessageBoxButton.OK,
                            MessageBoxImage.Information);
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"?대뜑 蹂寃?以??ㅻ쪟媛 諛쒖깮?덉뒿?덈떎:\n{ex.Message}",
                    "?ㅻ쪟",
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
                
                // ?대뜑 ?덉쑝濡?吏곸젒 ?ㅼ뼱媛湲?                var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"\"{folderPath}\"",
                    UseShellExecute = true,
                    WindowStyle = System.Diagnostics.ProcessWindowStyle.Normal
                });
                
                // ?먯깋湲?李쎌쓣 理쒖긽?⑥쑝濡?媛뺤젣 ?대룞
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
                        catch { }
                    });
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"?대뜑瑜??????놁뒿?덈떎:\n{ex.Message}",
                    "?ㅻ쪟",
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
                
                // ?대뜑 ?덉쑝濡?吏곸젒 ?ㅼ뼱媛湲?                var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"\"{folderPath}\"",
                    UseShellExecute = true,
                    WindowStyle = System.Diagnostics.ProcessWindowStyle.Normal
                });
                
                // ?먯깋湲?李쎌쓣 理쒖긽?⑥쑝濡?媛뺤젣 ?대룞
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
                        catch { }
                    });
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"?대뜑瑜??????놁뒿?덈떎:\n{ex.Message}",
                    "?ㅻ쪟",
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
            catch { }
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
            catch { }
        }

        public static int PerformCleanup(string folderPath)
        {
            try
            {
                if (!Directory.Exists(folderPath))
                    return 0;

                // ?덉??ㅽ듃由ъ뿉???ㅼ젙媛??쎄린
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
                catch { }

                var files = Directory.GetFiles(folderPath, "*.png")
                    .Select(f => new FileInfo(f))
                    .OrderBy(f => f.CreationTime)
                    .ToList();

                int deletedCount = 0;
                long totalSize = files.Sum(f => f.Length);
                int fileCount = files.Count;

                // ?뚯씪 媛쒖닔 ?쒗븳 珥덇낵 ??                while (fileCount > maxFileCount && files.Count > 0)
                {
                    var fileToDelete = files[0];
                    fileToDelete.Delete();
                    files.RemoveAt(0);
                    deletedCount++;
                    fileCount--;
                    totalSize -= fileToDelete.Length;
                }

                // ?대뜑 ?ш린 ?쒗븳 珥덇낵 ??                while (totalSize > maxFolderSize && files.Count > 0)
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

