using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Noru.App;

/// <summary>Small interface animations. Everything goes through <see cref="Enabled"/>, so "Reduzir animações" and the
/// Windows animation setting turn them all into instant changes.</summary>
public static class Motion
{
    private static readonly IEasingFunction EaseOut = CreateEase();

    /// <summary>"Reduzir animações" from Settings.</summary>
    public static bool Reduced { get; set; }

    public static bool Enabled => !Reduced && SystemParameters.ClientAreaAnimation;

    /// <summary>Grows the element slightly while the mouse is over it.</summary>
    public static readonly DependencyProperty HoverLiftProperty = DependencyProperty.RegisterAttached(
        "HoverLift", typeof(bool), typeof(Motion), new PropertyMetadata(false, OnHoverLiftChanged));

    public static bool GetHoverLift(DependencyObject o) => (bool)o.GetValue(HoverLiftProperty);
    public static void SetHoverLift(DependencyObject o, bool value) => o.SetValue(HoverLiftProperty, value);

    /// <summary>Fades the element in/out. The element starts with Opacity="0" in XAML.</summary>
    public static readonly DependencyProperty ShownProperty = DependencyProperty.RegisterAttached(
        "Shown", typeof(bool), typeof(Motion), new PropertyMetadata(false, OnShownChanged));

    public static bool GetShown(DependencyObject o) => (bool)o.GetValue(ShownProperty);
    public static void SetShown(DependencyObject o, bool value) => o.SetValue(ShownProperty, value);

    /// <summary>Page change: a short fade while the content settles into place.</summary>
    public static void EnterPage(FrameworkElement host)
    {
        ArgumentNullException.ThrowIfNull(host);
        if (!Enabled) return;
        var slide = new TranslateTransform();
        host.RenderTransform = slide;
        host.BeginAnimation(UIElement.OpacityProperty, Tween(0, 1, 180));
        slide.BeginAnimation(TranslateTransform.YProperty, Tween(10, 0, 220));
    }

    private static void OnHoverLiftChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement el || e.NewValue is not true) return;
        var scale = new ScaleTransform(1, 1);
        el.RenderTransformOrigin = new Point(0.5, 0.5);
        el.RenderTransform = scale;
        el.MouseEnter += (_, _) => ScaleTo(scale, Enabled ? 1.03 : 1);
        el.MouseLeave += (_, _) => ScaleTo(scale, 1);
    }

    private static void ScaleTo(ScaleTransform scale, double to)
    {
        var tween = Tween(null, to, 160);
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, tween);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, tween);
    }

    private static void OnShownChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is UIElement el) el.BeginAnimation(UIElement.OpacityProperty, Tween(null, e.NewValue is true ? 1 : 0, Enabled ? 140 : 0));
    }

    internal static DoubleAnimation Tween(double? from, double to, int ms, int delayMs = 0)
    {
        var a = new DoubleAnimation { From = from, To = to, Duration = TimeSpan.FromMilliseconds(ms), BeginTime = TimeSpan.FromMilliseconds(delayMs), EasingFunction = EaseOut };
        a.Freeze();
        return a;
    }

    private static QuinticEase CreateEase()
    {
        var ease = new QuinticEase { EasingMode = EasingMode.EaseOut };
        ease.Freeze();
        return ease;
    }
}
