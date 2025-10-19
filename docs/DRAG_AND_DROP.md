# ScreenshotDrag - 드래그 앤 드롭 지원 가이드

## 🎯 현재 지원하는 애플리케이션

### ✅ 완전 지원 (테스트 완료)
- **텔레그램** - 파일 전송 및 이미지 메시지
- **카카오톡** - 파일 전송
- **파일 탐색기** - 바탕화면, 폴더에 파일 드롭
- **크롬 웹브라우저** - 이미지 업로드, 드래그 앤 드롭
- **Microsoft PowerPoint** - 이미지 삽입
- **Microsoft Word** - 이미지 삽입

### 🔄 확장 예정
- Discord
- Slack
- VS Code
- Adobe Photoshop
- 기타 이미지 편집기

## 🔧 기술적 구현

### 핵심 성공 요인

#### 1. WinForms DataObject 사용
```csharp
// Windows Forms 네이티브 방식 사용 (WPF 대신)
var dataObject = new System.Windows.Forms.DataObject();
control.DoDragDrop(dataObject, System.Windows.Forms.DragDropEffects.Copy | 
                               System.Windows.Forms.DragDropEffects.Move | 
                               System.Windows.Forms.DragDropEffects.Link);
```

#### 2. 다중 데이터 형식 제공
```csharp
// 1. FileDrop (CF_HDROP) - 가장 중요!
var files = new System.Collections.Specialized.StringCollection();
files.Add(tempFile);
dataObject.SetFileDropList(files);

// 2. Image (CF_DIB/CF_BITMAP)
dataObject.SetImage(_currentBitmap);

// 3. PNG Stream
var pngStream = new MemoryStream();
_currentBitmap.Save(pngStream, System.Drawing.Imaging.ImageFormat.Png);
dataObject.SetData("PNG", pngStream);

// 4. Text (파일 경로)
dataObject.SetText(tempFile);
```

#### 3. 안정적인 임시 파일 생성
```csharp
// 여러 위치에서 시도하여 권한 문제 해결
var locations = new[] {
    (Path.Combine(Path.GetTempPath(), "ScreenshotDrag"), "Temp Directory"),
    (Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "Desktop"),
    (Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Documents")
};

// 고품질 PNG 인코더 사용
var encoder = new System.Drawing.Imaging.EncoderParameter(
    System.Drawing.Imaging.Encoder.Quality, 100L);
```

#### 4. 클린 비트맵 복사
```csharp
// 원본 비트맵의 새로운 복사본 생성으로 메모리 문제 해결
using var cleanBitmap = new System.Drawing.Bitmap(_currentBitmap);
```

## 📊 애플리케이션별 선호 형식

| 애플리케이션 | 주로 사용하는 형식 | 비고 |
|-------------|------------------|------|
| 텔레그램 | FileDrop + Image | 파일과 이미지 모두 지원 |
| 카카오톡 | FileDrop | 파일 전송 기능 활용 |
| 파일 탐색기 | FileDrop | 파일 시스템 표준 |
| 크롬/웹브라우저 | PNG Stream + FileDrop | 웹 표준 + 파일 업로드 |
| 파워포인트 | Image + FileDrop | 이미지 삽입 + 파일 첨부 |
| 워드 | Image + FileDrop | 이미지 삽입 + 파일 첨부 |

## 🚀 확장 전략

### 새로운 애플리케이션 지원 시

#### 1단계: 문제 분석
```csharp
// 디버그 로그로 어떤 형식이 요청되는지 확인
System.Diagnostics.Debug.WriteLine("=== Available Formats ===");
var formats = dataObject.GetFormats();
foreach (var format in formats)
{
    System.Diagnostics.Debug.WriteLine($"📋 {format}");
}
```

#### 2단계: 추가 형식 구현
```csharp
// 새로운 앱을 위한 추가 형식들
dataObject.SetData("FileGroupDescriptor", fileDescriptor);  // 가상 파일
dataObject.SetData("FileContents", fileContents);          // 파일 내용
dataObject.SetData("HTML Format", htmlData);              // HTML 이미지
dataObject.SetData("JFIF", jpegStream);                   // JPEG 형식
dataObject.SetData("image/jpeg", jpegStream);             // MIME 타입
dataObject.SetData("image/png", pngStream);               // PNG MIME 타입
dataObject.SetData("application/octet-stream", binaryData); // 바이너리
```

#### 3단계: 점진적 확장
```csharp
private void AddFormatForSpecificApp(string appName, System.Windows.Forms.DataObject dataObject)
{
    switch (appName)
    {
        case "Discord":
            // Discord 전용 형식 추가
            dataObject.SetData("image/png", pngStream);
            dataObject.SetData("application/octet-stream", binaryData);
            break;
        case "Slack":
            // Slack 전용 형식 추가
            dataObject.SetData("image/png", pngStream);
            dataObject.SetData("HTML Format", htmlData);
            break;
        case "VS Code":
            // VS Code 전용 형식 추가
            dataObject.SetData("text/uri-list", filePath);
            break;
    }
}
```

## 🔍 디버깅 도구

### 드래그 앤 드롭 디버깅
```csharp
// 어떤 형식이 설정되었는지 확인
System.Diagnostics.Debug.WriteLine("🎯 WinForms DataObject ready!");
var formats = dataObject.GetFormats();
foreach (var format in formats)
{
    System.Diagnostics.Debug.WriteLine($"📋 Format available: {format}");
}

// 임시 파일 상태 확인
if (File.Exists(tempFile))
{
    var fileInfo = new FileInfo(tempFile);
    System.Diagnostics.Debug.WriteLine($"📁 Temp file exists: {fileInfo.Length} bytes");
}
```

### 드롭 결과 확인
```csharp
System.Diagnostics.Debug.WriteLine($"=== Drag Complete: {effects} ===");
```

## 📝 작업 방식

1. **현재 코드 보존** ✅ - 성공한 코드는 그대로 유지
2. **새로운 앱 문제 발생 시** → 해당 앱 분석
3. **필요한 형식 추가** → 기존 코드에 점진적 추가
4. **테스트 및 검증** → 문제 해결 확인
5. **문서화** → 새로운 앱 지원 기록

## 💡 핵심 교훈

**"하나의 형식으로 모든 앱을 만족시킬 수 없다"**

각 애플리케이션마다 선호하는 드래그 앤 드롭 형식이 다르므로, **최대한 많은 형식을 제공**하는 것이 핵심입니다. 특히 **FileDrop 형식**이 Windows에서 가장 널리 지원되는 표준입니다.

---

## 📅 업데이트 이력

- **2025-10-17**: 초기 구현 완료
  - 텔레그램, 카카오톡, 파일 탐색기, 크롬, 파워포인트, 워드 지원 확인
  - WinForms DataObject + 다중 형식 방식으로 성공

---

*이 문서는 ScreenshotDrag 프로젝트의 드래그 앤 드롭 기능 개발 과정과 확장 계획을 기록합니다.*
