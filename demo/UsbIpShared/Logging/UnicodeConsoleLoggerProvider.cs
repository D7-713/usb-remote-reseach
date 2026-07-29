using Microsoft.Extensions.Logging;
using UsbIpShared.Console;

namespace UsbIpShared.Logging;

public sealed class UnicodeConsoleLoggerProvider : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new UnicodeConsoleLogger(categoryName);

    public void Dispose()
    {
    }

    private sealed class UnicodeConsoleLogger : ILogger
    {
        private readonly string _categoryName;

        public UnicodeConsoleLogger(string categoryName)
        {
            _categoryName = categoryName;
        }

        public IDisposable BeginScope<TState>(TState state) where TState : notnull => EmptyScope.Instance;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
            {
                return;
            }

            var message = formatter(state, exception);
            if (string.IsNullOrEmpty(message) && exception is null)
            {
                return;
            }

            var prefix = logLevel switch
            {
                LogLevel.Trace => "trce",
                LogLevel.Debug => "dbug",
                LogLevel.Information => "info",
                LogLevel.Warning => "warn",
                LogLevel.Error => "fail",
                LogLevel.Critical => "crit",
                _ => "none"
            };

            ConsoleWriter.WriteLine($"{prefix}: {_categoryName}[{eventId.Id}]");
            if (!string.IsNullOrEmpty(message))
            {
                ConsoleWriter.WriteLine($"      {message}");
            }

            if (exception is not null)
            {
                ConsoleWriter.WriteLine(exception.ToString());
            }
        }

        private sealed class EmptyScope : IDisposable
        {
            public static EmptyScope Instance { get; } = new();

            public void Dispose()
            {
            }
        }
    }
}
