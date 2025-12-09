using System;
using System.Windows.Controls;

namespace pantalla.Views
{
    public partial class ControlSection : UserControl
    {
        private int _selectedMonitorIndex;

        public ControlSection()
        {
            InitializeComponent();
            if (MonitorSelector != null && MonitorSelector.Items.Count > 0)
            {
                MonitorSelector.SelectedIndex = MonitorSelector.Items.Count > 1 ? 1 : 0;
                _selectedMonitorIndex = MonitorSelector.SelectedIndex;
            }
        }

        public event EventHandler MonitorSelectionChanged;

        public bool UseSecondaryMonitor
        {
            get { return _selectedMonitorIndex == 1; }
        }

        private void MonitorSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            ComboBox combo = sender as ComboBox;
            if (combo == null)
            {
                return;
            }

            _selectedMonitorIndex = combo.SelectedIndex;

            var handler = MonitorSelectionChanged;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }
    }
}
