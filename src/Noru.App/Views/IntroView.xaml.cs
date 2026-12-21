using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Noru.App.Views;

/// <summary>Opening animation over the main window (off by default). A click or any key skips it; NORU keeps loading underneath.</summary>
public partial class IntroView : UserControl
{
    private const double LetterTravel = 150;
    private bool _leaving;

    public IntroView()
    {
        InitializeComponent();
        MouseDown += (_, e) => { e.Handled = true; Leave(); };
        PreviewKeyDown += (_, e) => { e.Handled = true; Leave(); };
    }

    /// <summary>Covers the window before it is shown, so the interface does not flash before the opening.</summary>
    public void Cover()
    {
        BeginAnimation(OpacityProperty, null);
        Opacity = 1;
        Visibility = Visibility.Visible;
    }

    public void Play()
    {
        Cover();
        _leaving = false;
        Keyboard.Focus(this);

        var letters = new TextEffectCollection();
        for (var i = 0; i < Wordmark.Text.Length; i++)
        {
            var rise = new TranslateTransform(0, LetterTravel);
            letters.Add(new TextEffect { PositionStart = i, PositionCount = 1, Transform = rise });
            rise.BeginAnimation(TranslateTransform.YProperty, Motion.Tween(LetterTravel, 0, 700, 200 + (i * 90)));
        }
        Wordmark.TextEffects = letters;
        LineScale.BeginAnimation(ScaleTransform.ScaleXProperty, null); // back to the start when it is played again
        LineScale.BeginAnimation(ScaleTransform.ScaleXProperty, Motion.Tween(0, 1, 650, 50));
        Subtitle.BeginAnimation(OpacityProperty, null);
        Subtitle.Opacity = 0;

        var subtitle = Motion.Tween(0, 1, 500, 850).Clone();
        subtitle.Completed += async (_, _) =>
        {
            await Task.Delay(550);
            Leave();
        };
        Subtitle.BeginAnimation(OpacityProperty, subtitle);
    }

    private void Leave()
    {
        if (_leaving || Visibility != Visibility.Visible) return;
        _leaving = true;
        var fade = Motion.Tween(1, 0, 280).Clone();
        fade.Completed += (_, _) => Visibility = Visibility.Collapsed;
        BeginAnimation(OpacityProperty, fade);
    }
}
