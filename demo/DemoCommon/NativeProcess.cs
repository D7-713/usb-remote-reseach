using System.Diagnostics;

namespace DemoCommon;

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
            var startInfo = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                WorkingDirectory = workingDirectory ?? string.Empty,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var process = new Process { StartInfo = startInfo };
            process.Start();

            using var stdoutStream = new MemoryStream();
            using var stderrStream = new MemoryStream();
            process.StandardOutput.BaseStream.CopyTo(stdoutStream);
            process.StandardError.BaseStream.CopyTo(stderrStream);
            process.WaitForExit();

            exitCode = process.ExitCode;
            var stdout = ProcessOutputDecoder.Decode(stdoutStream.ToArray());
            var stderr = ProcessOutputDecoder.Decode(stderrStream.ToArray());
            output = string.IsNullOrWhiteSpace(stdout) ? stderr : stdout + stderr;
            return true;
        }
        catch
        {
            return false;
        }
    }
}
