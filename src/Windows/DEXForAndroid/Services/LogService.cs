using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using DEXForAndroid.Models;

namespace DEXForAndroid.Services;

public sealed class LogService
{
    private const int MaxEntries = 1000;
    private readonly ConcurrentQueue<LogEntry> _pendingQueue = new();
    private readonly object _exportLock = new();
    private int _drainScheduled;

    public ObservableCollection<LogEntry> Entries { get; } = [];

    public event Action<LogEntry>? EntryAdded;

    public void Log(LogLevel level, string source, string message)
    {
        if (string.IsNullOrWhiteSpace(message))
            return;

        var entry = new LogEntry
        {
            Timestamp = DateTime.Now,
            Level = level,
            Source = source,
            Message = message.TrimEnd()
        };

        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished)
        {
            lock (_exportLock)
            {
                Entries.Add(entry);
                while (Entries.Count > MaxEntries)
                    Entries.RemoveAt(0);
            }
            EntryAdded?.Invoke(entry);
            return;
        }

        _pendingQueue.Enqueue(entry);

        // Schedule at most one background drain at a time to prevent re-entrant CollectionChanged corruption
        if (Interlocked.CompareExchange(ref _drainScheduled, 1, 0) == 0)
        {
            dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(DrainPendingOnUiThread));
        }
    }

    private void DrainPendingOnUiThread()
    {
        try
        {
            var drainedAny = false;
            lock (_exportLock)
            {
                // Cap per-tick batch size slightly so UI remains snappy under heavy log bursts
                var count = 0;
                while (count < 200 && _pendingQueue.TryDequeue(out var entry))
                {
                    Entries.Add(entry);
                    EntryAdded?.Invoke(entry);
                    drainedAny = true;
                    count++;
                }

                while (Entries.Count > MaxEntries)
                    Entries.RemoveAt(0);
            }

            _ = drainedAny;
        }
        finally
        {
            Interlocked.Exchange(ref _drainScheduled, 0);

            // If new items arrived while draining, schedule another pass
            if (!_pendingQueue.IsEmpty)
            {
                var dispatcher = Application.Current?.Dispatcher;
                if (dispatcher is not null && !dispatcher.HasShutdownStarted && !dispatcher.HasShutdownFinished &&
                    Interlocked.CompareExchange(ref _drainScheduled, 1, 0) == 0)
                {
                    dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(DrainPendingOnUiThread));
                }
            }
        }
    }

    public void Info(string source, string message) => Log(LogLevel.Info, source, message);
    public void Success(string source, string message) => Log(LogLevel.Success, source, message);
    public void Warn(string source, string message) => Log(LogLevel.Warning, source, message);
    public void Error(string source, string message) => Log(LogLevel.Error, source, message);
    public void Process(string source, string message) => Log(LogLevel.Process, source, message);

    public void Clear()
    {
        while (_pendingQueue.TryDequeue(out _)) { }

        void DoClear()
        {
            lock (_exportLock)
            {
                Entries.Clear();
            }
        }

        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
            dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(DoClear));
        else
            DoClear();
    }

    public string ExportText()
    {
        var sb = new StringBuilder();
        lock (_exportLock)
        {
            foreach (var entry in Entries)
                sb.AppendLine(entry.FormattedLine);
        }
        return sb.ToString();
    }
}
