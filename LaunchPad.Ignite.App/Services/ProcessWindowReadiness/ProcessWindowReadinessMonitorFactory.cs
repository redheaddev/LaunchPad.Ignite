using System;
using LaunchPad.Ignite.App.Services.ProcessWindowReadiness.Windows;

namespace LaunchPad.Ignite.App.Services.ProcessWindowReadiness;

internal static class ProcessWindowReadinessMonitorFactory
{
    public static IProcessWindowReadinessMonitor? Create()
        => OperatingSystem.IsWindows()
            ? new WindowsProcessWindowReadinessMonitor()
            : null;
}
