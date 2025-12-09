using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using pantalla.Models;

namespace pantalla.Views
{
    public partial class SearchSection : UserControl
    {
        private sealed class SearchSuggestion
        {
            public string DisplayText { get; set; }
            public ChapterGroup Chapter { get; set; }
            public LyricSearchEntry LyricEntry { get; set; }
        }

        private sealed class LyricSearchEntry
        {
            public string DisplayName { get; set; }
            public LyricItem Item { get; set; }
            public int Index { get; set; }
            public LyricLibraryEntry LibraryEntry { get; set; }
        }

        private const int MaxSuggestions = 5;
        private const string BiblePlaceholderText = "Escriba para buscar versiculo...";
        private const string LyricPlaceholderText = "Escriba para buscar lirica...";
        private readonly ObservableCollection<SearchSuggestion> _visibleSuggestions = new ObservableCollection<SearchSuggestion>();
        private IList<ChapterGroup> _chapters = new List<ChapterGroup>();
        private IList<LyricSearchEntry> _lyrics = new List<LyricSearchEntry>();
        private bool _suppressTextChanged;
        private bool _isPlaceholderActive = true;
        private string _currentPlaceholderText = BiblePlaceholderText;
        private bool _searchLyrics;

        public event EventHandler<ChapterSelectedEventArgs> ChapterSelected;
        public event EventHandler<LyricEventArgs> LyricSearchRequested;

        public SearchSection()
        {
            InitializeComponent();
            SuggestionsListBox.ItemsSource = _visibleSuggestions;
            ApplyPlaceholder();
            SetSearchMode(false);
            _searchLyrics = false;
        }

        public void Initialize(IEnumerable<ChapterGroup> chapters)
        {
            if (chapters == null)
            {
                _chapters = new List<ChapterGroup>();
                return;
            }

            _chapters = chapters.ToList();
        }

        private void SearchTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_suppressTextChanged || _isPlaceholderActive)
            {
                return;
            }

            UpdateSuggestions();
        }

        private void SearchTextBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Down)
            {
                if (SuggestionsListBox.Visibility != Visibility.Visible || _visibleSuggestions.Count == 0)
                {
                    return;
                }

                SuggestionsListBox.Focus();
                if (SuggestionsListBox.SelectedIndex < 0 && _visibleSuggestions.Count > 0)
                {
                    SuggestionsListBox.SelectedIndex = 0;
                }
                e.Handled = true;
            }
            else if (e.Key == Key.Up)
            {
                if (SuggestionsListBox.Visibility != Visibility.Visible || _visibleSuggestions.Count == 0)
                {
                    return;
                }

                SuggestionsListBox.Focus();
                if (SuggestionsListBox.SelectedIndex < 0)
                {
                    SuggestionsListBox.SelectedIndex = _visibleSuggestions.Count - 1;
                }
                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                CommitSearch();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                HideSuggestions();
                e.Handled = true;
            }
        }

        private void SearchButton_Click(object sender, RoutedEventArgs e)
        {
            CommitSearch();
            SearchTextBox.Focus();
        }

        private void SearchTextBox_GotFocus(object sender, RoutedEventArgs e)
        {
            if (_isPlaceholderActive)
            {
                _suppressTextChanged = true;
                SearchTextBox.Text = string.Empty;
                SearchTextBox.Foreground = Brushes.White;
                _isPlaceholderActive = false;
                _suppressTextChanged = false;
            }

            UpdateSuggestions();
        }

        private void SearchTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            if (SuggestionsListBox.IsKeyboardFocusWithin)
            {
                return;
            }

            string text = SearchTextBox.Text == null ? string.Empty : SearchTextBox.Text.Trim();
            if (text.Length == 0)
            {
                ApplyPlaceholder();
            }

            HideSuggestions();
        }

        public void UpdateLyrics(IEnumerable<LyricLibraryEntry> lyricEntries)
        {
            var entries = new List<LyricSearchEntry>();
            if (lyricEntries != null)
            {
                foreach (LyricLibraryEntry entry in lyricEntries)
                {
                    if (entry == null)
                    {
                        continue;
                    }

                    string display = ResolveLyricDisplayName(entry);
                    if (string.IsNullOrEmpty(display))
                    {
                        continue;
                    }

                    var searchEntry = new LyricSearchEntry
                    {
                        DisplayName = display,
                        LibraryEntry = entry,
                        Index = 0
                    };

                    if (!entries.Any(e => EqualsNormalized(e.DisplayName, searchEntry.DisplayName)))
                    {
                        entries.Add(searchEntry);
                    }
                }
            }

            _lyrics = entries;

            if (_searchLyrics)
            {
                UpdateSuggestions();
            }
        }

        private void UpdateSuggestions()
        {
            string rawQuery = SearchTextBox.Text == null ? string.Empty : SearchTextBox.Text.Trim();
            string suggestionQuery = ExtractSuggestionQuery(rawQuery);
            _visibleSuggestions.Clear();

            if (suggestionQuery.Length == 0)
            {
                SuggestionsListBox.Visibility = Visibility.Collapsed;
                return;
            }

            string normalizedQuery = NormalizeForSuggestion(suggestionQuery);

            if (_searchLyrics)
            {
                IEnumerable<SearchSuggestion> lyricMatches = _lyrics
                    .Where(entry => ContainsNormalized(entry.DisplayName, normalizedQuery))
                    .Take(MaxSuggestions)
                    .Select(entry => new SearchSuggestion
                    {
                        DisplayText = entry.DisplayName,
                        LyricEntry = entry
                    });

                foreach (SearchSuggestion match in lyricMatches)
                {
                    _visibleSuggestions.Add(match);
                }
            }
            else
            {
                IEnumerable<SearchSuggestion> matches = _chapters
                    .Where(c => ContainsNormalized(c.DisplayText, normalizedQuery))
                    .Take(MaxSuggestions)
                    .Select(ch => new SearchSuggestion { DisplayText = ch.DisplayText, Chapter = ch });

                foreach (SearchSuggestion match in matches)
                {
                    _visibleSuggestions.Add(match);
                }
            }

            SuggestionsListBox.Visibility = _visibleSuggestions.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void HideSuggestions()
        {
            SuggestionsListBox.Visibility = Visibility.Collapsed;
            SuggestionsListBox.SelectedIndex = -1;
        }

        private void SuggestionsListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // Keep selection highlighted; actual commit happens on click or Enter.
        }

        private void SuggestionsListBox_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            string rawInput = SearchTextBox.Text == null ? string.Empty : SearchTextBox.Text.Trim();
            bool hasVerseQuery = rawInput.IndexOf(':') >= 0;

            if (_searchLyrics)
            {
                CommitSelection();
            }
            else if (hasVerseQuery)
            {
                TryCommitFromInput();
            }
            else
            {
                CommitSelection();
            }
        }

        private void SuggestionsListBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Down)
            {
                if (SuggestionsListBox.SelectedIndex < _visibleSuggestions.Count - 1)
                {
                    SuggestionsListBox.SelectedIndex++;
                }
                e.Handled = true;
            }
            else if (e.Key == Key.Up)
            {
                if (SuggestionsListBox.SelectedIndex > 0)
                {
                    SuggestionsListBox.SelectedIndex--;
                    e.Handled = true;
                }
                else
                {
                    SearchTextBox.Focus();
                    e.Handled = true;
                }
            }
            else if (e.Key == Key.Enter)
            {
                string rawInput = SearchTextBox.Text == null ? string.Empty : SearchTextBox.Text.Trim();
                bool hasVerseQuery = rawInput.IndexOf(':') >= 0;

                if (_searchLyrics)
                {
                    CommitSelection();
                }
                else if (hasVerseQuery)
                {
                    TryCommitFromInput();
                }
                else
                {
                    CommitSelection();
                }

                SearchTextBox.Focus();
                SearchTextBox.CaretIndex = SearchTextBox.Text.Length;
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                HideSuggestions();
                SearchTextBox.Focus();
                e.Handled = true;
            }
        }

        private void SuggestionsListBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (SearchTextBox.IsKeyboardFocusWithin)
            {
                return;
            }

            HideSuggestions();
        }

        private bool CommitSearch()
        {
            if (_isPlaceholderActive)
            {
                return false;
            }

            bool committed = false;
            string rawInput = SearchTextBox.Text == null ? string.Empty : SearchTextBox.Text.Trim();
            bool hasVerseQuery = rawInput.IndexOf(':') >= 0;

            if ((_searchLyrics || !hasVerseQuery) && SuggestionsListBox.Visibility == Visibility.Visible && _visibleSuggestions.Count > 0)
            {
                if (SuggestionsListBox.SelectedIndex < 0)
                {
                    SuggestionsListBox.SelectedIndex = 0;
                }
                committed = CommitSelection();
            }

            if (!committed)
            {
                committed = TryCommitFromInput();
            }

            return committed;
        }

        private bool CommitSelection()
        {
            var suggestion = SuggestionsListBox.SelectedItem as SearchSuggestion;
            if (suggestion == null)
            {
                return false;
            }

            if (_searchLyrics && suggestion.LyricEntry != null)
            {
                ApplyLyricSelection(suggestion);
                return true;
            }

            if (suggestion.Chapter == null)
            {
                return false;
            }

            _suppressTextChanged = true;
            SearchTextBox.Text = suggestion.DisplayText;
            SearchTextBox.Foreground = Brushes.White;
            _isPlaceholderActive = false;
            _suppressTextChanged = false;

            HideSuggestions();
            SearchTextBox.Focus();
            SearchTextBox.CaretIndex = SearchTextBox.Text.Length;

            RaiseChapterSelected(suggestion.Chapter, null, null);

            return true;
        }

        private bool TryCommitFromInput()
        {
            if (_searchLyrics)
            {
                return TryCommitLyricFromInput();
            }

            string input = SearchTextBox.Text == null ? string.Empty : SearchTextBox.Text.Trim();
            if (input.Length == 0)
            {
                return false;
            }

            ChapterGroup chapter;
            int? startVerse;
            int? endVerse;

            if (!TryParseChapterInput(input, out chapter, out startVerse, out endVerse))
            {
                return false;
            }

            _suppressTextChanged = true;
            SearchTextBox.Text = input;
            SearchTextBox.Foreground = Brushes.White;
            _isPlaceholderActive = false;
            _suppressTextChanged = false;

            HideSuggestions();
            SearchTextBox.Focus();
            SearchTextBox.CaretIndex = SearchTextBox.Text.Length;

            RaiseChapterSelected(chapter, startVerse, endVerse);
            return true;
        }

        private bool TryParseChapterInput(string input, out ChapterGroup chapter, out int? startVerse, out int? endVerse)
        {
            chapter = null;
            startVerse = null;
            endVerse = null;

            if (string.IsNullOrEmpty(input))
            {
                return false;
            }

            string working = input.Trim();
            if (working.Length == 0)
            {
                return false;
            }

            string versePart = null;
            int colonIndex = working.IndexOf(':');
            if (colonIndex >= 0)
            {
                versePart = working.Substring(colonIndex + 1).Trim();
                working = working.Substring(0, colonIndex).Trim();
            }

            string[] tokens = working.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length < 2)
            {
                return false;
            }

            string chapterToken = tokens[tokens.Length - 1];
            int chapterNumber;
            if (!int.TryParse(chapterToken, out chapterNumber))
            {
                return false;
            }

            string bookName = string.Join(" ", tokens.Take(tokens.Length - 1).ToArray());
            chapter = FindChapter(bookName, chapterNumber);
            if (chapter == null)
            {
                return false;
            }

            if (!string.IsNullOrEmpty(versePart))
            {
                int start;
                int end;

                if (versePart.Contains("-"))
                {
                    string[] rangeTokens = versePart.Split(new[] { '-' }, StringSplitOptions.RemoveEmptyEntries);
                    if (rangeTokens.Length != 2)
                    {
                        return false;
                    }

                    if (!int.TryParse(rangeTokens[0], out start) || !int.TryParse(rangeTokens[1], out end))
                    {
                        return false;
                    }

                    if (end < start)
                    {
                        int temp = start;
                        start = end;
                        end = temp;
                    }
                }
                else
                {
                    if (!int.TryParse(versePart, out start))
                    {
                        return false;
                    }
                    end = start;
                }

                if (start < 1)
                {
                    start = 1;
                }

                if (end < 1)
                {
                    end = 1;
                }

                startVerse = start;
                endVerse = end;
            }

            return true;
        }

        private ChapterGroup FindChapter(string bookName, int chapterNumber)
        {
            if (string.IsNullOrEmpty(bookName))
            {
                return null;
            }

            ChapterGroup directMatch = _chapters.FirstOrDefault(ch =>
                ch.ChapterNumber == chapterNumber &&
                string.Equals(ch.BookName, bookName, StringComparison.OrdinalIgnoreCase));

            if (directMatch != null)
            {
                return directMatch;
            }

            string target = NormalizeBookName(bookName);
            ChapterGroup exact = _chapters.FirstOrDefault(ch =>
                ch.ChapterNumber == chapterNumber &&
                string.Equals(NormalizeBookName(ch.BookName), target, StringComparison.OrdinalIgnoreCase));

            if (exact != null)
            {
                return exact;
            }

            return _chapters.FirstOrDefault(ch =>
                ch.ChapterNumber == chapterNumber &&
                NormalizeBookName(ch.BookName).StartsWith(target, StringComparison.OrdinalIgnoreCase));
        }

        private static string NormalizeBookName(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            string cleaned = RemoveDiacritics(value);
            var builder = new StringBuilder(cleaned.Length);
            foreach (char ch in cleaned)
            {
                if (char.IsLetterOrDigit(ch))
                {
                    builder.Append(char.ToUpperInvariant(ch));
                }
            }

            return builder.ToString();
        }

        private static string NormalizeForSuggestion(string input)
        {
            if (string.IsNullOrEmpty(input))
            {
                return string.Empty;
            }

            string cleaned = RemoveDiacritics(input);
            return cleaned.ToUpperInvariant().Trim();
        }

        private static bool ContainsNormalized(string source, string normalizedQuery)
        {
            if (string.IsNullOrEmpty(normalizedQuery))
            {
                return false;
            }

            string normalizedSource = NormalizeForSuggestion(source);
            return normalizedSource.IndexOf(normalizedQuery, StringComparison.Ordinal) >= 0;
        }

        private static bool EqualsNormalized(string a, string b)
        {
            string na = NormalizeForSuggestion(a);
            string nb = NormalizeForSuggestion(b);
            return string.Equals(na, nb, StringComparison.Ordinal);
        }

        private static string RemoveDiacritics(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            string normalized = text.Normalize(NormalizationForm.FormD);
            var builder = new StringBuilder(normalized.Length);

            foreach (char ch in normalized)
            {
                UnicodeCategory category = CharUnicodeInfo.GetUnicodeCategory(ch);
                if (category == UnicodeCategory.NonSpacingMark)
                {
                    continue;
                }

                builder.Append(ch);
            }

            return builder.ToString();
        }

        private string ExtractSuggestionQuery(string input)
        {
            if (string.IsNullOrEmpty(input))
            {
                return string.Empty;
            }

            int colonIndex = input.IndexOf(':');
            string head = colonIndex >= 0 ? input.Substring(0, colonIndex) : input;
            return head.Trim();
        }

        private void RaiseChapterSelected(ChapterGroup chapter, int? startVerse, int? endVerse)
        {
            if (chapter == null)
            {
                return;
            }

            var handler = ChapterSelected;
            if (handler != null)
            {
                handler(this, new ChapterSelectedEventArgs(chapter, startVerse, endVerse));
            }
        }

        private void ApplyPlaceholder()
        {
            _suppressTextChanged = true;
            SearchTextBox.Text = _currentPlaceholderText;
            SearchTextBox.Foreground = Brushes.Gray;
            _isPlaceholderActive = true;
            _suppressTextChanged = false;
        }

        private void ApplyLyricSelection(SearchSuggestion suggestion)
        {
            _suppressTextChanged = true;
            SearchTextBox.Text = suggestion.DisplayText;
            SearchTextBox.Foreground = Brushes.White;
            _isPlaceholderActive = false;
            _suppressTextChanged = false;

            HideSuggestions();
            SearchTextBox.Focus();
            SearchTextBox.CaretIndex = SearchTextBox.Text.Length;

            if (suggestion.LyricEntry != null)
            {
                RaiseLyricSelected(suggestion.LyricEntry);
            }
        }

        private bool TryCommitLyricFromInput()
        {
            string input = SearchTextBox.Text == null ? string.Empty : SearchTextBox.Text.Trim();
            if (string.IsNullOrEmpty(input))
            {
                return false;
            }

            string normalized = NormalizeForSuggestion(input);
            var candidate = _lyrics
                .Where(entry => ContainsNormalized(entry.DisplayName, normalized))
                .Select(entry => new SearchSuggestion
                {
                    DisplayText = entry.DisplayName,
                    LyricEntry = entry
                })
                .FirstOrDefault();

            if (candidate == null)
            {
                return false;
            }

            ApplyLyricSelection(candidate);
            return true;
        }

        private void RaiseLyricSelected(LyricSearchEntry entry)
        {
            if (entry == null)
            {
                return;
            }

            var handler = LyricSearchRequested;
            if (handler != null)
            {
                if (entry.Item != null)
                {
                    handler(this, new LyricEventArgs(entry.Item, entry.Index));
                }
                else if (entry.LibraryEntry != null)
                {
                    handler(this, new LyricEventArgs(entry.LibraryEntry));
                }
            }
        }

        private string ResolveLyricDisplayName(LyricLibraryEntry entry)
        {
            if (entry == null)
            {
                return string.Empty;
            }

            if (!string.IsNullOrEmpty(entry.LyricName))
            {
                return entry.LyricName;
            }

            if (!string.IsNullOrEmpty(entry.SourceDisplayName))
            {
                return entry.SourceDisplayName;
            }

            if (!string.IsNullOrEmpty(entry.SourceFilePath))
            {
                try
                {
                    return Path.GetFileNameWithoutExtension(entry.SourceFilePath);
                }
                catch
                {
                    return entry.SourceFilePath;
                }
            }

            return string.Empty;
        }

        private void BibleToggleButton_Click(object sender, RoutedEventArgs e)
        {
            SetSearchMode(false);
        }

        private void LyricToggleButton_Click(object sender, RoutedEventArgs e)
        {
            SetSearchMode(true);
        }

        private void SetSearchMode(bool useLyricSearch)
        {
            bool changed = _searchLyrics != useLyricSearch;
            _searchLyrics = useLyricSearch;
            if (BibleToggleButton != null)
            {
                BibleToggleButton.IsChecked = !_searchLyrics;
            }
            if (LyricToggleButton != null)
            {
                LyricToggleButton.IsChecked = _searchLyrics;
            }

            _currentPlaceholderText = _searchLyrics ? LyricPlaceholderText : BiblePlaceholderText;
            if (_isPlaceholderActive)
            {
                ApplyPlaceholder();
            }

            if (changed)
            {
                _visibleSuggestions.Clear();
                SuggestionsListBox.Visibility = Visibility.Collapsed;
                UpdateSuggestions();
            }
        }
    }

}


