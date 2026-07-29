using UsbIpShared.Configuration;

namespace UsbIpShared.Models;

public class NodeRegistration
{
    public string NodeIp { get; set; } = string.Empty;
    public string Platform { get; set; } = string.Empty;
    public UsbIpExportBackend ExportBackend { get; set; } = UsbIpExportBackend.StubV010;
    public List<UsbDeviceDto> Devices { get; set; } = new();
}
