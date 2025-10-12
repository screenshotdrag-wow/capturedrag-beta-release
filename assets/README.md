# ScreenshotDrag Design Assets

이 폴더에는 ScreenshotDrag의 모든 디자인 에셋이 포함되어 있습니다.

## 📁 파일 구조

```
assets/
├── icon-master.svg         # 마스터 아이콘 (1024x1024)
├── icon-256.svg           # 256x256 아이콘
├── icon-48.svg            # 48x48 아이콘
├── icon-32.svg            # 32x32 아이콘
├── icon-16.svg            # 16x16 아이콘
├── og-image.svg           # 소셜 미디어 OG 이미지 (1200x630)
├── generate_icons.py      # PNG/ICO 변환 스크립트
└── README.md             # 이 파일
```

## 🎨 브랜드 컬러

ScreenshotDrag는 **Tailwind CSS Sky/Blue** 팔레트를 기반으로 합니다:

### Primary Colors (Sky Blue)
- **#0EA5E9** (Sky-500) - 주요 색상
- **#0284C7** (Sky-600) - 호버 상태
- **#38BDF8** (Sky-400) - 밝은 변형
- **#0369A1** (Sky-700) - 어두운 변형

### Secondary Colors (Blue)
- **#2563EB** (Blue-600) - 보조 색상
- **#1D4ED8** (Blue-700) - 호버 상태

### Background Colors (Slate)
- **#F8FAFC** (Slate-50) - 배경
- **#FFFFFF** - 표면
- **#E2E8F0** (Slate-200) - 테두리
- **#CBD5E1** (Slate-300) - 어두운 테두리

### Text Colors
- **#1E293B** (Slate-800) - 주요 텍스트
- **#64748B** (Slate-500) - 보조 텍스트
- **#94A3B8** (Slate-400) - 밝은 텍스트

## 🖼️ 아이콘 디자인 컨셉

### 주요 모티프
1. **점선 사각형** - 스크린샷 선택 영역
2. **드래그 화살표** - 드래그 앤 드롭 동작
3. **코너 핸들** - 조정 가능한 영역

### 디자인 원칙
- **심플함**: 과도한 디테일 없이 깔끔한 디자인
- **명확성**: 한눈에 기능을 알 수 있는 아이콘
- **일관성**: 모든 크기에서 동일한 컨셉 유지
- **현대적**: 그라디언트와 부드러운 곡선 사용

## 🔧 PNG/ICO 파일 생성하기

### 방법 1: Python 스크립트 사용 (권장)

#### 사전 준비
```bash
# 필요한 패키지 설치
python -m pip install cairosvg pillow
```

#### 실행
```bash
# assets 폴더에서 실행
python generate_icons.py
```

#### 생성되는 파일
- `../app.ico` - Windows 앱 아이콘 (16, 32, 48, 256 해상도 포함)
- `icon-16.png` - 16x16 PNG
- `icon-32.png` - 32x32 PNG
- `icon-48.png` - 48x48 PNG
- `icon-256.png` - 256x256 PNG
- `favicon-16x16.png` - 웹 파비콘 16x16
- `favicon-32x32.png` - 웹 파비콘 32x32
- `apple-touch-icon.png` - iOS 터치 아이콘 180x180

### 방법 2: 온라인 도구 사용

Python 설치가 어려운 경우:

1. **SVG → PNG 변환**
   - https://cloudconvert.com/svg-to-png
   - 각 SVG 파일을 해당 크기의 PNG로 변환

2. **PNG → ICO 변환**
   - https://convertio.co/png-ico/
   - 여러 PNG를 하나의 ICO로 결합

3. **추천 온라인 도구**
   - [CloudConvert](https://cloudconvert.com/) - 모든 포맷 지원
   - [Convertio](https://convertio.co/) - 빠른 변환
   - [IcoConverter](https://icoconvert.com/) - ICO 전문

### 방법 3: Inkscape 사용 (무료 데스크탑 앱)

1. [Inkscape 다운로드](https://inkscape.org/)
2. SVG 파일 열기
3. 파일 → 내보내기 → PNG 이미지
4. 원하는 크기 설정 후 내보내기

## 📱 웹사이트 에셋

### 파비콘 설치
`index.html` 의 `<head>` 섹션에 이미 포함되어 있습니다:

```html
<link rel="icon" type="image/png" sizes="32x32" href="assets/favicon-32x32.png">
<link rel="icon" type="image/png" sizes="16x16" href="assets/favicon-16x16.png">
<link rel="apple-touch-icon" sizes="180x180" href="assets/apple-touch-icon.png">
```

### OG Image (소셜 미디어)
`og-image.svg` 를 PNG로 변환하여 사용:

```html
<meta property="og:image" content="https://screenshotdrag.com/assets/og-image.png">
```

## 🎯 사용 예시

### WPF 앱에서 아이콘 사용
`ScreenshotDrag.csproj` 에서:
```xml
<ApplicationIcon>app.ico</ApplicationIcon>
```

### WPF 윈도우에서 아이콘 설정
```xaml
<Window Icon="/app.ico">
```

### XAML에서 브랜드 컬러 사용
```xaml
<Button Background="{StaticResource PrimaryBrush}" 
        Foreground="White">
    New Capture
</Button>
```

## 🔄 아이콘 업데이트 시

1. SVG 파일 수정
2. `generate_icons.py` 재실행
3. 빌드 폴더 정리 (`bin/`, `obj/` 삭제)
4. 프로젝트 리빌드

## 📊 아이콘 크기 가이드

| 용도 | 크기 | 파일 |
|------|------|------|
| Windows 앱 아이콘 (작업표시줄) | 16x16 | `icon-16.png` |
| Windows 앱 아이콘 (탐색기) | 32x32 | `icon-32.png` |
| Windows 앱 아이콘 (Alt+Tab) | 48x48 | `icon-48.png` |
| Windows 앱 아이콘 (고해상도) | 256x256 | `icon-256.png` |
| 웹 파비콘 | 16x16, 32x32 | `favicon-*.png` |
| iOS 터치 아이콘 | 180x180 | `apple-touch-icon.png` |
| 소셜 미디어 OG | 1200x630 | `og-image.png` |

## 🚀 빠른 시작

```bash
# 1. Python 패키지 설치
python -m pip install cairosvg pillow

# 2. 아이콘 생성
python assets/generate_icons.py

# 3. 프로젝트 빌드
dotnet build

# 완료! 🎉
```

## 📝 라이선스

이 디자인 에셋들은 ScreenshotDrag 프로젝트의 일부입니다.

---

**ScreenshotDrag** - Skip Ctrl C + V. Just drag it. 🚀

