using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Microsoft.Win32;
using pantalla.Models;
using pantalla.Services;

namespace pantalla.Views
{
    public sealed class LyricLineResult
    {
        public string Text { get; set; }
        public LyricLibraryEntry Entry { get; set; }
    }

    public partial class LyricManagementWindow : Window
    {
        private readonly SourcesSection _hostSection;
        private readonly LyricLibraryService _libraryService;
        private readonly ObservableCollection<LyricLibraryEntry> _libraryEntries = new ObservableCollection<LyricLibraryEntry>();
        private readonly ObservableCollection<string> _currentLyricLines = new ObservableCollection<string>();
        private readonly ObservableCollection<LyricLineResult> _filteredLyricLines = new ObservableCollection<LyricLineResult>();
        private readonly ListCollectionView _singerView;
        private readonly ListCollectionView _lyricView;
        private readonly ListCollectionView _lyricItemsView;
        private bool _suppressEntrySelection;
        private bool _suppressLyricItemUpdate;
        private bool _suppressFilterUpdates;
        private bool _suppressManualTextChange;
        private bool _manualLyricPlaceholderActive = true;
        private const string ManualLyricPlaceholderText = "Pegar texto de lirica";
        private string _selectedSingerFilterName = string.Empty;
        private string _selectedLyricLineText = string.Empty;
        private LyricLibraryEntry _selectedEntry;
        private LyricLibraryEntry _currentEntry;

        public LyricManagementWindow(SourcesSection hostSection, LyricLibraryService libraryService)
        {
            InitializeComponent();
            _hostSection = hostSection;
            _libraryService = libraryService ?? new LyricLibraryService();
            _singerView = new ListCollectionView(_libraryEntries);
            _lyricView = new ListCollectionView(_libraryEntries);
            _lyricItemsView = new ListCollectionView(_filteredLyricLines);
            InitializeDataBindings();
            LoadPersistedEntries();
            UpdateButtonStates();
            ApplyManualLyricPlaceholder();
            UpdateLoadTextButtonState();
        }

        private void ManualLyricTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_suppressManualTextChange)
            {
                return;
            }

            if (_manualLyricPlaceholderActive)
            {
                _manualLyricPlaceholderActive = false;
                ManualLyricTextBox.Foreground = Brushes.White;
            }

            UpdateLoadTextButtonState();
        }

        private void ManualLyricTextBox_GotFocus(object sender, RoutedEventArgs e)
        {
            if (_manualLyricPlaceholderActive)
            {
                _suppressManualTextChange = true;
                ManualLyricTextBox.Text = string.Empty;
                ManualLyricTextBox.Foreground = Brushes.White;
                _manualLyricPlaceholderActive = false;
                _suppressManualTextChange = false;
                UpdateLoadTextButtonState();
            }
        }

        private void ManualLyricTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            string text = ManualLyricTextBox != null ? ManualLyricTextBox.Text : string.Empty;
            if (IsNullOrWhiteSpace(text))
            {
                ApplyManualLyricPlaceholder();
            }
        }

        private void InitializeDataBindings()
        {
            SingerNamesListBox.ItemsSource = _singerView;
            LyricNamesListBox.ItemsSource = _lyricView;
            LyricItemsListBox.ItemsSource = _lyricItemsView;
            SingerNamesListBox.DisplayMemberPath = "SingerName";
            LyricNamesListBox.DisplayMemberPath = "LyricName";
        }

        private void LoadPersistedEntries()
        {
            List<LyricLibraryEntry> storedEntries = _libraryService.LoadEntries();
            if (storedEntries == null)
            {
                return;
            }

            foreach (LyricLibraryEntry entry in storedEntries)
            {
                if (entry != null)
                {
                    if (entry.LyricItems == null)
                    {
                        entry.LyricItems = new List<string>();
                    }
                    _libraryEntries.Add(entry);
                }
            }

            ClearEditor();
            UpdateButtonStates();
        }

        private void LoadFromFileButton_Click(object sender, RoutedEventArgs e)
        {
            if (_hostSection == null)
            {
                MessageBox.Show("No se puede abrir la sección principal.", "Líricas", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var dialog = new OpenFileDialog
            {
                Filter = "Archivos de texto|*.txt",
                Multiselect = false
            };

            bool? result = dialog.ShowDialog(this);
            if (result != true)
            {
                return;
            }

            string filePath = dialog.FileName;
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
            {
                MessageBox.Show("Seleccione un archivo de texto válido.", "Líricas", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            bool forceUppercase = UppercaseCheckBox != null && UppercaseCheckBox.IsChecked == true;
            bool insertSeparators = InterlineCheckBox != null && InterlineCheckBox.IsChecked == true;
            int linesPerScreen = Math.Max(1, GetLinesPerScreenSelection());

            LyricLibraryEntry entry = _hostSection.CreateLibraryEntryFromFile(filePath, forceUppercase, insertSeparators, linesPerScreen);
            if (entry == null)
            {
                MessageBox.Show("No se pudo cargar el archivo seleccionado.", "Líricas", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            entry.SingerName = "Cantante Desconocido";
            entry.LyricName = Path.GetFileNameWithoutExtension(filePath);
            _suppressEntrySelection = true;
            SingerNamesListBox.SelectedIndex = -1;
            LyricNamesListBox.SelectedIndex = -1;
            _suppressEntrySelection = false;
            _selectedEntry = null;
            LoadEntryIntoEditor(entry);
            UpdateButtonStates();
        }

        private void LoadFromTextButton_Click(object sender, RoutedEventArgs e)
        {
            if (_hostSection == null)
            {
                MessageBox.Show("No se puede abrir la sección principal.", "Líricas", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string rawText = ManualLyricTextBox != null ? ManualLyricTextBox.Text : string.Empty;
            if (IsPlaceholderActive() || IsNullOrWhiteSpace(rawText))
            {
                MessageBox.Show("Ingrese el texto de la lírica.", "Líricas", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            bool forceUppercase = UppercaseCheckBox != null && UppercaseCheckBox.IsChecked == true;
            bool addSpacing = InterlineCheckBox != null && InterlineCheckBox.IsChecked == true;
            int linesPerScreen = Math.Max(1, GetLinesPerScreenSelection());

            LyricLibraryEntry entry = _hostSection.CreateLibraryEntryFromText(rawText, forceUppercase, addSpacing, linesPerScreen);
            if (entry == null)
            {
                MessageBox.Show("El texto no tiene el formato correcto.", "Líricas", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            entry.SingerName = NormalizeText(SingerNameTextBox.Text, "Cantante Desconocido");
            entry.LyricName = NormalizeText(LyricNameTextBox.Text, "Lírica Manual");
            _selectedEntry = null;
            LoadEntryIntoEditor(entry);
            UpdateButtonStates();
        }

        private void SaveLyricButton_Click(object sender, RoutedEventArgs e)
        {
            if (_currentEntry == null)
            {
                MessageBox.Show("Cargue primero una lírica para guardar.", "Líricas", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            ApplyEditorFieldsToEntry();
            PersistCurrentEntry(true);
        }

        private void UseLyricButton_Click(object sender, RoutedEventArgs e)
        {
            if (!EnsureEntryReady())
            {
                return;
            }

            ApplyEditorFieldsToEntry();
            PersistCurrentEntry(false);
            _hostSection.ApplyLyricLibraryEntry(CloneEntry(_currentEntry));
            MessageBox.Show("La lírica fue cargada en la lista principal.", "Líricas", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void ScheduleLyricButton_Click(object sender, RoutedEventArgs e)
        {
            if (!EnsureEntryReady())
            {
                return;
            }

            ApplyEditorFieldsToEntry();
            PersistCurrentEntry(false);
            _hostSection.ScheduleLyricLibraryEntry(CloneEntry(_currentEntry));
            MessageBox.Show("La lírica fue agregada a la agenda.", "Líricas", MessageBoxButton.OK, MessageBoxImage.Information);
        }


        private void SingerNamesListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressEntrySelection)
            {
                return;
            }

            var selected = SingerNamesListBox.SelectedItem as LyricLibraryEntry;
            _selectedSingerFilterName = selected != null ? selected.SingerName ?? string.Empty : string.Empty;

            if (!_suppressFilterUpdates)
            {
                ApplyLyricNameFilter(LyricNameTextBox.Text);
            }
        }

        private void LyricNamesListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressEntrySelection)
            {
                return;
            }

            var selected = LyricNamesListBox.SelectedItem as LyricLibraryEntry;
            _selectedEntry = selected != null ? CloneEntry(selected) : null;

            if (_selectedEntry != null)
            {
                LoadEntryIntoEditor(_selectedEntry);
            }
            else
            {
                ClearEditor();
            }

            UpdateButtonStates();
        }

        private void LyricItemsListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressLyricItemUpdate)
            {
                return;
            }

            _suppressLyricItemUpdate = true;
            _suppressFilterUpdates = true;
            var result = LyricItemsListBox.SelectedItem as LyricLineResult;
            string selectedLine = result != null ? result.Text : string.Empty;
            LyricItemTextBox.Text = selectedLine ?? string.Empty;
            _selectedLyricLineText = selectedLine ?? string.Empty;
            _suppressFilterUpdates = false;
            _suppressLyricItemUpdate = false;

            if (result == null)
            {
                ClearLyricLineSelection(true);
            }
            else if (!_suppressFilterUpdates)
            {
                ApplyLyricNameFilter(LyricNameTextBox.Text);
            }
        }

        private void LyricItemTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_suppressLyricItemUpdate)
            {
                return;
            }

            if (!_suppressFilterUpdates)
            {
                _selectedLyricLineText = string.Empty;
                ApplyLyricNameFilter(LyricNameTextBox.Text);
                ApplyLyricItemFilter(LyricItemTextBox.Text);
            }
            else if (_currentEntry != null && _currentEntry.LyricItems != null)
            {
                _filteredLyricLines.Clear();
                foreach (string line in _currentEntry.LyricItems)
                {
                    _filteredLyricLines.Add(new LyricLineResult
                    {
                        Text = line ?? string.Empty,
                        Entry = _currentEntry
                    });
                }
                _lyricItemsView.Refresh();
            }
        }

        private void SingerNameTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_suppressFilterUpdates)
            {
                return;
            }

            ApplySingerFilter(SingerNameTextBox.Text);
        }

        private void LyricNameTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_suppressFilterUpdates)
            {
                return;
            }

            ApplyLyricNameFilter(LyricNameTextBox.Text);
        }

        private void LoadEntryIntoEditor(LyricLibraryEntry entry)
        {
            _currentEntry = entry != null ? CloneEntry(entry) : null;
            _currentLyricLines.Clear();
            _filteredLyricLines.Clear();
            _suppressFilterUpdates = true;

            if (_currentEntry == null)
            {
                _suppressLyricItemUpdate = true;
                SingerNameTextBox.Text = string.Empty;
                LyricNameTextBox.Text = string.Empty;
                LyricItemsListBox.SelectedIndex = -1;
                LyricItemTextBox.Text = string.Empty;
                _suppressLyricItemUpdate = false;
                _selectedLyricLineText = string.Empty;
                _suppressFilterUpdates = false;
                ApplyLyricItemFilter(LyricItemTextBox.Text);
                UpdateButtonStates();
                return;
            }

            SingerNameTextBox.Text = _currentEntry.SingerName ?? string.Empty;
            LyricNameTextBox.Text = _currentEntry.LyricName ?? string.Empty;

            if (_currentEntry.LyricItems != null)
            {
                foreach (string line in _currentEntry.LyricItems)
                {
                    _currentLyricLines.Add(line ?? string.Empty);
                }
            }

            _suppressLyricItemUpdate = true;
            LyricItemTextBox.Text = _currentLyricLines.Count > 0 ? _currentLyricLines[0] : string.Empty;
            _suppressLyricItemUpdate = false;
            _selectedLyricLineText = string.Empty;

            if (_currentLyricLines.Count > 0)
            {
                LyricItemsListBox.SelectedIndex = 0;
            }
            else
            {
                LyricItemsListBox.SelectedIndex = -1;
            }

            _suppressFilterUpdates = false;
            ApplyLyricItemFilter(LyricItemTextBox.Text);
            UpdateButtonStates();
            UpdateLoadTextButtonState();
        }

        private void ApplyEditorFieldsToEntry()
        {
            if (_currentEntry == null)
            {
                return;
            }

            _currentEntry.SingerName = NormalizeText(SingerNameTextBox.Text, "Cantante Desconocido");
            string fallbackName = _currentEntry.SourceDisplayName ?? "Lírica";
            _currentEntry.LyricName = NormalizeText(LyricNameTextBox.Text, fallbackName);
            _currentEntry.LyricItems = _currentLyricLines.ToList();
        }

        private void PersistCurrentEntry(bool notifyUser)
        {
            if (_currentEntry == null)
            {
                return;
            }

            if (string.IsNullOrEmpty(_currentEntry.Id))
            {
                _currentEntry.Id = Guid.NewGuid().ToString("N");
            }

            LyricLibraryEntry existing = _libraryEntries.FirstOrDefault(e => EntriesMatch(e, _currentEntry));
            LyricLibraryEntry targetEntry;
            if (existing == null)
            {
                targetEntry = CloneEntry(_currentEntry);
                _libraryEntries.Add(targetEntry);
            }
            else
            {
                CopyEntryData(_currentEntry, existing);
                targetEntry = existing;
            }

            _libraryService.SaveEntries(_libraryEntries);

            if (targetEntry != null)
            {
                _suppressEntrySelection = true;
                SingerNamesListBox.SelectedItem = targetEntry;
                LyricNamesListBox.SelectedItem = targetEntry;
                _suppressEntrySelection = false;
                _selectedSingerFilterName = targetEntry.SingerName ?? string.Empty;
                _selectedEntry = CloneEntry(targetEntry);
            }

            UpdateButtonStates();

            if (notifyUser)
            {
                MessageBox.Show("La lírica fue guardada en la biblioteca local.", "Líricas", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void EditLyricButton_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedEntry == null)
            {
                MessageBox.Show("Seleccione una lírica para editar.", "Líricas", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            LoadEntryIntoEditor(_selectedEntry);
        }

        private void DeleteLyricButton_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedEntry == null)
            {
                MessageBox.Show("Seleccione una lírica para eliminar.", "Líricas", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            LyricLibraryEntry target = _libraryEntries.FirstOrDefault(entry => EntriesMatch(entry, _selectedEntry));
            if (target == null)
            {
                MessageBox.Show("No se encontró la lírica seleccionada.", "Líricas", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            _libraryEntries.Remove(target);
            _libraryService.SaveEntries(_libraryEntries);

            if (_currentEntry != null && EntriesMatch(_currentEntry, target))
            {
                ClearEditor();
            }

            _selectedEntry = null;
            ClearSingerSelection();
            ClearLyricSelection();
        }

        private void ClearEditor()
        {
            _currentEntry = null;
            _currentLyricLines.Clear();
            _filteredLyricLines.Clear();
            _suppressFilterUpdates = true;
            SingerNameTextBox.Text = string.Empty;
            LyricNameTextBox.Text = string.Empty;
            ClearLyricLineSelection(false);
            LyricItemTextBox.Text = string.Empty;
            _suppressFilterUpdates = false;
            ApplySingerFilter(SingerNameTextBox.Text);
            ApplyLyricNameFilter(LyricNameTextBox.Text);
            ApplyLyricItemFilter(string.Empty);
        }

        private void UpdateButtonStates()
        {
            bool hasSelection = _selectedEntry != null;
            bool hasEditable = _currentEntry != null;

            if (LoadFromFileButton != null)
            {
                LoadFromFileButton.IsEnabled = true;
            }

            UpdateLoadTextButtonState();

            if (SaveButton != null)
            {
                SaveButton.IsEnabled = hasEditable;
            }

        }


        private void ClearLyricSelection()
        {
            _suppressEntrySelection = true;
            LyricNamesListBox.SelectedIndex = -1;
            _suppressEntrySelection = false;
            _selectedEntry = null;
            UpdateButtonStates();
        }

        private void ClearLyricLineSelection(bool notifyLyricNameFilter)
        {
            _suppressLyricItemUpdate = true;
            LyricItemsListBox.SelectedIndex = -1;
            _suppressLyricItemUpdate = false;
            _selectedLyricLineText = string.Empty;
            if (notifyLyricNameFilter && !_suppressFilterUpdates)
            {
                ApplyLyricNameFilter(LyricNameTextBox.Text);
            }
        }

        private void ClearSingerSelection()
        {
            _suppressEntrySelection = true;
            SingerNamesListBox.SelectedIndex = -1;
            _suppressEntrySelection = false;
            _selectedSingerFilterName = string.Empty;
        }

        private void ApplySingerFilter(string filterText)
        {
            if (_singerView == null)
            {
                return;
            }

            string criteria = NormalizeFilter(filterText);
            if (criteria.Length == 0)
            {
                _singerView.Filter = null;
            }
            else
            {
                _singerView.Filter = item =>
                {
                    var entry = item as LyricLibraryEntry;
                    return entry != null && ContainsIgnoreCase(entry.SingerName, criteria);
                };
            }

            _singerView.Refresh();

            if (!_suppressFilterUpdates)
            {
                ClearSingerSelection();
                ApplyLyricNameFilter(LyricNameTextBox.Text);
            }
        }

        private void ApplyLyricNameFilter(string filterText)
        {
            if (_lyricView == null)
            {
                return;
            }

            string criteria = NormalizeFilter(filterText);
            string singerCriteria = NormalizeFilter(_selectedSingerFilterName);
            string lineCriteria = NormalizeFilter(_selectedLyricLineText);

            if (criteria.Length == 0 && singerCriteria.Length == 0 && lineCriteria.Length == 0)
            {
                _lyricView.Filter = null;
            }
            else
            {
                _lyricView.Filter = item =>
                {
                    var entry = item as LyricLibraryEntry;
                    if (entry == null)
                    {
                        return false;
                    }

                    if (singerCriteria.Length > 0 &&
                        !string.Equals(entry.SingerName ?? string.Empty, singerCriteria, StringComparison.OrdinalIgnoreCase))
                    {
                        return false;
                    }

                    if (lineCriteria.Length > 0)
                    {
                        if (entry.LyricItems == null || !entry.LyricItems.Any(line => ContainsIgnoreCase(line ?? string.Empty, lineCriteria)))
                        {
                            return false;
                        }
                    }

                    if (criteria.Length == 0)
                    {
                        return true;
                    }

                    return ContainsIgnoreCase(entry.LyricName, criteria);
                };
            }

            _lyricView.Refresh();
            ClearLyricSelection();
        }

        private void ApplyLyricItemFilter(string filterText)
        {
            string criteria = NormalizeFilter(filterText);
            ClearLyricLineSelection(false);
            _filteredLyricLines.Clear();

            if (criteria.Length == 0)
            {
                if (_currentEntry != null && _currentEntry.LyricItems != null)
                {
                    foreach (string line in _currentEntry.LyricItems)
                    {
                        _filteredLyricLines.Add(new LyricLineResult
                        {
                            Text = line ?? string.Empty,
                            Entry = _currentEntry
                        });
                    }
                }
            }
            else
            {
                foreach (LyricLibraryEntry entry in _libraryEntries)
                {
                    if (entry == null || entry.LyricItems == null)
                    {
                        continue;
                    }

                    foreach (string line in entry.LyricItems)
                    {
                        string value = line ?? string.Empty;
                        if (ContainsIgnoreCase(value, criteria))
                        {
                            _filteredLyricLines.Add(new LyricLineResult
                            {
                                Text = value,
                                Entry = entry
                            });
                        }
                    }
                }
            }

            _lyricItemsView.Refresh();
            if (_filteredLyricLines.Count == 0)
            {
                ClearLyricLineSelection(true);
            }
        }

        private void ResetLibrarySelection()
        {
            _suppressEntrySelection = true;
            SingerNamesListBox.SelectedIndex = -1;
            LyricNamesListBox.SelectedIndex = -1;
            _suppressEntrySelection = false;
            _selectedEntry = null;
            UpdateButtonStates();
        }

        private static string NormalizeFilter(string text)
        {
            return text == null ? string.Empty : text.Trim();
        }

        private int GetLinesPerScreenSelection()
        {
            if (LinesPerScreenComboBox == null)
            {
                return 3;
            }

            ComboBoxItem item = LinesPerScreenComboBox.SelectedItem as ComboBoxItem;
            if (item != null && item.Tag != null)
            {
                int parsed;
                if (int.TryParse(item.Tag.ToString(), out parsed) && parsed > 0)
                {
                    return parsed;
                }
            }

            return 3;
        }

        private static string NormalizeText(string text, string fallback)
        {
            string trimmed = text == null ? string.Empty : text.Trim();
            return trimmed.Length > 0 ? trimmed : fallback;
        }

        private static bool IsNullOrWhiteSpace(string value)
        {
            return value == null || value.Trim().Length == 0;
        }

        private static bool ContainsIgnoreCase(string source, string keyword)
        {
            if (string.IsNullOrEmpty(keyword))
            {
                return true;
            }

            if (string.IsNullOrEmpty(source))
            {
                return false;
            }

            return CultureInfo.CurrentCulture.CompareInfo.IndexOf(source, keyword, CompareOptions.IgnoreCase) >= 0;
        }

        private void SingerNamesList_EditMenuItem_Click(object sender, RoutedEventArgs e)
        {
            var entry = SingerNamesListBox != null ? SingerNamesListBox.SelectedItem as LyricLibraryEntry : null;
            if (entry == null)
            {
                return;
            }

            _suppressFilterUpdates = true;
            SingerNameTextBox.Text = entry.SingerName ?? string.Empty;
            _suppressFilterUpdates = false;
            ApplySingerFilter(SingerNameTextBox.Text);
        }

        private void LyricNamesList_EditMenuItem_Click(object sender, RoutedEventArgs e)
        {
            var entry = LyricNamesListBox != null ? LyricNamesListBox.SelectedItem as LyricLibraryEntry : null;
            if (entry == null)
            {
                return;
            }

            string name = entry.LyricName;
            if (string.IsNullOrEmpty(name))
            {
                name = entry.SourceDisplayName ?? string.Empty;
            }

            _suppressFilterUpdates = true;
            LyricNameTextBox.Text = name ?? string.Empty;
            _suppressFilterUpdates = false;
            ApplyLyricNameFilter(LyricNameTextBox.Text);
        }

        private void LyricItemsList_EditMenuItem_Click(object sender, RoutedEventArgs e)
        {
            var line = LyricItemsListBox != null ? LyricItemsListBox.SelectedItem as LyricLineResult : null;
            if (line == null)
            {
                return;
            }

            _suppressLyricItemUpdate = true;
            LyricItemTextBox.Text = line.Text ?? string.Empty;
            _suppressLyricItemUpdate = false;
            _selectedLyricLineText = LyricItemTextBox.Text ?? string.Empty;
        }

        private void UpdateLoadTextButtonState()
        {
            if (LoadTextButton == null)
            {
                return;
            }

            string text = ManualLyricTextBox != null ? ManualLyricTextBox.Text : string.Empty;
            bool enabled = !_manualLyricPlaceholderActive && !IsNullOrWhiteSpace(text);
            LoadTextButton.IsEnabled = enabled;
        }

        private void ApplyManualLyricPlaceholder()
        {
            if (ManualLyricTextBox == null)
            {
                return;
            }

            _suppressManualTextChange = true;
            ManualLyricTextBox.Text = ManualLyricPlaceholderText;
            ManualLyricTextBox.Foreground = Brushes.Gray;
            _manualLyricPlaceholderActive = true;
            _suppressManualTextChange = false;
            UpdateLoadTextButtonState();
        }

        private bool IsPlaceholderActive()
        {
            return _manualLyricPlaceholderActive;
        }

        private static bool EntriesMatch(LyricLibraryEntry a, LyricLibraryEntry b)
        {
            if (a == null || b == null)
            {
                return false;
            }

            if (!string.IsNullOrEmpty(a.Id) && !string.IsNullOrEmpty(b.Id))
            {
                return string.Equals(a.Id, b.Id, StringComparison.OrdinalIgnoreCase);
            }

            string aPath = a.SourceFilePath ?? string.Empty;
            string bPath = b.SourceFilePath ?? string.Empty;
            return string.Equals(aPath, bPath, StringComparison.OrdinalIgnoreCase);
        }

        private static void CopyEntryData(LyricLibraryEntry source, LyricLibraryEntry target)
        {
            if (source == null || target == null)
            {
                return;
            }

            target.Id = source.Id;
            target.LyricName = source.LyricName;
            target.SingerName = source.SingerName;
            target.BackgroundSpecification = source.BackgroundSpecification;
            target.SourceFilePath = source.SourceFilePath;
            target.SourceDisplayName = source.SourceDisplayName;
            target.LyricItems = source.LyricItems != null ? new List<string>(source.LyricItems) : new List<string>();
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

        private bool EnsureEntryReady()
        {
            if (_hostSection == null)
            {
                MessageBox.Show("No se encontró la sección principal.", "Líricas", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            if (_currentEntry == null)
            {
                MessageBox.Show("Seleccione o cargue una lírica.", "Líricas", MessageBoxButton.OK, MessageBoxImage.Information);
                return false;
            }

            if (string.IsNullOrEmpty(_currentEntry.Id))
            {
                _currentEntry.Id = Guid.NewGuid().ToString("N");
            }

            return true;
        }
    }
}
