using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Serialization;
using pantalla.Models;

namespace pantalla.Services
{
    public class LyricLibraryService
    {
        private readonly string _libraryPath;
        private readonly XmlSerializer _serializer = new XmlSerializer(typeof(List<LyricLibraryEntry>));

        public LyricLibraryService()
        {
            _libraryPath = ResolveLibraryPath();
        }

        public List<LyricLibraryEntry> LoadEntries()
        {
            try
            {
                if (string.IsNullOrEmpty(_libraryPath) || !File.Exists(_libraryPath))
                {
                    return new List<LyricLibraryEntry>();
                }

                using (var stream = File.OpenRead(_libraryPath))
                {
                    var data = _serializer.Deserialize(stream) as List<LyricLibraryEntry>;
                    if (data == null)
                    {
                        return new List<LyricLibraryEntry>();
                    }

                    foreach (LyricLibraryEntry entry in data)
                    {
                        if (entry != null && entry.LyricItems == null)
                        {
                            entry.LyricItems = new List<string>();
                        }
                    }

                    return data;
                }
            }
            catch
            {
                return new List<LyricLibraryEntry>();
            }
        }

        public void SaveEntries(IEnumerable<LyricLibraryEntry> entries)
        {
            if (string.IsNullOrEmpty(_libraryPath))
            {
                return;
            }

            try
            {
                var list = entries != null
                    ? entries.Where(e => e != null).Select(entry => CloneEntry(entry)).ToList()
                    : new List<LyricLibraryEntry>();
                string directory = Path.GetDirectoryName(_libraryPath);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                using (var stream = File.Create(_libraryPath))
                {
                    _serializer.Serialize(stream, list);
                }
            }
            catch
            {
                // Ignore persistence errors to avoid disrupting runtime behaviour.
            }
        }

        public LyricLibraryEntry GetEntryById(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return null;
            }

            List<LyricLibraryEntry> entries = LoadEntries();
            foreach (LyricLibraryEntry entry in entries)
            {
                if (entry != null && string.Equals(entry.Id ?? string.Empty, id, StringComparison.OrdinalIgnoreCase))
                {
                    return entry;
                }
            }

            return null;
        }

        private static string ResolveLibraryPath()
        {
            try
            {
                string folder = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                if (string.IsNullOrEmpty(folder))
                {
                    folder = Path.Combine(Environment.CurrentDirectory, "data");
                }

                string storageFolder = Path.Combine(folder, "pantalla");
                return Path.Combine(storageFolder, "lyric-library.xml");
            }
            catch
            {
                return Path.Combine(Environment.CurrentDirectory, "lyric-library.xml");
            }
        }

        private static LyricLibraryEntry CloneEntry(LyricLibraryEntry entry)
        {
            if (entry == null)
            {
                return null;
            }

            return new LyricLibraryEntry
            {
                Id = entry.Id,
                LyricName = entry.LyricName,
                SingerName = entry.SingerName,
                BackgroundSpecification = entry.BackgroundSpecification,
                SourceFilePath = entry.SourceFilePath,
                SourceDisplayName = entry.SourceDisplayName,
                LyricItems = entry.LyricItems != null ? new List<string>(entry.LyricItems) : new List<string>()
            };
        }
    }
}
