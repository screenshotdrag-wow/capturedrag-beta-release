# Changelog

## 1.7.0 (2025-01-XX)

### 핵심 변경사항

#### 멀티 캡쳐 모드 개선
- **기존 썸네일 보존 기능**: 멀티 캡쳐 모드 취소 시(ESC/X 버튼) 기존에 있던 썸네일은 유지하고, 멀티 캡쳐 모드에서 새로 추가된 썸네일만 삭제
- 멀티 캡쳐 시작 시점의 썸네일 개수를 기록하여 취소 시 정확히 해당 개수 이후의 썸네일만 제거

#### UI/UX 개선
- **피드백 성공 팝업**: "Your feedback helps us..." 텍스트 제거 및 전체 텍스트 스타일 정리
- **리미트 팝업 수정**: 
  - 무료 버전 한도 안내 "8 screenshots" → "3 captures"로 변경
  - Pro 혜택에 "Continuous updates (Pro user feedback integration)" 추가
  - Settings 창 Pro Features 섹션에도 동일 내용 반영
- **작업 표시줄 JumpList**: 시스템 트레이 메뉴와 일치하도록 "Open", "New capture"만 표시

#### 파일 관리 개선
- **파일명 규칙 단순화**: `Screenshot_{reverseTimestamp}_{yyyyMMdd_HHmmss}.png` → `Screenshot_{yyyyMMdd_HHmmss}.png`
  - 예시: `Screenshot_20241021_153042.png`
- **기본 저장 폴더 변경**: 
  - 이전: `LocalApplicationData\CaptureDrag`
  - 변경: `Pictures\CaptureDrag`
  - 국제화 대응: `Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)` 사용
  - 한국어(내 사진), 독일어(Bilder) 등 모든 언어 설정에서 정상 작동

#### 기술적 개선
- **국제화 지원 강화**: 하드코딩된 경로 제거, Windows API 기반 경로 사용
- **안정성 향상**: 예외 처리 및 에러 핸들링 개선

### 버그 수정
- 멀티 캡쳐 취소 시 모든 썸네일이 삭제되던 문제 해결
- 호버 타이머 정리 로직 개선
- 선택 상태 관리 개선

### 코드 품질
- 불필요한 reverseTimestamp 계산 제거
- 폴더 경로 처리 코드 중복 제거 및 통합

---

## 1.5.0 (2025-10-30)

### 핵심 변경사항
- 멀티캡쳐 툴바 UI/UX 대규모 개선
  - `Done (Enter)` 기본 액션, `Next Capture (Alt+D)` 보조 액션, `X (ESC)` 파괴적 액션의 시각적 위계 정립
  - 버튼 스타일 정리: Done(솔리드 블루), Next(고스트 블루), X(고스트 레드) 및 동일한 둥근 사각형 형태
  - 텍스트 클리핑 이슈 해결: `(Enter)`, `(ESC)`, 카운터 텍스트 폰트/패딩/마진 조정
  - 모드 선택(Area/Window/Full) 레이아웃 개선 및 가려짐 이슈 해결
  - `Next Capture` 첫 줄에 `Next Capture (current/max)` 표기, 둘째 줄에 `(Alt+D)` 표기
  - 툴바 썸네일 미리보기 스택 제거(산만함 해소)
  - `appicon10.png` 적용으로 Next Capture 아이콘 업데이트

- 멀티캡쳐 플로우 정교화
  - `Enter`=완료, `ESC`/`X`=취소로 명확 분리
  - 취소 시 세션 내 새로 추가된 캡처 자동 폐기
  - 툴바 카운터 및 메인창 최근 캡처 수 실시간 반영

- 썸네일 상호작용 개선
  - 연필/삭제 아이콘을 썸네일 내부로 이동, 호버 시 표시
  - 드래그 안정화: `CaptureMouse()`/`ReleaseMouseCapture()` 및 드래그 상태 플래그 적용
  - 드래그 중/선택된 썸네일은 호버 효과 잠금(의도치 않은 드롭 해제 방지)

- 성능 최적화
  - 썸네일 디코드 축소/캐시(`BitmapCache`) 적용으로 렌더링 비용 절감
  - 낮은 비용 스케일링 모드 적용, 픽셀 스냅/레이아웃 라운딩으로 잔 떨림 감소

- 기타
  - 크롬 브라우저 캡처시 2px 여백 문제 대응(검증 필요 항목으로 베타 범위 포함)
  - `app.manifest` DPI 설정 유지 + 프로젝트 속성으로 PerMonitorV2 지정

### 버그 수정
- `NextCaptureButton` 가시성 이슈(`Background="{x:Null}"`) 제거
- 카운터 이동 후 참조명 불일치(`ToolbarCountText` → `CounterText`) 수정
- 연속 캡처 취소 시 썸네일 저장되는 문제 해결(세션 취소 플래그/개수 추적)
- 버튼 텍스트/카운터 클리핑 지속 이슈 다수 해결(Height/Padding/Margin/Font 크기 조정)

### 코드 품질
- 경고 정리: nullability, 미사용 필드 제거
- 고 DPI 경고(WFAC010) 억제 및 HighDpiMode 설정

### 업그레이드 가이드
- 멀티 모니터/배율 환경에서 툴바 위치/선택 영역 및 크롬 2px 여백 재확인 권장
- 단축키: `Alt+D`, `Enter`, `ESC` 포커스 전환 상황 포함 테스트 권장
- 썸네일 20장 이상 시 스크롤/호버/드래그 성능 확인 권장

