using System;
using System.Text;

namespace ScreenshotDrag.Utils
{
    /// <summary>
    /// Generates valid license keys for ScreenshotDrag application.
    /// Creates keys with checksum validation for license activation.
    /// </summary>
    public static class LicenseKeyGenerator
    {
        private static Random _random = new Random();

        /// <summary>
        /// Generates a valid license key with checksum validation.
        /// Format: XXXX-XXXX-XXXX-XXXX where the last part is the checksum.
        /// </summary>
        /// <returns>A valid license key string</returns>
        public static string GenerateValidKey()
        {
            string part1 = GenerateRandomPart();
            string part2 = GenerateRandomPart();
            string part3 = GenerateRandomPart();

            string checksum = CalculateChecksum(part1 + part2 + part3);

            return $"{part1}-{part2}-{part3}-{checksum}";
        }

        private static string GenerateRandomPart()
        {
            const string chars = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
            var result = new StringBuilder(4);

            for (int i = 0; i < 4; i++)
            {
                result.Append(chars[_random.Next(chars.Length)]);
            }

            return result.ToString();
        }

        private static string CalculateChecksum(string input)
        {
            int sum = 0;
            foreach (char c in input)
            {
                sum += c;
            }
            return (sum % 10000).ToString("D4");
        }
    }
}
