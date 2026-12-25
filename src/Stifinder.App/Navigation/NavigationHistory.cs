namespace Stifinder.App.Navigation;

/// <summary>Where the user has been. Works like a browser: a new place forgets the way forward.</summary>
internal sealed class NavigationHistory
{
    private const int Limit = 100;
    private readonly List<Location> _places = [Location.Home];
    private int _index;

    public Location Current => _places[_index];

    public bool CanGoBack => _index > 0;

    public bool CanGoForward => _index < _places.Count - 1;

    public void Go(Location location)
    {
        if (location.IsSamePlace(Current))
        {
            _places[_index] = location;
            return;
        }

        _places.RemoveRange(_index + 1, _places.Count - _index - 1);
        _places.Add(location);
        if (_places.Count > Limit)
        {
            _places.RemoveAt(0);
        }

        _index = _places.Count - 1;
    }

    /// <summary>Called before leaving a place, so coming back finds the same item marked.</summary>
    public void RememberSelection(string? path) => _places[_index] = Current with { Select = path };

    public Location? Back() => CanGoBack ? _places[--_index] : null;

    public Location? Forward() => CanGoForward ? _places[++_index] : null;
}
