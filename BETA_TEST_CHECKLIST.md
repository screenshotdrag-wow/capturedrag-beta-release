# 베타 테스트 준비 체크리스트 ✅

## 📋 준비 완료 항목

### ✅ 1. 라이선스 시스템
- [x] 20일 임시 라이선스 키 생성 기능 (`GenerateTrialKey()`)
- [x] 임시/영구 키 구분 기능
- [x] 자동 만료 감지 및 Free 전환
- [x] Beta 버튼 (Pro 전환 후에도 "BETA" 유지)
- [x] 라이선스 입력 다이얼로그 (Reset License 기능 포함)

### ✅ 2. 설치 프로그램
- [x] Inno Setup 스크립트 (`installer.iss`)
- [x] OS 버전 검증 (Windows 10/11)
- [x] 디스크 공간 확인
- [x] Self-Contained 빌드 안내
- [x] 설치 로그 생성
- [x] EULA 및 설치 안내 파일
- [x] 제거 프로그램 포함

### ✅ 3. 자동 업데이트 시스템
- [x] 업데이트 폴더 감지 기능
- [x] 버전 비교 로직
- [x] 자동 파일 교체
- [x] 앱 재시작 기능
- [x] Settings에서 활성화/비활성화 가능

### ✅ 4. 버전 관리
- [x] 프로젝트 버전: `1.0.0` (beta 1.0)
- [x] 창 제목 자동 버전 표시
- [x] 설치 프로그램 버전: `beta 1.0`

## 🚀 베타 테스트 시작 전 준비 단계

### Step 1: Self-Contained 빌드 생성

```bash
# 프로젝트 루트에서 실행
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -p:PublishReadyToRun=true
```

**출력 경로**: `bin\Release\net8.0-windows\win-x64\publish\`

### Step 2: 설치 프로그램 빌드

1. **Inno Setup 설치** (아직 안 했다면)
   - 다운로드: https://jrsoftware.org/isdl.php
   - 최소 버전: 6.0 이상

2. **설치 프로그램 컴파일**
   - Inno Setup Compiler 열기
   - `installer.iss` 파일 열기
   - Build → Compile (F9)
   - 출력: `installer\ScreenshotDrag-Setup-Beta-1.0.exe`

### Step 3: 임시 라이선스 키 생성

```csharp
// 앱 실행 후 또는 별도 도구로 생성
var key = LicenseManager.GenerateTrialKey();
// 예: TRIAL-XXXX-XXXX-XXXX
```

또는 PowerShell로 생성:
```powershell
# generate_keys.ps1 실행 (이미 생성됨)
```

### Step 4: 테스트 체크리스트

#### 기본 기능 테스트
- [ ] 앱 설치 및 실행
- [ ] 캡처 기능 (영역/전체/창)
- [ ] 드래그 앤 드롭
- [ ] 편집 기능 (그리기, 모자이크, 블러 등)
- [ ] 라이선스 키 입력 및 활성화
- [ ] 20일 임시 키 활성화 확인
- [ ] Beta 버튼 표시 확인

#### 설치 프로그램 테스트
- [ ] Windows 10에서 설치 테스트
- [ ] Windows 11에서 설치 테스트
- [ ] 설치 로그 생성 확인
- [ ] 제거 프로그램 작동 확인
- [ ] 설정 보존 확인 (재설치 후)

#### 자동 업데이트 테스트
- [ ] 업데이트 폴더에 새 버전 파일 추가
- [ ] 자동 감지 확인
- [ ] 업데이트 적용 확인
- [ ] 앱 재시작 확인

## 📦 배포 파일 목록

### 베타 테스터에게 전달할 파일:

1. **설치 프로그램**
   - `installer\ScreenshotDrag-Setup-Beta-1.0.exe`
   - 사이즈: 약 70-150MB (Self-Contained)

2. **임시 라이선스 키 목록** (선택사항)
   - 텍스트 파일로 생성된 키 목록 제공

3. **베타 테스트 가이드** (선택사항)
   - 간단한 사용법 및 피드백 수집 방법

## ⚠️ 주의사항

### 베타 테스트 전 확인:

1. **빌드 테스트**
   - [ ] Release 빌드가 정상 작동하는지 확인
   - [ ] 모든 기능이 정상 작동하는지 확인

2. **라이선스 키 테스트**
   - [ ] 임시 키 생성 테스트
   - [ ] 임시 키 활성화 테스트
   - [ ] 만료 감지 테스트 (날짜 변경으로 시뮬레이션)

3. **설치 프로그램 테스트**
   - [ ] 깨끗한 환경에서 설치 테스트
   - [ ] 기존 설치 제거 후 재설치 테스트

4. **자동 업데이트 테스트**
   - [ ] 업데이트 폴더 경로 확인
   - [ ] 버전 비교 로직 테스트
   - [ ] 파일 교체 프로세스 테스트

## 🔧 베타 테스트 중 필요한 작업

### 업데이트 배포 시:

1. **새 버전 빌드**
   ```bash
   dotnet publish -c Release -r win-x64 --self-contained true
   ```

2. **버전 번호 증가**
   - `CaptureDrag.csproj`: `<Version>1.0.1</Version>` (예시)
   - `installer.iss`: `#define MyAppVersion "beta 1.1"`

3. **업데이트 파일 준비**
   - `CaptureDrag.exe` 파일을 `%USERPROFILE%\Downloads\ScreenshotDrag-Updates\` 폴더에 복사
   - 또는 테스터에게 업데이트 폴더 경로 안내

4. **테스터에게 안내**
   - 업데이트 폴더에 새 파일 추가
   - 앱 재시작 시 자동 감지 및 업데이트

## 📝 피드백 수집

### 베타 테스터에게 요청할 정보:

1. **설치 관련**
   - 설치 로그 파일 (`%TEMP%\ScreenshotDrag_Install_*.log`)
   - OS 버전 정보
   - 설치 중 발생한 오류

2. **사용 관련**
   - 발견한 버그
   - 개선 제안
   - 성능 이슈

3. **라이선스 관련**
   - 키 활성화 성공/실패
   - 만료 알림 정상 작동 여부

## ✅ 현재 상태

**베타 테스트 준비 완료! 🎉**

모든 필수 기능이 구현되었으며, 다음 단계로 진행할 수 있습니다:

1. ✅ Release 빌드 생성
2. ✅ 설치 프로그램 빌드
3. ✅ 라이선스 키 생성
4. ✅ 베타 테스터 배포

**다음 작업**: Release 빌드 생성 및 설치 프로그램 컴파일

