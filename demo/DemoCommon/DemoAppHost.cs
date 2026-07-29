using UsbIpShared.Console;

namespace DemoCommon;

public static class DemoAppHost
{
    public static async Task<int> RunAsync(string appName, Func<Task<int>> mainAsync)
    {
        ConsoleEncodingHelper.Initialize();
        LocalFileLogger.Initialize(appName);

        var exitCode = 1;
        try
        {
            exitCode = await mainAsync();
        }
        catch (Exception ex)
        {
            LocalFileLogger.Error("程序发生未捕获异常", ex);
            LocalFileLogger.PauseBeforeExit();
            exitCode = 1;
        }
        finally
        {
            LocalFileLogger.Shutdown(exitCode);
        }

        return exitCode;
    }

    public static int ExitIfNeeded(int exitCode, bool pauseOnExit = true)
    {
        if (exitCode == 0)
        {
            return exitCode;
        }

        if (pauseOnExit)
        {
            LocalFileLogger.PauseBeforeExit();
        }

        return exitCode;
    }
}
