using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;

namespace SpotifyToGo;

// A distance-based perimeter avoids the uneven timing of angle-based oval rings.
public sealed class CapsuleProgress : FrameworkElement
{
    public static readonly DependencyProperty CanSeekProperty = DependencyProperty.Register(
        nameof(CanSeek), typeof(bool), typeof(CapsuleProgress), new PropertyMetadata(false, (owner, _) =>
        {
            var ring = (CapsuleProgress)owner;
            ring.Focusable = ring.CanSeek;
            ring.Cursor = ring.CanSeek ? Cursors.Hand : Cursors.Arrow;
            if (!ring.CanSeek) ring.CancelSeek();
        }));
    public static readonly DependencyProperty DurationSecondsProperty = DependencyProperty.Register(
        nameof(DurationSeconds), typeof(double), typeof(CapsuleProgress), new PropertyMetadata(0d));
    public static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
        nameof(Progress), typeof(double), typeof(CapsuleProgress),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty AccentProperty = DependencyProperty.Register(
        nameof(Accent), typeof(Brush), typeof(CapsuleProgress),
        new FrameworkPropertyMetadata(Brushes.Teal, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Progress { get => (double)GetValue(ProgressProperty); set => SetValue(ProgressProperty, value); }
    public Brush Accent { get => (Brush)GetValue(AccentProperty); set => SetValue(AccentProperty, value); }
    public bool CanSeek { get => (bool)GetValue(CanSeekProperty); set => SetValue(CanSeekProperty, value); }
    public double DurationSeconds { get => (double)GetValue(DurationSecondsProperty); set => SetValue(DurationSecondsProperty, value); }
    public bool IsSeeking { get; private set; }
    public event Action? SeekStarted;
    public event Action<double>? SeekPreview;
    public event Action<double>? SeekRequested;
    public event Action? SeekCanceled;
    private const double Thickness = 2.5;
    private const double Inset = 1.5;

    internal readonly record struct Projection(double Fraction, double Distance);
    internal static Projection Project(double width, double height, Point pointer)
    {
        if (width < height || height <= 3 || !double.IsFinite(pointer.X) || !double.IsFinite(pointer.Y))
            return new Projection(0, double.PositiveInfinity);
        var radius = (height - 3) / 2;
        var straight = width - height;
        var arc = Math.PI * radius;
        var perimeter = 2 * straight + 2 * arc;
        var left = Inset + radius;
        var right = width - Inset - radius;
        var topX = Math.Clamp(pointer.X, left, right);
        var best = new Projection(0, double.PositiveInfinity);
        void Consider(Point point, double distanceAlong)
        {
            var distance = (point - pointer).Length;
            if (distance < best.Distance) best = new Projection(Math.Clamp(distanceAlong / perimeter, 0, 1), distance);
        }
        var topDistance = topX - width / 2;
        Consider(new Point(topX, Inset), topDistance < 0 ? perimeter + topDistance : topDistance);
        Consider(new Point(topX, height - Inset), straight / 2 + arc + right - topX);
        var rightAngle = pointer.X < right ? (pointer.Y >= height / 2 ? Math.PI / 2 : -Math.PI / 2)
            : Math.Atan2(pointer.Y - height / 2, pointer.X - right);
        Consider(new Point(right + radius * Math.Cos(rightAngle), height / 2 + radius * Math.Sin(rightAngle)), straight / 2 + (rightAngle + Math.PI / 2) * radius);
        var leftAngle = pointer.X > left ? (pointer.Y >= height / 2 ? Math.PI / 2 : Math.PI * 1.5)
            : Math.Atan2(pointer.Y - height / 2, pointer.X - left);
        if (leftAngle < 0) leftAngle += Math.PI * 2;
        Consider(new Point(left + radius * Math.Cos(leftAngle), height / 2 + radius * Math.Sin(leftAngle)), straight / 2 + arc + straight + (leftAngle - Math.PI / 2) * radius);
        return best;
    }

    protected override HitTestResult? HitTestCore(PointHitTestParameters parameters) =>
        CanSeek && Project(ActualWidth, ActualHeight, parameters.HitPoint).Distance <= 5
            ? new PointHitTestResult(this, parameters.HitPoint) : null;

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (!CanSeek) return;
        e.Handled = true;
        Focus();
        IsSeeking = true;
        SeekStarted?.Invoke();
        CaptureMouse();
        PreviewPointer(e.GetPosition(this));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!CanSeek) return;
        var point = e.GetPosition(this);
        if (IsSeeking) { e.Handled = true; PreviewPointer(point); }
        else ToolTip = $"Seek to {PlaybackMath.Format(TimeSpan.FromSeconds(Project(ActualWidth, ActualHeight, point).Fraction * DurationSeconds))} · drag the ring";
    }

    private void PreviewPointer(Point point)
    {
        Progress = Project(ActualWidth, ActualHeight, point).Fraction;
        SeekPreview?.Invoke(Progress);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (!IsSeeking) return;
        e.Handled = true;
        PreviewPointer(e.GetPosition(this));
        IsSeeking = false;
        ReleaseMouseCapture();
        SeekRequested?.Invoke(Progress);
    }

    public void CancelSeek()
    {
        if (!IsSeeking) return;
        IsSeeking = false;
        ReleaseMouseCapture();
        SeekCanceled?.Invoke();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e) { CancelSeek(); base.OnLostMouseCapture(e); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && IsSeeking) { CancelSeek(); e.Handled = true; return; }
        if (!CanSeek || DurationSeconds <= 0) return;
        var step = (Keyboard.Modifiers.HasFlag(ModifierKeys.Control) ? 15 : 5) / DurationSeconds;
        var target = e.Key switch { Key.Left => Progress - step, Key.Right => Progress + step, Key.Home => 0, Key.End => 1, _ => double.NaN };
        if (double.IsNaN(target)) return;
        e.Handled = true;
        RequestSeek(Math.Clamp(target, 0, 1));
    }

    internal void RequestSeek(double value)
    {
        if (!CanSeek || !double.IsFinite(value)) return;
        SeekStarted?.Invoke();
        Progress = Math.Clamp(value, 0, 1);
        SeekPreview?.Invoke(Progress);
        SeekRequested?.Invoke(Progress);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new ProgressAutomationPeer(this);
    private sealed class ProgressAutomationPeer(CapsuleProgress owner) : FrameworkElementAutomationPeer(owner), IRangeValueProvider
    {
        public bool IsReadOnly => !owner.CanSeek;
        public double Minimum => 0;
        public double Maximum => Math.Max(0, owner.DurationSeconds);
        public double SmallChange => 5;
        public double LargeChange => 15;
        public double Value => owner.Progress * Maximum;
        public void SetValue(double value)
        {
            if (IsReadOnly || !double.IsFinite(value) || value < Minimum || value > Maximum) throw new InvalidOperationException("Seeking is unavailable or out of range.");
            owner.Dispatcher.Invoke(() => owner.RequestSeek(Maximum > 0 ? value / Maximum : 0));
        }
        public override object? GetPattern(PatternInterface patternInterface) => patternInterface == PatternInterface.RangeValue ? this : base.GetPattern(patternInterface);
        protected override string GetClassNameCore() => "SongProgress";
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Slider;
    }

    internal static Point PointOnPerimeter(double width, double height, double fraction)
    {
        var radius = Math.Max(0, (height - Inset * 2) / 2);
        var straight = Math.Max(0, width - height);
        var halfStraight = straight / 2;
        var arc = Math.PI * radius;
        var distance = Math.Clamp(fraction, 0, 1) * (2 * straight + 2 * arc);
        if (distance <= halfStraight) return new Point(width / 2 + distance, Inset);
        distance -= halfStraight;
        if (distance <= arc)
        {
            var angle = radius > 0 ? distance / radius - Math.PI / 2 : 0;
            return new Point(width - Inset - radius + radius * Math.Cos(angle), height / 2 + radius * Math.Sin(angle));
        }
        distance -= arc;
        if (distance <= straight) return new Point(width - Inset - radius - distance, height - Inset);
        distance -= straight;
        if (distance <= arc)
        {
            var angle = radius > 0 ? distance / radius + Math.PI / 2 : 0;
            return new Point(Inset + radius + radius * Math.Cos(angle), height / 2 + radius * Math.Sin(angle));
        }
        return new Point(Inset + radius + distance - arc, Inset);
    }

    protected override void OnRender(DrawingContext drawing)
    {
        base.OnRender(drawing);
        Draw(drawing, ActualWidth, ActualHeight, Progress, Accent);
    }

    internal static void Draw(DrawingContext drawing, double width, double height, double value, Brush accent)
    {
        if (height <= Inset * 2 || width < height) return;
        var radius = (height - Inset * 2) / 2;
        var rect = new Rect(Inset, Inset, width - Inset * 2, height - Inset * 2);
        var trackColor = accent is SolidColorBrush solid ? solid.Color : Color.FromRgb(32, 41, 51);
        trackColor.A = 45;
        drawing.DrawRoundedRectangle(null, new Pen(new SolidColorBrush(trackColor), Thickness), rect, radius, radius);
        var progress = double.IsFinite(value) ? Math.Clamp(value, 0, 1) : 0;
        if (progress <= 0) return;
        var geometry = new StreamGeometry();
        using (var path = geometry.Open())
        {
            path.BeginFigure(PointOnPerimeter(width, height, 0), false, progress == 1);
            var perimeter = 2 * (width - height) + 2 * Math.PI * radius;
            var steps = Math.Max(1, (int)Math.Ceiling(perimeter * progress));
            for (var i = 1; i <= steps; i++) path.LineTo(PointOnPerimeter(width, height, progress * i / steps), true, false);
        }
        geometry.Freeze();
        var pen = new Pen(accent, Thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        drawing.DrawGeometry(null, pen, geometry);
    }
}
