using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;

namespace ScreenshotDrag.Windows
{
    public partial class FeedbackWindow : Window
    {
        private const int MaxMessageLength = 1000;
        
        public FeedbackWindow()
        {
            InitializeComponent();
            UpdateSendButtonState();
            
            // Set placeholder texts
            EmailTextBox.Text = "";
            SubjectTextBox.Text = "";
            MessageTextBox.Text = "";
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
            CharacterCountText.Text = $"{currentLength} / {MaxMessageLength} 글자";
            
            if (currentLength > MaxMessageLength * 0.9)
            {
                CharacterCountText.Foreground = new System.Windows.Media.SolidColorBrush(
                    System.Windows.Media.Color.FromRgb(239, 68, 68)); // Red
            }
            else
            {
                CharacterCountText.Foreground = new System.Windows.Media.SolidColorBrush(
                    System.Windows.Media.Color.FromRgb(107, 114, 128)); // Gray
            }
        }
        
        private void UpdateSendButtonState()
        {
            bool hasSubject = !string.IsNullOrWhiteSpace(SubjectTextBox.Text);
            bool hasMessage = !string.IsNullOrWhiteSpace(MessageTextBox.Text) && 
                             MessageTextBox.Text.Length >= 10;
            
            SendButton.IsEnabled = hasSubject && hasMessage;
        }
        
        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            this.DialogResult = false;
            this.Close();
        }
        
        private void SendButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string feedback = GenerateFeedbackText();
                
                // Save to local file first
                SaveFeedbackLocally(feedback);
                
                // Try to open email client
                bool emailOpened = TryOpenEmailClient(feedback);
                
                if (emailOpened)
                {
                    MessageBox.Show(
                        "피드백이 준비되었습니다!\n\n" +
                        "1. 이메일 클라이언트가 열렸습니다\n" +
                        "2. 피드백 내용이 자동으로 입력되었습니다\n" +
                        "3. 이메일을 전송해주세요\n\n" +
                        "또한 피드백이 로컬 파일로도 저장되었습니다.",
                        "피드백 준비 완료",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                }
                else
                {
                    MessageBox.Show(
                        "피드백이 준비되었습니다!\n\n" +
                        "피드백 내용이 로컬 파일로 저장되었습니다.\n" +
                        "파일 위치: " + GetFeedbackFilePath(),
                        "피드백 저장 완료",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                }
                
                this.DialogResult = true;
                this.Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"피드백 처리 중 오류가 발생했습니다:\n{ex.Message}",
                    "오류",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }
        
        private string GenerateFeedbackText()
        {
            string category = BugReportRadio.IsChecked == true ? "버그 신고" : "기능 요청";
            string email = string.IsNullOrWhiteSpace(EmailTextBox.Text) ? "미제공" : EmailTextBox.Text;
            string timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            
            StringBuilder feedback = new StringBuilder();
            feedback.AppendLine("=== ScreenshotDrag 피드백 ===");
            feedback.AppendLine($"카테고리: {category}");
            feedback.AppendLine($"이메일: {email}");
            feedback.AppendLine($"제목: {SubjectTextBox.Text}");
            feedback.AppendLine($"시간: {timestamp}");
            feedback.AppendLine($"앱 버전: 1.0.0");
            feedback.AppendLine();
            feedback.AppendLine("=== 피드백 내용 ===");
            feedback.AppendLine(MessageTextBox.Text);
            feedback.AppendLine();
            feedback.AppendLine("=== 시스템 정보 ===");
            feedback.AppendLine($"운영체제: {Environment.OSVersion}");
            feedback.AppendLine($".NET 버전: {Environment.Version}");
            feedback.AppendLine($"사용자: {Environment.UserName}");
            
            return feedback.ToString();
        }
        
        private void SaveFeedbackLocally(string feedback)
        {
            string filePath = GetFeedbackFilePath();
            string? directory = Path.GetDirectoryName(filePath);
            
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }
            
            File.WriteAllText(filePath, feedback, Encoding.UTF8);
        }
        
        private string GetFeedbackFilePath()
        {
            string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            string category = BugReportRadio.IsChecked == true ? "Bug" : "Feature";
            string fileName = $"Feedback_{category}_{timestamp}.txt";
            
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) ?? "",
                "ScreenshotDrag",
                "Feedback",
                fileName);
        }
        
        private bool TryOpenEmailClient(string feedback)
        {
            try
            {
                string subject = Uri.EscapeDataString($"[ScreenshotDrag] {SubjectTextBox.Text}");
                string body = Uri.EscapeDataString(feedback);
                string emailAddress = "support@screenshotdrag.com"; // 실제 지원 이메일로 변경
                
                string mailtoUrl = $"mailto:{emailAddress}?subject={subject}&body={body}";
                
                Process.Start(new ProcessStartInfo
                {
                    FileName = mailtoUrl,
                    UseShellExecute = true
                });
                
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
