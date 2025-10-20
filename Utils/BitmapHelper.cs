using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;

namespace ScreenshotDrag.Utils
{
    /// <summary>
    /// Provides utility methods for bitmap operations and conversions.
    /// Handles bitmap to BitmapSource conversion and graphics quality settings.
    /// </summary>
    public static class BitmapHelper
    {
        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        /// <summary>
        /// Converts a System.Drawing.Bitmap to a WPF BitmapSource.
        /// Properly handles memory management and resource cleanup.
        /// </summary>
        /// <param name="bitmap">The bitmap to convert</param>
        /// <returns>A WPF BitmapSource</returns>
        public static BitmapSource ConvertToBitmapSource(Bitmap bitmap)
        {
            var hBitmap = bitmap.GetHbitmap();
            try
            {
                return System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(
                    hBitmap,
                    IntPtr.Zero,
                    System.Windows.Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
            }
            finally
            {
                DeleteObject(hBitmap);
            }
        }

        /// <summary>
        /// Configures a Graphics object for high-quality rendering.
        /// Sets interpolation, smoothing, pixel offset, and compositing quality to high settings.
        /// </summary>
        /// <param name="graphics">The Graphics object to configure</param>
        public static void SetHighQualityGraphics(Graphics graphics)
        {
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            graphics.SmoothingMode = SmoothingMode.HighQuality;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            graphics.CompositingQuality = CompositingQuality.HighQuality;
        }
    }
}

