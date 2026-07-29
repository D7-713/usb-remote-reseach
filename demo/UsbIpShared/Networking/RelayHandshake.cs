using System.Text;

namespace UsbIpShared.Networking;

/// <summary>
/// Node → Gateway 隧道注册握手：单行文本 "REGISTER {sessionId}\n"。
/// Gateway 回复 "OK\n" 或 "ERR {message}\n"。
/// </summary>
public static class RelayHandshake
{
    public const string RegisterPrefix = "REGISTER ";
    public const string OkResponse = "OK\n";
    public const string ErrorPrefix = "ERR ";

    public static byte[] EncodeRegister(string sessionId) =>
        Encoding.UTF8.GetBytes($"{RegisterPrefix}{sessionId}\n");

    public static async Task WriteRegisterAsync(Stream stream, string sessionId, CancellationToken cancellationToken)
    {
        var bytes = EncodeRegister(sessionId);
        await stream.WriteAsync(bytes, cancellationToken);
        await stream.FlushAsync(cancellationToken);
    }

    public static async Task WriteOkAsync(Stream stream, CancellationToken cancellationToken)
    {
        var bytes = Encoding.UTF8.GetBytes(OkResponse);
        await stream.WriteAsync(bytes, cancellationToken);
        await stream.FlushAsync(cancellationToken);
    }

    public static async Task WriteErrorAsync(Stream stream, string message, CancellationToken cancellationToken)
    {
        var bytes = Encoding.UTF8.GetBytes($"{ErrorPrefix}{message}\n");
        await stream.WriteAsync(bytes, cancellationToken);
        await stream.FlushAsync(cancellationToken);
    }

    public static async Task<string?> ReadLineAsync(Stream stream, CancellationToken cancellationToken, int maxLength = 512)
    {
        var buffer = new byte[1];
        var sb = new StringBuilder();
        while (sb.Length < maxLength)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(0, 1), cancellationToken);
            if (read == 0)
            {
                return sb.Length == 0 ? null : sb.ToString();
            }

            var ch = (char)buffer[0];
            if (ch == '\n')
            {
                break;
            }

            if (ch != '\r')
            {
                sb.Append(ch);
            }
        }

        return sb.ToString();
    }

    public static bool TryParseRegister(string line, out string sessionId)
    {
        sessionId = string.Empty;
        if (string.IsNullOrWhiteSpace(line) ||
            !line.StartsWith(RegisterPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        sessionId = line[RegisterPrefix.Length..].Trim();
        return !string.IsNullOrWhiteSpace(sessionId);
    }

    public static bool IsOk(string? line) =>
        string.Equals(line?.Trim(), "OK", StringComparison.OrdinalIgnoreCase);
}
