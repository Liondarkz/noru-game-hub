using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Noru.BigPicture.Input;
using Shouldly;

namespace Noru.UnitTests.BigPicture;

/// <summary>A window like NORU's (sidebar, toolbar, list of games, settings), off-screen and never activated.</summary>
public sealed class PadNavigatorTests
{
    private sealed class Page
    {
        public StackPanel Side { get; } = new() { Width = 100 };
        public RadioButton Home { get; } = new() { Content = "Início", Height = 30, IsChecked = true, GroupName = "n" };
        public RadioButton Library { get; } = new() { Content = "Biblioteca", Height = 30, GroupName = "n" };
        public Button Scan { get; } = new() { Content = "Procurar", Width = 90, Height = 30, HorizontalAlignment = HorizontalAlignment.Right };
        public ComboBox Filter { get; } = new() { Width = 120, Height = 30, HorizontalAlignment = HorizontalAlignment.Left, ItemsSource = new[] { "Todos", "Instalados", "Ocultos" }, SelectedIndex = 0 };
        public CheckBox Option { get; } = new() { Content = "Opção", Height = 30 };
        public Slider Rate { get; } = new() { Minimum = 0, Maximum = 100, Width = 200, Height = 30, HorizontalAlignment = HorizontalAlignment.Left };
        public ListBox Games { get; } = new() { Height = 220 };
        public int Clicks { get; set; }
        public Window Window { get; }
        public PadNavigator Pad { get; }

        public Page()
        {
            Side.Children.Add(Home);
            Side.Children.Add(Library);
            Scan.Click += (_, _) => Clicks++;
            for (var i = 0; i < 12; i++) Games.Items.Add(new ListBoxItem { Content = $"Jogo {i}", Width = 110, Height = 90, Name = $"g{i}" });
            Games.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(WrapPanel)));
            ScrollViewer.SetHorizontalScrollBarVisibility(Games, ScrollBarVisibility.Disabled);
            var content = new StackPanel();
            foreach (var e in new UIElement[] { Scan, Filter, Option, Rate, new Button { Content = "escondido", Opacity = 0, Height = 20 }, new Button { Content = "desligado", IsEnabled = false, Height = 20 }, Games })
                content.Children.Add(e);
            var dock = new DockPanel();
            DockPanel.SetDock(Side, Dock.Left);
            dock.Children.Add(Side);
            dock.Children.Add(content);
            Window = new Window { Content = dock, Width = 520, Height = 600, Left = -4000, Top = -4000, ShowInTaskbar = false, ShowActivated = false };
            Window.Show();
            Pump();
            Pad = new PadNavigator(Window, Brushes.White, Side);
        }

        public void Press(params PadAction[] actions)
        {
            foreach (var a in actions)
            {
                if (a == PadAction.Confirm) Pad.Activate();
                else Pad.Move(a);
                Pump();
            }
        }
    }

    private static void With(Action<Page> test) => OnStaThread(() =>
    {
        var page = new Page();
        try { test(page); }
        finally { page.Window.Close(); }
    });

    [Fact]
    public void The_first_press_only_shows_the_cursor() => With(p =>
    {
        p.Press(PadAction.Confirm);
        p.Pad.Current.ShouldBe(p.Scan);
        p.Clicks.ShouldBe(0);
        p.Press(PadAction.Confirm);
        p.Clicks.ShouldBe(1);
        p.Pad.Hide(); // the mouse moved
        p.Press(PadAction.Confirm);
        p.Clicks.ShouldBe(1);
        p.Pad.Active.ShouldBeTrue();
    });

    [Fact]
    public void Walks_through_the_page_and_skips_hidden_and_disabled_buttons() => With(p =>
    {
        p.Press(PadAction.Down, PadAction.Down);
        p.Pad.Current.ShouldBe(p.Filter);
        p.Press(PadAction.Down);
        p.Pad.Current.ShouldBe(p.Option);
        p.Press(PadAction.Confirm);
        p.Option.IsChecked.ShouldBe(true);
        p.Press(PadAction.Down);
        p.Pad.Current.ShouldBe(p.Rate);
        p.Press(PadAction.Right, PadAction.Right, PadAction.Left);
        p.Rate.Value.ShouldBe(5);
        p.Press(PadAction.Down);
        p.Pad.Current.ShouldBeOfType<ListBoxItem>();
    });

    [Fact]
    public void Moving_over_the_games_scrolls_but_only_A_opens_one() => With(p =>
    {
        p.Pad.Start(e => e is ListBoxItem);
        p.Pad.Current!.Name.ShouldBe("g0");
        p.Press(PadAction.Right, PadAction.Down, PadAction.Down, PadAction.Down);
        p.Pad.Current!.Name.ShouldBe("g10"); // three per row
        p.Games.SelectedItem.ShouldBeNull();
        p.Press(PadAction.Down);
        p.Pad.Current!.Name.ShouldBe("g10"); // the end
        p.Press(PadAction.Confirm);
        ((ListBoxItem)p.Games.SelectedItem).Name.ShouldBe("g10");
        p.Press(PadAction.Up, PadAction.Up, PadAction.Up, PadAction.Up);
        p.Pad.Current.ShouldNotBeOfType<ListBoxItem>();
    });

    [Fact]
    public void Left_reaches_the_sidebar_and_right_comes_back_to_the_same_place() => With(p =>
    {
        p.Pad.Start(e => e == p.Option);
        p.Press(PadAction.Left);
        p.Pad.Current.ShouldBe(p.Home);
        p.Press(PadAction.Down, PadAction.Down);
        p.Pad.Current.ShouldBe(p.Library); // does not fall out of the sidebar
        p.Home.IsChecked.ShouldBe(true); // passing over it does not change the page
        p.Press(PadAction.Confirm);
        p.Library.IsChecked.ShouldBe(true);
        p.Press(PadAction.Right);
        p.Pad.Current.ShouldBe(p.Option);
    });

    [Fact]
    public void A_drop_down_list_changes_only_when_confirmed() => With(p =>
    {
        p.Pad.Start(e => e == p.Filter);
        p.Press(PadAction.Confirm, PadAction.Down, PadAction.Down);
        p.Filter.IsDropDownOpen.ShouldBeTrue();
        p.Filter.SelectedIndex.ShouldBe(0);
        p.Pad.Cancel().ShouldBeTrue();
        p.Filter.IsDropDownOpen.ShouldBeFalse();
        p.Filter.SelectedIndex.ShouldBe(0);
        p.Press(PadAction.Confirm, PadAction.Down, PadAction.Confirm);
        p.Filter.SelectedIndex.ShouldBe(1);
        p.Pad.Current.ShouldBe(p.Filter);
        p.Pad.Cancel().ShouldBeFalse();
    });

    [Fact]
    public void When_the_control_disappears_the_press_does_not_hit_another_one() => With(p =>
    {
        p.Pad.Start(e => e == p.Option);
        p.Option.Visibility = Visibility.Collapsed;
        p.Press(PadAction.Confirm);
        p.Pad.Current.ShouldNotBe(p.Option);
        p.Pad.Current.ShouldNotBeNull();
        p.Clicks.ShouldBe(0);
        p.Filter.IsDropDownOpen.ShouldBeFalse();
    });

    [Fact]
    public void An_empty_page_leaves_the_cursor_in_the_sidebar() => With(p =>
    {
        ((Panel)p.Scan.Parent).Visibility = Visibility.Collapsed;
        p.Press(PadAction.Down);
        p.Pad.Current.ShouldBe(p.Home);
        p.Press(PadAction.Right, PadAction.Down);
        p.Pad.Current.ShouldBe(p.Library);
    });

    private static void Pump()
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(30), DispatcherPriority.Background, (_, _) => frame.Continue = false, Dispatcher.CurrentDispatcher);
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
