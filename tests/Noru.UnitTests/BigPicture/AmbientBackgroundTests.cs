using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Noru.BigPicture;
using Shouldly;

namespace Noru.UnitTests.BigPicture;

/// <summary>The promise behind the animated background: nothing moves while another window (the game) is in front.</summary>
public sealed class AmbientBackgroundTests
{
    [Fact]
    public void Moves_only_while_its_window_is_in_front_and_the_settings_allow_it() => OnStaThread(() =>
    {
        var background = new AmbientBackground();
        // Off-screen and never activated: the test does not touch the user's focus.
        var window = new Window { Content = background, Width = 400, Height = 300, Left = -4000, Top = -4000, ShowInTaskbar = false, ShowActivated = false };
        window.Show();
        try
        {
            Pump(300);
            background.Children.Count.ShouldBeGreaterThan(3);
            ShouldBeStill(background);
            if (RenderCapability.Tier >> 16 < 2 || !SystemParameters.ClientAreaAnimation) return; // no GPU (build server): it never moves

            SetFront(window, true);
            ShouldMove(background);
            SetFront(window, false);
            ShouldBeStill(background);

            window.Width = 500; // rebuilt while behind: must not start on its own
            ShouldBeStill(background);
            SetFront(window, true);
            window.Width = 450; // rebuilt while in front: must go on
            ShouldMove(background);

            AmbientBackground.Configure(visible: true, still: true);
            ShouldBeStill(background);
            background.Opacity.ShouldBe(1);
            AmbientBackground.Configure(visible: false, still: false);
            ShouldBeStill(background);
            background.Opacity.ShouldBe(0);
            AmbientBackground.Configure(visible: true, still: false);
            ShouldMove(background);

            for (var i = 0; i < 5; i++) { SetFront(window, false); SetFront(window, true); } // quick switches in the same frame
            SetFront(window, false);
            ShouldBeStill(background);
        }
        finally
        {
            AmbientBackground.Configure(visible: true, still: false);
            window.Close();
        }
    });

    private static void ShouldMove(AmbientBackground b)
    {
        b.IsRunning.ShouldBeTrue();
        Moved(b).ShouldBeTrue();
    }

    private static void ShouldBeStill(AmbientBackground b)
    {
        b.IsRunning.ShouldBeFalse();
        Moved(b).ShouldBeFalse();
    }

    private static bool Moved(AmbientBackground b)
    {
        Pump(200); // lets a pause or resume take effect
        var before = Positions(b);
        Pump(400);
        return !before.SequenceEqual(Positions(b));
    }

    private static List<double> Positions(AmbientBackground b) =>
        b.Children.Cast<UIElement>().Select(c => (TranslateTransform)c.RenderTransform).SelectMany(t => new[] { t.X, t.Y }).ToList();

    /// <summary>What WPF calls when Windows says the window gained or lost the front.</summary>
    private static void SetFront(Window window, bool front) =>
        typeof(Window).GetMethod("HandleActivate", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, [front]);

    private static void Pump(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(milliseconds), DispatcherPriority.Background, (_, _) => frame.Continue = false, Dispatcher.CurrentDispatcher);
        Dispatcher.PushFrame(frame);
        timer.Stop();
    }

    private static void OnStaThread(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception ex) { error = ex; }
            finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null) ExceptionDispatchInfo.Capture(error).Throw();
    }
}
