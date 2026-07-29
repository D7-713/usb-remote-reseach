using System.Text;
using UsbIpShared.Console;

namespace DemoCommon;

public static class ProcessOutputDecoder
{
    public static string Decode(byte[] data)
    {
        if (data.Length == 0)
        {
            return string.Empty;
        }

        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

        if (data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF)
        {
            return Encoding.UTF8.GetString(data, 3, data.Length - 3);
        }

        var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
        try
        {
            return utf8.GetString(data);
        }
        catch (DecoderFallbackException)
        {
            // Native Windows CLI tools may emit OEM/ANSI bytes when UTF-8 is invalid.
        }

        if (OperatingSystem.IsWindows())
        {
            foreach (var codePage in new[] { GetOemCodePage(), GetAnsiCodePage() })
            {
                if (codePage is > 0 and <= 65535)
                {
                    try
                    {
                        return Encoding.GetEncoding(codePage).GetString(data);
                    }
                    catch
                    {
                        // try next
                    }
                }
            }
        }

        return Encoding.UTF8.GetString(data);
    }

    private static int GetOemCodePage()
    {
        if (!OperatingSystem.IsWindows())
        {
            return 0;
        }

        try
        {
            return (int)ConsoleEncodingHelper.GetOemCodePage();
        }
        catch
        {
            return 0;
        }
    }

    private static int GetAnsiCodePage()
    {
        if (!OperatingSystem.IsWindows())
        {
            return 0;
        }

        try
        {
            return System.Globalization.CultureInfo.CurrentCulture.TextInfo.ANSICodePage;
        }
        catch
        {
            return 0;
        }
    }
}
