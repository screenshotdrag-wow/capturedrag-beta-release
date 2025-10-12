# ScreenshotDrag

**Skip Ctrl C + V. Just drag it.**

ScreenshotDrag는 Windows WPF(.NET 8) 기반의 스크린 캡처 도구입니다. Snipping Tool처럼 사용할 수 있지만, 캡처한 이미지를 바로 드래그 앤 드롭으로 다른 애플리케이션에 전달할 수 있습니다.

## 주요 기능

### 🎯 핵심 기능
- **글로벌 핫키**: `Ctrl + Shift + S`로 언제든지 캡처 모드 진입
- **영역 선택**: 마우스로 자유롭게 캡처 영역 선택
- **썸네일 드래그**: 캡처 후 하단에 썸네일 표시, 드래그로 다른 앱에 전달
- **트레이 최소화**: 창 닫기 시 시스템 트레이로 최소화

### 🛠️ UI 구성
- **메인 윈도우**: 460x240 크기의 컴팩트한 툴바
- **Always on Top**: 창을 항상 최상위에 고정 가능
- **JumpList**: 작업표시줄 우클릭 메뉴 지원
- **작업표시줄 고정**: AppUserModelID 설정으로 고정 가능

### 📋 지원 형식
썸네일 드래그 시 다음 3가지 형식으로 데이터 전달:
- `DataFormats.Bitmap` - 비트맵 데이터
- `PNG` - PNG 스트림
- `FileDrop` - 임시 PNG 파일

## 시스템 요구사항

- Windows 10/11
- .NET 8.0 Runtime
- DPI PerMonitorV2 지원

## 빌드 및 실행

### 개발 환경
```bash
# 프로젝트 복원
dotnet restore

# 빌드
dotnet build

# 실행
dotnet run
```

### 배포용 실행 파일
```bash
# 단일 실행 파일로 발행
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

## 사용법

1. **애플리케이션 실행**: ScreenshotDrag.exe 실행
2. **캡처 시작**: `Ctrl + Shift + S` 누르거나 "New capture" 버튼 클릭
3. **영역 선택**: 마우스로 캡처할 영역 드래그
4. **확정**: Enter 키 또는 마우스 릴리즈로 캡처 확정
5. **드래그 전달**: 하단 썸네일을 드래그해서 다른 애플리케이션에 드롭

## 프로젝트 구조

```
ScreenshotDrag/
├── App.xaml                 # 애플리케이션 진입점 (브랜드 컬러 테마 포함)
├── App.xaml.cs              # 글로벌 핫키, Mutex, AppUserModelID
├── Windows/
│   ├── MainWindow.xaml      # 메인 UI (460x240)
│   ├── MainWindow.xaml.cs   # JumpList, 핫키 핸들러
│   ├── SelectionOverlayWindow.xaml    # 투명 오버레이
│   ├── SelectionOverlayWindow.xaml.cs # 영역 선택 로직
│   ├── SettingsWindow.xaml  # 설정 창
│   └── SettingsWindow.xaml.cs
├── Services/
│   ├── ThumbnailManager.cs  # 썸네일 표시 및 드래그 앤 드롭
│   └── TrayIcon.cs          # 시스템 트레이 아이콘
├── assets/                  # 디자인 에셋
│   ├── icon-master.svg      # 마스터 아이콘 (1024x1024)
│   ├── icon-*.svg           # 다양한 크기의 아이콘
│   ├── og-image.svg         # 소셜 미디어 이미지
│   ├── generate_icons.py    # PNG/ICO 변환 스크립트
│   └── README.md            # 디자인 가이드
├── app.manifest             # DPI 인식 설정
├── app.ico                  # Windows 앱 아이콘 (자동 생성)
├── index.html               # 프로젝트 웹사이트
└── ScreenshotDrag.csproj    # 프로젝트 파일
```

## 🎨 디자인 시스템

ScreenshotDrag는 **Tailwind CSS Sky/Blue** 팔레트 기반의 모던한 디자인 시스템을 사용합니다.

### 브랜드 컬러
- **Primary**: `#0EA5E9` (Sky-500) - 주요 버튼, 강조
- **Primary Hover**: `#0284C7` (Sky-600)
- **Secondary**: `#2563EB` (Blue-600) - 보조 요소
- **Background**: `#F8FAFC` (Slate-50) - 배경

### 아이콘 생성
```bash
# Python 패키지 설치
python -m pip install cairosvg pillow

# PNG/ICO 파일 생성
python assets/generate_icons.py
```

자세한 디자인 가이드는 [`assets/README.md`](assets/README.md)를 참조하세요.

## 기술 스택

- **.NET 8.0 WPF**: UI 프레임워크
- **System.Drawing**: 이미지 처리
- **Windows API**: 글로벌 핫키, 화면 캡처
- **JumpList**: Windows 작업표시줄 통합

## 테스트 시나리오

### ✅ 기본 기능 테스트
- [ ] `Ctrl + Shift + S`로 캡처 모드 진입
- [ ] 마우스 드래그로 영역 선택
- [ ] ESC로 취소, Enter로 확정
- [ ] 하단 썸네일 표시 확인

### ✅ 드래그 앤 드롭 테스트
- [ ] 썸네일을 탐색기에 드롭 → 파일 생성
- [ ] 썸네일을 크롬에 드롭 → 이미지 삽입
- [ ] 썸네일을 워드에 드롭 → 이미지 삽입
- [ ] 썸네일을 슬랙/디스코드에 드롭 → 이미지 전송

### ✅ 시스템 통합 테스트
- [ ] 작업표시줄 우클릭 → JumpList 메뉴 표시
- [ ] "New capture" 점프리스트 항목 동작
- [ ] 창 닫기 → 트레이로 최소화
- [ ] 트레이 아이콘 더블클릭 → 창 복원
- [ ] 앱 재실행 → 단일 인스턴스 유지

## 라이선스

Copyright © ScreenshotDrag. All rights reserved.

---

**ScreenshotDrag** - Skip Ctrl C + V. Just drag it. 🚀
