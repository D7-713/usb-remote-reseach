using System.Text;
using UsbIpShared.Console;

namespace DemoCommon;

public static class LocalFileLogger
{
    private static readonly object Sync = new();
    private static StreamWriter? _writer;
    private static string? _logPath;

    public static string? LogFilePath => _logPath;

    public static void Initialize(string appName)
    {
        lock (Sync)
        {
            if (_writer is not null)
            {
                return;
            }

            var logDir = Path.Combine(AppContext.BaseDirectory, "logs");
            Directory.CreateDirectory(logDir);
            _logPath = Path.Combine(logDir, $"{appName}-{DateTime.Now:yyyyMMdd}.log");
            _writer = new StreamWriter(_logPath, append: true, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true))
            {
                AutoFlush = true
            };

            WriteInternal($"========== 启动 {appName} {DateTime.Now:yyyy-MM-dd HH:mm:ss} ==========");
            WriteInternal($"工作目录: {Environment.CurrentDirectory}");
            WriteInternal($"程序目录: {AppContext.BaseDirectory}");
            WriteInternal($"日志文件: {_logPath}");
            WriteLine($"日志文件: {_logPath}");
        }
    }

    public static void WriteLine(string message)
    {
        ConsoleWriter.WriteLine(message);
        WriteInternal(message);
    }

    public static void Write(string message)
    {
        ConsoleWriter.Write(message);
        WriteInternal(message, appendNewLine: false);
    }

    public static void Error(string message, Exception? exception = null)
    {
        WriteLine($"[ERROR] {message}");
        if (exception is not null)
        {
            WriteLine(exception.ToString());
        }
    }

    public static void PauseBeforeExit()
    {
        WriteLine(string.Empty);
        WriteLine("按任意键退出…");
        try
        {
            Console.ReadKey(intercept: true);
        }
        catch
        {
            // 控制台不可用时忽略
        }

        WriteLine(string.Empty);
    }

    public static void Shutdown(int exitCode)
    {
        lock (Sync)
        {
            WriteInternal($"========== 退出，代码={exitCode} {DateTime.Now:yyyy-MM-dd HH:mm:ss} ==========");
            _writer?.Dispose();
            _writer = null;
        }
    }

    private static void WriteInternal(string message, bool appendNewLine = true)
    {
        if (_writer is null)
        {
            return;
        }

        lock (Sync)
        {
            var line = $"[{DateTime.Now:HH:mm:ss.fff}] {message}";
            if (appendNewLine)
            {
                _writer.WriteLine(line);
            }
            else
            {
                _writer.Write(line);
            }
        }
    }
}
