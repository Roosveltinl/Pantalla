using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using pantalla.Models;
using pantalla.Services;

namespace pantalla.Views
{
    public partial class ProjectionConsole : UserControl
    {
        private static readonly Color DefaultContentBackground = Color.FromRgb(30, 30, 30);
        private static readonly Color DefaultHeaderBackground = Colors.Black;
        private static readonly Color DefaultTextColor = Colors.White;

        public static readonly DependencyProperty ShowNavigationButtonsProperty =
            DependencyProperty.Register("ShowNavigationButtons", typeof(bool), typeof(ProjectionSection), new PropertyMetadata(true));

        public static readonly DependencyProperty ShowProjectButtonProperty =
            DependencyProperty.Register("ShowProjectButton", typeof(bool), typeof(ProjectionSection), new PropertyMetadata(true));

        private ChapterVerse _previewVerse;
        private bool _isProjecting;
        private Button _projectButton;

        public ProjectionConsole()
        {
            InitializeComponent();
            _projectButton = (Button)FindName("BtnProject");
            ClearPreview();
            SetProjecting(false);
            PreviewKeyDown += ProjectionSection_PreviewKeyDown;
        }

        public bool IsProjecting
        {
            get { return _isProjecting; }
        }

        public bool ShowNavigationButtons
        {
            get { return (bool)GetValue(ShowNavigationButtonsProperty); }
            set { SetValue(ShowNavigationButtonsProperty, value); }
        }

        public bool ShowProjectButton
        {
            get { return (bool)GetValue(ShowProjectButtonProperty); }
            set { SetValue(ShowProjectButtonProperty, value); }
        }

        public void ClearPreview()
        {
            _previewVerse = null;

            PreviewHeader.Visibility = Visibility.Collapsed;
            PreviewReference.Text = string.Empty;
            PreviewHeader.Background = new SolidColorBrush(DefaultHeaderBackground);
            PreviewReference.Foreground = new SolidColorBrush(DefaultTextColor);

            PreviewTextScroll.Visibility = Visibility.Visible;
            PreviewText.Text = string.Empty;
            PreviewText.Foreground = new SolidColorBrush(DefaultTextColor);

            PreviewContentBorder.Background = new SolidColorBrush(DefaultContentBackground);

            PreviewImage.Visibility = Visibility.Collapsed;
            PreviewImage.Source = null;
        }

        public void SetProjecting(bool isProjecting)
        {
            _isProjecting = isProjecting;
            if (_projectButton != null)
            {
                _projectButton.Content = isProjecting ? "Detener" : "Proyectar";
            }
        }

        public void SetPreviewVerse(ChapterVerse verse)
        {
            _previewVerse = verse;

            if (verse == null)
            {
                ClearPreview();
                return;
            }

            PreviewHeader.Visibility = Visibility.Visible;
            PreviewReference.Text = FormatReference(verse);

            PreviewTextScroll.Visibility = Visibility.Visible;
            PreviewText.Text = verse.VerseContent ?? string.Empty;
            PreviewImage.Visibility = Visibility.Collapsed;
            PreviewImage.Source = null;

            ApplyVersePreviewStyle(verse);
        }

        public void ApplyVersePreviewStyle(ChapterVerse verse)
        {
            if (verse == null)
            {
                ApplyDefaultPreviewStyle();
                return;
            }

            Color textColor = EnsureColor(verse.TextColor, DefaultTextColor);
            Color backgroundColor = EnsureColor(verse.BackgroundColor, DefaultContentBackground);
            Brush backgroundBrush = CreateBackgroundBrush(backgroundColor, verse.BackgroundImagePath);

            PreviewHeader.Background = new SolidColorBrush(DefaultHeaderBackground);
            PreviewReference.Foreground = new SolidColorBrush(textColor);
            PreviewText.Foreground = new SolidColorBrush(textColor);
            PreviewContentBorder.Background = backgroundBrush;
        }

        public void SetPreviewCustomText(CustomTextPayload payload)
        {
            _previewVerse = null;

            string header = payload != null ? payload.Header ?? string.Empty : string.Empty;
            string body = payload != null ? payload.Body ?? string.Empty : string.Empty;
            Color textColor = EnsureColor(payload != null ? payload.TextColor : default(Color), DefaultTextColor);
            Color backgroundColor = EnsureColor(payload != null ? payload.BackgroundColor : default(Color), DefaultContentBackground);
            string backgroundImagePath = payload != null ? payload.BackgroundImagePath ?? string.Empty : string.Empty;

            if (IsNullOrWhiteSpace(header))
            {
                PreviewHeader.Visibility = Visibility.Collapsed;
                PreviewReference.Text = string.Empty;
            }
            else
            {
                PreviewHeader.Visibility = Visibility.Visible;
                PreviewReference.Text = header;
            }

            PreviewHeader.Background = new SolidColorBrush(DefaultHeaderBackground);
            PreviewReference.Foreground = new SolidColorBrush(textColor);

            PreviewTextScroll.Visibility = Visibility.Visible;
            PreviewText.Text = body;
            PreviewText.Foreground = new SolidColorBrush(textColor);
            PreviewContentBorder.Background = CreateBackgroundBrush(backgroundColor, backgroundImagePath);

            PreviewImage.Visibility = Visibility.Collapsed;
            PreviewImage.Source = null;
        }

        public void SetPreviewTimer(TimerPayload payload, string displayText)
        {
            _previewVerse = null;

            string header = payload != null ? payload.EventHeader ?? string.Empty : string.Empty;

            if (IsNullOrWhiteSpace(header))
            {
                PreviewHeader.Visibility = Visibility.Collapsed;
                PreviewReference.Text = string.Empty;
            }
            else
            {
                PreviewHeader.Visibility = Visibility.Visible;
                PreviewReference.Text = header;
            }

            Color textColor = EnsureColor(payload != null ? payload.TextColor : default(Color), DefaultTextColor);
            Color backgroundColor = EnsureColor(payload != null ? payload.BackgroundColor : default(Color), DefaultContentBackground);
            string backgroundImagePath = payload != null ? payload.BackgroundImagePath ?? string.Empty : string.Empty;

            PreviewHeader.Background = new SolidColorBrush(DefaultHeaderBackground);
            PreviewReference.Foreground = new SolidColorBrush(textColor);

            PreviewTextScroll.Visibility = Visibility.Visible;
            PreviewText.Text = displayText ?? string.Empty;
            PreviewText.Foreground = new SolidColorBrush(textColor);
            PreviewContentBorder.Background = CreateBackgroundBrush(backgroundColor, backgroundImagePath);

            PreviewImage.Visibility = Visibility.Collapsed;
            PreviewImage.Source = null;
        }

        public void ApplyTimerPreviewStyle(Color textColor)
        {
            PreviewText.Foreground = new SolidColorBrush(textColor);
        }

        public void SetPreviewImage(string imagePath)
        {
            _previewVerse = null;

            PreviewHeader.Visibility = Visibility.Collapsed;
            PreviewReference.Text = string.Empty;

            PreviewTextScroll.Visibility = Visibility.Collapsed;
            PreviewText.Text = string.Empty;

            PreviewContentBorder.Background = new SolidColorBrush(DefaultContentBackground);

            BitmapImage bitmap = ImageCache.Get(imagePath, 1024, 768);
            if (bitmap != null)
            {
                PreviewImage.Source = bitmap;
                PreviewImage.Visibility = Visibility.Visible;
                return;
            }

            PreviewImage.Source = null;
            PreviewImage.Visibility = Visibility.Collapsed;
        }

        public void SetPreviewVideo(VideoItem video)
        {
            _previewVerse = null;

            string name = video != null ? video.VideoName ?? string.Empty : string.Empty;
            if (IsNullOrWhiteSpace(name))
            {
                name = "Video";
            }

            PreviewHeader.Visibility = Visibility.Visible;
            PreviewReference.Text = name;

            PreviewTextScroll.Visibility = Visibility.Visible;
            PreviewText.Text = "Listo para reproducir";
            PreviewText.Foreground = new SolidColorBrush(DefaultTextColor);
            PreviewContentBorder.Background = new SolidColorBrush(DefaultContentBackground);

            PreviewImage.Visibility = Visibility.Collapsed;
            PreviewImage.Source = null;
        }

        public void ApplyLyricPreviewStyle(Color textColor, Color backgroundColor, string backgroundImagePath)
        {
            PreviewText.Foreground = new SolidColorBrush(textColor);
            PreviewContentBorder.Background = CreateBackgroundBrush(backgroundColor, backgroundImagePath);
        }

        public event EventHandler PreviousRequested;
        public event EventHandler ProjectToggleRequested;
        public event EventHandler NextRequested;

        public void RequestPrevious()
        {
            Prev_Click(this, new RoutedEventArgs());
        }

        public void RequestNext()
        {
            Next_Click(this, new RoutedEventArgs());
        }

        private void ProjectionSection_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Left)
            {
                Prev_Click(this, new RoutedEventArgs());
                e.Handled = true;
            }
            else if (e.Key == Key.Right)
            {
                Next_Click(this, new RoutedEventArgs());
                e.Handled = true;
            }
        }

        private static string FormatReference(ChapterVerse verse)
        {
            return string.Format("{0} {1}:{2} - Peshitta", verse.BookName, verse.ChapterNumber, verse.VerseNumber);
        }

        private void Prev_Click(object sender, RoutedEventArgs e)
        {
            EventHandler handler = PreviousRequested;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        private void Project_Click(object sender, RoutedEventArgs e)
        {
            EventHandler handler = ProjectToggleRequested;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        private void Next_Click(object sender, RoutedEventArgs e)
        {
            EventHandler handler = NextRequested;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        private static Color EnsureColor(Color color, Color fallback)
        {
            if (color.A == 0 && color.R == 0 && color.G == 0 && color.B == 0)
            {
                return fallback;
            }

            return color;
        }

        private Brush CreateBackgroundBrush(Color backgroundColor, string backgroundImagePath)
        {
            BitmapImage bitmap = ImageCache.Get(backgroundImagePath, 1920, 1080);
            if (bitmap != null)
            {
                var brush = new ImageBrush(bitmap)
                {
                    Stretch = Stretch.UniformToFill
                };
                brush.Freeze();
                return brush;
            }

            return new SolidColorBrush(backgroundColor);
        }

        private static bool IsNullOrWhiteSpace(string value)
        {
            if (value == null)
            {
                return true;
            }

            for (int i = 0; i < value.Length; i++)
            {
                if (!char.IsWhiteSpace(value[i]))
                {
                    return false;
                }
            }

            return true;
        }

        private void ApplyDefaultPreviewStyle()
        {
            PreviewHeader.Background = new SolidColorBrush(DefaultHeaderBackground);
            PreviewReference.Foreground = new SolidColorBrush(DefaultTextColor);
            PreviewText.Foreground = new SolidColorBrush(DefaultTextColor);
            PreviewContentBorder.Background = new SolidColorBrush(DefaultContentBackground);
        }
    }
}
