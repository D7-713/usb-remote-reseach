using System.Management;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.ServiceProcess;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using UsbIpShared.Configuration;
using UsbIpShared.Process;

namespace UsbIpShared.Bootstrap;

/// <summary>
/// 在 attach 前按导出端类型选择兼容客户端，并以白名单方式隔离冲突 VHCI。
/// 不删除任何第三方驱动；OrayUSBVHCI 仅临时禁用并在会话结束恢复。
/// </summary>
public sealed class UsbIpClientEnvironmentPreparer
{
    private static readonly string[] UsbIpHardwareIds =
    {
        "ROOT\\USBIP_VHCI",
        "ROOT\\USBSHARE",
        "ROOT\\VHCI_UDE",
        "ROOT\\USBIP_ROOT",
        "ROOT\\USBIP_WIN2\\UDE"
    };

    private const string OrayHardwareId = "ROOT\\ORAYUSBVHCI";
    private readonly ILogger? _logger;
    private readonly Action<string>? _writeLine;
    private readonly HashSet<string> _temporarilyDisabledExternalDevices = new(StringComparer.OrdinalIgnoreCase);

    public UsbIpClientEnvironmentPreparer(ILogger? logger = null, Action<string>? writeLine = null)
    {
        _logger = logger;
        _writeLine = writeLine;
    }

    public sealed record PrepareResult(
        BootstrapResult Result,
        UsbIpImportToolBundle? Bundle,
        string? ExecutablePath,
        string? Error)
    {
        public bool Success => Result == BootstrapResult.Ready &&
                               Bundle.HasValue &&
                               !string.IsNullOrWhiteSpace(ExecutablePath);
    }

    public Task<PrepareResult> PrepareAsync(
        string appName,
        UsbIpExportBackend exportBackend,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!OperatingSystem.IsWindows())
        {
            return Task.FromResult(new PrepareResult(
                BootstrapResult.Failed, null, null, "环境准备器仅支持 Windows。"));
        }

        if (!IsAdministrator())
        {
            return Task.FromResult(new PrepareResult(
                BootstrapResult.Failed, null, null, "环境净化需要管理员权限。"));
        }

        var resolution = UsbIpCompatibility.Resolve(
            exportBackend,
            GetOsBuildNumber(),
            Environment.Is64BitOperatingSystem);
        if (!resolution.Success || resolution.Bundle is null)
        {
            LogError(resolution.Error ?? "无法解析兼容工具包。");
            return Task.FromResult(new PrepareResult(
                BootstrapResult.Failed, null, null, resolution.Error));
        }

        var bundle = resolution.Bundle.Value;
        LogInfo($"导出端={UsbIpCompatibility.Describe(exportBackend)}，选择导入工具={UsbIpCompatibility.Describe(bundle)}。");

        TryDetachKnownClients();
        NormalizeDeviceState(bundle);

        var (result, executablePath) = UsbIpClientBootstrapper.EnsureReady(
            appName,
            bundle,
            _logger,
            _writeLine);

        if (result != BootstrapResult.Ready || string.IsNullOrWhiteSpace(executablePath))
        {
            return Task.FromResult(new PrepareResult(
                result, bundle, executablePath, "目标 USB/IP 客户端环境未就绪。"));
        }

        // 安装可能新建设备节点，再执行一次定向启用与严格校验。
        EnableTargetBundle(bundle);
        if (!UsbIpClientBootstrapper.IsBundleDriverReady(bundle))
        {
            var error = $"CLI 已找到，但未检测到与 {UsbIpCompatibility.Describe(bundle)} 匹配的 VHCI HardwareId。";
            LogError(error);
            return Task.FromResult(new PrepareResult(BootstrapResult.Failed, bundle, null, error));
        }

        var fullPath = Path.GetFullPath(executablePath);
        LogInfo($"客户端环境就绪，使用绝对路径：{fullPath}");
        return Task.FromResult(new PrepareResult(BootstrapResult.Ready, bundle, fullPath, null));
    }

    public Task RestoreInterruptedDevicesAsync(CancellationToken cancellationToken = default)
    {
        foreach (var instanceId in _temporarilyDisabledExternalDevices.ToArray())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (RunPnPUtil($" /enable-device \"{instanceId}\""))
            {
                LogInfo($"已恢复临时禁用设备：{instanceId}");
                _temporarilyDisabledExternalDevices.Remove(instanceId);
            }
        }

        return Task.CompletedTask;
    }

    [SupportedOSPlatform("windows")]
    public string GetDiagnostics(UsbIpImportToolBundle? bundle = null)
    {
        var devices = EnumerateRelevantDevices();
        var deviceText = devices.Count == 0
            ? "none"
            : string.Join(" | ", devices.Select(x =>
                $"{x.InstanceId}[{string.Join(",", x.HardwareIds)}],Enabled={x.IsEnabled}"));
        var services = new[] { "usbip_vhci", "usbip_vhci_ude", "usbip2_ude", "usbip2_filter" }
            .Select(name => $"{name}={GetServiceStatus(name)}");
        var match = bundle.HasValue
            ? $", BundleReady={UsbIpClientBootstrapper.IsBundleDriverReady(bundle.Value)}"
            : string.Empty;
        return $"Devices={deviceText}; Services={string.Join(",", services)}{match}";
    }

    [SupportedOSPlatform("windows")]
    private void NormalizeDeviceState(UsbIpImportToolBundle targetBundle)
    {
        var targetIds = GetTargetHardwareIds(targetBundle);
        foreach (var device in EnumerateRelevantDevices())
        {
            var isOray = device.HardwareIds.Any(x =>
                x.Equals(OrayHardwareId, StringComparison.OrdinalIgnoreCase));
            if (isOray)
            {
                if (device.IsEnabled && RunPnPUtil($" /disable-device \"{device.InstanceId}\""))
                {
                    _temporarilyDisabledExternalDevices.Add(device.InstanceId);
                    LogInfo($"已临时禁用 OrayUSBVHCI：{device.InstanceId}");
                }

                continue;
            }

            var belongsToTarget = device.HardwareIds.Any(hw =>
                targetIds.Contains(hw, StringComparer.OrdinalIgnoreCase));
            var isUsbIp = device.HardwareIds.Any(hw =>
                UsbIpHardwareIds.Contains(hw, StringComparer.OrdinalIgnoreCase));

            if (belongsToTarget)
            {
                if (!device.IsEnabled)
                {
                    RunPnPUtil($" /enable-device \"{device.InstanceId}\"");
                }
            }
            else if (isUsbIp && device.IsEnabled)
            {
                RunPnPUtil($" /disable-device \"{device.InstanceId}\"");
                LogInfo($"已禁用异源 USB/IP VHCI：{device.InstanceId}");
            }
        }
    }

    [SupportedOSPlatform("windows")]
    private void EnableTargetBundle(UsbIpImportToolBundle bundle)
    {
        var targetIds = GetTargetHardwareIds(bundle);
        foreach (var device in EnumerateRelevantDevices().Where(device =>
                     device.HardwareIds.Any(hw =>
                         targetIds.Contains(hw, StringComparer.OrdinalIgnoreCase))))
        {
            if (!device.IsEnabled)
            {
                RunPnPUtil($" /enable-device \"{device.InstanceId}\"");
            }
        }
    }

    private static string[] GetTargetHardwareIds(UsbIpImportToolBundle bundle) => bundle switch
    {
        UsbIpImportToolBundle.VhciV010 => new[] { "ROOT\\USBIP_VHCI", "ROOT\\USBSHARE" },
        UsbIpImportToolBundle.VhciV035 => new[] { "ROOT\\VHCI_UDE", "ROOT\\USBIP_ROOT" },
        UsbIpImportToolBundle.Win2 => new[] { "ROOT\\USBIP_WIN2\\UDE" },
        _ => Array.Empty<string>()
    };

    private void TryDetachKnownClients()
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "tools", "usbip-win-vhci", "v0.1.0", "usbip.exe"),
            Path.Combine(AppContext.BaseDirectory, "tools", "usbip-win-vhci", "v0.3.5", "usbip.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "USBip", "usbip.exe")
        };

        var knownExecutables = candidates
            .Where(File.Exists)
            .Select(Path.GetFullPath)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        foreach (var process in System.Diagnostics.Process.GetProcessesByName("usbip"))
        {
            try
            {
                var path = process.MainModule?.FileName;
                if (path is not null &&
                    knownExecutables.Contains(Path.GetFullPath(path), StringComparer.OrdinalIgnoreCase))
                {
                    process.Kill(entireProcessTree: true);
                    process.WaitForExit(5000);
                    LogInfo($"已停止旧 USB/IP attach 进程：{path} (PID={process.Id})");
                }
            }
            catch
            {
                // 进程可能刚好退出或无法读取模块路径，后续驱动切换会继续严格校验。
            }
            finally
            {
                process.Dispose();
            }
        }

        foreach (var executable in knownExecutables)
        {
            NativeProcess.TryRun(
                executable,
                "detach -a",
                out _,
                out _,
                Path.GetDirectoryName(executable));
        }
    }

    [SupportedOSPlatform("windows")]
    private static IReadOnlyList<DeviceRecord> EnumerateRelevantDevices()
    {
        var result = new List<DeviceRecord>();
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT PNPDeviceID, HardwareID, ConfigManagerErrorCode FROM Win32_PnPEntity WHERE PNPDeviceID IS NOT NULL");
            foreach (ManagementObject item in searcher.Get())
            {
                var instanceId = item["PNPDeviceID"]?.ToString();
                var hardwareIds = item["HardwareID"] as string[] ?? Array.Empty<string>();
                if (string.IsNullOrWhiteSpace(instanceId) ||
                    !hardwareIds.Any(hw =>
                        UsbIpHardwareIds.Contains(hw, StringComparer.OrdinalIgnoreCase) ||
                        hw.Equals(OrayHardwareId, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                var errorCode = Convert.ToUInt32(item["ConfigManagerErrorCode"] ?? 0u);
                result.Add(new DeviceRecord(instanceId, hardwareIds, errorCode == 0));
            }
        }
        catch
        {
            // 严格校验阶段会报告目标驱动不存在。
        }

        return result;
    }

    [SupportedOSPlatform("windows")]
    private static bool IsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    [SupportedOSPlatform("windows")]
    private static int GetOsBuildNumber()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(
                @"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            return int.TryParse(key?.GetValue("CurrentBuildNumber")?.ToString(), out var build)
                ? build
                : Environment.OSVersion.Version.Build;
        }
        catch
        {
            return Environment.OSVersion.Version.Build;
        }
    }

    private static bool RunPnPUtil(string arguments) =>
        NativeProcess.TryRun("pnputil.exe", arguments.TrimStart(), out _, out var exitCode) &&
        exitCode == 0;

    [SupportedOSPlatform("windows")]
    private static string GetServiceStatus(string serviceName)
    {
        try
        {
            using var service = new ServiceController(serviceName);
            return service.Status.ToString();
        }
        catch
        {
            return "NotInstalled";
        }
    }

    private void LogInfo(string message)
    {
        _logger?.LogInformation("{Message}", message);
        _writeLine?.Invoke(message);
    }

    private void LogError(string message)
    {
        _logger?.LogError("{Message}", message);
        _writeLine?.Invoke($"错误：{message}");
    }

    private sealed record DeviceRecord(string InstanceId, string[] HardwareIds, bool IsEnabled);
}
