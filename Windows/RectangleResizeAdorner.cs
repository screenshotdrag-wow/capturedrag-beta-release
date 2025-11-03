using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace ScreenshotDrag.Windows
{
    /// <summary>
    /// Rectangle 도형 주변에 4개 꼭짓점 핸들을 표시하고 리사이즈하는 Adorner
    /// </summary>
    public class RectangleResizeAdorner : Adorner
    {
        private VisualCollection _visuals;
        private Rectangle _adornedRectangle;
        private Canvas _parentCanvas;
        private const double HANDLE_SIZE = 12;
        private const double MIN_SIZE = 10; // 최소 크기
        
        // 4개 꼭짓점 핸들
        private Thumb _topLeftHandle = null!;
        private Thumb _topRightHandle = null!;
        private Thumb _bottomLeftHandle = null!;
        private Thumb _bottomRightHandle = null!;
        
        // 드래그 시작 시 원본 위치/크기 저장
        private double _originalLeft;
        private double _originalTop;
        private double _originalWidth;
        private double _originalHeight;
        
        public RectangleResizeAdorner(Rectangle adornedElement, Canvas parentCanvas) : base(adornedElement)
        {
            _adornedRectangle = adornedElement;
            _parentCanvas = parentCanvas;
            _visuals = new VisualCollection(this);
            
            // 4개 꼭짓점 핸들 생성
            CreateHandles();
        }
        
        private void CreateHandles()
        {
            // TopLeft 핸들
            _topLeftHandle = CreateHandle("TopLeft", Cursors.SizeNWSE);
            _visuals.Add(_topLeftHandle);
            
            // TopRight 핸들
            _topRightHandle = CreateHandle("TopRight", Cursors.SizeNESW);
            _visuals.Add(_topRightHandle);
            
            // BottomLeft 핸들
            _bottomLeftHandle = CreateHandle("BottomLeft", Cursors.SizeNESW);
            _visuals.Add(_bottomLeftHandle);
            
            // BottomRight 핸들
            _bottomRightHandle = CreateHandle("BottomRight", Cursors.SizeNWSE);
            _visuals.Add(_bottomRightHandle);
        }
        
        private Thumb CreateHandle(string position, Cursor cursor)
        {
            var handle = new Thumb
            {
                Width = HANDLE_SIZE,
                Height = HANDLE_SIZE,
                Cursor = cursor,
                Tag = position
            };
            
            // ✅ 멋진 스타일: 파란색 배경 + 흰색 테두리 + 둥근 모서리 + 그림자
            // Thumb의 Template을 설정하여 Border를 사용
            var template = new ControlTemplate(typeof(Thumb));
            var borderFactory = new FrameworkElementFactory(typeof(Border));
            borderFactory.SetValue(Border.BackgroundProperty, new SolidColorBrush(Color.FromRgb(59, 130, 246)));
            borderFactory.SetValue(Border.BorderBrushProperty, Brushes.White);
            borderFactory.SetValue(Border.BorderThicknessProperty, new Thickness(2));
            borderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(HANDLE_SIZE / 2));
            borderFactory.SetValue(Border.EffectProperty, new DropShadowEffect
            {
                Color = Colors.Black,
                Opacity = 0.3,
                ShadowDepth = 2,
                BlurRadius = 3
            });
            template.VisualTree = borderFactory;
            handle.Template = template;
            
            // ✅ 드래그 시작: 원본 위치/크기 저장 + 이동 모드 종료 + 최적화 적용
            handle.DragStarted += (s, e) =>
            {
                // EditorWindow의 이동 모드 종료 (리사이즈 모드 시작)
                var editorWindow = Application.Current.Windows.OfType<EditorWindow>().FirstOrDefault();
                if (editorWindow != null)
                {
                    editorWindow.EndRectangleMoveMode();
                }
                
                _originalLeft = Canvas.GetLeft(_adornedRectangle);
                _originalTop = Canvas.GetTop(_adornedRectangle);
                _originalWidth = _adornedRectangle.Width;
                _originalHeight = _adornedRectangle.Height;
                
                // NaN 체크
                if (double.IsNaN(_originalLeft)) _originalLeft = 0;
                if (double.IsNaN(_originalTop)) _originalTop = 0;
                
                // ✅ 최적화 2: BitmapCache 적용 (드래그 중 렌더링 부하 대폭 감소)
                _adornedRectangle.CacheMode = new BitmapCache();
                
                // ✅ 최적화 3: LowQuality로 전환 (드래그 중 속도 우선, 튀는 현상 방지)
                RenderOptions.SetBitmapScalingMode(_adornedRectangle, BitmapScalingMode.LowQuality);
                
                // ✅ 리사이즈 모드 시작 - 이벤트 처리하여 Rectangle 본체의 이동 이벤트와 충돌 방지
                e.Handled = true;
            };
            
            // ✅ 드래그 종료: 최적화 해제 (선명도 복원)
            handle.DragCompleted += (s, e) =>
            {
                // ✅ 최적화 2: BitmapCache 해제 (드래그 종료 후 선명도 복원)
                _adornedRectangle.CacheMode = null;
                
                // ✅ 최적화 3: NearestNeighbor로 전환 (드래그 종료 후 선명도 우선)
                RenderOptions.SetBitmapScalingMode(_adornedRectangle, BitmapScalingMode.NearestNeighbor);
                
                // Adorner도 다시 배치 (핸들 위치 업데이트)
                InvalidateArrange();
            };
            
            // 드래그 중: 실시간 리사이즈
            handle.DragDelta += (s, e) =>
            {
                HandleDragDelta(position, e.HorizontalChange, e.VerticalChange);
            };
            
            return handle;
        }
        
        /// <summary>
        /// 핸들 드래그 시 Rectangle 크기 및 위치 업데이트
        /// 반대편 꼭짓점은 고정, 드래그한 핸들 방향으로만 확대/축소
        /// </summary>
        private void HandleDragDelta(string position, double deltaX, double deltaY)
        {
            double newLeft = _originalLeft;
            double newTop = _originalTop;
            double newWidth = _originalWidth;
            double newHeight = _originalHeight;
            
            // ✅ 이미지 영역 경계 가져오기
            double imageWidth = 0;
            double imageHeight = 0;
            
            // EditorWindow에서 이미지 크기 가져오기
            if (_parentCanvas != null)
            {
                // EditorWindow 인스턴스를 찾아서 _workingBitmap 크기 가져오기
                var editorWindow = Application.Current.Windows.OfType<EditorWindow>().FirstOrDefault();
                if (editorWindow != null)
                {
                    // EditorWindow의 GetImageBounds 메서드 호출
                    var bounds = editorWindow.GetImageBounds();
                    imageWidth = bounds.Width;
                    imageHeight = bounds.Height;
                }
                else
                {
                    // Fallback: Canvas 크기 사용
                    imageWidth = _parentCanvas.ActualWidth > 0 ? _parentCanvas.ActualWidth : _parentCanvas.Width;
                    imageHeight = _parentCanvas.ActualHeight > 0 ? _parentCanvas.ActualHeight : _parentCanvas.Height;
                }
            }
            
            // 각 핸들 위치에 따라 반대편 꼭짓점 고정하면서 크기 조정
            switch (position)
            {
                case "TopLeft":
                    // 반대편: BottomRight 고정
                    // 왼쪽/위로 드래그하면 왼쪽과 위로 확대
                    newLeft = _originalLeft + deltaX;
                    newTop = _originalTop + deltaY;
                    newWidth = _originalWidth - deltaX;
                    newHeight = _originalHeight - deltaY;
                    break;
                    
                case "TopRight":
                    // 반대편: BottomLeft 고정
                    // 오른쪽/위로 드래그하면 오른쪽과 위로 확대
                    newTop = _originalTop + deltaY;
                    newWidth = _originalWidth + deltaX;
                    newHeight = _originalHeight - deltaY;
                    break;
                    
                case "BottomLeft":
                    // 반대편: TopRight 고정
                    // 왼쪽/아래로 드래그하면 왼쪽과 아래로 확대
                    newLeft = _originalLeft + deltaX;
                    newWidth = _originalWidth - deltaX;
                    newHeight = _originalHeight + deltaY;
                    break;
                    
                case "BottomRight":
                    // 반대편: TopLeft 고정
                    // 오른쪽/아래로 드래그하면 오른쪽과 아래로 확대
                    newWidth = _originalWidth + deltaX;
                    newHeight = _originalHeight + deltaY;
                    break;
            }
            
            // ✅ 최소 크기 보장
            if (newWidth < MIN_SIZE)
            {
                // 최소 크기 유지하면서 위치 조정
                if (position == "TopLeft" || position == "BottomLeft")
                {
                    newLeft = _originalLeft + _originalWidth - MIN_SIZE;
                }
                newWidth = MIN_SIZE;
            }
            
            if (newHeight < MIN_SIZE)
            {
                // 최소 크기 유지하면서 위치 조정
                if (position == "TopLeft" || position == "TopRight")
                {
                    newTop = _originalTop + _originalHeight - MIN_SIZE;
                }
                newHeight = MIN_SIZE;
            }
            
            // ✅ 이미지 영역 내부로 제한
            if (imageWidth > 0 && imageHeight > 0)
            {
                // 경계 체크 및 조정
                if (newLeft < 0)
                {
                    double adjustment = 0 - newLeft;
                    newLeft = 0;
                    if (position == "TopLeft" || position == "BottomLeft")
                    {
                        newWidth -= adjustment;
                    }
                }
                
                if (newTop < 0)
                {
                    double adjustment = 0 - newTop;
                    newTop = 0;
                    if (position == "TopLeft" || position == "TopRight")
                    {
                        newHeight -= adjustment;
                    }
                }
                
                if (newLeft + newWidth > imageWidth)
                {
                    double overflow = (newLeft + newWidth) - imageWidth;
                    newWidth -= overflow;
                    if (newWidth < MIN_SIZE) newWidth = MIN_SIZE;
                }
                
                if (newTop + newHeight > imageHeight)
                {
                    double overflow = (newTop + newHeight) - imageHeight;
                    newHeight -= overflow;
                    if (newHeight < MIN_SIZE) newHeight = MIN_SIZE;
                }
            }
            
            // ✅ Rectangle 업데이트 (최적화 4: Math.Round 적용 - 정수 좌표로 번쩍임 완전 방지)
            double roundedLeft = Math.Round(newLeft);
            double roundedTop = Math.Round(newTop);
            double roundedWidth = Math.Round(newWidth);
            double roundedHeight = Math.Round(newHeight);
            
            Canvas.SetLeft(_adornedRectangle, roundedLeft);
            Canvas.SetTop(_adornedRectangle, roundedTop);
            _adornedRectangle.Width = roundedWidth;
            _adornedRectangle.Height = roundedHeight;
            
            // ✅ (핵심) 도형과 핸들을 동일 프레임에 동시 업데이트 (튀는 현상 방지)
            UpdatePositionsForNewBounds(new Rect(roundedLeft, roundedTop, roundedWidth, roundedHeight));
        }
        
        /// <summary>
        /// 새 경계에 맞춰 핸들 위치를 즉시 업데이트 (도형과 동기화)
        /// </summary>
        public void UpdatePositionsForNewBounds(Rect bounds)
        {
            double width = bounds.Width;
            double height = bounds.Height;
            double halfSize = HANDLE_SIZE / 2;
            
            // ✅ 핸들 위치를 즉시 계산 및 배치 (동기화)
            _topLeftHandle.Arrange(new Rect(-halfSize, -halfSize, HANDLE_SIZE, HANDLE_SIZE));
            _topRightHandle.Arrange(new Rect(width - halfSize, -halfSize, HANDLE_SIZE, HANDLE_SIZE));
            _bottomLeftHandle.Arrange(new Rect(-halfSize, height - halfSize, HANDLE_SIZE, HANDLE_SIZE));
            _bottomRightHandle.Arrange(new Rect(width - halfSize, height - halfSize, HANDLE_SIZE, HANDLE_SIZE));
            
            // ✅ 강제 레이아웃 업데이트 (동일 프레임에 렌더링 보장)
            InvalidateMeasure();
            InvalidateVisual();
            InvalidateArrange();
        }
        
        protected override Size ArrangeOverride(Size finalSize)
        {
            // ✅ 도형의 실제 크기 가져오기 (정수 좌표로 반올림)
            double width = _adornedRectangle.ActualWidth > 0 ? _adornedRectangle.ActualWidth : _adornedRectangle.Width;
            double height = _adornedRectangle.ActualHeight > 0 ? _adornedRectangle.ActualHeight : _adornedRectangle.Height;
            
            // ✅ 정수 좌표로 반올림 (튀는 현상 방지)
            width = Math.Round(width);
            height = Math.Round(height);
            
            double halfSize = HANDLE_SIZE / 2;
            
            // 각 핸들 위치 계산 (정수 좌표 사용)
            _topLeftHandle.Arrange(new Rect(-halfSize, -halfSize, HANDLE_SIZE, HANDLE_SIZE));
            _topRightHandle.Arrange(new Rect(width - halfSize, -halfSize, HANDLE_SIZE, HANDLE_SIZE));
            _bottomLeftHandle.Arrange(new Rect(-halfSize, height - halfSize, HANDLE_SIZE, HANDLE_SIZE));
            _bottomRightHandle.Arrange(new Rect(width - halfSize, height - halfSize, HANDLE_SIZE, HANDLE_SIZE));
            
            return finalSize;
        }
        
        protected override int VisualChildrenCount => _visuals.Count;
        
        protected override Visual GetVisualChild(int index)
        {
            return _visuals[index];
        }
    }
}

