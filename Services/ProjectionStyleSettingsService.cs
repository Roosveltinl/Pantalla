using System;
using System.Globalization;
using System.IO;
using System.Xml.Serialization;
using System.Windows.Media;

namespace pantalla.Services
{
    public class ProjectionStyleSettings
    {
        public string HeaderBackground { get; set; }
        public string HeaderForeground { get; set; }
        public string ContentBackground { get; set; }
        public string ContentBackgroundImage { get; set; }
        public string ContentText { get; set; }
    }

    public class ProjectionStyleSettingsService
    {
        private readonly string _storagePath;
        private readonly XmlSerializer _serializer = new XmlSerializer(typeof(ProjectionStyleSettings));

        public ProjectionStyleSettingsService()
        {
            _storagePath = ResolveStoragePath();
        }

        public ProjectionStyleSettings Load()
        {
            try
            {
                if (string.IsNullOrEmpty(_storagePath) || !File.Exists(_storagePath))
                {
                    return null;
                }

                using (var stream = File.OpenRead(_storagePath))
                {
                    return _serializer.Deserialize(stream) as ProjectionStyleSettings;
                }
            }
            catch
            {
                return null;
            }
        }

        public void Save(ProjectionStyleSettings settings)
        {
            if (settings == null || string.IsNullOrEmpty(_storagePath))
            {
                return;
            }

            try
            {
                string directory = Path.GetDirectoryName(_storagePath);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                using (var stream = File.Create(_storagePath))
                {
                    _serializer.Serialize(stream, settings);
                }
            }
            catch
            {
                // Ignore persistence errors to avoid disrupting the UI flow.
            }
        }

        public static string ColorToString(Color color)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0:X2}{1:X2}{2:X2}{3:X2}", color.A, color.R, color.G, color.B);
        }

        public static Color ColorFromString(string value, Color fallback)
        {
            if (string.IsNullOrEmpty(value))
            {
                return fallback;
            }

            string trimmed = value.Trim();
            if (trimmed.StartsWith("#", StringComparison.Ordinal))
            {
                trimmed = trimmed.Substring(1);
            }

            if (trimmed.Length == 6)
            {
                trimmed = "FF" + trimmed;
            }

            if (trimmed.Length != 8)
            {
                return fallback;
            }

            try
            {
                byte a = byte.Parse(trimmed.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                byte r = byte.Parse(trimmed.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                byte g = byte.Parse(trimmed.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                byte b = byte.Parse(trimmed.Substring(6, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                return Color.FromArgb(a, r, g, b);
            }
            catch
            {
                return fallback;
            }
        }

        private static string ResolveStoragePath()
        {
            try
            {
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                if (!string.IsNullOrEmpty(appData))
                {
                    string folder = Path.Combine(appData, "pantalla");
                    return Path.Combine(folder, "projectionStyles.xml");
                }
            }
            catch
            {
                // Ignore and fall back to local directory.
            }

            try
            {
                string baseDirectory = AppDomain.CurrentDomain.BaseDirectory ?? string.Empty;
                return Path.Combine(baseDirectory, "projectionStyles.xml");
            }
            catch
            {
                return null;
            }
        }
    }
}
