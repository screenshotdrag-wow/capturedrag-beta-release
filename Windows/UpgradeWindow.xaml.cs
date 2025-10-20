using System.Windows;

namespace ScreenshotDrag.Windows
{
    public partial class UpgradeWindow : Window
    {
        public bool GoUpgrade { get; private set; } = false;

        public UpgradeWindow()
        {
            InitializeComponent();

            UpgradeButton.Click += (s, e) => { GoUpgrade = true; DialogResult = true; };
            LaterButton.Click += (s, e) => { GoUpgrade = false; DialogResult = false; };
        }
    }
}


