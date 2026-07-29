using UsbIpShared.Models;
using UsbIpShared.Process;

namespace UsbIpShared.Abstractions;

public interface INodeUsbBackend
{
    Task<IReadOnlyList<UsbDeviceDto>> ScanDevicesAsync(CancellationToken cancellationToken = default);
    Task<ProcessResult> BindAsync(string busId, CancellationToken cancellationToken = default);
    Task<ProcessResult> UnbindAsync(string busId, CancellationToken cancellationToken = default);
}
