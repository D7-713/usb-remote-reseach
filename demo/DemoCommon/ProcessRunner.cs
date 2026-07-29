using System.Diagnostics;

namespace DemoCommon;

public sealed class ProcessRunner
{
    public async Task<ProcessResult> RunAsync(
        string fileName,
        string arguments,
        string? workingDirectory = null,
        CancellationToken cancellationToken = default)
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

        LocalFileLogger.WriteLine($"[CMD] {fileName} {arguments}");

        using var process = new Process { StartInfo = startInfo };

        process.Start();
        var stdoutTask = ReadAllBytesAsync(process.StandardOutput.BaseStream, cancellationToken);
        var stderrTask = ReadAllBytesAsync(process.StandardError.BaseStream, cancellationToken);
        await process.WaitForExitAsync(cancellationToken);

        var processResult = new ProcessResult(
            process.ExitCode,
            ProcessOutputDecoder.Decode(await stdoutTask),
            ProcessOutputDecoder.Decode(await stderrTask));

        if (!processResult.Success)
        {
            var detail = string.IsNullOrWhiteSpace(processResult.StdErr)
                ? processResult.StdOut.Trim()
                : processResult.StdErr.Trim();
            if (!string.IsNullOrWhiteSpace(detail))
            {
                LocalFileLogger.WriteLine($"[CMD] 退出码={processResult.ExitCode}，输出={detail}");
            }
            else
            {
                LocalFileLogger.WriteLine($"[CMD] 退出码={processResult.ExitCode}");
            }
        }

        return processResult;
    }

    private static async Task<byte[]> ReadAllBytesAsync(Stream stream, CancellationToken cancellationToken)
    {
        using var memoryStream = new MemoryStream();
        await stream.CopyToAsync(memoryStream, cancellationToken);
        return memoryStream.ToArray();
    }
}
