using System.Windows.Controls;
using System.Windows.Threading;

namespace Sinkhole.App.Controls;

/// <summary>For removing things: the first click asks, and only a second one soon after does it.</summary>
public sealed class ConfirmButton : Button
{
    private readonly DispatcherTimer _wait = new() { Interval = TimeSpan.FromSeconds(3) };
    private object? _content;

    public ConfirmButton()
    {
        _wait.Tick += (_, _) => Disarm();
        Unloaded += (_, _) => Disarm();
    }

    protected override void OnClick()
    {
        if (!_wait.IsEnabled)
        {
            _content = Content;
            Content = "sure?";
            _wait.Start();
            return;
        }
        Disarm();
        base.OnClick();
    }

    private void Disarm()
    {
        if (!_wait.IsEnabled) return;
        _wait.Stop();
        Content = _content;
    }
}
