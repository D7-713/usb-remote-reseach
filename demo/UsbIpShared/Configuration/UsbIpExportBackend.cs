namespace UsbIpShared.Configuration;

/// <summary>
/// 导出端（Node）USB/IP 后端类型，由 Node 启动时确定并上报 Gateway。
/// </summary>
public enum UsbIpExportBackend
{
    /// <summary>usbip-win-stub v0.1.0（典型 Win7）。</summary>
    StubV010 = 0,

    /// <summary>usbip-win-stub v0.3.5（Win8 / 旧 Win10）。</summary>
    StubV035 = 1,

    /// <summary>usbipd-win（Win10 1809+）。</summary>
    UsbIpdWin = 2
}
