using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace UsbIpShared.Process;

public enum AgentRole
{
    Node,
    Client
}

public static class UsbIpToolValidator
{
    public static bool ValidateLinuxNodeTools(ILogger logger, out string? usbipPath)
    {
        if (!TryResolveCommand("usbip", out usbipPath))
        {
            LogLinuxInstallHints(logger, AgentRole.Node);
            return false;
        }

        logger.LogInformation("Linux NodeAgent 检测到 usbip：{Path}", usbipPath);
        return true;
    }

    public static bool ValidateLinuxClientTools(ILogger logger, out string? usbipPath)
    {
        if (!TryResolveCommand("usbip", out usbipPath))
        {
            LogLinuxInstallHints(logger, AgentRole.Client);
            return false;
        }

        if (!TryResolveCommand("lsusb", out _))
        {
            logger.LogError("[Linux] 未检测到 lsusb 命令。请安装：sudo apt install usbutils");
            return false;
        }

        logger.LogInformation("Linux ClientAgent 检测到 usbip：{Path}", usbipPath);
        return true;
    }

    private static bool TryResolveCommand(string command, out string? path)
    {
        path = null;
        try
        {
            using var process = new System.Diagnostics.Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "/bin/sh",
                    Arguments = $"-c \"command -v {command}\"",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };
            process.Start();
            var output = process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit();
            if (process.ExitCode != 0 || string.IsNullOrWhiteSpace(output))
            {
                return false;
            }

            path = output;
            return File.Exists(path);
        }
        catch
        {
            return false;
        }
    }

    private static void LogLinuxInstallHints(ILogger logger, AgentRole role)
    {
        logger.LogError("[Linux] 未检测到 usbip 命令。请先安装：");
        if (role == AgentRole.Node)
        {
            logger.LogError("  NodeAgent:");
            logger.LogError("    sudo apt install linux-tools-generic usbip");
            logger.LogError("    sudo modprobe usbip-host");
            logger.LogError("    # 配置 sudoers 允许无密码执行 usbip bind/unbind");
        }
        else
        {
            logger.LogError("  ClientAgent:");
            logger.LogError("    sudo modprobe vhci-hcd");
            logger.LogError("    sudo apt install usbip usbutils");
        }
    }
}
