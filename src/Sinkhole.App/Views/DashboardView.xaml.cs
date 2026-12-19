using System.ComponentModel;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Sinkhole.Core;

namespace Sinkhole.App.Views;

public partial class DashboardView : UserControl
{
    private const double TwoColumns = 760;

    /// <summary>Not part of the DataContext, which is replaced with every refresh.</summary>
    public static readonly DependencyProperty EditorProperty = DependencyProperty.Register(nameof(Editor), typeof(LayoutEditor),
        typeof(DashboardView), new PropertyMetadata(null, (d, e) => ((DashboardView)d).OnEditor(e.OldValue as LayoutEditor)));
    public LayoutEditor? Editor { get => (LayoutEditor?)GetValue(EditorProperty); set => SetValue(EditorProperty, value); }

    private SectionRow? _dragged;
    private DashboardLayout? _before;

    public DashboardView()
    {
        InitializeComponent();
        SizeChanged += (_, e) => Sections.Wide = e.NewSize.Width >= TwoColumns;
        DataContextChanged += (_, _) => Arrange();
        // On the window, so that Esc works wherever the keyboard is
        Loaded += (_, _) => { if (Window.GetWindow(this) is { } window) { window.PreviewKeyDown -= OnKey; window.PreviewKeyDown += OnKey; } };
    }

    private void OnEditor(LayoutEditor? old)
    {
        if (old is not null) { old.Arranged -= Arrange; old.PropertyChanged -= OnEditorChanged; }
        if (Editor is not null) { Editor.Arranged += Arrange; Editor.PropertyChanged += OnEditorChanged; }
        Arrange();
    }

    private void Arrange()
    {
        if (Editor is { } editor)
            Sections.Arrange(editor.Layout, id => id != DashboardSection.Server || DataContext is DashboardViewModel { HasServer: true });
    }

    private void OnEditorChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LayoutEditor.Active)) OnActive(Editor!.Active);
        else if (e.PropertyName == nameof(LayoutEditor.Status) && Editor!.Status.Length > 0)
            // Once the text on screen has changed, or a screen reader would read the old one.
            Dispatcher.BeginInvoke(DispatcherPriority.Background,
                () => UIElementAutomationPeer.CreatePeerForElement(StatusText)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged));
    }

    private void OnActive(bool active)
    {
        if (!active) EndDrag(keep: true);
        // Behind the list the sections are only a preview, so that nothing is allowed or blocked by accident.
        Sections.IsHitTestVisible = !active;
        KeyboardNavigation.SetTabNavigation(Sections, active ? KeyboardNavigationMode.None : KeyboardNavigationMode.Continue);
        Scroller.ScrollToTop();
        if (!IsVisible) return;
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (active) DoneButton.Focus();
            else Sections.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
            Scroller.ScrollToTop();
        });
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || Editor is not { Active: true } editor) return;
        e.Handled = true;
        if (_dragged is not null) EndDrag(keep: false);
        else editor.Active = false;
    }

    /// <summary>The reset button switches itself off, and would leave the keyboard nowhere.</summary>
    private void OnReset(object sender, RoutedEventArgs e) => DoneButton.Focus();

    /// <summary>The row and its button were taken out and put back, so the keyboard has to be brought along.</summary>
    private void OnStep(object sender, RoutedEventArgs e)
    {
        var row = (SectionRow)((Button)sender).DataContext;
        var direction = (string)((Button)sender).Tag;
        // After the arrows at the ends have been switched on or off
        Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () =>
        {
            if (SectionList.ItemContainerGenerator.ContainerFromItem(row) is not { } container) return;
            var buttons = Descendants(container).OfType<Button>().ToList();
            // At either end one of the arrows is switched off. Then the other one is next.
            var button = buttons.Find(b => (string)b.Tag == direction && b.IsEnabled) ?? buttons.Find(b => b.IsEnabled);
            button?.Focus();
        });
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            yield return child;
            foreach (var below in Descendants(child)) yield return below;
        }
    }

    private void OnGrab(object sender, MouseButtonEventArgs e)
    {
        var at = e.OriginalSource as DependencyObject;
        while (at is not null and not FrameworkElement { Tag: "Handle" } && !ReferenceEquals(at, SectionList)) at = VisualTreeHelper.GetParent(at);
        if (at is not FrameworkElement { Tag: "Handle", DataContext: SectionRow row } || Editor is not { } editor) return;
        // The list holds the mouse, as the row itself leaves the window for a moment whenever it moves.
        if (!SectionList.CaptureMouse()) return;
        (_dragged, _before, row.Dragged) = (row, editor.Layout, true);
        e.Handled = true;
    }

    private void OnPull(object sender, MouseEventArgs e)
    {
        if (_dragged is null || Editor is not { } editor) return;
        var place = (int)(e.GetPosition(SectionList).Y / SectionList.ActualHeight * editor.Rows.Count);
        place = Math.Clamp(place, 0, editor.Rows.Count - 1);
        if (place == editor.Rows.IndexOf(_dragged)) return;
        editor.MoveTo(_dragged, place);
        // In a low window the list may not fit.
        (SectionList.ItemContainerGenerator.ContainerFromItem(_dragged) as FrameworkElement)?.BringIntoView();
    }

    private void OnRelease(object sender, MouseButtonEventArgs e) => EndDrag(keep: true);
    private void OnLost(object sender, MouseEventArgs e) => EndDrag(keep: true);

    private void EndDrag(bool keep)
    {
        if (_dragged is not { } row || Editor is not { } editor) return;
        _dragged = null;
        row.Dragged = false;
        SectionList.ReleaseMouseCapture();
        if (!keep) editor.Apply(_before!);
        else if (!editor.Layout.Equals(_before)) editor.Save();
    }
}
