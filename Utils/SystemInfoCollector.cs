using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using System.Linq;
using System.Text;

namespace ScreenshotDrag.Utils
{
    /// <summary>
    /// 시스템 정보를 수집하고 분석하는 클래스
    /// </summary>
    public static class SystemInfoCollector
    {
        [DllImport("kernel32.dll")]
        private static extern void GetSystemInfo(out SYSTEM_INFO lpSystemInfo);

        [StructLayout(LayoutKind.Sequential)]
        private struct SYSTEM_INFO
        {
            public ushort processorArchitecture;
            public ushort reserved;
            public uint pageSize;
            public IntPtr minimumApplicationAddress;
            public IntPtr maximumApplicationAddress;
            public IntPtr activeProcessorMask;
            public uint numberOfProcessors;
            public uint processorType;
            public uint allocationGranularity;
            public ushort processorLevel;
            public ushort processorRevision;
        }

        /// <summary>
        /// 시스템 정보 구조체
        /// </summary>
        public struct SystemInfo
        {
            public long TotalRAM;           // 총 RAM (MB)
            public long AvailableRAM;       // 사용 가능한 RAM (MB)
            public int CPUCores;           // CPU 코어 수
            public long TotalDiskSpace;     // 총 디스크 공간 (GB)
            public long FreeDiskSpace;      // 여유 디스크 공간 (GB)
            public bool IsLaptop;          // 노트북 여부
            public int RunningProcesses;    // 실행 중인 프로세스 수
            public string OSName;           // OS 이름
            public string OSVersion;        // OS 버전
            public string CPUName;          // CPU 이름
            public string DisplayInfo;      // 디스플레이 정보 (모니터 개수, 해상도, DPI 등)
        }

        /// <summary>
        /// 시스템 정보를 수집합니다
        /// </summary>
        public static SystemInfo CollectSystemInfo()
        {
            var info = new SystemInfo();

            try
            {
                // RAM 정보 수집
                CollectRAMInfo(ref info);

                // CPU 정보 수집
                CollectCPUInfo(ref info);

                // 디스크 정보 수집
                CollectDiskInfo(ref info);

                // 노트북 여부 확인
                info.IsLaptop = IsLaptop();

                // 실행 중인 프로세스 수
                info.RunningProcesses = Process.GetProcesses().Length;

                // OS 정보 수집
                CollectOSInfo(ref info);
                
                // 디스플레이 정보 수집
                CollectDisplayInfo(ref info);
                
                System.Diagnostics.Debug.WriteLine($"🔍 System Info Collected:");
                System.Diagnostics.Debug.WriteLine($"  RAM: {info.TotalRAM}MB total, {info.AvailableRAM}MB available");
                System.Diagnostics.Debug.WriteLine($"  CPU: {info.CPUName} ({info.CPUCores} cores)");
                System.Diagnostics.Debug.WriteLine($"  Disk: {info.FreeDiskSpace}GB free / {info.TotalDiskSpace}GB total");
                System.Diagnostics.Debug.WriteLine($"  Laptop: {info.IsLaptop}, Processes: {info.RunningProcesses}");
                System.Diagnostics.Debug.WriteLine($"  Display: {info.DisplayInfo}");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Error collecting system info: {ex.Message}");
            }

            return info;
        }

        /// <summary>
        /// OS 정보를 수집합니다
        /// </summary>
        private static void CollectOSInfo(ref SystemInfo info)
        {
            try
            {
                using (var searcher = new ManagementObjectSearcher("SELECT * FROM Win32_OperatingSystem"))
                {
                    foreach (ManagementObject obj in searcher.Get())
                    {
                        info.OSName = obj["Caption"]?.ToString() ?? "Unknown OS";
                        info.OSVersion = obj["Version"]?.ToString() ?? Environment.OSVersion.ToString();
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Error collecting OS info: {ex.Message}");
                info.OSName = "Windows";
                info.OSVersion = Environment.OSVersion.ToString();
            }
        }

        /// <summary>
        /// RAM 정보를 수집합니다
        /// </summary>
        private static void CollectRAMInfo(ref SystemInfo info)
        {
            try
            {
                using (var searcher = new ManagementObjectSearcher("SELECT * FROM Win32_ComputerSystem"))
                {
                    foreach (ManagementObject obj in searcher.Get())
                    {
                        info.TotalRAM = Convert.ToInt64(obj["TotalPhysicalMemory"]) / (1024 * 1024); // MB
                        break;
                    }
                }

                using (var searcher = new ManagementObjectSearcher("SELECT * FROM Win32_OperatingSystem"))
                {
                    foreach (ManagementObject obj in searcher.Get())
                    {
                        info.AvailableRAM = Convert.ToInt64(obj["FreePhysicalMemory"]) / 1024; // MB
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Error collecting RAM info: {ex.Message}");
                // Fallback values
                info.TotalRAM = 8192; // 8GB default
                info.AvailableRAM = 4096; // 4GB default
            }
        }

        /// <summary>
        /// CPU 정보를 수집합니다
        /// </summary>
        private static void CollectCPUInfo(ref SystemInfo info)
        {
            try
            {
                GetSystemInfo(out SYSTEM_INFO sysInfo);
                info.CPUCores = (int)sysInfo.numberOfProcessors;

                using (var searcher = new ManagementObjectSearcher("SELECT * FROM Win32_Processor"))
                {
                    foreach (ManagementObject obj in searcher.Get())
                    {
                        info.CPUName = obj["Name"]?.ToString() ?? "Unknown CPU";
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Error collecting CPU info: {ex.Message}");
                info.CPUCores = Environment.ProcessorCount;
                info.CPUName = "Unknown CPU";
            }
        }

        /// <summary>
        /// 디스크 정보를 수집합니다
        /// </summary>
        private static void CollectDiskInfo(ref SystemInfo info)
        {
            try
            {
                var drives = System.IO.DriveInfo.GetDrives();
                long totalSpace = 0;
                long freeSpace = 0;

                foreach (var drive in drives)
                {
                    if (drive.IsReady && drive.DriveType == System.IO.DriveType.Fixed)
                    {
                        totalSpace += drive.TotalSize;
                        freeSpace += drive.AvailableFreeSpace;
                    }
                }

                info.TotalDiskSpace = totalSpace / (1024 * 1024 * 1024); // GB
                info.FreeDiskSpace = freeSpace / (1024 * 1024 * 1024); // GB
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Error collecting disk info: {ex.Message}");
                info.TotalDiskSpace = 500; // 500GB default
                info.FreeDiskSpace = 100; // 100GB default
            }
        }

        /// <summary>
        /// 노트북 여부를 확인합니다
        /// </summary>
        private static bool IsLaptop()
        {
            try
            {
                using (var searcher = new ManagementObjectSearcher("SELECT * FROM Win32_SystemEnclosure"))
                {
                    foreach (ManagementObject obj in searcher.Get())
                    {
                        var chassisTypes = obj["ChassisTypes"] as ushort[];
                        if (chassisTypes != null)
                        {
                            foreach (var type in chassisTypes)
                            {
                                // 노트북 관련 Chassis Type들
                                if (type == 8 || type == 9 || type == 10 || type == 11 || type == 12 || type == 14)
                                {
                                    return true;
                                }
                            }
                        }
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Error detecting laptop: {ex.Message}");
            }

            return false; // 기본값: 데스크톱
        }

        /// <summary>
        /// 디스플레이 정보를 수집합니다 (모니터 개수, 해상도, DPI, 색상 깊이, 새로고침 주파수, 모니터 이름 등)
        /// </summary>
        private static void CollectDisplayInfo(ref SystemInfo info)
        {
            try
            {
                var displayInfo = new StringBuilder();
                
                // System.Windows.Forms.Screen을 사용하여 모든 모니터 정보 수집
                try
                {
                    var screens = System.Windows.Forms.Screen.AllScreens;
                    int monitorCount = screens.Length;
                    displayInfo.Append($"Monitors: {monitorCount}");
                    
                    // WMI를 사용하여 모니터 상세 정보 수집
                    var monitorDetails = CollectMonitorDetails();
                    
                    // 각 모니터의 상세 정보 수집
                    for (int i = 0; i < screens.Length; i++)
                    {
                        var screen = screens[i];
                        bool isPrimary = screen.Primary;
                        
                        // 화면 해상도
                        int width = screen.Bounds.Width;
                        int height = screen.Bounds.Height;
                        int workingWidth = screen.WorkingArea.Width;
                        int workingHeight = screen.WorkingArea.Height;
                        
                        // 물리적 해상도 (실제 해상도) - WMI에서 가져오기
                        int physicalWidth = width;
                        int physicalHeight = height;
                        int refreshRate = 60; // 기본값
                        int bitsPerPixel = 32; // 기본값
                        string monitorName = "";
                        string monitorSerial = "";
                        
                        // 해당 모니터의 상세 정보 찾기 (위치와 크기로 매칭 시도)
                        if (monitorDetails.Count > i)
                        {
                            var detail = monitorDetails[i];
                            physicalWidth = detail.PhysicalWidth;
                            physicalHeight = detail.PhysicalHeight;
                            refreshRate = detail.RefreshRate;
                            bitsPerPixel = detail.BitsPerPixel;
                            monitorName = detail.Name;
                            monitorSerial = detail.SerialNumber;
                        }
                        
                        // DPI 정보 수집 (각 모니터별로)
                        double dpiX = 96.0; // 기본 DPI
                        double dpiY = 96.0;
                        double scaleX = 1.0;
                        double scaleY = 1.0;
                        
                        try
                        {
                            IntPtr hdc = GetDC(IntPtr.Zero);
                            if (hdc != IntPtr.Zero)
                            {
                                dpiX = GetDeviceCaps(hdc, 88); // LOGPIXELSX
                                dpiY = GetDeviceCaps(hdc, 90); // LOGPIXELSY
                                ReleaseDC(IntPtr.Zero, hdc);
                                
                                // DPI 스케일링 계산 (96 DPI 기준)
                                scaleX = dpiX / 96.0;
                                scaleY = dpiY / 96.0;
                            }
                        }
                        catch
                        {
                            // DPI 정보 수집 실패 시 기본값 사용
                        }
                        
                        // 모니터 정보 포맷팅
                        displayInfo.Append(" | ");
                        displayInfo.Append($"M{i + 1}");
                        if (isPrimary) displayInfo.Append("(Primary)");
                        
                        // 모니터 이름
                        if (!string.IsNullOrEmpty(monitorName))
                        {
                            displayInfo.Append($": {monitorName}");
                        }
                        
                        // 해상도 정보
                        displayInfo.Append($" [{width}x{height}");
                        if (physicalWidth != width || physicalHeight != height)
                        {
                            displayInfo.Append($" (Physical: {physicalWidth}x{physicalHeight})");
                        }
                        displayInfo.Append("]");
                        
                        // WorkingArea 정보
                        if (workingWidth != width || workingHeight != height)
                        {
                            displayInfo.Append($" WorkArea: {workingWidth}x{workingHeight}");
                        }
                        
                        // DPI 및 스케일링
                        displayInfo.Append($" DPI: {dpiX:F0}x{dpiY:F0}");
                        if (scaleX != 1.0 || scaleY != 1.0)
                        {
                            displayInfo.Append($" Scale: {scaleX:F2}x");
                        }
                        
                        // 색상 깊이
                        displayInfo.Append($" {bitsPerPixel}bit");
                        
                        // 새로고침 주파수
                        if (refreshRate > 0)
                        {
                            displayInfo.Append($" {refreshRate}Hz");
                        }
                        
                        // 모니터 위치 정보
                        displayInfo.Append($" Pos: ({screen.Bounds.X},{screen.Bounds.Y})");
                        
                        // 시리얼 번호 (있는 경우)
                        if (!string.IsNullOrEmpty(monitorSerial))
                        {
                            displayInfo.Append($" S/N: {monitorSerial.Substring(0, Math.Min(8, monitorSerial.Length))}");
                        }
                    }
                    
                    // GPU/디스플레이 어댑터 정보 추가
                    try
                    {
                        string gpuInfo = CollectGPUInfo();
                        if (!string.IsNullOrEmpty(gpuInfo))
                        {
                            displayInfo.Append($" | GPU: {gpuInfo}");
                        }
                    }
                    catch
                    {
                        // GPU 정보 수집 실패는 무시
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"⚠️ Error collecting display info: {ex.Message}");
                    displayInfo.Append(" | Error collecting display info");
                }
                
                info.DisplayInfo = displayInfo.ToString();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Error collecting display info: {ex.Message}");
                info.DisplayInfo = "Unknown display configuration";
            }
        }
        
        /// <summary>
        /// 모니터 상세 정보 구조체
        /// </summary>
        private struct MonitorDetail
        {
            public int PhysicalWidth;
            public int PhysicalHeight;
            public int RefreshRate;
            public int BitsPerPixel;
            public string Name;
            public string SerialNumber;
        }
        
        /// <summary>
        /// WMI를 사용하여 모니터 상세 정보를 수집합니다
        /// </summary>
        private static List<MonitorDetail> CollectMonitorDetails()
        {
            var details = new List<MonitorDetail>();
            
            try
            {
                // Win32_DesktopMonitor를 사용하여 모니터 정보 수집
                using (var searcher = new ManagementObjectSearcher("SELECT * FROM Win32_DesktopMonitor"))
                {
                    foreach (ManagementObject obj in searcher.Get())
                    {
                        var detail = new MonitorDetail
                        {
                            PhysicalWidth = Convert.ToInt32(obj["ScreenWidth"] ?? 0),
                            PhysicalHeight = Convert.ToInt32(obj["ScreenHeight"] ?? 0),
                            RefreshRate = Convert.ToInt32(obj["PixelsPerXLogicalInch"] ?? 60), // 새로고침 주파수는 다른 방법 필요
                            BitsPerPixel = Convert.ToInt32(obj["BitsPerPel"] ?? 32),
                            Name = obj["Name"]?.ToString() ?? "",
                            SerialNumber = obj["SerialNumberID"]?.ToString() ?? obj["PNPDeviceID"]?.ToString() ?? ""
                        };
                        details.Add(detail);
                    }
                }
                
                // Win32_VideoController를 사용하여 새로고침 주파수 정보 수집
                try
                {
                    using (var searcher = new ManagementObjectSearcher("SELECT * FROM Win32_VideoController WHERE Availability = 3"))
                    {
                        int index = 0;
                        foreach (ManagementObject obj in searcher.Get())
                        {
                            if (index < details.Count)
                            {
                                var refreshRate = obj["CurrentRefreshRate"];
                                if (refreshRate != null && Convert.ToInt32(refreshRate) > 0)
                                {
                                    var detail = details[index];
                                    detail.RefreshRate = Convert.ToInt32(refreshRate);
                                    details[index] = detail;
                                }
                            }
                            index++;
                        }
                    }
                }
                catch
                {
                    // 새로고침 주파수 정보 수집 실패는 무시
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Error collecting monitor details: {ex.Message}");
            }
            
            return details;
        }
        
        /// <summary>
        /// GPU/디스플레이 어댑터 정보를 수집합니다
        /// </summary>
        private static string CollectGPUInfo()
        {
            try
            {
                var gpuInfo = new StringBuilder();
                
                using (var searcher = new ManagementObjectSearcher("SELECT * FROM Win32_VideoController WHERE Availability = 3"))
                {
                    bool first = true;
                    foreach (ManagementObject obj in searcher.Get())
                    {
                        if (!first) gpuInfo.Append(", ");
                        
                        string name = obj["Name"]?.ToString() ?? "Unknown";
                        string adapterRAM = "Unknown";
                        string driverVersion = obj["DriverVersion"]?.ToString() ?? "";
                        
                        // 메모리 크기 (MB)
                        if (obj["AdapterRAM"] != null)
                        {
                            long ramBytes = Convert.ToInt64(obj["AdapterRAM"]);
                            if (ramBytes > 0 && ramBytes < long.MaxValue)
                            {
                                adapterRAM = $"{ramBytes / (1024 * 1024)}MB";
                            }
                        }
                        
                        gpuInfo.Append($"{name}");
                        if (adapterRAM != "Unknown")
                        {
                            gpuInfo.Append($" ({adapterRAM})");
                        }
                        if (!string.IsNullOrEmpty(driverVersion))
                        {
                            gpuInfo.Append($" v{driverVersion}");
                        }
                        
                        first = false;
                    }
                }
                
                return gpuInfo.ToString();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"⚠️ Error collecting GPU info: {ex.Message}");
                return "";
            }
        }
        
        // Windows API for DPI information
        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hWnd);
        
        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        
        [DllImport("gdi32.dll")]
        private static extern int GetDeviceCaps(IntPtr hdc, int nIndex);
    }
}
