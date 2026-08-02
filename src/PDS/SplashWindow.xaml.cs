using System.Diagnostics;
using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Resources;
using System.Windows.Threading;

namespace PDS;

public partial class SplashWindow : Window
{
    private static readonly TimeSpan SplashDuration =
        TimeSpan.FromSeconds(2);

    private readonly List<BitmapSource> _frames = [];
    private readonly DispatcherTimer _frameTimer;
    private readonly Stopwatch _stopwatch = new();
    private readonly TaskCompletionSource<bool> _animationCompleted =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private bool _started;
    private bool _allowClose;

    public SplashWindow()
    {
        InitializeComponent();

        _frameTimer = new DispatcherTimer(
            DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(33)
        };

        _frameTimer.Tick += FrameTimer_Tick;

        StartupImage.Visibility = Visibility.Collapsed;
        FallbackLogo.Visibility = Visibility.Visible;
    }

    public Task AnimationCompleted =>
        _animationCompleted.Task;

    public void CloseAfterAnimation()
    {
        if (_allowClose)
            return;

        _allowClose = true;

        _frameTimer.Stop();
        _stopwatch.Stop();

        try
        {
            if (FindResource("StartupVisuals") is Storyboard storyboard)
                storyboard.Remove(this);
        }
        catch
        {
            // The storyboard may already have completed.
        }

        StartupImage.Source = null;

        if (IsVisible)
            Hide();

        Close();
    }

    private void LoadAnimationFrames()
    {
        try
        {
            if (!LoadPngFrameSequence())
                LoadGifFrameSequence();

            if (_frames.Count == 0)
                throw new InvalidDataException(
                    "Die Startanimation enthält keine Frames.");

            StartupImage.Source = _frames[0];
        }
        catch (Exception ex)
        {
            App.WriteLog(
                "Startanimation konnte nicht geladen werden. " +
                "Der Vektor-Fallback wird verwendet.",
                ex);

            StartupImage.Visibility = Visibility.Collapsed;
            FallbackLogo.Visibility = Visibility.Visible;
        }
    }

    private bool LoadPngFrameSequence()
    {
        bool foundAny = false;

        for (int i = 0; i < 200; i++)
        {
            Uri resourceUri = new(
                $"pack://application:,,,/Assets/StartupFrames/frame_{i:000}.png",
                UriKind.Absolute);

            StreamResourceInfo? resource =
                Application.GetResourceStream(resourceUri);

            if (resource is null)
            {
                if (foundAny)
                    break;

                continue;
            }

            using Stream stream = resource.Stream;
            BitmapFrame frame = BitmapFrame.Create(
                stream,
                BitmapCreateOptions.PreservePixelFormat,
                BitmapCacheOption.OnLoad);

            frame.Freeze();
            _frames.Add(frame);
            foundAny = true;
        }

        return foundAny;
    }

    private void LoadGifFrameSequence()
    {
        Uri resourceUri = new(
            "pack://application:,,,/Assets/PDSStartup.gif",
            UriKind.Absolute);

        StreamResourceInfo? resource =
            Application.GetResourceStream(resourceUri);

        if (resource is null)
            throw new FileNotFoundException(
                "Die eingebettete Startanimation wurde nicht gefunden.");

        using Stream stream = resource.Stream;

        GifBitmapDecoder decoder = new(
            stream,
            BitmapCreateOptions.PreservePixelFormat,
            BitmapCacheOption.OnLoad);

        foreach (BitmapFrame frame in decoder.Frames)
        {
            frame.Freeze();
            _frames.Add(frame);
        }
    }

    private async void Window_Loaded(
        object sender,
        RoutedEventArgs e)
    {
        if (_started)
            return;

        _started = true;

        if (FindResource("StartupVisuals") is Storyboard storyboard)
            storyboard.Begin(this, true);

        _stopwatch.Start();
        _frameTimer.Start();

        await Task.Delay(SplashDuration);

        CompleteAnimation();
    }

    private void FrameTimer_Tick(
        object? sender,
        EventArgs e)
    {
        if (_allowClose)
            return;

        double progress = Math.Clamp(
            _stopwatch.Elapsed.TotalMilliseconds /
            SplashDuration.TotalMilliseconds,
            0,
            1);

        ProgressScale.ScaleX = progress;

        if (_frames.Count > 0)
        {
            int frameIndex = Math.Min(
                (int)Math.Floor(progress * _frames.Count),
                _frames.Count - 1);

            StartupImage.Source = _frames[frameIndex];
        }

        StatusText.Text = progress switch
        {
            < .24 => "INITIALIZING PROJECT-X WORKSPACE...",
            < .49 => "LOADING ASSET AND PATCH SYSTEMS...",
            < .74 => "SYNCHRONIZING DEVELOPMENT TOOLS...",
            < .93 => "ACTIVATING PROJECT-X INTERFACE...",
            _ => "WELCOME, PDS."
        };
    }

    private void CompleteAnimation()
    {
        if (_allowClose)
        {
            _animationCompleted.TrySetResult(true);
            return;
        }

        _frameTimer.Stop();
        _stopwatch.Stop();

        ProgressScale.ScaleX = 1;
        StatusText.Text = "WELCOME, PDS.";

        if (_frames.Count > 0)
            StartupImage.Source = _frames[^1];

        _animationCompleted.TrySetResult(true);
    }

    private void Window_Closed(
        object? sender,
        EventArgs e)
    {
        _frameTimer.Stop();

        if (!_allowClose)
            _animationCompleted.TrySetResult(true);
    }
}
