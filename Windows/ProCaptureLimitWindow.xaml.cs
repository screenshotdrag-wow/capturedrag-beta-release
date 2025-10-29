using System.Windows;

namespace ScreenshotDrag.Windows
{
    public partial class ProCaptureLimitWindow : Window
    {
        public bool OpenSettings { get; private set; } = false;

        public ProCaptureLimitWindow(int currentCount, int maxLimit)
        {
            InitializeComponent();

            // Update UI with current values
            MaxLimitRun.Text = maxLimit.ToString();
            CurrentCountText.Text = $"Current captures: {currentCount}";
            MaxLimitText.Text = $"Maximum limit: {maxLimit}";

            SettingsButton.Click += (s, e) => { OpenSettings = true; DialogResult = true; };
            LaterButton.Click += (s, e) => { OpenSettings = false; DialogResult = false; };
        }
    }
}

