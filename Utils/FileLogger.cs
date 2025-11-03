using System;
using System.IO;
using System.Text;

namespace ScreenshotDrag.Utils
{
    /// <summary>
    /// 파일 기반 로거 클래스
    /// 디버그 로그를 파일로 저장하여 메모장으로 확인할 수 있게 합니다.
    /// Release 빌드에서는 자동으로 최적화되어 제거됩니다.
    /// </summary>
    public static class FileLogger
    {
#if DEBUG
        private static readonly string LogFilePath;
        private static readonly object LockObject = new object();

        static FileLogger()
        {
            var appDataPath = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var appFolder = Path.Combine(appDataPath, "CaptureDrag");
            
            if (!Directory.Exists(appFolder))
            {
                Directory.CreateDirectory(appFolder);
            }
            
            LogFilePath = Path.Combine(appFolder, "app.log");
        }
#else
        // Release 빌드에서는 LogFilePath와 LockObject를 사용하지 않음
        static FileLogger() { }
#endif

        /// <summary>
        /// 로그 메시지를 파일에 기록합니다.
        /// Release 빌드에서는 자동으로 최적화되어 제거됩니다.
        /// </summary>
        /// <param name="message">로그 메시지</param>
        public static void Log(string message)
        {
#if DEBUG
            try
            {
                lock (LockObject)
                {
                    var timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
                    var logEntry = $"[{timestamp}] {message}{Environment.NewLine}";
                    
                    File.AppendAllText(LogFilePath, logEntry, Encoding.UTF8);
                    
                    // 동시에 콘솔에도 출력
                    System.Diagnostics.Debug.WriteLine(message);
                }
            }
            catch (Exception ex)
            {
                // 로그 기록 실패 시 콘솔에만 출력
                System.Diagnostics.Debug.WriteLine($"Log write failed: {ex.Message}");
                System.Diagnostics.Debug.WriteLine($"Original message: {message}");
            }
#else
            // Release 빌드에서는 아무 작업도 하지 않음 (최적화됨)
            System.Diagnostics.Debug.WriteLine(message);
#endif
        }

        /// <summary>
        /// 로그 파일을 메모장으로 엽니다.
        /// Release 빌드에서는 동작하지 않습니다.
        /// </summary>
        public static void OpenLogFile()
        {
#if DEBUG
            try
            {
                if (File.Exists(LogFilePath))
                {
                    System.Diagnostics.Process.Start("notepad.exe", LogFilePath);
                }
                else
                {
                    System.Diagnostics.Process.Start("notepad.exe");
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to open log file: {ex.Message}");
            }
#endif
        }

        /// <summary>
        /// 로그 파일을 삭제합니다.
        /// Release 빌드에서는 동작하지 않습니다.
        /// </summary>
        public static void ClearLogFile()
        {
#if DEBUG
            try
            {
                lock (LockObject)
                {
                    if (File.Exists(LogFilePath))
                    {
                        File.Delete(LogFilePath);
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to clear log file: {ex.Message}");
            }
#endif
        }

        /// <summary>
        /// 로그 파일 경로를 반환합니다.
        /// Release 빌드에서는 빈 문자열을 반환합니다.
        /// </summary>
        public static string GetLogFilePath()
        {
#if DEBUG
            return LogFilePath;
#else
            return string.Empty;
#endif
        }
    }
}

