# ScreenshotDrag 개발 가이드

## 🏗️ 프로젝트 구조

```
ScreenshotDrag/
├── docs/                    # 문서
│   ├── DRAG_AND_DROP.md    # 드래그 앤 드롭 가이드
│   └── DEVELOPMENT.md       # 개발 가이드 (이 파일)
├── Services/               # 서비스 클래스
│   └── TrayIcon.cs         # 시스템 트레이 아이콘
├── Utils/                  # 유틸리티 클래스
│   ├── BitmapHelper.cs     # 비트맵 처리 헬퍼
│   └── Constants.cs        # 상수 정의
├── Windows/                # 윈도우 클래스들
│   ├── MainWindow.xaml     # 메인 윈도우 UI
│   ├── MainWindow.xaml.cs  # 메인 윈도우 로직
│   ├── EditorWindow.xaml   # 이미지 편집 윈도우
│   ├── EditorWindow.xaml.cs # 이미지 편집 로직
│   ├── SelectionOverlayWindow.xaml # 스크린샷 선택 오버레이
│   ├── SelectionOverlayWindow.xaml.cs
│   ├── CaptureToolbarWindow.xaml # 캡처 툴바
│   ├── CaptureToolbarWindow.xaml.cs
│   ├── SettingsWindow.xaml # 설정 윈도우
│   ├── SettingsWindow.xaml.cs
│   ├── FeedbackWindow.xaml # 피드백 윈도우
│   └── FeedbackWindow.xaml.cs
├── App.xaml               # 애플리케이션 정의
├── App.xaml.cs            # 애플리케이션 로직
├── ScreenshotDrag.csproj  # 프로젝트 파일
└── README.md              # 프로젝트 개요
```

## 🔧 핵심 컴포넌트

### 1. 드래그 앤 드롭 엔진 (`MainWindow.xaml.cs`)

#### 주요 메서드
- `StartDragDrop()` - 단일 파일 드래그 시작
- `StartMultiDragDrop()` - 다중 파일 드래그 시작
- `CreateTempFile()` - 임시 파일 생성
- `CopyBitmapToClipboard()` - 클립보드 복사

#### 핵심 구현
```csharp
// WinForms DataObject 사용
var dataObject = new System.Windows.Forms.DataObject();

// 다중 형식 지원
dataObject.SetFileDropList(files);           // FileDrop
dataObject.SetImage(_currentBitmap);         // Image (CF_DIB/CF_BITMAP)
dataObject.SetData("PNG", pngStream);       // PNG Stream
dataObject.SetText(tempFile);               // Text (파일 경로)

// WinForms DoDragDrop 사용
var effects = control.DoDragDrop(dataObject, 
    System.Windows.Forms.DragDropEffects.Copy | 
    System.Windows.Forms.DragDropEffects.Move | 
    System.Windows.Forms.DragDropEffects.Link);
```

### 2. 스크린샷 캡처 (`SelectionOverlayWindow.xaml.cs`)

#### 주요 기능
- 전체 화면 오버레이
- 영역 선택
- 실시간 미리보기
- 캡처 완료 이벤트

### 3. 이미지 편집 (`EditorWindow.xaml.cs`)

#### 지원 도구
- 화살표 그리기
- 사각형/원 그리기
- 하이라이터
- 모자이크/블러 효과
- 텍스트 추가

## 🛠️ 개발 환경 설정

### 필요 조건
- .NET 8.0 SDK
- Windows 10/11
- Visual Studio 2022 또는 VS Code

### 빌드 명령어
```bash
# Debug 빌드
dotnet build ScreenshotDrag.csproj

# Release 빌드
dotnet build ScreenshotDrag.csproj -c Release

# 실행
dotnet run
```

## 🐛 디버깅

### 드래그 앤 드롭 디버깅
```csharp
// 디버그 출력 활성화
System.Diagnostics.Debug.WriteLine("=== Starting Drag & Drop ===");

// 데이터 형식 확인
var formats = dataObject.GetFormats();
foreach (var format in formats)
{
    System.Diagnostics.Debug.WriteLine($"📋 Format: {format}");
}

// 임시 파일 상태 확인
if (File.Exists(tempFile))
{
    var fileInfo = new FileInfo(tempFile);
    System.Diagnostics.Debug.WriteLine($"📁 File size: {fileInfo.Length} bytes");
}
```

### 로그 확인 방법
1. Visual Studio 출력 창에서 "디버그" 탭 확인
2. 또는 `System.Diagnostics.Debug.Listeners` 사용

## 🔄 새로운 애플리케이션 지원 추가

### 1단계: 문제 분석
```csharp
// 대상 애플리케이션에서 드래그 앤 드롭 시도
// 디버그 로그 확인하여 어떤 형식이 요청되는지 파악
```

### 2단계: 형식 추가
```csharp
// MainWindow.xaml.cs의 StartDragDrop() 메서드에 추가
private void AddFormatForApp(string appName, System.Windows.Forms.DataObject dataObject)
{
    switch (appName)
    {
        case "새로운앱":
            dataObject.SetData("새로운형식", data);
            break;
    }
}
```

### 3단계: 테스트
- 새로운 애플리케이션에서 드래그 앤 드롭 테스트
- 디버그 로그로 결과 확인
- 문제 해결 확인

### 4단계: 문서화
- `docs/DRAG_AND_DROP.md`에 새로운 앱 추가
- 지원 형식 기록

## 📦 배포

### Release 빌드
```bash
dotnet publish ScreenshotDrag.csproj -c Release -r win-x64 --self-contained true
```

### 실행 파일 위치
```
bin/Release/net8.0-windows/win-x64/ScreenshotDrag.exe
```

## 🔒 보안 고려사항

### 임시 파일 관리
- 드래그 완료 후 5초 뒤 자동 삭제
- 여러 위치에서 시도하여 권한 문제 해결
- 고유한 파일명 사용 (GUID 포함)

### 메모리 관리
- `using` 문으로 리소스 자동 해제
- 비트맵 복사본 생성으로 메모리 문제 방지

## 🚀 성능 최적화

### 비트맵 처리
- 고품질 PNG 인코더 사용
- 적절한 이미지 크기 조정
- 메모리 효율적인 스트림 처리

### 드래그 앤 드롭
- WinForms 네이티브 방식 사용
- 다중 형식 미리 준비
- 빠른 임시 파일 생성

## 📝 코딩 컨벤션

### 네이밍
- 클래스: PascalCase (`MainWindow`)
- 메서드: PascalCase (`StartDragDrop`)
- 변수: camelCase (`_currentBitmap`)
- 상수: PascalCase (`HOTKEY_ID_SINGLE_CAPTURE`)

### 파일 구조
- UI: `.xaml` 파일
- 로직: `.xaml.cs` 파일
- 유틸리티: `Utils/` 폴더
- 서비스: `Services/` 폴더

### 주석
```csharp
// 🚀 ULTIMATE FIX: Use Windows Forms DataObject for maximum compatibility
// ✅ FileDrop set: {tempFile}
// ⚠️ Warning message
// ❌ Error message
```

---

## 📅 개발 이력

- **2025-10-17**: 드래그 앤 드롭 기능 완성
  - WinForms DataObject 방식으로 전환
  - 다중 데이터 형식 지원
  - 6개 주요 애플리케이션 지원 확인

---

*이 문서는 ScreenshotDrag 프로젝트의 개발 가이드입니다.*
