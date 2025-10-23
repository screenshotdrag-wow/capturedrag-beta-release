# 라이선스 시스템 설계 문서

## 개요

ScreenshotDrag의 무료/유료 사용자 구분 시스템입니다. 워터마크와 썸네일 저장 개수 제한을 통해 차별화된 사용자 경험을 제공합니다.

## 아키텍처

### 1. 파일 구조

```
Utils/
├── LicenseType.cs          - 라이선스 타입 및 기능 제한 정의
├── LicenseManager.cs       - 라이선스 검증 및 관리
└── WatermarkService.cs     - 워터마크 처리

Windows/
└── (ActivationWindow)      - 라이선스 활성화 UI (선택사항)
```

### 2. 라이선스 타입

#### 무료 버전 (Free)
- **썸네일 제한**: 최대 10개
- **워터마크**: 모든 캡처에 "ScreenshotDrag" 워터마크 표시
- **편집 기능**: 기본 기능만 사용 가능

#### 유료 버전 (Pro)
- **썸네일 제한**: 최대 1000개
- **워터마크**: 없음 (깨끗한 캡처)
- **편집 기능**: 모든 고급 기능 사용 가능

## 주요 기능

### 1. 라이선스 관리 (LicenseManager)

```csharp
// 현재 라이선스 타입 확인
var licenseType = LicenseManager.GetLicenseType();

// 썸네일 최대 개수 가져오기
int maxThumbnails = LicenseManager.GetMaxThumbnails();

// 워터마크 표시 여부
bool showWatermark = LicenseManager.ShouldShowWatermark();

// 라이선스 활성화
bool success = LicenseManager.ActivateLicense("XXXX-XXXX-XXXX-XXXX");
```

### 2. 워터마크 서비스 (WatermarkService)

```csharp
// 우측 하단에 작은 워터마크 추가
Bitmap watermarked = WatermarkService.AddWatermark(originalBitmap);

// 중앙에 큰 대각선 워터마크 추가 (더 강력한 보호)
Bitmap watermarked = WatermarkService.AddCenterWatermark(originalBitmap);
```

### 3. 통합 지점

#### MainWindow.xaml.cs - ShowCapturedImage 메서드

```csharp
// 썸네일 개수 제한 체크
int maxThumbnails = LicenseManager.GetMaxThumbnails();
if (_thumbnailBitmaps.Count >= maxThumbnails)
{
    if (LicenseManager.GetLicenseType() == LicenseType.Free)
    {
        MessageBox.Show("무료 버전은 최대 10개...");
        return;
    }
}

// 워터마크 추가 (무료 사용자만)
Bitmap displayBitmap = bitmap;
if (LicenseManager.ShouldShowWatermark())
{
    displayBitmap = WatermarkService.AddWatermark(bitmap);
}
```

## 라이선스 키 형식

### 형식
```
XXXX-XXXX-XXXX-XXXX
```

### 검증 로직
1. **형식 검증**: 4개 그룹, 각 4자리
2. **체크섬 검증**: 마지막 그룹이 체크섬
3. **암호화 저장**: AES 암호화하여 레지스트리에 저장

### 예시 라이선스 키 생성

```csharp
// 간단한 체크섬 계산
string part1 = "ABCD";
string part2 = "EFGH";
string part3 = "IJKL";
string checksum = CalculateChecksum(part1 + part2 + part3);
string licenseKey = $"{part1}-{part2}-{part3}-{checksum}";
```

## 저장 위치

### 레지스트리
```
HKEY_CURRENT_USER\Software\ScreenshotDrag\License
├── LicenseKey (암호화된 키)
├── LicenseType (Free/Pro)
└── ActivationDate (활성화 날짜)
```

## 보안 고려사항

### 1. 현재 구현 (기본)
- ✅ 레지스트리에 암호화 저장
- ✅ 간단한 체크섬 검증
- ✅ 클라이언트 측 검증

### 2. 프로덕션 권장사항
- 🔒 **서버 측 검증**: 라이선스 키를 서버에서 검증
- 🔒 **하드웨어 ID 바인딩**: 특정 PC에만 사용 가능
- 🔒 **온라인 활성화**: 인터넷 연결 필요
- 🔒 **주기적 검증**: 일정 주기로 서버 재검증
- 🔒 **코드 난독화**: 리버스 엔지니어링 방지

## 확장 가능성

### 1. 체험판 (Trial) 추가

```csharp
public enum LicenseType
{
    Free,
    Pro,
    Trial    // 14일 체험판
}
```

### 2. 구독 모델

```csharp
// 월간/연간 구독
public class SubscriptionInfo
{
    public DateTime StartDate { get; set; }
    public DateTime ExpiryDate { get; set; }
    public bool IsActive => DateTime.Now < ExpiryDate;
}
```

### 3. 기능별 제한

```csharp
public static class LicenseFeatures
{
    // 무료
    public const bool FREE_CLOUD_SYNC = false;
    public const bool FREE_OCR = false;
    public const bool FREE_VIDEO_CAPTURE = false;
    
    // 유료
    public const bool PRO_CLOUD_SYNC = true;
    public const bool PRO_OCR = true;
    public const bool PRO_VIDEO_CAPTURE = true;
}
```

## 테스트 시나리오

### 1. 무료 사용자
1. 앱 실행 → 기본 Free 라이선스
2. 10개 캡처 → 정상 작동
3. 11번째 캡처 시도 → 제한 메시지 표시
4. 저장된 이미지 → 워터마크 포함

### 2. 유료 사용자
1. 라이선스 키 입력 → 활성화 성공
2. 1000개까지 캡처 가능
3. 저장된 이미지 → 워터마크 없음
4. 모든 고급 기능 사용 가능

## 마케팅 전략

### 1. 무료 버전 제한
- **적절한 제한**: 10개는 테스트하기 충분하지만 실사용은 부족
- **명확한 가치**: Pro 버전의 혜택을 명확히 보여줌
- **부드러운 전환**: 업그레이드 유도 메시지

### 2. Pro 버전 혜택
- **100배 증가**: 10개 → 1000개 (명확한 차이)
- **전문적 이미지**: 워터마크 제거
- **추가 기능**: 향후 확장 가능

### 3. 가격 책정 권장
- **일회성 구매**: $19.99 - $29.99
- **연간 구독**: $9.99/년
- **평생 라이선스**: $49.99

## 구현 체크리스트

- [x] LicenseType enum 정의
- [x] LicenseManager 클래스 구현
- [x] WatermarkService 구현
- [x] MainWindow 통합
- [x] 레지스트리 저장/로드
- [x] 암호화 구현
- [ ] ActivationWindow UI (선택사항)
- [ ] 서버 측 검증 (권장)
- [ ] 결제 시스템 연동 (필요시)

## 다음 단계

1. **UI 개선**: SettingsWindow에 라이선스 정보 표시
2. **구매 페이지**: 실제 결제 시스템 연동
3. **서버 구축**: 라이선스 검증 서버 (Node.js/Python)
4. **분석 추가**: 사용자 행동 분석 (전환율 측정)

## 문의

라이선스 시스템 관련 문의나 개선 제안은 이슈로 등록해주세요.

