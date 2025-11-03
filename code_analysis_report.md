# 코드 분석 리포트

## 📊 코드 줄 수 통계

### 주요 파일별 줄 수
- **EditorWindow.xaml.cs**: **4,966줄**
- **MainWindow.xaml.cs**: **7,710줄**
- **총계**: 약 **12,676줄**

---

## 🚫 사용되지 않는 Private 메서드

### EditorWindow.xaml.cs

1. **`EditorWindow_LocationChanged`** (라인 571-574)
   - 이벤트 핸들러로 등록되어 있지만 본문이 비어있음
   - 코드:
   ```csharp
   private void EditorWindow_LocationChanged(object? sender, EventArgs e)
   {
       // 창 위치 변경 시 처리 (필요 시 추가)
   }
   ```
   - **권장**: 제거하거나 실제 로직 추가
   - **상태**: 🟡 비어있는 메서드

### MainWindow.xaml.cs

**모든 private 메서드는 사용 중입니다.**

---

## 📦 사용되지 않는 Using 문

### EditorWindow.xaml.cs

1. **`System.ComponentModel`** (라인 3)
   - ❌ **사용되지 않음**
   - `SaveConfirmEditorCloseSetting`에서 간접 사용 안 함
   - **제거 권장**: 즉시 제거 가능

2. **`System.Drawing.Drawing2D`** (라인 5)
   - ✅ **사용됨** - `Graphics.FromImage`를 통해 간접 사용
   - 하지만 직접 Drawing2D 타입 사용은 안 됨
   - **상태**: 🟡 간접 사용 (Graphics 기본 품질 설정 사용)

3. **`System.Windows.Controls.Primitives`** (라인 11)
   - ❌ **사용되지 않음**
   - Popup은 `System.Windows.Controls.Popup`으로 직접 사용
   - **제거 권장**: 즉시 제거 가능

### MainWindow.xaml.cs

1. **`System.Windows.Media.TextFormatting`** (라인 12)
   - ❌ **사용되지 않음**
   - **제거 권장**: 즉시 제거 가능

2. **`System.Windows.Shell`** (라인 13)
   - ✅ **사용됨** - `JumpList`와 `JumpTask` 사용 (라인 896-926)
   - **유지 필요**

---

## ⚪ 사용되지 않는 변수 (회색 처리)

### EditorWindow.xaml.cs

**모든 변수는 사용 중입니다:**
- ✅ `_zoomCenter` - 줌 중심점 추적에 사용 (여러 곳에서 사용)
- ✅ `_currentPenPath` - 펜 그리기 경로 추적
- ✅ `_currentEraserPath` - 지우개 경로 추적

### MainWindow.xaml.cs

**모든 주요 변수는 사용 중입니다.**

---

## ✅ 최종 권장 정리 항목

### 즉시 제거 가능 (사용 안 됨)

1. **EditorWindow.xaml.cs**
   ```csharp
   // 라인 3 - 제거 가능
   using System.ComponentModel;
   
   // 라인 11 - 제거 가능
   using System.Windows.Controls.Primitives;
   ```

2. **MainWindow.xaml.cs**
   ```csharp
   // 라인 12 - 제거 가능
   using System.Windows.Media.TextFormatting;
   ```

3. **EditorWindow.xaml.cs**
   ```csharp
   // 라인 571-574 - 빈 메서드 제거 또는 로직 추가
   private void EditorWindow_LocationChanged(object? sender, EventArgs e)
   {
       // 창 위치 변경 시 처리 (필요 시 추가)
   }
   ```

### 유지 필요

1. **EditorWindow.xaml.cs**
   - `using System.Drawing.Drawing2D;` - Graphics 작업에서 간접 사용 (유지)
   
2. **MainWindow.xaml.cs**
   - `using System.Windows.Shell;` - JumpList 사용 중 (유지)

---

## 📈 코드 품질 평가

### 양호한 점
- ✅ 대부분의 메서드와 변수가 실제로 사용됨
- ✅ 이벤트 핸들러들이 적절히 연결됨
- ✅ 코드 구조가 명확함

### 개선 권장
- 🟡 빈 메서드 제거 또는 로직 추가
- 🟡 사용되지 않는 using 문 정리 (4개)
- 🟡 Drawing2D 네임스페이스 직접 사용 여부 재확인

---

## 📝 요약

- **총 코드 줄 수**: 12,676줄
- **사용되지 않는 using 문**: 4개 (제거 권장)
- **빈 메서드**: 1개 (제거 또는 로직 추가 권장)
- **사용되지 않는 변수**: 없음
- **전체 코드 품질**: 양호 ✅

