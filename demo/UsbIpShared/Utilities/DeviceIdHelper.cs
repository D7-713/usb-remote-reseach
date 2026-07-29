using System.Security.Cryptography;
using System.Text;

namespace UsbIpShared.Utilities;

public static class DeviceIdHelper
{
    public static string Create(string nodeIp, string busId)
    {
        var input = $"{nodeIp}:{busId}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(hash)[..16].ToLowerInvariant();
    }
}
