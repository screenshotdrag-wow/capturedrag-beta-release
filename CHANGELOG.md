# Changelog

## [1.5.2] - 2025-01-27

### 🔧 개선사항 (Improvements)

#### UI/UX 개선
- 메인 윈도우 UI 레이아웃 최적화
- 캡처 툴바 인터페이스 개선
- 에디터 윈도우 사용성 향상

#### 성능 최적화
- 빌드 경고 해결 및 코드 정리
- 메모리 사용량 최적화
- 드래그 앤 드롭 성능 개선

### 🐛 버그 수정 (Bug Fixes)

- 사용되지 않는 변수 정리
- 빌드 경고 해결
- UI 렌더링 최적화

---

## [1.5.1] - 2025-10-26

### 🎉 새로운 기능 (New Features)

#### 다중 캡처 모드 지원
- **영역 캡처 (Area Capture)**: 마우스로 원하는 영역을 선택하여 캡처
- **전체 화면 캡처 (Full Screen Capture)**: 전체 화면을 즉시 캡처
- **창 캡처 (Window Capture)**: 마우스 호버로 창을 선택하여 캡처
  - 실시간 창 감지 및 하이라이트
  - 멀티 모니터 완벽 지원
  - 2단계 창 감지 로직으로 정확한 창 선택
  - Z-Order 해결로 겹친 창도 정확하게 선택

#### 모드 선택 UI
- 메인 윈도우에 캡처 모드 선택 라디오 버튼 추가
- 멀티 캡처 툴바에서 실시간 모드 전환 가능
- 선택한 모드가 싱글/멀티 캡처 모두에 적용

#### 멀티 캡처 개선
- 첫 번째 캡처부터 선택한 모드로 시작
- 각 캡처마다 다른 모드 선택 가능
- 창 캡처 후에도 멀티 캡처 모드 유지

### 🔧 개선사항 (Improvements)

#### 창 캡처 최적화
- `WindowFromPoint` + `GetAncestor` API를 사용한 정확한 창 감지
- `EnumWindows`로 사전 필터링된 캡처 가능 창 목록 생성
- 시스템 창, 최소화 창, 숨겨진 창 자동 필터링
- 투명 오버레이가 캡처 이미지에 포함되지 않도록 타이밍 조정

#### UI/UX 개선
- 창 선택 오버레이에 파란색 하이라이트 및 안내 문구 추가
- 마우스 커서가 창 내부일 때 십자 모양으로 변경
- 캡처 모드별 직관적인 아이콘 및 한글 레이블

### 🐛 버그 수정 (Bug Fixes)

- 창 캡처 시 썸네일 중복 저장 문제 해결 (이벤트 버블링 방지)
- 멀티 캡처 시 첫 캡처가 항상 영역 캡처로 시작되던 문제 해결
- 멀티 캡처 모드에서 창 캡처 후 툴바가 사라지던 문제 해결
- 메인 윈도우 모드 선택이 멀티 캡처에만 적용되던 문제 해결

### 📋 기술적 세부사항 (Technical Details)

#### 새로운 파일
- `Windows/WindowSelectorOverlay.xaml`: 창 선택 오버레이 UI
- `Windows/WindowSelectorOverlay.xaml.cs`: 창 감지 및 선택 로직

#### 수정된 파일
- `Windows/MainWindow.xaml`: 캡처 모드 선택 UI 추가
- `Windows/MainWindow.xaml.cs`: 
  - `CaptureMode` enum 추가 (Area, FullScreen, Window)
  - `UpdateCaptureModeFromRadioButtons()` 메서드 추가
  - `StartFullScreenCapture()`, `StartWindowCapture()` 구현
  - `OnWindowSelected()`, `OnWindowCaptured()` 멀티 캡처 모드 지원
- `Windows/CaptureToolbarWindow.xaml`: 모드 선택 라디오 버튼 추가
- `Windows/CaptureToolbarWindow.xaml.cs`: 
  - `GetCurrentCaptureMode()`, `SetCaptureMode()` 메서드 추가
  - 툴바와 메인 윈도우 간 모드 동기화

#### Windows API 활용
- `WindowFromPoint`: 마우스 위치의 최상위 창 감지
- `GetAncestor`: 자식 창의 최상위 부모 창 찾기
- `EnumWindows`: 모든 최상위 창 열거
- `DwmGetWindowAttribute`: 숨겨진 UWP 앱 필터링
- `PrintWindow`: 창 내용 정확하게 캡처
- `Graphics.CopyFromScreen`: 화면 영역 캡처

### 📚 사용 방법

#### 싱글 캡처
1. 메인 윈도우에서 원하는 캡처 모드 선택 (영역/전체/창)
2. "Capture" 버튼 클릭 또는 `Win+Shift+S`
3. 선택한 모드로 캡처 진행

#### 멀티 캡처
1. 메인 윈도우에서 원하는 캡처 모드 선택
2. "Multi-Capture" 버튼 클릭
3. 첫 번째 캡처 완료 후 툴바 등장
4. 툴바에서 모드 변경 가능
5. "Next Capture" 버튼 또는 `Alt+D`로 계속 캡처

#### 창 캡처
1. 창 모드 선택 후 캡처 시작
2. 마우스를 원하는 창 위로 이동 (파란색 하이라이트 표시)
3. 클릭하여 해당 창 캡처
4. 우클릭 또는 ESC로 취소

---

## 이전 버전

이전 버전의 변경사항은 Git 히스토리를 참조하세요.

