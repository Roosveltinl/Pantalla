using System;
using System.Collections.Generic;
using System.Windows.Media;
using System.Xml.Serialization;

namespace pantalla.Models
{
    // Data structures for the CAPITULOS list
    public class ChapterVerse
    {
        public string BookName { get; set; }
        public int ChapterNumber { get; set; }
        public int VerseNumber { get; set; }
        public string VerseContent { get; set; }
        public bool IsHeader { get; set; }
        public string SourceFilePath { get; set; }
        public string BackgroundSource { get; set; }
        public string BackgroundImagePath { get; set; }
        public Color BackgroundColor { get; set; }
        public Color TextColor { get; set; }

        [XmlIgnore]
        public Brush BackgroundBrush { get; set; }

        [XmlIgnore]
        public Brush TextBrush { get; set; }

        public string Reference
        {
            get
            {
                // The blue reference text for the CAP�TULO list
                return string.Format("{0} {1}:{2}", BookName, ChapterNumber, VerseNumber);
            }
        }
    }

    // Data structure for the IMAGENES list
    public class ImageItem
    {
        public string ImageName { get; set; }
        public string ImagePath { get; set; }
        // public string ImageThumbnail { get; set; }
    }

    // Data structure for the LIRICAS list
    public class LyricItem
    {
        public string LyricName { get; set; }
        public string LyricSinger { get; set; }
        public string Text { get; set; }
        public bool IsBackground { get; set; }
        public string BackgroundSource { get; set; }
        public string SourceFilePath { get; set; }
        public string SourceDisplayName { get; set; }
        public bool IsTooLong { get; set; }
        public Color TextColor { get; set; }
        public Color BackgroundColor { get; set; }
        public string BackgroundImagePath { get; set; }

        [XmlIgnore]
        public Brush BackgroundBrush { get; set; }

        [XmlIgnore]
        public Brush TextBrush { get; set; }
    }


    // Data structures for the SECUENCIA list
    public enum AgendaItemType { ChapterVerse, Image, Lyric, CustomText, Timer, Video, Audio }

    public enum VideoPlaybackMode
    {
        Temporal,
        Infinito
    }

    public class AgendaEntry
    {
        public AgendaItemType AgendaEntryType { get; set; }
        public object Content { get; set; }

        public string DisplayText
        {
            get
            {
                if (AgendaEntryType == AgendaItemType.ChapterVerse)
                {
                    var cv = Content as ChapterVerse;
                    string fullVerse = cv != null ? cv.VerseContent : "Chapter/Verse";
                    // Displaying the first 40 chars of the verse
                    return fullVerse.Length > 40 ? fullVerse.Substring(0, 40) + "..." : fullVerse;
                }
                if (AgendaItemType.Image == AgendaEntryType)
                {
                    var img = Content as ImageItem;
                    return img != null ? string.Format("[IMAGEN] {0}", img.ImageName) : "Image";
                }
                if (AgendaItemType.Lyric == AgendaEntryType)
                {
                    var lyr = Content as LyricItem;
                    if (lyr == null)
                    {
                        var reference = Content as LyricAgendaReference;
                        if (reference != null)
                        {
                            string name = reference.LyricName ?? string.Empty;
                            return string.IsNullOrEmpty(name) ? "Lyric" : name;
                        }
                        return "Lyric";
                    }

                    string display = (!string.IsNullOrEmpty(lyr.Text) && lyr.Text.Trim().Length > 0)
                        ? lyr.Text
                        : ((!string.IsNullOrEmpty(lyr.LyricName) && lyr.LyricName.Trim().Length > 0) ? lyr.LyricName : lyr.LyricSinger);

                    if (string.IsNullOrEmpty(display) || display.Trim().Length == 0)
                    {
                        display = "Lyric";
                    }
                    else if (display.Length > 40)
                    {
                        display = display.Substring(0, 40) + "...";
                    }

                    return display;
                }
                if (AgendaItemType.CustomText == AgendaEntryType)
                {
                    var payload = Content as CustomTextPayload;
                    if (payload == null)
                    {
                        return "Custom Text";
                    }

                    string header = payload.Header ?? string.Empty;
                    string body = payload.Body ?? string.Empty;
                    string trimmedHeader = header.Trim();
                    string source = trimmedHeader.Length > 0 ? trimmedHeader : body.Trim();
                    if (source.Length == 0)
                    {
                        source = string.Empty;
                    }
                    if (source.Length > 40)
                    {
                        source = source.Substring(0, 40) + "...";
                    }

                    return "Texto Personalizado: " + source;
                }
                if (AgendaItemType.Timer == AgendaEntryType)
                {
                    var payload = Content as TimerPayload;
                    if (payload == null)
                    {
                        return "Temporizador";
                    }

                    string header = payload.EventHeader ?? string.Empty;
                    if (!IsNullOrWhiteSpace(header))
                    {
                        return "Temporizador: " + header.Trim();
                    }

                    int minutes = Math.Max(0, payload.EventDurationMinutes);
                    return string.Format("Temporizador: {0} minutos", minutes);
                }
                if (AgendaItemType.Video == AgendaEntryType)
                {
                    var video = Content as VideoItem;
                    if (video == null)
                    {
                        return "Video";
                    }

                    string name = video.VideoName ?? string.Empty;
                    if (IsNullOrWhiteSpace(name))
                    {
                        name = System.IO.Path.GetFileName(video.VideoPath ?? string.Empty);
                    }

                    if (IsNullOrWhiteSpace(name))
                    {
                        name = "Video";
                    }

                    return name.Length > 40 ? name.Substring(0, 40) + "..." : name;
                }
                if (AgendaItemType.Audio == AgendaEntryType)
                {
                    var audio = Content as AudioItem;
                    if (audio == null)
                    {
                        return "Audio";
                    }

                    string name = audio.AudioName ?? string.Empty;
                    if (IsNullOrWhiteSpace(name))
                    {
                        name = System.IO.Path.GetFileName(audio.AudioPath ?? string.Empty);
                    }

                    if (IsNullOrWhiteSpace(name))
                    {
                        name = "Audio";
                    }

                    return name.Length > 40 ? name.Substring(0, 40) + "..." : name;
                }
                return "Unknown Item";
            }
        }

        public string ReferenceText
        {
            get
            {
                if (AgendaItemType.ChapterVerse == AgendaEntryType)
                {
                    var cv = Content as ChapterVerse;
                    return cv != null ? cv.Reference : "";
                }
                if (AgendaItemType.Image == AgendaEntryType)
                {
                    var img = Content as ImageItem;
                    return img != null ? img.ImageName : "";
                }
                if (AgendaItemType.Lyric == AgendaEntryType)
                {
                    var lyr = Content as LyricItem;
                    if (lyr == null)
                    {
                        var reference = Content as LyricAgendaReference;
                        if (reference == null)
                        {
                            return string.Empty;
                        }

                        return reference.LyricName ?? string.Empty;
                    }

                    if (!string.IsNullOrEmpty(lyr.Text) && lyr.Text.Trim().Length > 0)
                    {
                        return lyr.Text;
                    }

                    if (!string.IsNullOrEmpty(lyr.LyricName) && lyr.LyricName.Trim().Length > 0)
                    {
                        return lyr.LyricName;
                    }

                    return lyr.LyricSinger ?? string.Empty;
                }
                if (AgendaItemType.CustomText == AgendaEntryType)
                {
                    var payload = Content as CustomTextPayload;
                    if (payload == null)
                    {
                        return string.Empty;
                    }

                    string header = (payload.Header ?? string.Empty).Trim();
                    if (header.Length > 0)
                    {
                        return header;
                    }

                    return (payload.Body ?? string.Empty).Trim();
                }
                if (AgendaItemType.Timer == AgendaEntryType)
                {
                    var payload = Content as TimerPayload;
                    if (payload == null)
                    {
                        return string.Empty;
                    }

                    string header = (payload.EventHeader ?? string.Empty).Trim();
                    if (header.Length > 0)
                    {
                        return header;
                    }

                    return string.Format("{0} minutos", Math.Max(0, payload.EventDurationMinutes));
                }
                if (AgendaItemType.Audio == AgendaEntryType)
                {
                    var audio = Content as AudioItem;
                    if (audio == null)
                    {
                        return string.Empty;
                    }

                    string name = audio.AudioName ?? string.Empty;
                    if (IsNullOrWhiteSpace(name))
                    {
                        name = System.IO.Path.GetFileName(audio.AudioPath ?? string.Empty);
                    }

                    return name ?? string.Empty;
                }
                return "";
            }
        }

        private static bool IsNullOrWhiteSpace(string value)
        {
            return string.IsNullOrEmpty(value) || value.Trim().Length == 0;
        }
    }

    public class ChapterGroup
    {
        public string BookName { get; set; }
        public int ChapterNumber { get; set; }
        public List<ChapterVerse> Verses { get; private set; }

        public string DisplayText
        {
            get { return string.Format("{0} {1}", BookName, ChapterNumber); }
        }

        public override string ToString()
        {
            return DisplayText;
        }

        public ChapterGroup()
        {
            Verses = new List<ChapterVerse>();
        }
    }

    public class ChapterSelectedEventArgs : EventArgs
    {
        public ChapterSelectedEventArgs(ChapterGroup chapter, int? startVerse, int? endVerse)
        {
            Chapter = chapter;
            StartVerseNumber = startVerse;
            EndVerseNumber = endVerse;
        }

        public ChapterGroup Chapter { get; private set; }
        public int? StartVerseNumber { get; private set; }
        public int? EndVerseNumber { get; private set; }
    }

    public class ChapterVerseEventArgs : EventArgs
    {
        public ChapterVerseEventArgs(ChapterVerse verse, int index)
        {
            Verse = verse;
            Index = index;
        }

        public ChapterVerse Verse { get; private set; }
        public int Index { get; private set; }
    }

    public class CustomTextPayload
    {
        public static readonly Color DefaultTextColor = Colors.White;
        public static readonly Color DefaultBackgroundColor = Color.FromRgb(30, 30, 30);

        public CustomTextPayload()
        {
            TextColor = DefaultTextColor;
            BackgroundColor = DefaultBackgroundColor;
            BackgroundImagePath = string.Empty;
            BackgroundSource = string.Empty;
        }

        public string Header { get; set; }
        public string Body { get; set; }
        public Color TextColor { get; set; }
        public Color BackgroundColor { get; set; }
        public string BackgroundImagePath { get; set; }
        public string BackgroundSource { get; set; }

        public CustomTextPayload Clone()
        {
            return new CustomTextPayload
            {
                Header = Header ?? string.Empty,
                Body = Body ?? string.Empty,
                TextColor = TextColor,
                BackgroundColor = BackgroundColor,
                BackgroundImagePath = BackgroundImagePath ?? string.Empty,
                BackgroundSource = BackgroundSource ?? string.Empty
            };
        }
    }

    public class TimerPayload
    {
        public static readonly Color DefaultTextColor = Colors.White;
        public static readonly Color DefaultBackgroundColor = Color.FromRgb(30, 30, 30);

        public TimerPayload()
        {
            TimerId = Guid.NewGuid();
            EventHeader = string.Empty;
            EventDurationMinutes = 0;
            TextColor = DefaultTextColor;
            BackgroundColor = DefaultBackgroundColor;
            BackgroundImagePath = string.Empty;
            BackgroundSource = string.Empty;
        }

        public string EventHeader { get; set; }
        public int EventDurationMinutes { get; set; }
        public Color TextColor { get; set; }
        public Color BackgroundColor { get; set; }
        public string BackgroundImagePath { get; set; }
        public string BackgroundSource { get; set; }
        public Guid TimerId { get; set; }

        public TimerPayload Clone()
        {
            return new TimerPayload
            {
                TimerId = TimerId,
                EventHeader = EventHeader ?? string.Empty,
                EventDurationMinutes = EventDurationMinutes,
                TextColor = TextColor,
                BackgroundColor = BackgroundColor,
                BackgroundImagePath = BackgroundImagePath ?? string.Empty,
                BackgroundSource = BackgroundSource ?? string.Empty
            };
        }
    }

    public class CustomTextEventArgs : EventArgs
    {
        public CustomTextEventArgs(CustomTextPayload payload)
        {
            Payload = payload != null ? payload.Clone() : new CustomTextPayload();
        }

        public CustomTextPayload Payload { get; private set; }
        public string Header { get { return Payload.Header ?? string.Empty; } }
        public string Body { get { return Payload.Body ?? string.Empty; } }
        public Color TextColor { get { return Payload.TextColor; } }
        public Color BackgroundColor { get { return Payload.BackgroundColor; } }
        public string BackgroundImagePath { get { return Payload.BackgroundImagePath; } }
        public string BackgroundSource { get { return Payload.BackgroundSource ?? string.Empty; } }
    }

    public class TimerEventArgs : EventArgs
    {
        public TimerEventArgs(TimerPayload payload)
        {
            Payload = payload != null ? payload.Clone() : new TimerPayload();
        }

        public TimerPayload Payload { get; private set; }
        public string EventHeader { get { return Payload.EventHeader ?? string.Empty; } }
        public int EventDurationMinutes { get { return Payload.EventDurationMinutes; } }
        public Color TextColor { get { return Payload.TextColor; } }
        public Color BackgroundColor { get { return Payload.BackgroundColor; } }
        public string BackgroundImagePath { get { return Payload.BackgroundImagePath; } }
        public string BackgroundSource { get { return Payload.BackgroundSource ?? string.Empty; } }
    }

    public class ImagePreviewEventArgs : EventArgs
    {
        public ImagePreviewEventArgs(ImageItem image)
        {
            Image = image;
        }

        public ImageItem Image { get; private set; }
    }

    public class LyricEventArgs : EventArgs
    {
        public LyricEventArgs(LyricItem lyric, int index)
        {
            Lyric = lyric;
            Index = index;
        }

        public LyricEventArgs(LyricLibraryEntry entry)
        {
            LibraryEntry = entry;
            Index = 0;
        }

        public LyricItem Lyric { get; private set; }
        public LyricLibraryEntry LibraryEntry { get; private set; }
        public int Index { get; private set; }
    }

    public class AgendaEntryEventArgs : EventArgs
    {
        public AgendaEntryEventArgs(AgendaEntry entry, int index)
        {
            Entry = entry;
            Index = index;
        }

        public AgendaEntry Entry { get; private set; }
        public int Index { get; private set; }
    }

    public class VideoItem
    {
        public VideoItem()
        {
            PlaybackMode = VideoPlaybackMode.Infinito;
            DurationSeconds = 0;
        }

        public string VideoName { get; set; }
        public string VideoPath { get; set; }
        public int DurationSeconds { get; set; }
        public VideoPlaybackMode PlaybackMode { get; set; }

        [XmlIgnore]
        public string DurationDisplay
        {
            get { return FormatDuration(DurationSeconds); }
        }

        [XmlIgnore]
        public string PlaybackModeDisplay
        {
            get { return PlaybackMode == VideoPlaybackMode.Infinito ? "INFINITO" : "TEMPORAL"; }
        }

        public static string FormatDuration(int seconds)
        {
            if (seconds <= 0)
            {
                return "--:--";
            }

            var duration = TimeSpan.FromSeconds(seconds);
            if (duration.TotalHours >= 1)
            {
                return string.Format("{0:D2}:{1:D2}:{2:D2}", (int)duration.TotalHours, duration.Minutes, duration.Seconds);
            }

            return string.Format("{0:D2}:{1:D2}", duration.Minutes, duration.Seconds);
        }
    }

    public class AudioItem
    {
        public string AudioName { get; set; }
        public string AudioPath { get; set; }
        public int DurationSeconds { get; set; }
        public VideoPlaybackMode PlaybackMode { get; set; }

        [XmlIgnore]
        public string DurationDisplay
        {
            get { return VideoItem.FormatDuration(DurationSeconds); }
        }

        [XmlIgnore]
        public string PlaybackModeDisplay
        {
            get { return PlaybackMode == VideoPlaybackMode.Infinito ? "INFINITO" : "TEMPORAL"; }
        }
    }

    public class LyricAgendaReference
    {
        public string LyricName { get; set; }
        public string LyricSinger { get; set; }
        public string SourceFilePath { get; set; }
        public int StartIndex { get; set; }
        public string LibraryEntryId { get; set; }
    }

    public class LyricLibraryEntry
    {
        public string Id { get; set; }
        public string LyricName { get; set; }
        public string SingerName { get; set; }
        public string BackgroundSpecification { get; set; }
        public string SourceFilePath { get; set; }
        public string SourceDisplayName { get; set; }
        public List<string> LyricItems { get; set; }
    }
}
