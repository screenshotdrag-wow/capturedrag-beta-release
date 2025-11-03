# 로그 파일 경로
$logPath = "$env:APPDATA\CaptureDrag\app.log"

Write-Host "=== CaptureDrag 로그 파일 정보 ===" -ForegroundColor Cyan
Write-Host "경로: $logPath" -ForegroundColor Yellow

if (Test-Path $logPath) {
    $info = Get-Item $logPath
    Write-Host "파일 크기: $([math]::Round($info.Length / 1MB, 2)) MB" -ForegroundColor Green
    Write-Host "마지막 수정: $($info.LastWriteTime)" -ForegroundColor Green
    Write-Host ""
    
    # 메뉴 표시
    Write-Host "옵션:" -ForegroundColor Cyan
    Write-Host "1. 마지막 50줄 보기"
    Write-Host "2. 전체 로그 보기 (메모장)"
    Write-Host "3. 로그 파일 삭제"
    Write-Host "4. 실시간 로그 모니터링 (Ctrl+C로 종료)"
    Write-Host ""
    
    $choice = Read-Host "선택 (1-4)"
    
    switch ($choice) {
        "1" {
            Write-Host "`n마지막 50줄:" -ForegroundColor Cyan
            Get-Content $logPath -Tail 50
        }
        "2" {
            Write-Host "메모장으로 열기..." -ForegroundColor Green
            notepad.exe $logPath
        }
        "3" {
            $confirm = Read-Host "로그 파일을 삭제하시겠습니까? (y/n)"
            if ($confirm -eq "y") {
                Remove-Item $logPath -Force
                Write-Host "로그 파일이 삭제되었습니다." -ForegroundColor Green
            }
        }
        "4" {
            Write-Host "실시간 로그 모니터링 시작 (Ctrl+C로 종료)..." -ForegroundColor Cyan
            Get-Content $logPath -Wait -Tail 10
        }
        default {
            Write-Host "잘못된 선택입니다." -ForegroundColor Red
        }
    }
} else {
    Write-Host "로그 파일이 없습니다." -ForegroundColor Red
}

