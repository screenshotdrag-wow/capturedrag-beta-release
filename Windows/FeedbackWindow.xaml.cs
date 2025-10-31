using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using ScreenshotDrag.Utils;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Collections.Generic;
using System.Linq;

namespace ScreenshotDrag.Windows
{
    public partial class FeedbackWindow : Window
    {
        private const int MaxMessageLength = 1000;
        private readonly SupabaseService _supabaseService;
        
        public FeedbackWindow()
        {
            InitializeComponent();
            _supabaseService = new SupabaseService();
            UpdateSendButtonState();
            
            // Ensure SupabaseService is disposed when window closes
            this.Closed += (s, e) => _supabaseService?.Dispose();
            
            // Set placeholder text
            MessageTextBox.Text = "";
        }

        private void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == System.Windows.Input.Key.Escape)
            {
                this.Close();
                e.Handled = true;
            }
        }
        
        // Rating UI removed; keep placeholders to avoid breaking references
        
        
        
        private void MessageTextBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            UpdateCharacterCount();
            UpdateSendButtonState();
            
            // Limit message length
            if (MessageTextBox.Text.Length > MaxMessageLength)
            {
                MessageTextBox.Text = MessageTextBox.Text.Substring(0, MaxMessageLength);
                MessageTextBox.CaretIndex = MaxMessageLength;
            }
        }
        
        private void UpdateCharacterCount()
        {
            int currentLength = MessageTextBox.Text.Length;
            CharacterCountText.Text = $"{currentLength} / {MaxMessageLength} characters";
            
            if (currentLength > MaxMessageLength * 0.9)
            {
                CharacterCountText.Foreground = new SolidColorBrush(Color.FromRgb(239, 68, 68)); // Red
            }
            else
            {
                CharacterCountText.Foreground = new SolidColorBrush(Color.FromRgb(107, 114, 128)); // Gray
            }
        }
        
        private void UpdateSendButtonState()
        {
            // 메시지 입력 + 개인정보 수집 동의 체크 필수
            bool hasMessage = !string.IsNullOrWhiteSpace(MessageTextBox.Text);
            bool hasConsent = ConsentCheckBox.IsChecked == true;
            SendButton.IsEnabled = hasMessage && hasConsent;
        }
        
        private void ConsentCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            UpdateSendButtonState();
        }
        
        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            this.DialogResult = false;
            this.Close();
        }
        
        private async void SendButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // Rate limiting check
                var (isAllowed, reason) = Utils.RateLimiter.CanSendFeedback();
                if (!isAllowed)
                {
                    MessageBox.Show(
                        $"Feedback limit reached!\n\n{reason}\n\nPlease try again later.",
                        "Rate Limit",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                    return;
                }

                // Disable button to prevent double submission
                SendButton.IsEnabled = false;
                SendButton.Content = "Sending...";
                
                // Determine feedback type
                string feedbackType = "general";
                if (BugReportRadio.IsChecked == true)
                    feedbackType = "bug";
                else if (FeatureRequestRadio.IsChecked == true)
                    feedbackType = "feature";
                else if (ImprovementRadio.IsChecked == true)
                    feedbackType = "improvement";
                
                FileLogger.Log($"🔍 Selected feedback type: {feedbackType}");
                
                // Upload screenshots/videos if any
                string? screenshotUrl = null;
                FileLogger.Log($"🔍 Checking for attached files: {_droppedImagePaths.Count} files found");
                if (_droppedImagePaths.Count > 0)
                {
                    // Upload the first file (image or video)
                    var firstFilePath = _droppedImagePaths[0];
                    FileLogger.Log($"🔍 First file path: {firstFilePath}");
                    FileLogger.Log($"🔍 File exists: {File.Exists(firstFilePath)}");
                    if (File.Exists(firstFilePath))
                    {
                        try
                        {
                            var fileInfo = new FileInfo(firstFilePath);
                            var extension = fileInfo.Extension.ToLowerInvariant();
                            
                            // Check file size (limit: 50MB for videos, 10MB for images)
                            long maxSizeBytes = (extension == ".mp4" || extension == ".mov" || extension == ".webm") 
                                ? 50 * 1024 * 1024  // 50MB for videos
                                : 10 * 1024 * 1024; // 10MB for images
                            
                            if (fileInfo.Length > maxSizeBytes)
                            {
                                FileLogger.Log($"⚠ File too large: {fileInfo.Length / 1024 / 1024}MB (max: {maxSizeBytes / 1024 / 1024}MB)");
                                MessageBox.Show(
                                    $"File is too large: {fileInfo.Length / 1024 / 1024}MB\n\n" +
                                    $"Maximum size: {maxSizeBytes / 1024 / 1024}MB\n" +
                                    "Please use a smaller file.",
                                    "File Too Large",
                                    MessageBoxButton.OK,
                                    MessageBoxImage.Warning);
                            }
                            else
                            {
                                byte[] fileData = await File.ReadAllBytesAsync(firstFilePath);
                                
                                // Create URL-safe filename (remove non-ASCII characters)
                                string originalFileName = Path.GetFileName(firstFilePath);
                                string safeFileName = CreateUrlSafeFileName(originalFileName);
                                string fileName = $"{Guid.NewGuid()}_{safeFileName}";
                                
                                FileLogger.Log($"📤 Uploading {extension} file: {fileName} ({fileData.Length / 1024}KB)");
                                screenshotUrl = await _supabaseService.UploadScreenshotAsync(fileData, fileName);
                                
                                if (screenshotUrl != null)
                                {
                                    FileLogger.Log($"✓ File uploaded successfully: {screenshotUrl}");
                                }
                                else
                                {
                                    FileLogger.Log("⚠ File upload failed, but continuing with feedback submission");
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            FileLogger.Log($"✗ Error uploading file: {ex.Message}");
                        }
                    }
                }

                // 디스플레이 정보 수집
                var systemInfo = Utils.SystemInfoCollector.CollectSystemInfo();
                string displayInfo = systemInfo.DisplayInfo ?? "Unknown display configuration";
                
                // Prepare feedback data
                var feedbackData = new FeedbackData
                {
                    FeedbackText = MessageTextBox.Text,
                    Rating = 0, // Use 0 as default since Rating is int, not int?
                    FeedbackType = feedbackType,
                    UserEmail = null, // 이메일 수집하지 않음 (Windows Store 정책 준수)
                    AppVersion = "1.5.9",
                    OsVersion = Environment.OSVersion.ToString(),
                    LicenseType = LicenseManager.GetLicenseType().ToString(),
                    Country = null, // 국가 정보 수집하지 않음 (Windows Store 정책 준수)
                    CountryCode = null, // 국가 정보 수집하지 않음 (Windows Store 정책 준수)
                    ScreenshotUrl = screenshotUrl, // Set the uploaded screenshot URL
                    DisplayInfo = displayInfo // 디스플레이 정보 추가
                };
                
                // Submit to Supabase
                bool success = await _supabaseService.SubmitFeedbackAsync(feedbackData);
                
                if (success)
                {
                    // Record successful feedback submission
                    Utils.RateLimiter.RecordFeedbackSent();
                    
                    // Show success window with same design as limit popup
                    var successWindow = new FeedbackSuccessWindow
                    {
                        Owner = this
                    };
                    successWindow.ShowDialog();
                    
                    this.Close();
                }
                else
                {
                    // Fallback: Save locally
                    SaveFeedbackLocally(feedbackData);
                    
                    MessageBox.Show(
                        this,
                        "Failed to send feedback online.\n\n" +
                        "Your feedback has been saved locally.\n" +
                        "Please try again later or email us at support@screenshotdrag.com",
                        "Send Failed",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                    
                    this.Close();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"An error occurred while processing feedback:\n{ex.Message}",
                    "Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                
                SendButton.IsEnabled = true;
                SendButton.Content = "Send";
            }
        }

        private readonly List<string> _droppedImagePaths = new List<string>();
        private bool _hasVideo = false; // Track if video is already attached
        private class ThumbItem
        {
            public string FilePath { get; set; } = string.Empty;
            public BitmapImage? Image { get; set; }
            public bool IsVideo { get; set; }
        }
        private void DropZone_DragOver(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effects = DragDropEffects.Copy;
            }
            else
            {
                e.Effects = DragDropEffects.None;
            }
            e.Handled = true;
        }

        private void DropZone_DragLeave(object sender, DragEventArgs e)
        {
            // Drag canceled or left the drop zone
        }

        private void DropZone_Drop(object sender, DragEventArgs e)
        {
            try
            {
                if (e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    var files = (string[])e.Data.GetData(DataFormats.FileDrop);
                    foreach (var path in files)
                    {
                        if (_droppedImagePaths.Count >= 10) break;
                        var ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
                        if (ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".mp4" || ext == ".mov" || ext == ".webm")
                        {
                            // Check if trying to add video when one already exists
                            bool isVideo = (ext == ".mp4" || ext == ".mov" || ext == ".webm");
                            if (isVideo && _hasVideo)
                            {
                                MessageBox.Show(
                                    "Only one video file can be attached per feedback.\n\n" +
                                    "Please remove the existing video first, or use images instead.",
                                    "Video Limit Reached",
                                    MessageBoxButton.OK,
                                    MessageBoxImage.Information);
                                continue; // Skip this video file
                            }
                            // Check file size limits (50MB for videos, 10MB for images)
                            var fileInfo = new FileInfo(path);
                            long maxSizeBytes = (ext == ".mp4" || ext == ".mov" || ext == ".webm") 
                                ? 50 * 1024 * 1024  // 50MB for videos
                                : 10 * 1024 * 1024; // 10MB for images
                            
                            if (fileInfo.Length > maxSizeBytes)
                            {
                                MessageBox.Show(
                                    $"File is too large: {fileInfo.Length / 1024 / 1024}MB\n\n" +
                                    $"Maximum size:\n" +
                                    $"- Images: 10MB\n" +
                                    $"- Videos: 50MB\n\n" +
                                    "Please use a smaller file.",
                                    "File Too Large",
                                    MessageBoxButton.OK,
                                    MessageBoxImage.Warning);
                                continue; // Skip this file
                            }
                            
                            // 이미지 파일인 경우 압축 시도
                            if (Utils.ImageCompressor.IsImageFile(path))
                            {
                                var originalSize = Utils.ImageCompressor.GetFileSizeKB(path);
                                if (originalSize > 1024) // 1MB 이상인 경우만 압축
                                {
                                    Debug.WriteLine($"🗜️ Compressing large image: {Path.GetFileName(path)} ({originalSize}KB)");
                                    if (Utils.ImageCompressor.CompressImage(path))
                                    {
                                        var compressedSize = Utils.ImageCompressor.GetFileSizeKB(path);
                                        Debug.WriteLine($"✓ Compressed: {originalSize}KB → {compressedSize}KB");
                                    }
                                }
                            }
                            
                            // 파일을 영구적인 위치로 복사
                            string tempDir = Path.Combine(Path.GetTempPath(), "CaptureDrag_Feedback");
                            if (!Directory.Exists(tempDir))
                                Directory.CreateDirectory(tempDir);
                            
                            string fileName = $"{Guid.NewGuid()}_{Path.GetFileName(path)}";
                            string permanentPath = Path.Combine(tempDir, fileName);
                            File.Copy(path, permanentPath, true);
                            
                            _droppedImagePaths.Add(permanentPath);
                            
                            // Track video attachment
                            if (isVideo)
                            {
                                _hasVideo = true;
                            }
                            
                            FileLogger.Log($"📁 File copied to permanent location: {permanentPath}");
                        }
                    }
                    RefreshThumbnails();
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Drop failed: {ex.Message}");
            }
        }

        private void RemoveThumb_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn)
            {
                string? pathToRemove = null;
                if (btn.Tag is string pathStr)
                {
                    pathToRemove = pathStr;
                }
                else if (btn.Tag is BitmapImage bmp && bmp.UriSource != null)
                {
                    pathToRemove = bmp.UriSource.LocalPath;
                }

                if (!string.IsNullOrEmpty(pathToRemove))
                {
                    // Check if removing a video file
                    var ext = System.IO.Path.GetExtension(pathToRemove).ToLowerInvariant();
                    if (ext == ".mp4" || ext == ".mov" || ext == ".webm")
                    {
                        _hasVideo = false; // Reset video flag
                    }
                    
                    _droppedImagePaths.Remove(pathToRemove);
                    RefreshThumbnails();
                }
            }
        }

        private void RefreshThumbnails()
        {
            try
            {
                if (_droppedImagePaths.Count == 0)
                {
                    ThumbList.ItemsSource = null;
                    EmptyHint.Visibility = Visibility.Visible;
                    return;
                }
                EmptyHint.Visibility = Visibility.Collapsed;
                var items = new List<ThumbItem>();
                foreach (var path in _droppedImagePaths)
                {
                    var ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
                    if (ext == ".mp4" || ext == ".mov" || ext == ".webm")
                    {
                        items.Add(new ThumbItem { FilePath = path, IsVideo = true });
                    }
                    else
                    {
                        var bmp = new BitmapImage();
                        bmp.BeginInit();
                        bmp.CacheOption = BitmapCacheOption.OnLoad;
                        bmp.UriSource = new Uri(path);
                        bmp.EndInit();
                        items.Add(new ThumbItem { FilePath = path, Image = bmp, IsVideo = false });
                    }
                }
                ThumbList.ItemsSource = items;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Refresh thumbnails failed: {ex.Message}");
            }
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            // Move window slightly down from exact center for better context
            try
            {
                this.Top += 40;
            }
            catch { }
        }

        /// <summary>
        /// URL-safe 파일명을 생성합니다. 한글 및 특수문자를 제거합니다.
        /// </summary>
        private string CreateUrlSafeFileName(string originalFileName)
        {
            try
            {
                FileLogger.Log($"🔧 Creating safe filename from: {originalFileName}");
                
                // 파일 확장자 분리
                string extension = Path.GetExtension(originalFileName);
                string nameWithoutExtension = Path.GetFileNameWithoutExtension(originalFileName);
                
                FileLogger.Log($"🔧 Original name: '{nameWithoutExtension}', Extension: '{extension}'");
                
                // ASCII 문자만 유지 (영문, 숫자, 일부 특수문자)
                var safeChars = nameWithoutExtension
                    .Where(c => (c >= 32 && c <= 126)) // ASCII 범위만 허용
                    .Where(c => char.IsLetterOrDigit(c) || c == '-' || c == '_' || c == '.')
                    .ToArray();
                
                string safeName = new string(safeChars);
                
                FileLogger.Log($"🔧 Safe name after filtering: '{safeName}'");
                
                // 빈 문자열이면 기본 이름 사용
                if (string.IsNullOrWhiteSpace(safeName))
                {
                    safeName = "file";
                    FileLogger.Log($"🔧 Using default name: '{safeName}'");
                }
                
                // 길이 제한 (Supabase Storage 제한 고려)
                if (safeName.Length > 50)
                {
                    safeName = safeName.Substring(0, 50);
                    FileLogger.Log($"🔧 Truncated to 50 chars: '{safeName}'");
                }
                
                string finalName = safeName + extension;
                FileLogger.Log($"🔧 Final safe filename: '{finalName}'");
                
                return finalName;
            }
            catch (Exception ex)
            {
                FileLogger.Log($"⚠ Error creating safe filename: {ex.Message}");
                string fallbackName = $"file_{DateTime.Now:yyyyMMddHHmmss}{Path.GetExtension(originalFileName)}";
                FileLogger.Log($"🔧 Using fallback name: '{fallbackName}'");
                return fallbackName;
            }
        }
        
        private void SaveFeedbackLocally(FeedbackData feedback)
        {
            try
            {
                string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                string fileName = $"Feedback_{feedback.FeedbackType}_{timestamp}.txt";
                
                string directory = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) ?? "",
                    "ScreenshotDrag",
                    "Feedback");
                
                if (!Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }
                
                string filePath = Path.Combine(directory, fileName);
                
                StringBuilder content = new StringBuilder();
                content.AppendLine("=== ScreenshotDrag 피드백 ===");
                content.AppendLine($"유형: {feedback.FeedbackType}");
                content.AppendLine($"별점: {feedback.Rating}/5");
                content.AppendLine($"이메일: {feedback.UserEmail ?? "미제공"}");
                content.AppendLine($"시간: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
                content.AppendLine($"앱 버전: {feedback.AppVersion}");
                content.AppendLine($"OS: {feedback.OsVersion}");
                content.AppendLine($"라이선스: {feedback.LicenseType}");
                content.AppendLine($"국가: {feedback.Country} ({feedback.CountryCode})");
                content.AppendLine();
                content.AppendLine("=== 내용 ===");
                content.AppendLine(feedback.FeedbackText);
                
                File.WriteAllText(filePath, content.ToString(), Encoding.UTF8);
                
                Debug.WriteLine($"✓ Feedback saved locally: {filePath}");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"✗ Failed to save feedback locally: {ex.Message}");
            }
        }
    }
}
