using System;
using System.Linq;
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
                FileLogger.Log("🔍 Starting feedback submission...");
                
                if (!SupabaseConfig.IsConfigured())
                {
                    FileLogger.Log("⚠ Supabase not configured. Feedback not sent.");
                    FileLogger.Log($"  URL: {_supabaseUrl}");
                    FileLogger.Log($"  Key length: {_supabaseKey?.Length ?? 0}");
                    return false;
                }
                
                FileLogger.Log($"✓ Supabase configured - URL: {_supabaseUrl}");
                
                string url = $"{_supabaseUrl}/rest/v1/feedbacks";
                FileLogger.Log($"📡 Target URL: {url}");
                
                var payload = new
                {
                    feedback_text = feedback.FeedbackText,
                    // rating = null, // rating is now nullable in database - remove from payload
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
                FileLogger.Log($"📦 Payload size: {json.Length} characters");
                FileLogger.Log($"📦 Payload preview: {json.Substring(0, Math.Min(200, json.Length))}...");
                
                var content = new StringContent(json, Encoding.UTF8, "application/json");
                
                FileLogger.Log("🚀 Sending HTTP POST request...");
                HttpResponseMessage response = await _httpClient.PostAsync(url, content);
                
                FileLogger.Log($"📡 Response status: {response.StatusCode}");
                FileLogger.Log($"📡 Response headers: {response.Headers.Count()} headers received");
                
                if (response.IsSuccessStatusCode)
                {
                    FileLogger.Log("✓ Feedback submitted successfully");
                    return true;
                }
                else
                {
                    string error = await response.Content.ReadAsStringAsync();
                    FileLogger.Log($"✗ Feedback submission failed: {response.StatusCode}");
                    FileLogger.Log($"  Error details: {error}");
                    FileLogger.Log($"  Request URL: {url}");
                    FileLogger.Log($"  Request headers: apikey={_supabaseKey?.Substring(0, Math.Min(20, _supabaseKey?.Length ?? 0))}...");
                    return false;
                }
            }
            catch (Exception ex)
            {
                FileLogger.Log($"✗ Exception submitting feedback: {ex.Message}");
                FileLogger.Log($"  Stack trace: {ex.StackTrace}");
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
                FileLogger.Log($"📤 Starting screenshot upload: {fileName} ({imageData.Length} bytes)");
                
                if (!SupabaseConfig.IsConfigured())
                {
                    FileLogger.Log("⚠ Supabase not configured. Screenshot upload skipped.");
                    return null;
                }
                
                string url = $"{_supabaseUrl}/storage/v1/object/feedback-screenshots/{fileName}";
                FileLogger.Log($"📡 Upload URL: {url}");
                
                var content = new ByteArrayContent(imageData);
                content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/png");
                
                var request = new HttpRequestMessage(HttpMethod.Post, url);
                request.Content = content;
                request.Headers.Add("Authorization", $"Bearer {_supabaseKey}");
                
                FileLogger.Log("🚀 Sending screenshot upload request...");
                HttpResponseMessage response = await _httpClient.SendAsync(request);
                
                FileLogger.Log($"📡 Upload response status: {response.StatusCode}");
                
                if (response.IsSuccessStatusCode)
                {
                    string publicUrl = $"{_supabaseUrl}/storage/v1/object/public/feedback-screenshots/{fileName}";
                    FileLogger.Log($"✓ Screenshot uploaded successfully: {publicUrl}");
                    return publicUrl;
                }
                else
                {
                    string error = await response.Content.ReadAsStringAsync();
                    FileLogger.Log($"✗ Screenshot upload failed: {response.StatusCode}");
                    FileLogger.Log($"  Error details: {error}");
                    return null;
                }
            }
            catch (Exception ex)
            {
                FileLogger.Log($"✗ Exception uploading screenshot: {ex.Message}");
                FileLogger.Log($"  Stack trace: {ex.StackTrace}");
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

