using Microsoft.Extensions.Logging;

namespace UsbIpShared.Logging;

public static class UnicodeConsoleLoggingBuilderExtensions
{
    public static ILoggingBuilder AddUnicodeConsole(this ILoggingBuilder builder)
    {
        builder.AddProvider(new UnicodeConsoleLoggerProvider());
        return builder;
    }
}
