using System.Windows;
using System.Windows.Input;

namespace ScreenshotDrag.Windows
{
    public partial class FeedbackSuccessWindow : Window
    {
        public FeedbackSuccessWindow()
        {
            InitializeComponent();
            OKButton.Click += (s, e) => { DialogResult = true; Close(); };
        }
        
        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
            Close();
        }
    }
}

