namespace UsbIpShared.Abstractions;

public interface IDevicePresenceMonitor
{
    Task<bool> IsDevicePresentAsync(string vendorId, string productId, CancellationToken cancellationToken = default);
}
