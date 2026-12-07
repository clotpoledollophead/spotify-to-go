using System;
using System.Windows;
using System.Windows.Media;

namespace SpotifyToGo;

// A distance-based perimeter avoids the uneven timing of angle-based oval rings.
public sealed class CapsuleProgress : FrameworkElement
{
    public static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
        nameof(Progress), typeof(double), typeof(CapsuleProgress),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty AccentProperty = DependencyProperty.Register(
        nameof(Accent), typeof(Brush), typeof(CapsuleProgress),
        new FrameworkPropertyMetadata(Brushes.Teal, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Progress { get => (double)GetValue(ProgressProperty); set => SetValue(ProgressProperty, value); }
    public Brush Accent { get => (Brush)GetValue(AccentProperty); set => SetValue(AccentProperty, value); }
    private const double Thickness = 2.5;
    private const double Inset = 1.5;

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
