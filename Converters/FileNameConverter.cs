using System;
using System.Globalization;
using System.IO;
using System.Windows.Data;

namespace pantalla.Converters
{
    public sealed class FileNameConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            string path = value as string;
            if (string.IsNullOrEmpty(path))
            {
                return string.Empty;
            }

            try
            {
                string fileName = Path.GetFileName(path);
                return string.IsNullOrEmpty(fileName) ? path : fileName;
            }
            catch
            {
                return path ?? string.Empty;
            }
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return Binding.DoNothing;
        }
    }
}
