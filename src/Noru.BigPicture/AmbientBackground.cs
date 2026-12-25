using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Noru.BigPicture;

/// <summary>
/// Slow lights and rising dots behind the interface (main window and Big Picture). Decoration must never compete with a
/// game or a stream: it only moves while its window is in front, at a low frame rate, and stays still without a GPU.
/// </summary>
public sealed class AmbientBackground : Canvas
{
    private const int FrameRate = 20;
    private const int DotsPerLayer = 9;

    private static bool _visibleSetting = true;
    private static bool _still;
    private static event EventHandler? SettingsChanged;

    /// <summary>The background setting is on; Big Picture also uses it for the art of the focused game.</summary>
    internal static bool ShowDecoration => _visibleSetting;
    internal static bool MotionAllowed => !_still && SystemParameters.ClientAreaAnimation;

    /// <summary>"Fundo animado" and "Reduzir animações" from Settings. Still: the lights stay, without moving.</summary>
    public static void Configure(bool visible, bool still)
    {
        (_visibleSetting, _still) = (visible, still);
        SettingsChanged?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>Gradient whose first and last colours tint the lights (the theme accent).</summary>
    public static readonly DependencyProperty PaletteProperty = DependencyProperty.Register(
        nameof(Palette), typeof(GradientBrush), typeof(AmbientBackground), new PropertyMetadata(null, (d, _) => ((AmbientBackground)d).Build()));

    public GradientBrush? Palette
    {
        get => (GradientBrush?)GetValue(PaletteProperty);
        set => SetValue(PaletteProperty, value);
    }

    private readonly List<AnimationClock> _clocks = [];
    private Window? _window;

    public AmbientBackground()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        IsVisibleChanged += (_, _) => Update();
        SizeChanged += (_, _) => Build();
    }

    /// <summary>True while something is actually moving.</summary>
    public bool IsRunning { get; private set; }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_window is not null) return;
        _window = Window.GetWindow(this);
        if (_window is not null)
        {
            _window.Activated += OnWindowChanged;
            _window.Deactivated += OnWindowChanged;
            _window.StateChanged += OnWindowChanged;
        }
        SettingsChanged += OnWindowChanged;
        Build();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        SettingsChanged -= OnWindowChanged;
        if (_window is not null)
        {
            _window.Activated -= OnWindowChanged;
            _window.Deactivated -= OnWindowChanged;
            _window.StateChanged -= OnWindowChanged;
            _window = null;
        }
        Clear();
    }

    private void OnWindowChanged(object? sender, EventArgs e) => Update();

    private void Update()
    {
        Opacity = _visibleSetting ? 1 : 0;
        var run = _visibleSetting && !_still && SystemParameters.ClientAreaAnimation && RenderCapability.Tier >> 16 >= 2
            && IsVisible && _window is { IsActive: true } && _window.WindowState != WindowState.Minimized;
        if (run == IsRunning) return;
        IsRunning = run;
        foreach (var clock in _clocks)
        {
            if (run) clock.Controller!.Resume();
            else clock.Controller!.Pause(); // a paused clock asks for no frames
        }
    }

    private void Clear()
    {
        foreach (var clock in _clocks) clock.Controller!.Remove();
        _clocks.Clear();
        Children.Clear();
        IsRunning = false;
    }

    private void Build()
    {
        Clear();
        double w = ActualWidth, h = ActualHeight;
        if (_window is null || w < 1 || h < 1) return;
        var stops = Palette?.GradientStops;
        var first = stops is { Count: > 0 } ? stops[0].Color : Color.FromRgb(0x7C, 0x5C, 0xFF);
        var second = stops is { Count: > 0 } ? stops[^1].Color : Color.FromRgb(0x3B, 0x82, 0xF6);

        var size = Math.Max(w, h);
        AddLight(first, 0.30, size * 0.85, w * 0.95, h * 0.02, -w * 0.22, h * 0.20, 23);
        AddLight(second, 0.24, size * 0.80, w * 0.12, h * 1.00, w * 0.24, -h * 0.18, 29);
        AddLight(first, 0.14, size * 0.55, w * 0.50, h * 0.55, w * 0.18, h * 0.22, 37);

        var random = new Random(7); // same sky every time: resizing does not reshuffle it
        AddDots(random, first, w, h, 1.1, 0.22, 95);
        AddDots(random, second, w, h, 1.6, 0.28, 70);
        AddDots(random, first, w, h, 2.2, 0.34, 52);
        Update();
    }

    private void AddLight(Color color, double opacity, double size, double centerX, double centerY, double driftX, double driftY, double seconds)
    {
        var fill = new RadialGradientBrush();
        // Several stops close to a bell curve: two would leave a visible edge on a dark background.
        foreach (var (offset, alpha) in new[] { (0.0, 1.0), (0.25, 0.72), (0.5, 0.33), (0.75, 0.08), (1.0, 0.0) })
            fill.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(255 * alpha), color.R, color.G, color.B), offset));
        fill.Freeze();
        var move = new TranslateTransform();
        var light = new Ellipse
        {
            Width = size, Height = size, Fill = fill, Opacity = opacity, RenderTransform = move,
            CacheMode = new BitmapCache(0.25), // drawn once, small; moving it is just moving a texture
        };
        SetLeft(light, centerX - (size / 2));
        SetTop(light, centerY - (size / 2));
        Children.Add(light);
        Animate(move, TranslateTransform.XProperty, 0, driftX, seconds, true);
        Animate(move, TranslateTransform.YProperty, 0, driftY, seconds * 1.3, true);
    }

    /// <summary>One shape with all the dots of a layer, drawn twice one screen apart, so a single clock moves them in a loop.</summary>
    private void AddDots(Random random, Color tint, double w, double h, double radius, double opacity, double seconds)
    {
        var dots = new GeometryGroup { FillRule = FillRule.Nonzero };
        for (var i = 0; i < DotsPerLayer; i++)
        {
            double x = random.NextDouble() * w, y = random.NextDouble() * h;
            dots.Children.Add(new EllipseGeometry(new Point(x, y), radius, radius));
            dots.Children.Add(new EllipseGeometry(new Point(x, y + h), radius, radius));
        }
        dots.Freeze();
        var fill = new SolidColorBrush(Color.FromRgb((byte)((tint.R + 255) / 2), (byte)((tint.G + 255) / 2), (byte)((tint.B + 255) / 2)));
        fill.Freeze();
        var move = new TranslateTransform();
        Children.Add(new Path { Data = dots, Fill = fill, Opacity = opacity, RenderTransform = move });
        Animate(move, TranslateTransform.YProperty, 0, -h, seconds, false);
    }

    private void Animate(TranslateTransform target, DependencyProperty property, double from, double to, double seconds, bool backAndForth)
    {
        var animation = new DoubleAnimation(from, to, TimeSpan.FromSeconds(seconds)) { RepeatBehavior = RepeatBehavior.Forever, AutoReverse = backAndForth };
        if (backAndForth) animation.EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut };
        Timeline.SetDesiredFrameRate(animation, FrameRate);
        animation.Freeze();
        var clock = animation.CreateClock();
        target.ApplyAnimationClock(property, clock);
        clock.Controller!.Begin();
        clock.Controller.Pause();
        _clocks.Add(clock);
    }
}
