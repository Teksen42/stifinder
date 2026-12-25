using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Stifinder.Preview.Content;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.Preview.Views;

/// <summary>
/// Sound and video. The file is opened when the user presses play, and let go of again when the end is reached,
/// another file is chosen or <see cref="Stop"/> is called.
/// </summary>
internal sealed partial class MediaView : UserControl
{
    private const string PlayIcon = "\uF5B0";
    private const string PauseIcon = "\uF8AE";

    private readonly MediaContent _content;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private MediaElement? _player;
    private bool _isPlaying;
    private bool _isFollowing;

    public MediaView(MediaContent content, string name, BitmapSource? icon)
    {
        _content = content;
        InitializeComponent();
        var media = content.Media;
        var hasScreen = content.IsVideo && media.Still is not null;
        Screen.Visibility = content.IsVideo ? Visibility.Visible : Visibility.Collapsed;
        Song.Visibility = hasScreen ? Visibility.Collapsed : Visibility.Visible;
        Still.Source = hasScreen ? media.Still : null;
        Cover.Source = media.Still ?? icon;
        Cover.Width = Cover.Height = media.Still is null ? 88 : 132;
        SongTitle.Text = media.Title ?? name;
        SongArtist.Text = media.Artist ?? "";
        SongArtist.Visibility = media.Artist is null ? Visibility.Collapsed : Visibility.Visible;
        ShowClock(TimeSpan.Zero);
        if (!content.CanPlay)
        {
            ShowProblem();
        }

        _timer.Tick += (_, _) => Follow();
        Unloaded += (_, _) => Stop();
    }

    /// <summary>Stops playing and lets go of the file.</summary>
    public void Stop()
    {
        _timer.Stop();
        _isPlaying = false;
        if (_player is { } player)
        {
            _player = null;
            player.Stop();
            player.Close();
            player.Source = null;
            PlayerHost.Children.Clear();
        }

        Place.IsEnabled = false;
        Place.Value = 0;
        Still.Visibility = Visibility.Visible;
        ShowClock(TimeSpan.Zero);
        ShowButton();
    }

    private void OnPlay(object sender, RoutedEventArgs e)
    {
        if (_isPlaying)
        {
            _player?.Pause();
            _timer.Stop();
        }
        else
        {
            try
            {
                Start();
                _player!.Play();
            }
            catch (Exception e2) when (e2 is InvalidWmpVersionException or NotSupportedException or COMException)
            {
                // There is no player in this Windows, as in the editions with an N in the name.
                Stop();
                ShowProblem();
                return;
            }

            _timer.Start();
        }

        _isPlaying = !_isPlaying;
        ShowButton();
    }

    private void Start()
    {
        if (_player is not null)
        {
            return;
        }

        _player = new MediaElement { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual, StretchDirection = StretchDirection.DownOnly };
        _player.MediaOpened += (_, _) =>
        {
            Place.IsEnabled = Length > TimeSpan.Zero;
            if (_content.IsVideo && _player is { HasVideo: true })
            {
                Still.Visibility = Song.Visibility = Visibility.Collapsed;
            }
        };
        _player.MediaEnded += (_, _) => Stop();
        _player.MediaFailed += (_, _) =>
        {
            Stop();
            ShowProblem();
        };
        PlayerHost.Children.Add(_player);
        if (!_content.IsVideo)
        {
            // Sound also has to be in the tree to play, but takes no room.
            Screen.Visibility = Visibility.Visible;
            _player.Width = _player.Height = 0;
        }

        _player.Source = new Uri(_content.Path);
    }

    private TimeSpan Length => _player?.NaturalDuration is { HasTimeSpan: true } duration ? duration.TimeSpan : _content.Media.Duration ?? TimeSpan.Zero;

    private void Follow()
    {
        if (_player is not { } player || Length <= TimeSpan.Zero)
        {
            return;
        }

        _isFollowing = true;
        Place.Value = player.Position / Length;
        _isFollowing = false;
        ShowClock(player.Position);
    }

    private void OnPlaceMoved(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_isFollowing && _player is { } player && Length > TimeSpan.Zero)
        {
            player.Position = Length * e.NewValue;
            ShowClock(player.Position);
        }
    }

    private void ShowClock(TimeSpan position)
    {
        var length = Length > TimeSpan.Zero ? OnScreen.Duration(Length) : null;
        Clock.Text = _player is null ? length ?? "" : OnScreen.Duration(position) + (length is null ? "" : " / " + length);
    }

    private void ShowButton()
    {
        PlayGlyph.Text = _isPlaying ? PauseIcon : PlayIcon;
        var name = _isPlaying ? Say("Sæt på pause", "Pause") : Say("Afspil", "Play");
        PlayButton.ToolTip = name;
        System.Windows.Automation.AutomationProperties.SetName(PlayButton, name);
    }

    private void ShowProblem()
    {
        Controls.Visibility = Visibility.Collapsed;
        Problem.Visibility = Visibility.Visible;
    }
}
