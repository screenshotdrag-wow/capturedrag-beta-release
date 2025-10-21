using System;

namespace ScreenshotDrag.Utils
{
    /// <summary>
    /// 크래시 위험도를 계산하고 안전 한도를 추천하는 클래스
    /// </summary>
    public static class CrashRiskCalculator
    {
        /// <summary>
        /// 위험도 분석 결과
        /// </summary>
        public struct RiskAnalysis
        {
            public int TotalRiskScore;      // 총 위험도 점수 (0-100)
            public int MemoryRisk;          // 메모리 위험도 (0-40)
            public int CPURisk;             // CPU 위험도 (0-30)
            public int DiskRisk;            // 디스크 위험도 (0-20)
            public int SystemRisk;          // 시스템 안정성 위험도 (0-10)
            public int RecommendedMaxCaptures; // 추천 최대 캡처 수
            public string RiskLevel;        // 위험도 레벨
            public string Recommendation;   // 권장사항
        }

        /// <summary>
        /// 캡처 수에 따른 위험도를 분석합니다
        /// </summary>
        public static RiskAnalysis AnalyzeCrashRisk(SystemInfoCollector.SystemInfo systemInfo, int captureCount)
        {
            var analysis = new RiskAnalysis();

            // 1. 메모리 위험도 계산 (40점 만점)
            analysis.MemoryRisk = CalculateMemoryRisk(systemInfo, captureCount);

            // 2. CPU 위험도 계산 (30점 만점)
            analysis.CPURisk = CalculateCPURisk(systemInfo, captureCount);

            // 3. 디스크 위험도 계산 (20점 만점)
            analysis.DiskRisk = CalculateDiskRisk(systemInfo, captureCount);

            // 4. 시스템 안정성 위험도 계산 (10점 만점)
            analysis.SystemRisk = CalculateSystemRisk(systemInfo, captureCount);

            // 5. 총 위험도 점수 계산
            analysis.TotalRiskScore = analysis.MemoryRisk + analysis.CPURisk + analysis.DiskRisk + analysis.SystemRisk;

            // 6. 위험도 레벨 및 추천사항 결정
            DetermineRiskLevel(ref analysis);

            // 7. 추천 최대 캡처 수 계산
            analysis.RecommendedMaxCaptures = CalculateRecommendedMaxCaptures(systemInfo, analysis.TotalRiskScore);

            System.Diagnostics.Debug.WriteLine($"🔍 Risk Analysis for {captureCount} captures:");
            System.Diagnostics.Debug.WriteLine($"  Total Risk: {analysis.TotalRiskScore}/100 ({analysis.RiskLevel})");
            System.Diagnostics.Debug.WriteLine($"  Memory: {analysis.MemoryRisk}/40, CPU: {analysis.CPURisk}/30, Disk: {analysis.DiskRisk}/20, System: {analysis.SystemRisk}/10");
            System.Diagnostics.Debug.WriteLine($"  Recommended Max: {analysis.RecommendedMaxCaptures} captures");

            return analysis;
        }

        /// <summary>
        /// 메모리 위험도를 계산합니다 (40점 만점)
        /// </summary>
        private static int CalculateMemoryRisk(SystemInfoCollector.SystemInfo systemInfo, int captureCount)
        {
            // 현재 해상도 기준 메모리 사용량 계산
            var screenWidth = (int)System.Windows.SystemParameters.VirtualScreenWidth;
            var screenHeight = (int)System.Windows.SystemParameters.VirtualScreenHeight;
            var totalPixels = screenWidth * screenHeight;
            var memoryPerCaptureMB = (totalPixels * 3.5 * 1.1) / (1024.0 * 1024.0); // PNG + 오버헤드
            var totalMemoryUsageMB = 80 + (captureCount * memoryPerCaptureMB); // 기본 80MB + 캡처당 메모리

            // 메모리 사용률 계산
            var memoryUsagePercent = (double)totalMemoryUsageMB / systemInfo.TotalRAM * 100;

            // 위험도 점수 계산
            if (memoryUsagePercent <= 20) return 0;      // 안전
            if (memoryUsagePercent <= 40) return 10;     // 낮음
            if (memoryUsagePercent <= 60) return 20;     // 보통
            if (memoryUsagePercent <= 80) return 30;     // 높음
            return 40; // 매우 높음 (크래시 위험)
        }

        /// <summary>
        /// CPU 위험도를 계산합니다 (30점 만점)
        /// </summary>
        private static int CalculateCPURisk(SystemInfoCollector.SystemInfo systemInfo, int captureCount)
        {
            // CPU 사용률 계산
            var baseCpuPercent = 3;
            var cpuPerCapturePercent = 0.2;
            var totalCpuPercent = baseCpuPercent + (captureCount * cpuPerCapturePercent);

            // 노트북의 경우 열 관리로 인한 추가 부하
            if (systemInfo.IsLaptop)
            {
                totalCpuPercent *= 1.5; // 노트북은 50% 추가 부하
            }

            // CPU 코어 수에 따른 조정
            if (systemInfo.CPUCores >= 8) totalCpuPercent *= 0.8; // 8코어 이상은 20% 감소
            else if (systemInfo.CPUCores <= 2) totalCpuPercent *= 1.5; // 2코어 이하는 50% 증가

            // 위험도 점수 계산
            if (totalCpuPercent <= 20) return 0;      // 안전
            if (totalCpuPercent <= 40) return 10;     // 낮음
            if (totalCpuPercent <= 60) return 20;     // 보통
            if (totalCpuPercent <= 80) return 25;     // 높음
            return 30; // 매우 높음 (크래시 위험)
        }

        /// <summary>
        /// 디스크 위험도를 계산합니다 (20점 만점)
        /// </summary>
        private static int CalculateDiskRisk(SystemInfoCollector.SystemInfo systemInfo, int captureCount)
        {
            // 현재 해상도 기준 저장공간 계산
            var screenWidth = (int)System.Windows.SystemParameters.VirtualScreenWidth;
            var screenHeight = (int)System.Windows.SystemParameters.VirtualScreenHeight;
            var totalPixels = screenWidth * screenHeight;
            var storagePerCaptureMB = (totalPixels * 3.5) / (1024.0 * 1024.0); // PNG 압축
            var totalStorageUsageGB = (captureCount * storagePerCaptureMB) / 1024.0;

            // 디스크 사용률 계산
            var diskUsagePercent = (double)totalStorageUsageGB / systemInfo.FreeDiskSpace * 100;

            // 위험도 점수 계산
            if (diskUsagePercent <= 5) return 0;       // 안전
            if (diskUsagePercent <= 15) return 5;      // 낮음
            if (diskUsagePercent <= 30) return 10;     // 보통
            if (diskUsagePercent <= 50) return 15;     // 높음
            return 20; // 매우 높음 (저장 불가)
        }

        /// <summary>
        /// 시스템 안정성 위험도를 계산합니다 (10점 만점)
        /// </summary>
        private static int CalculateSystemRisk(SystemInfoCollector.SystemInfo systemInfo, int captureCount)
        {
            int risk = 0;

            // 실행 중인 프로세스 수가 많으면 위험도 증가
            if (systemInfo.RunningProcesses > 100) risk += 3;
            else if (systemInfo.RunningProcesses > 50) risk += 1;

            // RAM이 부족하면 위험도 증가
            if (systemInfo.TotalRAM < 4096) risk += 4; // 4GB 미만
            else if (systemInfo.TotalRAM < 8192) risk += 2; // 8GB 미만

            // 노트북의 경우 추가 위험도
            if (systemInfo.IsLaptop) risk += 2;

            // 캡처 수가 많으면 위험도 증가
            if (captureCount > 300) risk += 1;

            return Math.Min(risk, 10); // 최대 10점
        }

        /// <summary>
        /// 위험도 레벨을 결정합니다
        /// </summary>
        private static void DetermineRiskLevel(ref RiskAnalysis analysis)
        {
            if (analysis.TotalRiskScore <= 20)
            {
                analysis.RiskLevel = "안전";
                analysis.Recommendation = "문제없이 사용 가능합니다.";
            }
            else if (analysis.TotalRiskScore <= 40)
            {
                analysis.RiskLevel = "낮음";
                analysis.Recommendation = "일반적인 사용에는 문제없습니다.";
            }
            else if (analysis.TotalRiskScore <= 60)
            {
                analysis.RiskLevel = "보통";
                analysis.Recommendation = "주의해서 사용하세요. 다른 앱을 종료하는 것을 권장합니다.";
            }
            else if (analysis.TotalRiskScore <= 80)
            {
                analysis.RiskLevel = "높음";
                analysis.Recommendation = "크래시 위험이 있습니다. 캡처 수를 줄이거나 시스템을 정리하세요.";
            }
            else
            {
                analysis.RiskLevel = "매우 높음";
                analysis.Recommendation = "즉시 캡처를 중단하고 시스템을 정리하세요. 크래시 위험이 매우 높습니다.";
            }
        }

        /// <summary>
        /// 추천 최대 캡처 수를 계산합니다
        /// </summary>
        private static int CalculateRecommendedMaxCaptures(SystemInfoCollector.SystemInfo systemInfo, int totalRiskScore)
        {
            // 기본 추천값 (위험도 기반) - 현실적인 수치로 조정
            int baseRecommendation = totalRiskScore switch
            {
                <= 20 => 200,  // 안전
                <= 40 => 150,  // 낮음
                <= 60 => 100,  // 보통
                <= 80 => 50,   // 높음
                _ => 20        // 매우 높음
            };

            // 시스템 사양에 따른 조정
            if (systemInfo.TotalRAM < 4096) baseRecommendation = Math.Min(baseRecommendation, 50); // 4GB 미만
            else if (systemInfo.TotalRAM < 8192) baseRecommendation = Math.Min(baseRecommendation, 100); // 8GB 미만

            if (systemInfo.CPUCores <= 2) baseRecommendation = Math.Min(baseRecommendation, 100); // 2코어 이하

            if (systemInfo.IsLaptop) baseRecommendation = Math.Min(baseRecommendation, 150); // 노트북

            if (systemInfo.FreeDiskSpace < 10) baseRecommendation = Math.Min(baseRecommendation, 50); // 10GB 미만

            return baseRecommendation;
        }
    }
}
