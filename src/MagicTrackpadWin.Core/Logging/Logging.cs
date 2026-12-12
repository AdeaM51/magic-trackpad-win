using System.Globalization;
using System.Text;

namespace MagicTrackpadWin.Core.Logging;

public enum LogLevel
{
    Trace = 0,
    Debug = 1,
    Info = 2,
    Warning = 3,
    Error = 4,
}

public sealed record LogEntry(DateTime Timestamp, LogLevel Level, string Category, string Message)
{
    /// <summary>注意かエラーか（画面では色を変えて出す）。</summary>
    public bool IsProblem => Level >= LogLevel.Warning;

    /// <summary>画面の一覧に出す本文（1行にまとめる）。</summary>
    public string OneLine => Message.ReplaceLineEndings(" ");

    public override string ToString() =>
        $"{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{LevelLabel(Level)}] {Category}: {Message}";

    /// <summary>画面の一覧に出す時刻。今日でなければ日付も付ける。</summary>
    public string Clock(DateTime now) =>
        Timestamp.ToString(Timestamp.Date == now.Date ? "HH:mm:ss" : "M/d HH:mm:ss", CultureInfo.InvariantCulture);

    public static string LevelLabel(LogLevel level) => level switch
    {
        LogLevel.Trace => "TRACE",
        LogLevel.Debug => "DEBUG",
        LogLevel.Info => "INFO ",
        LogLevel.Warning => "WARN ",
        LogLevel.Error => "ERROR",
        _ => "?????",
    };
}

/// <summary>アプリ全体で使う最小限のロガー。外部ライブラリに依存しない。</summary>
public interface ILog
{
    bool IsEnabled(LogLevel level);
    void Write(LogLevel level, string category, string message, Exception? exception = null);
}

public static class LogExtensions
{
    public static void Trace(this ILog log, string category, string message) => log.Write(LogLevel.Trace, category, message);
    public static void Debug(this ILog log, string category, string message) => log.Write(LogLevel.Debug, category, message);
    public static void Info(this ILog log, string category, string message) => log.Write(LogLevel.Info, category, message);
    public static void Warn(this ILog log, string category, string message, Exception? ex = null) => log.Write(LogLevel.Warning, category, message, ex);
    public static void Error(this ILog log, string category, string message, Exception? ex = null) => log.Write(LogLevel.Error, category, message, ex);

    internal static string Format(string message, Exception? exception)
    {
        if (exception is null)
        {
            return message;
        }

        var sb = new StringBuilder(message);
        sb.Append(" | ").Append(exception.GetType().Name).Append(": ").Append(exception.Message);
        return sb.ToString();
    }
}

public sealed class NullLog : ILog
{
    public static readonly NullLog Instance = new();
    public bool IsEnabled(LogLevel level) => false;
    public void Write(LogLevel level, string category, string message, Exception? exception = null) { }
}

/// <summary>スレッドセーフな固定長リングバッファ。ログやジェスチャ履歴の表示に使う。</summary>
public sealed class RingBuffer<T>
{
    private readonly T[] _items;
    private readonly object _gate = new();
    private int _next;
    private int _count;

    public RingBuffer(int capacity)
    {
        if (capacity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(capacity));
        }

        _items = new T[capacity];
    }

    public long TotalAdded { get; private set; }

    public void Add(T item)
    {
        lock (_gate)
        {
            _items[_next] = item;
            _next = (_next + 1) % _items.Length;
            if (_count < _items.Length)
            {
                _count++;
            }

            TotalAdded++;
        }
    }

    public IReadOnlyList<T> Snapshot()
    {
        lock (_gate)
        {
            var result = new T[_count];
            int start = (_next - _count + _items.Length) % _items.Length;
            for (int i = 0; i < _count; i++)
            {
                result[i] = _items[(start + i) % _items.Length];
            }

            return result;
        }
    }
}

/// <summary>画面表示用に直近のログをメモリに保持する。</summary>
public sealed class MemoryLog : ILog
{
    public MemoryLog(int capacity) => Entries = new RingBuffer<LogEntry>(capacity);

    public RingBuffer<LogEntry> Entries { get; }

    public bool IsEnabled(LogLevel level) => true;

    public void Write(LogLevel level, string category, string message, Exception? exception = null) =>
        Entries.Add(new LogEntry(DateTime.Now, level, category, LogExtensions.Format(message, exception)));
}

/// <summary>日付ごとのファイルに追記するロガー。古いファイルは保持日数を過ぎたら削除する。</summary>
public sealed class FileLog : ILog, IDisposable
{
    private readonly string _directory;
    private readonly int _retentionDays;
    private readonly object _gate = new();
    private StreamWriter? _writer;
    private DateTime _currentDay;
    private bool _disabled;

    public FileLog(string directory, int retentionDays = 7)
    {
        _directory = directory;
        _retentionDays = retentionDays;
    }

    public string Directory => _directory;

    public bool IsEnabled(LogLevel level) => !_disabled;

    public void Write(LogLevel level, string category, string message, Exception? exception = null)
    {
        if (_disabled)
        {
            return;
        }

        var entry = new LogEntry(DateTime.Now, level, category, LogExtensions.Format(message, exception));
        lock (_gate)
        {
            try
            {
                EnsureWriter(entry.Timestamp.Date);
                _writer!.WriteLine(entry.ToString());
                if (exception is not null && level >= LogLevel.Warning)
                {
                    _writer.WriteLine(exception.ToString());
                }

                _writer.Flush();
            }
            catch (IOException)
            {
                // ログが書けなくてもアプリは止めない（ディスク満杯・権限なしなど）。
                _disabled = true;
            }
            catch (UnauthorizedAccessException)
            {
                _disabled = true;
            }
        }
    }

    private void EnsureWriter(DateTime day)
    {
        if (_writer is not null && day == _currentDay)
        {
            return;
        }

        _writer?.Dispose();
        System.IO.Directory.CreateDirectory(_directory);
        _currentDay = day;
        var path = Path.Combine(_directory, $"app-{day:yyyyMMdd}.log");
        _writer = new StreamWriter(new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite), new UTF8Encoding(false));
        CleanupOldFiles();
    }

    private void CleanupOldFiles()
    {
        try
        {
            foreach (var file in System.IO.Directory.EnumerateFiles(_directory, "app-*.log"))
            {
                if (File.GetLastWriteTime(file) < DateTime.Now.AddDays(-_retentionDays))
                {
                    File.Delete(file);
                }
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _writer?.Dispose();
            _writer = null;
        }
    }
}

/// <summary>複数のロガーへ同時に書き出す。最低レベルは「全般」の画面から変更できる。</summary>
public sealed class CompositeLog : ILog
{
    private readonly ILog[] _targets;

    public CompositeLog(params ILog[] targets) => _targets = targets;

    public LogLevel MinimumLevel { get; set; } = LogLevel.Info;

    public bool IsEnabled(LogLevel level) => level >= MinimumLevel;

    public void Write(LogLevel level, string category, string message, Exception? exception = null)
    {
        if (level < MinimumLevel)
        {
            return;
        }

        foreach (var target in _targets)
        {
            target.Write(level, category, message, exception);
        }
    }
}
