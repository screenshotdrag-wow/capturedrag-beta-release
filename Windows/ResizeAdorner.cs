using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace ScreenshotDrag.Windows
{
    /// <summary>
    /// 텍스트 상자 주변에 8개의 리사이즈 핸들을 표시하는 Adorner
    /// </summary>
    public class ResizeAdorner : Adorner
    {
        private VisualCollection _visuals;
        private ResizeHandleCollection _handles;
        private UIElement _adornedElement;
        private const double HANDLE_SIZE = 8;
        private const double HANDLE_MARGIN = 4;

        public ResizeAdorner(UIElement adornedElement) : base(adornedElement)
        {
            _adornedElement = adornedElement;
            _visuals = new VisualCollection(this);
            _handles = new ResizeHandleCollection();

            // 8개 핸들 생성 (4개 모서리 + 4개 가장자리)
            CreateHandles();
        }

        private void CreateHandles()
        {
            // 모서리 핸들만 사용 (4개) - 가운데 핸들 제거
            _handles.Add(CreateHandle(ResizeHandlePosition.TopLeft, Cursors.SizeNWSE));
            _handles.Add(CreateHandle(ResizeHandlePosition.TopRight, Cursors.SizeNESW));
            _handles.Add(CreateHandle(ResizeHandlePosition.BottomLeft, Cursors.SizeNESW));
            _handles.Add(CreateHandle(ResizeHandlePosition.BottomRight, Cursors.SizeNWSE));

            // 가장자리 핸들 제거 (Top, Bottom, Left, Right)
        }

        private FrameworkElement CreateHandle(ResizeHandlePosition position, Cursor cursor)
        {
            var handle = new Rectangle
            {
                Width = HANDLE_SIZE,
                Height = HANDLE_SIZE,
                Fill = Brushes.White, // ✅ 흰색 핸들
                Stroke = Brushes.White,
                StrokeThickness = 1,
                Cursor = cursor,
                Tag = position
            };

            handle.MouseLeftButtonDown += (s, e) =>
            {
                // ✅ 핸들에서 마우스를 직접 캡처하여 다른 요소(특히 TextBox의 텍스트 선택) 간섭 방지
                handle.CaptureMouse();
                
                // ✅ 이벤트를 처리했음을 명시적으로 표시하여 TextBox로 전파되지 않도록 함
                e.Handled = true;
                
                // ✅ 리사이즈 시작 이벤트 발생 (핸들 참조 포함)
                // e.Handled = true 후에 호출하여 이벤트 전파 차단 후 이벤트 발생
                OnResizeStart?.Invoke(this, new ResizeStartEventArgs(position, e.GetPosition(this), handle));
                
                // ✅ 마우스 버튼을 눌러야만 리사이즈 시작 (클릭 없이 이동만으로는 시작되지 않음)
            };
            
            // ✅ 핸들에서 마우스 업 이벤트 처리 - 리사이즈 종료 신호
            handle.MouseLeftButtonUp += (s, e) =>
            {
                if (handle.IsMouseCaptured)
                {
                    handle.ReleaseMouseCapture();
                }
                // ✅ 리사이즈 종료를 위해 이벤트 전파 (EditorWindow에서 처리)
                e.Handled = true;
            };
            
            // ✅ 핸들에서 마우스가 벗어나면 캡처 해제 (안전장치)
            handle.MouseLeave += (s, e) =>
            {
                // 마우스 버튼이 눌려있지 않은 경우에만 해제
                if (handle.IsMouseCaptured && !handle.IsMouseDirectlyOver)
                {
                    // MouseLeftButtonUp이 호출되지 않을 경우를 대비한 안전장치
                    // 하지만 실제로는 MouseLeftButtonUp에서 해제해야 함
                }
            };

            _visuals.Add(handle);
            return handle;
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            var element = _adornedElement as FrameworkElement;
            if (element == null) return finalSize;

            double width = element.ActualWidth;
            double height = element.ActualHeight;

            // 각 핸들의 위치 계산
            foreach (var handle in _handles)
            {
                Point position = GetHandlePosition(handle.Tag as ResizeHandlePosition?, width, height);
                handle.Arrange(new Rect(position.X, position.Y, HANDLE_SIZE, HANDLE_SIZE));
            }

            return finalSize;
        }

        private Point GetHandlePosition(ResizeHandlePosition? position, double width, double height)
        {
            if (position == null) return new Point(0, 0);

            double halfSize = HANDLE_SIZE / 2;

            return position switch
            {
                ResizeHandlePosition.TopLeft => new Point(-halfSize, -halfSize),
                ResizeHandlePosition.TopRight => new Point(width - halfSize, -halfSize),
                ResizeHandlePosition.BottomLeft => new Point(-halfSize, height - halfSize),
                ResizeHandlePosition.BottomRight => new Point(width - halfSize, height - halfSize),
                ResizeHandlePosition.Top => new Point(width / 2 - halfSize, -halfSize),
                ResizeHandlePosition.Bottom => new Point(width / 2 - halfSize, height - halfSize),
                ResizeHandlePosition.Left => new Point(-halfSize, height / 2 - halfSize),
                ResizeHandlePosition.Right => new Point(width - halfSize, height / 2 - halfSize),
                _ => new Point(0, 0)
            };
        }

        protected override int VisualChildrenCount => _visuals.Count;

        protected override Visual GetVisualChild(int index)
        {
            return _visuals[index];
        }

        public event EventHandler<ResizeStartEventArgs>? OnResizeStart;
    }

    /// <summary>
    /// 리사이즈 핸들 위치 열거형
    /// </summary>
    public enum ResizeHandlePosition
    {
        TopLeft,
        TopRight,
        BottomLeft,
        BottomRight,
        Top,
        Bottom,
        Left,
        Right
    }

    /// <summary>
    /// 리사이즈 시작 이벤트 인자
    /// </summary>
    public class ResizeStartEventArgs : EventArgs
    {
        public ResizeHandlePosition Position { get; }
        public Point StartPoint { get; }
        public FrameworkElement? Handle { get; } // ✅ 핸들 참조 추가 (마우스 캡처 관리용)

        public ResizeStartEventArgs(ResizeHandlePosition position, Point startPoint, FrameworkElement? handle = null)
        {
            Position = position;
            StartPoint = startPoint;
            Handle = handle;
        }
    }

    /// <summary>
    /// 리사이즈 핸들 컬렉션
    /// </summary>
    public class ResizeHandleCollection : System.Collections.ObjectModel.Collection<FrameworkElement> { }
}
