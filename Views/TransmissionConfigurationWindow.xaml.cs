using System;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using Forms = System.Windows.Forms;
using Microsoft.Win32;

namespace pantalla.Views
{
    public partial class TransmissionConfigurationWindow : Window
    {
        public TransmissionConfigurationWindow()
        {
            InitializeComponent();
            LoadMonitors();
            InitializeDefaults();
        }

        public string SelectedMonitor
        {
            get { return MonitorComboBox.SelectedItem as string ?? string.Empty; }
        }

        public string FfmpegPath
        {
            get { return FfmpegPathTextBox.Text ?? string.Empty; }
            set { FfmpegPathTextBox.Text = value ?? string.Empty; }
        }

        public string RtmpUrl
        {
            get { return RtmpUrlTextBox.Text ?? string.Empty; }
            set { RtmpUrlTextBox.Text = value ?? string.Empty; }
        }

        public string WebSocketUrl
        {
            get { return WebSocketUrlTextBox.Text ?? string.Empty; }
            set { WebSocketUrlTextBox.Text = value ?? string.Empty; }
        }

        public string WebSocketPassword
        {
            get { return WebSocketPasswordBox.Password ?? string.Empty; }
            set { WebSocketPasswordBox.Password = value ?? string.Empty; }
        }

        public string ObsSceneName
        {
            get { return ObsSceneTextBox.Text ?? string.Empty; }
            set { ObsSceneTextBox.Text = value ?? string.Empty; }
        }

        public int FrameRate
        {
            get
            {
                int fps;
                return int.TryParse(FrameRateTextBox.Text, out fps) ? Math.Max(1, fps) : 30;
            }
        }

        private void InitializeDefaults()
        {
            string located = LocateFfmpegExecutable();
            if (!string.IsNullOrEmpty(located))
            {
                FfmpegPath = located;
            }
        }

        private static string LocateFfmpegExecutable()
        {
            string baseDirectory = AppDomain.CurrentDomain.BaseDirectory ?? string.Empty;
            string parentDirectory = GetSafeParentDirectory(baseDirectory);
            string[] candidates =
            {
                System.IO.Path.Combine(baseDirectory, "ffmpeg.exe"),
                System.IO.Path.Combine(parentDirectory, "ffmpeg.exe"),
                System.IO.Path.Combine(Environment.CurrentDirectory, "ffmpeg.exe")
            };

            foreach (string candidate in candidates)
            {
                try
                {
                    string fullPath = System.IO.Path.GetFullPath(candidate);
                    if (File.Exists(fullPath))
                    {
                        return fullPath;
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
                DirectoryInfo directory = new DirectoryInfo(path);
                DirectoryInfo parent = directory.Parent;
                return parent != null ? parent.FullName : string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        private void LoadMonitors()
        {
            MonitorComboBox.Items.Clear();
            try
            {
                var screens = Forms.Screen.AllScreens ?? new Forms.Screen[0];
                foreach (var screen in screens)
                {
                    MonitorComboBox.Items.Add(string.Format("{0} ({1}x{2})", screen.DeviceName, screen.Bounds.Width, screen.Bounds.Height));
                }
            }
            catch
            {
            }

            if (MonitorComboBox.Items.Count == 0)
            {
                MonitorComboBox.Items.Add("Sin monitores detectados");
            }

            MonitorComboBox.SelectedIndex = 0;
        }

        private void TestCaptureButton_Click(object sender, RoutedEventArgs e)
        {
            string path = FfmpegPath;
            if (string.IsNullOrEmpty(path))
            {
                UpdateStatus("Especifique la ruta de FFmpeg.", false);
                return;
            }

            UpdateStatus(File.Exists(path) ? "FFmpeg encontrado correctamente." : "No se encontró FFmpeg en la ruta indicada.", File.Exists(path));
        }

        private void TestNdiButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Uri uri = new Uri(WebSocketUrl);
                string host = string.IsNullOrEmpty(uri.Host) ? "127.0.0.1" : uri.Host;
                int port = uri.Port > 0 ? uri.Port : 4455;
                using (var client = new TcpClient())
                {
                    IAsyncResult result = client.BeginConnect(host, port, null, null);
                    bool success = result.AsyncWaitHandle.WaitOne(TimeSpan.FromSeconds(2));
                    if (!success)
                    {
                        UpdateStatus("No se pudo conectar al WebSocket de OBS.", false);
                        return;
                    }
                    client.EndConnect(result);
                }

                UpdateStatus("Conexión TCP al WebSocket de OBS establecida.", true);
            }
            catch (Exception ex)
            {
                UpdateStatus("Error al verificar WebSocket: " + ex.Message, false);
            }
        }

        private void BrowseFfmpegButton_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Filter = "FFmpeg (ffmpeg.exe)|ffmpeg.exe|Todos los archivos (*.*)|*.*",
                CheckFileExists = true,
                Multiselect = false
            };

            if (dialog.ShowDialog() == true)
            {
                FfmpegPath = dialog.FileName;
            }
        }

        private void LaunchFfmpegButton_Click(object sender, RoutedEventArgs e)
        {
            string path = FfmpegPath;
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                UpdateStatus("FFmpeg no existe en la ruta indicada.", false);
                return;
            }

            string folder = System.IO.Path.GetDirectoryName(path);
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
            {
                UpdateStatus("No se pudo abrir la carpeta de FFmpeg.", false);
                return;
            }

            try
            {
                Process.Start("explorer.exe", folder);
            }
            catch (Exception ex)
            {
                UpdateStatus("No se pudo abrir el explorador: " + ex.Message, false);
            }
        }

        private void TestStreamButton_Click(object sender, RoutedEventArgs e)
        {
            string ffmpeg = FfmpegPath;
            if (string.IsNullOrEmpty(ffmpeg) || !File.Exists(ffmpeg))
            {
                UpdateStatus("Configure una ruta de FFmpeg válida.", false);
                return;
            }

            string url = RtmpUrl;
            if (string.IsNullOrEmpty(url))
            {
                UpdateStatus("Ingrese una URL RTMP válida.", false);
                return;
            }

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string arguments = string.Format(
                        "-hide_banner -loglevel error -f lavfi -i color=size=640x360:rate={0}:color=blue -t 3 -f lavfi -i anullsrc -c:v libx264 -preset ultrafast -pix_fmt yuv420p -c:a aac -shortest -f flv \"{1}\"",
                        FrameRate,
                        url);
                    var psi = new ProcessStartInfo(ffmpeg, arguments)
                    {
                        UseShellExecute = false,
                        RedirectStandardError = true,
                        RedirectStandardOutput = true,
                        CreateNoWindow = true,
                        StandardErrorEncoding = Encoding.UTF8,
                        StandardOutputEncoding = Encoding.UTF8
                    };

                    using (var process = Process.Start(psi))
                    {
                        if (process == null)
                        {
                            Dispatcher.Invoke(new Action(delegate { UpdateStatus("No se pudo iniciar FFmpeg para la prueba.", false); }));
                            return;
                        }

                        process.WaitForExit(6000);
                        bool success = process.ExitCode == 0;
                        Dispatcher.Invoke(new Action(delegate
                        {
                            UpdateStatus(success ? "Prueba RTMP completada. Verifique OBS." : "FFmpeg terminó con errores durante la prueba.", success);
                        }));
                    }
                }
                catch (Exception ex)
                {
                    Dispatcher.Invoke(new Action(delegate { UpdateStatus("Error durante la prueba de RTMP: " + ex.Message, false); }));
                }
            });
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void UpdateStatus(string message, bool success)
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.Invoke(new Action(delegate { UpdateStatus(message, success); }));
                return;
            }

            TransmissionStatusTextBlock.Text = message;
            TransmissionStatusTextBlock.Foreground = success ? new SolidColorBrush(Colors.LightGreen) : new SolidColorBrush(Colors.OrangeRed);
        }
    }
}
