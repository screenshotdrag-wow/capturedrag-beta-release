using System;
using System.IO;
using System.Text;

namespace ScreenshotDrag.Utils
{
    /// <summary>
    /// 파일 기반 로거 클래스
    /// 디버그 로그를 파일로 저장하여 메모장으로 확인할 수 있게 합니다.
    /// </summary>
    public static class FileLogger
    {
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
            
            LogFilePath = Path.Combine(appFolder, "debug_log.txt");
        }

        /// <summary>
        /// 로그 메시지를 파일에 기록합니다.
        /// </summary>
        /// <param name="message">로그 메시지</param>
        public static void Log(string message)
        {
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
        }

        /// <summary>
        /// 로그 파일을 메모장으로 엽니다.
        /// </summary>
        public static void OpenLogFile()
        {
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
        }

        /// <summary>
        /// 로그 파일을 삭제합니다.
        /// </summary>
        public static void ClearLogFile()
        {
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
        }

        /// <summary>
        /// 로그 파일 경로를 반환합니다.
        /// </summary>
        public static string GetLogFilePath()
        {
            return LogFilePath;
        }
    }
}

