using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Win32;

namespace UsbIpShared.Console;

/// <summary>
/// 控制台编码初始化。Win7 等旧系统优先 OEM 码页，输出统一走 WriteConsoleW 避免乱码。
/// </summary>
public static class ConsoleEncodingHelper
{
    private const int Win8Build = 9200;
    private const int StdOutputHandle = -11;

    private static bool _initialized;

    public static void Initialize()
    {
        if (_initialized)
        {
            return;
        }

        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

        var consoleCodePage = ResolveConsoleCodePage();
        var encoding = Encoding.GetEncoding((int)consoleCodePage);

        try
        {
            System.Console.InputEncoding = encoding;
            System.Console.OutputEncoding = encoding;
        }
        catch
        {
            // ignored
        }

        _initialized = true;
    }

    public static uint GetOemCodePage() => GetOEMCP();

    public static void WriteToConsole(string text, bool appendNewLine)
    {
        if (OperatingSystem.IsWindows())
        {
            var handle = GetStdHandle(StdOutputHandle);
            if (handle != IntPtr.Zero && handle != new IntPtr(-1))
            {
                var output = appendNewLine ? text + Environment.NewLine : text;
                if (WriteConsoleW(handle, output, (uint)output.Length, out var written, IntPtr.Zero) && written > 0)
                {
                    return;
                }
            }
        }

        if (appendNewLine)
        {
            System.Console.WriteLine(text);
        }
        else
        {
            System.Console.Write(text);
        }
    }

    private static uint ResolveConsoleCodePage()
    {
        if (!OperatingSystem.IsWindows())
        {
            return 65001;
        }

        if (GetOsBuildNumber() < Win8Build)
        {
            return ApplyOemConsoleCodePage();
        }

        const uint utf8CodePage = 65001;

        try
        {
            if (SetConsoleCP(utf8CodePage) && SetConsoleOutputCP(utf8CodePage))
            {
                return utf8CodePage;
            }
        }
        catch
        {
            // fall back to OEM code page
        }

        return ApplyOemConsoleCodePage();
    }

    private static uint ApplyOemConsoleCodePage()
    {
        var oemCodePage = GetOEMCP();
        try
        {
            SetConsoleCP(oemCodePage);
            SetConsoleOutputCP(oemCodePage);
        }
        catch
        {
            // ignored
        }

        return oemCodePage;
    }

    [SupportedOSPlatform("windows")]
    private static int GetOsBuildNumber()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            var buildText = key?.GetValue("CurrentBuildNumber")?.ToString();
            if (int.TryParse(buildText, out var build))
            {
                return build;
            }
        }
        catch
        {
            // ignored
        }

        return Environment.OSVersion.Version.Build;
    }

    [DllImport("kernel32.dll")]
    private static extern uint GetOEMCP();

    [DllImport("kernel32.dll")]
    private static extern bool SetConsoleCP(uint wCodePageID);

    [DllImport("kernel32.dll")]
    private static extern bool SetConsoleOutputCP(uint wCodePageID);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GetStdHandle(int nStdHandle);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool WriteConsoleW(
        IntPtr hConsoleOutput,
        string lpBuffer,
        uint nNumberOfCharsToWrite,
        out uint lpNumberOfCharsWritten,
        IntPtr lpReserved);
}
