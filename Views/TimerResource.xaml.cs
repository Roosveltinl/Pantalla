using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using pantalla.Models;
using Forms = System.Windows.Forms;

namespace pantalla.Views
{
    public partial class TimerResource : UserControl
    {
        private const string HeaderPlaceholder = "Escriba titulo del evento...";
        private const string DurationPlaceholder = "Escriba minutos del evento...";

        private Color _currentTextColor = TimerPayload.DefaultTextColor;
        private Color _currentBackgroundColor = TimerPayload.DefaultBackgroundColor;
        private string _currentBackgroundImagePath = string.Empty;

        public TimerResource()
        {
            InitializeComponent();
            UpdatePreviewStyle();
        }

        public event EventHandler<TimerEventArgs> TimerProjectionRequested;
        public event EventHandler<TimerEventArgs> TimerAddToAgendaRequested;

        public void ResetPlaceholders()
        {
            EventHeaderText.Text = HeaderPlaceholder;
            EventHeaderText.Foreground = Brushes.Gray;
            EventDurationText.Text = DurationPlaceholder;
            EventDurationText.Foreground = Brushes.Gray;
            _currentBackgroundColor = TimerPayload.DefaultBackgroundColor;
            _currentTextColor = TimerPayload.DefaultTextColor;
            _currentBackgroundImagePath = string.Empty;
            UpdatePreviewStyle();
            TimerPreviewDuration.Text = "00:00";
        }

        private void ProjectTimer_Click(object sender, RoutedEventArgs e)
        {
            TimerPayload payload;
            if (!TryBuildPayload(out payload))
            {
                return;
            }

            var handler = TimerProjectionRequested;
            if (handler != null)
            {
                handler(this, new TimerEventArgs(payload));
            }
        }

        private void AddTimerToAgenda_Click(object sender, RoutedEventArgs e)
        {
            TimerPayload payload;
            if (!TryBuildPayload(out payload))
            {
                return;
            }

            var handler = TimerAddToAgendaRequested;
            if (handler != null)
            {
                handler(this, new TimerEventArgs(payload));
            }
        }

        private bool TryBuildPayload(out TimerPayload payload)
        {
            payload = null;

            string header = SanitizeHeader(EventHeaderText.Text);
            int durationMinutes;
            if (!TryParseDuration(EventDurationText.Text, out durationMinutes))
            {
                MessageBox.Show("Ingrese la duración del evento en minutos.", "Temporizador", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            if (durationMinutes <= 0)
            {
                MessageBox.Show("La duración del evento debe ser mayor a cero.", "Temporizador", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            payload = BuildPayload(header, durationMinutes);
            TimerPreviewDuration.Text = FormatDuration(durationMinutes);
            return true;
        }

        private TimerPayload BuildPayload(string header, int durationMinutes)
        {
            string imagePath = _currentBackgroundImagePath;
            if (!string.IsNullOrEmpty(imagePath) && !File.Exists(imagePath))
            {
                imagePath = string.Empty;
            }

            var payload = new TimerPayload
            {
                EventHeader = header,
                EventDurationMinutes = durationMinutes,
                TextColor = _currentTextColor,
                BackgroundColor = _currentBackgroundColor,
                BackgroundImagePath = imagePath
            };

            payload.BackgroundSource = string.IsNullOrEmpty(imagePath)
                ? ColorToString(payload.BackgroundColor)
                : imagePath;

            return payload;
        }

        private void ChangeTimerTextColor_Click(object sender, RoutedEventArgs e)
        {
            Color chosen;
            if (!TryPickColor(_currentTextColor, out chosen))
            {
                return;
            }

            _currentTextColor = chosen;
            UpdatePreviewStyle();
        }

        private void ChangeTimerBackgroundColor_Click(object sender, RoutedEventArgs e)
        {
            Color chosen;
            if (!TryPickColor(_currentBackgroundColor, out chosen))
            {
                return;
            }

            _currentBackgroundColor = chosen;
            _currentBackgroundImagePath = string.Empty;
            UpdatePreviewStyle();
        }

        private void ChangeTimerBackgroundImage_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Filter = "Archivos de imagen|*.png;*.jpg;*.jpeg;*.bmp;*.gif",
                Multiselect = false
            };

            bool? result = dialog.ShowDialog();
            if (result != true)
            {
                return;
            }

            string path = dialog.FileName;
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            _currentBackgroundImagePath = path;
            UpdatePreviewStyle();
        }

        private void ClearTimerBackgroundImage_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(_currentBackgroundImagePath))
            {
                return;
            }

            _currentBackgroundImagePath = string.Empty;
            UpdatePreviewStyle();
        }

        private void UpdatePreviewStyle()
        {
            if (TimerPreview == null)
            {
                return;
            }

            TimerPreview.Background = new SolidColorBrush(_currentBackgroundColor);
            TimerPreviewHeader.Foreground = new SolidColorBrush(_currentTextColor);
            TimerPreviewDuration.Foreground = new SolidColorBrush(_currentTextColor);

            ImageSource source = null;
            if (!string.IsNullOrEmpty(_currentBackgroundImagePath) && File.Exists(_currentBackgroundImagePath))
            {
                source = TryCreateImageSource(_currentBackgroundImagePath);
            }

            if (source != null)
            {
                TimerPreviewImage.Source = source;
                TimerPreviewImage.Visibility = Visibility.Visible;
                TimerPreviewOverlay.Visibility = Visibility.Visible;
                TimerPreviewOverlay.Background = new SolidColorBrush(Color.FromArgb(140, 0, 0, 0));
            }
            else
            {
                TimerPreviewImage.Source = null;
                TimerPreviewImage.Visibility = Visibility.Collapsed;
                TimerPreviewOverlay.Visibility = Visibility.Collapsed;
                TimerPreviewOverlay.Background = Brushes.Transparent;

                if (!string.IsNullOrEmpty(_currentBackgroundImagePath) && !File.Exists(_currentBackgroundImagePath))
                {
                    _currentBackgroundImagePath = string.Empty;
                }
            }
        }

        private void EventHeaderText_GotFocus(object sender, RoutedEventArgs e)
        {
            if (EventHeaderText.Text == HeaderPlaceholder)
            {
                EventHeaderText.Text = string.Empty;
                EventHeaderText.Foreground = Brushes.White;
            }
        }

        private void EventHeaderText_LostFocus(object sender, RoutedEventArgs e)
        {
            if (IsNullOrWhiteSpace(EventHeaderText.Text))
            {
                EventHeaderText.Text = HeaderPlaceholder;
                EventHeaderText.Foreground = Brushes.Gray;
            }
        }

        private void EventDurationText_GotFocus(object sender, RoutedEventArgs e)
        {
            if (EventDurationText.Text == DurationPlaceholder)
            {
                EventDurationText.Text = string.Empty;
                EventDurationText.Foreground = Brushes.White;
            }
        }

        private void EventDurationText_LostFocus(object sender, RoutedEventArgs e)
        {
            if (IsNullOrWhiteSpace(EventDurationText.Text))
            {
                EventDurationText.Text = DurationPlaceholder;
                EventDurationText.Foreground = Brushes.Gray;
                TimerPreviewDuration.Text = "00:00";
                return;
            }

            int minutes;
            if (TryParseDuration(EventDurationText.Text, out minutes))
            {
                EventDurationText.Foreground = Brushes.White;
                TimerPreviewDuration.Text = FormatDuration(minutes);
            }
            else
            {
                TimerPreviewDuration.Text = "00:00";
            }
        }

        private static bool TryParseDuration(string input, out int minutes)
        {
            minutes = 0;
            if (IsNullOrWhiteSpace(input) || input == DurationPlaceholder)
            {
                return false;
            }

            return int.TryParse(input.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out minutes);
        }

        private static string SanitizeHeader(string value)
        {
            if (string.IsNullOrEmpty(value) || value == HeaderPlaceholder)
            {
                return string.Empty;
            }

            return value.Trim();
        }

        private static bool TryPickColor(Color initial, out Color chosen)
        {
            using (var dialog = new Forms.ColorDialog())
            {
                dialog.FullOpen = true;
                dialog.Color = System.Drawing.Color.FromArgb(initial.A, initial.R, initial.G, initial.B);
                if (dialog.ShowDialog() == Forms.DialogResult.OK)
                {
                    var color = dialog.Color;
                    chosen = Color.FromArgb(color.A, color.R, color.G, color.B);
                    return true;
                }
            }

            chosen = initial;
            return false;
        }

        private static ImageSource TryCreateImageSource(string path)
        {
            try
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.UriSource = new Uri(path, UriKind.Absolute);
                bitmap.EndInit();
                bitmap.Freeze();
                return bitmap;
            }
            catch
            {
                return null;
            }
        }

        private static string ColorToString(Color color)
        {
            return string.Format(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}{3:X2}", color.A, color.R, color.G, color.B);
        }

        private static string FormatDuration(int minutes)
        {
            if (minutes < 0)
            {
                minutes = 0;
            }

            int hours = minutes / 60;
            int remainingMinutes = minutes % 60;
            return string.Format(CultureInfo.InvariantCulture, "{0:D2}:{1:D2}", hours, remainingMinutes);
        }

        private static bool IsNullOrWhiteSpace(string value)
        {
            return string.IsNullOrEmpty(value) || value.Trim().Length == 0;
        }
    }
}
