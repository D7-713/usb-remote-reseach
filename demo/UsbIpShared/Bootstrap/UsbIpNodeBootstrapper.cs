using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.Versioning;
using System.Security.Cryptography.X509Certificates;
using System.Security.Principal;
using System.ServiceProcess;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using UsbIpShared.Configuration;
using UsbIpShared.Process;

namespace UsbIpShared.Bootstrap;

/// <summary>
/// Windows 边缘节点 USB/IP 导出环境准备：
/// 按 OS build 自动选择 usbip-win-stub（Win7/Win8）或 usbipd-win（Win10 1809+）路径。
/// </summary>
[SupportedOSPlatform("windows")]
public static class UsbIpNodeBootstrapper
{
    private const string ToolsDirName = "tools";
    private const string StubV010SubDir = "usbip-win-stub/v0.1.0";
    private const string StubV035SubDir = "usbip-win-stub/v0.3.5";
    private const string MsiFileName = "usbipd-win_5.3.0_x64.msi";
    private const string UsbIpExeName = "usbip.exe";
    private const string UsbIpdExeName = "usbipd.exe";
    private const string PfxFileName = "usbip_test.pfx";
    private const string PfxPassword = "usbip";
    private const string UsbIpTestCertSubject = "USBIP Test";
    private const string UsbIpdServiceName = "usbipd";
    private const int Win8Build = 9200;
    private const int MinBuildForUsbIpd = 17763;
    private const int MsiSuccessRebootRequired = 3010;
    private const int UsbIpPort = 3240;

    public static (BootstrapResult Result, NodeUsbRuntimeOptions? Options) EnsureReady(
        string appName,
        ILogger? logger = null,
        Action<string>? writeLine = null)
    {
        var log = new BootstrapLogger(logger, writeLine);

        if (!OperatingSystem.IsWindows())
        {
            log.Error($"{appName} 仅支持 Windows。");
            return (BootstrapResult.Failed, null);
        }

        if (!IsRunningAsAdministrator())
        {
            log.Error($"USB/IP 边缘节点环境准备需要管理员权限，请以管理员身份运行 {appName}。");
            return (BootstrapResult.Failed, null);
        }

        var build = GetOsBuildNumber();

        if (build < Win8Build)
        {
            log.Info("检测到 Win7 及以下系统，将使用 usbip-win-stub v0.1.0 路径。");
            return EnsureStubReady(appName, log, StubV010SubDir);
        }

        if (build < MinBuildForUsbIpd)
        {
            log.Info("检测到 Win8/Win8.1/Win10 旧版系统，将使用 usbip-win-stub v0.3.5 路径。");
            return EnsureStubReady(appName, log, StubV035SubDir);
        }

        log.Info($"检测到系统 build {build}，将使用 usbipd-win 路径。");
        return EnsureUsbIpdWinReady(appName, log);
    }

    private static (BootstrapResult Result, NodeUsbRuntimeOptions? Options) EnsureStubReady(
        string appName,
        BootstrapLogger log,
        string subDir)
    {
        var toolsDir = Path.Combine(AppContext.BaseDirectory, ToolsDirName, subDir);
        var usbipExe = Path.Combine(toolsDir, UsbIpExeName);
        var usbipdExe = Path.Combine(toolsDir, UsbIpdExeName);
        var pfxPath = Path.Combine(toolsDir, PfxFileName);

        if (!File.Exists(usbipExe))
        {
            log.Error($"未找到 usbip CLI：{usbipExe}");
            return (BootstrapResult.Failed, null);
        }

        if (!File.Exists(usbipdExe))
        {
            log.Error($"未找到 usbipd 守护进程：{usbipdExe}");
            return (BootstrapResult.Failed, null);
        }

        if (!File.Exists(pfxPath))
        {
            log.Error($"未找到测试证书：{pfxPath}");
            return (BootstrapResult.Failed, null);
        }

        if (!EnsureCertificateInstalled(pfxPath, log))
        {
            return (BootstrapResult.Failed, null);
        }

        if (!IsTestSigningEnabled())
        {
            log.Info("测试签名模式未开启，正在启用…");
            if (!EnableTestSigning(log))
            {
                return (BootstrapResult.Failed, null);
            }

            log.Warn($"usbip-win-stub 环境准备已完成，需要重启计算机后生效。请重启后重新启动 {appName}。");
            return (BootstrapResult.RebootRequired, null);
        }

        log.Info("stub 驱动将在 bind 设备时加载，无需预装。");

        if (!EnsureStubDaemonRunning(usbipdExe, toolsDir, log))
        {
            return (BootstrapResult.Failed, null);
        }

        if (!ValidateStubCli(usbipExe, toolsDir, log))
        {
            return (BootstrapResult.Failed, null);
        }

        PrependToPath(toolsDir);
        log.Info($"usbip-win-stub 环境已就绪：{usbipExe}");

        return (BootstrapResult.Ready, new NodeUsbRuntimeOptions
        {
            BackendKind = NodeBackendKind.UsbIpWinStub,
            ExportBackend = subDir.Equals(StubV010SubDir, StringComparison.OrdinalIgnoreCase)
                ? UsbIpExportBackend.StubV010
                : UsbIpExportBackend.StubV035,
            ExecutablePath = usbipExe,
            ToolsDirectory = toolsDir
        });
    }

    private static (BootstrapResult Result, NodeUsbRuntimeOptions? Options) EnsureUsbIpdWinReady(
        string appName,
        BootstrapLogger log)
    {
        var msiPath = Path.Combine(AppContext.BaseDirectory, ToolsDirName, MsiFileName);
        if (!IsUsbIpdInstalled() && !File.Exists(msiPath))
        {
            log.Error($"未检测到 usbipd-win，且内置 MSI 不存在：{msiPath}");
            return (BootstrapResult.Failed, null);
        }

        if (!IsUsbIpdInstalled())
        {
            log.Info($"未检测到 usbipd-win，开始静默安装：{msiPath}");
            var installResult = RunSilentInstall(msiPath, log);
            if (installResult == BootstrapResult.RebootRequired)
            {
                log.Warn("usbipd-win 安装完成，但需要重启计算机后才能生效。请重启后重新启动程序。");
                return (BootstrapResult.RebootRequired, null);
            }

            if (installResult == BootstrapResult.Failed)
            {
                return (BootstrapResult.Failed, null);
            }
        }
        else
        {
            log.Info("usbipd-win 已安装，跳过 MSI 安装。");
        }

        if (!EnsureUsbIpdServiceRunning(log))
        {
            return (BootstrapResult.Failed, null);
        }

        var executablePath = ResolveUsbIpdPath(log);
        if (executablePath is null)
        {
            log.Error("无法解析 usbipd.exe 路径。");
            return (BootstrapResult.Failed, null);
        }

        var toolsDirectory = Path.GetDirectoryName(executablePath)!;
        PrependToPath(toolsDirectory);
        log.Info($"usbipd.exe 已就绪：{executablePath}");

        return (BootstrapResult.Ready, new NodeUsbRuntimeOptions
        {
            BackendKind = NodeBackendKind.UsbIpd,
            ExportBackend = UsbIpExportBackend.UsbIpdWin,
            ExecutablePath = executablePath,
            ToolsDirectory = toolsDirectory
        });
    }

    private static int GetOsBuildNumber()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            var buildText = key?.GetValue("CurrentBuildNumber")?.ToString();
            return int.TryParse(buildText, out var build) ? build : 0;
        }
        catch
        {
            return 0;
        }
    }

    private static bool IsRunningAsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var principal = new WindowsPrincipal(identity);
        return principal.IsInRole(WindowsBuiltInRole.Administrator);
    }

    private static bool EnsureCertificateInstalled(string pfxPath, BootstrapLogger log)
    {
        try
        {
            using var cert = new X509Certificate2(
                pfxPath,
                PfxPassword,
                X509KeyStorageFlags.MachineKeySet | X509KeyStorageFlags.PersistKeySet);

            if (!cert.Subject.Contains(UsbIpTestCertSubject, StringComparison.OrdinalIgnoreCase))
            {
                log.Warn($"证书主题与预期不符：{cert.Subject}");
            }

            var rootInstalled = IsCertInStore(StoreName.Root, cert);
            var publisherInstalled = IsCertInStore(StoreName.TrustedPublisher, cert);

            if (rootInstalled && publisherInstalled)
            {
                log.Info("USBIP 测试证书已安装，跳过导入。");
                return true;
            }

            log.Info("正在导入 USBIP 测试证书到本地计算机存储…");
            if (!rootInstalled)
            {
                ImportCertToStore(StoreName.Root, cert);
            }

            if (!publisherInstalled)
            {
                ImportCertToStore(StoreName.TrustedPublisher, cert);
            }

            log.Info("USBIP 测试证书导入完成。");
            return true;
        }
        catch (Exception ex)
        {
            log.Error($"导入 USBIP 测试证书失败：{ex.Message}");
            return false;
        }
    }

    private static bool IsCertInStore(StoreName storeName, X509Certificate2 cert)
    {
        using var store = new X509Store(storeName, StoreLocation.LocalMachine);
        store.Open(OpenFlags.ReadOnly);
        return store.Certificates
            .Find(X509FindType.FindByThumbprint, cert.Thumbprint, validOnly: false)
            .Count > 0;
    }

    private static void ImportCertToStore(StoreName storeName, X509Certificate2 cert)
    {
        using var store = new X509Store(storeName, StoreLocation.LocalMachine);
        store.Open(OpenFlags.ReadWrite);
        if (store.Certificates.Find(X509FindType.FindByThumbprint, cert.Thumbprint, validOnly: false).Count == 0)
        {
            store.Add(cert);
        }
    }

    private static bool IsTestSigningEnabled()
    {
        if (!NativeProcess.TryRun("bcdedit", "/enum {current}", out var output, out _))
        {
            return false;
        }

        foreach (var line in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith("testsigning", StringComparison.OrdinalIgnoreCase))
            {
                return trimmed.Contains("Yes", StringComparison.OrdinalIgnoreCase);
            }
        }

        return false;
    }

    private static bool EnableTestSigning(BootstrapLogger log)
    {
        if (!NativeProcess.TryRun("bcdedit", "/set testsigning on", out _, out var exitCode))
        {
            log.Error("执行 bcdedit 失败，请确认 Secure Boot 已关闭且以管理员身份运行。");
            return false;
        }

        if (exitCode != 0)
        {
            log.Error($"启用测试签名失败，bcdedit 退出码={exitCode}。若启用了 Secure Boot，请先在 BIOS 中关闭。");
            return false;
        }

        return true;
    }

    private static bool EnsureStubDaemonRunning(string usbipdExe, string toolsDir, BootstrapLogger log)
    {
        if (IsUsbIpPortListening())
        {
            log.Info($"USB/IP 端口 {UsbIpPort} 已在监听，跳过启动 usbipd 守护进程。");
            return true;
        }

        log.Info($"启动 usbipd 守护进程：{usbipdExe} -d -4");
        try
        {
            var process = new global::System.Diagnostics.Process
            {
                StartInfo = new global::System.Diagnostics.ProcessStartInfo
                {
                    FileName = usbipdExe,
                    Arguments = "-d -4",
                    WorkingDirectory = toolsDir,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };

            process.Start();

            for (var i = 0; i < 10; i++)
            {
                Thread.Sleep(500);
                if (IsUsbIpPortListening())
                {
                    log.Info("usbipd 守护进程已启动，3240 端口正在监听。");
                    return true;
                }
            }

            log.Error("usbipd 守护进程启动后 3240 端口仍未监听。");
            return false;
        }
        catch (Exception ex)
        {
            log.Error($"启动 usbipd 守护进程失败：{ex.Message}");
            return false;
        }
    }

    private static bool IsUsbIpPortListening()
    {
        try
        {
            var properties = IPGlobalProperties.GetIPGlobalProperties();
            return properties.GetActiveTcpListeners().Any(endpoint => endpoint.Port == UsbIpPort);
        }
        catch
        {
            return false;
        }
    }

    private static bool ValidateStubCli(string usbipExe, string toolsDir, BootstrapLogger log)
    {
        foreach (var arguments in new[] { "list -l", "list" })
        {
            if (!NativeProcess.TryRun(usbipExe, arguments, out var output, out var exitCode, toolsDir))
            {
                continue;
            }

            if (exitCode == 0)
            {
                log.Info($"usbip CLI 验证通过（{arguments}）。");
                return true;
            }

            log.Warn($"usbip {arguments} 失败，退出码={exitCode}，输出={output.Trim()}");
        }

        log.Error("usbip list 验证失败，无法确认 stub CLI。");
        return false;
    }

    private static bool IsUsbIpdInstalled()
    {
        if (ServiceExists(UsbIpdServiceName))
        {
            return true;
        }

        return ResolveUsbIpdPath(null) is not null;
    }

    private static bool ServiceExists(string serviceName)
    {
        try
        {
            return ServiceController.GetServices()
                .Any(s => s.ServiceName.Equals(serviceName, StringComparison.OrdinalIgnoreCase));
        }
        catch
        {
            return false;
        }
    }

    private static BootstrapResult RunSilentInstall(string msiPath, BootstrapLogger log)
    {
        var logPath = Path.Combine(Path.GetTempPath(), "usbipd-install.log");
        var arguments = $"/i \"{msiPath}\" /qn /norestart /l*v \"{logPath}\"";

        try
        {
            using var process = new global::System.Diagnostics.Process
            {
                StartInfo = new global::System.Diagnostics.ProcessStartInfo
                {
                    FileName = "msiexec",
                    Arguments = arguments,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };

            process.Start();
            process.WaitForExit();
            var exitCode = process.ExitCode;

            if (exitCode == 0)
            {
                log.Info("usbipd-win 静默安装成功。");
                return BootstrapResult.Ready;
            }

            if (exitCode == MsiSuccessRebootRequired)
            {
                return BootstrapResult.RebootRequired;
            }

            log.Error($"usbipd-win 安装失败，退出码={exitCode}，日志={logPath}");
            return BootstrapResult.Failed;
        }
        catch (Exception ex)
        {
            log.Error($"usbipd-win 静默安装异常：{ex.Message}");
            return BootstrapResult.Failed;
        }
    }

    private static bool EnsureUsbIpdServiceRunning(BootstrapLogger log)
    {
        if (!ServiceExists(UsbIpdServiceName))
        {
            log.Warn("usbipd 服务尚未注册，可能需重启后才会出现。");
            return true;
        }

        try
        {
            using var service = new ServiceController(UsbIpdServiceName);
            if (service.Status == ServiceControllerStatus.Running)
            {
                return true;
            }

            if (service.Status == ServiceControllerStatus.StartPending)
            {
                service.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(30));
                return service.Status == ServiceControllerStatus.Running;
            }

            service.Start();
            service.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(30));
            log.Info("usbipd 服务已启动。");
            return service.Status == ServiceControllerStatus.Running;
        }
        catch (Exception ex)
        {
            log.Warn($"启动 usbipd 服务失败，将尝试直接调用 CLI：{ex.Message}");
            return true;
        }
    }

    private static string? ResolveUsbIpdPath(BootstrapLogger? log)
    {
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var candidates = new[]
        {
            Path.Combine(programFiles, "usbipd-win", UsbIpdExeName),
            Path.Combine(programFiles, "usbipd", UsbIpdExeName)
        };

        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        try
        {
            if (!NativeProcess.TryRun("where", UsbIpdExeName, out var output, out var exitCode))
            {
                return null;
            }

            if (exitCode == 0)
            {
                var firstLine = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(firstLine) && File.Exists(firstLine))
                {
                    return firstLine;
                }
            }
        }
        catch
        {
            // ignored
        }

        return null;
    }

    private static void PrependToPath(string directory)
    {
        var currentPath = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        var paths = currentPath.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (!paths.Contains(directory, StringComparer.OrdinalIgnoreCase))
        {
            Environment.SetEnvironmentVariable("PATH", $"{directory};{currentPath}");
        }
    }

    private sealed class BootstrapLogger
    {
        private readonly ILogger? _logger;
        private readonly Action<string>? _writeLine;

        public BootstrapLogger(ILogger? logger, Action<string>? writeLine)
        {
            _logger = logger;
            _writeLine = writeLine;
        }

        public void Info(string message)
        {
            _writeLine?.Invoke(message);
            _logger?.LogInformation("{Message}", message);
        }

        public void Warn(string message)
        {
            _writeLine?.Invoke(message);
            _logger?.LogWarning("{Message}", message);
        }

        public void Error(string message)
        {
            _writeLine?.Invoke(message);
            _logger?.LogError("{Message}", message);
        }
    }
}
