using System;
using System.Collections.Concurrent;
using System.IO;
using System.Text;
using System.Threading;

namespace ThesisExperiment.Telemetry
{
    /// <summary>
    /// Asynchronous lock-free background file writer for JSONL telemetry records.
    /// Ensures disk writes never block the VR render/main thread.
    /// </summary>
    public sealed class TelemetryLogWriter : IDisposable
    {
        private readonly string _filePath;
        private readonly ConcurrentQueue<string> _queue = new ConcurrentQueue<string>();
        private readonly AutoResetEvent _signal = new AutoResetEvent(false);
        private readonly Thread _workerThread;
        private volatile bool _disposed;

        public string FilePath => _filePath;

        public TelemetryLogWriter(string directoryPath, string sessionId)
        {
            Directory.CreateDirectory(directoryPath);
            _filePath = Path.Combine(directoryPath, $"session_{sessionId}.jsonl");

            _workerThread = new Thread(ProcessQueue)
            {
                IsBackground = true,
                Name = "ThesisTelemetryWriter"
            };
            _workerThread.Start();
        }

        public void EnqueueLine(string jsonLine)
        {
            if (_disposed || string.IsNullOrEmpty(jsonLine)) return;
            _queue.Enqueue(jsonLine);
            _signal.Set();
        }

        private void ProcessQueue()
        {
            using var stream = new FileStream(_filePath, FileMode.Append, FileAccess.Write, FileShare.Read);
            using var writer = new StreamWriter(stream, new UTF8Encoding(false));

            while (!_disposed || !_queue.IsEmpty)
            {
                while (_queue.TryDequeue(out string line))
                {
                    writer.WriteLine(line);
                }

                writer.Flush();

                if (!_disposed)
                {
                    _signal.WaitOne(250);
                }
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _signal.Set();
            if (_workerThread.IsAlive)
            {
                _workerThread.Join(1500);
            }
            _signal.Dispose();
        }
    }
}
