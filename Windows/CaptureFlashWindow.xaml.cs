using System;
using System.Windows;
using System.Windows.Media.Animation;

namespace ScreenshotDrag.Windows
{
    public partial class CaptureFlashWindow : Window
    {
        public CaptureFlashWindow()
        {
            InitializeComponent();
            
            // Set window to cover all screens with proper multi-monitor support
            this.Left = SystemParameters.VirtualScreenLeft;
            this.Top = SystemParameters.VirtualScreenTop;
            this.Width = SystemParameters.VirtualScreenWidth;
            this.Height = SystemParameters.VirtualScreenHeight;
            
            // Start flash animation when window is loaded
            this.Loaded += (s, e) =>
            {
                var storyboard = (Storyboard)this.Resources["FlashAnimation"];
                storyboard.Completed += (sender, args) =>
                {
                    this.Close();
                };
                storyboard.Begin();
            };
        }
    }
}

