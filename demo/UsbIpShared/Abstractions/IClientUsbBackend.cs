using UsbIpShared.Process;

namespace UsbIpShared.Abstractions;

public interface IClientUsbBackend
{
    string UsbIpExecutablePath { get; }

    /// <summary>设置由环境准备器返回的绝对 CLI 路径。</summary>
    void ConfigureExecutablePath(string executablePath);

    /// <summary>
    /// Attach 远程设备。host/port 指向 Gateway 中继端点（非边缘节点）。
    /// </summary>
    Task<ProcessResult> AttachAsync(
        string host,
        string busId,
        int tcpPort,
        CancellationToken cancellationToken = default);

    Task<ProcessResult> DetachAsync(string? port = null, CancellationToken cancellationToken = default);
}
