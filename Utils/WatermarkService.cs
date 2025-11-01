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

                    // 워터마크가 이미지 경계 내에 완전히 들어가도록 위치 계산
                    float padding = 10f;
                    float x = originalImage.Width - textSize.Width - padding;
                    float y = originalImage.Height - textSize.Height - padding;
                    
                    // 이미지 경계를 넘지 않도록 제한
                    if (x < 0) x = padding;
                    if (y < 0) y = padding;
                    if (x + textSize.Width > originalImage.Width) x = originalImage.Width - textSize.Width - padding;
                    if (y + textSize.Height > originalImage.Height) y = originalImage.Height - textSize.Height - padding;

                    // Background for text (경계 확인)
                    float bgX = Math.Max(0, x - 5);
                    float bgY = Math.Max(0, y - 2);
                    float bgWidth = Math.Min(textSize.Width + 10, originalImage.Width - bgX);
                    float bgHeight = Math.Min(textSize.Height + 4, originalImage.Height - bgY);
                    var backgroundRect = new RectangleF(bgX, bgY, bgWidth, bgHeight);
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
