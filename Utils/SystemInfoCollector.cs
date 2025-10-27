using System;
using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;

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

                System.Diagnostics.Debug.WriteLine($"🔍 System Info Collected:");
                System.Diagnostics.Debug.WriteLine($"  RAM: {info.TotalRAM}MB total, {info.AvailableRAM}MB available");
                System.Diagnostics.Debug.WriteLine($"  CPU: {info.CPUName} ({info.CPUCores} cores)");
                System.Diagnostics.Debug.WriteLine($"  Disk: {info.FreeDiskSpace}GB free / {info.TotalDiskSpace}GB total");
                System.Diagnostics.Debug.WriteLine($"  Laptop: {info.IsLaptop}, Processes: {info.RunningProcesses}");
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
    }
}
