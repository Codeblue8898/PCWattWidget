using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace PCWattWidget;

public static class SparklineHelper
{
    public static void Render(Canvas canvas, IReadOnlyList<double> samples, System.Windows.Media.Color strokeColor)
    {
        canvas.Children.Clear();
        if (samples.Count < 2) return;

        double w = canvas.Width > 0 ? canvas.Width : canvas.ActualWidth;
        double h = canvas.Height > 0 ? canvas.Height : canvas.ActualHeight;
        if (w <= 4 || h <= 4) return;

        double minVal = samples.Min();
        double maxVal = samples.Max();
        double span = Math.Max(maxVal - minVal, 10.0);
        double floorVal = Math.Max(0, minVal - span * 0.15);
        double ceilVal = maxVal + span * 0.15;
        double range = Math.Max(ceilVal - floorVal, 1.0);

        var linePoints = new PointCollection();
        var fillPoints = new PointCollection { new System.Windows.Point(0, h) };

        int count = samples.Count;
        double stepX = w / Math.Max(count - 1, 1);

        for (int i = 0; i < count; i++)
        {
            double x = i * stepX;
            double norm = Math.Clamp((samples[i] - floorVal) / range, 0.0, 1.0);
            double y = h - (norm * (h - 4)) - 2;
            var pt = new System.Windows.Point(x, y);
            linePoints.Add(pt);
            fillPoints.Add(pt);
        }
        fillPoints.Add(new System.Windows.Point(w, h));

        var fillBrush = new LinearGradientBrush(
            System.Windows.Media.Color.FromArgb(70, strokeColor.R, strokeColor.G, strokeColor.B),
            System.Windows.Media.Color.FromArgb(0, strokeColor.R, strokeColor.G, strokeColor.B),
            90.0
        );
        fillBrush.Freeze();

        var strokeBrush = new SolidColorBrush(strokeColor);
        strokeBrush.Freeze();

        canvas.Children.Add(new Polygon
        {
            Points = fillPoints,
            Fill = fillBrush,
            IsHitTestVisible = false
        });

        canvas.Children.Add(new Polyline
        {
            Points = linePoints,
            Stroke = strokeBrush,
            StrokeThickness = 1.6,
            StrokeLineJoin = PenLineJoin.Round,
            IsHitTestVisible = false
        });
    }
}
