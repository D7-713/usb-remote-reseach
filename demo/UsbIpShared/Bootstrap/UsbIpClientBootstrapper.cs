using System.Diagnostics;
using System.Management;
using System.Runtime.Versioning;
using System.Security.Cryptography.X509Certificates;
using System.Security.Principal;
using System.ServiceProcess;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using UsbIpShared.Process;

namespace UsbIpShared.Bootstrap;

/// <summary>
/// Windows 业务端 USB/IP 客户端环境准备：
/// 按 OS build 自动选择 usbip-win2（WHQL）、usbip-win（0.3.x）或 usbip-win v0.1.0（WDM）路径。
/// </summary>
[SupportedOSPlatform("windows")]
public static class UsbIpClientBootstrapper
{
    private const string ToolsDirName = "tools";
    private const string UsbIpWinSubDir = "usbip-win-vhci/v0.3.5";
    private const string UsbIpWinV010SubDir = "usbip-win-vhci/v0.1.0";
    private const string UsbIpWin2ExeName = "usbip-win2.exe";
    private const string UsbIpExeName = "usbip.exe";
    private const string PfxFileName = "usbip_test.pfx";
    private const string VhciWdmInfName = "usbip_vhci.inf";
    private const string VhciUdeInfName = "usbip_vhci_ude.inf";
    private const string PfxPassword = "usbip";
    private const string UsbIpTestCertSubject = "USBIP Test";
    private const int Win8Build = 9200;
    private const int MinWin10BuildForWin2 = 18362;
    private const int InnoSetupRebootRequiredExitCode = 3010;

    private static readonly string[] VhciServiceNames = { "usbip_vhci", "usbip_vhci_ude" };

    private static readonly string[] VhciDriverFileNames = { "usbip_vhci.sys", "usbip_vhci_ude.sys" };

    private static readonly string[] VhciPnpWmiQueries =
    {
        "SELECT Name FROM Win32_PnPEntity WHERE Name LIKE '%USB/IP%'",
        "SELECT Name FROM Win32_PnPEntity WHERE Name LIKE '%usbip%'",
        "SELECT Name FROM Win32_PnPEntity WHERE Name LIKE '%VHCI%'",
        "SELECT PNPDeviceID FROM Win32_PnPEntity WHERE PNPDeviceID LIKE '%usbip%'",
        "SELECT PNPDeviceID FROM Win32_PnPEntity WHERE PNPDeviceID LIKE '%vhci%'"
    };

    private enum DriverInstallMode
    {
        WdmOnly,
        UdePreferred
    }

    public static (BootstrapResult Result, string? ExecutablePath) EnsureReady(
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
            log.Error($"USB/IP 客户端环境准备需要管理员权限，请以管理员身份运行 {appName}。");
            return (BootstrapResult.Failed, null);
        }

        var build = GetOsBuildNumber();

        if (build < Win8Build)
        {
            log.Info("检测到 Win7 及以下系统，将使用 usbip-win v0.1.0 WDM 路径。");
            return EnsureUsbIpWinReady(appName, log, UsbIpWinV010SubDir, DriverInstallMode.WdmOnly);
        }

        if (ShouldUseUsbIpWin2())
        {
            log.Info($"检测到系统支持 usbip-win2（build {build}），将使用 WHQL 驱动路径。");
            return EnsureUsbIpWin2Ready(appName, log);
        }

        if (build < MinWin10BuildForWin2)
        {
            log.Info("检测到 Win8/Win8.1/Win10 旧版系统，将使用 usbip-win（0.3.x）路径。");
        }
        else
        {
            log.Info("当前系统不支持 usbip-win2，将使用 usbip-win（测试签名驱动）路径。");
        }

        return EnsureUsbIpWinReady(appName, log, UsbIpWinSubDir, DriverInstallMode.UdePreferred);
    }

    /// <summary>
    /// 按导出端兼容矩阵指定的工具包准备环境。
    /// </summary>
    public static (BootstrapResult Result, string? ExecutablePath) EnsureReady(
        string appName,
        UsbIpShared.Configuration.UsbIpImportToolBundle bundle,
        ILogger? logger = null,
        Action<string>? writeLine = null)
    {
        var log = new BootstrapLogger(logger, writeLine);
        if (!OperatingSystem.IsWindows() || !IsRunningAsAdministrator())
        {
            log.Error($"{appName} 需要在 Windows 上以管理员身份运行。");
            return (BootstrapResult.Failed, null);
        }

        return bundle switch
        {
            UsbIpShared.Configuration.UsbIpImportToolBundle.VhciV010 =>
                EnsureUsbIpWinReady(appName, log, UsbIpWinV010SubDir, DriverInstallMode.WdmOnly),
            UsbIpShared.Configuration.UsbIpImportToolBundle.VhciV035 =>
                EnsureUsbIpWinReady(appName, log, UsbIpWinSubDir, DriverInstallMode.UdePreferred),
            UsbIpShared.Configuration.UsbIpImportToolBundle.Win2 when ShouldUseUsbIpWin2() =>
                EnsureUsbIpWin2Ready(appName, log),
            UsbIpShared.Configuration.UsbIpImportToolBundle.Win2 =>
                FailUnsupportedWin2(log),
            _ => (BootstrapResult.Failed, null)
        };
    }

    private static (BootstrapResult Result, string? ExecutablePath) FailUnsupportedWin2(BootstrapLogger log)
    {
        log.Error("当前系统或发布包不支持 usbip-win2。");
        return (BootstrapResult.Failed, null);
    }

    private static bool ShouldUseUsbIpWin2()
    {
        if (!OperatingSystem.IsWindows() || !Environment.Is64BitOperatingSystem)
        {
            return false;
        }

        if (GetOsBuildNumber() < MinWin10BuildForWin2)
        {
            return false;
        }

        return File.Exists(GetBundledUsbIpWin2InstallerPath());
    }

    private static (BootstrapResult Result, string? ExecutablePath) EnsureUsbIpWin2Ready(
        string appName,
        BootstrapLogger log)
    {
        var usbipExe = ResolveUsbIpWin2ExecutablePath();
        if (usbipExe is not null &&
            IsBundleDriverReady(UsbIpShared.Configuration.UsbIpImportToolBundle.Win2) &&
            ValidateUsbIpCli(usbipExe, log))
        {
            log.Info("usbip-win2 已安装且驱动已就绪，跳过安装。");
            ConfigureUsbIpWin2Path(usbipExe, log);
            log.Info($"usbip-win2 环境已就绪：{usbipExe}");
            return (BootstrapResult.Ready, usbipExe);
        }

        var installerPath = GetBundledUsbIpWin2InstallerPath();
        log.Info($"未检测到可用的 usbip-win2 环境，开始静默安装：{installerPath}");

        var installResult = RunUsbIpWin2SilentInstall(installerPath, log);
        if (installResult == BootstrapResult.Failed)
        {
            return (BootstrapResult.Failed, null);
        }

        usbipExe = ResolveUsbIpWin2ExecutablePath();
        if (usbipExe is null)
        {
            log.Error("usbip-win2 安装后未找到 usbip.exe，请检查安装日志。");
            return (BootstrapResult.Failed, null);
        }

        ConfigureUsbIpWin2Path(usbipExe, log);

        if (!ValidateUsbIpCli(usbipExe, log) ||
            !IsBundleDriverReady(UsbIpShared.Configuration.UsbIpImportToolBundle.Win2))
        {
            log.Warn($"usbip-win2 已安装，但驱动尚未就绪，需要重启计算机。请重启后重新启动 {appName}。");
            return (BootstrapResult.RebootRequired, null);
        }

        log.Info($"usbip-win2 环境已就绪：{usbipExe}");
        return (BootstrapResult.Ready, usbipExe);
    }

    private static void ConfigureUsbIpWin2Path(string usbipExe, BootstrapLogger log)
    {
        var directory = Path.GetDirectoryName(usbipExe)!;
        EnsureDirectoryInMachinePath(directory, log);
        PrependToPath(directory);
    }

    private static void EnsureDirectoryInMachinePath(string directory, BootstrapLogger log)
    {
        const string machinePathKey = @"SYSTEM\CurrentControlSet\Control\Session Manager\Environment";

        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(machinePathKey, writable: true);
            if (key is null)
            {
                log.Warn($"无法打开系统 PATH 注册表项，跳过持久化：{directory}");
                return;
            }

            var currentPath = key.GetValue("Path")?.ToString() ?? string.Empty;
            var paths = currentPath.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (paths.Contains(directory, StringComparer.OrdinalIgnoreCase))
            {
                log.Info($"系统 PATH 已包含 usbip-win2 目录，跳过：{directory}");
                return;
            }

            var newPath = string.IsNullOrWhiteSpace(currentPath)
                ? directory
                : $"{currentPath.TrimEnd(';')};{directory}";

            key.SetValue("Path", newPath, RegistryValueKind.ExpandString);
            log.Info($"已将 usbip-win2 目录加入系统 PATH：{directory}");
        }
        catch (Exception ex)
        {
            log.Warn($"写入系统 PATH 失败：{ex.Message}");
        }
    }

    private static (BootstrapResult Result, string? ExecutablePath) EnsureUsbIpWinReady(
        string appName,
        BootstrapLogger log,
        string subDir,
        DriverInstallMode installMode)
    {
        var toolsDir = Path.Combine(AppContext.BaseDirectory, ToolsDirName, subDir);
        var usbipExe = Path.Combine(toolsDir, UsbIpExeName);
        var pfxPath = Path.Combine(toolsDir, PfxFileName);
        var wdmInf = Path.Combine(toolsDir, VhciWdmInfName);
        var udeInf = Path.Combine(toolsDir, VhciUdeInfName);

        if (!File.Exists(usbipExe))
        {
            log.Error($"未找到内置 usbip.exe：{usbipExe}。请确认 tools/{subDir} 已随发布输出。");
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

        var testSigningRebootNeeded = false;
        var driverRebootNeeded = false;

        if (!IsTestSigningEnabled())
        {
            log.Info("测试签名模式未开启，正在启用…");
            if (!EnableTestSigning(log))
            {
                return (BootstrapResult.Failed, null);
            }

            testSigningRebootNeeded = true;
        }

        var expectedBundle = subDir.Equals(UsbIpWinV010SubDir, StringComparison.OrdinalIgnoreCase)
            ? UsbIpShared.Configuration.UsbIpImportToolBundle.VhciV010
            : UsbIpShared.Configuration.UsbIpImportToolBundle.VhciV035;

        if (!IsBundleDriverReady(expectedBundle))
        {
            log.Info("未检测到 usbip vhci 驱动，开始安装…");
            if (!InstallVhciDriver(usbipExe, toolsDir, wdmInf, udeInf, installMode, log))
            {
                return (BootstrapResult.Failed, null);
            }

            if (!IsBundleDriverReady(expectedBundle))
            {
                driverRebootNeeded = true;
            }
        }
        else
        {
            log.Info("usbip vhci 驱动已就绪，跳过安装。");
        }

        if (testSigningRebootNeeded)
        {
            log.Warn($"usbip-win 环境准备已完成，需要重启计算机后生效。请重启后重新启动 {appName}。");
            return (BootstrapResult.RebootRequired, null);
        }

        if (driverRebootNeeded)
        {
            if (ValidateUsbIpCli(usbipExe, log))
            {
                log.Info("usbip CLI 已可用，无需重启。");
            }
            else
            {
                log.Warn($"usbip-win 环境准备已完成，需要重启计算机后生效。请重启后重新启动 {appName}。");
                return (BootstrapResult.RebootRequired, null);
            }
        }

        if (!ValidateUsbIpCli(usbipExe, log))
        {
            return (BootstrapResult.Failed, null);
        }

        PrependToPath(toolsDir);
        log.Info($"usbip-win 环境已就绪：{usbipExe}");
        return (BootstrapResult.Ready, usbipExe);
    }

    private static string GetBundledUsbIpWin2InstallerPath() =>
        Path.Combine(AppContext.BaseDirectory, ToolsDirName, UsbIpWin2ExeName);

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

    private static string? ResolveUsbIpWin2ExecutablePath()
    {
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var candidates = new[]
        {
            Path.Combine(programFiles, "USBip", UsbIpExeName),
            Path.Combine(programFiles, "usbip-win2", UsbIpExeName)
        };

        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        if (NativeProcess.TryRun("where", UsbIpExeName, out var output, out var exitCode) && exitCode == 0)
        {
            var firstLine = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(firstLine) && File.Exists(firstLine))
            {
                return firstLine;
            }
        }

        return null;
    }

    private static BootstrapResult RunUsbIpWin2SilentInstall(string installerPath, BootstrapLogger log)
    {
        const string arguments = "/VERYSILENT /NORESTART /SUPPRESSMSGBOXES /SP-";

        try
        {
            using var process = new global::System.Diagnostics.Process
            {
                StartInfo = new global::System.Diagnostics.ProcessStartInfo
                {
                    FileName = installerPath,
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
                log.Info("usbip-win2 静默安装成功。");
                return BootstrapResult.Ready;
            }

            if (exitCode == InnoSetupRebootRequiredExitCode)
            {
                log.Info($"usbip-win2 静默安装完成（退出码 {exitCode}），需要重启后生效。");
                return BootstrapResult.Ready;
            }

            log.Error($"usbip-win2 静默安装失败，退出码={exitCode}。");
            return BootstrapResult.Failed;
        }
        catch (Exception ex)
        {
            log.Error($"usbip-win2 静默安装异常：{ex.Message}");
            return BootstrapResult.Failed;
        }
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

    /// <summary>严格按工具包的 PnP HardwareId 检测，避免异源 VHCI 误判。</summary>
    public static bool IsBundleDriverPresent(UsbIpShared.Configuration.UsbIpImportToolBundle bundle)
        => IsBundleDriverPresent(bundle, requireEnabled: false);

    /// <summary>严格按 HardwareId 检测且要求 PnP ConfigManagerErrorCode=0。</summary>
    public static bool IsBundleDriverReady(UsbIpShared.Configuration.UsbIpImportToolBundle bundle)
        => IsBundleDriverPresent(bundle, requireEnabled: true);

    private static bool IsBundleDriverPresent(
        UsbIpShared.Configuration.UsbIpImportToolBundle bundle,
        bool requireEnabled)
    {
        var expectedIds = bundle switch
        {
            UsbIpShared.Configuration.UsbIpImportToolBundle.VhciV010 =>
                new[] { "ROOT\\USBIP_VHCI", "ROOT\\USBSHARE" },
            UsbIpShared.Configuration.UsbIpImportToolBundle.VhciV035 =>
                new[] { "ROOT\\VHCI_UDE", "ROOT\\USBIP_ROOT" },
            UsbIpShared.Configuration.UsbIpImportToolBundle.Win2 =>
                new[] { "ROOT\\USBIP_WIN2\\UDE" },
            _ => Array.Empty<string>()
        };

        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT PNPDeviceID, HardwareID, ConfigManagerErrorCode FROM Win32_PnPEntity WHERE PNPDeviceID IS NOT NULL");
            foreach (ManagementObject item in searcher.Get())
            {
                var id = item["PNPDeviceID"]?.ToString();
                var hardwareIds = item["HardwareID"] as string[] ?? Array.Empty<string>();
                var matches = (id is not null && expectedIds.Any(expected =>
                        id.Equals(expected, StringComparison.OrdinalIgnoreCase) ||
                        id.StartsWith(expected + "\\", StringComparison.OrdinalIgnoreCase))) ||
                    hardwareIds.Any(hw => expectedIds.Any(expected =>
                        hw.Equals(expected, StringComparison.OrdinalIgnoreCase)));
                if (matches &&
                    (!requireEnabled || Convert.ToUInt32(item["ConfigManagerErrorCode"] ?? 1u) == 0))
                {
                    return true;
                }
            }
        }
        catch
        {
            // 调用方会在安装/校验阶段给出明确失败。
        }

        return false;
    }

    private static bool IsVhciKernelDriverInstalled()
    {
        var driversDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "drivers");
        foreach (var fileName in VhciDriverFileNames)
        {
            if (File.Exists(Path.Combine(driversDir, fileName)))
            {
                return true;
            }
        }

        foreach (var serviceName in VhciServiceNames)
        {
            try
            {
                using var service = new ServiceController(serviceName);
                _ = service.Status;
                return true;
            }
            catch (InvalidOperationException)
            {
                // service not registered
            }
            catch
            {
                // ignored
            }
        }

        return false;
    }

    private static bool IsVhciPnpDevicePresent()
    {
        foreach (var query in VhciPnpWmiQueries)
        {
            try
            {
                using var searcher = new ManagementObjectSearcher(query);
                if (searcher.Get().Cast<ManagementObject>().Any())
                {
                    return true;
                }
            }
            catch
            {
                // try next query
            }
        }

        return false;
    }

    private static bool InstallVhciDriver(
        string usbipExe,
        string toolsDir,
        string wdmInf,
        string udeInf,
        DriverInstallMode installMode,
        BootstrapLogger log)
    {
        var installArguments = installMode switch
        {
            DriverInstallMode.WdmOnly => new[] { "install -w", "install -w -f" },
            DriverInstallMode.UdePreferred => new[] { "install -u", "install -u -f", "install -w", "install -w -f" },
            _ => Array.Empty<string>()
        };

        foreach (var arguments in installArguments)
        {
            if (!NativeProcess.TryRun(usbipExe, arguments, out var installOutput, out var installExitCode, toolsDir))
            {
                log.Warn($"无法执行 usbip {arguments}");
                continue;
            }

            if (installExitCode == 0)
            {
                log.Info($"usbip {arguments} 成功。");
                return true;
            }

            log.Warn($"usbip {arguments} 失败，退出码={installExitCode}，输出={installOutput.Trim()}");
        }

        var pnputilInfs = installMode switch
        {
            DriverInstallMode.WdmOnly => new[] { wdmInf },
            DriverInstallMode.UdePreferred => new[] { udeInf, wdmInf },
            _ => Array.Empty<string>()
        };

        foreach (var infPath in pnputilInfs)
        {
            if (!File.Exists(infPath))
            {
                log.Warn($"未找到 vhci INF，跳过 pnputil：{infPath}");
                continue;
            }

            log.Info($"尝试使用 pnputil 安装 vhci 驱动：{infPath}");
            if (!NativeProcess.TryRun("pnputil", $"/add-driver \"{infPath}\" /install", out var pnputilOutput, out var pnputilExitCode))
            {
                log.Error("执行 pnputil 失败。");
                return false;
            }

            if (pnputilExitCode is 0 or 259 or 3010)
            {
                log.Info($"pnputil 安装完成，退出码={pnputilExitCode}");
                return true;
            }

            log.Warn($"pnputil 安装失败，退出码={pnputilExitCode}，输出={pnputilOutput.Trim()}");
        }

        log.Error("所有 vhci 驱动安装方式均失败。");
        return false;
    }

    private static bool ValidateUsbIpCli(string usbipExe, BootstrapLogger log)
    {
        foreach (var arguments in new[] { "version", "--version" })
        {
            if (!NativeProcess.TryRun(usbipExe, arguments, out var output, out var exitCode))
            {
                continue;
            }

            if (exitCode == 0)
            {
                log.Info($"usbip CLI 验证通过（{arguments}）：{output.Trim()}");
                return true;
            }

            log.Warn($"usbip {arguments} 失败，退出码={exitCode}，输出={output.Trim()}");
        }

        log.Error("usbip version / --version 均失败，无法验证 CLI。");
        return false;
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
