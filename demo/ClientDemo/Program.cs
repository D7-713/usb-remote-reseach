using System.Diagnostics;
using System.Text;
using ClientDemo.Bootstrap;
using DemoCommon;
using UsbIpShared.Configuration;

return await DemoAppHost.RunAsync("ClientDemo", RunAsync);

static async Task<int> RunAsync()
{
    if (!OperatingSystem.IsWindows())
    {
        LocalFileLogger.WriteLine("ClientDemo 仅支持 Windows。");
        return DemoAppHost.ExitIfNeeded(1);
    }

    LocalFileLogger.WriteLine("=== USB/IP 业务端 Demo ===");
    var exportBackend = SelectExportBackend();
    if (exportBackend is null)
    {
        return 0;
    }

    var runner = new ProcessRunner();
    var legacyAttachProcesses = new List<System.Diagnostics.Process>();

    while (true)
    {
        LocalFileLogger.WriteLine(string.Empty);
        var attachCache = new List<(string NodeIp, string BusId)>();
        while (true)
        {
            LocalFileLogger.Write("输入边缘节点 IP（直接回车开始 attach，q 退出）: ");
            var nodeIp = Console.ReadLine()?.Trim();
            if (nodeIp is null)
            {
                continue;
            }

            if (nodeIp.Equals("q", StringComparison.OrdinalIgnoreCase))
            {
                await UsbIpWinBootstrapper.RestoreInterruptedDevicesAsync();
                LocalFileLogger.WriteLine("再见。");
                return 0;
            }

            if (string.IsNullOrWhiteSpace(nodeIp))
            {
                break;
            }

            LocalFileLogger.Write("输入 busid: ");
            var busId = Console.ReadLine()?.Trim();
            if (string.IsNullOrWhiteSpace(busId))
            {
                LocalFileLogger.WriteLine("busid 不能为空，未加入缓存。");
                continue;
            }

            if (attachCache.Any(item =>
                    item.NodeIp.Equals(nodeIp, StringComparison.OrdinalIgnoreCase) &&
                    item.BusId.Equals(busId, StringComparison.OrdinalIgnoreCase)))
            {
                LocalFileLogger.WriteLine($"设备 {nodeIp} / {busId} 已在缓存中。");
            }
            else
            {
                attachCache.Add((nodeIp, busId));
                LocalFileLogger.WriteLine($"已加入缓存：{string.Join(", ", attachCache.Select(item => $"{item.NodeIp}/{item.BusId}"))}");
            }
        }

        if (attachCache.Count == 0)
        {
            LocalFileLogger.WriteLine("缓存为空，请继续输入 IP 和 busid。");
            continue;
        }

        LocalFileLogger.WriteLine(
            $"正在按导出端 {UsbIpCompatibility.Describe(exportBackend.Value)} 准备 USB/IP 客户端环境…");
        var (result, usbipPath, bundle) =
            await UsbIpWinBootstrapper.EnsureReadyAsync(exportBackend.Value);
        if (result == BootstrapResult.RebootRequired)
        {
            await UsbIpWinBootstrapper.RestoreInterruptedDevicesAsync();
            return DemoAppHost.ExitIfNeeded(3010);
        }

        if (result == BootstrapResult.Failed ||
            string.IsNullOrWhiteSpace(usbipPath) ||
            bundle is null)
        {
            LocalFileLogger.WriteLine("环境准备失败，程序退出。");
            await UsbIpWinBootstrapper.RestoreInterruptedDevicesAsync();
            return DemoAppHost.ExitIfNeeded(1);
        }

        LocalFileLogger.WriteLine($"已选择导入工具：{UsbIpCompatibility.Describe(bundle.Value)}");
        var toolsDir = Path.GetDirectoryName(usbipPath)!;
        var attachedCount = 0;
        foreach (var (nodeIp, busId) in attachCache)
        {
            LocalFileLogger.WriteLine($"正在 attach 远程设备 {nodeIp} / {busId}…");
            if (bundle == UsbIpImportToolBundle.VhciV010)
            {
                var legacyResult = await StartLegacyAttachAsync(
                    usbipPath,
                    $"-d attach -r {nodeIp} -b {busId}",
                    toolsDir);
                if (!legacyResult.Success || legacyResult.Process is null)
                {
                    LocalFileLogger.WriteLine(
                        $"attach 失败（{nodeIp}/{busId}）：{legacyResult.Output.Trim()}");
                    continue;
                }

                legacyAttachProcesses.Add(legacyResult.Process);
                attachedCount++;
                LocalFileLogger.WriteLine(legacyResult.Output.Trim());
                LocalFileLogger.WriteLine($"设备 {nodeIp} / {busId} 已 attach（常驻转发进程）。");
            }
            else
            {
                var attachResult = await runner.RunAsync(
                    usbipPath,
                    $"attach -r {nodeIp} -b {busId}",
                    toolsDir);
                if (!attachResult.Success)
                {
                    var error = string.IsNullOrWhiteSpace(attachResult.StdErr)
                        ? attachResult.StdOut
                        : attachResult.StdErr;
                    LocalFileLogger.WriteLine($"attach 失败（{nodeIp}/{busId}）：{error.Trim()}");
                    continue;
                }

                attachedCount++;
                var attachOutput = (attachResult.StdOut + attachResult.StdErr).Trim();
                if (!string.IsNullOrWhiteSpace(attachOutput))
                {
                    LocalFileLogger.WriteLine(attachOutput);
                }

                LocalFileLogger.WriteLine($"设备 {nodeIp} / {busId} 已 attach。");
            }
        }

        if (attachedCount == 0)
        {
            LocalFileLogger.WriteLine("没有设备成功 attach。");
            await UsbIpWinBootstrapper.RestoreInterruptedDevicesAsync();
            continue;
        }

        LocalFileLogger.WriteLine($"共 attach {attachedCount} 个设备，按任意键 detach 全部…");
        Console.ReadKey(intercept: true);
        LocalFileLogger.WriteLine(string.Empty);

        LocalFileLogger.WriteLine("正在 detach 全部…");
        foreach (var process in legacyAttachProcesses.ToArray())
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    await process.WaitForExitAsync();
                }
            }
            finally
            {
                process.Dispose();
                legacyAttachProcesses.Remove(process);
            }
        }

        var detachResult = bundle == UsbIpImportToolBundle.VhciV010
            ? new DemoCommon.ProcessResult(0, "legacy attach 转发进程已停止", string.Empty)
            : await runner.RunAsync(usbipPath, "detach -a", toolsDir);
        if (!detachResult.Success)
        {
            var error = string.IsNullOrWhiteSpace(detachResult.StdErr) ? detachResult.StdOut : detachResult.StdErr;
            LocalFileLogger.WriteLine($"detach 失败：{error.Trim()}");
        }
        else
        {
            LocalFileLogger.WriteLine("已 detach 全部。");
        }

        await UsbIpWinBootstrapper.RestoreInterruptedDevicesAsync();
    }

}

static async Task<(bool Success, System.Diagnostics.Process? Process, string Output)> StartLegacyAttachAsync(
    string executablePath,
    string arguments,
    string workingDirectory)
{
    var output = new StringBuilder();
    var ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    var process = new System.Diagnostics.Process
    {
        StartInfo = new ProcessStartInfo
        {
            FileName = executablePath,
            Arguments = arguments,
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        },
        EnableRaisingEvents = true
    };

    void HandleLine(string? line)
    {
        if (line is null)
        {
            return;
        }

        lock (output)
        {
            output.AppendLine(line);
        }

        if (line.Contains("got free port", StringComparison.OrdinalIgnoreCase))
        {
            ready.TrySetResult(true);
        }
    }

    process.OutputDataReceived += (_, e) => HandleLine(e.Data);
    process.ErrorDataReceived += (_, e) => HandleLine(e.Data);
    process.Start();
    process.BeginOutputReadLine();
    process.BeginErrorReadLine();

    var completed = await Task.WhenAny(
        ready.Task,
        process.WaitForExitAsync(),
        Task.Delay(TimeSpan.FromSeconds(20)));
    if (completed != ready.Task)
    {
        if (!process.HasExited)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
        }

        process.Dispose();
        return (false, null, output.ToString());
    }

    await Task.Delay(TimeSpan.FromSeconds(2));
    if (process.HasExited)
    {
        process.Dispose();
        return (false, null, output.ToString());
    }

    return (true, process, output.ToString());
}

static UsbIpExportBackend? SelectExportBackend()
{
    while (true)
    {
        LocalFileLogger.WriteLine("请选择导出端 USB/IP 类型：");
        LocalFileLogger.WriteLine("  1. usbip-win-stub v0.1.0（Win7）");
        LocalFileLogger.WriteLine("  2. usbip-win-stub v0.3.5（Win8/旧 Win10）");
        LocalFileLogger.WriteLine("  3. usbipd-win（Win10 1809+）");
        LocalFileLogger.Write("输入 1/2/3（q 退出）: ");
        var input = Console.ReadLine()?.Trim();
        switch (input?.ToLowerInvariant())
        {
            case "1":
                return UsbIpExportBackend.StubV010;
            case "2":
                return UsbIpExportBackend.StubV035;
            case "3":
                return UsbIpExportBackend.UsbIpdWin;
            case "q":
                return null;
            default:
                LocalFileLogger.WriteLine("输入无效，请重新选择。");
                break;
        }
    }
}
