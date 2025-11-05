using System;
using System.Linq;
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
        private const string LICENSE_KEY_TYPE_VALUE = "LicenseKeyType";
        private const string ACTIVATION_DATE_VALUE = "ActivationDate";
        private const string VALID_DAYS_VALUE = "ValidDays";
        private const string EXPIRY_DATE_VALUE = "ExpiryDate";
        private static LicenseType? _cachedLicenseType = null;
        
        // 임시 키 접두사 (20일 유효)
        private const string TRIAL_KEY_PREFIX = "TRIAL";

        /// <summary>
        /// Gets the current license type from registry or cache.
        /// Returns Free license as default if no valid license is found.
        /// Automatically checks for trial expiration and converts to Free if expired.
        /// </summary>
        /// <returns>The current license type</returns>
        public static LicenseType GetLicenseType()
        {
            if (_cachedLicenseType.HasValue)
            {
                // 캐시된 값이 있더라도 만료일 체크는 필요
                CheckTrialExpiration();
                return _cachedLicenseType.Value;
            }

            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(LICENSE_REGISTRY_KEY))
                {
                    if (key != null)
                    {
                        var licenseTypeStr = key.GetValue(LICENSE_TYPE_VALUE) as string;
                        if (System.Enum.TryParse<LicenseType>(licenseTypeStr, out var licenseType))
                        {
                            // 만료일 체크 (임시 키인 경우)
                            if (licenseType == LicenseType.Pro)
                            {
                                if (IsTrialExpired(key))
                                {
                                    // 만료된 경우 Free로 전환
                                    ResetToFree();
                                    _cachedLicenseType = LicenseType.Free;
                                    return LicenseType.Free;
                                }
                            }
                            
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
        /// 임시 라이선스 키가 만료되었는지 확인합니다.
        /// </summary>
        private static bool IsTrialExpired(RegistryKey key)
        {
            try
            {
                var keyType = key.GetValue(LICENSE_KEY_TYPE_VALUE) as string;
                
                // 영구 키인 경우 만료 없음
                if (keyType != "Trial" && keyType != "Temporary")
                    return false;
                
                var activationDateStr = key.GetValue(ACTIVATION_DATE_VALUE) as string;
                if (string.IsNullOrEmpty(activationDateStr))
                    return false;
                
                if (!DateTime.TryParse(activationDateStr, out var activationDate))
                    return false;
                
                var validDaysObj = key.GetValue(VALID_DAYS_VALUE);
                int validDays = 20; // 기본값 20일
                if (validDaysObj is int days)
                    validDays = days;
                else if (validDaysObj is string daysStr && int.TryParse(daysStr, out var parsedDays))
                    validDays = parsedDays;
                
                var expiryDate = activationDate.AddDays(validDays);
                var now = DateTime.Now;
                
                if (now > expiryDate)
                {
                    System.Diagnostics.Debug.WriteLine($"⏰ Trial license expired. Activated: {activationDate:yyyy-MM-dd}, Expired: {expiryDate:yyyy-MM-dd}");
                    return true;
                }
                
                return false;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to check trial expiration: {ex.Message}");
                return false;
            }
        }
        
        /// <summary>
        /// 만료일 체크 및 필요시 Free로 전환합니다.
        /// </summary>
        private static void CheckTrialExpiration()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(LICENSE_REGISTRY_KEY))
                {
                    if (key != null && _cachedLicenseType == LicenseType.Pro)
                    {
                        if (IsTrialExpired(key))
                        {
                            ResetToFree();
                            _cachedLicenseType = LicenseType.Free;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to check trial expiration: {ex.Message}");
            }
        }

        /// <summary>
        /// Activates a Pro license with the provided license key.
        /// Validates the key format and checksum before activation.
        /// Automatically detects trial keys (TRIAL- prefix) and sets expiration date.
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
                        
                        // 임시 키인지 확인 (TRIAL- 접두사)
                        bool isTrialKey = licenseKey.StartsWith(TRIAL_KEY_PREFIX + "-", StringComparison.OrdinalIgnoreCase);
                        
                        if (isTrialKey)
                        {
                            // 임시 키: 활성화 날짜 및 유효기간 저장
                            var activationDate = DateTime.Now;
                            int validDays = 20; // 20일 유효
                            
                            key.SetValue(LICENSE_KEY_TYPE_VALUE, "Trial");
                            key.SetValue(ACTIVATION_DATE_VALUE, activationDate.ToString("yyyy-MM-dd"));
                            key.SetValue(VALID_DAYS_VALUE, validDays);
                            key.SetValue(EXPIRY_DATE_VALUE, activationDate.AddDays(validDays).ToString("yyyy-MM-dd"));
                            
                            System.Diagnostics.Debug.WriteLine($"✅ Trial license activated. Valid until: {activationDate.AddDays(validDays):yyyy-MM-dd}");
                        }
                        else
                        {
                            // 영구 키: 키 타입만 저장
                            key.SetValue(LICENSE_KEY_TYPE_VALUE, "Permanent");
                            // 임시 키 관련 값 제거 (혹시 남아있을 수 있음)
                            try
                            {
                                key.DeleteValue(ACTIVATION_DATE_VALUE, false);
                                key.DeleteValue(VALID_DAYS_VALUE, false);
                                key.DeleteValue(EXPIRY_DATE_VALUE, false);
                            }
                            catch { } // 값이 없으면 무시
                            
                            System.Diagnostics.Debug.WriteLine($"✅ Permanent license activated.");
                        }
                        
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

            // 임시 키의 경우 첫 번째 부분이 "TRIAL"이므로 5자리일 수 있음
            // 체크섬 계산을 위해 TRIAL 부분을 제외하고 검증
            bool isTrialKey = parts[0].Equals(TRIAL_KEY_PREFIX, StringComparison.OrdinalIgnoreCase);
            
            if (isTrialKey)
            {
                // 임시 키: TRIAL-XXXX-XXXX-XXXX 형식
                // TRIAL은 5자리, 나머지는 4자리
                if (parts[0].Length != 5)
                    return false;
                for (int i = 1; i < 4; i++)
                {
                    if (parts[i].Length != 4)
                        return false;
                }
            }
            else
            {
                // 영구 키: 모든 부분이 4자리
                foreach (var part in parts)
                {
                    if (part.Length != 4)
                        return false;
                }
            }

            var checksum = CalculateChecksum(licenseKey);
            return checksum == parts[3];
        }

        private static string CalculateChecksum(string input)
        {
            var parts = input.Split('-');
            if (parts.Length < 3)
                return "0000";

            // TRIAL 키의 경우도 동일하게 계산 (TRIAL 포함)
            var data = parts[0] + parts[1] + parts[2];
            int sum = 0;
            foreach (char c in data)
            {
                sum += c;
            }

            return (sum % 10000).ToString("D4");
        }
        
        /// <summary>
        /// 20일 유효한 임시 라이선스 키를 생성합니다.
        /// 형식: TRIAL-XXXX-XXXX-XXXX
        /// </summary>
        /// <returns>생성된 임시 라이선스 키</returns>
        public static string GenerateTrialKey()
        {
            var random = new Random();
            var chars = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
            
            // 두 번째 부분 생성 (4자리)
            string part2 = new string(Enumerable.Range(0, 4)
                .Select(_ => chars[random.Next(chars.Length)])
                .ToArray());
            
            // 세 번째 부분 생성 (4자리)
            string part3 = new string(Enumerable.Range(0, 4)
                .Select(_ => chars[random.Next(chars.Length)])
                .ToArray());
            
            // 체크섬 계산
            string licenseKeyWithoutChecksum = $"TRIAL-{part2}-{part3}";
            string checksum = CalculateChecksum(licenseKeyWithoutChecksum);
            
            return $"TRIAL-{part2}-{part3}-{checksum}";
        }

        public static int GetMaxThumbnails()
        {
            var licenseType = GetLicenseType();
            if (licenseType == LicenseType.Pro)
            {
                // Pro 버전: 기본 30개, 10~150개 범위에서 조절 가능
                return GetProMaxThumbnails();
            }
            return 3; // Free 버전: 고정 3개
        }

        /// <summary>
        /// Pro 버전의 최대 썸네일 수를 가져옵니다 (기본 30개, 범위: 10~150개)
        /// </summary>
        public static int GetProMaxThumbnails()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(LICENSE_REGISTRY_KEY))
                {
                    if (key != null)
                    {
                        var maxThumbnails = key.GetValue("MaxThumbnails");
                        if (maxThumbnails is int value && value >= 0 && value <= 100)
                        {
                            return value;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to read max thumbnails from registry: {ex.Message}");
            }

            // 기본값: 10개 (안정적인 시작점)
            return 10;
        }

        /// <summary>
        /// Pro 버전의 최대 썸네일 수를 설정합니다 (0~100 범위)
        /// </summary>
        public static bool SetProMaxThumbnails(int maxThumbnails)
        {
            if (GetLicenseType() != LicenseType.Pro)
                return false;

            if (maxThumbnails < 0 || maxThumbnails > 100)
                return false;

            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(LICENSE_REGISTRY_KEY))
                {
                    if (key != null)
                    {
                        key.SetValue("MaxThumbnails", maxThumbnails);
                        System.Diagnostics.Debug.WriteLine($"✅ Pro max thumbnails set to: {maxThumbnails}");
                        return true;
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to set max thumbnails in registry: {ex.Message}");
            }

            return false;
        }

        /// <summary>
        /// 캡처 수에 따른 예상 부하 정보를 가져옵니다 (동적 데이터 기준)
        /// 사용자 PC의 실제 해상도와 모니터 설정을 기반으로 계산
        /// </summary>
        public static (string memoryUsage, string storageUsage, string cpuUsage, string gpuUsage, string performance, string recommendation) GetLoadInfo(int captureCount)
        {
            // 동적 데이터 계산 (사용자 PC 기준)
            var screenWidth = (int)System.Windows.SystemParameters.VirtualScreenWidth;
            var screenHeight = (int)System.Windows.SystemParameters.VirtualScreenHeight;
            var totalPixels = screenWidth * screenHeight;
            
            // PNG 압축률 기반 계산 (실제 데이터)
            const double estimatedBytesPerPixel = 3.5; // PNG 압축 평균
            var storagePerCaptureMB = (totalPixels * estimatedBytesPerPixel) / (1024.0 * 1024.0);
            
            // 메모리 사용량 (압축된 썸네일 + 원본)
            var memoryPerCaptureMB = storagePerCaptureMB * 1.1; // 썸네일 + 오버헤드
            
            // 기본값들 (다른 앱과의 공존을 고려한 현실적 수치)
            const double baseMemoryMB = 80; // 기본 앱 메모리
            const double baseCpuPercent = 3; // 기본 CPU (낮춤)
            const double cpuPerCapturePercent = 0.2; // 캡처당 CPU (낮춤)
            const double baseGpuMB = 60; // 기본 GPU 메모리
            const double gpuPerCaptureMB = 2; // 캡처당 GPU 메모리 (낮춤)

            // 계산
            double totalMemoryMB = baseMemoryMB + (captureCount * memoryPerCaptureMB);
            double totalStorageMB = captureCount * storagePerCaptureMB;
            double totalCpuPercent = baseCpuPercent + (captureCount * cpuPerCapturePercent);
            double totalGpuMB = baseGpuMB + (captureCount * gpuPerCaptureMB);

            // 포맷팅
            string memoryStr = totalMemoryMB >= 1024 ? $"~{totalMemoryMB / 1024:F1}GB" : $"~{totalMemoryMB:F0}MB";
            string storageStr = totalStorageMB >= 1024 ? $"~{totalStorageMB / 1024:F1}GB" : $"~{totalStorageMB:F0}MB";
            string cpuStr = $"~{totalCpuPercent:F0}%";
            string gpuStr = totalGpuMB >= 1024 ? $"~{totalGpuMB / 1024:F1}GB" : $"~{totalGpuMB:F0}MB";

            // 성능 및 권장사항 결정
            string performance, recommendation;
            if (totalMemoryMB <= 200)
            {
                performance = "낮음";
                recommendation = "일반 사용";
            }
            else if (totalMemoryMB <= 500)
            {
                performance = "낮음";
                recommendation = "적극적 사용";
            }
            else if (totalMemoryMB <= 1000)
            {
                performance = "보통";
                recommendation = "일반 사용";
            }
            else if (totalMemoryMB <= 2000)
            {
                performance = "보통";
                recommendation = "적극적 사용";
            }
            else if (totalMemoryMB <= 3000)
            {
                performance = "높음";
                recommendation = "고성능 PC";
            }
            else if (totalMemoryMB <= 4000)
            {
                performance = "높음";
                recommendation = "고성능 PC";
            }
            else if (totalMemoryMB <= 5000)
            {
                performance = "매우 높음";
                recommendation = "전문가용";
            }
            else
            {
                performance = "극한";
                recommendation = "전문가용";
            }

            return (memoryStr, storageStr, cpuStr, gpuStr, performance, recommendation);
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

            return "Free License (Max 3 captures)";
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
                        // Delete trial-related values
                        try
                        {
                            key.DeleteValue(LICENSE_KEY_TYPE_VALUE, false);
                            key.DeleteValue(ACTIVATION_DATE_VALUE, false);
                            key.DeleteValue(VALID_DAYS_VALUE, false);
                            key.DeleteValue(EXPIRY_DATE_VALUE, false);
                        }
                        catch { } // 값이 없으면 무시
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
