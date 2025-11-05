# 간단한 키 생성 테스트
Add-Type -TypeDefinition @"
using System;
using System.Linq;

public class KeyGen
{
    private static string CalculateChecksum(string input)
    {
        var parts = input.Split('-');
        if (parts.Length < 3)
            return "0000";

        var data = parts[0] + parts[1] + parts[2];
        int sum = 0;
        foreach (char c in data)
        {
            sum += c;
        }

        return (sum % 10000).ToString("D4");
    }
    
    public static string GenerateTrialKey()
    {
        var random = new Random((int)DateTime.Now.Ticks);
        var chars = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
        
        string part2 = new string(Enumerable.Range(0, 4)
            .Select(_ => chars[random.Next(chars.Length)])
            .ToArray());
        
        string part3 = new string(Enumerable.Range(0, 4)
            .Select(_ => chars[random.Next(chars.Length)])
            .ToArray());
        
        string licenseKeyWithoutChecksum = "TRIAL-" + part2 + "-" + part3;
        string checksum = CalculateChecksum(licenseKeyWithoutChecksum);
        
        return "TRIAL-" + part2 + "-" + part3 + "-" + checksum;
    }
}
"@

Write-Host ""
Write-Host "=== 20일 임시 라이선스 키 ===" -ForegroundColor Cyan
Write-Host ""

# 5개 생성
for ($i = 1; $i -le 5; $i++) {
    Start-Sleep -Milliseconds 50
    $key = [KeyGen]::GenerateTrialKey()
    Write-Host $key -ForegroundColor Green
}

Write-Host ""

