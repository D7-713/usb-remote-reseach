using System.Runtime.Versioning;
using DemoCommon;
using SharedBootstrapResult = UsbIpShared.Bootstrap.BootstrapResult;
using UsbIpShared.Bootstrap;
using UsbIpShared.Configuration;

namespace EdgeNodeDemo.Bootstrap;

/// <summary>
/// EdgeNodeDemo 对共享 USB/IP 边缘节点 bootstrap 的薄封装。
/// </summary>
[SupportedOSPlatform("windows")]
public static class UsbIpNodeBootstrapperWrapper
{
    public static (DemoCommon.BootstrapResult Result, NodeUsbRuntimeOptions? Options) EnsureReady()
    {
        var (sharedResult, options) = UsbIpNodeBootstrapper.EnsureReady(
            appName: "EdgeNodeDemo",
            writeLine: LocalFileLogger.WriteLine);

        return (MapResult(sharedResult), options);
    }

    private static DemoCommon.BootstrapResult MapResult(SharedBootstrapResult result) =>
        result switch
        {
            SharedBootstrapResult.Ready => DemoCommon.BootstrapResult.Ready,
            SharedBootstrapResult.RebootRequired => DemoCommon.BootstrapResult.RebootRequired,
            _ => DemoCommon.BootstrapResult.Failed
        };
}
