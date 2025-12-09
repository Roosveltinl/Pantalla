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
    public partial class CustomText : UserControl
    {
        private const string HeaderPlaceholder = "Escriba el titulo a proyectar...";
        private const string BodyPlaceholder = "Escriba el texto a proyectar...";

        private Color _currentTextColor = CustomTextPayload.DefaultTextColor;
        private Color _currentBackgroundColor = CustomTextPayload.DefaultBackgroundColor;
        private string _currentBackgroundImagePath = string.Empty;

        public CustomText()
        {
            InitializeComponent();
            UpdatePreviewStyle();
        }

        public event EventHandler<CustomTextEventArgs> CustomTextProjectionRequested;
        public event EventHandler<CustomTextEventArgs> CustomTextAddToAgendaRequested;

        public string CurrentHeader
        {
            get { return CustomTextHeader.Text; }
        }

        public string CurrentBody
        {
            get { return CustomTextBody.Text; }
        }

        public void ResetPlaceholders()
        {
            CustomTextHeader.Text = HeaderPlaceholder;
            CustomTextHeader.Foreground = Brushes.Gray;
            CustomTextBody.Text = BodyPlaceholder;
            CustomTextBody.Foreground = Brushes.Gray;
            UpdatePreviewStyle();
        }

        private void CustomTextToAgenda_Click(object sender, RoutedEventArgs e)
        {
            string header = SanitizeHeader(CustomTextHeader.Text);
            string body = SanitizeBody(CustomTextBody.Text);

            if (string.IsNullOrEmpty(body))
            {
                MessageBox.Show("Ingrese el texto a proyectar en la agenda.", "Agregar a agenda", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            CustomTextPayload payload = BuildPayload(header, body);

            var handler = CustomTextAddToAgendaRequested;
            if (handler != null)
            {
                handler(this, new CustomTextEventArgs(payload));
            }
        }

        private void ProjectCustomText_Click(object sender, RoutedEventArgs e)
        {
            string header = SanitizeHeader(CustomTextHeader.Text);
            string body = SanitizeBody(CustomTextBody.Text);

            if (string.IsNullOrEmpty(body))
            {
                MessageBox.Show("Ingrese el texto a proyectar.", "Proyeccion", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            CustomTextPayload payload = BuildPayload(header, body);

            var handler = CustomTextProjectionRequested;
            if (handler != null)
            {
                handler(this, new CustomTextEventArgs(payload));
            }
        }

        #region Style Handling

        private void ChangeCustomTextTextColor_Click(object sender, RoutedEventArgs e)
        {
            Color chosen;
            if (!TryPickColor(_currentTextColor, out chosen))
            {
                return;
            }

            _currentTextColor = chosen;
            UpdatePreviewStyle();
        }

        private void ChangeCustomTextBackgroundColor_Click(object sender, RoutedEventArgs e)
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

        private void ChangeCustomTextBackgroundImage_Click(object sender, RoutedEventArgs e)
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

        private void ClearCustomTextBackgroundImage_Click(object sender, RoutedEventArgs e)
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
            if (CustomTextPreview == null)
            {
                return;
            }

            CustomTextPreview.Background = new SolidColorBrush(_currentBackgroundColor);
            CustomTextPreviewHeader.Foreground = new SolidColorBrush(_currentTextColor);

            ImageSource source = null;
            string imagePath = _currentBackgroundImagePath;

            if (!string.IsNullOrEmpty(imagePath) && File.Exists(imagePath))
            {
                source = TryCreateImageSource(imagePath);
            }

            if (source != null)
            {
                CustomTextPreviewImage.Source = source;
                CustomTextPreviewImage.Visibility = Visibility.Visible;
                CustomTextPreviewOverlay.Visibility = Visibility.Visible;
                CustomTextPreviewOverlay.Background = new SolidColorBrush(Color.FromArgb(140, 0, 0, 0));
            }
            else
            {
                CustomTextPreviewImage.Source = null;
                CustomTextPreviewImage.Visibility = Visibility.Collapsed;
                CustomTextPreviewOverlay.Visibility = Visibility.Collapsed;
                CustomTextPreviewOverlay.Background = Brushes.Transparent;

                if (!string.IsNullOrEmpty(_currentBackgroundImagePath) && !File.Exists(_currentBackgroundImagePath))
                {
                    _currentBackgroundImagePath = string.Empty;
                }
            }
        }

        private CustomTextPayload BuildPayload(string header, string body)
        {
            string imagePath = _currentBackgroundImagePath;
            if (!string.IsNullOrEmpty(imagePath) && !File.Exists(imagePath))
            {
                imagePath = string.Empty;
            }

            var payload = new CustomTextPayload
            {
                Header = header,
                Body = body,
                TextColor = _currentTextColor,
                BackgroundColor = _currentBackgroundColor,
                BackgroundImagePath = imagePath
            };

            payload.BackgroundSource = string.IsNullOrEmpty(imagePath)
                ? ColorToString(payload.BackgroundColor)
                : imagePath;

            return payload;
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

        #endregion

        #region Placeholder Behavior

        private void CustomTextHeader_GotFocus(object sender, RoutedEventArgs e)
        {
            if (CustomTextHeader.Text == HeaderPlaceholder)
            {
                CustomTextHeader.Text = string.Empty;
                CustomTextHeader.Foreground = Brushes.White;
            }
        }

        private void CustomTextHeader_LostFocus(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(CustomTextHeader.Text) || CustomTextHeader.Text.Trim().Length == 0)
            {
                CustomTextHeader.Text = HeaderPlaceholder;
                CustomTextHeader.Foreground = Brushes.Gray;
            }
        }

        private void CustomText_GotFocus(object sender, RoutedEventArgs e)
        {
            if (CustomTextBody.Text == BodyPlaceholder)
            {
                CustomTextBody.Text = string.Empty;
                CustomTextBody.Foreground = Brushes.White;
            }
        }

        private void CustomText_LostFocus(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(CustomTextBody.Text) || CustomTextBody.Text.Trim().Length == 0)
            {
                CustomTextBody.Text = BodyPlaceholder;
                CustomTextBody.Foreground = Brushes.Gray;
            }
        }

        #endregion

        private static string SanitizeHeader(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            string trimmed = value.Trim();
            return trimmed == HeaderPlaceholder ? string.Empty : trimmed;
        }

        private static string SanitizeBody(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            string trimmed = value.Trim();
            return trimmed == BodyPlaceholder ? string.Empty : trimmed;
        }
    }
}
