using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;

namespace Noru.BigPicture.Input;

/// <summary>Moves a cursor over the controls of an ordinary window with the pad. It does not use the keyboard focus, because
/// focusing some controls already does something (a focused game in the library opens its page).</summary>
public sealed class PadNavigator(Window window, Brush ring, FrameworkElement? sidebar = null)
{
    private Ring? _ring;
    private Rect _lastRect = Rect.Empty;
    private FrameworkElement? _lastContent;
    private ComboBox? _combo;
    private int _comboIndex;

    public FrameworkElement? Current { get; private set; }

    /// <summary>The pad was the last thing used in this window (a mouse move or a key hides the cursor).</summary>
    public bool Active { get; private set; }

    public bool InSidebar => Current is not null && IsInSidebar(Current);

    public void Hide()
    {
        Active = false;
        Draw(null);
    }

    /// <summary>The page changed: forget where the cursor was, but keep the pad in use.</summary>
    public void Forget()
    {
        CloseList(false);
        Draw(null);
        Current = _lastContent = null;
        _lastRect = Rect.Empty;
    }

    /// <summary>Puts the cursor on the preferred control, or on the first one at the top.</summary>
    public bool Start(Func<FrameworkElement, bool>? preferred = null)
    {
        var visible = Candidates().Where(c => !IsInSidebar(c.Element) && !Clipped(c, []).IsEmpty).ToList();
        if (visible.Count == 0) return ToSidebar(); // an empty page
        var target = visible.FirstOrDefault(c => preferred?.Invoke(c.Element) == true)
            ?? visible.OrderBy(c => Math.Round(c.Rect.Top / 24)).ThenBy(c => c.Rect.Left).First();
        Set(target.Element);
        return true;
    }

    public void Move(PadAction direction)
    {
        if (OpenList is { } combo)
        {
            if (direction is PadAction.Up or PadAction.Down) MoveInList(combo, direction == PadAction.Down ? 1 : -1);
            return;
        }
        if (!Ensure()) return;
        if ((direction is PadAction.Left or PadAction.Right) && Current is Slider s)
        {
            var step = s.IsSnapToTickEnabled ? s.TickFrequency : (s.Maximum - s.Minimum) / 20;
            s.Value += direction == PadAction.Right ? step : -step;
            return;
        }
        var next = Find(direction);
        if (next is not null) Set(next);
        else if (direction == PadAction.Left && !InSidebar) ToSidebar();
    }

    /// <summary>To the page that is open, in the sidebar.</summary>
    public bool ToSidebar()
    {
        var items = Candidates().Where(c => IsInSidebar(c.Element)).ToList();
        if (items.Count == 0) return false;
        Set((items.FirstOrDefault(c => c.Element is RadioButton { IsChecked: true }) ?? items[0]).Element);
        return true;
    }

    /// <summary>Same as a click. Returns false when the press only made the cursor appear.</summary>
    public bool Activate()
    {
        if (OpenList is not null) { CloseList(true); return true; }
        if (!Ensure()) return false;
        switch (Current)
        {
            case ComboBox combo: OpenListOf(combo); break;
            case TextBoxBase or PasswordBox: Current.Focus(); break;
            case ListBoxItem item when ItemsControl.ItemsControlFromItemContainer(item) is Selector list:
                list.SelectedItem = list.ItemContainerGenerator.ItemFromContainer(item);
                break;
            case RadioButton radio: radio.IsChecked = true; break;
            case ButtonBase button when UIElementAutomationPeer.CreatePeerForElement(button) is { } peer:
                if (peer.GetPattern(PatternInterface.Invoke) is IInvokeProvider invoke) invoke.Invoke();
                else (peer.GetPattern(PatternInterface.Toggle) as IToggleProvider)?.Toggle();
                break;
        }
        return true;
    }

    /// <summary>Closes an open drop-down list without choosing. False when there was none.</summary>
    public bool Cancel()
    {
        if (OpenList is null) return false;
        CloseList(false);
        return true;
    }

    // ---------------- Drop-down lists ----------------

    private ComboBox? OpenList => _combo is { IsDropDownOpen: true } ? _combo : null;

    private void OpenListOf(ComboBox combo)
    {
        if (combo.Items.Count == 0) return;
        _combo = combo;
        _comboIndex = Math.Max(0, combo.SelectedIndex);
        combo.IsDropDownOpen = true;
        window.Dispatcher.BeginInvoke(() => MoveInList(combo, 0), DispatcherPriority.Loaded); // the list has to be drawn first
    }

    private void MoveInList(ComboBox combo, int step)
    {
        if (!combo.IsDropDownOpen) return;
        _comboIndex = Math.Clamp(_comboIndex + step, 0, combo.Items.Count - 1);
        if (combo.ItemContainerGenerator.ContainerFromIndex(_comboIndex) is not FrameworkElement item) return;
        item.BringIntoView();
        Draw(item);
    }

    private void CloseList(bool choose)
    {
        if (OpenList is { } combo)
        {
            if (choose) combo.SelectedIndex = _comboIndex;
            combo.IsDropDownOpen = false;
            if (Active && Current is not null) Draw(Current);
        }
        _combo = null;
    }

    // ---------------- Where to go ----------------

    private sealed record Candidate(FrameworkElement Element, Rect Rect, List<ScrollViewer> Scrollers);

    private FrameworkElement Root => (FrameworkElement)window.Content;

    private bool IsInSidebar(DependencyObject element) => sidebar is not null && sidebar.IsAncestorOf(element);

    private bool IsUsable(FrameworkElement? element) => element is { IsVisible: true, IsEnabled: true } && Root.IsAncestorOf(element);

    /// <summary>True when there is a cursor to act on. A press that finds none, or finds it hidden or gone, only shows it.</summary>
    private bool Ensure()
    {
        if (IsUsable(Current))
        {
            if (Active) return true;
            Set(Current!);
            return false;
        }
        Current = null;
        if (_lastRect.IsEmpty || Nearest(_lastRect) is not { } near) Start();
        else Set(near);
        return false;
    }

    private FrameworkElement? Nearest(Rect to) => Candidates().Where(c => !IsInSidebar(c.Element) && !Clipped(c, []).IsEmpty)
        .MinBy(c => (Center(c.Rect) - Center(to)).Length)?.Element;

    private FrameworkElement? Find(PadAction direction)
    {
        var here = Describe(Current!);
        var all = Candidates();
        var inSidebar = InSidebar;
        if (inSidebar && direction == PadAction.Right)
        {
            if (IsUsable(_lastContent)) return _lastContent;
            return all.Where(c => !IsInSidebar(c.Element) && !Clipped(c, []).IsEmpty).OrderBy(c => Math.Round(c.Rect.Top / 24)).ThenBy(c => c.Rect.Left).FirstOrDefault()?.Element;
        }
        // The list the cursor is in comes first, then what is around it.
        foreach (var scroller in here.Scrollers)
        {
            if (Best(all, scroller) is { } inside) return inside;
            var down = direction == PadAction.Down;
            if (direction is not (PadAction.Up or PadAction.Down)) continue;
            if (down ? scroller.VerticalOffset >= scroller.ScrollableHeight - 1 : scroller.VerticalOffset <= 1) continue;
            // Only text, or items that are created when they come near: scroll and look again.
            scroller.ScrollToVerticalOffset(scroller.VerticalOffset + (down ? 1 : -1) * scroller.ViewportHeight * 0.4);
            scroller.UpdateLayout();
            here = Describe(Current!);
            return Best(Candidates(), scroller);
        }
        return Best(all, null);

        FrameworkElement? Best(List<Candidate> from, ScrollViewer? scope) => from
            .Where(c => !ReferenceEquals(c.Element, Current) && IsInSidebar(c.Element) == inSidebar && (scope is null || c.Scrollers.Contains(scope)))
            .Select(c => (c.Element, Score: Score(here.Rect, Clipped(c, here.Scrollers), direction)))
            .Where(c => c.Score < double.MaxValue).OrderBy(c => c.Score).FirstOrDefault().Element;
    }

    /// <summary>Lower is better; MaxValue = not in that direction.</summary>
    internal static double Score(Rect from, Rect to, PadAction direction)
    {
        const double slack = 6;
        if (to.IsEmpty) return double.MaxValue;
        if (direction is PadAction.Up or PadAction.Down)
        {
            var gap = direction == PadAction.Down ? to.Top - from.Bottom : from.Top - to.Bottom;
            if (gap < -slack) return double.MaxValue;
            var aside = Math.Max(0, Math.Max(to.Left - from.Right, from.Left - to.Right));
            return Math.Max(0, gap) + aside * 0.1 + Math.Abs(Center(to).X - Center(from).X) * 0.02; // the next row wins, even off to the side
        }
        var side = direction == PadAction.Right ? to.Left - from.Right : from.Left - to.Right;
        var overlap = Math.Min(from.Bottom, to.Bottom) - Math.Max(from.Top, to.Top);
        if (side < -slack || overlap < Math.Min(from.Height, to.Height) * 0.3) return double.MaxValue;
        return Math.Max(0, side) + Math.Abs(Center(to).Y - Center(from).Y) * 0.5;
    }

    private static Point Center(Rect r) => new(r.X + r.Width / 2, r.Y + r.Height / 2);

    /// <summary>The part that is on the screen; lists the cursor is already in count whole, because moving scrolls them.</summary>
    private Rect Clipped(Candidate c, List<ScrollViewer> inside)
    {
        var rect = c.Rect;
        foreach (var s in c.Scrollers.Where(s => !inside.Contains(s))) rect.Intersect(RectOf(s));
        return rect.IsEmpty || rect.Width < 4 || rect.Height < 4 ? Rect.Empty : rect;
    }

    private Rect RectOf(FrameworkElement e) => e.TransformToAncestor(Root).TransformBounds(new Rect(0, 0, e.ActualWidth, e.ActualHeight));

    private Candidate Describe(FrameworkElement e)
    {
        var scrollers = new List<ScrollViewer>();
        for (var p = VisualTreeHelper.GetParent(e); p is not null && !ReferenceEquals(p, Root); p = VisualTreeHelper.GetParent(p))
            if (p is ScrollViewer s) scrollers.Add(s);
        return new Candidate(e, RectOf(e), scrollers);
    }

    private List<Candidate> Candidates()
    {
        var found = new List<Candidate>();
        Collect(Root, found);
        return found;
    }

    private void Collect(DependencyObject parent, List<Candidate> found)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            if (VisualTreeHelper.GetChild(parent, i) is not UIElement { IsVisible: true } child || child is ScrollBar or Adorner) continue;
            var control = child as Control;
            if (control is ListBoxItem)
            {
                // A row with its own buttons is not a stop; its buttons are.
                var before = found.Count;
                Collect(child, found);
                if (found.Count > before) continue;
            }
            if (control is ButtonBase or TextBoxBase or PasswordBox or ComboBox or Slider or ListBoxItem)
            {
                // Opacity 0: shown only under the mouse.
                if (control is { IsEnabled: true, Focusable: true, IsTabStop: true, Opacity: > 0.05, ActualWidth: > 4, ActualHeight: > 4 }) found.Add(Describe(control));
            }
            else Collect(child, found);
        }
    }

    // ---------------- Cursor ----------------

    private void Set(FrameworkElement element)
    {
        Active = true;
        Current = element;
        if (!IsInSidebar(element)) _lastContent = element;
        element.BringIntoView(new Rect(-10, -60, element.ActualWidth + 20, element.ActualHeight + 120));
        element.UpdateLayout();
        _lastRect = RectOf(element);
        Draw(element);
    }

    private void Draw(FrameworkElement? element)
    {
        if (_ring is not null) (VisualTreeHelper.GetParent(_ring) as AdornerLayer)?.Remove(_ring);
        _ring = null;
        if (element is null || AdornerLayer.GetAdornerLayer(element) is not { } layer) return;
        layer.Add(_ring = new Ring(element, ring));
    }

    private sealed class Ring : Adorner
    {
        private readonly Pen _pen;

        public Ring(UIElement element, Brush brush) : base(element)
        {
            IsHitTestVisible = false;
            _pen = new Pen(brush, 3);
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            var size = AdornedElement.RenderSize;
            drawingContext.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(28, 255, 255, 255)), _pen, new Rect(-1, -1, size.Width + 2, size.Height + 2), 11, 11);
        }
    }
}
