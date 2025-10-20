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
            
            // Set placeholder texts
            EmailTextBox.Text = "";
            MessageTextBox.Text = "";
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
            // 최소 글자수 제한 제거, 단 공백 불가
            bool hasMessage = !string.IsNullOrWhiteSpace(MessageTextBox.Text);
            SendButton.IsEnabled = hasMessage;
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
                
                // Get country info
                var countryInfo = await GeoLocationService.GetCountryInfoAsync();
                
                // Determine feedback type
                string feedbackType = "general";
                if (BugReportRadio.IsChecked == true)
                    feedbackType = "bug";
                else if (FeatureRequestRadio.IsChecked == true)
                    feedbackType = "feature";
                else if (ImprovementRadio.IsChecked == true)
                    feedbackType = "improvement";
                
                FileLogger.Log($"🔍 Selected feedback type: {feedbackType}");
                
                // Upload screenshots if any
                string? screenshotUrl = null;
                FileLogger.Log($"🔍 Checking for attached images: {_droppedImagePaths.Count} images found");
                if (_droppedImagePaths.Count > 0)
                {
                    // Upload the first image (we'll support single image for now)
                    var firstImagePath = _droppedImagePaths[0];
                    FileLogger.Log($"🔍 First image path: {firstImagePath}");
                    FileLogger.Log($"🔍 File exists: {File.Exists(firstImagePath)}");
                    if (File.Exists(firstImagePath))
                    {
                        try
                        {
                            byte[] imageData = await File.ReadAllBytesAsync(firstImagePath);
                            string fileName = $"{Guid.NewGuid()}_{Path.GetFileName(firstImagePath)}";
                            screenshotUrl = await _supabaseService.UploadScreenshotAsync(imageData, fileName);
                            
                            if (screenshotUrl != null)
                            {
                                FileLogger.Log($"✓ Screenshot uploaded successfully: {screenshotUrl}");
                            }
                            else
                            {
                                FileLogger.Log("⚠ Screenshot upload failed, but continuing with feedback submission");
                            }
                        }
                        catch (Exception ex)
                        {
                            FileLogger.Log($"✗ Error uploading screenshot: {ex.Message}");
                        }
                    }
                }

                // Prepare feedback data
                var feedbackData = new FeedbackData
                {
                    FeedbackText = MessageTextBox.Text,
                    Rating = 0, // Use 0 as default since Rating is int, not int?
                    FeedbackType = feedbackType,
                    UserEmail = string.IsNullOrWhiteSpace(EmailTextBox.Text) ? null : EmailTextBox.Text,
                    AppVersion = "1.4.4",
                    OsVersion = Environment.OSVersion.ToString(),
                    LicenseType = "Free", // TODO: Get from LicenseManager
                    Country = countryInfo.Country,
                    CountryCode = countryInfo.CountryCode,
                    ScreenshotUrl = screenshotUrl // Set the uploaded screenshot URL
                };
                
                // Submit to Supabase
                bool success = await _supabaseService.SubmitFeedbackAsync(feedbackData);
                
                if (success)
                {
                    // Record successful feedback submission
                    Utils.RateLimiter.RecordFeedbackSent();
                    
                    // Show success message in center of feedback window
                    MessageBox.Show(
                        this,
                        "Feedback sent successfully!\n\nThank you for your valuable input. 🙏",
                        "Success",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                    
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
