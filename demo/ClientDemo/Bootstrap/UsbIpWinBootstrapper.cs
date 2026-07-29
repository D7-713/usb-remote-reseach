using System.Runtime.Versioning;
using DemoCommon;
using SharedBootstrapResult = UsbIpShared.Bootstrap.BootstrapResult;
using UsbIpShared.Bootstrap;
using UsbIpShared.Configuration;

namespace ClientDemo.Bootstrap;

/// <summary>
/// ClientDemo 对共享 USB/IP 客户端 bootstrap 的薄封装。
/// </summary>
[SupportedOSPlatform("windows")]
public static class UsbIpWinBootstrapper
{
    private static readonly UsbIpClientEnvironmentPreparer Preparer =
        new(writeLine: LocalFileLogger.WriteLine);

    public static async Task<(DemoCommon.BootstrapResult Result, string? ExecutablePath, UsbIpImportToolBundle? Bundle)>
        EnsureReadyAsync(UsbIpExportBackend exportBackend)
    {
        var prepared = await Preparer.PrepareAsync("ClientDemo", exportBackend);
        return (MapResult(prepared.Result), prepared.ExecutablePath, prepared.Bundle);
    }

    public static Task RestoreInterruptedDevicesAsync() =>
        Preparer.RestoreInterruptedDevicesAsync();

    [Obsolete("请先选择导出端类型，再调用 EnsureReadyAsync。")]
    public static (DemoCommon.BootstrapResult Result, string? ExecutablePath) EnsureReady()
    {
        var (result, path) = UsbIpClientBootstrapper.EnsureReady(
            "ClientDemo",
            writeLine: LocalFileLogger.WriteLine);
        return (MapResult(result), path);
    }

    private static DemoCommon.BootstrapResult MapResult(SharedBootstrapResult result) =>
        result switch
        {
            SharedBootstrapResult.Ready => DemoCommon.BootstrapResult.Ready,
            SharedBootstrapResult.RebootRequired => DemoCommon.BootstrapResult.RebootRequired,
            _ => DemoCommon.BootstrapResult.Failed
        };
}
