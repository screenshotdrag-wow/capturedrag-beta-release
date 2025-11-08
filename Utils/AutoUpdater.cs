using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;

namespace ScreenshotDrag.Utils
{
    /// <summary>
    /// 베타 테스트용 자동 업데이트 시스템
    /// 지정된 폴더에서 새 버전 파일을 감지하고 자동으로 업데이트합니다.
    /// </summary>
    public static class AutoUpdater
    {
        private const string UPDATE_CHECK_REGISTRY_KEY = @"Software\ScreenshotDrag\Settings";
        private const string UPDATE_CHECK_VALUE = "AutoUpdateCheck";
        private const string UPDATE_FOLDER_VALUE = "UpdateFolder";
        private const string LAST_UPDATE_CHECK_VALUE = "LastUpdateCheck";
        
        // 기본 업데이트 폴더 (사용자 Downloads 폴더)
        private static string DefaultUpdateFolder => 
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "ScreenshotDrag-Updates");
        
        /// <summary>
        /// 자동 업데이트가 활성화되어 있는지 확인
        /// </summary>
        public static bool IsAutoUpdateEnabled()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(UPDATE_CHECK_REGISTRY_KEY))
                {
                    if (key != null)
                    {
                        var value = key.GetValue(UPDATE_CHECK_VALUE);
                        if (value is int intValue)
                            return intValue != 0;
                        if (value is bool boolValue)
                            return boolValue;
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to check auto update setting: {ex.Message}");
            }
            
            // 기본값: 활성화
            return true;
        }
        
        /// <summary>
        /// 업데이트 폴더 경로 가져오기
        /// </summary>
        public static string GetUpdateFolder()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(UPDATE_CHECK_REGISTRY_KEY))
                {
                    if (key != null)
                    {
                        var folder = key.GetValue(UPDATE_FOLDER_VALUE) as string;
                        if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder))
                            return folder;
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to get update folder: {ex.Message}");
            }
            
            // 기본 폴더 생성 및 반환
            try
            {
                if (!Directory.Exists(DefaultUpdateFolder))
                    Directory.CreateDirectory(DefaultUpdateFolder);
                return DefaultUpdateFolder;
            }
            catch
            {
                return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            }
        }
        
        /// <summary>
        /// 앱 시작 시 업데이트 확인 및 적용
        /// </summary>
        public static async Task CheckAndApplyUpdateAsync()
        {
            if (!IsAutoUpdateEnabled())
            {
                System.Diagnostics.Debug.WriteLine("🔕 Auto update is disabled, skipping check");
                return;
            }
            
            try
            {
                var updateFolder = GetUpdateFolder();
                System.Diagnostics.Debug.WriteLine($"🔍 Checking for updates in: {updateFolder}");
                
                // 업데이트 폴더에서 실행 파일 찾기
                var updateFiles = Directory.GetFiles(updateFolder, "CaptureDrag.exe", SearchOption.TopDirectoryOnly);
                
                if (updateFiles.Length == 0)
                {
                    System.Diagnostics.Debug.WriteLine("✅ No update files found");
                    return;
                }
                
                var updateFile = updateFiles[0]; // 첫 번째 파일 사용
                var currentVersion = GetCurrentVersion();
                var updateVersion = GetFileVersion(updateFile);
                
                System.Diagnostics.Debug.WriteLine($"📦 Current version: {currentVersion}, Update version: {updateVersion}");
                
                if (IsNewerVersion(updateVersion, currentVersion))
                {
                    System.Diagnostics.Debug.WriteLine($"🆕 New version detected! Updating...");
                    
                    // UI 스레드에서 확인 다이얼로그 표시
                    await Application.Current.Dispatcher.InvokeAsync(async () =>
                    {
                        var result = MessageBox.Show(
                            $"새 버전이 발견되었습니다!\n\n" +
                            $"현재 버전: {currentVersion}\n" +
                            $"새 버전: {updateVersion}\n\n" +
                            $"업데이트를 적용하시겠습니까?\n" +
                            $"(앱이 재시작됩니다)",
                            "자동 업데이트",
                            MessageBoxButton.YesNo,
                            MessageBoxImage.Question);
                        
                        if (result == MessageBoxResult.Yes)
                        {
                            await ApplyUpdateAsync(updateFile);
                        }
                    });
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine($"✅ Current version is up to date");
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ Failed to check for updates: {ex.Message}");
                FileLogger.Log($"❌ Auto update check failed: {ex.Message}");
            }
        }
        
        /// <summary>
        /// 업데이트 적용
        /// </summary>
        private static async Task ApplyUpdateAsync(string updateFile)
        {
            await Task.Yield();
            try
            {
                var currentExe = Assembly.GetExecutingAssembly().Location;
                var appDir = Path.GetDirectoryName(currentExe);
                
                if (string.IsNullOrEmpty(appDir))
                {
                    MessageBox.Show("업데이트 경로를 찾을 수 없습니다.", "업데이트 오류", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }
                
                System.Diagnostics.Debug.WriteLine($"🔄 Starting update process...");
                System.Diagnostics.Debug.WriteLine($"   Current: {currentExe}");
                System.Diagnostics.Debug.WriteLine($"   Update: {updateFile}");
                System.Diagnostics.Debug.WriteLine($"   App Dir: {appDir}");
                
                // 업데이트 스크립트 생성 (PowerShell)
                var updateScript = Path.Combine(Path.GetTempPath(), $"ScreenshotDrag_Update_{Guid.NewGuid()}.ps1");
                var scriptContent = $@"
# ScreenshotDrag 자동 업데이트 스크립트
Start-Sleep -Seconds 2

# 기존 프로세스 종료 대기
$processName = 'CaptureDrag'
$processes = Get-Process -Name $processName -ErrorAction SilentlyContinue
if ($processes) {{
    Write-Host 'Waiting for processes to close...'
    $processes | ForEach-Object {{ $_.WaitForExit(5000) }}
    $processes | Where-Object {{ !$_.HasExited }} | Stop-Process -Force -ErrorAction SilentlyContinue
}}

# 업데이트 파일 복사
$source = '{updateFile}'
$target = '{currentExe}'
$targetDir = '{appDir}'

Write-Host 'Copying update files...'
Copy-Item -Path $source -Destination $target -Force -ErrorAction Stop

# 동일 폴더의 다른 파일들도 복사 (Self-Contained 빌드)
$updateDir = Split-Path -Parent $source
Get-ChildItem -Path $updateDir -File | ForEach-Object {{
    $destFile = Join-Path $targetDir $_.Name
    if ($_.Name -ne 'CaptureDrag.exe' -or (Test-Path $destFile)) {{
        Copy-Item -Path $_.FullName -Destination $destFile -Force -ErrorAction SilentlyContinue
    }}
}}

Write-Host 'Update completed!'

# 앱 재시작
Start-Sleep -Seconds 1
Start-Process -FilePath $target

# 업데이트 파일 삭제 (선택사항)
Remove-Item -Path $source -Force -ErrorAction SilentlyContinue
Remove-Item -Path '{updateScript}' -Force -ErrorAction SilentlyContinue
";
                
                File.WriteAllText(updateScript, scriptContent);
                FileLogger.Log($"📝 Update script created: {updateScript}");
                
                // PowerShell로 업데이트 스크립트 실행
                var psi = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = $"-ExecutionPolicy Bypass -File \"{updateScript}\"",
                    UseShellExecute = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    CreateNoWindow = true
                };
                
                Process.Start(psi);
                
                // 앱 종료 (업데이트 스크립트가 재시작함)
                Application.Current.Shutdown();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"❌ Failed to apply update: {ex.Message}");
                FileLogger.Log($"❌ Update failed: {ex.Message}");
                MessageBox.Show(
                    $"업데이트 중 오류가 발생했습니다:\n\n{ex.Message}",
                    "업데이트 오류",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }
        
        /// <summary>
        /// 현재 버전 가져오기
        /// </summary>
        private static string GetCurrentVersion()
        {
            try
            {
                var assembly = Assembly.GetExecutingAssembly();
                var version = assembly.GetName().Version;
                if (version != null)
                    return $"beta {version.Major}.{version.Minor}";
            }
            catch { }
            return "unknown";
        }
        
        /// <summary>
        /// 파일 버전 가져오기
        /// </summary>
        private static string GetFileVersion(string filePath)
        {
            try
            {
                if (File.Exists(filePath))
                {
                    var versionInfo = FileVersionInfo.GetVersionInfo(filePath);
                    if (versionInfo != null && !string.IsNullOrEmpty(versionInfo.FileVersion))
                    {
                        // 버전 형식: "1.0.0.0" -> "beta 1.0"
                        var parts = versionInfo.FileVersion.Split('.');
                        if (parts.Length >= 2)
                            return $"beta {parts[0]}.{parts[1]}";
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to get file version: {ex.Message}");
            }
            return "unknown";
        }
        
        /// <summary>
        /// 새 버전인지 확인
        /// </summary>
        private static bool IsNewerVersion(string newVersion, string currentVersion)
        {
            try
            {
                // "beta 1.0" 형식 파싱
                var currentParts = currentVersion.Replace("beta ", "").Split('.');
                var newParts = newVersion.Replace("beta ", "").Split('.');
                
                if (currentParts.Length >= 2 && newParts.Length >= 2)
                {
                    var currentMajor = int.Parse(currentParts[0]);
                    var currentMinor = int.Parse(currentParts[1]);
                    var newMajor = int.Parse(newParts[0]);
                    var newMinor = int.Parse(newParts[1]);
                    
                    if (newMajor > currentMajor)
                        return true;
                    if (newMajor == currentMajor && newMinor > currentMinor)
                        return true;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Failed to compare versions: {ex.Message}");
            }
            
            return false;
        }
    }
}

