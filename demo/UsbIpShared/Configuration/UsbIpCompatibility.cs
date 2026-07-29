namespace UsbIpShared.Configuration;

/// <summary>
/// 导出后端 × 导入端 OS → 导入工具包 兼容矩阵。
/// </summary>
public static class UsbIpCompatibility
{
    public const int Win8Build = 9200;
    public const int MinWin10BuildForWin2 = 18362;

    public sealed record ResolveResult(bool Success, UsbIpImportToolBundle? Bundle, string? Error);

    /// <summary>
    /// 由 Node 侧 BackendKind + stub 工具目录映射导出后端。
    /// </summary>
    public static UsbIpExportBackend MapFromNodeOptions(NodeBackendKind backendKind, string? toolsDirectory)
    {
        if (backendKind == NodeBackendKind.UsbIpd)
        {
            return UsbIpExportBackend.UsbIpdWin;
        }

        var dir = (toolsDirectory ?? string.Empty).Replace('\\', '/');
        if (dir.Contains("usbip-win-stub/v0.1.0", StringComparison.OrdinalIgnoreCase) ||
            dir.EndsWith("/v0.1.0", StringComparison.OrdinalIgnoreCase))
        {
            return UsbIpExportBackend.StubV010;
        }

        if (dir.Contains("usbip-win-stub/v0.3.5", StringComparison.OrdinalIgnoreCase) ||
            dir.Contains("/v0.3.5", StringComparison.OrdinalIgnoreCase))
        {
            return UsbIpExportBackend.StubV035;
        }

        // stub 但目录未知时：按保守策略视为 0.1.0（禁止误选 win2 对接老 stub）
        return UsbIpExportBackend.StubV010;
    }

    public static ResolveResult Resolve(UsbIpExportBackend exportBackend, int importOsBuild, bool importIsX64 = true)
    {
        var win7OrBelow = importOsBuild > 0 && importOsBuild < Win8Build;
        var canUseWin2 = importIsX64 && importOsBuild >= MinWin10BuildForWin2;

        switch (exportBackend)
        {
            case UsbIpExportBackend.StubV010:
                // 实测：stub 0.1.0 不能稳定对接 win2；全平台强制 v0.1.0 VHCI
                return new ResolveResult(true, UsbIpImportToolBundle.VhciV010, null);

            case UsbIpExportBackend.StubV035:
                if (win7OrBelow)
                {
                    return new ResolveResult(false, null,
                        "导出端为 usbip-win-stub v0.3.5，当前导入端为 Win7 及以下，不支持。");
                }

                return new ResolveResult(true, UsbIpImportToolBundle.VhciV035, null);

            case UsbIpExportBackend.UsbIpdWin:
                if (win7OrBelow)
                {
                    return new ResolveResult(false, null,
                        "导出端为 usbipd-win，当前导入端为 Win7 及以下，不支持。");
                }

                if (canUseWin2)
                {
                    return new ResolveResult(true, UsbIpImportToolBundle.Win2, null);
                }

                return new ResolveResult(true, UsbIpImportToolBundle.VhciV035, null);

            default:
                return new ResolveResult(false, null, $"未知导出后端：{exportBackend}");
        }
    }

    public static string Describe(UsbIpExportBackend backend) => backend switch
    {
        UsbIpExportBackend.StubV010 => "usbip-win-stub v0.1.0",
        UsbIpExportBackend.StubV035 => "usbip-win-stub v0.3.5",
        UsbIpExportBackend.UsbIpdWin => "usbipd-win",
        _ => backend.ToString()
    };

    public static string Describe(UsbIpImportToolBundle bundle) => bundle switch
    {
        UsbIpImportToolBundle.VhciV010 => "usbip-win-vhci v0.1.0",
        UsbIpImportToolBundle.VhciV035 => "usbip-win-vhci v0.3.5",
        UsbIpImportToolBundle.Win2 => "usbip-win2",
        _ => bundle.ToString()
    };
}
