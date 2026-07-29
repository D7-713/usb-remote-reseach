namespace UsbIpShared.Models;

public class ReleaseRequest
{
    public string DeviceId { get; set; } = string.Empty;
    public string ClientIp { get; set; } = string.Empty;
}
