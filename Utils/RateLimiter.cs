using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ScreenshotDrag.Utils
{
    /// <summary>
    /// Rate Limiting 유틸리티 클래스
    /// 사용자의 피드백 전송 빈도를 제한하여 스팸을 방지합니다.
    /// </summary>
    public static class RateLimiter
    {
        private const int MAX_FEEDBACKS_PER_DAY = 30;  // 하루 30개 (충분히 넉넉한 제한)
        private const string RATE_LIMIT_FILE = "feedback_rate_limit.json";
        
        // 개발/테스트 중에는 제한을 비활성화할 수 있습니다
        private const bool DISABLE_RATE_LIMITING = false; // true로 설정하면 제한 비활성화

        /// <summary>
        /// 피드백 전송이 허용되는지 확인합니다.
        /// </summary>
        /// <returns>전송 허용 여부와 제한 사유</returns>
        public static (bool IsAllowed, string Reason) CanSendFeedback()
        {
            try
            {
                // 개발/테스트 중에는 제한 비활성화
                if (DISABLE_RATE_LIMITING)
                {
                    return (true, "Rate limiting disabled for development");
                }
                
                var rateLimitData = LoadRateLimitData();
                var now = DateTime.Now;

                // 일별 제한 확인만 (시간당 제한 제거)
                var todayFeedbacks = rateLimitData
                    .Where(f => f.Timestamp.Date == now.Date)
                    .ToList();

                if (todayFeedbacks.Count >= MAX_FEEDBACKS_PER_DAY)
                {
                    return (false, $"Daily limit reached ({MAX_FEEDBACKS_PER_DAY} feedbacks per day). Try again tomorrow.");
                }

                return (true, "Feedback allowed");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Rate limit check failed: {ex.Message}");
                return (true, "Rate limit check failed, allowing feedback"); // 오류 시 허용
            }
        }

        /// <summary>
        /// 피드백 전송을 기록합니다.
        /// </summary>
        public static void RecordFeedbackSent()
        {
            try
            {
                var rateLimitData = LoadRateLimitData();
                rateLimitData.Add(new FeedbackRecord
                {
                    Timestamp = DateTime.Now,
                    Id = Guid.NewGuid().ToString()
                });

                // 오래된 기록 정리 (7일 이상)
                var cutoffDate = DateTime.Now.AddDays(-7);
                rateLimitData.RemoveAll(f => f.Timestamp < cutoffDate);

                SaveRateLimitData(rateLimitData);
                System.Diagnostics.Debug.WriteLine($"📝 Feedback sent recorded. Total today: {GetTodayFeedbackCount()}");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to record feedback: {ex.Message}");
            }
        }

        /// <summary>
        /// 오늘 전송된 피드백 개수를 반환합니다.
        /// </summary>
        public static int GetTodayFeedbackCount()
        {
            try
            {
                var rateLimitData = LoadRateLimitData();
                var today = DateTime.Now.Date;
                return rateLimitData.Count(f => f.Timestamp.Date == today);
            }
            catch
            {
                return 0;
            }
        }

        /// <summary>
        /// Rate limit 데이터를 로드합니다.
        /// </summary>
        private static List<FeedbackRecord> LoadRateLimitData()
        {
            try
            {
                var filePath = GetRateLimitFilePath();
                if (!File.Exists(filePath))
                {
                    return new List<FeedbackRecord>();
                }

                var json = File.ReadAllText(filePath);
                return System.Text.Json.JsonSerializer.Deserialize<List<FeedbackRecord>>(json) ?? new List<FeedbackRecord>();
            }
            catch
            {
                return new List<FeedbackRecord>();
            }
        }

        /// <summary>
        /// Rate limit 데이터를 저장합니다.
        /// </summary>
        private static void SaveRateLimitData(List<FeedbackRecord> data)
        {
            try
            {
                var filePath = GetRateLimitFilePath();
                var directory = Path.GetDirectoryName(filePath);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                var json = System.Text.Json.JsonSerializer.Serialize(data, new System.Text.Json.JsonSerializerOptions
                {
                    WriteIndented = true
                });
                File.WriteAllText(filePath, json);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to save rate limit data: {ex.Message}");
            }
        }

        /// <summary>
        /// Rate limit 파일 경로를 반환합니다.
        /// </summary>
        private static string GetRateLimitFilePath()
        {
            var appDataPath = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var appFolder = Path.Combine(appDataPath, "CaptureDrag");
            return Path.Combine(appFolder, RATE_LIMIT_FILE);
        }

        /// <summary>
        /// 피드백 제한 기록을 초기화합니다. (개발/테스트용)
        /// </summary>
        public static void ClearRateLimitHistory()
        {
            try
            {
                var emptyData = new List<FeedbackRecord>();
                SaveRateLimitData(emptyData);
                System.Diagnostics.Debug.WriteLine("🧹 Rate limit history cleared");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Error clearing rate limit history: {ex.Message}");
            }
        }

        /// <summary>
        /// 피드백 기록 데이터 모델
        /// </summary>
        private class FeedbackRecord
        {
            public string Id { get; set; } = string.Empty;
            public DateTime Timestamp { get; set; }
        }
    }
}
