# 설치 프로그램 가이드

## 개요

ScreenshotDrag 설치 프로그램은 Inno Setup을 사용하여 제작되었습니다. 베타 테스트를 위한 상세한 로깅 기능과 검증 기능을 포함합니다.

## 빌드 준비

### 1. Self-Contained 빌드 생성

먼저 Self-Contained 배포용 파일을 빌드해야 합니다:

```bash
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -p:PublishReadyToRun=true
```

출력 경로: `bin\Release\net8.0-windows\win-x64\publish\`

### 2. Inno Setup 설치

1. [Inno Setup 다운로드](https://jrsoftware.org/isdl.php) (최소 6.0 이상)
2. 설치 후 Inno Setup Compiler 실행

### 3. 필요한 파일 준비

다음 파일들이 프로젝트 루트에 있어야 합니다:
- `installer.iss` - 설치 스크립트
- `LICENSE.txt` - 라이선스 계약
- `INSTALL_INFO.txt` - 설치 안내
- `appicon10.ico` - 아이콘 파일

### 4. 설치 프로그램 빌드

1. Inno Setup Compiler에서 `installer.iss` 열기
2. Build → Compile (F9)
3. 출력 파일: `installer\ScreenshotDrag-Setup-1.9.2.exe`

## 설치 프로그램 기능

### 1. 필수 요구사항 검증

#### OS 버전 확인
- Windows 10 (Build 17763 이상) 또는 Windows 11만 지원
- 지원되지 않는 OS는 설치 중단 및 안내 메시지 표시

#### 디스크 공간 확인
- 최소 100MB 여유 공간 필요
- 부족 시 설치 중단 및 안내 메시지 표시

#### .NET Runtime 안내
- Self-Contained 빌드이므로 별도 .NET 설치 불필요
- 설치 안내에 명시

### 2. 설치 로깅

#### 로그 파일 생성
- 위치: `%TEMP%\ScreenshotDrag_Install_YYYY-MM-DD_HH-MM-SS.log`
- 내용:
  - 설치 시작/종료 시간
  - OS 버전 정보
  - 디스크 공간 정보
  - 설치 경로
  - 발생한 오류

#### 로그 예시
```
[2024-01-15 14:30:00] 설치 프로그램 시작
프로그램: ScreenshotDrag v1.9.2
사용자: username
설치 경로: C:\Program Files\ScreenshotDrag
[14:30:01] OS 확인 성공: Windows 10 Build 19045
[14:30:01] 디스크 공간 확인 성공
[14:30:02] 파일 설치 시작
[14:30:05] 설치 완료
```

### 3. 설치 옵션

- **설치 경로**: 기본값 `C:\Program Files\ScreenshotDrag` (사용자 변경 가능)
- **바로가기 생성**: 바탕화면, 시작 메뉴, 빠른 실행
- **EULA 동의**: 사용자 라이선스 계약 표시 및 동의 요청

### 4. 레지스트리 항목

#### 설치 정보
- `HKEY_CURRENT_USER\Software\ScreenshotDrag\Settings`
  - `InstallPath`: 설치 경로
  - `InstallDate`: 설치 날짜
  - `InstallVersion`: 설치 버전

#### 제거 프로그램 등록
- `HKEY_LOCAL_MACHINE\Software\Microsoft\Windows\CurrentVersion\Uninstall\{AppId}`
  - 프로그램 추가/제거에 표시

### 5. 제거 프로그램

#### 제거 기능
- 설치된 모든 파일 삭제
- 레지스트리 항목 삭제
- 바로가기 삭제
- 제거 로그 생성 (`%TEMP%\ScreenshotDrag_Uninstall_YYYY-MM-DD_HH-MM-SS.log`)

#### 보존되는 항목
- 사용자 설정 (`HKEY_CURRENT_USER\Software\ScreenshotDrag\Settings`)
- 라이선스 정보 (`HKEY_CURRENT_USER\Software\ScreenshotDrag\License`)
- 캡처된 이미지 파일

## 베타 테스트를 위한 추가 정보

### 설치 로그 확인 방법

1. 설치 완료 후 메시지에서 로그 파일 경로 확인
2. 또는 `%TEMP%` 폴더에서 `ScreenshotDrag_Install_*.log` 파일 검색
3. 문제 발생 시 로그 파일을 개발팀에 제공

### 문제 보고 시 포함할 정보

1. 설치 로그 파일
2. OS 버전 (Win + R → `winver`)
3. 발생한 오류 메시지 스크린샷
4. 설치 경로

### DPI 인식 모드 안내

프로그램은 PerMonitorV2 DPI 인식 모드를 지원합니다:
- 고해상도 모니터에서 자동 조정
- 다중 모니터 환경에서 각 모니터의 DPI에 맞게 조정
- 설치 후 자동으로 작동 (추가 설정 불필요)

## 커스터마이징

### 버전 번호 변경

`installer.iss` 파일에서:
```iss
#define MyAppVersion "1.9.2"
```

### 아이콘 변경

`appicon10.ico` 파일을 교체하거나 `SetupIconFile` 경로 변경

### 추가 언어 지원

`[Languages]` 섹션에 추가:
```iss
Name: "japanese"; MessagesFile: "compiler:Languages\Japanese.isl"
```

## 트러블슈팅

### 빌드 오류: 파일을 찾을 수 없음

- `Source` 경로가 올바른지 확인
- 먼저 `dotnet publish` 명령으로 파일 생성 확인

### 설치 오류: 권한 문제

- `PrivilegesRequired=lowest`로 설정되어 있음
- 관리자 권한이 필요한 경우 설치 프로그램을 관리자로 실행

### 로그 파일이 생성되지 않음

- `%TEMP%` 폴더 권한 확인
- 안티바이러스 프로그램이 차단하는지 확인

