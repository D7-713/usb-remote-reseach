namespace UsbIpShared.Configuration;

public enum NodeBackendKind
{
    UsbIpd,
    UsbIpWinStub
}

public sealed class NodeUsbRuntimeOptions
{
    public const string SectionName = "NodeUsb";

    public NodeBackendKind BackendKind { get; set; }

    /// <summary>导出后端细分类型（含 stub 版本），供导入端选型。</summary>
    public UsbIpExportBackend ExportBackend { get; set; }

    public string ExecutablePath { get; set; } = string.Empty;
    public string ToolsDirectory { get; set; } = string.Empty;
}
