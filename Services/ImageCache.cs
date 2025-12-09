using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Media.Imaging;

namespace pantalla.Services
{
    public static class ImageCache
    {
        private sealed class CacheEntry
        {
            public BitmapImage Bitmap;
            public long LastWriteTicks;
        }

        private static readonly Dictionary<string, CacheEntry> _cache = new Dictionary<string, CacheEntry>(StringComparer.OrdinalIgnoreCase);
        private static readonly object _syncRoot = new object();

        public static BitmapImage Get(string path)
        {
            return Get(path, null, null);
        }

        public static BitmapImage Get(string path, int? decodePixelWidth, int? decodePixelHeight)
        {
            if (string.IsNullOrEmpty(path))
            {
                return null;
            }

            if (!File.Exists(path))
            {
                return null;
            }

            long lastWriteTicks;
            try
            {
                lastWriteTicks = File.GetLastWriteTimeUtc(path).Ticks;
            }
            catch
            {
                return null;
            }

            string cacheKey = BuildCacheKey(path, lastWriteTicks, decodePixelWidth, decodePixelHeight);
            CacheEntry entry;
            lock (_syncRoot)
            {
                if (_cache.TryGetValue(cacheKey, out entry))
                {
                    return entry.Bitmap;
                }
            }

            BitmapImage bitmap = LoadBitmap(path, decodePixelWidth, decodePixelHeight);
            if (bitmap == null)
            {
                return null;
            }

            lock (_syncRoot)
            {
                _cache[cacheKey] = new CacheEntry
                {
                    Bitmap = bitmap,
                    LastWriteTicks = lastWriteTicks
                };
            }

            return bitmap;
        }

        private static string BuildCacheKey(string path, long lastWriteTicks, int? width, int? height)
        {
            return string.Format("{0}|{1}|{2}|{3}", path, lastWriteTicks, width.HasValue ? width.Value.ToString() : "-", height.HasValue ? height.Value.ToString() : "-");
        }

        private static BitmapImage LoadBitmap(string path, int? decodePixelWidth, int? decodePixelHeight)
        {
            try
            {
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    var bitmap = new BitmapImage();
                    bitmap.BeginInit();
                    bitmap.CacheOption = BitmapCacheOption.OnLoad;
                    bitmap.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                    if (decodePixelWidth.HasValue)
                    {
                        bitmap.DecodePixelWidth = decodePixelWidth.Value;
                    }
                    if (decodePixelHeight.HasValue)
                    {
                        bitmap.DecodePixelHeight = decodePixelHeight.Value;
                    }
                    bitmap.StreamSource = stream;
                    bitmap.EndInit();
                    bitmap.Freeze();
                    return bitmap;
                }
            }
            catch
            {
                return null;
            }
        }
    }
}
