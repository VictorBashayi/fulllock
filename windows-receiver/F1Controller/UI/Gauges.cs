using System.Windows;
using System.Windows.Media;

namespace F1Controller.UI;

/// <summary>A bar from 0 to 1, filled from the left, or from the right with FromRight.</summary>
public sealed class Meter : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(double), typeof(Meter),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public Brush? Fill { get; set; }
    public Brush? Track { get; set; }
    public bool FromRight { get; set; }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight, r = h / 2;
        if (Track != null) dc.DrawRoundedRectangle(Track, null, new Rect(0, 0, w, h), r, r);
        double filled = Math.Clamp(Value, 0, 1) * w;
        if (filled <= 0) return;
        filled = Math.Max(filled, Math.Min(h, w)); // never thinner than its round ends
        dc.DrawRoundedRectangle(Fill, null, new Rect(FromRight ? w - filled : 0, 0, filled, h), r, r);
    }
}

/// <summary>The arc from FullLock's icon, lock to lock, lit from the middle to where the steering is (-1 to 1).</summary>
public sealed class SteerArc : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(double), typeof(SteerArc),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public double Rise { get; set; } = 40;
    public double Thickness { get; set; } = 6;
    public Brush? Lit { get; set; }
    public Brush? Track { get; set; }

    protected override Size MeasureOverride(Size available) =>
        new(double.IsInfinity(available.Width) ? 200 : available.Width, Rise + Thickness);

    protected override void OnRender(DrawingContext dc)
    {
        double chord = ActualWidth - Thickness;
        if (chord <= 0) return;
        double radius = (chord * chord / 4 + Rise * Rise) / (2 * Rise), lockAngle = Math.Asin(Math.Min(1, chord / 2 / radius));
        var centre = new Point(ActualWidth / 2, Thickness / 2 + radius);

        Point At(double a) => new(centre.X + radius * Math.Sin(a), centre.Y - radius * Math.Cos(a));
        void Draw(Brush? brush, double from, double to)
        {
            var pen = new Pen(brush, Thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            pen.Freeze();
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(At(from), false, false);
                c.ArcTo(At(to), new Size(radius, radius), 0, false, SweepDirection.Clockwise, true, false);
            }
            g.Freeze();
            dc.DrawGeometry(null, pen, g);
        }

        Draw(Track, -lockAngle, lockAngle);
        double steer = Math.Clamp(Value, -1, 1) * lockAngle;
        if (Math.Abs(steer) > 0.001) Draw(Lit, Math.Min(0, steer), Math.Max(0, steer));
    }
}
