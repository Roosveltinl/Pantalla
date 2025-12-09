using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Serialization;
using System.Globalization;
using System.Windows.Media;
using pantalla.Models;

namespace pantalla.Services
{
    public class SourcesPersistenceSnapshot
    {
        public List<ChapterVerse> ChapterVerses { get; set; }
        public List<ImageItem> Images { get; set; }
        public List<AgendaEntry> AgendaEntries { get; set; }
        public List<LyricItem> Lyrics { get; set; }
    }

    [XmlRoot("SourcesPersistence")]
    public class SourcesPersistenceData
    {
        public List<ChapterVerseData> ChapterVerses { get; set; }
        public List<ImageItemData> Images { get; set; }
        public List<AgendaEntryData> AgendaEntries { get; set; }
        public List<LyricItemData> Lyrics { get; set; }
    }

    public class ChapterVerseData
    {
        public string BookName { get; set; }
        public int ChapterNumber { get; set; }
        public int VerseNumber { get; set; }
        public string VerseContent { get; set; }
        public bool IsHeader { get; set; }
        public string SourceFilePath { get; set; }
        public string BackgroundSource { get; set; }
        public string BackgroundImagePath { get; set; }
        public string BackgroundColor { get; set; }
        public string TextColor { get; set; }
    }

    public class ImageItemData
    {
        public string ImageName { get; set; }
        public string ImagePath { get; set; }
    }

    public class LyricItemData
    {
        public string LyricName { get; set; }
        public string LyricSinger { get; set; }
        public string Text { get; set; }
        public bool IsBackground { get; set; }
        public string BackgroundSource { get; set; }
        public string SourceFilePath { get; set; }
        public string SourceDisplayName { get; set; }
        public string TextColor { get; set; }
        public string BackgroundColor { get; set; }
        public string BackgroundImagePath { get; set; }
    }

    public class CustomTextData
    {
        public string Header { get; set; }
        public string Body { get; set; }
        public string TextColor { get; set; }
        public string BackgroundColor { get; set; }
        public string BackgroundImagePath { get; set; }
        public string BackgroundSource { get; set; }
    }

    public class TimerData
    {
        public string Header { get; set; }
        public int DurationMinutes { get; set; }
        public string TextColor { get; set; }
        public string BackgroundColor { get; set; }
        public string BackgroundImagePath { get; set; }
        public string BackgroundSource { get; set; }
    }

    public class AgendaEntryData
    {
        public AgendaItemType AgendaItemType { get; set; }
        public ChapterVerseData ChapterVerse { get; set; }
        public ImageItemData Image { get; set; }
        public LyricItemData Lyric { get; set; }
        public LyricReferenceData LyricReference { get; set; }
        public CustomTextData CustomText { get; set; }
        public TimerData Timer { get; set; }
        public VideoItemData Video { get; set; }
        public AudioItemData Audio { get; set; }
    }

    public class VideoItemData
    {
        public string VideoName { get; set; }
        public string VideoPath { get; set; }
        public int DurationSeconds { get; set; }
        public string PlaybackMode { get; set; }
    }

    public class AudioItemData
    {
        public string AudioName { get; set; }
        public string AudioPath { get; set; }
        public int DurationSeconds { get; set; }
        public string PlaybackMode { get; set; }
    }

    public class LyricReferenceData
    {
        public string LyricName { get; set; }
        public string LyricSinger { get; set; }
        public string SourceFilePath { get; set; }
        public int StartIndex { get; set; }
        public string LibraryEntryId { get; set; }
    }

    public class SourcesPersistenceService
    {
        private readonly string _storagePath;
        private readonly XmlSerializer _serializer = new XmlSerializer(typeof(SourcesPersistenceData));

        public SourcesPersistenceService()
        {
            _storagePath = ResolveStoragePath();
        }

        public SourcesPersistenceSnapshot Load()
        {
            try
            {
                if (string.IsNullOrEmpty(_storagePath) || !File.Exists(_storagePath))
                {
                    return null;
                }

                using (var stream = File.OpenRead(_storagePath))
                {
                    var data = _serializer.Deserialize(stream) as SourcesPersistenceData;
                    if (data == null)
                    {
                        return null;
                    }

                    return new SourcesPersistenceSnapshot
                    {
                        ChapterVerses = MapChapterVerseList(data.ChapterVerses),
                        Images = MapImageList(data.Images),
                        AgendaEntries = MapAgendaList(data.AgendaEntries),
                        Lyrics = MapLyricList(data.Lyrics)
                    };
                }
            }
            catch
            {
                return null;
            }
        }

        public void Save(IEnumerable<ChapterVerse> chapterVerses, IEnumerable<ImageItem> images, IEnumerable<AgendaEntry> agendaEntries, IEnumerable<LyricItem> lyrics)
        {
            if (string.IsNullOrEmpty(_storagePath))
            {
                return;
            }

            try
            {
                var data = new SourcesPersistenceData
                {
                    ChapterVerses = MapChapterVerseDataList(chapterVerses),
                    Images = MapImageDataList(images),
                    AgendaEntries = MapAgendaDataList(agendaEntries),
                    Lyrics = MapLyricDataList(lyrics)
                };

                string directory = Path.GetDirectoryName(_storagePath);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                using (var stream = File.Create(_storagePath))
                {
                    _serializer.Serialize(stream, data);
                }
            }
            catch
            {
                // Ignore persistence errors to avoid impacting runtime behaviour.
            }
        }

        private static List<ChapterVerse> MapChapterVerseList(List<ChapterVerseData> dataList)
        {
            var result = new List<ChapterVerse>();
            if (dataList == null)
            {
                return result;
            }

            foreach (ChapterVerseData data in dataList)
            {
                if (data == null)
                {
                    continue;
                }

                result.Add(new ChapterVerse
                {
                    BookName = data.BookName ?? string.Empty,
                    ChapterNumber = data.ChapterNumber,
                    VerseNumber = data.VerseNumber,
                    VerseContent = data.VerseContent ?? string.Empty,
                    IsHeader = data.IsHeader,
                    SourceFilePath = data.SourceFilePath ?? string.Empty,
                    BackgroundSource = data.BackgroundSource ?? string.Empty,
                    BackgroundImagePath = data.BackgroundImagePath ?? string.Empty,
                    BackgroundColor = ParseColor(data.BackgroundColor, Color.FromRgb(30, 30, 30)),
                    TextColor = ParseColor(data.TextColor, Colors.White)
                });
            }

            return result;
        }

        private static List<ImageItem> MapImageList(List<ImageItemData> dataList)
        {
            var result = new List<ImageItem>();
            if (dataList == null)
            {
                return result;
            }

            foreach (ImageItemData data in dataList)
            {
                if (data == null)
                {
                    continue;
                }

                result.Add(new ImageItem
                {
                    ImageName = data.ImageName ?? string.Empty,
                    ImagePath = data.ImagePath ?? string.Empty
                });
            }

            return result;
        }

        private static List<LyricItem> MapLyricList(List<LyricItemData> dataList)
        {
            var result = new List<LyricItem>();
            if (dataList == null)
            {
                return result;
            }

            foreach (LyricItemData data in dataList)
            {
                if (data == null)
                {
                    continue;
                }

                result.Add(new LyricItem
                {
                    LyricName = data.LyricName ?? string.Empty,
                    LyricSinger = data.LyricSinger ?? string.Empty,
                    Text = data.Text ?? string.Empty,
                    IsBackground = data.IsBackground,
                    BackgroundSource = data.BackgroundSource ?? string.Empty,
                    SourceFilePath = string.Empty,
                    TextColor = ParseColor(data.TextColor, Colors.White),
                    BackgroundColor = ParseColor(data.BackgroundColor, Color.FromRgb(30, 30, 30)),
                    BackgroundImagePath = data.BackgroundImagePath ?? string.Empty
                });
            }

            return result;
        }

        private static List<AgendaEntry> MapAgendaList(List<AgendaEntryData> dataList)
        {
            var result = new List<AgendaEntry>();
            if (dataList == null)
            {
                return result;
            }

            foreach (AgendaEntryData data in dataList)
            {
                if (data == null)
                {
                    continue;
                }

                object content = null;
                switch (data.AgendaItemType)
                {
                    case AgendaItemType.ChapterVerse:
                        content = data.ChapterVerse != null
                            ? new ChapterVerse
                            {
                                BookName = data.ChapterVerse.BookName ?? string.Empty,
                                ChapterNumber = data.ChapterVerse.ChapterNumber,
                                VerseNumber = data.ChapterVerse.VerseNumber,
                                VerseContent = data.ChapterVerse.VerseContent ?? string.Empty
                            }
                            : null;
                        break;
                    case AgendaItemType.Image:
                        content = data.Image != null
                            ? new ImageItem
                            {
                                ImageName = data.Image.ImageName ?? string.Empty,
                                ImagePath = data.Image.ImagePath ?? string.Empty
                            }
                            : null;
                        break;
                    case AgendaItemType.Lyric:
                        if (data.LyricReference != null)
                        {
                            content = new LyricAgendaReference
                            {
                                LyricName = data.LyricReference.LyricName ?? string.Empty,
                                LyricSinger = data.LyricReference.LyricSinger ?? string.Empty,
                                SourceFilePath = string.Empty,
                                StartIndex = data.LyricReference.StartIndex,
                                LibraryEntryId = data.LyricReference.LibraryEntryId ?? string.Empty
                            };
                        }
                        else
                        {
                            content = data.Lyric != null
                                ? new LyricItem
                                {
                                    LyricName = data.Lyric.LyricName ?? string.Empty,
                                    LyricSinger = data.Lyric.LyricSinger ?? string.Empty,
                                    Text = data.Lyric.Text ?? string.Empty,
                                    IsBackground = data.Lyric.IsBackground,
                                    BackgroundSource = data.Lyric.BackgroundSource ?? string.Empty,
                                    SourceFilePath = data.Lyric.SourceFilePath ?? string.Empty,
                                    SourceDisplayName = !string.IsNullOrEmpty(data.Lyric.SourceDisplayName)
                                        ? data.Lyric.SourceDisplayName
                                        : Path.GetFileName(data.Lyric.SourceFilePath ?? string.Empty),
                                    TextColor = ParseColor(data.Lyric.TextColor, Colors.White),
                                    BackgroundColor = ParseColor(data.Lyric.BackgroundColor, Color.FromRgb(30, 30, 30)),
                                    BackgroundImagePath = data.Lyric.BackgroundImagePath ?? string.Empty
                                }
                                : null;
                        }
                    break;
                    case AgendaItemType.CustomText:
                        content = data.CustomText != null
                            ? new CustomTextPayload
                            {
                                Header = data.CustomText.Header ?? string.Empty,
                                Body = data.CustomText.Body ?? string.Empty,
                                TextColor = ParseColor(data.CustomText.TextColor, CustomTextPayload.DefaultTextColor),
                                BackgroundColor = ParseColor(data.CustomText.BackgroundColor, CustomTextPayload.DefaultBackgroundColor),
                                BackgroundImagePath = data.CustomText.BackgroundImagePath ?? string.Empty,
                                BackgroundSource = data.CustomText.BackgroundSource ?? string.Empty
                            }
                            : null;
                        break;
                    case AgendaItemType.Timer:
                        content = data.Timer != null
                            ? new TimerPayload
                            {
                                TimerId = Guid.NewGuid(),
                                EventHeader = data.Timer.Header ?? string.Empty,
                                EventDurationMinutes = Math.Max(0, data.Timer.DurationMinutes),
                                TextColor = ParseColor(data.Timer.TextColor, TimerPayload.DefaultTextColor),
                                BackgroundColor = ParseColor(data.Timer.BackgroundColor, TimerPayload.DefaultBackgroundColor),
                                BackgroundImagePath = data.Timer.BackgroundImagePath ?? string.Empty,
                                BackgroundSource = data.Timer.BackgroundSource ?? string.Empty
                            }
                            : null;
                        break;
                    case AgendaItemType.Video:
                        content = data.Video != null
                            ? new VideoItem
                            {
                                VideoName = data.Video.VideoName ?? string.Empty,
                                VideoPath = data.Video.VideoPath ?? string.Empty,
                                DurationSeconds = Math.Max(0, data.Video.DurationSeconds),
                                PlaybackMode = ParseVideoPlaybackMode(data.Video.PlaybackMode)
                            }
                            : null;
                        break;
                    case AgendaItemType.Audio:
                        content = data.Audio != null
                            ? new AudioItem
                            {
                                AudioName = data.Audio.AudioName ?? string.Empty,
                                AudioPath = data.Audio.AudioPath ?? string.Empty,
                                DurationSeconds = Math.Max(0, data.Audio.DurationSeconds),
                                PlaybackMode = ParseVideoPlaybackMode(data.Audio.PlaybackMode)
                            }
                            : null;
                        break;
                }

                if (content == null)
                {
                    continue;
                }

                result.Add(new AgendaEntry
                {
                    AgendaEntryType = data.AgendaItemType,
                    Content = content
                });
            }

            return result;
        }

        private static List<ChapterVerseData> MapChapterVerseDataList(IEnumerable<ChapterVerse> items)
        {
            var result = new List<ChapterVerseData>();
            if (items == null)
            {
                return result;
            }

            foreach (ChapterVerse verse in items)
            {
                if (verse == null)
                {
                    continue;
                }

                result.Add(new ChapterVerseData
                {
                    BookName = verse.BookName ?? string.Empty,
                    ChapterNumber = verse.ChapterNumber,
                    VerseNumber = verse.VerseNumber,
                    VerseContent = verse.VerseContent ?? string.Empty,
                    IsHeader = verse.IsHeader,
                    SourceFilePath = verse.SourceFilePath ?? string.Empty,
                    BackgroundSource = verse.BackgroundSource ?? string.Empty,
                    BackgroundImagePath = verse.BackgroundImagePath ?? string.Empty,
                    BackgroundColor = ColorToString(verse.BackgroundColor),
                    TextColor = ColorToString(verse.TextColor)
                });
            }

            return result;
        }

        private static List<ImageItemData> MapImageDataList(IEnumerable<ImageItem> items)
        {
            var result = new List<ImageItemData>();
            if (items == null)
            {
                return result;
            }

            foreach (ImageItem item in items)
            {
                if (item == null)
                {
                    continue;
                }

                result.Add(new ImageItemData
                {
                    ImageName = item.ImageName ?? string.Empty,
                    ImagePath = item.ImagePath ?? string.Empty
                });
            }

            return result;
        }

        private static List<LyricItemData> MapLyricDataList(IEnumerable<LyricItem> items)
        {
            var result = new List<LyricItemData>();
            if (items == null)
            {
                return result;
            }

            foreach (LyricItem item in items)
            {
                if (item == null)
                {
                    continue;
                }

                result.Add(new LyricItemData
                {
                    LyricName = item.LyricName ?? string.Empty,
                    LyricSinger = item.LyricSinger ?? string.Empty,
                    Text = item.Text ?? string.Empty,
                    IsBackground = item.IsBackground,
                    BackgroundSource = item.BackgroundSource ?? string.Empty,
                    SourceFilePath = item.SourceFilePath ?? string.Empty,
                    SourceDisplayName = item.SourceDisplayName ?? string.Empty,
                    TextColor = ColorToString(item.TextColor),
                    BackgroundColor = ColorToString(item.BackgroundColor),
                    BackgroundImagePath = item.BackgroundImagePath ?? string.Empty
                });
            }

            return result;
        }

        private static List<AgendaEntryData> MapAgendaDataList(IEnumerable<AgendaEntry> items)
        {
            var result = new List<AgendaEntryData>();
            if (items == null)
            {
                return result;
            }

            foreach (AgendaEntry entry in items)
            {
                if (entry == null)
                {
                    continue;
                }

                var data = new AgendaEntryData
                {
                    AgendaItemType = entry.AgendaEntryType
                };

                switch (entry.AgendaEntryType)
                {
                    case AgendaItemType.ChapterVerse:
                        data.ChapterVerse = MapChapterVerse(entry.Content as ChapterVerse);
                        break;
                    case AgendaItemType.Image:
                        data.Image = MapImage(entry.Content as ImageItem);
                        break;
                    case AgendaItemType.Lyric:
                        var lyricItem = entry.Content as LyricItem;
                        if (lyricItem != null)
                        {
                            data.Lyric = MapLyric(lyricItem);
                        }
                        else
                        {
                            data.LyricReference = MapLyricReference(entry.Content as LyricAgendaReference);
                        }
                        break;
                    case AgendaItemType.CustomText:
                        data.CustomText = MapCustomText(entry.Content as CustomTextPayload);
                        break;
                    case AgendaItemType.Timer:
                        data.Timer = MapTimer(entry.Content as TimerPayload);
                        break;
                    case AgendaItemType.Video:
                        data.Video = MapVideo(entry.Content as VideoItem);
                        break;
                    case AgendaItemType.Audio:
                        data.Audio = MapAudio(entry.Content as AudioItem);
                        break;
                }

                if (data.ChapterVerse == null &&
                    data.Image == null &&
                    data.Lyric == null &&
                    data.LyricReference == null &&
                    data.CustomText == null &&
                    data.Timer == null &&
                    data.Video == null &&
                    data.Audio == null)
                {
                    continue;
                }

                result.Add(data);
            }

            return result;
        }

        private static ChapterVerseData MapChapterVerse(ChapterVerse verse)
        {
            if (verse == null)
            {
                return null;
            }

            return new ChapterVerseData
            {
                BookName = verse.BookName ?? string.Empty,
                ChapterNumber = verse.ChapterNumber,
                VerseNumber = verse.VerseNumber,
                VerseContent = verse.VerseContent ?? string.Empty,
                IsHeader = verse.IsHeader,
                SourceFilePath = verse.SourceFilePath ?? string.Empty,
                BackgroundSource = verse.BackgroundSource ?? string.Empty,
                BackgroundImagePath = verse.BackgroundImagePath ?? string.Empty,
                BackgroundColor = ColorToString(verse.BackgroundColor),
                TextColor = ColorToString(verse.TextColor)
            };
        }

        private static ImageItemData MapImage(ImageItem image)
        {
            if (image == null)
            {
                return null;
            }

            return new ImageItemData
            {
                ImageName = image.ImageName ?? string.Empty,
                ImagePath = image.ImagePath ?? string.Empty
            };
        }

        private static VideoItemData MapVideo(VideoItem video)
        {
            if (video == null)
            {
                return null;
            }

            return new VideoItemData
            {
                VideoName = video.VideoName ?? string.Empty,
                VideoPath = video.VideoPath ?? string.Empty,
                DurationSeconds = Math.Max(0, video.DurationSeconds),
                PlaybackMode = video.PlaybackMode.ToString()
            };
        }

        private static AudioItemData MapAudio(AudioItem audio)
        {
            if (audio == null)
            {
                return null;
            }

            return new AudioItemData
            {
                AudioName = audio.AudioName ?? string.Empty,
                AudioPath = audio.AudioPath ?? string.Empty,
                DurationSeconds = Math.Max(0, audio.DurationSeconds),
                PlaybackMode = audio.PlaybackMode.ToString()
            };
        }

        private static VideoPlaybackMode ParseVideoPlaybackMode(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return VideoPlaybackMode.Infinito;
            }

            try
            {
                return (VideoPlaybackMode)Enum.Parse(typeof(VideoPlaybackMode), value, true);
            }
            catch
            {
                return VideoPlaybackMode.Infinito;
            }
        }

        private static LyricItemData MapLyric(LyricItem lyric)
        {
            if (lyric == null)
            {
                return null;
            }

            return new LyricItemData
            {
                LyricName = lyric.LyricName ?? string.Empty,
                LyricSinger = lyric.LyricSinger ?? string.Empty,
                Text = lyric.Text ?? string.Empty,
                IsBackground = lyric.IsBackground,
                BackgroundSource = lyric.BackgroundSource ?? string.Empty,
                SourceFilePath = string.Empty,
                SourceDisplayName = lyric.SourceDisplayName ?? string.Empty,
                TextColor = ColorToString(lyric.TextColor),
                BackgroundColor = ColorToString(lyric.BackgroundColor),
                BackgroundImagePath = lyric.BackgroundImagePath ?? string.Empty
            };
        }

        private static LyricReferenceData MapLyricReference(LyricAgendaReference reference)
        {
            if (reference == null)
            {
                return null;
            }

            return new LyricReferenceData
            {
                LyricName = reference.LyricName ?? string.Empty,
                LyricSinger = reference.LyricSinger ?? string.Empty,
                SourceFilePath = string.Empty,
                StartIndex = reference.StartIndex,
                LibraryEntryId = reference.LibraryEntryId ?? string.Empty
            };
        }

        private static CustomTextData MapCustomText(CustomTextPayload payload)
        {
            if (payload == null)
            {
                return null;
            }

            return new CustomTextData
            {
                Header = payload.Header ?? string.Empty,
                Body = payload.Body ?? string.Empty,
                TextColor = ColorToString(payload.TextColor),
                BackgroundColor = ColorToString(payload.BackgroundColor),
                BackgroundImagePath = payload.BackgroundImagePath ?? string.Empty,
                BackgroundSource = payload.BackgroundSource ?? string.Empty
            };
        }

        private static TimerData MapTimer(TimerPayload payload)
        {
            if (payload == null)
            {
                return null;
            }

            return new TimerData
            {
                Header = payload.EventHeader ?? string.Empty,
                DurationMinutes = Math.Max(0, payload.EventDurationMinutes),
                TextColor = ColorToString(payload.TextColor),
                BackgroundColor = ColorToString(payload.BackgroundColor),
                BackgroundImagePath = payload.BackgroundImagePath ?? string.Empty,
                BackgroundSource = payload.BackgroundSource ?? string.Empty
            };
        }

        private static Color ParseColor(string value, Color fallback)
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

            uint parsed;
            if (uint.TryParse(trimmed, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out parsed))
            {
                byte a = (byte)((parsed >> 24) & 0xFF);
                byte r = (byte)((parsed >> 16) & 0xFF);
                byte g = (byte)((parsed >> 8) & 0xFF);
                byte b = (byte)(parsed & 0xFF);
                return Color.FromArgb(a, r, g, b);
            }

            try
            {
                return (Color)ColorConverter.ConvertFromString(value);
            }
            catch
            {
                return fallback;
            }
        }

        private static string ColorToString(Color color)
        {
            return string.Format(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}{3:X2}", color.A, color.R, color.G, color.B);
        }

        private static string ResolveStoragePath()
        {
            try
            {
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                if (!string.IsNullOrEmpty(appData))
                {
                    string folder = Path.Combine(appData, "pantalla");
                    return Path.Combine(folder, "sourcesState.xml");
                }
            }
            catch
            {
                // Ignore and fall back to local directory.
            }

            try
            {
                string baseDirectory = AppDomain.CurrentDomain.BaseDirectory ?? string.Empty;
                return Path.Combine(baseDirectory, "sourcesState.xml");
            }
            catch
            {
                return null;
            }
        }
    }
}
