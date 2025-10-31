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
                    country_code = feedback.CountryCode,
                    display_info = feedback.DisplayInfo // 디스플레이 정보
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
        /// Upload screenshot or video to Supabase Storage
        /// Supports images (PNG, JPG, JPEG) and videos (MP4, MOV, WEBM)
        /// </summary>
        public async Task<string?> UploadScreenshotAsync(byte[] fileData, string fileName)
        {
            try
            {
                FileLogger.Log($"📤 Starting file upload: {fileName} ({fileData.Length} bytes)");
                
                if (!SupabaseConfig.IsConfigured())
                {
                    FileLogger.Log("⚠ Supabase not configured. File upload skipped.");
                    return null;
                }
                
                // Determine content type based on file extension
                string extension = System.IO.Path.GetExtension(fileName).ToLowerInvariant();
                string contentType = extension switch
                {
                    ".png" => "image/png",
                    ".jpg" => "image/jpeg",
                    ".jpeg" => "image/jpeg",
                    ".mp4" => "video/mp4",
                    ".mov" => "video/quicktime",
                    ".webm" => "video/webm",
                    _ => "application/octet-stream"
                };
                
                FileLogger.Log($"📦 Content-Type: {contentType}");
                
                // Use the correct Supabase Storage API endpoint
                string url = $"{_supabaseUrl}/storage/v1/object/feedback-screenshots/{fileName}";
                FileLogger.Log($"📡 Upload URL: {url}");
                
                var content = new ByteArrayContent(fileData);
                content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);
                
                var request = new HttpRequestMessage(HttpMethod.Post, url);
                request.Content = content;
                request.Headers.Add("Authorization", $"Bearer {_supabaseKey}");
                request.Headers.Add("apikey", _supabaseKey);
                request.Headers.Add("x-upsert", "true"); // Allow overwriting files with same name
                
                FileLogger.Log("🚀 Sending file upload request...");
                FileLogger.Log($"📦 Request headers: Authorization=Bearer {_supabaseKey?.Substring(0, Math.Min(20, _supabaseKey?.Length ?? 0))}..., apikey={_supabaseKey?.Substring(0, Math.Min(20, _supabaseKey?.Length ?? 0))}...");
                HttpResponseMessage response = await _httpClient.SendAsync(request);
                
                FileLogger.Log($"📡 Upload response status: {response.StatusCode}");
                
                if (response.IsSuccessStatusCode)
                {
                    string publicUrl = $"{_supabaseUrl}/storage/v1/object/public/feedback-screenshots/{fileName}";
                    FileLogger.Log($"✓ File uploaded successfully: {publicUrl}");
                    return publicUrl;
                }
                else
                {
                    string error = await response.Content.ReadAsStringAsync();
                    FileLogger.Log($"✗ File upload failed: {response.StatusCode}");
                    FileLogger.Log($"  Error details: {error}");
                    FileLogger.Log($"  Request URL: {url}");
                    FileLogger.Log($"  Content-Type: {contentType}");
                    FileLogger.Log($"  File size: {fileData.Length} bytes");
                    return null;
                }
            }
            catch (Exception ex)
            {
                FileLogger.Log($"✗ Exception uploading file: {ex.Message}");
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
        public string? DisplayInfo { get; set; } // 디스플레이 정보 (모니터 개수, 해상도, DPI 등)
    }
}

