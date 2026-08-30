using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace LSCore.TestKit.Logging;

/// <summary>
/// An <see cref="ILoggerProvider"/> that records everything written through it, so a test can
/// assert what was logged -- and, just as often, that nothing was.
///
/// <para>
/// Several LSCore behaviours are only observable in the log: the exception middleware logs the
/// 500 path and stays silent on the four mapped status codes, and the userpass manager logs a
/// warning when it meets a plain BCrypt hash. Both are worth asserting.
/// </para>
/// </summary>
public sealed class CapturingLoggerProvider : ILoggerProvider
{
	private readonly ConcurrentQueue<LogEntry> _entries = new();

	public IReadOnlyCollection<LogEntry> Entries => _entries;

	public IEnumerable<LogEntry> For(string category) =>
		_entries.Where(x => x.Category == category);

	public IEnumerable<LogEntry> For<T>() => For(typeof(T).FullName!.Replace('+', '.'));

	public IEnumerable<LogEntry> AtLeast(LogLevel level) => _entries.Where(x => x.Level >= level);

	public void Clear() => _entries.Clear();

	public ILogger CreateLogger(string categoryName) => new CapturingLogger(categoryName, _entries);

	public void Dispose() { }

	private sealed class CapturingLogger(string category, ConcurrentQueue<LogEntry> entries)
		: ILogger
	{
		public IDisposable BeginScope<TState>(TState state)
			where TState : notnull => NullScope.Instance;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(
			LogLevel logLevel,
			EventId eventId,
			TState state,
			Exception? exception,
			Func<TState, Exception?, string> formatter
		) =>
			entries.Enqueue(
				new LogEntry(category, logLevel, eventId, formatter(state, exception), exception)
			);
	}

	private sealed class NullScope : IDisposable
	{
		public static readonly NullScope Instance = new();

		public void Dispose() { }
	}
}

public sealed record LogEntry(
	string Category,
	LogLevel Level,
	EventId EventId,
	string Message,
	Exception? Exception
);
