using System;
using System.Diagnostics;
using System.Threading.Tasks;

namespace LaunchPad.Ignite.App.Services.ProcessWindowReadiness;

public interface IProcessWindowReadinessMonitor
{
    Task<ProcessWindowReadinessResult> WaitForVisibleWindowAsync(Process process, TimeSpan timeout);
}

public enum ProcessWindowReadinessStatus
{
    VisibleWindowFound,
    ProcessExited,
    TimedOut
}

public sealed record ProcessWindowReadinessResult(
    ProcessWindowReadinessStatus Status,
    TimeSpan Elapsed);
