using System.Windows;
using System.Windows.Media;
using Stifinder.App.Theme;

namespace Stifinder.App.Controls;

/// <summary>
/// A soft light that follows the cursor through the window. Cards and the map on the front page listen to it. One
/// light for all of them means the edges of neighbouring cards light up together.
/// </summary>
internal sealed class CursorLight
{
    /// <summary>Set on the root of the window and inherited by everything in it.</summary>
    public static readonly DependencyProperty CurrentProperty = DependencyProperty.RegisterAttached(
        "Current", typeof(CursorLight), typeof(CursorLight), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.Inherits));

    private readonly FrameworkElement _root;
    private readonly List<ILitElement> _listeners = [];
    /// <summary>A soft light looks the same at 30 steps a second as at 60, and it is half the work.</summary>
    private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(30);

    private Point _target;
    private TimeSpan _lastStep;
    private bool _isRunning;

    public CursorLight(FrameworkElement root)
    {
        _root = root;
        root.SetValue(CurrentProperty, this);
        root.MouseMove += (_, e) => MoveTo(e.GetPosition(root));
        root.MouseEnter += (_, e) =>
        {
            Position = _target = e.GetPosition(root);
            SetOn(true);
        };
        root.MouseLeave += (_, _) => SetOn(false);
    }

    /// <summary>Where the light is, in the coordinates of the root. It lags a little behind the cursor.</summary>
    public Point Position { get; private set; } = new(-1000, -1000);

    public bool IsOn { get; private set; }

    public static CursorLight? GetCurrent(DependencyObject element) => (CursorLight?)element.GetValue(CurrentProperty);

    public static void SetCurrent(DependencyObject element, CursorLight? value) => element.SetValue(CurrentProperty, value);

    public void Add(ILitElement element)
    {
        _listeners.Add(element);
        element.LightChanged(this);
    }

    public void Remove(ILitElement element) => _listeners.Remove(element);

    /// <summary>The light seen from an element, or null when the element is not on screen.</summary>
    public Point? From(Visual element) =>
        _root.IsAncestorOf(element) ? _root.TransformToDescendant(element)?.Transform(Position) : null;

    /// <summary>Puts the light somewhere without a mouse, for pictures of the window.</summary>
    public void Place(Point position)
    {
        Position = _target = position;
        SetOn(true);
        Tell();
    }

    /// <summary>Lets the light follow to a place in the root.</summary>
    public void MoveTo(Point target)
    {
        _target = target;
        if (!Motion.IsOn)
        {
            Position = target;
            Tell();
            return;
        }

        if (!_isRunning)
        {
            _isRunning = true;
            CompositionTarget.Rendering += OnFrame;
        }
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (now - _lastStep < Step && now >= _lastStep)
        {
            return;
        }

        _lastStep = now;
        var rest = _target - Position;
        if (rest.LengthSquared < 1)
        {
            Position = _target;
            _isRunning = false;
            CompositionTarget.Rendering -= OnFrame;
        }
        else
        {
            Position += rest * 0.42;
        }

        Tell();
    }

    private void SetOn(bool isOn)
    {
        if (IsOn != isOn)
        {
            IsOn = isOn;
            Tell();
        }
    }

    private void Tell()
    {
        foreach (var listener in _listeners.ToArray())
        {
            listener.LightChanged(this);
        }
    }
}

internal interface ILitElement
{
    void LightChanged(CursorLight light);
}
