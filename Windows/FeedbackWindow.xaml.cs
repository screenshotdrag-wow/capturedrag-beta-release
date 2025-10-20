using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using ScreenshotDrag.Utils;

namespace ScreenshotDrag.Windows
{
    public partial class FeedbackWindow : Window
    {
        private const int MaxMessageLength = 1000;
        private int _selectedRating = 0;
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
            SubjectTextBox.Text = "";
            MessageTextBox.Text = "";
        }
        
        private void Star_Click(object sender, MouseButtonEventArgs e)
        {
            if (sender is System.Windows.Controls.TextBlock star && star.Tag is string tagValue)
            {
                _selectedRating = int.Parse(tagValue);
                UpdateStarDisplay();
                UpdateSendButtonState();
            }
        }
        
        private void UpdateStarDisplay()
        {
            var stars = new[] { Star1, Star2, Star3, Star4, Star5 };
            
            for (int i = 0; i < stars.Length; i++)
            {
                if (i < _selectedRating)
                {
                    stars[i].Foreground = new SolidColorBrush(Color.FromRgb(251, 191, 36)); // Yellow
                }
                else
                {
                    stars[i].Foreground = new SolidColorBrush(Color.FromRgb(209, 213, 219)); // Gray
                }
            }
        }
        
        private void SubjectTextBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            UpdateSendButtonState();
        }
        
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
            bool hasSubject = !string.IsNullOrWhiteSpace(SubjectTextBox.Text);
            bool hasMessage = !string.IsNullOrWhiteSpace(MessageTextBox.Text) && 
                             MessageTextBox.Text.Length >= 10;
            bool hasRating = _selectedRating > 0;
            
            SendButton.IsEnabled = hasSubject && hasMessage && hasRating;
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
                
                // Prepare feedback data
                var feedbackData = new FeedbackData
                {
                    FeedbackText = $"{SubjectTextBox.Text}\n\n{MessageTextBox.Text}",
                    Rating = _selectedRating,
                    FeedbackType = feedbackType,
                    UserEmail = string.IsNullOrWhiteSpace(EmailTextBox.Text) ? null : EmailTextBox.Text,
                    AppVersion = "1.4.1",
                    OsVersion = Environment.OSVersion.ToString(),
                    LicenseType = "Free", // TODO: Get from LicenseManager
                    Country = countryInfo.Country,
                    CountryCode = countryInfo.CountryCode
                };
                
                // Submit to Supabase
                bool success = await _supabaseService.SubmitFeedbackAsync(feedbackData);
                
                if (success)
                {
                    MessageBox.Show(
                        "Feedback sent successfully!\n\nThank you for your valuable input. 🙏",
                        "Success",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                    
                    this.DialogResult = true;
                    this.Close();
                }
                else
                {
                    // Fallback: Save locally
                    SaveFeedbackLocally(feedbackData);
                    
                    MessageBox.Show(
                        "Failed to send feedback online.\n\n" +
                        "Your feedback has been saved locally.\n" +
                        "Please try again later or email us at support@screenshotdrag.com",
                        "Send Failed",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                    
                    this.DialogResult = false;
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
