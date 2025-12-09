using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using pantalla.Models;
using pantalla.Services;
using pantalla.Services.Transmission;
using pantalla.Views;

namespace pantalla
{
    public partial class MainWindow : Window
    {
        private enum NavigationContext { None, Chapter, Lyric, Image, Agenda }
        private BibleDataService _bibleDataService;
        private List<ChapterVerse> _currentVerses = new List<ChapterVerse>();
        private int _currentPreviewIndex = -1;
        private ChapterVerse _currentPreviewVerse;
        private ChapterVerse _currentLiveVerse;
        private ProjectionWindow _salonProjectionWindow;
        private ProjectionWindow _pulpitoProjectionWindow;
        private bool _pulpitoIsProjecting;
        private bool _isPulpitoIndependent;

        private bool _previewIsCustomText;
        private CustomTextPayload _currentPreviewCustomText = new CustomTextPayload();
        private bool _liveIsCustomText;
        private CustomTextPayload _currentLiveCustomText = new CustomTextPayload();
        private bool _previewIsTimer;
        private TimerPayload _currentPreviewTimer = new TimerPayload();
        private bool _liveIsTimer;
        private TimerPayload _currentLiveTimer = new TimerPayload();
        private TimerPayload _activeTimerPayload;
        private DateTime? _activeTimerEndTimeUtc;
        private TimeSpan _activeTimerOriginalDuration = TimeSpan.Zero;
        private DispatcherTimer _timerCountdownDispatcher;

        private bool _previewIsImage;
        private ImageItem _currentPreviewImage;
        private bool _liveIsImage;
        private ImageItem _currentLiveImage;
        private bool _previewIsVideo;
        private VideoItem _currentPreviewVideo;
        private bool _liveIsVideo;
        private VideoItem _currentLiveVideo;
        private bool _liveIsAudio;
        private AudioItem _currentLiveAudio;
        private MediaPlayer _audioPlayer;
        internal static readonly string LogFilePath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory ?? string.Empty, "log.txt");

        private List<ImageItem> _currentImages = new List<ImageItem>();
        private int _currentImageIndex = -1;

        private List<LyricItem> _currentLyrics = new List<LyricItem>();
        private NavigationContext _navigationContext = NavigationContext.None;
        private int _currentLyricIndex = -1;
        private LyricItem _currentPreviewLyric;
        private LyricItem _currentLiveLyric;
        private bool _previewIsLyric;
        private bool _liveIsLyric;

        private bool _previewIsAgenda;
        private int _currentAgendaIndex = -1;
        private bool _liveIsAgenda;
        private int _currentLiveAgendaIndex = -1;
        private bool _suppressSalonProjectToggle;
        private bool _suppressPulpitoProjectToggle;
        private bool _salonIsTransmitting;
        private bool _suppressSalonPlayPauseToggle;
        private bool _suppressSalonSliderChange;
        private bool _salonVideoIsPlaying;
        private double _salonVideoPosition;
        private DispatcherTimer _videoProgressDispatcher;
        private bool _salonSliderIsDragging;
        private bool _audioIsPlaying;
        private TimeSpan _audioDuration = TimeSpan.Zero;
        private static readonly string[] SupportedAudioExtensions = new[] { ".mp3", ".wav", ".wma", ".aac", ".ogg", ".flac", ".m4a" };
        private readonly ObservableCollection<string> _logEntries = new ObservableCollection<string>();
        private static event Action<string> LogEntryWritten;
        private readonly RtmpTransmissionService _rtmpTransmissionService = new RtmpTransmissionService();

        private static readonly Color DefaultChapterTextColor = Colors.White;
        private static readonly Color DefaultChapterBackgroundColor = Color.FromRgb(30, 30, 30);

        private ProjectionConsole SalonProjectionControl
        {
            get { return ProjectionSectionControl != null ? ProjectionSectionControl.SalonProjectionControl : null; }
        }

        private ProjectionConsole PulpitoProjectionControl
        {
            get { return ProjectionSectionControl != null ? ProjectionSectionControl.PulpitoProjectionControl : null; }
        }

        private ToggleButton SalonTransmitToggle
        {
            get { return ProjectionSectionControl != null ? ProjectionSectionControl.SalonTransmitToggle : null; }
        }

        private ToggleButton SalonProjectToggle
        {
            get { return ProjectionSectionControl != null ? ProjectionSectionControl.SalonProjectToggle : null; }
        }

        private ToggleButton PulpitoIndependentToggle
        {
            get { return ProjectionSectionControl != null ? ProjectionSectionControl.PulpitoIndependentToggle : null; }
        }

        private ToggleButton PulpitoProjectToggle
        {
            get { return ProjectionSectionControl != null ? ProjectionSectionControl.PulpitoProjectToggle : null; }
        }

        private Ellipse SalonScreenStatus
        {
            get { return ProjectionSectionControl != null ? ProjectionSectionControl.SalonScreenStatus : null; }
        }

        private Ellipse SalonTransmissionStatus
        {
            get { return ProjectionSectionControl != null ? ProjectionSectionControl.SalonTransmissionStatus : null; }
        }

        private Ellipse PulpitoScreenStatus
        {
            get { return ProjectionSectionControl != null ? ProjectionSectionControl.PulpitoScreenStatus : null; }
        }

        public MainWindow()
        {
            InitializeComponent();
            PreviewKeyDown += MainWindow_PreviewKeyDown;
            _timerCountdownDispatcher = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _timerCountdownDispatcher.Tick += TimerCountdownDispatcher_Tick;
            HookProjectionSectionEvents();
            SetVideoControlsEnabled(false);
            _videoProgressDispatcher = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            _videoProgressDispatcher.Tick += VideoProgressDispatcher_Tick;
            _videoProgressDispatcher.Start();
            _audioPlayer = new MediaPlayer();
            _audioPlayer.MediaEnded += AudioPlayer_MediaEnded;
            _audioPlayer.MediaOpened += AudioPlayer_MediaOpened;
            if (LogListBox != null)
            {
                LogListBox.ItemsSource = _logEntries;
            }
            LogEntryWritten += MainWindow_LogEntryWritten;
            Closing += MainWindow_Closing;
            InitializeData();
            RefreshScreenStatuses();
            SetSalonProjecting(false);
            SetPulpitoProjecting(false);
            _rtmpTransmissionService.StatusChanged += RtmpTransmissionService_StatusChanged;
            UpdateTransmissionIndicator(false);
        }

        private void HookProjectionSectionEvents()
        {
            if (ProjectionSectionControl == null)
            {
                return;
            }

            if (SalonTransmitToggle != null)
            {
                SalonTransmitToggle.Checked += SalonTransmitToggle_Checked;
                SalonTransmitToggle.Unchecked += SalonTransmitToggle_Unchecked;
            }

            if (SalonProjectToggle != null)
            {
                SalonProjectToggle.Checked += SalonProjectToggle_Checked;
                SalonProjectToggle.Unchecked += SalonProjectToggle_Unchecked;
            }

            if (PulpitoIndependentToggle != null)
            {
                PulpitoIndependentToggle.Checked += PulpitoIndependentToggle_Checked;
                PulpitoIndependentToggle.Unchecked += PulpitoIndependentToggle_Unchecked;
            }

            if (PulpitoProjectToggle != null)
            {
                PulpitoProjectToggle.Checked += PulpitoProjectToggle_Checked;
                PulpitoProjectToggle.Unchecked += PulpitoProjectToggle_Unchecked;
            }

            ProjectionSectionControl.SalonPlayPauseChanged += ProjectionSectionControl_SalonPlayPauseChanged;
            ProjectionSectionControl.SalonVideoPositionChanged += ProjectionSectionControl_SalonVideoPositionChanged;

            Slider slider = ProjectionSectionControl.SalonVideoSliderControl;
            if (slider != null)
            {
                slider.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler(SalonVideoSlider_DragStarted), true);
                slider.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler(SalonVideoSlider_DragCompleted), true);
            }

            if (SourcesSectionControl != null)
            {
                SourcesSectionControl.AudioPlaybackRequested += SourcesSectionControl_AudioPlaybackRequested;
            }
        }

        private void ProjectionSectionControl_SalonPlayPauseChanged(object sender, PlayPauseEventArgs e)
        {
            if (_suppressSalonPlayPauseToggle)
            {
                return;
            }

            HandleSalonVideoPlayPause(e.IsPlaying);
        }

        private void ProjectionSectionControl_SalonVideoPositionChanged(object sender, VideoPositionEventArgs e)
        {
            if (_suppressSalonSliderChange)
            {
                return;
            }

            HandleSalonVideoSeekRequested(e.Position);
        }

        private void SalonVideoSlider_DragStarted(object sender, DragStartedEventArgs e)
        {
            _salonSliderIsDragging = true;
        }

        private void SalonVideoSlider_DragCompleted(object sender, DragCompletedEventArgs e)
        {
            _salonSliderIsDragging = false;
            if (_suppressSalonSliderChange)
            {
                return;
            }

            var slider = ProjectionSectionControl != null ? ProjectionSectionControl.SalonVideoSliderControl : null;
            if (slider != null)
            {
                HandleSalonVideoSeekRequested(slider.Value);
            }
        }

        private void HandleSalonVideoPlayPause(bool isPlaying)
        {
            if (_liveIsVideo)
            {
                if (_salonProjectionWindow == null)
                {
                    UpdatePlayPauseToggle(false);
                    return;
                }

                if (isPlaying)
                {
                    _salonProjectionWindow.PlayVideo();
                }
                else
                {
                    _salonProjectionWindow.PauseVideo();
                }

                _salonVideoIsPlaying = isPlaying;
                return;
            }

            if (_liveIsAudio && _audioPlayer != null)
            {
                if (isPlaying)
                {
                    _audioPlayer.Play();
                }
                else
                {
                    _audioPlayer.Pause();
                }

                _audioIsPlaying = isPlaying;
                return;
            }
            UpdatePlayPauseToggle(false);
        }

        private void HandleSalonVideoSeekRequested(double normalizedPosition)
        {
            if (double.IsNaN(normalizedPosition))
            {
                normalizedPosition = 0;
            }

            normalizedPosition = Math.Max(0, Math.Min(1, normalizedPosition));
            _salonVideoPosition = normalizedPosition;

            if (_liveIsVideo && _salonProjectionWindow != null)
            {
                _salonProjectionWindow.SeekVideo(normalizedPosition);
            }
            else if (_liveIsAudio && _audioPlayer != null && _audioDuration > TimeSpan.Zero)
            {
                TimeSpan target = TimeSpan.FromMilliseconds(_audioDuration.TotalMilliseconds * normalizedPosition);
                try
                {
                    _audioPlayer.Position = target;
                }
                catch
                {
                }
            }
        }

        private void VideoProgressDispatcher_Tick(object sender, EventArgs e)
        {
            if (SalonProjectionControl == null || !SalonProjectionControl.IsProjecting)
            {
                return;
            }

            if (_liveIsVideo && _salonProjectionWindow != null)
            {
                TimeSpan duration = _salonProjectionWindow.GetVideoDuration();
                if (duration <= TimeSpan.Zero)
                {
                    return;
                }

                TimeSpan position = _salonProjectionWindow.GetVideoPosition();
                double normalized = 0;
                if (duration.TotalMilliseconds > 0)
                {
                    normalized = Math.Max(0, Math.Min(1, position.TotalMilliseconds / duration.TotalMilliseconds));
                }

                _salonVideoPosition = normalized;
                UpdateVideoSlider(normalized);
                return;
            }

            if (_liveIsAudio && _audioPlayer != null && _audioDuration > TimeSpan.Zero)
            {
                TimeSpan position = _audioPlayer.Position;
                double normalized = Math.Max(0, Math.Min(1, position.TotalMilliseconds / _audioDuration.TotalMilliseconds));
                _salonVideoPosition = normalized;
                UpdateVideoSlider(normalized);
            }
        }

        private void StopSalonVideoPlayback()
        {
            if (_salonProjectionWindow != null)
            {
                _salonProjectionWindow.StopVideo();
            }

            _liveIsVideo = false;
            _currentLiveVideo = null;
            _salonVideoIsPlaying = false;
            _salonVideoPosition = 0;
            if (!_liveIsAudio)
            {
                SetVideoControlsEnabled(false);
            }
        }

        private void StopAudioPlayback()
        {
            if (_audioPlayer != null)
            {
                try
                {
                    _audioPlayer.Stop();
                    _audioPlayer.Close();
                }
                catch
                {
                }
            }

            _liveIsAudio = false;
            _currentLiveAudio = null;
            _audioIsPlaying = false;
            _audioDuration = TimeSpan.Zero;
            if (!_liveIsVideo)
            {
                UpdateVideoSlider(0);
                SetVideoControlsEnabled(false);
                UpdatePlayPauseToggle(false);
            }
        }

        private void UpdateVideoSlider(double normalizedValue)
        {
            Slider slider = ProjectionSectionControl != null ? ProjectionSectionControl.SalonVideoSliderControl : null;
            if (slider == null)
            {
                return;
            }

            if (_salonSliderIsDragging)
            {
                return;
            }

            _suppressSalonSliderChange = true;
            slider.Value = Math.Max(0, Math.Min(1, normalizedValue));
            _suppressSalonSliderChange = false;
        }

        private void UpdatePlayPauseToggle(bool isPlaying)
        {
            ToggleButton toggle = ProjectionSectionControl != null ? ProjectionSectionControl.SalonPlayPauseToggle : null;
            if (toggle == null)
            {
                return;
            }

            _suppressSalonPlayPauseToggle = true;
            toggle.IsChecked = isPlaying;
            _suppressSalonPlayPauseToggle = false;
        }

        private void SetVideoControlsEnabled(bool enabled)
        {
            if (ProjectionSectionControl == null)
            {
                return;
            }

            Slider slider = ProjectionSectionControl.SalonVideoSliderControl;
            if (slider != null)
            {
                slider.IsEnabled = enabled;
                if (!enabled)
                {
                    UpdateVideoSlider(0);
                }
                else
                {
                    UpdateVideoSlider(_salonVideoPosition);
                }
            }

            ToggleButton toggle = ProjectionSectionControl.SalonPlayPauseToggle;
            if (toggle != null)
            {
                toggle.IsEnabled = enabled;
                if (!enabled)
                {
                    UpdatePlayPauseToggle(false);
                }
                else
                {
                    UpdatePlayPauseToggle(_salonVideoIsPlaying);
                }
            }
        }

        private void SalonProjectionWindow_VideoPlaybackEnded(object sender, EventArgs e)
        {
            if (_currentLiveVideo != null && _currentLiveVideo.PlaybackMode == VideoPlaybackMode.Infinito && _salonProjectionWindow != null)
            {
                _salonProjectionWindow.SeekVideo(0);
                _salonProjectionWindow.PlayVideo();
                _salonVideoIsPlaying = true;
                _salonVideoPosition = 0;
                UpdatePlayPauseToggle(true);
                UpdateVideoSlider(0);
                return;
            }

            _salonVideoIsPlaying = false;
            UpdatePlayPauseToggle(false);
            UpdateVideoSlider(1);
        }

        private void AudioPlayer_MediaEnded(object sender, EventArgs e)
        {
            if (_currentLiveAudio != null && _currentLiveAudio.PlaybackMode == VideoPlaybackMode.Infinito)
            {
                string resolved = ResolveAudioPath(_currentLiveAudio.AudioPath);
                if (!IsNullOrWhiteSpace(resolved) && File.Exists(resolved))
                {
                    StartAudioPlayback(resolved);
                    return;
                }
            }

            StopAudioPlayback();
        }

        private void AudioPlayer_MediaOpened(object sender, EventArgs e)
        {
            if (_audioPlayer != null && _audioPlayer.NaturalDuration.HasTimeSpan)
            {
                _audioDuration = _audioPlayer.NaturalDuration.TimeSpan;
                if (_currentLiveAudio != null)
                {
                    int seconds = (int)Math.Round(_audioDuration.TotalSeconds);
                    if (seconds > 0)
                    {
                        _currentLiveAudio.DurationSeconds = seconds;
                    }
                }
            }
            else
            {
                _audioDuration = TimeSpan.Zero;
            }
        }

        private void InitializeData()
        {
            string baseDirectory = AppDomain.CurrentDomain.BaseDirectory;
            string csvPath = System.IO.Path.Combine(baseDirectory, "peshitta.csv");

            try
            {
                _bibleDataService = BibleDataService.LoadFromCsv(csvPath);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "No se pudo cargar la base de datos bï¿½blica. Verifique que el archivo peshitta.csv exista y tenga formato vï¿½lido.\n\nDetalle: " + ex.Message,
                    "Error al cargar datos",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);

                _bibleDataService = null;
                _currentVerses.Clear();
                SalonProjectionControl.ClearPreview();
                CloseSalonProjectionWindow();
                SetSalonProjecting(false);
                SourcesSectionControl.LoadChapterVerses(null);
                return;
            }

            ResetPreviewFlags();
            ResetLiveFlags();

            SearchSectionControl.Initialize(_bibleDataService.Chapters);
            SearchSectionControl.ChapterSelected += SearchSectionControl_ChapterSelected;
            SearchSectionControl.LyricSearchRequested += SearchSectionControl_LyricSearchRequested;

            SourcesSectionControl.ChapterVersePreviewRequested += SourcesSectionControl_ChapterVersePreviewRequested;
            SourcesSectionControl.ResourcePreviewRequested += SourcesSectionControl_ResourcePreviewRequested;
            SourcesSectionControl.AgendaEntryPreviewRequested += SourcesSectionControl_AgendaEntryPreviewRequested;
            SourcesSectionControl.ChapterVerseProjectionRequested += SourcesSectionControl_ChapterVerseProjectionRequested;
            SourcesSectionControl.ResourceProjectionRequested += SourcesSectionControl_ResourceProjectionRequested;
            SourcesSectionControl.AgendaEntryProjectionRequested += SourcesSectionControl_AgendaEntryProjectionRequested;
            SourcesSectionControl.CustomTextProjectionRequested += SourcesSectionControl_CustomTextProjectionRequested;
            SourcesSectionControl.CustomTextAddToAgendaRequested += SourcesSectionControl_CustomTextAddToAgendaRequested;
            SourcesSectionControl.TimerProjectionRequested += SourcesSectionControl_TimerProjectionRequested;
            SourcesSectionControl.TimerAddToAgendaRequested += SourcesSectionControl_TimerAddToAgendaRequested;
            SourcesSectionControl.LyricPreviewRequested += SourcesSectionControl_LyricPreviewRequested;
            SourcesSectionControl.LyricProjectionRequested += SourcesSectionControl_LyricProjectionRequested;
            SourcesSectionControl.LyricsUpdated += SourcesSectionControl_LyricsUpdated;

            if (SalonProjectionControl != null)
            {
                SalonProjectionControl.PreviousRequested += ProjectionSection_PreviousRequested;
                SalonProjectionControl.ProjectToggleRequested += ProjectionSection_ProjectToggleRequested;
                SalonProjectionControl.NextRequested += ProjectionSection_NextRequested;
            }

            if (PulpitoProjectionControl != null)
            {
                PulpitoProjectionControl.ShowNavigationButtons = false;
                PulpitoProjectionControl.ShowProjectButton = false;
                PulpitoProjectionControl.ProjectToggleRequested += PulpitoProjectionControl_ProjectToggleRequested;
            }

            SourcesSectionControl.LoadChapterVerses(null);

            if (SourcesSectionControl != null)
            {
                SearchSectionControl.UpdateLyrics(SourcesSectionControl.GetLyricLibraryEntriesSnapshot());
            }
        }

        private void ResetPreviewFlags()
        {
            _previewIsCustomText = false;
            _currentPreviewCustomText = new CustomTextPayload();
            _previewIsTimer = false;
            _currentPreviewTimer = new TimerPayload();
            _previewIsTimer = false;
            _currentPreviewTimer = new TimerPayload();
            _previewIsImage = false;
            _currentPreviewImage = null;
            _previewIsVideo = false;
            _currentPreviewVideo = null;
            _currentImages = new List<ImageItem>();
            _currentImageIndex = -1;
            _previewIsAgenda = false;
            _currentAgendaIndex = -1;
            _previewIsLyric = false;
            _currentPreviewLyric = null;
            _currentLyricIndex = -1;
            _currentLyrics = new List<LyricItem>();
            _navigationContext = NavigationContext.None;
        }

        private void ResetLiveFlags()
        {
            _liveIsCustomText = false;
            _currentLiveCustomText = new CustomTextPayload();
            _liveIsTimer = false;
            _currentLiveTimer = new TimerPayload();
            _liveIsImage = false;
            _currentLiveImage = null;
            _liveIsVideo = false;
            _currentLiveVideo = null;
            StopAudioPlayback();
            _liveIsAgenda = false;
            _currentLiveAgendaIndex = -1;
            _liveIsLyric = false;
            _currentLiveLyric = null;
            _currentImages = new List<ImageItem>();
            _currentImageIndex = -1;
            _currentLyrics = new List<LyricItem>();
            _currentLyricIndex = -1;
            SetVideoControlsEnabled(false);
            UpdateVideoSlider(0);
            UpdatePlayPauseToggle(false);
            _salonVideoIsPlaying = false;
            _salonVideoPosition = 0;
            _navigationContext = NavigationContext.None;
        }

        private void SearchSectionControl_ChapterSelected(object sender, ChapterSelectedEventArgs e)
        {
            if (e == null || e.Chapter == null)
            {
                return;
            }

            IList<ChapterVerse> versesToDisplay = e.Chapter.Verses;

            if (e.StartVerseNumber.HasValue)
            {
                int start = e.StartVerseNumber.Value;
                int end = e.EndVerseNumber.HasValue ? e.EndVerseNumber.Value : start;

                var filtered = e.Chapter.Verses
                    .Where(v => v.VerseNumber >= start && v.VerseNumber <= end)
                    .OrderBy(v => v.VerseNumber)
                    .ToList();

                if (filtered.Count > 0)
                {
                    versesToDisplay = filtered;
                }
            }

            _currentVerses = versesToDisplay != null ? new List<ChapterVerse>(versesToDisplay) : new List<ChapterVerse>();
            _currentPreviewIndex = -1;
            _currentPreviewVerse = null;
            ResetPreviewFlags();
            ResetLiveFlags();

            SourcesSectionControl.LoadChapterVerses(versesToDisplay);
        }

        private void SourcesSectionControl_ChapterVersePreviewRequested(object sender, ChapterVerseEventArgs e)
        {
            if (e == null || e.Verse == null)
            {
                if (_currentLiveVerse != null || _liveIsCustomText || _liveIsImage || _liveIsAgenda)
                {
                    StopProjection();
                }

                _currentPreviewVerse = null;
                _currentPreviewIndex = -1;
                ResetPreviewFlags();
                SalonProjectionControl.ClearPreview();
                return;
            }

            int index = e.Index;
            if ((index < 0 || index >= _currentVerses.Count) && _currentVerses.Count > 0)
            {
                index = _currentVerses.IndexOf(e.Verse);
            }

            if (index >= 0 && index < _currentVerses.Count)
            {
                _currentPreviewIndex = index;
                _currentPreviewVerse = _currentVerses[index];
            }
            else
            {
                _currentPreviewVerse = e.Verse;
            }

            _previewIsCustomText = false;
            _previewIsTimer = false;
            _currentPreviewTimer = new TimerPayload();
            _currentPreviewCustomText = new CustomTextPayload();
            _previewIsImage = false;
            _currentPreviewImage = null;
            _previewIsVideo = false;
            _currentPreviewVideo = null;
            _previewIsAgenda = false;
            _currentAgendaIndex = -1;
            _navigationContext = NavigationContext.Chapter;
            SalonProjectionControl.SetPreviewVerse(_currentPreviewVerse);
            UpdatePulpitoPreviewFromCurrent();

            if (SalonProjectionControl.IsProjecting && _currentLiveVerse != null && _currentPreviewVerse != null)
            {
                if (ReferenceEquals(_currentLiveVerse, _currentPreviewVerse) ||
                    VersesReferToSameLocation(_currentLiveVerse, _currentPreviewVerse))
                {
                    ApplyChapterStyleToProjection(_currentLiveVerse);
                }
            }
        }

        private void SourcesSectionControl_ResourcePreviewRequested(object sender, ImagePreviewEventArgs e)
        {
            if (e == null || e.Image == null || string.IsNullOrEmpty(e.Image.ImagePath))
            {
                return;
            }

            if (!File.Exists(e.Image.ImagePath))
            {
                MessageBox.Show("La imagen seleccionada no existe o no es accesible.", "Imágenes", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            IList<ImageItem> imagesSnapshot = SourcesSectionControl != null
                ? SourcesSectionControl.GetResourcesSnapshot()
                : null;
            int resolvedIndex = -1;
            if (imagesSnapshot != null)
            {
                resolvedIndex = imagesSnapshot.IndexOf(e.Image);
            }

            ResetPreviewFlags();

            _currentImages = imagesSnapshot != null ? new List<ImageItem>(imagesSnapshot) : new List<ImageItem>();
            _currentImageIndex = resolvedIndex;
            _previewIsImage = true;
            _previewIsAgenda = false;
            _currentPreviewImage = e.Image;
            _currentPreviewCustomText = new CustomTextPayload();
            _currentPreviewTimer = new TimerPayload();
            _currentPreviewVerse = null;
            _currentPreviewIndex = -1;
            _previewIsCustomText = false;
            _previewIsTimer = false;
            _previewIsLyric = false;
            _currentPreviewLyric = null;
            _currentLyricIndex = -1;
            _navigationContext = NavigationContext.Image;

            if (resolvedIndex >= 0)
            {
                SourcesSectionControl.SetSelectedResourceIndex(resolvedIndex);
            }

            SalonProjectionControl.SetPreviewImage(e.Image.ImagePath);
            UpdatePulpitoPreviewFromCurrent();
        }

        private void SourcesSectionControl_AgendaEntryPreviewRequested(object sender, AgendaEntryEventArgs e)
        {
            ShowAgendaEntryPreview(e);
        }

        private void SourcesSectionControl_LyricPreviewRequested(object sender, LyricEventArgs e)
        {
            PreviewLyric(e != null ? e.Lyric : null, e != null ? e.Index : -1);
        }

        private void SourcesSectionControl_LyricProjectionRequested(object sender, LyricEventArgs e)
        {
            if (e == null || e.Lyric == null || e.Lyric.IsBackground)
            {
                return;
            }

            PreviewLyric(e.Lyric, e.Index);
            ProjectCurrentPreview();
        }

        private void SearchSectionControl_LyricSearchRequested(object sender, LyricEventArgs e)
        {
            if (SourcesSectionControl == null || e == null)
            {
                return;
            }

            if (e.LibraryEntry != null)
            {
                SourcesSectionControl.ApplyLyricLibraryEntry(e.LibraryEntry);
                return;
            }

            int index = e.Index;
            if (index < 0)
            {
                IList<LyricItem> snapshot = SourcesSectionControl.GetLyricsSnapshot();
                if (snapshot != null && e.Lyric != null)
                {
                    index = snapshot.IndexOf(e.Lyric);
                }
            }

            if (index >= 0)
            {
                SourcesSectionControl.SetSelectedLyricIndex(index);
            }
        }

        private void SourcesSectionControl_LyricsUpdated(object sender, EventArgs e)
        {
            if (SearchSectionControl == null || SourcesSectionControl == null)
            {
                return;
            }

            SearchSectionControl.UpdateLyrics(SourcesSectionControl.GetLyricLibraryEntriesSnapshot());
        }

        private void SourcesSectionControl_ChapterVerseProjectionRequested(object sender, ChapterVerseEventArgs e)
        {
            if (e == null || e.Verse == null)
            {
                return;
            }

            SourcesSectionControl_ChapterVersePreviewRequested(sender, e);
            if (e.Index >= 0)
            {
                SourcesSectionControl.SetSelectedVerseIndex(e.Index);
            }
            ProjectCurrentPreview();
        }

        private void SourcesSectionControl_ResourceProjectionRequested(object sender, ImagePreviewEventArgs e)
        {
            if (e == null || e.Image == null)
            {
                return;
            }

            SourcesSectionControl_ResourcePreviewRequested(sender, e);
            if (!_previewIsImage || _currentPreviewImage == null)
            {
                return;
            }
            ProjectCurrentPreview();
        }

        private void SourcesSectionControl_AgendaEntryProjectionRequested(object sender, AgendaEntryEventArgs e)
        {
            if (e == null || e.Entry == null)
            {
                return;
            }

            if (e.Index >= 0)
            {
                SourcesSectionControl.SetSelectedAgendaIndex(e.Index);
            }

            ShowAgendaEntryPreview(e);
            ProjectCurrentPreview();
        }

        private void SourcesSectionControl_AudioPlaybackRequested(object sender, AgendaEntryEventArgs e)
        {
            if (e == null || e.Entry == null)
            {
                return;
            }

            AudioItem audio = e.Entry.Content as AudioItem;
            if (audio == null)
            {
                return;
            }

            HandleAudioPlaybackRequest(audio, true);
        }

        private bool HandleAudioPlaybackRequest(AudioItem audio, bool allowToggle)
        {
            if (audio == null)
            {
                return false;
            }

            Log(allowToggle ? "Audio playback requested." : "Audio playback requested (Agenda projection).");

            if (_liveIsVideo)
            {
                MessageBox.Show("No se puede reproducir audio mientras un video está en reproducción.", "Audio", MessageBoxButton.OK, MessageBoxImage.Information);
                return false;
            }

            string resolvedPath = ResolveAudioPath(audio.AudioPath);
            if (IsNullOrWhiteSpace(resolvedPath) || !File.Exists(resolvedPath))
            {
                MessageBox.Show("El audio seleccionado no existe o no es accesible.", "Audio", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            if (_liveIsAudio && _currentLiveAudio != null)
            {
                string currentPath = ResolveAudioPath(_currentLiveAudio.AudioPath);
                if (!string.IsNullOrEmpty(currentPath) &&
                    string.Equals(currentPath, resolvedPath, StringComparison.OrdinalIgnoreCase))
                {
                    if (allowToggle)
                    {
                        if (_audioIsPlaying)
                        {
                            _audioPlayer.Pause();
                            _audioIsPlaying = false;
                            UpdatePlayPauseToggle(false);
                            Log("Audio playback paused (same audio).");
                        }
                        else
                        {
                            _audioPlayer.Play();
                            _audioIsPlaying = true;
                            UpdatePlayPauseToggle(true);
                            Log("Audio playback resumed (same audio).");
                        }
                    }
                    return true;
                }

                MessageBox.Show("Ya hay un audio reproduciéndose. Deténgalo antes de iniciar otro.", "Audio", MessageBoxButton.OK, MessageBoxImage.Information);
                return false;
            }

            StopAudioPlayback();

            try
            {
                _currentLiveAudio = audio;
                _audioDuration = audio.DurationSeconds > 0 ? TimeSpan.FromSeconds(audio.DurationSeconds) : TimeSpan.Zero;
                StartAudioPlayback(resolvedPath);
            }
            catch (Exception ex)
            {
                StopAudioPlayback();
                Log("Audio playback failed: " + ex);
                MessageBox.Show("No se pudo reproducir el audio.\n\nDetalle: " + ex.Message, "Audio", MessageBoxButton.OK, MessageBoxImage.Error);
                return false;
            }

            _liveIsAudio = true;
            SetVideoControlsEnabled(true);
            UpdatePlayPauseToggle(true);
            UpdateVideoSlider(0);
            return true;
        }

        private void ShowAgendaEntryPreview(AgendaEntryEventArgs e)
        {
            if (e == null || e.Entry == null)
            {
                ResetPreviewFlags();
                SalonProjectionControl.ClearPreview();
                return;
            }

            ResetPreviewFlags();
            _previewIsAgenda = true;
            _currentAgendaIndex = e.Index;
            _navigationContext = NavigationContext.Agenda;

            AgendaEntry entry = e.Entry;
            switch (entry.AgendaEntryType)
            {
                case AgendaItemType.ChapterVerse:
                    var verse = entry.Content as ChapterVerse;
                    if (verse != null)
                    {
                        IList<ChapterVerse> chapterSnapshot = SourcesSectionControl != null
                            ? SourcesSectionControl.GetChapterVersesSnapshot()
                            : null;
                        if (chapterSnapshot != null && chapterSnapshot.Count > 0)
                        {
                            _currentVerses = new List<ChapterVerse>(chapterSnapshot);
                        }

                        _currentPreviewVerse = verse;
                        _currentPreviewIndex = _currentVerses != null ? _currentVerses.IndexOf(verse) : -1;
                        _previewIsCustomText = false;
                        _currentPreviewCustomText = new CustomTextPayload();
                        _currentPreviewTimer = new TimerPayload();
                        _previewIsTimer = false;
                        _previewIsImage = false;
                        _currentPreviewImage = null;
                        _previewIsVideo = false;
                        _currentPreviewVideo = null;

                        if (_currentPreviewIndex >= 0)
                        {
                            SourcesSectionControl.SetSelectedVerseIndex(_currentPreviewIndex);
                        }

                        SalonProjectionControl.SetPreviewVerse(verse);
                        UpdatePulpitoPreviewFromCurrent();
                    }
                    else
                    {
                        SalonProjectionControl.ClearPreview();
                    }
                    break;

                case AgendaItemType.Image:
                    var image = entry.Content as ImageItem;
                    if (image != null && !string.IsNullOrEmpty(image.ImagePath) && File.Exists(image.ImagePath))
                    {
                        _previewIsImage = true;
                        _currentPreviewImage = image;
                        SalonProjectionControl.SetPreviewImage(image.ImagePath);
                        UpdatePulpitoPreviewFromCurrent();
                    }
                    else
                    {
                        SalonProjectionControl.ClearPreview();
                    }
                    break;

                case AgendaItemType.CustomText:
                    var payload = entry.Content as CustomTextPayload;
                    _previewIsCustomText = true;
                    _currentPreviewCustomText = payload != null ? payload.Clone() : new CustomTextPayload();
                    SalonProjectionControl.SetPreviewCustomText(_currentPreviewCustomText);
                    UpdatePulpitoPreviewFromCurrent();
                    break;

                case AgendaItemType.Timer:
                    var timerPayload = entry.Content as TimerPayload;
                    _previewIsTimer = true;
                    _currentPreviewTimer = timerPayload != null ? timerPayload.Clone() : new TimerPayload();
                    TimeSpan remaining = GetTimerRemainingForPayload(_currentPreviewTimer);
                    SalonProjectionControl.SetPreviewTimer(_currentPreviewTimer, FormatTimerDisplay(remaining));
                    UpdatePulpitoPreviewFromCurrent();
                    break;

                case AgendaItemType.Video:
                    var videoItem = entry.Content as VideoItem;
                    _previewIsVideo = true;
                    _currentPreviewVideo = videoItem;
                    if (videoItem != null)
                    {
                        SalonProjectionControl.SetPreviewVideo(videoItem);
                        UpdatePulpitoPreviewFromCurrent();
                    }
                    else
                    {
                        SalonProjectionControl.ClearPreview();
                    }
                    break;

                case AgendaItemType.Audio:
                    var audioItem = entry.Content as AudioItem;
                    if (audioItem != null)
                    {
                        _previewIsCustomText = true;
                        _currentPreviewCustomText = CreateAudioCustomTextPayload(audioItem);
                        SalonProjectionControl.SetPreviewCustomText(_currentPreviewCustomText);
                        UpdatePulpitoPreviewFromCurrent();
                    }
                    else
                    {
                        SalonProjectionControl.ClearPreview();
                    }
                    break;

                case AgendaItemType.Lyric:
                    var lyric = entry.Content as LyricItem;
                    int lyricIndex = -1;
                    if (lyric == null)
                    {
                        var reference = entry.Content as LyricAgendaReference;
                        if (reference != null)
                        {
                            lyric = ResolveLyricReference(reference, out lyricIndex);
                            if (lyricIndex >= 0 && SourcesSectionControl != null)
                            {
                                SourcesSectionControl.SetSelectedLyricIndex(lyricIndex);
                            }
                        }
                    }
                    if (lyric != null && !lyric.IsBackground)
                    {
                        PreviewLyric(lyric, lyricIndex);
                    }
                    else
                    {
                        SalonProjectionControl.ClearPreview();
                    }
                    break;

                default:
                    ResetPreviewFlags();
                    SalonProjectionControl.ClearPreview();
                    break;
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            CloseSalonProjectionWindow();
            ClosePulpitoProjectionWindow();
            base.OnClosed(e);
        }

        private void ProjectionSection_PreviousRequested(object sender, EventArgs e)
        {
            NavigateRelative(-1);
        }

        private void ProjectionSection_ProjectToggleRequested(object sender, EventArgs e)
        {
            if (SalonProjectionControl.IsProjecting)
            {
                StopProjection();
            }
            else
            {
                ProjectCurrentPreview();
            }
        }

        private void ProjectionSection_NextRequested(object sender, EventArgs e)
        {
            NavigateRelative(1);
        }

        private void PulpitoProjectionControl_ProjectToggleRequested(object sender, EventArgs e)
        {
            if (!_isPulpitoIndependent)
            {
                return;
            }

            TogglePulpitoProjection();
        }

        private void SourcesSectionControl_CustomTextProjectionRequested(object sender, CustomTextEventArgs e)
        {
            if (e == null)
            {
                return;
            }

            CustomTextPayload payload = e.Payload != null ? e.Payload.Clone() : new CustomTextPayload();
            payload.Header = (payload.Header ?? string.Empty).Trim();
            payload.Body = (payload.Body ?? string.Empty).Trim();

            if (payload.Body.Length == 0)
            {
                MessageBox.Show("Ingrese el texto a proyectar.", "Proyecciï¿½n", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            ResetPreviewFlags();
            _previewIsCustomText = true;
            _currentPreviewCustomText = payload;
            SalonProjectionControl.SetPreviewCustomText(_currentPreviewCustomText);
            UpdatePulpitoPreviewFromCurrent();
            UpdatePulpitoPreviewFromCurrent();
        }

        private void SourcesSectionControl_TimerProjectionRequested(object sender, TimerEventArgs e)
        {
            if (e == null)
            {
                return;
            }

            TimerPayload payload = e.Payload != null ? e.Payload.Clone() : new TimerPayload();
            payload.EventHeader = (payload.EventHeader ?? string.Empty).Trim();
            payload.EventDurationMinutes = Math.Max(0, payload.EventDurationMinutes);
            if (payload.EventDurationMinutes <= 0)
            {
                MessageBox.Show("Ingrese la duración del evento en minutos.", "Temporizador", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            ResetPreviewFlags();
            _previewIsTimer = true;
            _currentPreviewTimer = payload;
            TimeSpan remaining = GetTimerRemainingForPayload(payload);
            SalonProjectionControl.SetPreviewTimer(_currentPreviewTimer, FormatTimerDisplay(remaining));
            UpdatePulpitoPreviewFromCurrent();
            UpdatePulpitoPreviewFromCurrent();
        }

        private void SourcesSectionControl_CustomTextAddToAgendaRequested(object sender, CustomTextEventArgs e)
        {
            if (e == null)
            {
                return;
            }

            AgendaEntry entry = SourcesSectionControl.AddCustomTextAgenda(e.Payload != null ? e.Payload.Clone() : new CustomTextPayload());
            if (entry != null)
            {
                IList<AgendaEntry> snapshot = SourcesSectionControl.GetAgendaEntriesSnapshot();
                int index = snapshot.IndexOf(entry);
                if (index >= 0)
                {
                    SourcesSectionControl.SetSelectedAgendaIndex(index);
                }
            }
        }

        private void SourcesSectionControl_TimerAddToAgendaRequested(object sender, TimerEventArgs e)
        {
            if (e == null)
            {
                return;
            }

            TimerPayload payload = e.Payload != null ? e.Payload.Clone() : new TimerPayload();
            payload.EventHeader = (payload.EventHeader ?? string.Empty).Trim();
            payload.EventDurationMinutes = Math.Max(0, payload.EventDurationMinutes);
            if (payload.EventDurationMinutes <= 0)
            {
                MessageBox.Show("Ingrese la duración del evento en minutos.", "Temporizador", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            AgendaEntry entry = SourcesSectionControl.AddTimerAgenda(payload);
            if (entry != null)
            {
                IList<AgendaEntry> snapshot = SourcesSectionControl.GetAgendaEntriesSnapshot();
                int index = snapshot.IndexOf(entry);
                if (index >= 0)
                {
                    SourcesSectionControl.SetSelectedAgendaIndex(index);
                }
            }
        }

        private void StopProjection()
        {
            StopSalonVideoPlayback();
            StopAudioPlayback();
            CloseSalonProjectionWindow();
        }

        private void StopPulpitoProjection()
        {
            ClosePulpitoProjectionWindow();
            _pulpitoIsProjecting = false;
            SetPulpitoProjecting(false);
        }

        private void TogglePulpitoProjection()
        {
            if (!_isPulpitoIndependent)
            {
                return;
            }

            if (_pulpitoIsProjecting)
            {
                StopPulpitoProjection();
                return;
            }

            if (!EnsurePulpitoProjectionWindowReady())
            {
                SetPulpitoProjecting(false);
                return;
            }

            _pulpitoIsProjecting = true;
            SetPulpitoProjecting(true);
            ApplyCurrentPulpitoPreviewToProjectionWindow();
        }

        private void MainWindow_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (!SalonProjectionControl.IsProjecting)
            {
                return;
            }

            if (e.Key == Key.Left)
            {
                NavigateRelative(-1);
                e.Handled = true;
            }
            else if (e.Key == Key.Right)
            {
                NavigateRelative(1);
                e.Handled = true;
            }
        }

        private void PreviewLyric(LyricItem lyric, int index)
        {
            if (lyric == null || lyric.IsBackground)
            {
                HandleLyricPreviewCleared();
                return;
            }

            IList<LyricItem> lyricsSnapshot = SourcesSectionControl != null
                ? SourcesSectionControl.GetLyricsSnapshot()
                : null;

            List<LyricItem> snapshot = lyricsSnapshot != null
                ? new List<LyricItem>(lyricsSnapshot)
                : new List<LyricItem>();

            int resolvedIndex = ResolveLyricIndex(lyric, index, snapshot);

            ResetPreviewFlags();

            _currentLyrics = snapshot;
            _currentLyricIndex = resolvedIndex;
            if (_currentLyricIndex >= 0 && _currentLyricIndex < _currentLyrics.Count)
            {
                _currentPreviewLyric = _currentLyrics[_currentLyricIndex];
            }
            else
            {
                _currentPreviewLyric = lyric;
            }

            _currentPreviewVerse = null;
            _currentPreviewIndex = -1;

            _previewIsLyric = true;
            _previewIsCustomText = true;
            string body = _currentPreviewLyric != null ? (_currentPreviewLyric.Text ?? string.Empty) : string.Empty;
            _currentPreviewCustomText = new CustomTextPayload
            {
                Header = string.Empty,
                Body = body,
                TextColor = _currentPreviewLyric != null ? _currentPreviewLyric.TextColor : CustomTextPayload.DefaultTextColor,
                BackgroundColor = _currentPreviewLyric != null ? _currentPreviewLyric.BackgroundColor : CustomTextPayload.DefaultBackgroundColor,
                BackgroundImagePath = _currentPreviewLyric != null ? _currentPreviewLyric.BackgroundImagePath ?? string.Empty : string.Empty,
                BackgroundSource = _currentPreviewLyric != null
                    ? (string.IsNullOrEmpty(_currentPreviewLyric.BackgroundImagePath)
                        ? (_currentPreviewLyric.BackgroundSource ?? string.Empty)
                        : _currentPreviewLyric.BackgroundImagePath)
                    : ColorToString(CustomTextPayload.DefaultBackgroundColor)
            };
            _previewIsImage = false;
            _currentPreviewImage = null;
            _previewIsAgenda = false;
            _currentAgendaIndex = -1;
            _navigationContext = NavigationContext.Lyric;

            SalonProjectionControl.SetPreviewCustomText(_currentPreviewCustomText);
            ApplyLyricStyleToPreview(_currentPreviewLyric);

            if (SalonProjectionControl.IsProjecting && _liveIsLyric && _currentLiveLyric != null && _currentPreviewLyric != null)
            {
                if (LyricsReferToSameContent(_currentLiveLyric, _currentPreviewLyric))
                {
                    ApplyLyricStyleToProjection(_currentPreviewLyric);
                }
            }
        }

        private void ApplyLyricStyleToPreview(LyricItem lyric)
        {
            if (lyric == null)
            {
                SalonProjectionControl.ApplyLyricPreviewStyle(Colors.White, Color.FromRgb(30, 30, 30), null);
                return;
            }

            Color textColor = EnsureLyricTextColor(lyric);
            Color backgroundColor = EnsureLyricBackgroundColor(lyric);
            string backgroundImagePath = ResolveLyricBackgroundImagePath(lyric);
            SalonProjectionControl.ApplyLyricPreviewStyle(textColor, backgroundColor, backgroundImagePath);
        }

        private void UpdatePulpitoPreviewFromCurrent()
        {
            if (PulpitoProjectionControl == null)
            {
                return;
            }

            if (!_isPulpitoIndependent)
            {
                if (TrySetPulpitoPreviewFromLiveContent())
                {
                    return;
                }
            }

            SetPulpitoPreviewFromSelection();
        }

        private bool TrySetPulpitoPreviewFromLiveContent()
        {
            if (_liveIsTimer && _currentLiveTimer != null)
            {
                TimeSpan remaining = GetTimerRemainingForPayload(_currentLiveTimer);
                SetPulpitoTimerPreview(_currentLiveTimer, remaining, true);
                return true;
            }

            if (_liveIsCustomText && _currentLiveCustomText != null)
            {
                PulpitoProjectionControl.SetPreviewCustomText(_currentLiveCustomText);
                return true;
            }

            if (_liveIsImage && _currentLiveImage != null && !string.IsNullOrEmpty(_currentLiveImage.ImagePath))
            {
                PulpitoProjectionControl.SetPreviewImage(_currentLiveImage.ImagePath);
                return true;
            }

            if (_liveIsVideo && _currentLiveVideo != null)
            {
                PulpitoProjectionControl.SetPreviewVideo(_currentLiveVideo);
                return true;
            }

            if (_currentLiveVerse != null)
            {
                PulpitoProjectionControl.SetPreviewVerse(_currentLiveVerse);
                return true;
            }

            if (_liveIsLyric && _currentLiveLyric != null && _currentLiveCustomText != null)
            {
                PulpitoProjectionControl.SetPreviewCustomText(_currentLiveCustomText);
                return true;
            }

            return false;
        }

        private void SetPulpitoPreviewFromSelection()
        {
            if (_previewIsTimer && _currentPreviewTimer != null)
            {
                TimeSpan previewDuration = TimeSpan.FromMinutes(Math.Max(0, _currentPreviewTimer.EventDurationMinutes));
                SetPulpitoTimerPreview(_currentPreviewTimer, previewDuration, false);
                ApplyCurrentPulpitoPreviewToProjectionWindow();
                return;
            }

            if (_previewIsCustomText && _currentPreviewCustomText != null)
            {
                PulpitoProjectionControl.SetPreviewCustomText(_currentPreviewCustomText);
                ApplyCurrentPulpitoPreviewToProjectionWindow();
                return;
            }

            if (_previewIsVideo && _currentPreviewVideo != null)
            {
                PulpitoProjectionControl.SetPreviewVideo(_currentPreviewVideo);
                ApplyCurrentPulpitoPreviewToProjectionWindow();
                return;
            }

            if (_previewIsImage && _currentPreviewImage != null && !string.IsNullOrEmpty(_currentPreviewImage.ImagePath))
            {
                PulpitoProjectionControl.SetPreviewImage(_currentPreviewImage.ImagePath);
                ApplyCurrentPulpitoPreviewToProjectionWindow();
                return;
            }

            if (_currentPreviewVerse != null)
            {
                PulpitoProjectionControl.SetPreviewVerse(_currentPreviewVerse);
                ApplyCurrentPulpitoPreviewToProjectionWindow();
                return;
            }

            PulpitoProjectionControl.ClearPreview();
            ApplyCurrentPulpitoPreviewToProjectionWindow();
        }

        private void SetPulpitoTimerPreview(TimerPayload payload, TimeSpan remaining, bool overrideTextColor)
        {
            string display = FormatTimerDisplay(remaining);
            PulpitoProjectionControl.SetPreviewTimer(payload, display);
            if (overrideTextColor)
            {
                Color timerColor = remaining <= TimeSpan.FromMinutes(1)
                    ? Colors.Red
                    : EnsureColor(payload != null ? payload.TextColor : TimerPayload.DefaultTextColor, TimerPayload.DefaultTextColor);
                PulpitoProjectionControl.ApplyTimerPreviewStyle(timerColor);
            }
        }

        private void ApplyCurrentPulpitoPreviewToProjectionWindow()
        {
            if (!_pulpitoIsProjecting || _pulpitoProjectionWindow == null)
            {
                return;
            }

            string previewVideoPath = null;
            bool previewIsVideo = false;
            if (_previewIsVideo && _currentPreviewVideo != null && !string.IsNullOrEmpty(_currentPreviewVideo.VideoPath))
            {
                previewVideoPath = ResolveVideoPath(_currentPreviewVideo.VideoPath);
                previewIsVideo = !IsNullOrWhiteSpace(previewVideoPath) && File.Exists(previewVideoPath);
            }

            if (!previewIsVideo)
            {
                _pulpitoProjectionWindow.StopVideo();
            }

            if (_previewIsTimer && _currentPreviewTimer != null)
            {
                TimeSpan remaining = GetTimerRemainingForPayload(_currentPreviewTimer);
                string display = FormatTimerDisplay(remaining);
                _pulpitoProjectionWindow.SetCustomText(_currentPreviewTimer.EventHeader ?? string.Empty, display);
                _pulpitoProjectionWindow.ApplyHeaderStyle(Colors.Black, Colors.White);
                _pulpitoProjectionWindow.ApplyContentStyle(
                    EnsureColor(_currentPreviewTimer.BackgroundColor, TimerPayload.DefaultBackgroundColor),
                    EnsureColor(_currentPreviewTimer.TextColor, TimerPayload.DefaultTextColor),
                    NormalizeTimerBackgroundPath(_currentPreviewTimer.BackgroundImagePath));
                _pulpitoProjectionWindow.UseTimerTextStyle();
                return;
            }

            if (_previewIsLyric && _currentPreviewLyric != null)
            {
                ApplyCustomTextToWindow(_pulpitoProjectionWindow, _currentPreviewCustomText);
                ApplyLyricStyleToWindow(_pulpitoProjectionWindow, _currentPreviewLyric);
                return;
            }

            if (_previewIsCustomText && _currentPreviewCustomText != null)
            {
                ApplyCustomTextToWindow(_pulpitoProjectionWindow, _currentPreviewCustomText);
                return;
            }

            if (previewIsVideo)
            {
                _pulpitoProjectionWindow.SetVideo(previewVideoPath, false);
                return;
            }

            if (_previewIsImage && _currentPreviewImage != null && !string.IsNullOrEmpty(_currentPreviewImage.ImagePath) && File.Exists(_currentPreviewImage.ImagePath))
            {
                _pulpitoProjectionWindow.SetImage(_currentPreviewImage.ImagePath);
                return;
            }

            if (_currentPreviewVerse != null)
            {
                _pulpitoProjectionWindow.SetVerse(_currentPreviewVerse);
                ApplyChapterStyleToWindow(_pulpitoProjectionWindow, _currentPreviewVerse);
                return;
            }

            _pulpitoProjectionWindow.SetCustomText(string.Empty, string.Empty);
            _pulpitoProjectionWindow.ApplyHeaderStyle(Colors.Black, Colors.White);
            _pulpitoProjectionWindow.ApplyContentStyle(Color.FromRgb(30, 30, 30), Colors.White, null);
        }

        private void ApplyLyricStyleToProjection(LyricItem lyric)
        {
            ApplyLyricStyleToWindow(_salonProjectionWindow, lyric);
        }

        private void ApplyChapterStyleToProjection(ChapterVerse verse)
        {
            ApplyChapterStyleToWindow(_salonProjectionWindow, verse);
        }

        private void ApplyChapterStyleToWindow(ProjectionWindow window, ChapterVerse verse)
        {
            if (window == null)
            {
                return;
            }

            Color textColor = EnsureChapterVerseTextColor(verse);
            Color backgroundColor = EnsureChapterVerseBackgroundColor(verse);
            string backgroundImagePath = ResolveChapterBackgroundImagePath(verse);
            window.ApplyHeaderStyle(Colors.Black, textColor);
            window.ApplyLyricStyle(textColor, backgroundColor, backgroundImagePath);
        }

        private void ApplyLyricStyleToWindow(ProjectionWindow window, LyricItem lyric)
        {
            if (window == null || lyric == null)
            {
                return;
            }

            Color textColor = EnsureLyricTextColor(lyric);
            Color backgroundColor = EnsureLyricBackgroundColor(lyric);
            string backgroundImagePath = ResolveLyricBackgroundImagePath(lyric);
            window.ApplyLyricStyle(textColor, backgroundColor, backgroundImagePath);
        }

        private void ApplyCustomTextToWindow(ProjectionWindow window, CustomTextPayload payload)
        {
            if (window == null || payload == null)
            {
                return;
            }

            CustomTextPayload normalized = NormalizeCustomTextPayload(payload);
            window.SetCustomText(normalized.Header ?? string.Empty, normalized.Body ?? string.Empty);
            window.ApplyHeaderStyle(Colors.Black, Colors.White);
            window.ApplyContentStyle(
                EnsureColor(normalized.BackgroundColor, CustomTextPayload.DefaultBackgroundColor),
                EnsureColor(normalized.TextColor, CustomTextPayload.DefaultTextColor),
                normalized.BackgroundImagePath);
            window.UseDefaultTextStyle();
        }

        private static Color EnsureChapterVerseTextColor(ChapterVerse verse)
        {
            if (verse == null)
            {
                return DefaultChapterTextColor;
            }

            Color color = verse.TextColor;
            return IsColorInitialized(color) ? color : DefaultChapterTextColor;
        }

        private static Color EnsureChapterVerseBackgroundColor(ChapterVerse verse)
        {
            if (verse == null)
            {
                return DefaultChapterBackgroundColor;
            }

            Color color = verse.BackgroundColor;
            return IsColorInitialized(color) ? color : DefaultChapterBackgroundColor;
        }

        private static string ResolveChapterBackgroundImagePath(ChapterVerse verse)
        {
            if (verse == null)
            {
                return null;
            }

            string imagePath = verse.BackgroundImagePath;
            if (!string.IsNullOrEmpty(imagePath) && File.Exists(imagePath))
            {
                return imagePath;
            }

            string backgroundSource = verse.BackgroundSource;
            if (!string.IsNullOrEmpty(backgroundSource))
            {
                string trimmed = backgroundSource.Trim();
                if (!trimmed.StartsWith("#", StringComparison.Ordinal) && File.Exists(trimmed))
                {
                    return trimmed;
                }
            }

            return null;
        }

        private static Color EnsureLyricTextColor(LyricItem lyric)
        {
            if (lyric == null)
            {
                return Colors.White;
            }

            Color color = lyric.TextColor;
            return IsColorInitialized(color) ? color : Colors.White;
        }

        private static Color EnsureLyricBackgroundColor(LyricItem lyric)
        {
            if (lyric == null)
            {
                return Color.FromRgb(30, 30, 30);
            }

            Color color = lyric.BackgroundColor;
            return IsColorInitialized(color) ? color : Color.FromRgb(30, 30, 30);
        }

        private static string ResolveLyricBackgroundImagePath(LyricItem lyric)
        {
            if (lyric == null)
            {
                return null;
            }

            string imagePath = lyric.BackgroundImagePath;
            if (!string.IsNullOrEmpty(imagePath) && File.Exists(imagePath))
            {
                return imagePath;
            }

            string backgroundSource = lyric.BackgroundSource;
            if (!string.IsNullOrEmpty(backgroundSource) && !backgroundSource.Trim().StartsWith("#", StringComparison.Ordinal))
            {
                if (File.Exists(backgroundSource))
                {
                    return backgroundSource;
                }

                if (!string.IsNullOrEmpty(lyric.SourceFilePath))
                {
                    string baseDirectory = System.IO.Path.GetDirectoryName(lyric.SourceFilePath);
                    if (!string.IsNullOrEmpty(baseDirectory))
                    {
                        string combined = System.IO.Path.Combine(baseDirectory, backgroundSource);
                        if (File.Exists(combined))
                        {
                            return combined;
                        }
                    }
                }
            }

            return null;
        }

        private static bool IsColorInitialized(Color color)
        {
            return color.A != 0 || color.R != 0 || color.G != 0 || color.B != 0;
        }

        private static bool LyricsReferToSameContent(LyricItem first, LyricItem second)
        {
            if (first == null || second == null)
            {
                return false;
            }

            if (ReferenceEquals(first, second))
            {
                return true;
            }

            if (!string.Equals(first.SourceFilePath ?? string.Empty, second.SourceFilePath ?? string.Empty, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return string.Equals(first.Text ?? string.Empty, second.Text ?? string.Empty, StringComparison.Ordinal);
        }

        private static bool VersesReferToSameLocation(ChapterVerse first, ChapterVerse second)
        {
            if (first == null || second == null)
            {
                return false;
            }

            if (ReferenceEquals(first, second))
            {
                return true;
            }

            return first.ChapterNumber == second.ChapterNumber
                && first.VerseNumber == second.VerseNumber
                && string.Equals(first.BookName ?? string.Empty, second.BookName ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        }

        private void HandleLyricPreviewCleared()
        {
            if (_currentLiveLyric != null || _liveIsAgenda || _liveIsImage || _liveIsCustomText || _currentLiveVerse != null)
            {
                StopProjection();
            }

            ResetPreviewFlags();
            SalonProjectionControl.ClearPreview();
        }

        private void ProjectCurrentPreview()
        {
            bool AgendaPreviewActive = _previewIsAgenda && _currentAgendaIndex >= 0;
            if (AgendaPreviewActive)
            {
                _liveIsAgenda = true;
                _currentLiveAgendaIndex = _currentAgendaIndex;
            }
            else
            {
                _liveIsAgenda = false;
                _currentLiveAgendaIndex = -1;
            }

            bool projected = false;

            if (_previewIsTimer)
            {
                projected = ProjectTimer(_currentPreviewTimer);
            }
            else if (_previewIsCustomText)
            {
                projected = ProjectCustomText(_currentPreviewCustomText);
            }
            else if (_previewIsImage)
            {
                projected = ProjectImage(_currentPreviewImage);
            }
            else if (_previewIsVideo && _currentPreviewVideo != null)
            {
                projected = ProjectVideo(_currentPreviewVideo);
            }
            else if (_currentPreviewVerse != null)
            {
                projected = ProjectVerse(_currentPreviewVerse);
            }
            else if (_liveIsAgenda)
            {
                projected = ProjectAgendaEntryFromIndex(_currentLiveAgendaIndex);
            }
            else if (_previewIsAgenda)
            {
                projected = ProjectAgendaEntryFromIndex(_currentAgendaIndex);
            }

            if (projected)
            {
                if (_previewIsAgenda && _currentAgendaIndex >= 0)
                {
                    Log(string.Format(CultureInfo.InvariantCulture, "Agenda entry {0} projected (preview).", _currentAgendaIndex));
                }
                else if (_liveIsAgenda && _currentLiveAgendaIndex >= 0)
                {
                    Log(string.Format(CultureInfo.InvariantCulture, "Agenda entry {0} projected (live).", _currentLiveAgendaIndex));
                }

                if (_liveIsAgenda || _previewIsAgenda)
                {
                    _liveIsLyric = false;
                    _currentLiveLyric = null;
                }
                else if (_previewIsLyric)
                {
                    _liveIsLyric = true;
                    _currentLiveLyric = _currentPreviewLyric;
                }
                else
                {
                    _liveIsLyric = false;
                    _currentLiveLyric = null;
                }

                if (_previewIsLyric && _currentPreviewLyric != null)
                {
                    ApplyLyricStyleToProjection(_currentPreviewLyric);
                }

                SetSalonProjecting(true);
            }
            else
            {
                Log("ProjectCurrentPreview failed (nothing projected). State:" +
                    string.Format(CultureInfo.InvariantCulture,
                        " timer={0}, custom={1}, image={2}, video={3}, verse={4}, AgendaFlag={5}, seqPreviewIndex={6}, seqLiveIndex={7}",
                        _previewIsTimer, _previewIsCustomText, _previewIsImage, _previewIsVideo,
                        _currentPreviewVerse != null, _previewIsAgenda, _currentAgendaIndex, _currentLiveAgendaIndex));
                if (_liveIsAgenda)
                {
                    _liveIsAgenda = false;
                    _currentLiveAgendaIndex = -1;
                }
                _liveIsLyric = false;
                _currentLiveLyric = null;
                SetSalonProjecting(false);
            }
        }

        private bool ProjectAgendaEntryFromIndex(int index)
        {
            IList<AgendaEntry> entries = SourcesSectionControl.GetAgendaEntriesSnapshot();
            if (index < 0 || index >= entries.Count)
            {
                return false;
            }

            return ProjectAgendaEntry(entries[index]);
        }

        private bool ProjectAgendaEntry(AgendaEntry entry)
        {
            if (entry == null)
            {
                return false;
            }

            Log(string.Format(CultureInfo.InvariantCulture, "Executing Agenda entry. Type={0}", entry.AgendaEntryType));

            switch (entry.AgendaEntryType)
            {
                case AgendaItemType.ChapterVerse:
                    return ProjectVerse(entry.Content as ChapterVerse);
                case AgendaItemType.Image:
                    return ProjectImage(entry.Content as ImageItem);
                case AgendaItemType.CustomText:
                    return ProjectCustomText(entry.Content as CustomTextPayload);
                case AgendaItemType.Timer:
                    return ProjectTimer(entry.Content as TimerPayload);
                case AgendaItemType.Video:
                    return ProjectVideo(entry.Content as VideoItem);
                case AgendaItemType.Audio:
                    return ProjectAudio(entry.Content as AudioItem);
                case AgendaItemType.Lyric:
                    var lyric = entry.Content as LyricItem;
                    if (lyric == null)
                    {
                        var reference = entry.Content as LyricAgendaReference;
                        int resolvedIndex;
                        lyric = ResolveLyricReference(reference, out resolvedIndex);
                        if (lyric != null && resolvedIndex >= 0 && SourcesSectionControl != null)
                        {
                            SourcesSectionControl.SetSelectedLyricIndex(resolvedIndex);
                        }
                    }
                    if (lyric == null || lyric.IsBackground)
                    {
                        return false;
                    }
                    bool projectedLyric = ProjectCustomText(new CustomTextPayload
                    {
                        Header = string.Empty,
                        Body = lyric.Text ?? string.Empty,
                        TextColor = lyric.TextColor,
                        BackgroundColor = lyric.BackgroundColor,
                        BackgroundImagePath = lyric.BackgroundImagePath ?? string.Empty,
                        BackgroundSource = string.IsNullOrEmpty(lyric.BackgroundImagePath)
                            ? (lyric.BackgroundSource ?? string.Empty)
                            : lyric.BackgroundImagePath
                    });
                    if (projectedLyric)
                    {
                        ApplyLyricStyleToProjection(lyric);
                    }
                    return projectedLyric;
                default:
                    return false;
            }
        }

        private bool ProjectVerse(ChapterVerse verse)
        {
            if (verse == null)
            {
                MessageBox.Show("Seleccione un versiculo para proyectar.", "Proyeccion", MessageBoxButton.OK, MessageBoxImage.Information);
                return false;
            }

            if (!EnsureSalonProjectionWindowReady())
            {
                return false;
            }

            StopSalonVideoPlayback();
            _salonProjectionWindow.SetVerse(verse);
            ApplyChapterStyleToProjection(verse);
            _currentLiveVerse = verse;
            _liveIsCustomText = false;
            _currentLiveCustomText = new CustomTextPayload();
            _liveIsTimer = false;
            _currentLiveTimer = new TimerPayload();
            _liveIsImage = false;
            _currentLiveImage = null;
            _liveIsLyric = false;
            _currentLiveLyric = null;

            return true;
        }

        private CustomTextPayload NormalizeCustomTextPayload(CustomTextPayload payload)
        {
            CustomTextPayload workingPayload = payload != null ? payload.Clone() : new CustomTextPayload();
            workingPayload.Header = (workingPayload.Header ?? string.Empty).Trim();
            workingPayload.Body = (workingPayload.Body ?? string.Empty).Trim();
            workingPayload.TextColor = EnsureColor(workingPayload.TextColor, CustomTextPayload.DefaultTextColor);
            workingPayload.BackgroundColor = EnsureColor(workingPayload.BackgroundColor, CustomTextPayload.DefaultBackgroundColor);

            string backgroundImagePath = workingPayload.BackgroundImagePath ?? string.Empty;
            if (!string.IsNullOrEmpty(backgroundImagePath) && !File.Exists(backgroundImagePath))
            {
                backgroundImagePath = string.Empty;
            }

            workingPayload.BackgroundImagePath = backgroundImagePath;
            workingPayload.BackgroundSource = string.IsNullOrEmpty(backgroundImagePath)
                ? ColorToString(workingPayload.BackgroundColor)
                : backgroundImagePath;

            return workingPayload;
        }

        private bool ProjectCustomText(CustomTextPayload payload)
        {
            string body = payload != null ? (payload.Body ?? string.Empty).Trim() : string.Empty;
            if (body.Length == 0)
            {
                MessageBox.Show("Ingrese el texto a proyectar.", "Proyeccion", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            CustomTextPayload workingPayload = NormalizeCustomTextPayload(payload);
            Color textColor = workingPayload.TextColor;
            Color backgroundColor = workingPayload.BackgroundColor;
            string backgroundImagePath = workingPayload.BackgroundImagePath;

            if (!EnsureSalonProjectionWindowReady())
            {
                return false;
            }

            StopSalonVideoPlayback();
            _salonProjectionWindow.SetCustomText(workingPayload.Header, workingPayload.Body);
            _salonProjectionWindow.ApplyHeaderStyle(Colors.Black, Colors.White);
            _salonProjectionWindow.ApplyContentStyle(backgroundColor, textColor, backgroundImagePath);
            _currentLiveVerse = null;
            _liveIsCustomText = true;
            _currentLiveCustomText = workingPayload;
            _liveIsTimer = false;
            _currentLiveTimer = new TimerPayload();
            _liveIsImage = false;
            _currentLiveImage = null;
            if (!(_previewIsLyric && !_previewIsAgenda))
            {
                _liveIsLyric = false;
                _currentLiveLyric = null;
            }

            return true;
        }

        private bool ProjectTimer(TimerPayload payload)
        {
            int durationMinutes = payload != null ? Math.Max(0, payload.EventDurationMinutes) : 0;
            if (durationMinutes <= 0)
            {
                MessageBox.Show("Ingrese la duración del evento en minutos.", "Temporizador", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            if (!EnsureSalonProjectionWindowReady())
            {
                return false;
            }

            StopSalonVideoPlayback();
            TimerPayload working = payload != null ? payload.Clone() : new TimerPayload();
            working.EventHeader = (working.EventHeader ?? string.Empty).Trim();
            working.EventDurationMinutes = durationMinutes;

            bool reuseExisting = IsActiveTimerPayload(working) && _activeTimerEndTimeUtc.HasValue;
            TimeSpan remaining = reuseExisting ? GetActiveTimerRemaining() : TimeSpan.FromMinutes(working.EventDurationMinutes);

            if (!reuseExisting)
            {
                if (remaining <= TimeSpan.Zero)
                {
                    MessageBox.Show("La duración del evento debe ser mayor a cero.", "Temporizador", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return false;
                }

                BeginTimerCountdown(working, remaining);
            }
            else
            {
                EnsureTimerCountdownRunning();
                _activeTimerPayload = working.Clone();
            }

            string normalizedImagePath = NormalizeTimerBackgroundPath(working.BackgroundImagePath);
            working.BackgroundImagePath = normalizedImagePath;
            working.BackgroundSource = string.IsNullOrEmpty(normalizedImagePath)
                ? ColorToString(EnsureColor(working.BackgroundColor, TimerPayload.DefaultBackgroundColor))
                : normalizedImagePath;

            _salonProjectionWindow.SetCustomText(working.EventHeader, FormatTimerDisplay(remaining));
            _salonProjectionWindow.ApplyHeaderStyle(Colors.Black, Colors.White);
            _salonProjectionWindow.ApplyContentStyle(
                EnsureColor(working.BackgroundColor, TimerPayload.DefaultBackgroundColor),
                EnsureColor(working.TextColor, TimerPayload.DefaultTextColor),
                normalizedImagePath);
            _salonProjectionWindow.UseTimerTextStyle();

            _currentLiveVerse = null;
            _liveIsCustomText = false;
            _currentLiveCustomText = new CustomTextPayload();
            _liveIsTimer = true;
            _currentLiveTimer = working;
            _liveIsImage = false;
            _currentLiveImage = null;
            if (!(_previewIsLyric && !_previewIsAgenda))
            {
                _liveIsLyric = false;
                _currentLiveLyric = null;
            }

            TimeSpan previewRemaining = GetTimerRemainingForPayload(working);
            SalonProjectionControl.SetPreviewTimer(working, FormatTimerDisplay(previewRemaining));
            UpdatePulpitoPreviewFromCurrent();

            return true;
        }

        private static string NormalizeTimerBackgroundPath(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return string.Empty;
            }

            try
            {
                return File.Exists(path) ? path : string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        private bool ProjectImage(ImageItem image)
        {
            if (image == null || IsNullOrWhiteSpace(image.ImagePath))
            {
                MessageBox.Show("Seleccione una imagen valida para proyectar.", "Proyeccion", MessageBoxButton.OK, MessageBoxImage.Information);
                return false;
            }

            if (!File.Exists(image.ImagePath))
            {
                MessageBox.Show("La imagen seleccionada no existe o no es accesible.", "Imagenes", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            if (!EnsureSalonProjectionWindowReady())
            {
                return false;
            }

            StopSalonVideoPlayback();
            IList<ImageItem> imagesSnapshot = SourcesSectionControl != null
                ? SourcesSectionControl.GetResourcesSnapshot()
                : null;
            if (imagesSnapshot != null)
            {
                _currentImages = new List<ImageItem>(imagesSnapshot);
                _currentImageIndex = _currentImages.IndexOf(image);
                if (_currentImageIndex < 0 && _currentImages.Count > 0)
                {
                    _currentImageIndex = 0;
                }

                if (!_previewIsAgenda && _currentImageIndex >= 0)
                {
                    SourcesSectionControl.SetSelectedResourceIndex(_currentImageIndex);
                }
            }

            _salonProjectionWindow.SetImage(image.ImagePath);
            _salonProjectionWindow.ApplyHeaderStyle(Colors.Black, Colors.White);
            _salonProjectionWindow.ApplyContentStyle(Color.FromRgb(30, 30, 30), Colors.White, null);
            _liveIsAgenda = false;
            _currentLiveAgendaIndex = -1;
            _currentLiveVerse = null;
            _liveIsCustomText = false;
            _currentLiveCustomText = new CustomTextPayload();
            _liveIsTimer = false;
            _currentLiveTimer = new TimerPayload();
            _liveIsImage = true;
            _currentLiveImage = image;
            _liveIsLyric = false;
            _currentLiveLyric = null;

            return true;
        }

        private bool ProjectVideo(VideoItem video)
        {
            if (video == null || IsNullOrWhiteSpace(video.VideoPath))
            {
                MessageBox.Show("Seleccione un video valido para proyectar.", "Proyeccion", MessageBoxButton.OK, MessageBoxImage.Information);
                return false;
            }

            string resolvedPath = ResolveVideoPath(video.VideoPath);

            if (IsNullOrWhiteSpace(resolvedPath) || !File.Exists(resolvedPath))
            {
                MessageBox.Show("El video seleccionado no existe o no es accesible.", "Videos", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            if (!EnsureSalonProjectionWindowReady())
            {
                return false;
            }

            Log("Video path resolved to: " + resolvedPath);
            StopAudioPlayback();
            try
            {
                _salonProjectionWindow.SetVideo(resolvedPath, true);
            }
            catch (Exception ex)
            {
                Log("Video playback failed: " + ex);
                MessageBox.Show("No se pudo reproducir el video.\n\nDetalle: " + ex.Message, "Videos", MessageBoxButton.OK, MessageBoxImage.Error);
                return false;
            }
            Log("Video playback started.");

            _liveIsCustomText = false;
            _currentLiveCustomText = new CustomTextPayload();
            _liveIsTimer = false;
            _currentLiveTimer = new TimerPayload();
            _liveIsImage = false;
            _currentLiveImage = null;
            _liveIsLyric = false;
            _currentLiveLyric = null;
            _currentLiveVerse = null;
            _liveIsVideo = true;
            _currentLiveVideo = video;
            _salonVideoIsPlaying = true;
            _salonVideoPosition = 0;

            SetVideoControlsEnabled(true);
            UpdatePlayPauseToggle(true);
            UpdateVideoSlider(0);

            return true;
        }

        private void StartAudioPlayback(string resolvedPath)
        {
            if (_audioPlayer == null)
            {
                _audioPlayer = new MediaPlayer();
                _audioPlayer.MediaEnded += AudioPlayer_MediaEnded;
                _audioPlayer.MediaOpened += AudioPlayer_MediaOpened;
            }

            try
            {
                _audioPlayer.Stop();
                _audioPlayer.Close();
            }
            catch
            {
            }

            _audioDuration = TimeSpan.Zero;
            _audioPlayer.Volume = 1.0;
            _audioPlayer.Open(new Uri(resolvedPath, UriKind.Absolute));
            _audioPlayer.Play();
            _audioIsPlaying = true;
            Log("Audio playback started.");
        }

        private bool ProjectAudio(AudioItem audio)
        {
            return HandleAudioPlaybackRequest(audio, false);
        }

        private bool EnsureSalonProjectionWindowReady()
        {
            try
            {
                EnsureSalonProjectionWindow();
                ShowSalonProjectionWindowOnSelectedMonitor();
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show("No se pudo iniciar la proyeccion." + Environment.NewLine + Environment.NewLine + "Detalle: " + ex.Message, "Proyeccion", MessageBoxButton.OK, MessageBoxImage.Error);
                CloseSalonProjectionWindow();
                return false;
            }
        }

        private void EnsureSalonProjectionWindow()
        {
            if (_salonProjectionWindow == null)
            {
                _salonProjectionWindow = new ProjectionWindow();
                _salonProjectionWindow.Closed += ProjectionWindow_Closed;
                _salonProjectionWindow.VideoPlaybackEnded += SalonProjectionWindow_VideoPlaybackEnded;
            }
        }

        private void ProjectionWindow_Closed(object sender, EventArgs e)
        {
            ProjectionWindow window = sender as ProjectionWindow;
            if (window == null)
            {
                return;
            }

            window.Closed -= ProjectionWindow_Closed;

            if (ReferenceEquals(window, _salonProjectionWindow))
            {
                window.VideoPlaybackEnded -= SalonProjectionWindow_VideoPlaybackEnded;
                _salonProjectionWindow = null;
                _currentLiveVerse = null;
                ResetLiveFlags();
                SetSalonProjecting(false);
            }
            else if (ReferenceEquals(window, _pulpitoProjectionWindow))
            {
                _pulpitoProjectionWindow = null;
                SetPulpitoProjecting(false);
            }
        }

        private void CloseSalonProjectionWindow()
        {
            if (_salonProjectionWindow != null)
            {
                StopSalonVideoPlayback();
                StopAudioPlayback();
                var window = _salonProjectionWindow;
                _salonProjectionWindow = null;
                window.Closed -= ProjectionWindow_Closed;
                window.VideoPlaybackEnded -= SalonProjectionWindow_VideoPlaybackEnded;
                try
                {
                    window.Close();
                }
                catch
                {
                }
            }

            _currentLiveVerse = null;
            ResetLiveFlags();
            SetSalonProjecting(false);
        }

        private void ShowSalonProjectionWindowOnSelectedMonitor()
        {
            EnsureSalonProjectionWindow();
            _salonProjectionWindow.ShowOnScreen(GetSalonScreen());
        }

        private void ShowPulpitoProjectionWindowOnConfiguredMonitor()
        {
            EnsurePulpitoProjectionWindow();
            _pulpitoProjectionWindow.ShowOnScreen(GetPulpitoScreen());
        }

        private bool EnsurePulpitoProjectionWindowReady()
        {
            try
            {
                EnsurePulpitoProjectionWindow();
                ShowPulpitoProjectionWindowOnConfiguredMonitor();
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show("No se pudo iniciar la proyección en Púlpito." + Environment.NewLine + Environment.NewLine + "Detalle: " + ex.Message, "Púlpito", MessageBoxButton.OK, MessageBoxImage.Error);
                ClosePulpitoProjectionWindow();
                return false;
            }
        }

        private void EnsurePulpitoProjectionWindow()
        {
            if (_pulpitoProjectionWindow == null)
            {
                _pulpitoProjectionWindow = new ProjectionWindow();
                _pulpitoProjectionWindow.Closed += ProjectionWindow_Closed;
            }
        }

        private Forms.Screen[] GetScreensSnapshot()
        {
            try
            {
                Forms.Screen[] screens = Forms.Screen.AllScreens;
                if (screens == null || screens.Length == 0)
                {
                    return new[] { Forms.Screen.PrimaryScreen };
                }

                return screens;
            }
            catch
            {
                return new[] { Forms.Screen.PrimaryScreen };
            }
        }

        private Forms.Screen GetSalonScreen()
        {
            Forms.Screen[] screens = GetScreensSnapshot();
            Forms.Screen resolved = null;
            bool secondaryFound = false;

            if (screens.Length > 1)
            {
                resolved = screens.FirstOrDefault(s => !s.Primary);
                secondaryFound = resolved != null;
            }

            if (!secondaryFound)
            {
                resolved = screens.Length > 0 ? screens[0] : Forms.Screen.PrimaryScreen;
            }

            UpdateScreenStatus(SalonScreenStatus, secondaryFound);
            return resolved;
        }

        private Forms.Screen GetPulpitoScreen()
        {
            Forms.Screen[] screens = GetScreensSnapshot();
            Forms.Screen resolved;
            bool thirdFound = screens.Length >= 3;

            if (thirdFound)
            {
                resolved = screens[2];
            }
            else
            {
                Forms.Screen salonScreen = GetSalonScreen();
                resolved = screens.FirstOrDefault(s => !ReferenceEquals(s, salonScreen)) ?? salonScreen;
            }

            UpdateScreenStatus(PulpitoScreenStatus, thirdFound);
            return resolved;
        }

        private void RefreshScreenStatuses()
        {
            GetSalonScreen();
            GetPulpitoScreen();
        }

        private void UpdateScreenStatus(Ellipse target, bool connected)
        {
            if (target == null)
            {
                return;
            }

            Color color = connected ? Color.FromRgb(76, 175, 80) : Color.FromRgb(136, 136, 136);
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            target.Fill = brush;
        }

        private int ResolveLyricIndex(LyricItem lyric, int index, IList<LyricItem> lyrics)
        {
            if (lyrics == null || lyrics.Count == 0)
            {
                return -1;
            }

            if (index >= 0 && index < lyrics.Count && ReferenceEquals(lyrics[index], lyric))
            {
                return index;
            }

            if (lyric != null)
            {
                int located = lyrics.IndexOf(lyric);
                if (located >= 0)
                {
                    return located;
                }
            }

            return GetFirstLyricContentIndex(lyrics);
        }

        private static int GetFirstLyricContentIndex(IList<LyricItem> lyrics)
        {
            if (lyrics == null)
            {
                return -1;
            }

            for (int i = 0; i < lyrics.Count; i++)
            {
                LyricItem item = lyrics[i];
                if (item != null && !item.IsBackground)
                {
                    return i;
                }
            }

            return -1;
        }

        private static int FindAdjacentLyricIndex(int startIndex, int offset, IList<LyricItem> lyrics)
        {
            if (lyrics == null || lyrics.Count == 0 || offset == 0)
            {
                return -1;
            }

            int direction = offset > 0 ? 1 : -1;
            int steps = Math.Abs(offset);
            int index = startIndex;

            while (true)
            {
                index += direction;
                if (index < 0 || index >= lyrics.Count)
                {
                    return -1;
                }

                LyricItem candidate = lyrics[index];
                if (candidate != null && !candidate.IsBackground)
                {
                    steps--;
                    if (steps == 0)
                    {
                        return index;
                    }
                }
            }
        }

        private void NavigateRelative(int offset)
        {
            if (offset == 0)
            {
                return;
            }

            NavigationContext context = _navigationContext;
            if (context == NavigationContext.None)
            {
                if ((_liveIsAgenda && _currentLiveAgendaIndex >= 0) ||
                    (_previewIsAgenda && _currentAgendaIndex >= 0))
                {
                    context = NavigationContext.Agenda;
                }
                else if ((_previewIsLyric && _currentPreviewLyric != null) ||
                         (_liveIsLyric && _currentLiveLyric != null))
                {
                    context = NavigationContext.Lyric;
                }
                else if ((_previewIsImage && !_previewIsAgenda) ||
                         (_liveIsImage && !_liveIsAgenda))
                {
                    context = NavigationContext.Image;
                }
                else
                {
                    context = NavigationContext.Chapter;
                }
            }

            switch (context)
            {
                case NavigationContext.Agenda:
                    if (NavigateAgenda(offset))
                    {
                        return;
                    }
                    break;
                case NavigationContext.Lyric:
                    if (NavigateLyrics(offset))
                    {
                        return;
                    }
                    break;
                case NavigationContext.Image:
                    if (NavigateImages(offset))
                    {
                        return;
                    }
                    break;
                case NavigationContext.Chapter:
                default:
                    break;
            }

            NavigateChapters(offset);
        }

        private bool NavigateAgenda(int offset)
        {
            if (!_liveIsAgenda && !_previewIsAgenda)
            {
                return false;
            }

            IList<AgendaEntry> entries = SourcesSectionControl.GetAgendaEntriesSnapshot();
            if (entries.Count == 0)
            {
                return true;
            }

            int currentIndex = _liveIsAgenda ? _currentLiveAgendaIndex : _currentAgendaIndex;
            if (currentIndex < 0)
            {
                currentIndex = 0;
            }

            int newIndex = Math.Max(0, Math.Min(entries.Count - 1, currentIndex + offset));
            if (newIndex == currentIndex)
            {
                return true;
            }

            _currentAgendaIndex = newIndex;
            if (_liveIsAgenda)
            {
                _currentLiveAgendaIndex = newIndex;
            }

            SourcesSectionControl.SetSelectedAgendaIndex(newIndex);

            if (SalonProjectionControl.IsProjecting)
            {
                ProjectCurrentPreview();
            }

            _navigationContext = NavigationContext.Agenda;
            return true;
        }

        private bool NavigateLyrics(int offset)
        {
            if (_currentLyrics == null || _currentLyrics.Count == 0)
            {
                return false;
            }

            int currentIndex = _previewIsLyric
                ? ResolveLyricIndex(_currentPreviewLyric, _currentLyricIndex, _currentLyrics)
                : ResolveLyricIndex(_currentLiveLyric, _currentLyricIndex, _currentLyrics);

            if (currentIndex < 0)
            {
                currentIndex = GetFirstLyricContentIndex(_currentLyrics);
            }

            int newLyricIndex = FindAdjacentLyricIndex(currentIndex, offset, _currentLyrics);
            if (newLyricIndex < 0 || newLyricIndex == currentIndex)
            {
                return true;
            }

            _currentLyricIndex = newLyricIndex;
            if (newLyricIndex >= 0 && newLyricIndex < _currentLyrics.Count)
            {
                _currentPreviewLyric = _currentLyrics[newLyricIndex];
            }

            SourcesSectionControl.SetSelectedLyricIndex(newLyricIndex);

            if (SalonProjectionControl.IsProjecting)
            {
                ProjectCurrentPreview();
            }

            _navigationContext = NavigationContext.Lyric;
            return true;
        }

        private bool NavigateImages(int offset)
        {
            if (_currentImages == null || _currentImages.Count == 0)
            {
                IList<ImageItem> snapshot = SourcesSectionControl != null
                    ? SourcesSectionControl.GetResourcesSnapshot()
                    : null;
                _currentImages = snapshot != null ? new List<ImageItem>(snapshot) : new List<ImageItem>();
            }

            if (_currentImages.Count == 0)
            {
                return false;
            }

            int currentIndex = -1;
            if (_previewIsImage && !_previewIsAgenda && _currentPreviewImage != null)
            {
                currentIndex = _currentImageIndex >= 0 ? _currentImageIndex : _currentImages.IndexOf(_currentPreviewImage);
            }
            else if (_liveIsImage && !_liveIsAgenda && _currentLiveImage != null)
            {
                currentIndex = _currentImageIndex >= 0 ? _currentImageIndex : _currentImages.IndexOf(_currentLiveImage);
            }

            if (currentIndex < 0)
            {
                currentIndex = 0;
            }

            int newImageIndex = Math.Max(0, Math.Min(_currentImages.Count - 1, currentIndex + offset));
            if (newImageIndex == currentIndex)
            {
                return true;
            }

            ImageItem newImage = _currentImages[newImageIndex];
            if (newImage == null || string.IsNullOrEmpty(newImage.ImagePath) || !File.Exists(newImage.ImagePath))
            {
                return true;
            }

            _currentImageIndex = newImageIndex;
            _previewIsAgenda = false;
            _previewIsLyric = false;
            _previewIsCustomText = false;
            _previewIsImage = true;
            _currentPreviewImage = newImage;
            _currentPreviewVerse = null;
            _currentPreviewIndex = -1;
            _currentPreviewCustomText = new CustomTextPayload();
            _currentPreviewLyric = null;
            _currentLyricIndex = -1;

            SourcesSectionControl.SetSelectedResourceIndex(newImageIndex);
            SalonProjectionControl.SetPreviewImage(newImage.ImagePath);

            if (SalonProjectionControl.IsProjecting)
            {
                ProjectCurrentPreview();
            }

            _navigationContext = NavigationContext.Image;
            return true;
        }

        private void NavigateChapters(int offset)
        {
            if (_currentVerses.Count == 0)
            {
                IList<ChapterVerse> verseSnapshot = SourcesSectionControl != null
                    ? SourcesSectionControl.GetChapterVersesSnapshot()
                    : null;
                if (verseSnapshot != null && verseSnapshot.Count > 0)
                {
                    _currentVerses = new List<ChapterVerse>(verseSnapshot);
                }
            }

            if (_currentVerses.Count == 0)
            {
                return;
            }

            int baseIndex = _currentPreviewIndex;
            if (baseIndex < 0 && _currentPreviewVerse != null)
            {
                baseIndex = _currentVerses.IndexOf(_currentPreviewVerse);
            }
            if (baseIndex < 0 && _currentLiveVerse != null)
            {
                baseIndex = _currentVerses.IndexOf(_currentLiveVerse);
            }
            if (baseIndex < 0)
            {
                return;
            }

            int newVerseIndex = Math.Max(0, Math.Min(_currentVerses.Count - 1, baseIndex + offset));
            if (newVerseIndex == baseIndex)
            {
                return;
            }

            _currentPreviewIndex = newVerseIndex;
            _currentPreviewVerse = _currentVerses[newVerseIndex];

            SourcesSectionControl.SetSelectedVerseIndex(newVerseIndex);

            if (SalonProjectionControl.IsProjecting)
            {
                ProjectCurrentPreview();
            }

            _navigationContext = NavigationContext.Chapter;
        }

        private TimeSpan GetTimerRemainingForPayload(TimerPayload payload)
        {
            if (payload == null)
            {
                return TimeSpan.Zero;
            }

            if (IsActiveTimerPayload(payload))
            {
                return GetActiveTimerRemaining();
            }

            return TimeSpan.FromMinutes(Math.Max(0, payload.EventDurationMinutes));
        }

        private TimeSpan GetActiveTimerRemaining()
        {
            if (!_activeTimerEndTimeUtc.HasValue)
            {
                return TimeSpan.Zero;
            }

            TimeSpan remaining = _activeTimerEndTimeUtc.Value - DateTime.UtcNow;
            if (remaining < TimeSpan.Zero)
            {
                remaining = TimeSpan.Zero;
            }

            return remaining;
        }

        private bool IsActiveTimerPayload(TimerPayload payload)
        {
            if (payload == null || _activeTimerPayload == null)
            {
                return false;
            }

            return payload.TimerId == _activeTimerPayload.TimerId;
        }

        private void BeginTimerCountdown(TimerPayload payload, TimeSpan duration)
        {
            _activeTimerPayload = payload != null ? payload.Clone() : null;
            _activeTimerOriginalDuration = duration;
            _activeTimerEndTimeUtc = DateTime.UtcNow + duration;
            EnsureTimerCountdownRunning();
            UpdateTimerDisplays(duration);
        }

        private void EnsureTimerCountdownRunning()
        {
            if (_timerCountdownDispatcher == null)
            {
                _timerCountdownDispatcher = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
                _timerCountdownDispatcher.Tick += TimerCountdownDispatcher_Tick;
            }

            if (!_timerCountdownDispatcher.IsEnabled)
            {
                _timerCountdownDispatcher.Start();
            }
        }

        private void StopTimerCountdownInternal(bool resetPayload)
        {
            if (_timerCountdownDispatcher != null && _timerCountdownDispatcher.IsEnabled)
            {
                _timerCountdownDispatcher.Stop();
            }

            if (resetPayload)
            {
                _activeTimerPayload = null;
                _activeTimerEndTimeUtc = null;
                _activeTimerOriginalDuration = TimeSpan.Zero;
            }
        }

        private void TimerCountdownDispatcher_Tick(object sender, EventArgs e)
        {
            if (_activeTimerPayload == null || !_activeTimerEndTimeUtc.HasValue)
            {
                StopTimerCountdownInternal(true);
                return;
            }

            TimeSpan remaining = GetActiveTimerRemaining();
            UpdateTimerDisplays(remaining);

            if (remaining == TimeSpan.Zero)
            {
                StopTimerCountdownInternal(true);
                _liveIsTimer = false;
                _currentLiveTimer = new TimerPayload();
            }
        }

        private void UpdateTimerDisplays(TimeSpan remaining)
        {
            string display = FormatTimerDisplay(remaining);

            bool liveTimerActive = _liveIsTimer && _currentLiveTimer != null && IsActiveTimerPayload(_currentLiveTimer);
            if (liveTimerActive)
            {
                if (_salonProjectionWindow != null)
                {
                    _salonProjectionWindow.SetCustomText(_currentLiveTimer.EventHeader ?? string.Empty, display);
                    _salonProjectionWindow.UseTimerTextStyle();
                }
                bool turnRed = remaining <= TimeSpan.FromMinutes(1);
                _salonProjectionWindow.ApplyContentStyle(
                    EnsureColor(_currentLiveTimer.BackgroundColor, TimerPayload.DefaultBackgroundColor),
                    turnRed ? Colors.Red : EnsureColor(_currentLiveTimer.TextColor, TimerPayload.DefaultTextColor),
                    NormalizeTimerBackgroundPath(_currentLiveTimer.BackgroundImagePath));
            }

            if (_previewIsTimer && _currentPreviewTimer != null && IsActiveTimerPayload(_currentPreviewTimer))
            {
                SalonProjectionControl.SetPreviewTimer(_currentPreviewTimer, display);
                UpdatePulpitoPreviewFromCurrent();
                SalonProjectionControl.ApplyTimerPreviewStyle(
                    remaining <= TimeSpan.FromMinutes(1) ? Colors.Red : EnsureColor(_currentPreviewTimer.TextColor, TimerPayload.DefaultTextColor));
            }
        }

        private void ClosePulpitoProjectionWindow()
        {
            if (_pulpitoProjectionWindow != null)
            {
                try
                {
                    _pulpitoProjectionWindow.StopVideo();
                }
                catch
                {
                }
                var window = _pulpitoProjectionWindow;
                _pulpitoProjectionWindow = null;
                window.Closed -= ProjectionWindow_Closed;
                try
                {
                    window.Close();
                }
                catch
                {
                }
            }
        }


        private void PulpitoIndependentToggle_Checked(object sender, RoutedEventArgs e)
        {
            _isPulpitoIndependent = true;
            if (PulpitoProjectToggle != null)
            {
                PulpitoProjectToggle.Visibility = Visibility.Visible;
                _suppressPulpitoProjectToggle = true;
                PulpitoProjectToggle.IsChecked = _pulpitoIsProjecting;
                _suppressPulpitoProjectToggle = false;
            }

            UpdatePulpitoPreviewFromCurrent();
        }

        private void PulpitoIndependentToggle_Unchecked(object sender, RoutedEventArgs e)
        {
            _isPulpitoIndependent = false;
            if (PulpitoProjectToggle != null)
            {
                PulpitoProjectToggle.Visibility = Visibility.Collapsed;
                _suppressPulpitoProjectToggle = true;
                PulpitoProjectToggle.IsChecked = false;
                _suppressPulpitoProjectToggle = false;
            }

            StopPulpitoProjection();
            UpdatePulpitoPreviewFromCurrent();
        }

        private void SalonTransmitToggle_Checked(object sender, RoutedEventArgs e)
        {
            if (_salonIsTransmitting)
            {
                return;
            }

            RtmpTransmissionOptions options;
            if (!TryBuildTransmissionOptions(out options))
            {
                if (SalonTransmitToggle != null)
                {
                    SalonTransmitToggle.IsChecked = false;
                }
                return;
            }

            try
            {
                _rtmpTransmissionService.Start(options);
            }
            catch (Exception ex)
            {
                _salonIsTransmitting = false;
                MessageBox.Show("No se pudo iniciar la transmisión.\n\nDetalle: " + ex.Message, "Transmisión", MessageBoxButton.OK, MessageBoxImage.Error);
                if (SalonTransmitToggle != null)
                {
                    SalonTransmitToggle.IsChecked = false;
                }
            }
        }

        private void SalonTransmitToggle_Unchecked(object sender, RoutedEventArgs e)
        {
            if (!_salonIsTransmitting)
            {
                return;
            }

            _rtmpTransmissionService.Stop();
            _salonIsTransmitting = false;
            MessageBox.Show("Transmisión finalizada", "Transmisión", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private bool TryBuildTransmissionOptions(out RtmpTransmissionOptions options)
        {
            options = null;
            string ffmpegPath = LocateFfmpegExecutable();
            if (string.IsNullOrEmpty(ffmpegPath))
            {
                MessageBox.Show("No se encontró 'ffmpeg.exe'. Copie FFmpeg junto a la aplicación o actualice la configuración de transmisión.", "Transmisión", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            options = new RtmpTransmissionOptions
            {
                FfmpegPath = ffmpegPath,
                RtmpUrl = "rtmp://127.0.0.1/live/salon",
                TargetFps = 30,
                MonitorName = "desktop",
                ObsWebSocketUrl = "ws://127.0.0.1:4455",
                ObsSceneName = "Salon",
                AdditionalArguments = "-tune zerolatency"
            };
            return true;
        }

        private static string LocateFfmpegExecutable()
        {
            string baseDirectory = AppDomain.CurrentDomain.BaseDirectory ?? string.Empty;
            string parentDirectory = GetSafeParentDirectory(baseDirectory);
            string grandParentDirectory = GetSafeParentDirectory(parentDirectory);
            string[] candidates =
            {
                System.IO.Path.Combine(baseDirectory, "ffmpeg.exe"),
                System.IO.Path.Combine(parentDirectory, "ffmpeg.exe"),
                System.IO.Path.Combine(grandParentDirectory, "ffmpeg.exe"),
                System.IO.Path.Combine(Environment.CurrentDirectory, "ffmpeg.exe")
            };

            foreach (string candidate in candidates)
            {
                try
                {
                    string resolved = System.IO.Path.GetFullPath(candidate);
                    if (File.Exists(resolved))
                    {
                        return resolved;
                    }
                }
                catch
                {
                }
            }

            return string.Empty;
        }

        private static string GetSafeParentDirectory(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return string.Empty;
            }

            try
            {
                DirectoryInfo directoryInfo = new DirectoryInfo(path);
                DirectoryInfo parent = directoryInfo.Parent;
                return parent != null ? parent.FullName : string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        private void UpdateTransmissionIndicator(bool isConnected)
        {
            Ellipse indicator = SalonTransmissionStatus;
            if (indicator == null)
            {
                return;
            }

            indicator.Fill = new SolidColorBrush(isConnected ? Colors.LimeGreen : Color.FromRgb(136, 136, 136));
            indicator.ToolTip = isConnected ? "Transmisor conectado" : "Transmisor desconectado";
        }

        private void RtmpTransmissionService_StatusChanged(object sender, TransmissionStatusChangedEventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                bool isRunning = e != null && e.IsRunning;
                _salonIsTransmitting = isRunning;
                UpdateTransmissionIndicator(isRunning);
                if (!isRunning && SalonTransmitToggle != null && SalonTransmitToggle.IsChecked == true)
                {
                    SalonTransmitToggle.IsChecked = false;
                }

                if (e != null && !string.IsNullOrEmpty(e.Message))
                {
                    Log(e.Message);
                }
            }));
        }

        private void SalonProjectToggle_Checked(object sender, RoutedEventArgs e)
        {
            if (_suppressSalonProjectToggle)
            {
                return;
            }

            ProjectCurrentPreview();
            if (SalonProjectionControl == null || !SalonProjectionControl.IsProjecting)
            {
                _suppressSalonProjectToggle = true;
                SalonProjectToggle.IsChecked = false;
                _suppressSalonProjectToggle = false;
            }
        }

        private void SalonProjectToggle_Unchecked(object sender, RoutedEventArgs e)
        {
            if (_suppressSalonProjectToggle)
            {
                return;
            }

            if (SalonProjectionControl != null && SalonProjectionControl.IsProjecting)
            {
                StopProjection();
            }
        }

        private void PulpitoProjectToggle_Checked(object sender, RoutedEventArgs e)
        {
            if (_suppressPulpitoProjectToggle)
            {
                return;
            }

            if (!_isPulpitoIndependent)
            {
                _suppressPulpitoProjectToggle = true;
                PulpitoProjectToggle.IsChecked = false;
                _suppressPulpitoProjectToggle = false;
                return;
            }

            if (!_pulpitoIsProjecting)
            {
                TogglePulpitoProjection();
            }
        }

        private void PulpitoProjectToggle_Unchecked(object sender, RoutedEventArgs e)
        {
            if (_suppressPulpitoProjectToggle)
            {
                return;
            }

            if (_pulpitoIsProjecting)
            {
                StopPulpitoProjection();
            }
        }

        private void SalonPrevButton_Click(object sender, RoutedEventArgs e)
        {
            NavigateRelative(-1);
        }

        private void SalonNextButton_Click(object sender, RoutedEventArgs e)
        {
            NavigateRelative(1);
        }

        private void SetSalonProjecting(bool isProjecting)
        {
            if (SalonProjectionControl != null)
            {
                SalonProjectionControl.SetProjecting(isProjecting);
            }

            if (SalonProjectToggle != null)
            {
                _suppressSalonProjectToggle = true;
                SalonProjectToggle.IsChecked = isProjecting;
                _suppressSalonProjectToggle = false;
            }
        }

        private void SetPulpitoProjecting(bool isProjecting)
        {
            if (PulpitoProjectionControl != null)
            {
                PulpitoProjectionControl.SetProjecting(isProjecting);
            }

            if (PulpitoProjectToggle != null)
            {
                _suppressPulpitoProjectToggle = true;
                PulpitoProjectToggle.IsChecked = _isPulpitoIndependent && isProjecting;
                _suppressPulpitoProjectToggle = false;
            }
        }
        private static string FormatTimerDisplay(TimeSpan remaining)
        {
            if (remaining < TimeSpan.Zero)
            {
                remaining = TimeSpan.Zero;
            }

            int totalHours = (int)remaining.TotalHours;
            int minutes = remaining.Minutes;
            int seconds = remaining.Seconds;
            return string.Format(CultureInfo.InvariantCulture, "{0:D2}:{1:D2}:{2:D2}", totalHours, minutes, seconds);
        }

        private static string GetAudioDisplayName(AudioItem audio)
        {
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

            return name;
        }

        private CustomTextPayload CreateAudioCustomTextPayload(AudioItem audio)
        {
            string name = GetAudioDisplayName(audio);
            return new CustomTextPayload
            {
                Header = string.Empty,
                Body = name
            };
        }

        private static Color EnsureColor(Color color, Color fallback)
        {
            if (color.A == 0 && color.R == 0 && color.G == 0 && color.B == 0)
            {
                return fallback;
            }

            return color;
        }

        private static string ColorToString(Color color)
        {
            return string.Format(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}{3:X2}", color.A, color.R, color.G, color.B);
        }

        private static bool IsNullOrWhiteSpace(string value)
        {
            return string.IsNullOrEmpty(value) || value.Trim().Length == 0;
        }

        internal static void Log(string message)
        {
            string line = string.Format(CultureInfo.InvariantCulture, "[{0:yyyy-MM-dd HH:mm:ss}] {1}{2}", DateTime.Now, message ?? string.Empty, Environment.NewLine);
            if (!TryAppendLine(LogFilePath, line))
            {
                string fallbackPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "pantalla-log.txt");
                TryAppendLine(fallbackPath, line);
            }
            if (LogEntryWritten != null)
            {
                string entry = line.TrimEnd();
                LogEntryWritten(entry);
            }
        }

        private static bool TryAppendLine(string path, string line)
        {
            try
            {
                File.AppendAllText(path, line);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private void MainWindow_LogEntryWritten(string entry)
        {
            if (string.IsNullOrEmpty(entry))
            {
                return;
            }

            Dispatcher.BeginInvoke(new Action(() =>
            {
                _logEntries.Add(entry);
                while (_logEntries.Count > 200)
                {
                    _logEntries.RemoveAt(0);
                }

                if (LogListBox != null)
                {
                    LogListBox.ScrollIntoView(entry);
                }
            }));
        }

        private void MainWindow_Closing(object sender, CancelEventArgs e)
        {
            LogEntryWritten -= MainWindow_LogEntryWritten;
            if (SourcesSectionControl != null)
            {
                SourcesSectionControl.AudioPlaybackRequested -= SourcesSectionControl_AudioPlaybackRequested;
            }
            _rtmpTransmissionService.StatusChanged -= RtmpTransmissionService_StatusChanged;
            _rtmpTransmissionService.Stop();
        }

        private string ResolveVideoPath(string path)
        {
            if (IsNullOrWhiteSpace(path))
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
                    string candidate = System.IO.Path.Combine(baseDirectory, trimmed);
                    if (File.Exists(candidate))
                    {
                        return candidate;
                    }
                }
            }
            catch
            {
            }

            return trimmed;
        }

        private string ResolveAudioPath(string path)
        {
            string resolved = ResolveVideoPath(path);
            if (!IsNullOrWhiteSpace(resolved) && File.Exists(resolved))
            {
                return resolved;
            }

            if (IsNullOrWhiteSpace(path))
            {
                return resolved;
            }

            string extension = System.IO.Path.GetExtension(path);
            if (!string.IsNullOrEmpty(extension))
            {
                return resolved;
            }

            foreach (string candidateExt in SupportedAudioExtensions)
            {
                string candidate = ResolveVideoPath(path + candidateExt);
                if (!IsNullOrWhiteSpace(candidate) && File.Exists(candidate))
                {
                    return candidate;
                }
            }

            return resolved;
        }

        private LyricItem ResolveLyricReference(LyricAgendaReference reference, out int index)
        {
            index = -1;
            if (reference == null || SourcesSectionControl == null)
            {
                return null;
            }

            int resolvedIndex = SourcesSectionControl.ResolveLyricReference(reference);
            if (resolvedIndex < 0)
            {
                return null;
            }

            LyricItem lyric = SourcesSectionControl.GetLyricAtIndex(resolvedIndex);
            if (lyric == null)
            {
                return null;
            }

            index = resolvedIndex;
            return lyric;
        }

    }
}
