using DemoCommon;
using EdgeNodeDemo.Bootstrap;
using UsbIpShared.Configuration;
using UsbIpShared.Process;

return await DemoAppHost.RunAsync("EdgeNodeDemo", RunAsync);

static async Task<int> RunAsync()
{
    if (!OperatingSystem.IsWindows())
    {
        LocalFileLogger.WriteLine("EdgeNodeDemo 仅支持 Windows。");
        return DemoAppHost.ExitIfNeeded(1);
    }

    LocalFileLogger.WriteLine("=== USB/IP 边缘节点 Demo ===");
    LocalFileLogger.WriteLine("正在准备 USB/IP 导出环境…");

    var (result, nodeOptions) = UsbIpNodeBootstrapperWrapper.EnsureReady();
    if (result == BootstrapResult.RebootRequired)
    {
        return DemoAppHost.ExitIfNeeded(3010);
    }

    if (result == BootstrapResult.Failed || nodeOptions is null || string.IsNullOrWhiteSpace(nodeOptions.ExecutablePath))
    {
        LocalFileLogger.WriteLine("环境准备失败，程序退出。");
        return DemoAppHost.ExitIfNeeded(1);
    }

    LocalFileLogger.WriteLine(
        $"导出后端：{UsbIpShared.Configuration.UsbIpCompatibility.Describe(nodeOptions.ExportBackend)}");
    var runner = new ProcessRunner();
    var executablePath = nodeOptions.ExecutablePath;

    while (true)
    {
        LocalFileLogger.WriteLine(string.Empty);
        LocalFileLogger.WriteLine("--- 本机 USB 设备列表 ---");
        await PrintDeviceListAsync(runner, nodeOptions);
        LocalFileLogger.WriteLine("-------------------------");

        var busIdCache = new List<string>();
        while (true)
        {
            LocalFileLogger.Write("输入 busid（直接回车开始共享，q 退出）: ");
            var busId = Console.ReadLine()?.Trim();
            if (busId is null)
            {
                continue;
            }

            if (busId.Equals("q", StringComparison.OrdinalIgnoreCase))
            {
                LocalFileLogger.WriteLine("再见。");
                return 0;
            }

            if (string.IsNullOrWhiteSpace(busId))
            {
                break;
            }

            if (busIdCache.Contains(busId, StringComparer.OrdinalIgnoreCase))
            {
                LocalFileLogger.WriteLine($"busid {busId} 已在缓存中。");
            }
            else
            {
                busIdCache.Add(busId);
                LocalFileLogger.WriteLine($"已加入缓存：{string.Join(", ", busIdCache)}");
            }
        }

        if (busIdCache.Count == 0)
        {
            LocalFileLogger.WriteLine("缓存为空，请继续输入 busid。");
            continue;
        }

        var sharedBusIds = new List<string>();
        foreach (var busId in busIdCache)
        {
            LocalFileLogger.WriteLine($"正在共享设备 {busId}…");
            var bindArgs = nodeOptions.BackendKind == NodeBackendKind.UsbIpWinStub
                ? $"bind -b {busId}"
                : $"bind --busid={busId}";
            var bindResult = await runner.RunAsync(executablePath, bindArgs);
            if (!bindResult.Success)
            {
                var error = string.IsNullOrWhiteSpace(bindResult.StdErr) ? bindResult.StdOut : bindResult.StdErr;
                LocalFileLogger.WriteLine($"bind 失败（{busId}）：{error.Trim()}");
                continue;
            }

            sharedBusIds.Add(busId);
            LocalFileLogger.WriteLine($"设备 {busId} 已共享。");
        }

        if (sharedBusIds.Count == 0)
        {
            LocalFileLogger.WriteLine("没有设备成功共享。");
            continue;
        }

        LocalFileLogger.WriteLine($"共共享 {sharedBusIds.Count} 个设备，按任意键取消共享…");
        Console.ReadKey(intercept: true);
        LocalFileLogger.WriteLine(string.Empty);

        foreach (var busId in sharedBusIds)
        {
            LocalFileLogger.WriteLine($"正在取消共享 {busId}…");
            var unbindArgs = nodeOptions.BackendKind == NodeBackendKind.UsbIpWinStub
                ? $"unbind -b {busId}"
                : $"unbind --busid={busId}";
            var unbindResult = await runner.RunAsync(executablePath, unbindArgs);
            if (!unbindResult.Success)
            {
                var error = string.IsNullOrWhiteSpace(unbindResult.StdErr) ? unbindResult.StdOut : unbindResult.StdErr;
                LocalFileLogger.WriteLine($"unbind 失败（{busId}）：{error.Trim()}");
            }
            else
            {
                LocalFileLogger.WriteLine($"设备 {busId} 已取消共享。");
            }
        }
    }

}

static async Task PrintDeviceListAsync(ProcessRunner runner, NodeUsbRuntimeOptions nodeOptions)
{
    var listArgs = nodeOptions.BackendKind == NodeBackendKind.UsbIpWinStub ? "list -l" : "list";
    var listResult = await runner.RunAsync(nodeOptions.ExecutablePath, listArgs);
    if (!listResult.Success)
    {
        var error = string.IsNullOrWhiteSpace(listResult.StdErr) ? listResult.StdOut : listResult.StdErr;
        LocalFileLogger.WriteLine($"设备列表失败：{error.Trim()}");
        return;
    }

    var output = listResult.StdOut.Trim();
    if (string.IsNullOrWhiteSpace(output))
    {
        LocalFileLogger.WriteLine("（无输出）");
        return;
    }

    LocalFileLogger.WriteLine(output);
}
