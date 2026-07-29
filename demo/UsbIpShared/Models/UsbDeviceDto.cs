using UsbIpShared.Configuration;

namespace UsbIpShared.Models;

public class UsbDeviceDto
{
    public string DeviceId { get; set; } = string.Empty;
    public string BusId { get; set; } = string.Empty;
    public string VendorId { get; set; } = string.Empty;
    public string ProductId { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string NodeIp { get; set; } = string.Empty;
    public UsbIpExportBackend ExportBackend { get; set; } = UsbIpExportBackend.StubV010;
    public DeviceStatus Status { get; set; } = DeviceStatus.Idle;
    public string? AttachedToIp { get; set; }
}
