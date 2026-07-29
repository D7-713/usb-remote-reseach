using UsbIpShared.Configuration;

namespace UsbIpShared.Models;

public class CheckoutResponse
{
    public bool Success { get; set; }
    public string? DeviceId { get; set; }
    /// <summary>边缘节点 IP（仅调度/日志用，业务端不再用于 attach）。</summary>
    public string? NodeIp { get; set; }
    public string? BusId { get; set; }
    /// <summary>Gateway 对业务机可达的中继主机地址。</summary>
    public string? AttachHost { get; set; }
    /// <summary>本会话专用中继端口（业务端 attach 目标）。</summary>
    public int AttachPort { get; set; }
    /// <summary>导出端 USB/IP 后端类型，客户端据此选择兼容的 VHCI 工具包。</summary>
    public UsbIpExportBackend ExportBackend { get; set; } = UsbIpExportBackend.StubV010;
    public string? Message { get; set; }
}
