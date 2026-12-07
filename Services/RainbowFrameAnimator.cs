using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace ArcadeLeagueBridge;

/// <summary>Rotates a multi-stop rainbow gradient around the app's rounded neon frame.</summary>
internal sealed class RainbowFrameAnimator : IDisposable
{
    private readonly ConicGradientBrush _brush;
    private readonly Border _border;
    private readonly DispatcherTimer _timer;
    private double _angle;

    public RainbowFrameAnimator(Border border, double turnsPerSecond = 0.22)
    {
        _border = border;
        _brush = new ConicGradientBrush
        {
            Center = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
            Angle = 0,
            GradientStops =
            {
                // Matching end stops close the loop without a visible colour seam.
                new GradientStop(Color.Parse("#FF3D9A"), 0.00),
                new GradientStop(Color.Parse("#FF8C22"), 0.16),
                new GradientStop(Color.Parse("#36F078"), 0.36),
                new GradientStop(Color.Parse("#18DDF4"), 0.56),
                new GradientStop(Color.Parse("#286BFF"), 0.73),
                new GradientStop(Color.Parse("#B95BFF"), 0.88),
                new GradientStop(Color.Parse("#FF3D9A"), 1.00)
            }
        };
        border.BorderBrush = _brush;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
        _timer.Tick += (_, _) => Rotate(turnsPerSecond);
        _timer.Start();
        Rotate(turnsPerSecond);
    }

    private void Rotate(double turnsPerSecond)
    {
        _angle = (_angle + turnsPerSecond * 360 * _timer.Interval.TotalSeconds) % 360;
        _brush.Angle = _angle;
        // Explicitly invalidate the frame so the rotating brush repaints on every dispatcher tick.
        _border.InvalidateVisual();
    }

    public void Dispose() => _timer.Stop();
}
