using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;
using pantalla;
using pantalla.Models;
using pantalla.Services;

namespace pantalla.Views
{
    public partial class SourcesSection : UserControl
    {
        private readonly ObservableCollection<ChapterVerse> _chapterVerses = new ObservableCollection<ChapterVerse>();
        private readonly ObservableCollection<ImageItem> _resources = new ObservableCollection<ImageItem>();
        private readonly ObservableCollection<AgendaEntry> _AgendaEntries = new ObservableCollection<AgendaEntry>();
        private readonly ObservableCollection<LyricItem> _lyrics = new ObservableCollection<LyricItem>();
        private const int LyricProjectionCharacterLimit = 180;
        private static readonly Color DefaultLyricTextColor = Colors.White;
        private static readonly Color DefaultLyricBackgroundColor = Color.FromRgb(30, 30, 30);
        private static readonly Brush DefaultLyricBackgroundBrush = CreateDefaultLyricBrush();
        private static readonly Color DefaultChapterTextColor = Colors.White;
        private static readonly Color DefaultChapterBackgroundColor = Color.FromRgb(30, 30, 30);
        private readonly SourcesPersistenceService _sourcesPersistenceService;
        private bool _isRestoringSourcesState;
        private bool _skipNextChapterPersistOnClear;
        private bool _hasRestoredChapterVerses;
        private bool _suppressChapterSelectionNotification;
        private LyricItem _currentPreviewLyricItem;
        private int _currentPreviewLyricIndex = -1;
        private readonly Dictionary<string, ChapterVisualStyle> _chapterStyles = new Dictionary<string, ChapterVisualStyle>(StringComparer.OrdinalIgnoreCase);
        private readonly ChapterVisualStyle _globalChapterStyle = new ChapterVisualStyle();
        private readonly LyricVisualStyle _globalLyricStyle = new LyricVisualStyle();
        private readonly LyricLibraryService _lyricLibraryService = new LyricLibraryService();
        private LyricManagementWindow _lyricManagementWindow;
        private bool _hasCustomLyricStyle;
        private string _currentLyricSourcePath = string.Empty;
        private static readonly string[] AudioExtensions = new[] { ".mp3", ".wav", ".wma", ".aac", ".ogg", ".flac", ".m4a" };

        private sealed class ChapterVisualStyle
        {
            public Color TextColor;
            public Color BackgroundColor;
            public string BackgroundImagePath;
            public string BackgroundSource;

            public ChapterVisualStyle()
            {
                TextColor = DefaultChapterTextColor;
                BackgroundColor = DefaultChapterBackgroundColor;
                BackgroundImagePath = string.Empty;
                BackgroundSource = ColorToString(DefaultChapterBackgroundColor);
            }

            public void CopyFrom(ChapterVisualStyle other)
            {
                if (other == null)
                {
                    return;
                }

                TextColor = other.TextColor;
                BackgroundColor = other.BackgroundColor;
                BackgroundImagePath = other.BackgroundImagePath;
                BackgroundSource = other.BackgroundSource;
            }
        }

        private sealed class LyricVisualStyle
        {
            public Color TextColor;
            public Color BackgroundColor;
            public string BackgroundImagePath;
            public string BackgroundSource;

            public LyricVisualStyle()
            {
                TextColor = DefaultLyricTextColor;
                BackgroundColor = DefaultLyricBackgroundColor;
                BackgroundImagePath = string.Empty;
                BackgroundSource = ColorToString(DefaultLyricBackgroundColor);
            }

            public void CopyFrom(LyricItem lyric)
            {
                if (lyric == null)
                {
                    TextColor = DefaultLyricTextColor;
                    BackgroundColor = DefaultLyricBackgroundColor;
                    BackgroundImagePath = string.Empty;
                    BackgroundSource = ColorToString(DefaultLyricBackgroundColor);
                    return;
                }

                TextColor = EnsureColor(lyric.TextColor, DefaultLyricTextColor);
                BackgroundColor = EnsureColor(lyric.BackgroundColor, DefaultLyricBackgroundColor);
                BackgroundImagePath = lyric.BackgroundImagePath ?? string.Empty;

                string source = lyric.BackgroundSource ?? string.Empty;
                if (string.IsNullOrEmpty(source))
                {
                    source = string.IsNullOrEmpty(BackgroundImagePath)
                        ? ColorToString(BackgroundColor)
                        : BackgroundImagePath;
                }

                BackgroundSource = source;
            }

            public void ApplyTo(LyricItem lyric)
            {
                if (lyric == null)
                {
                    return;
                }

                lyric.TextColor = TextColor;
                lyric.BackgroundColor = BackgroundColor;
                lyric.BackgroundImagePath = BackgroundImagePath;
                lyric.BackgroundSource = string.IsNullOrEmpty(BackgroundImagePath) ? BackgroundSource : BackgroundImagePath;
            }

            public bool IsDefault()
            {
                return TextColor == DefaultLyricTextColor
                    && BackgroundColor == DefaultLyricBackgroundColor
                    && string.IsNullOrEmpty(BackgroundImagePath);
            }
        }

        private Point? _dragStartPoint;
        private ListBox _dragSource;
        private bool _suppressAgendaSelectionNotification;

        public event EventHandler<ChapterVerseEventArgs> ChapterVersePreviewRequested;
        public event EventHandler<ImagePreviewEventArgs> ResourcePreviewRequested;
        public event EventHandler<AgendaEntryEventArgs> AgendaEntryPreviewRequested;
        public event EventHandler<ChapterVerseEventArgs> ChapterVerseProjectionRequested;
        public event EventHandler<ImagePreviewEventArgs> ResourceProjectionRequested;
        public event EventHandler<AgendaEntryEventArgs> AgendaEntryProjectionRequested;
        public event EventHandler<LyricEventArgs> LyricPreviewRequested;
        public event EventHandler<LyricEventArgs> LyricProjectionRequested;
        public event EventHandler LyricsUpdated;
        public event EventHandler<CustomTextEventArgs> CustomTextProjectionRequested;
        public event EventHandler<CustomTextEventArgs> CustomTextAddToAgendaRequested;
        public event EventHandler<TimerEventArgs> TimerProjectionRequested;
        public event EventHandler<TimerEventArgs> TimerAddToAgendaRequested;
        public event EventHandler<AgendaEntryEventArgs> AudioPlaybackRequested;

        public SourcesSection()
        {
            InitializeComponent();
            ChapterVerseList.ItemsSource = _chapterVerses;
            LyricsList.ItemsSource = _lyrics;
            AgendaList.ItemsSource = _AgendaEntries;
            _sourcesPersistenceService = new SourcesPersistenceService();
            LoadPersistedSources();
        }

        public ObservableCollection<ImageItem> ResourceItems
        {
            get { return _resources; }
        }

        #region Loading
        public void LoadChapterVerses(IEnumerable<ChapterVerse> verses)
        {
            if (verses == null && _hasRestoredChapterVerses && _chapterVerses.Count > 0)
            {
                SetSelectedVerseIndex(0);
                ChapterVerse notifyVerse = null;
                if (_chapterVerses.Count > 0)
                {
                    if (_chapterVerses[0].IsHeader && _chapterVerses.Count > 1)
                    {
                        notifyVerse = _chapterVerses[1];
                    }
                    else
                    {
                        notifyVerse = _chapterVerses[0];
                    }
                }

                if (notifyVerse != null && !notifyVerse.IsHeader)
                {
                    NotifyChapterPreviewRequested(notifyVerse, 0);
                }

                _hasRestoredChapterVerses = false;
                return;
            }

            _chapterVerses.Clear();

            if (verses != null)
            {
                List<ChapterVerse> verseList = new List<ChapterVerse>();
                foreach (ChapterVerse verse in verses)
                {
                    if (verse != null)
                    {
                        verseList.Add(verse);
                    }
                }

                if (verseList.Count > 0)
                {
                    string key = BuildChapterKey(verseList[0].BookName, verseList[0].ChapterNumber);
                    ChapterVisualStyle style = GetOrCreateChapterStyle(key);
                    ChapterVerse header = CreateChapterHeader(verseList[0], key, style);
                    _chapterVerses.Add(header);

                    foreach (ChapterVerse verse in verseList)
                    {
                        PrepareChapterVerseEntry(verse, key, style);
                        _chapterVerses.Add(verse);
                    }
                }
            }

            RefreshChapterListVisuals();

            int firstContentIndex = _chapterVerses.Count > 0 && _chapterVerses[0].IsHeader ? 1 : 0;
            if (_chapterVerses.Count > firstContentIndex)
            {
                int actualIndex = firstContentIndex > 0 ? firstContentIndex - 1 : firstContentIndex;
                SetSelectedVerseIndex(actualIndex);
                ChapterVerse target = _chapterVerses[firstContentIndex];
                NotifyChapterPreviewRequested(target, actualIndex);
            }
            else
            {
                ChapterVerseList.SelectedIndex = -1;
                NotifyChapterPreviewRequested(null, -1);
            }

            if (verses == null)
            {
                if (_skipNextChapterPersistOnClear)
                {
                    _skipNextChapterPersistOnClear = false;
                    return;
                }
            }

            _hasRestoredChapterVerses = false;
            PersistSourcesData();
        }

        public void SetSelectedVerseIndex(int index)
        {
            int targetIndex = index;

            if (_chapterVerses.Count > 0 && _chapterVerses[0].IsHeader)
            {
                if (index >= 0)
                {
                    targetIndex = index + 1;
                }
            }

            if (targetIndex < 0 || targetIndex >= _chapterVerses.Count)
            {
                _suppressChapterSelectionNotification = true;
                ChapterVerseList.SelectedIndex = -1;
                _suppressChapterSelectionNotification = false;
                return;
            }

            _suppressChapterSelectionNotification = true;
            ChapterVerseList.SelectedIndex = targetIndex;
            ChapterVerseList.ScrollIntoView(ChapterVerseList.SelectedItem);
            _suppressChapterSelectionNotification = false;
        }
        #endregion

        #region Public helpers
        public AgendaEntry AddCustomTextAgenda(CustomTextPayload payload)
        {
            if (payload == null)
            {
                return null;
            }

            CustomTextPayload copy = payload.Clone();
            AgendaEntry entry = CreateAgendaEntryFromCustomText(copy);
            InsertAgendaEntry(entry, _AgendaEntries.Count);
            return entry;
        }

        public AgendaEntry AddTimerAgenda(TimerPayload payload)
        {
            if (payload == null)
            {
                return null;
            }

            TimerPayload copy = payload.Clone();
            AgendaEntry entry = CreateAgendaEntryFromTimer(copy);
            InsertAgendaEntry(entry, _AgendaEntries.Count);
            return entry;
        }

        public IList<AgendaEntry> GetAgendaEntriesSnapshot()
        {
            return new List<AgendaEntry>(_AgendaEntries);
        }

        public IList<ChapterVerse> GetChapterVersesSnapshot()
        {
            return new List<ChapterVerse>(_chapterVerses.Where(cv => cv != null && !cv.IsHeader));
        }

        public IList<ImageItem> GetResourcesSnapshot()
        {
            return new List<ImageItem>(_resources);
        }

        public IList<LyricItem> GetLyricsSnapshot()
        {
            return new List<LyricItem>(_lyrics);
        }

        public IList<LyricLibraryEntry> GetLyricLibraryEntriesSnapshot()
        {
            if (_lyricLibraryService == null)
            {
                return new List<LyricLibraryEntry>();
            }

            List<LyricLibraryEntry> entries = _lyricLibraryService.LoadEntries();
            return entries ?? new List<LyricLibraryEntry>();
        }

        public LyricItem GetLyricAtIndex(int index)
        {
            if (index < 0 || index >= _lyrics.Count)
            {
                return null;
            }

            return _lyrics[index];
        }

        public LyricLibraryEntry CreateLibraryEntryFromFile(string filePath)
        {
            return CreateLibraryEntryFromFile(filePath, false, false, 0);
        }

        public LyricLibraryEntry CreateLibraryEntryFromFile(string filePath, bool forceUppercase, bool includeBlankLines, int linesPerEntry)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
            {
                return null;
            }

            string rawText;
            try
            {
                string[] lines = ReadAllLinesDetectEncoding(filePath);
                rawText = string.Join(Environment.NewLine, lines ?? new string[0]);
            }
            catch
            {
                return null;
            }

            LyricLibraryEntry entry = CreateLibraryEntryFromText(rawText, forceUppercase, includeBlankLines, linesPerEntry);
            if (entry == null)
            {
                return null;
            }

            entry.SourceFilePath = filePath;
            entry.SourceDisplayName = Path.GetFileName(filePath);
            return entry;
        }

        public LyricLibraryEntry CreateLibraryEntryFromText(string rawText, bool forceUppercase, bool includeBlankLines, int linesPerEntry)
        {
            if (IsNullOrWhiteSpace(rawText))
            {
                return null;
            }

            string normalized = rawText.Replace("\r\n", "\n");
            if (forceUppercase)
            {
                normalized = normalized.ToUpperInvariant();
            }

            string[] fragments = normalized.Split(new[] { '\n' }, StringSplitOptions.None);
            var lyricLines = new List<string>();
            foreach (string fragment in fragments)
            {
                string current = fragment ?? string.Empty;
                string cleaned = current.Trim();
                if (cleaned.Length == 0)
                {
                    continue;
                }

                lyricLines.Add(cleaned);
            }

            if (lyricLines.Count == 0)
            {
                return null;
            }

            int groupSize = linesPerEntry > 0 ? linesPerEntry : 0;
            List<string> preparedEntries = PrepareLyricEntries(lyricLines, groupSize, includeBlankLines);

            return new LyricLibraryEntry
            {
                Id = Guid.NewGuid().ToString("N"),
                LyricItems = preparedEntries,
                BackgroundSpecification = string.Empty,
                SourceFilePath = string.Empty,
                SourceDisplayName = "Texto Manual"
            };
        }

        public void ApplyLyricLibraryEntry(LyricLibraryEntry entry)
        {
            if (entry == null)
            {
                return;
            }

            string sourcePath = entry.SourceFilePath ?? string.Empty;
            string lyricName = !string.IsNullOrEmpty(entry.LyricName)
                ? entry.LyricName
                : (entry.SourceDisplayName ?? Path.GetFileNameWithoutExtension(sourcePath) ?? string.Empty);
            string singer = entry.SingerName ?? string.Empty;
            string sourceDisplay = entry.SourceDisplayName ?? Path.GetFileName(sourcePath) ?? string.Empty;

            _lyrics.Clear();

            LyricItem background = CreateBackgroundLyricItem(sourcePath, entry.BackgroundSpecification ?? string.Empty);
            background.LyricName = lyricName;
            background.LyricSinger = singer;
            if (!string.IsNullOrEmpty(sourceDisplay))
            {
                background.SourceDisplayName = sourceDisplay;
            }
            _lyrics.Add(background);

            if (entry.LyricItems != null)
            {
                foreach (string text in entry.LyricItems)
                {
                    LyricItem lyricItem = CreateLyricLineItem(text ?? string.Empty, sourcePath);
                    lyricItem.LyricName = lyricName;
                    lyricItem.LyricSinger = singer;
                    if (!string.IsNullOrEmpty(sourceDisplay))
                    {
                        lyricItem.SourceDisplayName = sourceDisplay;
                    }
                    _lyrics.Add(lyricItem);
                }
            }

            CopyBackgroundStyleToLyrics(background, false);
            _currentLyricSourcePath = sourcePath;
            SetSelectedLyricIndex(GetFirstLyricContentIndex());
            PersistSourcesData();
            RaiseLyricsUpdated();
        }

        public void ScheduleLyricLibraryEntry(LyricLibraryEntry entry)
        {
            if (entry == null)
            {
                return;
            }

            if (string.IsNullOrEmpty(entry.Id))
            {
                entry.Id = Guid.NewGuid().ToString("N");
            }

            string lyricName = !string.IsNullOrEmpty(entry.LyricName)
                ? entry.LyricName
                : (entry.SourceDisplayName ?? string.Empty);

            var reference = new LyricAgendaReference
            {
                LyricName = lyricName ?? string.Empty,
                LyricSinger = entry.SingerName ?? string.Empty,
                SourceFilePath = entry.SourceFilePath ?? string.Empty,
                StartIndex = 0,
                LibraryEntryId = entry.Id
            };

            AgendaEntry AgendaEntry = CreateAgendaEntryFromLyricReference(reference);
            InsertAgendaEntry(AgendaEntry, _AgendaEntries.Count);
        }

        public int ResolveLyricReference(LyricAgendaReference reference)
        {
            if (reference == null)
            {
                return -1;
            }

            int index = FindLyricIndex(reference);
            if (index >= 0)
            {
                return index;
            }

            if (!string.IsNullOrEmpty(reference.LibraryEntryId))
            {
                LyricLibraryEntry libraryEntry = _lyricLibraryService.GetEntryById(reference.LibraryEntryId);
                if (libraryEntry != null)
                {
                    ApplyLyricLibraryEntry(libraryEntry);
                    index = FindLyricIndex(reference);
                    if (index >= 0)
                    {
                        return index;
                    }
                }
            }

            string sourcePath = reference.SourceFilePath ?? string.Empty;
            if (!string.IsNullOrEmpty(sourcePath) && File.Exists(sourcePath))
            {
                try
                {
                    LoadLyricsFromFile(sourcePath);
                    _currentLyricSourcePath = sourcePath;
                }
                catch
                {
                }

                index = FindLyricIndex(reference);
                if (index >= 0)
                {
                    return index;
                }
            }

            return GetFirstLyricContentIndex();
        }

        public void SetSelectedAgendaIndex(int index)
        {
            if (index < -1 || index > _AgendaEntries.Count)
            {
                return;
            }

            _suppressAgendaSelectionNotification = true;
            AgendaList.SelectedIndex = index;
            if (index >= 0 && index < _AgendaEntries.Count)
            {
                AgendaList.ScrollIntoView(AgendaList.SelectedItem);
            }
            _suppressAgendaSelectionNotification = false;

            if (index >= 0 && index < _AgendaEntries.Count)
            {
                NotifyAgendaEntryPreviewRequested(_AgendaEntries[index], index);
            }
            else
            {
                NotifyAgendaEntryPreviewRequested(null, -1);
            }
        }

        public void ClearAgendaSelection()
        {
            SetSelectedAgendaIndex(-1);
        }

        public void SetSelectedResourceIndex(int index)
        {
            if (ResourceList == null)
            {
                return;
            }

            if (index < 0)
            {
                ResourceList.SelectedIndex = -1;
            }
            else
            {
                ResourceList.SelectedIndex = index;
                ResourceList.ScrollIntoView(ResourceList.SelectedItem);
            }
        }

        public void SetSelectedLyricIndex(int index)
        {
            if (LyricsList == null)
            {
                return;
            }

            if (index < 0 || index >= _lyrics.Count)
            {
                LyricsList.SelectedIndex = -1;
                return;
            }

            LyricsList.SelectedIndex = index;
            LyricsList.ScrollIntoView(LyricsList.SelectedItem);
        }

        #region Chapter style helpers

        private void RefreshChapterListVisuals()
        {
            if (ChapterVerseList != null)
            {
                ChapterVerseList.Items.Refresh();
            }
        }

        private static string BuildChapterKey(string bookName, int chapterNumber)
        {
            string normalizedBook = (bookName ?? string.Empty).Trim();
            return string.Format(CultureInfo.InvariantCulture, "{0}|{1}", normalizedBook, chapterNumber);
        }

        private ChapterVisualStyle GetOrCreateChapterStyle(string key)
        {
            if (string.IsNullOrEmpty(key))
            {
                key = string.Empty;
            }

            ChapterVisualStyle style;
            if (!_chapterStyles.TryGetValue(key, out style))
            {
                style = new ChapterVisualStyle();
                style.CopyFrom(_globalChapterStyle);
                _chapterStyles[key] = style;
            }

            return style;
        }

        private ChapterVerse CreateChapterHeader(ChapterVerse source, string key, ChapterVisualStyle style)
        {
            string bookName = source.BookName ?? string.Empty;
            int chapterNumber = source.ChapterNumber;

            var header = new ChapterVerse
            {
                BookName = bookName,
                ChapterNumber = chapterNumber,
                VerseNumber = 0,
                VerseContent = string.Format(CultureInfo.InvariantCulture, "{0} {1}", bookName, chapterNumber),
                IsHeader = true,
                SourceFilePath = key,
                BackgroundColor = style.BackgroundColor,
                BackgroundImagePath = style.BackgroundImagePath,
                BackgroundSource = style.BackgroundSource,
                TextColor = style.TextColor
            };

            RefreshChapterVersePresentation(header);
            return header;
        }

        private void PrepareChapterVerseEntry(ChapterVerse verse, string key, ChapterVisualStyle style)
        {
            verse.IsHeader = false;
            verse.SourceFilePath = key;
            verse.TextColor = style.TextColor;
            verse.BackgroundColor = style.BackgroundColor;
            verse.BackgroundImagePath = style.BackgroundImagePath;
            verse.BackgroundSource = style.BackgroundSource;
            RefreshChapterVersePresentation(verse);
        }

        private void RefreshChapterVersePresentation(ChapterVerse verse)
        {
            if (verse == null)
            {
                return;
            }

            Color textColor = EnsureColor(verse.TextColor, DefaultChapterTextColor);
            verse.TextColor = textColor;
            var textBrush = new SolidColorBrush(textColor);
            textBrush.Freeze();
            verse.TextBrush = textBrush;

            string key = verse.SourceFilePath;
            if (string.IsNullOrEmpty(key))
            {
                key = BuildChapterKey(verse.BookName, verse.ChapterNumber);
                verse.SourceFilePath = key;
            }

            if (verse.IsHeader)
            {
                ChapterVisualStyle style = GetOrCreateChapterStyle(key);
                style.TextColor = textColor;
                style.BackgroundColor = EnsureColor(verse.BackgroundColor, DefaultChapterBackgroundColor);
                style.BackgroundImagePath = verse.BackgroundImagePath ?? string.Empty;
                style.BackgroundSource = verse.BackgroundSource ?? string.Empty;

                verse.BackgroundColor = style.BackgroundColor;
                verse.BackgroundImagePath = style.BackgroundImagePath;
                verse.BackgroundSource = string.IsNullOrEmpty(style.BackgroundImagePath) ? style.BackgroundSource : style.BackgroundImagePath;

                verse.BackgroundBrush = ResolveChapterBackground(style);
            }
            else
            {
                ChapterVisualStyle existingStyle;
                if (_chapterStyles.TryGetValue(key, out existingStyle))
                {
                    var verseTextBrush = new SolidColorBrush(existingStyle.TextColor);
                    verseTextBrush.Freeze();
                    verse.TextBrush = verseTextBrush;
                    verse.TextColor = existingStyle.TextColor;
                }

                verse.BackgroundBrush = null;
            }
        }

        private void UpdateGlobalChapterStyleFromHeader(ChapterVerse header)
        {
            if (header == null)
            {
                var defaults = new ChapterVisualStyle();
                _globalChapterStyle.CopyFrom(defaults);
                return;
            }

            _globalChapterStyle.TextColor = EnsureColor(header.TextColor, DefaultChapterTextColor);
            _globalChapterStyle.BackgroundColor = EnsureColor(header.BackgroundColor, DefaultChapterBackgroundColor);
            _globalChapterStyle.BackgroundImagePath = header.BackgroundImagePath ?? string.Empty;
            if (!string.IsNullOrEmpty(_globalChapterStyle.BackgroundImagePath))
            {
                _globalChapterStyle.BackgroundSource = _globalChapterStyle.BackgroundImagePath;
            }
            else
            {
                string headerSource = header.BackgroundSource ?? string.Empty;
                if (string.IsNullOrEmpty(headerSource))
                {
                    headerSource = ColorToString(_globalChapterStyle.BackgroundColor);
                }
                _globalChapterStyle.BackgroundSource = headerSource;
            }
        }

        private void ApplyGlobalChapterStyleToDictionary()
        {
            foreach (KeyValuePair<string, ChapterVisualStyle> entry in _chapterStyles)
            {
                if (entry.Value != null)
                {
                    entry.Value.CopyFrom(_globalChapterStyle);
                }
            }
        }

        private void ApplyGlobalChapterStyleToVerses()
        {
            foreach (ChapterVerse verse in _chapterVerses)
            {
                if (verse == null)
                {
                    continue;
                }

                if (verse.IsHeader)
                {
                    verse.TextColor = _globalChapterStyle.TextColor;
                    verse.BackgroundColor = _globalChapterStyle.BackgroundColor;
                    verse.BackgroundImagePath = _globalChapterStyle.BackgroundImagePath;
                    verse.BackgroundSource = string.IsNullOrEmpty(_globalChapterStyle.BackgroundImagePath) ? _globalChapterStyle.BackgroundSource : _globalChapterStyle.BackgroundImagePath;
                }
                else
                {
                    verse.TextColor = _globalChapterStyle.TextColor;
                    verse.BackgroundColor = _globalChapterStyle.BackgroundColor;
                    verse.BackgroundImagePath = _globalChapterStyle.BackgroundImagePath;
                    verse.BackgroundSource = string.IsNullOrEmpty(_globalChapterStyle.BackgroundImagePath) ? _globalChapterStyle.BackgroundSource : _globalChapterStyle.BackgroundImagePath;
                }

                RefreshChapterVersePresentation(verse);
            }
        }

        private void ApplyGlobalChapterStyle()
        {
            ApplyGlobalChapterStyleToDictionary();
            ApplyGlobalChapterStyleToVerses();
            RefreshChapterListVisuals();
        }

        private Brush ResolveChapterBackground(ChapterVisualStyle style)
        {
            if (!string.IsNullOrEmpty(style.BackgroundImagePath) && File.Exists(style.BackgroundImagePath))
            {
                Brush brush = TryCreateImageBrush(style.BackgroundImagePath);
                if (brush != null)
                {
                    style.BackgroundSource = style.BackgroundImagePath;
                    return brush;
                }
            }

            if (!string.IsNullOrEmpty(style.BackgroundSource))
            {
                string trimmed = style.BackgroundSource.Trim();
                Color parsed;
                if (trimmed.StartsWith("#", StringComparison.Ordinal) && TryParseColor(trimmed, out parsed))
                {
                    style.BackgroundColor = parsed;
                    var brush = new SolidColorBrush(parsed);
                    brush.Freeze();
                    style.BackgroundImagePath = string.Empty;
                    style.BackgroundSource = ColorToString(parsed);
                    return brush;
                }

                if (File.Exists(trimmed))
                {
                    Brush brush = TryCreateImageBrush(trimmed);
                    if (brush != null)
                    {
                        style.BackgroundImagePath = trimmed;
                        style.BackgroundSource = trimmed;
                        return brush;
                    }
                }
            }

            Color background = EnsureColor(style.BackgroundColor, DefaultChapterBackgroundColor);
            style.BackgroundColor = background;
            style.BackgroundImagePath = string.Empty;
            style.BackgroundSource = ColorToString(background);

            var fallback = new SolidColorBrush(background);
            fallback.Freeze();
            return fallback;
        }

        private void ApplyChapterStyle(string key, Action<ChapterVisualStyle> styleUpdater)
        {
            if (string.IsNullOrEmpty(key) || styleUpdater == null)
            {
                return;
            }

            ChapterVisualStyle style = GetOrCreateChapterStyle(key);
            styleUpdater(style);
            style.TextColor = EnsureColor(style.TextColor, DefaultChapterTextColor);
            style.BackgroundColor = EnsureColor(style.BackgroundColor, DefaultChapterBackgroundColor);
            _globalChapterStyle.CopyFrom(style);
            ApplyGlobalChapterStyle();
            PersistSourcesData();
            RaiseChapterPreviewUpdate(key);
        }

        private ChapterVerse GetChapterHeaderFor(ChapterVerse verse)
        {
            if (verse == null)
            {
                return null;
            }

            string key = verse.SourceFilePath ?? BuildChapterKey(verse.BookName, verse.ChapterNumber);
            return _chapterVerses.FirstOrDefault(cv => cv != null && cv.IsHeader && string.Equals(cv.SourceFilePath ?? BuildChapterKey(cv.BookName, cv.ChapterNumber), key, StringComparison.OrdinalIgnoreCase));
        }

        private ChapterVerse GetChapterContextHeader()
        {
            ChapterVerse selected = ChapterVerseList.SelectedItem as ChapterVerse;
            if (selected != null)
            {
                if (selected.IsHeader)
                {
                    return selected;
                }

                ChapterVerse header = GetChapterHeaderFor(selected);
                if (header != null)
                {
                    return header;
                }
            }

            return _chapterVerses.FirstOrDefault(cv => cv != null && cv.IsHeader);
        }

        private void RaiseChapterPreviewUpdate(string key)
        {
            if (ChapterVerseList == null || string.IsNullOrEmpty(key))
            {
                return;
            }

            var selected = ChapterVerseList.SelectedItem as ChapterVerse;
            if (selected == null)
            {
                return;
            }

            string selectedKey = selected.SourceFilePath ?? BuildChapterKey(selected.BookName, selected.ChapterNumber);
            if (!string.Equals(selectedKey, key, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (selected.IsHeader)
            {
                if (_chapterVerses.Count > 1)
                {
                    ChapterVerse nextVerse = _chapterVerses[1];
                    if (nextVerse != null && !nextVerse.IsHeader)
                    {
                        NotifyChapterPreviewRequested(nextVerse, 0);
                    }
                }
                return;
            }

            int actualIndex = ChapterVerseList.SelectedIndex;
            if (_chapterVerses.Count > 0 && _chapterVerses[0].IsHeader)
            {
                actualIndex = actualIndex - 1;
            }

            if (actualIndex >= 0)
            {
                NotifyChapterPreviewRequested(selected, actualIndex);
            }
        }

        private void CacheChapterStylesFromSnapshot()
        {
            _chapterStyles.Clear();

            foreach (ChapterVerse verse in _chapterVerses)
            {
                if (verse != null && verse.IsHeader)
                {
                    RefreshChapterVersePresentation(verse);
                }
            }

            foreach (ChapterVerse verse in _chapterVerses)
            {
                if (verse != null && !verse.IsHeader)
                {
                    RefreshChapterVersePresentation(verse);
                }
            }
        }

        #endregion

        public int GetSelectedAgendaIndex()
        {
            return AgendaList != null ? AgendaList.SelectedIndex : -1;
        }
        #endregion

        #region Selection handlers
        private void ChapterVerseList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressChapterSelectionNotification)
            {
                return;
            }

            int selectedIndex = ChapterVerseList.SelectedIndex;
            if (selectedIndex < 0 || selectedIndex >= _chapterVerses.Count)
            {
                return;
            }

            ChapterVerse verse = _chapterVerses[selectedIndex];
            if (verse == null)
            {
                return;
            }

            if (verse.IsHeader)
            {
                if (_chapterVerses.Count > 1)
                {
                    SetSelectedVerseIndex(0);
                }
                return;
            }

            int actualIndex = selectedIndex;
            if (_chapterVerses.Count > 0 && _chapterVerses[0].IsHeader)
            {
                actualIndex = selectedIndex - 1;
            }

            if (actualIndex < 0)
            {
                return;
            }

            NotifyChapterPreviewRequested(verse, actualIndex);
        }

        private void ResourceList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            ResourceList.SelectedIndex = -1;
        }

        private void AgendaList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressAgendaSelectionNotification)
            {
                return;
            }

            int index = AgendaList.SelectedIndex;
            if (index < 0 || index >= _AgendaEntries.Count)
            {
                NotifyAgendaEntryPreviewRequested(null, -1);
            }
            else
            {
                NotifyAgendaEntryPreviewRequested(_AgendaEntries[index], index);
            }
        }

        private void LyricsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var lyric = LyricsList.SelectedItem as LyricItem;
            NotifyLyricPreviewRequested(lyric, LyricsList.SelectedIndex);
        }
        #endregion

        #region Chapter verse helper
        private void ChapterVerseList_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                ConfirmChapterVerseSelection();
                e.Handled = true;
            }
        }

        private void ChapterVerseList_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            ConfirmChapterVerseSelection();
        }

        private void ConfirmChapterVerseSelection()
        {
            var verse = ChapterVerseList.SelectedItem as ChapterVerse;
            if (verse == null || verse.IsHeader)
            {
                return;
            }

            int actualIndex = ChapterVerseList.SelectedIndex;
            if (_chapterVerses.Count > 0 && _chapterVerses[0].IsHeader)
            {
                actualIndex -= 1;
            }

            if (actualIndex < 0)
            {
                return;
            }

            NotifyChapterPreviewRequested(verse, actualIndex);
        }
        #endregion

        private void LyricsList_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                ConfirmLyricSelection();
                e.Handled = true;
            }
        }

        private void LyricsList_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            ConfirmLyricSelection();
        }

        private void ConfirmLyricSelection()
        {
            var lyric = LyricsList.SelectedItem as LyricItem;
            if (lyric != null)
            {
                NotifyLyricPreviewRequested(lyric, LyricsList.SelectedIndex);
            }
        }

        private void ChapterVerseList_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            SelectItemForContextMenu(ChapterVerseList, e);
        }

        private void ResourceList_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
        }

        private void AgendaList_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            SelectItemForContextMenu(AgendaList, e);
        }

        private void LyricsList_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            SelectItemForContextMenu(LyricsList, e);
        }

        #region Context menu handlers
        private void AgendaContextMenu_Opened(object sender, RoutedEventArgs e)
        {
            var menu = sender as ContextMenu;
            if (menu == null)
            {
                return;
            }

            MenuItem projectItem = null;
            MenuItem toggleItem = null;
            MenuItem playAudioItem = null;
            foreach (object item in menu.Items)
            {
                var menuItem = item as MenuItem;
                if (menuItem == null)
                {
                    continue;
                }

                if (menuItem.Name == "AgendaProjectMenuItem")
                {
                    projectItem = menuItem;
                }
                else if (menuItem.Name == "AgendaToggleVideoLoopMenuItem")
                {
                    toggleItem = menuItem;
                }
                else if (menuItem.Name == "AgendaPlayAudioMenuItem")
                {
                    playAudioItem = menuItem;
                }
            }

            var entry = AgendaList.SelectedItem as AgendaEntry;
            bool isAudioEntry = entry != null && entry.AgendaEntryType == AgendaItemType.Audio;
            if (projectItem != null)
            {
                projectItem.Visibility = isAudioEntry ? Visibility.Collapsed : Visibility.Visible;
            }

            if (playAudioItem != null)
            {
                playAudioItem.Visibility = isAudioEntry ? Visibility.Visible : Visibility.Collapsed;
            }

            if (toggleItem == null)
            {
                return;
            }

            bool supportsLoop = entry != null &&
                                (entry.AgendaEntryType == AgendaItemType.Video || entry.AgendaEntryType == AgendaItemType.Audio);

            toggleItem.Visibility = supportsLoop ? Visibility.Visible : Visibility.Collapsed;
            if (supportsLoop)
            {
                VideoPlaybackMode mode = VideoPlaybackMode.Infinito;
                if (entry.AgendaEntryType == AgendaItemType.Video)
                {
                    var video = entry.Content as VideoItem;
                    if (video != null)
                    {
                        mode = video.PlaybackMode;
                    }
                }
                else if (entry.AgendaEntryType == AgendaItemType.Audio)
                {
                    var audio = entry.Content as AudioItem;
                    if (audio != null)
                    {
                        mode = audio.PlaybackMode;
                    }
                }

                toggleItem.IsChecked = mode == VideoPlaybackMode.Infinito;
            }
        }

        private void ChangeChapterVerseTextColor_Click(object sender, RoutedEventArgs e)
        {
            ChapterVerse header = GetChapterContextHeader();
            if (header == null)
            {
                return;
            }

            Color initial = EnsureColor(header.TextColor, DefaultChapterTextColor);
            Color chosen;
            if (!TryPickColor(initial, out chosen))
            {
                return;
            }

            string key = header.SourceFilePath ?? BuildChapterKey(header.BookName, header.ChapterNumber);
            ApplyChapterStyle(key, delegate(ChapterVisualStyle style)
            {
                style.TextColor = chosen;
            });
        }

        private void ChangeChapterVerseBackgroundColor_Click(object sender, RoutedEventArgs e)
        {
            ChapterVerse header = GetChapterContextHeader();
            if (header == null)
            {
                return;
            }

            Color initial = EnsureColor(header.BackgroundColor, DefaultChapterBackgroundColor);
            Color chosen;
            if (!TryPickColor(initial, out chosen))
            {
                return;
            }

            string key = header.SourceFilePath ?? BuildChapterKey(header.BookName, header.ChapterNumber);
            ApplyChapterStyle(key, delegate(ChapterVisualStyle style)
            {
                style.BackgroundColor = chosen;
                style.BackgroundImagePath = string.Empty;
                style.BackgroundSource = ColorToString(chosen);
            });
        }

        private void ChangeChapterVerseBackgroundImage_Click(object sender, RoutedEventArgs e)
        {
            ChapterVerse header = GetChapterContextHeader();
            if (header == null)
            {
                return;
            }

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

            string imagePath = dialog.FileName;
            if (string.IsNullOrEmpty(imagePath) || !File.Exists(imagePath))
            {
                return;
            }

            string key = header.SourceFilePath ?? BuildChapterKey(header.BookName, header.ChapterNumber);
            ApplyChapterStyle(key, delegate(ChapterVisualStyle style)
            {
                style.BackgroundImagePath = imagePath;
                style.BackgroundSource = imagePath;
            });
        }

        private void ChapterVerseProjectMenuItem_Click(object sender, RoutedEventArgs e)
        {
            var verse = ChapterVerseList.SelectedItem as ChapterVerse;
            if (verse == null || verse.IsHeader)
            {
                return;
            }

            int index = ChapterVerseList.SelectedIndex;
            if (_chapterVerses.Count > 0 && _chapterVerses[0].IsHeader)
            {
                index -= 1;
            }

            if (index < 0)
            {
                return;
            }

            NotifyChapterProjectionRequested(verse, index);
        }

        private void ChapterVerseAddToAgendaMenuItem_Click(object sender, RoutedEventArgs e)
        {
            var verse = ChapterVerseList.SelectedItem as ChapterVerse;
            if (verse == null || verse.IsHeader)
            {
                return;
            }

            InsertAgendaEntry(CreateAgendaEntryFromChapterVerse(verse), _AgendaEntries.Count);
        }

        private void ResourceProjectMenuItem_Click(object sender, RoutedEventArgs e)
        {
            var image = ResourceList.SelectedItem as ImageItem;
            if (image == null)
            {
                return;
            }

            NotifyResourceProjectionRequested(image);
        }

        private void ResourceAddToAgendaMenuItem_Click(object sender, RoutedEventArgs e)
        {
            var image = ResourceList.SelectedItem as ImageItem;
            if (image == null)
            {
                return;
            }

            InsertAgendaEntry(CreateAgendaEntryFromImage(image), _AgendaEntries.Count);
        }

        private void ResourceRemoveMenuItem_Click(object sender, RoutedEventArgs e)
        {
            var image = ResourceList.SelectedItem as ImageItem;
            if (image == null)
            {
                return;
            }

            _resources.Remove(image);
            PersistSourcesData();
        }

        private void AgendaLoadVideoMenuItem_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Title = "Seleccionar video",
                Filter = "Videos|*.mp4;*.mov;*.wmv;*.avi;*.mkv|Todos los archivos|*.*",
                Multiselect = false
            };

            if (dialog.ShowDialog() != true)
            {
                return;
            }

            string filePath = dialog.FileName;
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
            {
                return;
            }

            string name = Path.GetFileNameWithoutExtension(filePath);

            var video = new VideoItem
            {
                VideoName = name,
                VideoPath = filePath,
                DurationSeconds = 0,
                PlaybackMode = VideoPlaybackMode.Infinito
            };

            AgendaEntry videoEntry = CreateAgendaEntryFromVideo(video);
            InsertAgendaEntry(videoEntry, _AgendaEntries.Count);
            EnsureVideoMetadataAsync(video);
        }

        private void AgendaLoadAudioMenuItem_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Title = "Seleccionar audio",
                Filter = "Audios|*.mp3;*.wav;*.wma;*.aac;*.ogg;*.flac;*.m4a|Todos los archivos|*.*",
                Multiselect = false
            };

            if (dialog.ShowDialog() != true)
            {
                return;
            }

            string filePath = dialog.FileName;
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
            {
                return;
            }

            string name = Path.GetFileName(filePath);

            var audio = new AudioItem
            {
                AudioName = name,
                AudioPath = filePath,
                DurationSeconds = 0,
                PlaybackMode = VideoPlaybackMode.Infinito
            };

            AgendaEntry audioEntry = CreateAgendaEntryFromAudio(audio);
            InsertAgendaEntry(audioEntry, _AgendaEntries.Count);
            EnsureAudioMetadata(audio);
        }

        private void AgendaProjectMenuItem_Click(object sender, RoutedEventArgs e)
        {
            var entry = AgendaList.SelectedItem as AgendaEntry;
            if (entry == null)
            {
                return;
            }

            int index = AgendaList.SelectedIndex;
            LogProjectionRequested(entry, index);
            NotifyAgendaProjectionRequested(entry, index);
        }

        private void AgendaPlayAudioMenuItem_Click(object sender, RoutedEventArgs e)
        {
            var entry = AgendaList.SelectedItem as AgendaEntry;
            if (entry == null || entry.AgendaEntryType != AgendaItemType.Audio)
            {
                return;
            }

            LogAudioPlaybackRequested(entry);
            var handler = AudioPlaybackRequested;
            if (handler == null)
            {
                return;
            }

            int index = AgendaList.SelectedIndex;
            handler(this, new AgendaEntryEventArgs(entry, index));
        }

        private void AgendaRemoveMenuItem_Click(object sender, RoutedEventArgs e)
        {
            int index = AgendaList.SelectedIndex;
            if (index < 0 || index >= _AgendaEntries.Count)
            {
                return;
            }

            _AgendaEntries.RemoveAt(index);
            PersistSourcesData();

            if (_AgendaEntries.Count == 0)
            {
                ClearAgendaSelection();
            }
            else
            {
                int newIndex = Math.Min(index, _AgendaEntries.Count - 1);
                SetSelectedAgendaIndex(newIndex);
            }
        }

        private void AgendaToggleVideoLoopMenuItem_Click(object sender, RoutedEventArgs e)
        {
            var entry = AgendaList.SelectedItem as AgendaEntry;
            if (entry == null)
            {
                return;
            }

            VideoPlaybackMode? newMode = null;

            if (entry.AgendaEntryType == AgendaItemType.Video)
            {
                var video = entry.Content as VideoItem;
                if (video == null)
                {
                    return;
                }

                video.PlaybackMode = video.PlaybackMode == VideoPlaybackMode.Infinito
                    ? VideoPlaybackMode.Temporal
                    : VideoPlaybackMode.Infinito;
                newMode = video.PlaybackMode;
            }
            else if (entry.AgendaEntryType == AgendaItemType.Audio)
            {
                var audio = entry.Content as AudioItem;
                if (audio == null)
                {
                    return;
                }

                audio.PlaybackMode = audio.PlaybackMode == VideoPlaybackMode.Infinito
                    ? VideoPlaybackMode.Temporal
                    : VideoPlaybackMode.Infinito;
                newMode = audio.PlaybackMode;
            }

            if (newMode == null)
            {
                return;
            }

            PersistSourcesData();
            AgendaList.Items.Refresh();

            var menuItem = sender as MenuItem;
            if (menuItem != null)
            {
                menuItem.IsChecked = newMode.Value == VideoPlaybackMode.Infinito;
            }
        }

        private static void LogProjectionRequested(AgendaEntry entry, int index)
        {
            try
            {
                string type = entry != null ? entry.AgendaEntryType.ToString() : "None";
                string name = string.Empty;

                if (entry != null)
                {
                    switch (entry.AgendaEntryType)
                    {
                        case AgendaItemType.Video:
                            var video = entry.Content as VideoItem;
                            name = video != null ? video.VideoName ?? string.Empty : string.Empty;
                            break;
                        case AgendaItemType.Audio:
                            var audio = entry.Content as AudioItem;
                            name = audio != null ? audio.AudioName ?? string.Empty : string.Empty;
                            break;
                        case AgendaItemType.Image:
                            var image = entry.Content as ImageItem;
                            name = image != null ? image.ImageName ?? string.Empty : string.Empty;
                            break;
                        case AgendaItemType.ChapterVerse:
                            var verse = entry.Content as ChapterVerse;
                            name = verse != null ? verse.Reference : string.Empty;
                            break;
                        case AgendaItemType.CustomText:
                            var text = entry.Content as CustomTextPayload;
                            name = text != null ? text.Header ?? string.Empty : string.Empty;
                            break;
                        case AgendaItemType.Timer:
                            var timer = entry.Content as TimerPayload;
                            name = timer != null ? timer.EventHeader ?? string.Empty : string.Empty;
                            break;
                        case AgendaItemType.Lyric:
                            var lyric = entry.Content as LyricItem;
                            if (lyric != null)
                            {
                                name = lyric.LyricName ?? string.Empty;
                            }
                            else
                            {
                                var lyricReference = entry.Content as LyricAgendaReference;
                                if (lyricReference != null)
                                {
                                    name = lyricReference.LyricName ?? string.Empty;
                                }
                            }
                            break;
                    }
                }

                string message = string.Format(CultureInfo.InvariantCulture, "Projection requested for Agenda entry at index {0}. Type={1}, Name={2}", index, type, name);
                MainWindow.Log(message);
            }
            catch
            {
            }
        }

        private static void LogAudioPlaybackRequested(AgendaEntry entry)
        {
            try
            {
                var audio = entry != null ? entry.Content as AudioItem : null;
                string name = audio != null ? audio.AudioName ?? string.Empty : string.Empty;
                MainWindow.Log(string.Format(CultureInfo.InvariantCulture, "Audio playback requested for Agenda entry. Name={0}", name));
            }
            catch
            {
            }
        }

        private void EnsureVideoMetadataAsync(VideoItem video)
        {
            if (video == null)
            {
                return;
            }

            string path = video.VideoPath ?? string.Empty;
            if (video.DurationSeconds > 0 || string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return;
            }

            ThreadPool.QueueUserWorkItem(_ =>
            {
                int seconds = EstimateVideoDurationSeconds(path);
                if (seconds <= 0)
                {
                    return;
                }

                try
                {
                    Dispatcher.Invoke(new Action(() =>
                    {
                        video.DurationSeconds = seconds;
                        if (AgendaList != null)
                        {
                            AgendaList.Items.Refresh();
                        }

                        PersistSourcesData();
                    }));
                }
                catch
                {
                }
            });
        }

        private void EnsureAudioMetadata(AudioItem audio)
        {
            if (audio == null)
            {
                return;
            }

            if (audio.DurationSeconds > 0)
            {
                return;
            }

            string path = ResolveAudioPath(audio.AudioPath);
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return;
            }

            TimeSpan duration = GetMediaDuration(path);
            if (duration <= TimeSpan.Zero)
            {
                return;
            }

            audio.DurationSeconds = (int)Math.Round(duration.TotalSeconds);
            if (AgendaList != null)
            {
                AgendaList.Items.Refresh();
            }
            PersistSourcesData();
        }

        private static TimeSpan GetMediaDuration(string path)
        {
            try
            {
                using (var waitHandle = new AutoResetEvent(false))
                {
                    TimeSpan result = TimeSpan.Zero;
                    Thread thread = new Thread(() =>
                    {
                        try
                        {
                            Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
                            MediaPlayer player = new MediaPlayer();
                            player.MediaOpened += (s, e) =>
                            {
                                if (player.NaturalDuration.HasTimeSpan)
                                {
                                    result = player.NaturalDuration.TimeSpan;
                                }

                                waitHandle.Set();
                                dispatcher.BeginInvokeShutdown(DispatcherPriority.Background);
                            };
                            player.MediaFailed += (s, e) =>
                            {
                                waitHandle.Set();
                                dispatcher.BeginInvokeShutdown(DispatcherPriority.Background);
                            };

                            player.Open(new Uri(path, UriKind.Absolute));
                            Dispatcher.Run();
                            player.Close();
                        }
                        catch
                        {
                            waitHandle.Set();
                        }
                    })
                    {
                        IsBackground = true
                    };

                    thread.SetApartmentState(ApartmentState.STA);
                    thread.Start();
                    waitHandle.WaitOne(TimeSpan.FromSeconds(5));
                    return result;
                }
            }
            catch
            {
                return TimeSpan.Zero;
            }
        }

        private static string ResolveAudioPath(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return string.Empty;
            }

            string trimmed = path.Trim();
            if (File.Exists(trimmed))
            {
                return trimmed;
            }

            try
            {
                string baseDirectory = AppDomain.CurrentDomain.BaseDirectory ?? string.Empty;
                if (!string.IsNullOrEmpty(baseDirectory))
                {
                    string candidate = Path.Combine(baseDirectory, trimmed);
                    if (File.Exists(candidate))
                    {
                        return candidate;
                    }
                }
            }
            catch
            {
            }

            string extension = Path.GetExtension(trimmed);
            if (!string.IsNullOrEmpty(extension))
            {
                return trimmed;
            }

            foreach (string ext in AudioExtensions)
            {
                try
                {
                    string withExtension = trimmed + ext;
                    if (File.Exists(withExtension))
                    {
                        return withExtension;
                    }

                    string baseDirectory = AppDomain.CurrentDomain.BaseDirectory ?? string.Empty;
                    if (!string.IsNullOrEmpty(baseDirectory))
                    {
                        string candidate = Path.Combine(baseDirectory, withExtension);
                        if (File.Exists(candidate))
                        {
                            return candidate;
                        }
                    }
                }
                catch
                {
                }
            }

            return trimmed;
        }

        private static int EstimateVideoDurationSeconds(string videoPath)
        {
            if (string.IsNullOrEmpty(videoPath) || !File.Exists(videoPath))
            {
                return 0;
            }

            int durationSeconds = 0;
            using (var waitHandle = new AutoResetEvent(false))
            {
                Thread thread = new Thread(() =>
                {
                    try
                    {
                        Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
                        MediaPlayer player = new MediaPlayer();
                        player.MediaOpened += (s, e) =>
                        {
                            if (player.NaturalDuration.HasTimeSpan)
                            {
                                durationSeconds = (int)Math.Round(player.NaturalDuration.TimeSpan.TotalSeconds);
                            }

                            waitHandle.Set();
                            dispatcher.BeginInvokeShutdown(DispatcherPriority.Background);
                        };
                        player.MediaFailed += (s, e) =>
                        {
                            waitHandle.Set();
                            dispatcher.BeginInvokeShutdown(DispatcherPriority.Background);
                        };

                        player.Open(new Uri(videoPath));
                        Dispatcher.Run();
                        player.Close();
                    }
                    catch
                    {
                        waitHandle.Set();
                    }
                })
                {
                    IsBackground = true
                };

                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();

                if (!waitHandle.WaitOne(TimeSpan.FromSeconds(5)))
                {
                    return 0;
                }
            }

            return Math.Max(0, durationSeconds);
        }

        private static bool PathsEqual(string first, string second)
        {
            if (string.IsNullOrEmpty(first) || string.IsNullOrEmpty(second))
            {
                return false;
            }

            try
            {
                return string.Equals(Path.GetFullPath(first), Path.GetFullPath(second), StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        private void LyricProjectMenuItem_Click(object sender, RoutedEventArgs e)
        {
            var lyric = LyricsList.SelectedItem as LyricItem;
            if (lyric == null || lyric.IsBackground)
            {
                return;
            }

            NotifyLyricProjectionRequested(lyric, LyricsList.SelectedIndex);
        }

        private void LyricAddToAgendaMenuItem_Click(object sender, RoutedEventArgs e)
        {
            var lyric = LyricsList.SelectedItem as LyricItem;
            if (lyric == null || lyric.IsBackground)
            {
                return;
            }

            int selectedIndex = LyricsList != null ? LyricsList.SelectedIndex : -1;
            if (selectedIndex < 0)
            {
                selectedIndex = _lyrics.IndexOf(lyric);
            }

            LyricAgendaReference reference = CreateLyricReferenceForIndex(selectedIndex);
            if (reference == null)
            {
                return;
            }

            InsertAgendaEntry(CreateAgendaEntryFromLyricReference(reference), _AgendaEntries.Count);
        }

        private void ChangeLyricTextColor_Click(object sender, RoutedEventArgs e)
        {
            var lyric = LyricsList.SelectedItem as LyricItem;
            if (lyric == null)
            {
                return;
            }

            Color initial = EnsureColor(lyric.TextColor, DefaultLyricTextColor);
            Color chosen;
            if (!TryPickColor(initial, out chosen))
            {
                return;
            }

            _globalLyricStyle.TextColor = chosen;
            _hasCustomLyricStyle = true;
            ApplyGlobalLyricStyleToLyrics(true);
            PersistSourcesData();
        }

        private void ChangeLyricBackgroundColor_Click(object sender, RoutedEventArgs e)
        {
            var lyric = LyricsList.SelectedItem as LyricItem;
            if (lyric == null)
            {
                return;
            }

            Color initial = EnsureColor(lyric.BackgroundColor, DefaultLyricBackgroundColor);
            Color chosen;
            if (!TryPickColor(initial, out chosen))
            {
                return;
            }

            _globalLyricStyle.BackgroundColor = chosen;
            _globalLyricStyle.BackgroundImagePath = string.Empty;
            _globalLyricStyle.BackgroundSource = ColorToString(chosen);
            _hasCustomLyricStyle = true;
            ApplyGlobalLyricStyleToLyrics(true);
            PersistSourcesData();
        }

        private void ChangeLyricBackgroundImage_Click(object sender, RoutedEventArgs e)
        {
            var lyric = LyricsList.SelectedItem as LyricItem;
            if (lyric == null)
            {
                return;
            }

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

            string imagePath = dialog.FileName;
            if (string.IsNullOrEmpty(imagePath) || !File.Exists(imagePath))
            {
                return;
            }

            _globalLyricStyle.BackgroundImagePath = imagePath;
            _globalLyricStyle.BackgroundSource = imagePath;
            _hasCustomLyricStyle = true;
            ApplyGlobalLyricStyleToLyrics(true);
            PersistSourcesData();
        }
        #endregion

        #region Drag helpers
        private void ChapterVerseList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
        }

        private void ChapterVerseList_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (ShouldBeginDrag(e))
            {
                BeginChapterDrag(e);
            }
        }

        private void ResourceList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
        }

        private void ResourceList_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            
        }

        private void ResourceList_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            e.Handled = true;
        }

        private void AgendaList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
        }

        private void AgendaList_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (ShouldBeginDrag(e))
            {
                BeginAgendaDrag(e);
            }
        }

        private bool ShouldBeginDrag(MouseEventArgs e)
        {
            if (_dragStartPoint == null)
            {
                return false;
            }

            Point currentPosition = e.GetPosition(null);
            bool horizontalMove = Math.Abs(currentPosition.X - _dragStartPoint.Value.X) > SystemParameters.MinimumHorizontalDragDistance;
            bool verticalMove = Math.Abs(currentPosition.Y - _dragStartPoint.Value.Y) > SystemParameters.MinimumVerticalDragDistance;
            return horizontalMove || verticalMove;
        }

        private void BeginChapterDrag(MouseEventArgs e)
        {
            var listBox = _dragSource;
            if (listBox == null)
            {
                return;
            }
            ListBoxItem listBoxItem = GetListBoxItem(listBox, e.GetPosition(listBox));
            if (listBoxItem == null)
            {
                return;
            }
            ChapterVerse verse = listBoxItem.DataContext as ChapterVerse;
            if (verse == null)
            {
                return;
            }
            DragDrop.DoDragDrop(listBoxItem, new DataObject(typeof(ChapterVerse), verse), DragDropEffects.Copy);
            ResetDragState();
        }

        private void BeginResourceDrag(MouseEventArgs e)
        {

            var listBox = _dragSource;
            if (listBox == null)
            {
                return;
            }
            ListBoxItem listBoxItem = GetListBoxItem(listBox, e.GetPosition(listBox));
            if (listBoxItem == null)
            {
                return;
            }
            ImageItem image = listBoxItem.DataContext as ImageItem;
            if (image == null)
            {
                return;
            }
            DragDrop.DoDragDrop(listBoxItem, new DataObject(typeof(ImageItem), image), DragDropEffects.Copy);
            ResetDragState();
        }

        private void BeginAgendaDrag(MouseEventArgs e)
        {
            var listBox = _dragSource;
            if (listBox == null)
            {
                return;
            }
            ListBoxItem listBoxItem = GetListBoxItem(listBox, e.GetPosition(listBox));
            if (listBoxItem == null)
            {
                return;
            }
            AgendaEntry entry = listBoxItem.DataContext as AgendaEntry;
            if (entry == null)
            {
                return;
            }
            DragDrop.DoDragDrop(listBoxItem, new DataObject(typeof(AgendaEntry), entry), DragDropEffects.Move);
            ResetDragState();
        }

        private void ResetDragState()
        {
            _dragStartPoint = null;
            _dragSource = null;
        }

        private void AgendaList_DragOver(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(typeof(AgendaEntry)))
            {
                e.Effects = DragDropEffects.Move;
            }
            else if (e.Data.GetDataPresent(typeof(ChapterVerse)) || e.Data.GetDataPresent(typeof(ImageItem)) || e.Data.GetDataPresent(typeof(CustomTextPayload)) || e.Data.GetDataPresent(typeof(TimerPayload)))
            {
                e.Effects = DragDropEffects.Copy;
            }
            else
            {
                e.Effects = DragDropEffects.None;
            }
            e.Handled = true;
        }

        private void AgendaList_Drop(object sender, DragEventArgs e)
        {
            int insertionIndex = GetAgendaInsertionIndex(e.GetPosition(AgendaList));

            if (e.Data.GetDataPresent(typeof(AgendaEntry)))
            {
                AgendaEntry entry = e.Data.GetData(typeof(AgendaEntry)) as AgendaEntry;
                if (entry != null)
                {
                    int existingIndex = _AgendaEntries.IndexOf(entry);
                    if (existingIndex >= 0)
                    {
                        if (insertionIndex > existingIndex)
                        {
                            insertionIndex--;
                        }
                        if (insertionIndex < 0)
                        {
                            insertionIndex = 0;
                        }
                        if (insertionIndex > _AgendaEntries.Count)
                        {
                            insertionIndex = _AgendaEntries.Count;
                        }
                        _AgendaEntries.RemoveAt(existingIndex);
                        _AgendaEntries.Insert(insertionIndex, entry);
                        SetSelectedAgendaIndex(insertionIndex);
                        PersistSourcesData();
                    }
                    else
                    {
                        InsertAgendaEntry(entry, insertionIndex);
                    }
                }
            }
            else if (e.Data.GetDataPresent(typeof(ChapterVerse)))
            {
                var verse = e.Data.GetData(typeof(ChapterVerse)) as ChapterVerse;
                if (verse != null)
                {
                    InsertAgendaEntry(CreateAgendaEntryFromChapterVerse(verse), insertionIndex);
                }
            }
            else if (e.Data.GetDataPresent(typeof(ImageItem)))
            {
                var image = e.Data.GetData(typeof(ImageItem)) as ImageItem;
                if (image != null)
                {
                    var copy = new ImageItem
                    {
                        ImageName = image.ImageName,
                        ImagePath = image.ImagePath
                    };
                    _resources.Add(copy);
                    InsertAgendaEntry(CreateAgendaEntryFromImage(image), insertionIndex);
                }
            }
            else if (e.Data.GetDataPresent(typeof(CustomTextPayload)))
            {
                var payload = e.Data.GetData(typeof(CustomTextPayload)) as CustomTextPayload;
                if (payload != null)
                {
                    InsertAgendaEntry(CreateAgendaEntryFromCustomText(payload), insertionIndex);
                }
            }
            else if (e.Data.GetDataPresent(typeof(TimerPayload)))
            {
                var payload = e.Data.GetData(typeof(TimerPayload)) as TimerPayload;
                if (payload != null)
                {
                    InsertAgendaEntry(CreateAgendaEntryFromTimer(payload), insertionIndex);
                }
            }

            e.Handled = true;
        }

        private int GetAgendaInsertionIndex(Point position)
        {
            AgendaList.UpdateLayout();
            ListBoxItem listBoxItem = GetListBoxItem(AgendaList, position);
            if (listBoxItem == null)
            {
                return _AgendaEntries.Count;
            }

            int index = AgendaList.ItemContainerGenerator.IndexFromContainer(listBoxItem);
            Point itemTopLeft = listBoxItem.TranslatePoint(new Point(0, 0), AgendaList);
            if (position.Y > itemTopLeft.Y + listBoxItem.ActualHeight / 2)
            {
                index++;
            }
            return index;
        }

        private static ListBoxItem GetListBoxItem(ListBox listBox, Point position)
        {
            DependencyObject element = listBox.InputHitTest(position) as DependencyObject;
            while (element != null && !(element is ListBoxItem))
            {
                element = VisualTreeHelper.GetParent(element);
            }
            return element as ListBoxItem;
        }
        #endregion

        #region Lyrics helpers
        private int GetFirstLyricContentIndex()
        {
            for (int i = 0; i < _lyrics.Count; i++)
            {
                LyricItem lyric = _lyrics[i];
                if (lyric != null && !lyric.IsBackground)
                {
                    return i;
                }
            }

            return -1;
        }

        private int ResolveLyricGroupStartIndex(int selectedIndex)
        {
            if (selectedIndex < 0 || selectedIndex >= _lyrics.Count)
            {
                return GetFirstLyricContentIndex();
            }

            for (int i = selectedIndex; i >= 0; i--)
            {
                LyricItem current = _lyrics[i];
                if (current == null)
                {
                    continue;
                }

                if (current.IsBackground)
                {
                    int candidate = i + 1;
                    while (candidate < _lyrics.Count)
                    {
                        LyricItem next = _lyrics[candidate];
                        if (next != null && !next.IsBackground)
                        {
                            return candidate;
                        }
                        candidate++;
                    }
                    break;
                }
            }

            int firstContent = GetFirstLyricContentIndex();
            if (firstContent >= 0)
            {
                return firstContent;
            }

            return Math.Max(0, Math.Min(selectedIndex, _lyrics.Count - 1));
        }

        private LyricItem CreateBackgroundLyricItem(string filePath, string backgroundSpec)
        {
            var item = new LyricItem
            {
                LyricName = Path.GetFileNameWithoutExtension(filePath),
                LyricSinger = string.Empty,
                Text = string.Empty,
                IsBackground = true,
                BackgroundSource = backgroundSpec ?? string.Empty,
                SourceFilePath = filePath,
                SourceDisplayName = Path.GetFileName(filePath),
                TextColor = DefaultLyricTextColor,
                BackgroundColor = DefaultLyricBackgroundColor,
                BackgroundImagePath = string.Empty
            };
            RefreshLyricPresentation(item);
            return item;
        }

        private LyricItem CreateLyricLineItem(string text, string filePath)
        {
            string normalized = text ?? string.Empty;
            var item = new LyricItem
            {
                LyricName = normalized,
                LyricSinger = normalized,
                Text = normalized,
                IsBackground = false,
                BackgroundSource = string.Empty,
                SourceFilePath = filePath,
                SourceDisplayName = Path.GetFileName(filePath),
                TextColor = DefaultLyricTextColor,
                BackgroundColor = DefaultLyricBackgroundColor,
                BackgroundImagePath = string.Empty
            };
            RefreshLyricPresentation(item);
            return item;
        }

        private LyricAgendaReference CreateLyricReferenceForIndex(int index)
        {
            int startIndex = ResolveLyricGroupStartIndex(index);
            if (startIndex < 0 || startIndex >= _lyrics.Count)
            {
                return null;
            }

            LyricItem startItem = _lyrics[startIndex];
            if (startItem == null || startItem.IsBackground)
            {
                return null;
            }

            string displayName = startItem.LyricName;
            if (string.IsNullOrEmpty(displayName))
            {
                displayName = startItem.SourceDisplayName ?? string.Empty;
            }

            return new LyricAgendaReference
            {
                LyricName = displayName ?? string.Empty,
                LyricSinger = startItem.LyricSinger ?? string.Empty,
                SourceFilePath = startItem.SourceFilePath ?? string.Empty,
                StartIndex = startIndex
            };
        }

        private List<string> PrepareLyricEntries(IList<string> lyricLines)
        {
            return PrepareLyricEntries(lyricLines, 0, false);
        }

        private List<string> PrepareLyricEntries(IList<string> lyricLines, int linesPerEntry, bool insertBlankSeparators)
        {
            var entries = new List<string>();
            if (lyricLines == null || lyricLines.Count == 0)
            {
                return entries;
            }

            if (linesPerEntry <= 0 && !insertBlankSeparators)
            {
                return PrepareDefaultLyricEntries(lyricLines);
            }

            int allowedLinesPerEntry = Math.Max(0, linesPerEntry);
            var currentLines = new List<string>();
            int logicalLineCount = 0;

            foreach (string raw in lyricLines)
            {
                string line = raw ?? string.Empty;
                string trimmed = line.Trim();
                if (trimmed.Length == 0)
                {
                    continue;
                }
                line = trimmed;

                if (allowedLinesPerEntry > 0 && logicalLineCount >= allowedLinesPerEntry)
                {
                    AddLyricEntry(entries, currentLines, insertBlankSeparators);
                    currentLines.Clear();
                    logicalLineCount = 0;
                }

                bool addedSeparator = false;
                if (insertBlankSeparators && currentLines.Count > 0)
                {
                    currentLines.Add(string.Empty);
                    addedSeparator = true;
                }

                currentLines.Add(line);
                logicalLineCount++;

                string composed = ComposeLyricEntry(currentLines, insertBlankSeparators);
                if (composed.Length > LyricProjectionCharacterLimit)
                {
                    currentLines.RemoveAt(currentLines.Count - 1);
                    logicalLineCount = Math.Max(0, logicalLineCount - 1);
                    if (addedSeparator && currentLines.Count > 0)
                    {
                        currentLines.RemoveAt(currentLines.Count - 1);
                    }

                    AddLyricEntry(entries, currentLines, insertBlankSeparators);
                    currentLines.Clear();
                    logicalLineCount = 0;

                    currentLines.Add(line);
                    logicalLineCount = 1;
                }
            }

            if (currentLines.Count > 0)
            {
                AddLyricEntry(entries, currentLines, insertBlankSeparators);
            }

            return entries;
        }

        private List<string> PrepareDefaultLyricEntries(IList<string> lyricLines)
        {
            var entries = new List<string>();
            if (lyricLines == null || lyricLines.Count == 0)
            {
                return entries;
            }

            int index = 0;
            while (index < lyricLines.Count)
            {
                string current = lyricLines[index];
                if (string.IsNullOrEmpty(current))
                {
                    index++;
                    continue;
                }

                if (index + 1 < lyricLines.Count)
                {
                    string next = lyricLines[index + 1];
                    if (!string.IsNullOrEmpty(next))
                    {
                    string combined = string.Concat(current, Environment.NewLine, next);
                    if (combined.Length <= LyricProjectionCharacterLimit)
                    {
                            entries.Add(combined);
                            index += 2;
                            continue;
                        }
                    }
                }

                entries.Add(current);
                index++;
            }

            return entries;
        }

        private static string ComposeLyricEntry(IEnumerable<string> lines, bool insertBlankSeparators)
        {
            if (lines == null)
            {
                return string.Empty;
            }

            string[] buffer = lines.Where(line => line != null).ToArray();
            string separator = insertBlankSeparators ? Environment.NewLine + Environment.NewLine : Environment.NewLine;
            string combined = string.Join(separator, buffer);
            return combined.Trim().Length == 0 ? string.Empty : combined;
        }

        private static void AddLyricEntry(ICollection<string> entries, IList<string> lines, bool insertBlankSeparators)
        {
            if (entries == null || lines == null || lines.Count == 0)
            {
                return;
            }

            string text = ComposeLyricEntry(lines, insertBlankSeparators);
            if (!IsNullOrWhiteSpace(text))
            {
                entries.Add(text);
            }
        }

        private static bool IsNullOrWhiteSpace(string value)
        {
            return value == null || value.Trim().Length == 0;
        }

        private void RefreshLyricPresentation(LyricItem item)
        {
            if (item == null)
            {
                return;
            }

            if (!IsColorInitialized(item.TextColor))
            {
                item.TextColor = DefaultLyricTextColor;
            }

            if (!IsColorInitialized(item.BackgroundColor))
            {
                item.BackgroundColor = DefaultLyricBackgroundColor;
            }

            var textBrush = new SolidColorBrush(item.TextColor);
            textBrush.Freeze();
            item.TextBrush = textBrush;

            if (item.IsBackground)
            {
                string baseDirectory = !string.IsNullOrEmpty(item.SourceFilePath)
                    ? Path.GetDirectoryName(item.SourceFilePath)
                    : null;

                string normalized;
                item.BackgroundBrush = ResolveLyricBackground(item, baseDirectory, out normalized);
                item.BackgroundSource = normalized;
                item.IsTooLong = false;
                if ((string.IsNullOrEmpty(item.LyricName) || item.LyricName.Trim().Length == 0) && !string.IsNullOrEmpty(item.SourceFilePath))
                {
                    item.LyricName = Path.GetFileNameWithoutExtension(item.SourceFilePath);
                }
            }
            else
            {
                item.BackgroundBrush = DefaultLyricBackgroundBrush;
                string text = item.Text;
                if (string.IsNullOrEmpty(text) || text.Trim().Length == 0)
                {
                    text = (!string.IsNullOrEmpty(item.LyricSinger) && item.LyricSinger.Trim().Length > 0)
                        ? item.LyricSinger
                        : item.LyricName;
                }

                item.Text = text ?? string.Empty;
                item.IsTooLong = IsLyricTooLong(item.Text);
            }
        }

        private Brush ResolveLyricBackground(LyricItem item, string baseDirectory, out string normalizedSource)
        {
            normalizedSource = string.Empty;
            if (item == null)
            {
                return DefaultLyricBackgroundBrush;
            }

            string backgroundImagePath = item.BackgroundImagePath;
            if (!string.IsNullOrEmpty(backgroundImagePath))
            {
                string resolved = ResolveLyricPath(backgroundImagePath, baseDirectory);
                if (!string.IsNullOrEmpty(resolved) && File.Exists(resolved))
                {
                    normalizedSource = resolved;
                    Brush brush = TryCreateImageBrush(resolved);
                    if (brush != null)
                    {
                        item.BackgroundImagePath = resolved;
                        return brush;
                    }
                }
            }

            string backgroundSpec = item.BackgroundSource;
            if (!string.IsNullOrEmpty(backgroundSpec))
            {
                string trimmed = backgroundSpec.Trim();

                if (trimmed.StartsWith("#", StringComparison.Ordinal))
                {
                    normalizedSource = trimmed;
                    Color parsed;
                    if (TryParseColor(trimmed, out parsed))
                    {
                        item.BackgroundColor = parsed;
                    }
                    var solid = new SolidColorBrush(item.BackgroundColor);
                    solid.Freeze();
                    item.BackgroundImagePath = string.Empty;
                    return solid;
                }

                string candidatePath = ResolveLyricPath(trimmed, baseDirectory);
                if (!string.IsNullOrEmpty(candidatePath) && File.Exists(candidatePath))
                {
                    normalizedSource = candidatePath;
                    Brush brush = TryCreateImageBrush(candidatePath);
                    if (brush != null)
                    {
                        item.BackgroundImagePath = candidatePath;
                        return brush;
                    }
                }
            }

            Color color = item.BackgroundColor;
            if (!IsColorInitialized(color))
            {
                color = DefaultLyricBackgroundColor;
            }
            item.BackgroundColor = color;
            item.BackgroundImagePath = string.Empty;

            normalizedSource = ColorToString(color);
            var fallback = new SolidColorBrush(color);
            fallback.Freeze();
            return fallback;
        }

        private static Brush TryCreateSolidBrush(string colorSpec)
        {
            try
            {
                var color = (Color)ColorConverter.ConvertFromString(colorSpec);
                var brush = new SolidColorBrush(color);
                brush.Freeze();
                return brush;
            }
            catch
            {
                return null;
            }
        }

        private static Brush TryCreateImageBrush(string imagePath)
        {
            try
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.UriSource = new Uri(imagePath, UriKind.Absolute);
                bitmap.EndInit();
                bitmap.Freeze();

                var brush = new ImageBrush(bitmap)
                {
                    Stretch = Stretch.UniformToFill
                };
                brush.Freeze();
                return brush;
            }
            catch
            {
                return null;
            }
        }

        private static bool IsLyricTooLong(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }

            string trimmed = text.Trim();
            return trimmed.Length > LyricProjectionCharacterLimit;
        }

        private static Brush CreateDefaultLyricBrush()
        {
            var brush = new SolidColorBrush(Color.FromRgb(30, 30, 30));
            brush.Freeze();
            return brush;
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

        private void ApplyGlobalLyricStyleToLyrics(bool refreshPreview)
        {
            foreach (LyricItem lyric in _lyrics)
            {
                if (lyric == null)
                {
                    continue;
                }

                _globalLyricStyle.ApplyTo(lyric);
                RefreshLyricPresentation(lyric);
            }

            RefreshLyricsListVisuals();

            if (refreshPreview)
            {
                RaiseLyricPreviewUpdate();
            }
        }

        private void CopyBackgroundStyleToLyrics(LyricItem background, bool force)
        {
            if (force || !_hasCustomLyricStyle)
            {
                _globalLyricStyle.CopyFrom(background);
                _hasCustomLyricStyle = !_globalLyricStyle.IsDefault();
            }

            ApplyGlobalLyricStyleToLyrics(false);
        }

        private void RefreshLyricsListVisuals()
        {
            if (LyricsList != null)
            {
                LyricsList.Items.Refresh();
            }
        }

        private void RaiseLyricPreviewUpdate()
        {
            if (_currentPreviewLyricItem != null && !_currentPreviewLyricItem.IsBackground)
            {
                NotifyLyricPreviewRequested(_currentPreviewLyricItem, _currentPreviewLyricIndex);
            }
        }

        private static Color EnsureColor(Color color, Color fallback)
        {
            return IsColorInitialized(color) ? color : fallback;
        }

        private static bool IsColorInitialized(Color color)
        {
            return color.A != 0 || color.R != 0 || color.G != 0 || color.B != 0;
        }

        private static string ResolveLyricPath(string path, string baseDirectory)
        {
            if (string.IsNullOrEmpty(path))
            {
                return null;
            }

            if (File.Exists(path))
            {
                return path;
            }

            if (!Path.IsPathRooted(path) && !string.IsNullOrEmpty(baseDirectory))
            {
                string combined = Path.Combine(baseDirectory, path);
                if (File.Exists(combined))
                {
                    return combined;
                }
                return combined;
            }

            return path;
        }

        private static bool TryParseColor(string value, out Color color)
        {
            color = DefaultLyricBackgroundColor;
            if (string.IsNullOrEmpty(value))
            {
                return false;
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
                color = Color.FromArgb(a, r, g, b);
                return true;
            }

            try
            {
                color = (Color)ColorConverter.ConvertFromString(value);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static string ColorToString(Color color)
        {
            return string.Format(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}{3:X2}", color.A, color.R, color.G, color.B);
        }
        #endregion

        #region Internal helpers
        private void SelectItemForContextMenu(ListBox listBox, MouseButtonEventArgs e)
        {
            if (listBox == null)
            {
                return;
            }

            Point position = e.GetPosition(listBox);
            ListBoxItem item = GetListBoxItem(listBox, position);
            if (item != null)
            {
                object data = listBox.ItemContainerGenerator.ItemFromContainer(item);
                if (data is CustomText)
                {
                    listBox.SelectedIndex = -1;
                    return;
                }
                listBox.SelectedItem = data;
                item.Focus();
            }
            else
            {
                listBox.SelectedIndex = -1;
            }
        }

        private void InsertAgendaEntry(AgendaEntry entry, int index)
        {
            if (entry == null)
            {
                return;
            }

            if (index < 0 || index > _AgendaEntries.Count)
            {
                index = _AgendaEntries.Count;
            }
            _AgendaEntries.Insert(index, entry);
            SetSelectedAgendaIndex(index);
            PersistSourcesData();
        }

        private AgendaEntry CreateAgendaEntryFromChapterVerse(ChapterVerse verse)
        {
            return new AgendaEntry
            {
                AgendaEntryType = AgendaItemType.ChapterVerse,
                Content = verse
            };
        }

        private AgendaEntry CreateAgendaEntryFromImage(ImageItem image)
        {
            return new AgendaEntry
            {
                AgendaEntryType = AgendaItemType.Image,
                Content = image
            };
        }

        private AgendaEntry CreateAgendaEntryFromLyric(LyricItem lyric)
        {
            return new AgendaEntry
            {
                AgendaEntryType = AgendaItemType.Lyric,
                Content = lyric
            };
        }

        private AgendaEntry CreateAgendaEntryFromLyricReference(LyricAgendaReference reference)
        {
            return new AgendaEntry
            {
                AgendaEntryType = AgendaItemType.Lyric,
                Content = reference
            };
        }

        private AgendaEntry CreateAgendaEntryFromCustomText(CustomTextPayload payload)
        {
            return new AgendaEntry
            {
                AgendaEntryType = AgendaItemType.CustomText,
                Content = payload != null ? payload.Clone() : null
            };
        }

        private AgendaEntry CreateAgendaEntryFromTimer(TimerPayload payload)
        {
            return new AgendaEntry
            {
                AgendaEntryType = AgendaItemType.Timer,
                Content = payload != null ? payload.Clone() : null
            };
        }

        private AgendaEntry CreateAgendaEntryFromVideo(VideoItem video)
        {
            return new AgendaEntry
            {
                AgendaEntryType = AgendaItemType.Video,
                Content = video
            };
        }

        private AgendaEntry CreateAgendaEntryFromAudio(AudioItem audio)
        {
            return new AgendaEntry
            {
                AgendaEntryType = AgendaItemType.Audio,
                Content = audio
            };
        }

        private void NotifyChapterPreviewRequested(ChapterVerse verse, int index)
        {
            var handler = ChapterVersePreviewRequested;
            if (handler != null)
            {
                handler(this, new ChapterVerseEventArgs(verse, index));
            }
        }

        private void NotifyResourcePreviewRequested(ImageItem image)
        {
            var handler = ResourcePreviewRequested;
            if (handler != null)
            {
                handler(this, new ImagePreviewEventArgs(image));
            }
        }

        private void NotifyAgendaEntryPreviewRequested(AgendaEntry entry, int index)
        {
            var handler = AgendaEntryPreviewRequested;
            if (handler != null)
            {
                handler(this, entry != null ? new AgendaEntryEventArgs(entry, index) : new AgendaEntryEventArgs(null, -1));
            }
        }

        private void NotifyChapterProjectionRequested(ChapterVerse verse, int index)
        {
            var handler = ChapterVerseProjectionRequested;
            if (handler != null)
            {
                handler(this, new ChapterVerseEventArgs(verse, index));
            }
        }

        private void NotifyResourceProjectionRequested(ImageItem image)
        {
            var handler = ResourceProjectionRequested;
            if (handler != null)
            {
                handler(this, new ImagePreviewEventArgs(image));
            }
        }

        private void NotifyAgendaProjectionRequested(AgendaEntry entry, int index)
        {
            var handler = AgendaEntryProjectionRequested;
            if (handler != null)
            {
                handler(this, new AgendaEntryEventArgs(entry, index));
            }
        }

        private void NotifyLyricPreviewRequested(LyricItem lyric, int index)
        {
            _currentPreviewLyricItem = lyric;
            _currentPreviewLyricIndex = index;

            var handler = LyricPreviewRequested;
            if (handler != null)
            {
                handler(this, new LyricEventArgs(lyric, index));
            }
        }

        private void NotifyLyricProjectionRequested(LyricItem lyric, int index)
        {
            var handler = LyricProjectionRequested;
            if (handler != null)
            {
                handler(this, new LyricEventArgs(lyric, index));
            }
        }

        private void ManageLyricsMenuItem_Click(object sender, RoutedEventArgs e)
        {
            if (_lyricManagementWindow == null || !_lyricManagementWindow.IsLoaded)
            {
                _lyricManagementWindow = new LyricManagementWindow(this, _lyricLibraryService);
                _lyricManagementWindow.Owner = Window.GetWindow(this);
                _lyricManagementWindow.Closed += (s, args) => _lyricManagementWindow = null;
                _lyricManagementWindow.Show();
                return;
            }

            if (_lyricManagementWindow.WindowState == WindowState.Minimized)
            {
                _lyricManagementWindow.WindowState = WindowState.Normal;
            }

            _lyricManagementWindow.Activate();
        }

        private void LoadLyricMenuItem_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "Archivos de texto|*.txt",
                Multiselect = false
            };

            bool? result = dialog.ShowDialog();
            if (result != true)
            {
                return;
            }

            string filePath = dialog.FileName;
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
            {
                MessageBox.Show("Seleccione un archivo de texto valido.", "Liricas", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                LoadLyricsFromFile(filePath);
            }
            catch
            {
                MessageBox.Show("No se pudo cargar la lirica seleccionada.", "Liricas", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void LoadResourceMenuItem_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog();
            dialog.Filter = "Archivos de imagen|*.png;*.jpg;*.jpeg;*.bmp;*.gif";
            dialog.Multiselect = true;
            bool? result = dialog.ShowDialog();
            if (result != true)
            {
                return;
            }

            foreach (string file in dialog.FileNames)
            {
                if (string.IsNullOrEmpty(file) || !File.Exists(file))
                {
                    continue;
                }

                var item = new ImageItem
                {
                    ImageName = Path.GetFileName(file),
                    ImagePath = file
                };
                InsertAgendaEntry(CreateAgendaEntryFromImage(item), _AgendaEntries.Count);
            }
            if (_AgendaEntries.Count > 0)
            {
                SetSelectedAgendaIndex(_AgendaEntries.Count - 1);
            }
        }

        private void LoadLyricsFromFile(string filePath)
        {
            List<string> lines = new List<string>();
            try
            {
                lines = ReadAllLinesDetectEncoding(filePath)
                    .Select(line => line == null ? string.Empty : line.Trim())
                    .Where(line => line.Length > 0)
                    .ToList();
            }
            catch
            {
                throw;
            }

            if (lines.Count == 0)
            {
                MessageBox.Show("El archivo de lirica esta vacio.", "Liricas", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            string backgroundSpec = lines[0];
            List<string> lyricLines = lines.Skip(1).ToList();

            _lyrics.Clear();
            try
            {
                _currentLyricSourcePath = Path.GetFullPath(filePath);
            }
            catch
            {
                _currentLyricSourcePath = filePath;
            }

            LyricItem backgroundItem = CreateBackgroundLyricItem(filePath, backgroundSpec);
            _lyrics.Add(backgroundItem);

            List<string> preparedEntries = PrepareLyricEntries(lyricLines);

            foreach (string line in preparedEntries)
            {
                LyricItem lyricItem = CreateLyricLineItem(line, filePath);
                _lyrics.Add(lyricItem);
            }

            CopyBackgroundStyleToLyrics(backgroundItem, false);

            int firstContentIndex = GetFirstLyricContentIndex();
            SetSelectedLyricIndex(firstContentIndex);

            PersistSourcesData();
            RaiseLyricsUpdated();
        }
        #endregion

        private void LoadPersistedSources()
        {
            var snapshot = _sourcesPersistenceService.Load();
            if (snapshot == null)
            {
                return;
            }

            _isRestoringSourcesState = true;
            try
            {
                _chapterVerses.Clear();
                if (snapshot.ChapterVerses != null)
                {
                    foreach (ChapterVerse verse in snapshot.ChapterVerses)
                    {
                        if (verse != null)
                        {
                            RefreshChapterVersePresentation(verse);
                            _chapterVerses.Add(verse);
                        }
                    }
                }
                CacheChapterStylesFromSnapshot();
                ChapterVerse globalHeader = _chapterVerses.FirstOrDefault(v => v != null && v.IsHeader);
                UpdateGlobalChapterStyleFromHeader(globalHeader);
                ApplyGlobalChapterStyle();

                _resources.Clear();
                if (snapshot.Images != null)
                {
                    foreach (ImageItem image in snapshot.Images)
                    {
                        if (image != null)
                        {
                            _resources.Add(image);
                        }
                    }
                }

                _lyrics.Clear();
                _currentLyricSourcePath = string.Empty;
                if (snapshot.Lyrics != null)
                {
                    foreach (LyricItem lyric in snapshot.Lyrics)
                    {
                        if (lyric == null)
                        {
                            continue;
                        }

                        RefreshLyricPresentation(lyric);
                        _lyrics.Add(lyric);
                    }
                }

                LyricItem persistedBackground = _lyrics.FirstOrDefault(l => l != null && l.IsBackground);
                CopyBackgroundStyleToLyrics(persistedBackground, true);

                int firstLyricContentIndex = GetFirstLyricContentIndex();
                SetSelectedLyricIndex(firstLyricContentIndex);

                _AgendaEntries.Clear();
                if (snapshot.AgendaEntries != null)
                {
                    foreach (AgendaEntry entry in snapshot.AgendaEntries)
                    {
                        if (entry != null)
                        {
                            _AgendaEntries.Add(entry);
                            EnsureVideoMetadataAsync(entry.Content as VideoItem);
                            EnsureAudioMetadata(entry.Content as AudioItem);
                        }
                    }
                }
            }
            finally
            {
                _isRestoringSourcesState = false;
            }

            if (_chapterVerses.Count > 0)
            {
                SetSelectedVerseIndex(0);
            }
            else
            {
                ChapterVerseList.SelectedIndex = -1;
            }

            if (_AgendaEntries.Count == 0)
            {
                ClearAgendaSelection();
            }

            _skipNextChapterPersistOnClear = true;
            _hasRestoredChapterVerses = _chapterVerses.Count > 0;

            RaiseLyricsUpdated();
        }

        private void PersistSourcesData()
        {
            if (_isRestoringSourcesState || _sourcesPersistenceService == null)
            {
                return;
            }

            _sourcesPersistenceService.Save(_chapterVerses, _resources, _AgendaEntries, _lyrics);
        }

        private void RaiseLyricsUpdated()
        {
            var handler = LyricsUpdated;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        private void InlineCustomText_CustomTextProjectionRequested(object sender, CustomTextEventArgs e)
        {
            if (e == null)
            {
                return;
            }

            var handler = CustomTextProjectionRequested;
            if (handler != null)
            {
                handler(this, e);
            }
        }

        private void InlineCustomText_CustomTextAddToAgendaRequested(object sender, CustomTextEventArgs e)
        {
            if (e == null)
            {
                return;
            }

            var handler = CustomTextAddToAgendaRequested;
            if (handler != null)
            {
                handler(this, e);
            }
        }

        private void InlineTimer_TimerProjectionRequested(object sender, TimerEventArgs e)
        {
            if (e == null)
            {
                return;
            }

            var handler = TimerProjectionRequested;
            if (handler != null)
            {
                handler(this, e);
            }
        }

        private void InlineTimer_TimerAddToAgendaRequested(object sender, TimerEventArgs e)
        {
            if (e == null)
            {
                return;
            }

            var handler = TimerAddToAgendaRequested;
            if (handler != null)
            {
                handler(this, e);
            }
        }

        private int FindLyricIndex(LyricAgendaReference reference)
        {
            if (reference == null)
            {
                return -1;
            }

            if (!string.IsNullOrEmpty(reference.LyricName))
            {
                for (int i = 0; i < _lyrics.Count; i++)
                {
                    LyricItem item = _lyrics[i];
                    if (item == null || item.IsBackground)
                    {
                        continue;
                    }

                    if (string.Equals(item.LyricName ?? string.Empty, reference.LyricName ?? string.Empty, StringComparison.OrdinalIgnoreCase))
                    {
                        if (string.IsNullOrEmpty(reference.LyricSinger) ||
                            string.Equals(item.LyricSinger ?? string.Empty, reference.LyricSinger ?? string.Empty, StringComparison.OrdinalIgnoreCase))
                        {
                            return i;
                        }
                    }
                }
            }

            if (reference.StartIndex >= 0 && reference.StartIndex < _lyrics.Count)
            {
                LyricItem item = _lyrics[reference.StartIndex];
                if (item != null && !item.IsBackground)
                {
                    return reference.StartIndex;
                }
            }

            if (!string.IsNullOrEmpty(reference.SourceFilePath))
            {
                for (int i = 0; i < _lyrics.Count; i++)
                {
                    LyricItem item = _lyrics[i];
                    if (item == null || item.IsBackground)
                    {
                        continue;
                    }

                    string source = item.SourceFilePath ?? string.Empty;
                    if (!string.IsNullOrEmpty(source) && PathsEqual(source, reference.SourceFilePath))
                    {
                        return i;
                    }
                }
            }

            return -1;
        }

        private static string[] ReadAllLinesDetectEncoding(string filePath)
        {
            byte[] bytes = File.ReadAllBytes(filePath);
            Encoding encoding = DetectEncoding(bytes);
            using (var stream = new MemoryStream(bytes))
            using (var reader = new StreamReader(stream, encoding, true))
            {
                var lines = new List<string>();
                while (!reader.EndOfStream)
                {
                    lines.Add(reader.ReadLine());
                }
                return lines.ToArray();
            }
        }

        private static Encoding DetectEncoding(byte[] bytes)
        {
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            {
                return Encoding.UTF8;
            }

            if (bytes.Length >= 2)
            {
                if (bytes[0] == 0xFF && bytes[1] == 0xFE)
                {
                    return Encoding.Unicode;
                }

                if (bytes[0] == 0xFE && bytes[1] == 0xFF)
                {
                    return Encoding.BigEndianUnicode;
                }
            }

            Encoding utf8 = Encoding.UTF8;
            string utf8String = utf8.GetString(bytes);
            byte[] reencoded = utf8.GetBytes(utf8String);
            if (reencoded.Length == bytes.Length && !reencoded.Where((t, i) => t != bytes[i]).Any())
            {
                return utf8;
            }

            try
            {
                return Encoding.GetEncoding(1252);
            }
            catch
            {
                return Encoding.Default;
            }
        }

    }
}
