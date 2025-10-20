using System;
using Microsoft.Win32;

namespace ScreenshotDrag.Utils
{
    /// <summary>
    /// Manages license validation and activation for ScreenshotDrag application.
    /// Handles registry-based license storage and validation.
    /// </summary>
    public static class LicenseManager
    {
        private const string LICENSE_REGISTRY_KEY = @"Software\ScreenshotDrag\License";
        private const string LICENSE_TYPE_VALUE = "LicenseType";
        private static LicenseType? _cachedLicenseType = null;

        /// <summary>
        /// Gets the current license type from registry or cache.
        /// Returns Free license as default if no valid license is found.
        /// </summary>
        /// <returns>The current license type</returns>
        public static LicenseType GetLicenseType()
        {
            if (_cachedLicenseType.HasValue)
                return _cachedLicenseType.Value;

            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(LICENSE_REGISTRY_KEY))
                {
                    if (key != null)
                    {
                        var licenseTypeStr = key.GetValue(LICENSE_TYPE_VALUE) as string;
                        if (System.Enum.TryParse<LicenseType>(licenseTypeStr, out var licenseType))
                        {
                            _cachedLicenseType = licenseType;
                            return licenseType;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to read license type from registry: {ex.Message}");
            }

            _cachedLicenseType = LicenseType.Free;
            return LicenseType.Free;
        }

        /// <summary>
        /// Activates a Pro license with the provided license key.
        /// Validates the key format and checksum before activation.
        /// </summary>
        /// <param name="licenseKey">The license key to activate</param>
        /// <returns>True if activation was successful, false otherwise</returns>
        public static bool ActivateLicense(string licenseKey)
        {
            if (string.IsNullOrWhiteSpace(licenseKey))
                return false;

            if (!ValidateLicenseKey(licenseKey))
                return false;

            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(LICENSE_REGISTRY_KEY))
                {
                    if (key != null)
                    {
                        key.SetValue(LICENSE_TYPE_VALUE, LicenseType.Pro.ToString());
                        _cachedLicenseType = LicenseType.Pro;
                        return true;
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to activate license in registry: {ex.Message}");
            }

            return false;
        }

        private static bool ValidateLicenseKey(string licenseKey)
        {
            var parts = licenseKey.Split('-');
            if (parts.Length != 4)
                return false;

            foreach (var part in parts)
            {
                if (part.Length != 4)
                    return false;
            }

            var checksum = CalculateChecksum(licenseKey);
            return checksum == parts[3];
        }

        private static string CalculateChecksum(string input)
        {
            var parts = input.Split('-');
            if (parts.Length < 3)
                return "0000";

            var data = parts[0] + parts[1] + parts[2];
            int sum = 0;
            foreach (char c in data)
            {
                sum += c;
            }

            return (sum % 10000).ToString("D4");
        }

        public static int GetMaxThumbnails()
        {
            var licenseType = GetLicenseType();
            return licenseType == LicenseType.Pro ? 1000 : 8;
        }

        public static bool ShouldShowWatermark()
        {
            var licenseType = GetLicenseType();
            return licenseType == LicenseType.Free;
        }

        public static string GetLicenseInfo()
        {
            var licenseType = GetLicenseType();

            if (licenseType == LicenseType.Pro)
            {
                return "Pro License";
            }

            return "Free License (Max 8 captures)";
        }

        public static void ResetToFree()
        {
            try
            {
                // First clear cache
                _cachedLicenseType = null;
                
                // Delete registry key
                using (var key = Registry.CurrentUser.OpenSubKey(LICENSE_REGISTRY_KEY, true))
                {
                    if (key != null)
                    {
                        // Delete license key value
                        key.DeleteValue(LICENSE_TYPE_VALUE, false);
                    }
                }

                // Set cached license type to Free
                _cachedLicenseType = LicenseType.Free;
                
                System.Diagnostics.Debug.WriteLine("✅ License reset to Free");
                System.Diagnostics.Debug.WriteLine($"✅ Cached license type: {_cachedLicenseType}");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ Error resetting license: {ex.Message}");
            }
        }

        public static void ClearCache()
        {
            _cachedLicenseType = null;
            System.Diagnostics.Debug.WriteLine("🔄 License cache cleared");
        }
    }
}
