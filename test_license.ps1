# 라이선스 시스템 빠른 테스트 스크립트
# PowerShell 스크립트

Write-Host "================================" -ForegroundColor Cyan
Write-Host "  라이선스 시스템 테스트 도구  " -ForegroundColor Cyan
Write-Host "================================" -ForegroundColor Cyan
Write-Host ""

# 레지스트리 경로
$regPath = "HKCU:\Software\ScreenshotDrag\License"

function Show-Menu {
    Write-Host "1. 현재 라이선스 상태 확인" -ForegroundColor Yellow
    Write-Host "2. 라이선스 초기화 (Free로 리셋)" -ForegroundColor Yellow
    Write-Host "3. Pro 라이선스로 강제 설정" -ForegroundColor Yellow
    Write-Host "4. 레지스트리 전체 삭제" -ForegroundColor Yellow
    Write-Host "5. 앱 실행" -ForegroundColor Yellow
    Write-Host "0. 종료" -ForegroundColor Yellow
    Write-Host ""
}

function Get-LicenseStatus {
    Write-Host "`n현재 라이선스 상태:" -ForegroundColor Green
    
    if (Test-Path $regPath) {
        $licenseType = Get-ItemProperty -Path $regPath -Name "LicenseType" -ErrorAction SilentlyContinue
        $activationDate = Get-ItemProperty -Path $regPath -Name "ActivationDate" -ErrorAction SilentlyContinue
        
        if ($licenseType) {
            Write-Host "  타입: $($licenseType.LicenseType)" -ForegroundColor White
        } else {
            Write-Host "  타입: Free (기본값)" -ForegroundColor White
        }
        
        if ($activationDate) {
            Write-Host "  활성화 날짜: $($activationDate.ActivationDate)" -ForegroundColor White
        }
    } else {
        Write-Host "  라이선스 정보 없음 (Free 버전)" -ForegroundColor White
    }
    Write-Host ""
}

function Reset-License {
    Write-Host "`n라이선스를 Free로 초기화합니다..." -ForegroundColor Yellow
    
    if (Test-Path $regPath) {
        Remove-ItemProperty -Path $regPath -Name "LicenseKey" -ErrorAction SilentlyContinue
        Set-ItemProperty -Path $regPath -Name "LicenseType" -Value "Free"
        Write-Host "✓ 초기화 완료!" -ForegroundColor Green
    } else {
        New-Item -Path $regPath -Force | Out-Null
        Set-ItemProperty -Path $regPath -Name "LicenseType" -Value "Free"
        Write-Host "✓ 새로 생성 및 초기화 완료!" -ForegroundColor Green
    }
    Write-Host ""
}

function Set-ProLicense {
    Write-Host "`nPro 라이선스로 설정합니다..." -ForegroundColor Yellow
    
    if (-not (Test-Path $regPath)) {
        New-Item -Path $regPath -Force | Out-Null
    }
    
    Set-ItemProperty -Path $regPath -Name "LicenseType" -Value "Pro"
    Set-ItemProperty -Path $regPath -Name "ActivationDate" -Value (Get-Date -Format "yyyy-MM-dd")
    Set-ItemProperty -Path $regPath -Name "LicenseKey" -Value "TEST-TEST-TEST-1234"
    
    Write-Host "✓ Pro 라이선스 설정 완료!" -ForegroundColor Green
    Write-Host "  - 최대 1000개 캡처 가능" -ForegroundColor White
    Write-Host "  - 워터마크 제거됨" -ForegroundColor White
    Write-Host ""
}

function Remove-AllRegistry {
    Write-Host "`n레지스트리 전체 삭제..." -ForegroundColor Red
    $confirm = Read-Host "정말 삭제하시겠습니까? (Y/N)"
    
    if ($confirm -eq "Y" -or $confirm -eq "y") {
        if (Test-Path $regPath) {
            Remove-Item -Path $regPath -Recurse -Force
            Write-Host "✓ 삭제 완료!" -ForegroundColor Green
        } else {
            Write-Host "이미 삭제되어 있습니다." -ForegroundColor Yellow
        }
    } else {
        Write-Host "취소되었습니다." -ForegroundColor Yellow
    }
    Write-Host ""
}

function Start-App {
    Write-Host "`n앱을 실행합니다..." -ForegroundColor Green
    
    $exePath = ".\bin\Debug\net8.0-windows\win-x64\ScreenshotDrag.exe"
    
    if (Test-Path $exePath) {
        Start-Process $exePath
        Write-Host "✓ 앱이 실행되었습니다!" -ForegroundColor Green
    } else {
        Write-Host "실행 파일을 찾을 수 없습니다." -ForegroundColor Red
        Write-Host "먼저 빌드를 실행하세요: dotnet build" -ForegroundColor Yellow
    }
    Write-Host ""
}

# 메인 루프
while ($true) {
    Show-Menu
    $choice = Read-Host "선택"
    
    switch ($choice) {
        "1" { Get-LicenseStatus }
        "2" { Reset-License }
        "3" { Set-ProLicense }
        "4" { Remove-AllRegistry }
        "5" { Start-App }
        "0" { 
            Write-Host "`n종료합니다." -ForegroundColor Cyan
            exit 
        }
        default { 
            Write-Host "`n잘못된 선택입니다." -ForegroundColor Red 
            Write-Host ""
        }
    }
}

