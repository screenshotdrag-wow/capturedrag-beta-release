# ScreenshotDrag 디자인 가이드

이 문서는 ScreenshotDrag 프로젝트의 전체 디자인 시스템과 의사결정 과정을 설명합니다.

## 📋 목차

1. [디자인 철학](#디자인-철학)
2. [브랜드 아이덴티티](#브랜드-아이덴티티)
3. [색상 시스템](#색상-시스템)
4. [아이콘 디자인](#아이콘-디자인)
5. [UI 컴포넌트](#ui-컴포넌트)
6. [웹사이트 디자인](#웹사이트-디자인)
7. [구현 가이드](#구현-가이드)

---

## 디자인 철학

### 핵심 가치
1. **단순함 (Simplicity)**: 복잡한 기능을 직관적으로
2. **속도 (Speed)**: 빠른 워크플로우, 불필요한 단계 제거
3. **명확성 (Clarity)**: 한눈에 이해되는 인터페이스

### 디자인 원칙
- **Ctrl+C/V를 넘어서**: 드래그 앤 드롭이라는 자연스러운 인터랙션
- **방해하지 않기**: 최소한의 UI, 필요할 때만 표시
- **일관성**: 모든 터치포인트에서 동일한 경험

---

## 브랜드 아이덴티티

### 브랜드 메시지
> **"Skip Ctrl C + V. Just drag it."**

이 메시지는:
- 기존 방식(Ctrl+C/V)의 불편함을 인식
- 더 나은 대안(드래그)을 제시
- 간결하고 행동 지향적

### 타겟 사용자
- 개발자, 디자이너, 콘텐츠 크리에이터
- 스크린샷을 자주 공유하는 사람
- 워크플로우 최적화에 관심 있는 사람

### 브랜드 톤
- **친근함**: 너무 기술적이지 않게
- **현대적**: 최신 디자인 트렌드 반영
- **프로페셔널**: 신뢰감 있는 도구

---

## 색상 시스템

### 컬러 팔레트 선택 이유
**Tailwind CSS Sky/Blue 팔레트**를 선택한 이유:
- 🌊 **신뢰감**: 파란색은 기술 제품에서 신뢰를 줌
- ✨ **상쾌함**: 하늘색(Sky)은 가볍고 현대적
- 🎯 **대비**: 흰 배경에서 명확하게 구분
- 🔧 **표준화**: Tailwind 팔레트는 잘 테스트된 색상 조합

### Primary Colors (Sky Blue)
```
#0EA5E9 (Sky-500)  - 주요 버튼, CTA
#0284C7 (Sky-600)  - 호버 상태
#38BDF8 (Sky-400)  - 밝은 강조
#0369A1 (Sky-700)  - 눌린 상태
```

**사용 예시**:
- 주요 액션 버튼 ("New Capture", "Download")
- 링크 색상
- 아이콘 그라디언트 시작 색

### Secondary Colors (Blue)
```
#2563EB (Blue-600)  - 보조 요소
#1D4ED8 (Blue-700)  - 어두운 변형
```

**사용 예시**:
- 그라디언트 종료 색
- 보조 강조
- 배지, 태그

### Neutral Colors (Slate)
```
#F8FAFC (Slate-50)   - 배경
#FFFFFF (White)      - 카드, 표면
#E2E8F0 (Slate-200)  - 테두리
#CBD5E1 (Slate-300)  - 어두운 테두리
#64748B (Slate-500)  - 보조 텍스트
#1E293B (Slate-800)  - 주요 텍스트
```

### 접근성 (Accessibility)
- **대비율**: 모든 텍스트는 WCAG AA 기준 충족
  - Primary (#0EA5E9) on White: 4.5:1 이상
  - Slate-800 (#1E293B) on White: 12:1
- **색맹 대응**: 색상만으로 정보 전달 금지
- **Focus States**: 키보드 네비게이션을 위한 명확한 포커스 표시

---

## 아이콘 디자인

### 컨셉
**"스크린샷 선택 영역 + 드래그 화살표"**

이 조합은:
- 앱의 핵심 기능 표현 (캡처 + 드래그)
- 직관적 이해 가능
- 다른 스크린샷 도구와 차별화

### 디자인 요소

#### 1. 점선 사각형 (Dashed Rectangle)
- **의미**: 스크린샷 선택 영역
- **스타일**: 둥근 모서리 (`rx="20"`), 흰색 점선
- **Dash 패턴**: `stroke-dasharray="40 30"` (적절한 간격)

#### 2. 코너 핸들 (Corner Handles)
- **의미**: 조정 가능한 영역
- **스타일**: 작은 원형 (`r="20"`), 흰색, 약간 투명
- **위치**: 사각형의 4 코너

#### 3. 드래그 화살표 (Drag Arrow)
- **의미**: 드래그 동작
- **스타일**: 굵은 선 (`stroke-width="24"`), 화살촉
- **방향**: 사각형에서 나와 오른쪽 아래로

#### 4. 궤적 (Motion Trail)
- **의미**: 움직임, 동적 느낌
- **스타일**: 얇은 점선, 반투명
- **효과**: 속도감 표현

### 크기별 최적화

#### 1024x1024 (Master)
- 모든 디테일 포함
- 반짝임 효과 (sparkles) 추가
- 복잡한 그라디언트

#### 256x256
- 주요 요소 유지
- 선 굵기 조정 (`stroke-width="4"`)
- 반짝임 효과 간소화

#### 48x48
- 핵심 요소만 (사각형 + 화살표)
- 선 굵기 증가 (`stroke-width="2"`)
- 디테일 최소화

#### 32x32, 16x16
- 매우 단순화
- 선명도 우선
- 점선 패턴 축소

### 기술 스펙

```svg
<!-- 그라디언트 -->
<linearGradient id="mainGradient" x1="0%" y1="0%" x2="100%" y2="100%">
  <stop offset="0%" style="stop-color:#0EA5E9" />
  <stop offset="100%" style="stop-color:#2563EB" />
</linearGradient>

<!-- 둥근 모서리 -->
<rect rx="20" /> <!-- 1024px -->
<rect rx="8" />  <!-- 256px -->
<rect rx="2" />  <!-- 48px -->
```

---

## UI 컴포넌트

### 버튼 스타일

#### Primary Button
```xaml
<Button Background="#0EA5E9" 
        Foreground="White"
        Padding="16,8"
        CornerRadius="6"
        FontWeight="SemiBold">
```

**특징**:
- 둥근 모서리 (6px)
- 그림자 효과
- 호버 시 약간 어두워짐
- 클릭 시 더 어두워짐

#### Secondary Button
```xaml
<Button Background="White" 
        Foreground="#1E293B"
        BorderBrush="#E2E8F0"
        BorderThickness="1"
        Padding="16,8"
        CornerRadius="6">
```

**특징**:
- 흰 배경 + 테두리
- 호버 시 배경 변경
- 덜 강조된 느낌

### 타이포그래피

#### 폰트 패밀리
```css
font-family: 'Inter', -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, sans-serif;
```

**선택 이유**:
- **Inter**: 가독성 좋은 현대적 폰트
- **Fallback**: 시스템 폰트로 호환성 보장

#### 폰트 크기
- **H1 (Hero Title)**: 96px (Desktop), 72px (Mobile)
- **H2 (Section Title)**: 48px
- **Body**: 14px
- **Small**: 12px

#### 폰트 굵기
- **Regular**: 400 - 본문
- **Medium**: 500 - 보조 텍스트
- **SemiBold**: 600 - 버튼, 강조
- **Bold**: 700 - 제목

---

## 웹사이트 디자인

### 레이아웃 구조

```
┌─────────────────────────┐
│   Hero Section          │  ← 아이콘 + 타이틀 + CTA
├─────────────────────────┤
│   How to Use (3 Steps)  │  ← 사용법 설명
├─────────────────────────┤
│   Key Features (Grid)   │  ← 주요 기능
├─────────────────────────┤
│   CTA Section           │  ← 다운로드 유도
├─────────────────────────┤
│   Footer                │  ← 링크, 저작권
└─────────────────────────┘
```

### Hero Section
- **목적**: 3초 안에 앱의 가치 전달
- **요소**:
  - Floating 아이콘 (부드러운 애니메이션)
  - 큰 타이틀 (그라디언트 텍스트)
  - 명확한 슬로건
  - 눈에 띄는 다운로드 버튼

### How to Use Section
- **3단계 카드**: 캡처 → 확인 → 드래그
- **시각적 구분**: 각 단계별 배지 색상
- **인터랙션**: 호버 시 카드 상승 효과

### Key Features Section
- **2열 그리드**: 6개 기능
- **아이콘 + 설명**: 이모지로 빠른 이해
- **카드 디자인**: 흰 배경 + 그림자

### CTA Section
- **강한 배경**: 그라디언트 (Sky → Blue)
- **대비되는 버튼**: 흰 배경
- **명확한 메시지**: 행동 유도

---

## 구현 가이드

### WPF 앱

#### 1. 브랜드 컬러 사용
```xaml
<!-- App.xaml에서 정의된 브러시 사용 -->
<Button Background="{StaticResource PrimaryBrush}"
        Foreground="White"
        Style="{StaticResource {x:Type Button}}">
    New Capture
</Button>
```

#### 2. 보조 스타일 사용
```xaml
<Button Style="{StaticResource SecondaryButton}"
        Content="Settings"/>
```

#### 3. 아이콘 표시
```xaml
<Window Icon="/app.ico">
```

### 웹사이트

#### 1. Tailwind 클래스
```html
<!-- Primary 버튼 -->
<a class="bg-gradient-to-r from-sky-500 to-blue-600 
          hover:from-sky-600 hover:to-blue-700 
          text-white px-12 py-6 rounded-2xl">
    Download
</a>
```

#### 2. 그라디언트 텍스트
```html
<h1 class="gradient-text">ScreenshotDrag</h1>

<style>
.gradient-text {
    background: linear-gradient(135deg, #0EA5E9 0%, #2563EB 100%);
    -webkit-background-clip: text;
    -webkit-text-fill-color: transparent;
}
</style>
```

#### 3. 애니메이션
```css
@keyframes float {
    0%, 100% { transform: translateY(0px); }
    50% { transform: translateY(-20px); }
}

.floating {
    animation: float 3s ease-in-out infinite;
}
```

### 아이콘 사용

#### Python으로 생성
```bash
python assets/generate_icons.py
```

#### 수동으로 SVG → PNG
1. 웹 브라우저에서 SVG 열기
2. 개발자 도구에서 요소 크기 확인
3. 스크린샷 또는 내보내기
4. PNG로 저장

#### 온라인 도구
- [CloudConvert](https://cloudconvert.com/svg-to-png)
- [Convertio](https://convertio.co/svg-ico/)

---

## 체크리스트

### 디자인 완료 확인
- [x] 브랜드 컬러 정의
- [x] 아이콘 디자인 (모든 크기)
- [x] WPF UI 스타일 적용
- [x] 웹사이트 레이아웃
- [x] 문서화

### 구현 확인
- [ ] `app.ico` 파일 생성
- [ ] 웹 파비콘 PNG 생성
- [ ] OG 이미지 PNG 생성
- [ ] 데모 영상 촬영
- [ ] GitHub 저장소 설정
- [ ] 웹사이트 배포

---

## 추가 자료

### 디자인 도구
- [Figma](https://figma.com/) - 디자인 편집
- [Inkscape](https://inkscape.org/) - SVG 편집 (무료)
- [SVGOMG](https://jakearchibald.github.io/svgomg/) - SVG 최적화

### 색상 도구
- [Tailwind Color Palette](https://tailwindcss.com/docs/customizing-colors)
- [Coolors](https://coolors.co/) - 팔레트 생성
- [WebAIM Contrast Checker](https://webaim.org/resources/contrastchecker/) - 대비 확인

### 폰트
- [Google Fonts - Inter](https://fonts.google.com/specimen/Inter)
- [Inter on GitHub](https://github.com/rsms/inter)

---

## 버전 히스토리

### v1.0 (2025-10-12)
- 초기 디자인 시스템 구축
- Sky/Blue 팔레트 선택
- 아이콘 디자인 완료
- 웹사이트 레이아웃 구현
- WPF 브랜드 스타일 적용

---

**ScreenshotDrag** - Skip Ctrl C + V. Just drag it. 🚀

Copyright © 2025 ScreenshotDrag. All rights reserved.

