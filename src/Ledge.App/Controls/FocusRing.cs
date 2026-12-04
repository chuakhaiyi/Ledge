namespace Ledge.App.Controls;

using System.Windows;
using System.Windows.Media;

/// <summary>Dotted keyboard-focus ring drawn with the same rounded shape as <see cref="ContinuousSurface"/>.</summary>
public sealed class FocusRing : FrameworkElement
{
    public static readonly DependencyProperty CornerRadiusProperty = DependencyProperty.Register(
        nameof(CornerRadius), typeof(double), typeof(FocusRing), new FrameworkPropertyMetadata(15d, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
        nameof(Stroke), typeof(Brush), typeof(FocusRing), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public double CornerRadius { get => (double)GetValue(CornerRadiusProperty); set => SetValue(CornerRadiusProperty, value); }
    public Brush? Stroke { get => (Brush?)GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        if (Stroke == null || ActualWidth < 4 || ActualHeight < 4) return;
        var pen = new Pen(Stroke, 2) { DashStyle = new DashStyle([1, 1], 0), DashCap = PenLineCap.Flat };
        dc.DrawGeometry(null, pen, ContinuousSurface.Outline(new Rect(1, 1, ActualWidth - 2, ActualHeight - 2), CornerRadius));
    }
}
