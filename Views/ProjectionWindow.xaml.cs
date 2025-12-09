using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using pantalla.Models;
using Forms = System.Windows.Forms;
using pantalla.Services;

namespace pantalla.Views
{
    public partial class ProjectionWindow : Window
    {
        private Brush _contentBackgroundBrush;
        private Color _contentBackgroundColor = Color.FromRgb(13, 13, 13);
        private readonly double _defaultTextFontSize;
        private readonly double _defaultTextLineHeight;
        private readonly FontWeight _defaultTextFontWeight;
        private bool _videoLoaded;
        private bool _playWhenReady;
        private bool _videoIsPlaying;
        private TimeSpan _videoDuration = TimeSpan.Zero;
        private double _pendingSeekNormalized = -1;
        private string _currentVideoPath;

        public ProjectionWindow()
        {
            InitializeComponent();

            var solidColor = ContentBorder.Background as SolidColorBrush;
            if (solidColor != null)
            {
                _contentBackgroundColor = solidColor.Color;
                _contentBackgroundBrush = new SolidColorBrush(solidColor.Color);
            }
            else
            {
                _contentBackgroundBrush = ContentBorder.Background;
            }

            _defaultTextFontSize = VerseText.FontSize;
            _defaultTextLineHeight = VerseText.LineHeight;
            _defaultTextFontWeight = VerseText.FontWeight;
        }

        public event EventHandler VideoPlaybackEnded;

        #region Video

        public void SetVideo(string videoPath, bool autoPlay)
        {
            StopVideo();

            _currentVideoPath = videoPath;
            _videoLoaded = false;
            _videoDuration = TimeSpan.Zero;
            _pendingSeekNormalized = -1;
            _playWhenReady = autoPlay;

            if (string.IsNullOrEmpty(videoPath) || !File.Exists(videoPath))
            {
                return;
            }

            try
            {
                VideoPlayer.Source = new Uri(videoPath, UriKind.Absolute);
                VideoPlayer.Visibility = Visibility.Visible;
                VerseScroll.Visibility = Visibility.Collapsed;
                ImageViewer.Visibility = Visibility.Collapsed;
                VideoPlayer.Play();
            }
            catch
            {
                StopVideo();
            }
        }

        public void PlayVideo()
        {
            if (!_videoLoaded)
            {
                _playWhenReady = true;
                return;
            }

            VideoPlayer.Play();
            _videoIsPlaying = true;
        }

        public void PauseVideo()
        {
            if (!_videoLoaded)
            {
                _playWhenReady = false;
                return;
            }

            VideoPlayer.Pause();
            _videoIsPlaying = false;
        }

        public void StopVideo()
        {
            try
            {
                VideoPlayer.Stop();
            }
            catch
            {
            }

            VideoPlayer.Visibility = Visibility.Collapsed;
            VideoPlayer.Source = null;
            _videoLoaded = false;
            _videoIsPlaying = false;
            _videoDuration = TimeSpan.Zero;
            _currentVideoPath = null;
            _pendingSeekNormalized = -1;
            _playWhenReady = false;

            VerseScroll.Visibility = Visibility.Visible;
            ImageViewer.Visibility = Visibility.Collapsed;
        }

        public void SeekVideo(double normalizedPosition)
        {
            if (!_videoLoaded || _videoDuration <= TimeSpan.Zero)
            {
                _pendingSeekNormalized = normalizedPosition;
                return;
            }

            normalizedPosition = Math.Max(0, Math.Min(1, normalizedPosition));
            TimeSpan target = TimeSpan.FromMilliseconds(_videoDuration.TotalMilliseconds * normalizedPosition);
            try
            {
                VideoPlayer.Position = target;
            }
            catch
            {
            }
        }

        public TimeSpan GetVideoDuration()
        {
            return _videoDuration;
        }

        public TimeSpan GetVideoPosition()
        {
            if (!_videoLoaded)
            {
                return TimeSpan.Zero;
            }

            try
            {
                return VideoPlayer.Position;
            }
            catch
            {
                return TimeSpan.Zero;
            }
        }

        public bool IsVideoPlaying
        {
            get { return _videoIsPlaying; }
        }

        public bool HasVideoLoaded
        {
            get { return _videoLoaded; }
        }

        private void VideoPlayer_MediaOpened(object sender, RoutedEventArgs e)
        {
            _videoLoaded = true;
            _videoDuration = VideoPlayer.NaturalDuration.HasTimeSpan
                ? VideoPlayer.NaturalDuration.TimeSpan
                : TimeSpan.Zero;

            if (_pendingSeekNormalized >= 0)
            {
                SeekVideo(_pendingSeekNormalized);
                _pendingSeekNormalized = -1;
            }

            if (_playWhenReady)
            {
                VideoPlayer.Play();
                _videoIsPlaying = true;
            }
            else
            {
                VideoPlayer.Pause();
                _videoIsPlaying = false;
            }
        }

        private void VideoPlayer_MediaEnded(object sender, RoutedEventArgs e)
        {
            _videoIsPlaying = false;
            if (VideoPlaybackEnded != null)
            {
                VideoPlaybackEnded(this, EventArgs.Empty);
            }
        }

        #endregion

        public void SetVerse(ChapterVerse verse)
        {
            StopVideo();
            if (verse == null)
            {
                ClearContent();
                return;
            }

            UseDefaultTextStyle();
            HeaderBorder.Visibility = Visibility.Visible;
            ReferenceText.Text = string.Format("{0} {1}:{2} - Peshitta", verse.BookName, verse.ChapterNumber, verse.VerseNumber);

            VerseScroll.Visibility = Visibility.Visible;
            VerseText.Text = verse.VerseContent ?? string.Empty;

            ApplyTextBackground();

            ImageViewer.Visibility = Visibility.Collapsed;
            ImageViewer.Source = null;
        }

        public void SetCustomText(string header, string body)
        {
            StopVideo();
            if (string.IsNullOrEmpty(header))
            {
                HeaderBorder.Visibility = Visibility.Collapsed;
                ReferenceText.Text = string.Empty;
            }
            else
            {
                HeaderBorder.Visibility = Visibility.Visible;
                ReferenceText.Text = header;
            }

            UseDefaultTextStyle();
            VerseScroll.Visibility = Visibility.Visible;
            VerseText.Text = body ?? string.Empty;

            ApplyTextBackground();

            ImageViewer.Visibility = Visibility.Collapsed;
            ImageViewer.Source = null;
        }

        public void SetImage(string imagePath)
        {
            StopVideo();
            HeaderBorder.Visibility = Visibility.Collapsed;
            ReferenceText.Text = string.Empty;

            VerseScroll.Visibility = Visibility.Collapsed;
            VerseText.Text = string.Empty;

            UseDefaultTextStyle();
            ContentBorder.Background = new SolidColorBrush(_contentBackgroundColor);

            BitmapImage bitmap = ImageCache.Get(imagePath, 1920, 1080);
            ImageViewer.Source = bitmap;
            ImageViewer.Visibility = bitmap != null ? Visibility.Visible : Visibility.Collapsed;
        }

        public void ShowOnScreen(Forms.Screen screen)
        {
            if (screen == null)
            {
                screen = Forms.Screen.PrimaryScreen;
            }

            WindowState = WindowState.Normal;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;

            Left = screen.WorkingArea.Left;
            Top = screen.WorkingArea.Top;
            Width = screen.WorkingArea.Width;
            Height = screen.WorkingArea.Height;

            Show();
            WindowState = WindowState.Maximized;
        }

        private void ClearContent()
        {
            StopVideo();
            HeaderBorder.Visibility = Visibility.Collapsed;
            ReferenceText.Text = string.Empty;
            VerseScroll.Visibility = Visibility.Visible;
            VerseText.Text = string.Empty;
            UseDefaultTextStyle();
            ImageViewer.Visibility = Visibility.Collapsed;
            ImageViewer.Source = null;

            ApplyTextBackground();
        }

        public void ApplyHeaderStyle(Color background, Color foreground)
        {
            HeaderBorder.Background = new SolidColorBrush(background);
            ReferenceText.Foreground = new SolidColorBrush(foreground);
        }

        public void ApplyContentStyle(Color background, Color textColor, string backgroundImagePath)
        {
            Brush backgroundBrush = null;

            BitmapImage bitmap = ImageCache.Get(backgroundImagePath, 1920, 1080);
            if (bitmap != null)
            {
                backgroundBrush = new ImageBrush(bitmap)
                {
                    Stretch = Stretch.UniformToFill
                };
                backgroundBrush.Freeze();
            }

            if (backgroundBrush == null)
            {
                backgroundBrush = new SolidColorBrush(background);
            }

            _contentBackgroundBrush = backgroundBrush;
            _contentBackgroundColor = background;

            if (ImageViewer.Visibility == Visibility.Visible)
            {
                ContentBorder.Background = new SolidColorBrush(_contentBackgroundColor);
            }
            else
            {
                ContentBorder.Background = _contentBackgroundBrush;
            }

            VerseText.Foreground = new SolidColorBrush(textColor);
        }

        public void ApplyLyricStyle(Color textColor, Color backgroundColor, string backgroundImagePath)
        {
            UseDefaultTextStyle();
            Brush backgroundBrush = null;

            BitmapImage bitmap = ImageCache.Get(backgroundImagePath, 1920, 1080);
            if (bitmap != null)
            {
                backgroundBrush = new ImageBrush(bitmap)
                {
                    Stretch = Stretch.UniformToFill
                };
                backgroundBrush.Freeze();
            }

            if (backgroundBrush == null)
            {
                var solid = new SolidColorBrush(backgroundColor);
                solid.Freeze();
                backgroundBrush = solid;
            }

            _contentBackgroundBrush = backgroundBrush;
            _contentBackgroundColor = backgroundColor;

            if (ImageViewer.Visibility == Visibility.Visible)
            {
                ContentBorder.Background = new SolidColorBrush(_contentBackgroundColor);
            }
            else
            {
                ContentBorder.Background = _contentBackgroundBrush;
            }

            VerseText.Foreground = new SolidColorBrush(textColor);
        }

        public void UseDefaultTextStyle()
        {
            ApplyTextPresentation(_defaultTextFontSize, _defaultTextLineHeight, _defaultTextFontWeight);
        }

        public void UseTimerTextStyle()
        {
            const double timerFontSize = 140;
            const double timerLineHeight = 150;
            ApplyTextPresentation(timerFontSize, timerLineHeight, FontWeights.Bold);
        }

        private void ApplyTextBackground()
        {
            if (_contentBackgroundBrush != null)
            {
                ContentBorder.Background = _contentBackgroundBrush;
            }
            else
            {
                ContentBorder.Background = new SolidColorBrush(_contentBackgroundColor);
            }
        }

        private void ApplyTextPresentation(double fontSize, double lineHeight, FontWeight weight)
        {
            VerseText.FontSize = fontSize;
            VerseText.LineHeight = lineHeight;
            VerseText.FontWeight = weight;
        }
    }
}


