namespace UsbIpShared.Configuration;

/// <summary>
/// 导入端（Client）应启用的工具/驱动包。
/// </summary>
public enum UsbIpImportToolBundle
{
    /// <summary>tools/usbip-win-vhci/v0.1.0 WDM。</summary>
    VhciV010 = 0,

    /// <summary>tools/usbip-win-vhci/v0.3.5。</summary>
    VhciV035 = 1,

    /// <summary>usbip-win2（WHQL UDE）。</summary>
    Win2 = 2
}
