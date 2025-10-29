using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace ScreenshotDrag.Utils
{
    public static class WatermarkService
    {
        public static Bitmap? AddWatermark(Bitmap? originalImage)
        {
            if (originalImage == null)
                return null;

            try
            {
                // Preserve original pixel format for best quality
                var watermarkedImage = new Bitmap(originalImage.Width, originalImage.Height, originalImage.PixelFormat);

                using (var graphics = Graphics.FromImage(watermarkedImage))
                {
                    // Set highest quality rendering
                    graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    graphics.CompositingQuality = CompositingQuality.HighQuality;
                    graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                    graphics.DrawImage(originalImage, 0, 0, originalImage.Width, originalImage.Height);

                    string watermarkText = "Screenshot By Capture Drag";

                    int fontSize = Math.Max(12, originalImage.Width / 80);
                    
                    using (var font = new Font("Arial", fontSize, FontStyle.Bold))
                    using (var backgroundBrush = new SolidBrush(Color.FromArgb(100, 0, 0, 0)))
                    using (var textBrush = new SolidBrush(Color.FromArgb(150, 255, 255, 255)))
                    {
                        var textSize = graphics.MeasureString(watermarkText, font);

                        float x = originalImage.Width - textSize.Width - 10;
                        float y = originalImage.Height - textSize.Height - 10;

                        // Background for text
                        var backgroundRect = new RectangleF(x - 5, y - 2, textSize.Width + 10, textSize.Height + 4);
                        graphics.FillRectangle(backgroundBrush, backgroundRect);

                        // Main watermark text
                        graphics.DrawString(watermarkText, font, textBrush, x, y);
                    }
                }

                return watermarkedImage;
            }
            catch
            {
                return originalImage;
            }
        }
    }
}
