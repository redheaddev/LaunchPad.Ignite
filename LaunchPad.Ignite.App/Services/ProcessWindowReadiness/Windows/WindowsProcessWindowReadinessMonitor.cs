using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace LaunchPad.Ignite.App.Services.ProcessWindowReadiness.Windows;

internal sealed class WindowsProcessWindowReadinessMonitor : IProcessWindowReadinessMonitor
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(100);

    public async Task<ProcessWindowReadinessResult> WaitForVisibleWindowAsync(
        Process process,
        TimeSpan timeout)
    {
        var stopwatch = Stopwatch.StartNew();
        while (stopwatch.Elapsed < timeout)
        {
            if (HasVisibleWindow(process.Id))
            {
                return new ProcessWindowReadinessResult(
                    ProcessWindowReadinessStatus.VisibleWindowFound,
                    stopwatch.Elapsed);
            }

            if (process.HasExited)
            {
                return new ProcessWindowReadinessResult(
                    ProcessWindowReadinessStatus.ProcessExited,
                    stopwatch.Elapsed);
            }

            var remaining = timeout - stopwatch.Elapsed;
            await Task.Delay(remaining < PollInterval ? remaining : PollInterval);
        }

        return new ProcessWindowReadinessResult(
            ProcessWindowReadinessStatus.TimedOut,
            stopwatch.Elapsed);
    }

    private static bool HasVisibleWindow(int processId)
    {
        var found = false;
        EnumWindows((window, _) =>
        {
            if (!IsWindowVisible(window))
            {
                return true;
            }

            GetWindowThreadProcessId(window, out var ownerProcessId);
            if (ownerProcessId != processId)
            {
                return true;
            }

            found = true;
            return false;
        }, IntPtr.Zero);
        return found;
    }

    private delegate bool EnumWindowsCallback(IntPtr window, IntPtr parameter);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsCallback callback, IntPtr parameter);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr window);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out int processId);
}
