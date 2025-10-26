# ScreenshotDrag

**Skip Ctrl C + V. Just drag it.**

ScreenshotDrag는 Windows WPF(.NET 8) 기반의 스크린 캡처 도구입니다. Snipping Tool처럼 사용할 수 있지만, 캡처한 이미지를 바로 드래그 앤 드롭으로 다른 애플리케이션에 전달할 수 있습니다.

## 주요 기능

### 🎯 핵심 기능
- **글로벌 핫키**: `Win + Shift + S`로 언제든지 캡처 모드 진입
- **다중 캡처 모드**: 영역/전체 화면/창 캡처 지원
  - **영역 캡처**: 마우스로 자유롭게 캡처 영역 선택
  - **전체 화면 캡처**: 전체 화면을 즉시 캡처
  - **창 캡처**: 마우스 호버로 원하는 창을 선택하여 캡처
- **썸네일 드래그**: 캡처 후 하단에 썸네일 표시, 드래그로 다른 앱에 전달
- **멀티 캡처**: 연속으로 여러 장 캡처 가능, 툴바에서 모드 실시간 전환
- **트레이 최소화**: 창 닫기 시 시스템 트레이로 최소화

### 🛠️ UI 구성
- **메인 윈도우**: 460x240 크기의 컴팩트한 툴바
- **Always on Top**: 창을 항상 최상위에 고정 가능
- **JumpList**: 작업표시줄 우클릭 메뉴 지원
- **작업표시줄 고정**: AppUserModelID 설정으로 고정 가능

### 📋 드래그 앤 드롭 지원
**✅ 완전 지원 애플리케이션:**
- 텔레그램, 카카오톡 (메신저)
- 파일 탐색기 (바탕화면/폴더)
- 크롬, 엣지 (웹 브라우저)
- Microsoft PowerPoint, Word (오피스)

**🔧 기술적 구현:**
- WinForms DataObject + DoDragDrop 사용
- 다중 데이터 형식 지원 (FileDrop, Image, PNG Stream, Text)
- 안정적인 임시 파일 생성
- 고품질 PNG 인코딩

📖 **자세한 내용**: 
- [드래그 앤 드롭 가이드](docs/DRAG_AND_DROP.md)
- [성공 요인 분석](docs/SUCCESS_FACTORS.md)
- [개발 가이드](docs/DEVELOPMENT.md)
- [호환성 확장 전략](docs/COMPATIBILITY_STRATEGY.md)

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

### 기본 캡처 (싱글 모드)
1. **애플리케이션 실행**: CaptureDrag.exe 실행
2. **캡처 모드 선택**: 메인 윈도우에서 영역/전체/창 중 선택
3. **캡처 시작**: `Win + Shift + S` 누르거나 "Capture" 버튼 클릭
4. **캡처 진행**:
   - **영역 모드**: 마우스로 캡처할 영역 드래그
   - **전체 모드**: 즉시 전체 화면 캡처
   - **창 모드**: 원하는 창에 마우스 올려서 파란색 하이라이트 확인 후 클릭
5. **드래그 전달**: 하단 썸네일을 드래그해서 다른 애플리케이션에 드롭

### 멀티 캡처 (연속 모드)
1. **캡처 모드 선택**: 메인 윈도우에서 원하는 모드 선택
2. **멀티 캡처 시작**: "Multi-Capture" 버튼 클릭
3. **첫 번째 캡처**: 선택한 모드로 첫 캡처 진행
4. **툴바 사용**: 
   - 툴바에서 모드 변경 가능 (영역/전체/창)
   - "Next Capture" 버튼 또는 `Alt + D`로 다음 캡처
5. **종료**: "End" 버튼 클릭

### 키보드 단축키
- **Win + Shift + S**: 캡처 시작 (전역 단축키)
- **Alt + D**: 멀티 캡처 모드에서 다음 캡처
- **ESC**: 캡처 취소
- **Enter**: 영역 캡처 확정

## 📁 프로젝트 구조

```
screenshotdrag/
├── .gitignore               # Git 무시 파일 (bin, obj, 빌드 산출물)
├── app.ico                  # Windows 애플리케이션 아이콘
├── app.manifest             # DPI 인식 및 Windows 호환성 설정
├── App.xaml                 # 애플리케이션 진입점 및 전역 리소스
├── App.xaml.cs              # 글로벌 핫키, 단일 인스턴스, 트레이 아이콘
├── README.md                # 프로젝트 문서
├── ScreenshotDrag.csproj    # .NET 프로젝트 파일
│
├── Windows/                 # UI 윈도우 컴포넌트
│   ├── MainWindow.xaml              # 메인 창 (720x680)
│   ├── MainWindow.xaml.cs           # 썸네일 관리, 드래그앤드롭, 핫키 핸들러, 캡처 모드 관리
│   ├── CaptureToolbarWindow.xaml    # 멀티 캡처 툴바
│   ├── CaptureToolbarWindow.xaml.cs # 연속 캡처, 모드 전환
│   ├── SelectionOverlayWindow.xaml    # 영역 선택 오버레이
│   ├── SelectionOverlayWindow.xaml.cs # 영역 선택 및 캡처 로직
│   ├── WindowSelectorOverlay.xaml     # 창 선택 오버레이 (NEW in v1.5.1)
│   ├── WindowSelectorOverlay.xaml.cs  # 창 감지 및 선택 로직 (NEW in v1.5.1)
│   ├── SettingsWindow.xaml          # 설정 창
│   └── SettingsWindow.xaml.cs       # 저장 설정, 시작 프로그램 등록
│
└── Services/                # 서비스 레이어
    └── TrayIcon.cs          # 시스템 트레이 아이콘 관리
```

### 주요 파일 설명

#### 핵심 파일
- **App.xaml.cs**: 애플리케이션 시작점, 글로벌 핫키 등록, 단일 인스턴스 관리
- **MainWindow.xaml.cs**: 썸네일 관리, 드래그앤드롭, 다중 선택, 키보드 네비게이션
- **SelectionOverlayWindow.xaml.cs**: 화면 캡처 영역 선택 로직

#### 빌드 산출물 (자동 생성)
- `bin/`: 컴파일된 실행 파일 및 DLL
- `obj/`: 빌드 중간 파일
- `.git/`: Git 버전 관리

## 🎨 디자인 시스템

ScreenshotDrag는 **Tailwind CSS Sky/Blue** 팔레트 기반의 모던한 디자인 시스템을 사용합니다.

### 브랜드 컬러
- **Primary**: `#3B82F6` (Blue-500) - 주요 버튼
- **Primary Hover**: `#2563EB` (Blue-600)
- **Success**: `#10B981` (Emerald-500) - 연속 캡처
- **Background**: `#FAFAFA` - 메인 배경
- **Surface**: `#FFFFFF` - 카드/패널
- **Border**: `#E8EAED` - 구분선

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

### ✅ 드래그 앤 드롭 테스트 (완료 ✅)
- [x] 썸네일을 파일 탐색기에 드롭 → 파일 생성
- [x] 썸네일을 크롬에 드롭 → 이미지 삽입
- [x] 썸네일을 워드/파워포인트에 드롭 → 이미지 삽입
- [x] 썸네일을 텔레그램/카카오톡에 드롭 → 이미지 전송
- [ ] 썸네일을 슬랙/디스코드에 드롭 → 이미지 전송 (확장 예정)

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
