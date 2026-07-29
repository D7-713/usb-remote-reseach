using System.Diagnostics;

namespace UsbIpShared.Process;

public static class NativeProcess
{
    public static bool TryRun(
        string fileName,
        string arguments,
        out string output,
        out int exitCode,
        string? workingDirectory = null)
    {
        output = string.Empty;
        exitCode = -1;

        try
        {
            using var process = new global::System.Diagnostics.Process
            {
                StartInfo = new global::System.Diagnostics.ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = arguments,
                    WorkingDirectory = workingDirectory ?? string.Empty,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };

            process.Start();
            var stdout = process.StandardOutput.ReadToEnd();
            var stderr = process.StandardError.ReadToEnd();
            process.WaitForExit();
            exitCode = process.ExitCode;
            output = string.IsNullOrWhiteSpace(stdout) ? stderr : stdout + stderr;
            return true;
        }
        catch
        {
            return false;
        }
    }
}
