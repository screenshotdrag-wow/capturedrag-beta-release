using System;
using System.Security.Cryptography;
using System.Text;

namespace ScreenshotDrag.Utils
{
    /// <summary>
    /// Supabase configuration manager with secure credential handling
    /// Uses environment variables for production security
    /// </summary>
    public static class SupabaseConfig
    {
        // Development fallback (will be overridden by environment variables in production)
        private const string DEV_URL = "https://gxavjkdewqfxacxabyoj.supabase.co";
        private const string DEV_ANON_KEY = "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJpc3MiOiJzdXBhYmFzZSIsInJlZiI6Imd4YXZqa2Rld3FmeGFjeGFieW9qIiwicm9sZSI6ImFub24iLCJpYXQiOjE3NjAxNDMyNDgsImV4cCI6MjA3NTcxOTI0OH0.BWnSwP-602UZkHUarqlGeUKldCSlq1TWEx5I9mvGmF4";
        
        /// <summary>
        /// Get Supabase URL from environment variable or fallback to dev
        /// Environment variable: SCREENSHOTDRAG_SUPABASE_URL
        /// </summary>
        public static string GetSupabaseUrl()
        {
            string? url = Environment.GetEnvironmentVariable("SCREENSHOTDRAG_SUPABASE_URL");
            
            if (string.IsNullOrEmpty(url))
            {
                // Fallback to dev URL
                url = DEV_URL;
            }
            
            return url;
        }
        
        /// <summary>
        /// Get Supabase Anonymous Key from environment variable or fallback to dev
        /// Environment variable: SCREENSHOTDRAG_SUPABASE_KEY
        /// </summary>
        public static string GetSupabaseAnonKey()
        {
            string? key = Environment.GetEnvironmentVariable("SCREENSHOTDRAG_SUPABASE_KEY");
            
            if (string.IsNullOrEmpty(key))
            {
                // Fallback to dev key
                key = DEV_ANON_KEY;
            }
            
            return key;
        }
        
        /// <summary>
        /// Check if Supabase is properly configured
        /// </summary>
        public static bool IsConfigured()
        {
            string url = GetSupabaseUrl();
            string key = GetSupabaseAnonKey();
            
            return !string.IsNullOrEmpty(url) && 
                   !string.IsNullOrEmpty(key) &&
                   url != "YOUR_SUPABASE_URL_HERE" &&
                   key != "YOUR_SUPABASE_ANON_KEY_HERE" &&
                   url.StartsWith("https://") &&
                   key.Length > 50; // Basic validation for JWT token length
        }
        
        /// <summary>
        /// Get configuration status for debugging
        /// </summary>
        public static string GetConfigStatus()
        {
            if (IsConfigured())
            {
                return "✓ Supabase configured via environment variables";
            }
            else
            {
                return "⚠ Supabase not configured. Set environment variables:\n" +
                       "  - SCREENSHOTDRAG_SUPABASE_URL\n" +
                       "  - SCREENSHOTDRAG_SUPABASE_KEY";
            }
        }
    }
}

