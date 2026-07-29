namespace UsbIpShared.Console;

/// <summary>
/// 跨平台安全的控制台输出，Windows 上优先 WriteConsoleW。
/// </summary>
public static class ConsoleWriter
{
    public static void WriteLine(string message) =>
        ConsoleEncodingHelper.WriteToConsole(message, appendNewLine: true);

    public static void Write(string message) =>
        ConsoleEncodingHelper.WriteToConsole(message, appendNewLine: false);
}
