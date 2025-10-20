using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace ScreenshotDrag.Utils
{
    /// <summary>
    /// 이미지 압축 유틸리티 클래스
    /// 피드백 첨부 파일의 크기를 최적화하여 Supabase 저장공간을 절약합니다.
    /// </summary>
    public static class ImageCompressor
    {
        private const int MAX_WIDTH = 1920;
        private const int MAX_HEIGHT = 1080;
        private const int MAX_FILE_SIZE_KB = 1024; // 1MB
        private const int QUALITY_LEVEL = 80; // JPEG 품질 (0-100)

        /// <summary>
        /// 이미지 파일을 압축합니다.
        /// </summary>
        /// <param name="inputPath">원본 이미지 경로</param>
        /// <param name="outputPath">압축된 이미지 저장 경로 (null이면 원본 파일 덮어쓰기)</param>
        /// <returns>압축 성공 여부</returns>
        public static bool CompressImage(string inputPath, string? outputPath = null)
        {
            try
            {
                if (!File.Exists(inputPath))
                {
                    System.Diagnostics.Debug.WriteLine($"⚠️ Image file not found: {inputPath}");
                    return false;
                }

                // 원본 파일 크기 확인
                var originalSize = new FileInfo(inputPath).Length;
                if (originalSize <= MAX_FILE_SIZE_KB * 1024)
                {
                    System.Diagnostics.Debug.WriteLine($"✓ Image already small enough: {originalSize / 1024}KB");
                    return true; // 이미 충분히 작음
                }

                using var originalImage = Image.FromFile(inputPath);
                
                // 이미지 크기 조정
                var resizedImage = ResizeImageIfNeeded(originalImage);
                
                // JPEG 품질로 압축
                var compressedPath = outputPath ?? Path.GetTempFileName() + ".jpg";
                SaveAsCompressedJpeg(resizedImage, compressedPath);

                // 압축 결과 확인
                var compressedSize = new FileInfo(compressedPath).Length;
                System.Diagnostics.Debug.WriteLine($"📦 Image compressed: {originalSize / 1024}KB → {compressedSize / 1024}KB");

                // 원본 파일을 압축된 파일로 교체
                if (outputPath == null)
                {
                    File.Delete(inputPath);
                    File.Move(compressedPath, inputPath);
                }

                // 리소스 정리
                resizedImage?.Dispose();

                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"✗ Image compression failed: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// 이미지 크기를 필요시 조정합니다.
        /// </summary>
        private static Image ResizeImageIfNeeded(Image originalImage)
        {
            if (originalImage.Width <= MAX_WIDTH && originalImage.Height <= MAX_HEIGHT)
            {
                return originalImage; // 크기 조정 불필요
            }

            // 비율 유지하면서 크기 조정
            var ratio = Math.Min((double)MAX_WIDTH / originalImage.Width, (double)MAX_HEIGHT / originalImage.Height);
            var newWidth = (int)(originalImage.Width * ratio);
            var newHeight = (int)(originalImage.Height * ratio);

            var resizedImage = new Bitmap(newWidth, newHeight);
            using (var graphics = Graphics.FromImage(resizedImage))
            {
                graphics.CompositingQuality = System.Drawing.Drawing2D.CompositingQuality.HighQuality;
                graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
                graphics.DrawImage(originalImage, 0, 0, newWidth, newHeight);
            }

            return resizedImage;
        }

        /// <summary>
        /// 이미지를 압축된 JPEG로 저장합니다.
        /// </summary>
        private static void SaveAsCompressedJpeg(Image image, string outputPath)
        {
            var jpegCodec = GetJpegCodec();
            var encoderParams = new EncoderParameters(1);
            encoderParams.Param[0] = new EncoderParameter(Encoder.Quality, QUALITY_LEVEL);

            image.Save(outputPath, jpegCodec, encoderParams);
        }

        /// <summary>
        /// JPEG 코덱을 가져옵니다.
        /// </summary>
        private static ImageCodecInfo GetJpegCodec()
        {
            var codecs = ImageCodecInfo.GetImageDecoders();
            foreach (var codec in codecs)
            {
                if (codec.FormatID == ImageFormat.Jpeg.Guid)
                {
                    return codec;
                }
            }
            throw new InvalidOperationException("JPEG codec not found");
        }

        /// <summary>
        /// 파일이 이미지인지 확인합니다.
        /// </summary>
        public static bool IsImageFile(string filePath)
        {
            var extension = Path.GetExtension(filePath).ToLowerInvariant();
            return extension == ".png" || extension == ".jpg" || extension == ".jpeg" || 
                   extension == ".bmp" || extension == ".gif" || extension == ".tiff";
        }

        /// <summary>
        /// 파일 크기를 KB 단위로 반환합니다.
        /// </summary>
        public static long GetFileSizeKB(string filePath)
        {
            if (!File.Exists(filePath)) return 0;
            return new FileInfo(filePath).Length / 1024;
        }
    }
}

