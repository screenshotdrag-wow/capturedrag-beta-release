using System;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace ScreenshotDrag.Utils
{
    /// <summary>
    /// Service for interacting with Supabase backend
    /// Handles feedback submission and screenshot uploads
    /// Implements IDisposable for proper HttpClient cleanup
    /// </summary>
    public class SupabaseService : IDisposable
    {
        private readonly HttpClient _httpClient;
        private readonly string _supabaseUrl;
        private readonly string _supabaseKey;
        private bool _disposed = false;
        
        public SupabaseService()
        {
            _supabaseUrl = SupabaseConfig.GetSupabaseUrl();
            _supabaseKey = SupabaseConfig.GetSupabaseAnonKey();
            
            _httpClient = new HttpClient();
            _httpClient.DefaultRequestHeaders.Add("apikey", _supabaseKey);
            _httpClient.DefaultRequestHeaders.Add("Authorization", $"Bearer {_supabaseKey}");
            _httpClient.DefaultRequestHeaders.Add("Prefer", "return=minimal");
        }
        
        /// <summary>
        /// Submit feedback to Supabase
        /// </summary>
        public async Task<bool> SubmitFeedbackAsync(FeedbackData feedback)
        {
            try
            {
                if (!SupabaseConfig.IsConfigured())
                {
                    System.Diagnostics.Debug.WriteLine("⚠ Supabase not configured. Feedback not sent.");
                    return false;
                }
                
                string url = $"{_supabaseUrl}/rest/v1/feedbacks";
                
                var payload = new
                {
                    feedback_text = feedback.FeedbackText,
                    rating = feedback.Rating,
                    feedback_type = feedback.FeedbackType,
                    user_email = feedback.UserEmail,
                    user_name = feedback.UserName,
                    app_version = feedback.AppVersion,
                    os_version = feedback.OsVersion,
                    license_type = feedback.LicenseType,
                    screenshot_url = feedback.ScreenshotUrl,
                    country = feedback.Country,
                    country_code = feedback.CountryCode
                };
                
                string json = JsonSerializer.Serialize(payload);
                var content = new StringContent(json, Encoding.UTF8, "application/json");
                
                HttpResponseMessage response = await _httpClient.PostAsync(url, content);
                
                if (response.IsSuccessStatusCode)
                {
                    System.Diagnostics.Debug.WriteLine("✓ Feedback submitted successfully");
                    return true;
                }
                else
                {
                    string error = await response.Content.ReadAsStringAsync();
                    System.Diagnostics.Debug.WriteLine($"✗ Feedback submission failed: {response.StatusCode}");
                    System.Diagnostics.Debug.WriteLine($"  Error: {error}");
                    return false;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"✗ Exception submitting feedback: {ex.Message}");
                return false;
            }
        }
        
        /// <summary>
        /// Upload screenshot to Supabase Storage
        /// </summary>
        public async Task<string?> UploadScreenshotAsync(byte[] imageData, string fileName)
        {
            try
            {
                if (!SupabaseConfig.IsConfigured())
                {
                    return null;
                }
                
                string url = $"{_supabaseUrl}/storage/v1/object/feedback-screenshots/{fileName}";
                
                var content = new ByteArrayContent(imageData);
                content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/png");
                
                HttpResponseMessage response = await _httpClient.PostAsync(url, content);
                
                if (response.IsSuccessStatusCode)
                {
                    string publicUrl = $"{_supabaseUrl}/storage/v1/object/public/feedback-screenshots/{fileName}";
                    System.Diagnostics.Debug.WriteLine($"✓ Screenshot uploaded: {publicUrl}");
                    return publicUrl;
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine($"✗ Screenshot upload failed: {response.StatusCode}");
                    return null;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"✗ Exception uploading screenshot: {ex.Message}");
                return null;
            }
        }
        
        /// <summary>
        /// Disposes of the SupabaseService resources.
        /// Implements IDisposable pattern to ensure proper cleanup of HttpClient.
        /// </summary>
        public void Dispose()
        {
            if (!_disposed)
            {
                _httpClient?.Dispose();
                _disposed = true;
            }
        }
    }
    
    /// <summary>
    /// Feedback data model matching Supabase table structure
    /// </summary>
    public class FeedbackData
    {
        public string FeedbackText { get; set; } = "";
        public int Rating { get; set; } = 0;
        public string FeedbackType { get; set; } = "general"; // bug, feature, improvement, general
        public string? UserEmail { get; set; }
        public string? UserName { get; set; }
        public string AppVersion { get; set; } = "1.4.1";
        public string OsVersion { get; set; } = "";
        public string LicenseType { get; set; } = "Free"; // Free, Pro
        public string? ScreenshotUrl { get; set; }
        public string? Country { get; set; }
        public string? CountryCode { get; set; }
    }
}

