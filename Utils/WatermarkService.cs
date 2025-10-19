using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace ScreenshotDrag.Utils
{
    public static class WatermarkService
    {
        public static Bitmap AddWatermark(Bitmap originalImage)
        {
            if (originalImage == null)
                return originalImage;

            try
            {
                var watermarkedImage = new Bitmap(originalImage.Width, originalImage.Height);

                using (var graphics = Graphics.FromImage(watermarkedImage))
                {
                    graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    graphics.SmoothingMode = SmoothingMode.HighQuality;
                    graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;

                    graphics.DrawImage(originalImage, 0, 0, originalImage.Width, originalImage.Height);

                    string watermarkText = "ScreenshotDrag";

                    int fontSize = Math.Max(12, originalImage.Width / 80);
                    using (var font = new Font("Arial", fontSize, FontStyle.Bold))
                    {
                        var textSize = graphics.MeasureString(watermarkText, font);

                        float x = originalImage.Width - textSize.Width - 10;
                        float y = originalImage.Height - textSize.Height - 10;

                        using (var backgroundBrush = new SolidBrush(Color.FromArgb(100, 0, 0, 0)))
                        {
                            var backgroundRect = new RectangleF(
                                x - 5,
                                y - 2,
                                textSize.Width + 10,
                                textSize.Height + 4
                            );
                            graphics.FillRectangle(backgroundBrush, backgroundRect);
                        }

                        using (var textBrush = new SolidBrush(Color.FromArgb(150, 255, 255, 255)))
                        {
                            graphics.DrawString(watermarkText, font, textBrush, x, y);
                        }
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
