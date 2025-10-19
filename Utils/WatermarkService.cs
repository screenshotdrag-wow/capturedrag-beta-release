using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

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

                    string watermarkText = "Screenshot Drag";
                    string subText = "Removed in Pro version";

                    int fontSize = Math.Max(12, originalImage.Width / 80);
                    int subFontSize = Math.Max(8, fontSize * 2 / 3);
                    
                    using (var font = new Font("Arial", fontSize, FontStyle.Bold))
                    using (var subFont = new Font("Arial", subFontSize, FontStyle.Regular))
                    {
                        var textSize = graphics.MeasureString(watermarkText, font);
                        var subTextSize = graphics.MeasureString(subText, subFont);

                        float maxWidth = Math.Max(textSize.Width, subTextSize.Width);
                        float totalHeight = textSize.Height + subTextSize.Height + 2;

                        float x = originalImage.Width - maxWidth - 10;
                        float y = originalImage.Height - totalHeight - 10;

                        // Background for both texts
                        using (var backgroundBrush = new SolidBrush(Color.FromArgb(100, 0, 0, 0)))
                        {
                            var backgroundRect = new RectangleF(
                                x - 5,
                                y - 2,
                                maxWidth + 10,
                                totalHeight + 4
                            );
                            graphics.FillRectangle(backgroundBrush, backgroundRect);
                        }

                        // Main watermark text
                        using (var textBrush = new SolidBrush(Color.FromArgb(150, 255, 255, 255)))
                        {
                            graphics.DrawString(watermarkText, font, textBrush, x, y);
                        }

                        // Sub text (smaller, more transparent)
                        using (var subTextBrush = new SolidBrush(Color.FromArgb(100, 255, 255, 255)))
                        {
                            float subX = x;
                            float subY = y + textSize.Height + 2;
                            graphics.DrawString(subText, subFont, subTextBrush, subX, subY);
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
