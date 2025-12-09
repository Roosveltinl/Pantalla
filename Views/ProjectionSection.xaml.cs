using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Shapes;

namespace pantalla.Views
{
    public partial class ProjectionSection : UserControl
    {
        private TransmissionConfigurationWindow _transmissionConfigurationWindow;

        public ProjectionSection()
        {
            InitializeComponent();
        }

        public ProjectionConsole SalonProjectionControl
        {
            get { return SalonProjectionConsoleControl; }
        }

        public ProjectionConsole PulpitoProjectionControl
        {
            get { return PulpitoProjectionConsoleControl; }
        }

        public ToggleButton SalonTransmitToggle
        {
            get { return SalonTransmitToggleControl; }
        }

        public ToggleButton SalonProjectToggle
        {
            get { return SalonProjectToggleControl; }
        }

        public ToggleButton PulpitoIndependentToggle
        {
            get { return PulpitoIndependentToggleControl; }
        }

        public ToggleButton PulpitoProjectToggle
        {
            get { return PulpitoProjectToggleControl; }
        }

        public Ellipse SalonScreenStatus
        {
            get { return SalonScreenStatusIndicator; }
        }

        public Ellipse SalonTransmissionStatus
        {
            get { return SalonTransmissionStatusIndicator; }
        }

        public Ellipse PulpitoScreenStatus
        {
            get { return PulpitoScreenStatusIndicator; }
        }

        public Slider SalonVideoSliderControl
        {
            get { return SalonVideoSlider; }
        }

        public ToggleButton SalonPlayPauseToggle
        {
            get { return SalonPlayPauseButton; }
        }

        private void SalonPlayPauseButton_Checked(object sender, RoutedEventArgs e)
        {
            RaisePlayPauseChanged(true);
        }

        private void SalonPlayPauseButton_Unchecked(object sender, RoutedEventArgs e)
        {
            RaisePlayPauseChanged(false);
        }

        private void SalonVideoSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            RaiseVideoPositionChanged(e.NewValue);
        }

        public event EventHandler<PlayPauseEventArgs> SalonPlayPauseChanged;
        public event EventHandler<VideoPositionEventArgs> SalonVideoPositionChanged;

        private void RaisePlayPauseChanged(bool isPlaying)
        {
            var handler = SalonPlayPauseChanged;
            if (handler != null)
            {
                handler(this, new PlayPauseEventArgs(isPlaying));
            }
        }

        private void RaiseVideoPositionChanged(double position)
        {
            var handler = SalonVideoPositionChanged;
            if (handler != null)
            {
                handler(this, new VideoPositionEventArgs(position));
            }
        }

        private void SalonPrevButton_Click(object sender, RoutedEventArgs e)
        {
            if (SalonProjectionConsoleControl != null)
            {
                SalonProjectionConsoleControl.RequestPrevious();
            }
        }

        private void SalonNextButton_Click(object sender, RoutedEventArgs e)
        {
            if (SalonProjectionConsoleControl != null)
            {
                SalonProjectionConsoleControl.RequestNext();
            }
        }

        private void SalonConfigureTransmission_Click(object sender, RoutedEventArgs e)
        {
            if (_transmissionConfigurationWindow == null)
            {
                _transmissionConfigurationWindow = new TransmissionConfigurationWindow();
                _transmissionConfigurationWindow.Owner = Window.GetWindow(this);
                _transmissionConfigurationWindow.Closed += TransmissionConfigurationWindow_Closed;
            }

            if (_transmissionConfigurationWindow.IsVisible)
            {
                _transmissionConfigurationWindow.Activate();
            }
            else
            {
                _transmissionConfigurationWindow.Show();
            }
        }

        private void TransmissionConfigurationWindow_Closed(object sender, EventArgs e)
        {
            if (_transmissionConfigurationWindow != null)
            {
                _transmissionConfigurationWindow.Closed -= TransmissionConfigurationWindow_Closed;
                _transmissionConfigurationWindow = null;
            }
        }
    }

    public sealed class PlayPauseEventArgs : EventArgs
    {
        public PlayPauseEventArgs(bool isPlaying)
        {
            IsPlaying = isPlaying;
        }

        public bool IsPlaying { get; private set; }
    }

    public sealed class VideoPositionEventArgs : EventArgs
    {
        public VideoPositionEventArgs(double position)
        {
            Position = position;
        }

        public double Position { get; private set; }
    }
}
