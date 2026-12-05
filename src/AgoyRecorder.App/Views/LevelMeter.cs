using System.Windows;
using System.Windows.Media;

namespace AgoyRecorder.App.Views;

/// <summary>A thin bar showing how loud a source is.</summary>
public sealed class LevelMeter : FrameworkElement
{
    const double Loud = 0.95;               // within 3 dB of the most that can be recorded

    public static readonly DependencyProperty LevelProperty = Property<double>(nameof(Level), 0.0);
    public static readonly DependencyProperty TrackProperty = Property<Brush?>(nameof(Track), null);
    public static readonly DependencyProperty FillProperty = Property<Brush?>(nameof(Fill), null);
    public static readonly DependencyProperty LoudFillProperty = Property<Brush?>(nameof(LoudFill), null);

    /// <summary>0 to 1.</summary>
    public double Level
    {
        get => (double)GetValue(LevelProperty);
        set => SetValue(LevelProperty, value);
    }

    public Brush? Track
    {
        get => (Brush?)GetValue(TrackProperty);
        set => SetValue(TrackProperty, value);
    }

    public Brush? Fill
    {
        get => (Brush?)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    public Brush? LoudFill
    {
        get => (Brush?)GetValue(LoudFillProperty);
        set => SetValue(LoudFillProperty, value);
    }

    static DependencyProperty Property<T>(string name, T initial) => DependencyProperty.Register(name, typeof(T),
        typeof(LevelMeter), new FrameworkPropertyMetadata(initial, FrameworkPropertyMetadataOptions.AffectsRender));

    protected override void OnRender(DrawingContext context)
    {
        double radius = ActualHeight / 2;
        context.DrawRoundedRectangle(Track, null, new Rect(0, 0, ActualWidth, ActualHeight), radius, radius);
        double width = ActualWidth * Math.Clamp(Level, 0, 1);
        if (width >= 1)
            context.DrawRoundedRectangle(Level < Loud ? Fill : LoudFill, null,
                new Rect(0, 0, Math.Max(width, ActualHeight), ActualHeight), radius, radius);
    }
}
