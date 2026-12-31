using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PumpCharge.Controls;

public sealed class RoundedBorder : Decorator
{
    private static DependencyProperty Register<T>(string name, T value, FrameworkPropertyMetadataOptions options) =>
        DependencyProperty.Register(name, typeof(T), typeof(RoundedBorder),
            new FrameworkPropertyMetadata(value, options));

    public static readonly DependencyProperty FillProperty =
        Register<Brush?>(nameof(Fill), null, FrameworkPropertyMetadataOptions.AffectsRender);
    public static readonly DependencyProperty StrokeProperty =
        Register<Brush?>(nameof(Stroke), null, FrameworkPropertyMetadataOptions.AffectsRender);
    public static readonly DependencyProperty ThicknessProperty =
        Register(nameof(Thickness), 2.0, FrameworkPropertyMetadataOptions.AffectsRender);
    public static readonly DependencyProperty RadiusProperty =
        Register(nameof(Radius), 6.0, FrameworkPropertyMetadataOptions.AffectsRender);
    public static readonly DependencyProperty PaddingProperty =
        Register(nameof(Padding), new Thickness(), FrameworkPropertyMetadataOptions.AffectsMeasure);

    public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public Brush? Stroke { get => (Brush?)GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }
    public double Thickness { get => (double)GetValue(ThicknessProperty); set => SetValue(ThicknessProperty, value); }
    public double Radius { get => (double)GetValue(RadiusProperty); set => SetValue(RadiusProperty, value); }
    public Thickness Padding { get => (Thickness)GetValue(PaddingProperty); set => SetValue(PaddingProperty, value); }

    protected override Size MeasureOverride(Size available)
    {
        var (w, h) = (Padding.Left + Padding.Right, Padding.Top + Padding.Bottom);
        if (Child is null) return new Size(w, h);
        Child.Measure(new Size(Math.Max(0, available.Width - w), Math.Max(0, available.Height - h)));
        return new Size(Child.DesiredSize.Width + w, Child.DesiredSize.Height + h);
    }

    protected override Size ArrangeOverride(Size size)
    {
        Child?.Arrange(new Rect(
            Padding.Left, Padding.Top,
            Math.Max(0, size.Width - Padding.Left - Padding.Right),
            Math.Max(0, size.Height - Padding.Top - Padding.Bottom)));
        return size;
    }

    protected override void OnRender(DrawingContext dc)
    {
        var inset = Stroke is null ? 0 : Thickness / 2;
        var (w, h) = (ActualWidth - 2 * inset, ActualHeight - 2 * inset);
        if (w <= 0 || h <= 0) return;
        var pen = Stroke is null ? null : new Pen(Stroke, Thickness);
        dc.DrawRoundedRectangle(Fill, pen, new Rect(inset, inset, w, h), Radius, Radius);
    }
}
