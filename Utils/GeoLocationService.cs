using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;

namespace ScreenshotDrag.Utils
{
    /// <summary>
    /// Service for detecting user's country based on IP address
    /// Uses free IP geolocation API
    /// ⚠️ DEPRECATED: 국가 정보 수집을 중단했습니다 (Windows Store 정책 준수)
    /// 이 클래스는 향후 참고용으로만 보관됩니다.
    /// </summary>
    [Obsolete("국가 정보 수집을 중단했습니다. 더 이상 사용하지 않습니다.")]
    public class GeoLocationService
    {
        private static readonly HttpClient _httpClient = new HttpClient();
        private static CountryInfo? _cachedCountryInfo;
        
        /// <summary>
        /// Get user's country information
        /// </summary>
        public static async Task<CountryInfo> GetCountryInfoAsync()
        {
            // Return cached result if available
            if (_cachedCountryInfo != null)
            {
                return _cachedCountryInfo;
            }
            
            try
            {
                // Using ip-api.com (free, no API key required, 45 requests/minute)
                string url = "http://ip-api.com/json/?fields=status,country,countryCode";
                
                HttpResponseMessage response = await _httpClient.GetAsync(url);
                
                if (response.IsSuccessStatusCode)
                {
                    string json = await response.Content.ReadAsStringAsync();
                    var data = JsonSerializer.Deserialize<IpApiResponse>(json);
                    
                    if (data != null && data.status == "success")
                    {
                        _cachedCountryInfo = new CountryInfo
                        {
                            Country = data.country ?? "Unknown",
                            CountryCode = data.countryCode ?? "XX"
                        };
                        
                        System.Diagnostics.Debug.WriteLine($"✓ Country detected: {_cachedCountryInfo.Country} ({_cachedCountryInfo.CountryCode})");
                        return _cachedCountryInfo;
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"✗ Failed to detect country: {ex.Message}");
            }
            
            // Fallback
            var fallback = new CountryInfo
            {
                Country = "Unknown",
                CountryCode = "XX"
            };
            
            _cachedCountryInfo = fallback;
            return fallback;
        }
        
        /// <summary>
        /// Response model for ip-api.com
        /// </summary>
        private class IpApiResponse
        {
            public string? status { get; set; }
            public string? country { get; set; }
            public string? countryCode { get; set; }
        }
    }
    
    /// <summary>
    /// Country information
    /// </summary>
    public class CountryInfo
    {
        public string Country { get; set; } = "Unknown";
        public string CountryCode { get; set; } = "XX";
    }
}

