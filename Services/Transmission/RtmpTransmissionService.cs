using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using pantalla;

namespace pantalla.Services.Transmission
{
    public sealed class RtmpTransmissionOptions
    {
        public RtmpTransmissionOptions()
        {
            TargetFps = 30;
            CaptureWidth = 1920;
            CaptureHeight = 1080;
            AudioDeviceName = string.Empty;
            ObsWebSocketUrl = string.Empty;
            ObsWebSocketPassword = string.Empty;
            ObsSceneName = string.Empty;
            MonitorName = string.Empty;
            AdditionalArguments = string.Empty;
        }

        public string FfmpegPath { get; set; }
        public string RtmpUrl { get; set; }
        public string MonitorName { get; set; }
        public int CaptureWidth { get; set; }
        public int CaptureHeight { get; set; }
        public int TargetFps { get; set; }
        public string AudioDeviceName { get; set; }
        public string ObsWebSocketUrl { get; set; }
        public string ObsWebSocketPassword { get; set; }
        public string ObsSceneName { get; set; }
        public string AdditionalArguments { get; set; }
    }

    public sealed class TransmissionStatusChangedEventArgs : EventArgs
    {
        public TransmissionStatusChangedEventArgs(bool isRunning, string message)
        {
            IsRunning = isRunning;
            Message = message ?? string.Empty;
        }

        public bool IsRunning { get; private set; }
        public string Message { get; private set; }
    }

    public sealed class RtmpTransmissionService : IDisposable
    {
        private readonly object _syncRoot = new object();
        private Process _ffmpegProcess;
        private SimpleWebSocketClient _webSocketClient;
        private bool _isRunning;
        private RtmpTransmissionOptions _currentOptions;

        public event EventHandler<TransmissionStatusChangedEventArgs> StatusChanged;

        public bool IsRunning
        {
            get
            {
                lock (_syncRoot)
                {
                    return _isRunning;
                }
            }
        }

        public void Start(RtmpTransmissionOptions options)
        {
            if (options == null)
            {
                throw new ArgumentNullException("options");
            }

            lock (_syncRoot)
            {
                if (_isRunning)
                {
                    return;
                }

                ValidateOptions(options);
                _currentOptions = options;
                LaunchFfmpeg(options);
                InitializeWebSocket(options);
                _isRunning = true;
                RaiseStatusChanged(true, "Transmisión iniciada");
            }
        }

        public void Stop()
        {
            lock (_syncRoot)
            {
                if (!_isRunning)
                {
                    return;
                }

                TerminateWebSocket();
                TerminateFfmpeg();
                _isRunning = false;
                _currentOptions = null;
                RaiseStatusChanged(false, "Transmisión detenida");
            }
        }

        private static void ValidateOptions(RtmpTransmissionOptions options)
        {
            if (string.IsNullOrEmpty(options.FfmpegPath) || !File.Exists(options.FfmpegPath))
            {
                throw new FileNotFoundException("No se encuentra FFmpeg.", options.FfmpegPath ?? string.Empty);
            }

            if (string.IsNullOrEmpty(options.RtmpUrl))
            {
                throw new ArgumentException("Debe especificar la URL RTMP de destino.", "options");
            }
        }

        private void LaunchFfmpeg(RtmpTransmissionOptions options)
        {
            TerminateFfmpeg();

            string arguments = BuildFfmpegArguments(options);
            var startInfo = new ProcessStartInfo
            {
                FileName = options.FfmpegPath,
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            try
            {
                _ffmpegProcess = new Process();
                _ffmpegProcess.StartInfo = startInfo;
                _ffmpegProcess.EnableRaisingEvents = true;
                _ffmpegProcess.OutputDataReceived += HandleFfmpegData;
                _ffmpegProcess.ErrorDataReceived += HandleFfmpegData;
                _ffmpegProcess.Exited += HandleFfmpegExited;
                _ffmpegProcess.Start();
                _ffmpegProcess.BeginOutputReadLine();
                _ffmpegProcess.BeginErrorReadLine();
                MainWindow.Log(string.Format(CultureInfo.InvariantCulture, "FFmpeg iniciado con argumentos: {0}", arguments));
            }
            catch (Exception ex)
            {
                MainWindow.Log("No se pudo iniciar FFmpeg: " + ex.Message);
                throw;
            }
        }

        private static string BuildFfmpegArguments(RtmpTransmissionOptions options)
        {
            var builder = new StringBuilder();
            builder.AppendFormat(CultureInfo.InvariantCulture, "-f gdigrab -framerate {0} ", options.TargetFps);
            if (!string.IsNullOrEmpty(options.MonitorName))
            {
                builder.AppendFormat(CultureInfo.InvariantCulture, "-i \"desktop\" ");
            }
            else
            {
                builder.Append("-i desktop ");
            }

            builder.Append("-vcodec libx264 -preset veryfast -pix_fmt yuv420p ");
            if (!string.IsNullOrEmpty(options.AudioDeviceName))
            {
                builder.AppendFormat(CultureInfo.InvariantCulture, "-f dshow -i audio=\"{0}\" ", options.AudioDeviceName);
            }

            if (!string.IsNullOrEmpty(options.AdditionalArguments))
            {
                builder.Append(options.AdditionalArguments);
                builder.Append(' ');
            }

            builder.AppendFormat(CultureInfo.InvariantCulture, "-f flv \"{0}\"", options.RtmpUrl);

            return builder.ToString();
        }

        private void InitializeWebSocket(RtmpTransmissionOptions options)
        {
            TerminateWebSocket();
            if (string.IsNullOrEmpty(options.ObsWebSocketUrl))
            {
                return;
            }

            _webSocketClient = new SimpleWebSocketClient(options.ObsWebSocketUrl, options.ObsWebSocketPassword);
            _webSocketClient.ConnectAsync();
            if (!string.IsNullOrEmpty(options.ObsSceneName))
            {
                _webSocketClient.QueueCommand(string.Format(CultureInfo.InvariantCulture, "{{\"request-type\":\"SetCurrentProgramScene\",\"sceneName\":\"{0}\"}}", options.ObsSceneName));
            }
        }

        private void HandleFfmpegData(object sender, DataReceivedEventArgs e)
        {
            if (e == null || string.IsNullOrEmpty(e.Data))
            {
                return;
            }

            MainWindow.Log("FFmpeg: " + e.Data);
        }

        private void HandleFfmpegExited(object sender, EventArgs e)
        {
            lock (_syncRoot)
            {
                if (_ffmpegProcess != null)
                {
                    _ffmpegProcess.OutputDataReceived -= HandleFfmpegData;
                    _ffmpegProcess.ErrorDataReceived -= HandleFfmpegData;
                    _ffmpegProcess.Exited -= HandleFfmpegExited;
                    _ffmpegProcess.Dispose();
                    _ffmpegProcess = null;
                }

                _isRunning = false;
                RaiseStatusChanged(false, "FFmpeg finalizó inesperadamente");
            }
        }

        private void TerminateFfmpeg()
        {
            if (_ffmpegProcess == null)
            {
                return;
            }

            try
            {
                if (!_ffmpegProcess.HasExited)
                {
                    _ffmpegProcess.Kill();
                    _ffmpegProcess.WaitForExit(2000);
                }
            }
            catch
            {
            }
            finally
            {
                _ffmpegProcess.OutputDataReceived -= HandleFfmpegData;
                _ffmpegProcess.ErrorDataReceived -= HandleFfmpegData;
                _ffmpegProcess.Exited -= HandleFfmpegExited;
                _ffmpegProcess.Dispose();
                _ffmpegProcess = null;
            }
        }

        private void TerminateWebSocket()
        {
            if (_webSocketClient == null)
            {
                return;
            }

            try
            {
                _webSocketClient.Dispose();
            }
            catch
            {
            }
            finally
            {
                _webSocketClient = null;
            }
        }

        private void RaiseStatusChanged(bool isRunning, string message)
        {
            var handler = StatusChanged;
            if (handler == null)
            {
                return;
            }

            try
            {
                handler(this, new TransmissionStatusChangedEventArgs(isRunning, message));
            }
            catch
            {
            }
        }

        public void Dispose()
        {
            Stop();
        }
    }

    internal sealed class SimpleWebSocketClient : IDisposable
    {
        private readonly string _endpoint;
        private readonly string _password;
        private bool _disposed;

        public SimpleWebSocketClient(string endpoint, string password)
        {
            _endpoint = endpoint ?? string.Empty;
            _password = password ?? string.Empty;
        }

        public void ConnectAsync()
        {
            ThreadPool.QueueUserWorkItem(_ => SimulateConnection());
        }

        private void SimulateConnection()
        {
            MainWindow.Log(string.Format(CultureInfo.InvariantCulture, "Conectando a OBS WebSocket en {0}", _endpoint));
            Thread.Sleep(250);
            MainWindow.Log("Conexión WebSocket simulada (pendiente de implementación real).");
            if (!string.IsNullOrEmpty(_password))
            {
                MainWindow.Log("Autenticación WebSocket no implementada.");
            }
        }

        public void QueueCommand(string payload)
        {
            if (string.IsNullOrEmpty(payload))
            {
                return;
            }

            MainWindow.Log("OBS Command (pendiente): " + payload);
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            MainWindow.Log("WebSocket simulado finalizado.");
        }
    }
}
