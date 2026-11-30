using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using LaunchPad.Ignite.App.Services;
using LaunchPad.Ignite.App.Services.ProcessWindowReadiness;
using LaunchPad.Ignite.App.Services.ShellCommands;
using LaunchPad.Ignite.Core.Execution;
using LaunchPad.Ignite.Core.Parsing;

namespace LaunchPad.Ignite.App.Models;

public sealed class ShellCommandModel : ICommandModel
{
    private static readonly Regex ArgumentTemplatePlaceholder = new("\\{([^{}]+)\\}", RegexOptions.Compiled);
    private static readonly TimeSpan WindowReadinessTimeout = TimeSpan.FromSeconds(15);
    private readonly IProcessStarter _processStarter;
    private readonly IPlatformShellCommandLauncher _platformLauncher;
    private readonly IProcessWindowReadinessMonitor? _windowReadinessMonitor;

    public ShellCommandModel(
        IProcessStarter processStarter,
        IProcessWindowReadinessMonitor? windowReadinessMonitor = null)
    {
        _processStarter = processStarter;
        _platformLauncher = PlatformShellCommandLauncherFactory.Create();
        _windowReadinessMonitor = windowReadinessMonitor ?? ProcessWindowReadinessMonitorFactory.Create();
    }

    public string Kind => "shell";

    public CommandExecutionResult Execute(ParsedCommand command)
        => Execute(command, CommandLaunchMode.Normal);

    public CommandExecutionResult Execute(ParsedCommand command, CommandLaunchMode launchMode)
    {
        var result = Start(command, launchMode, out var process, out _);
        process?.Dispose();
        return result;
    }

    public async Task<CommandExecutionResult> ExecuteAsync(
        ParsedCommand command,
        CommandLaunchMode launchMode,
        Action<string>? onStarted = null,
        Action<string>? onReadinessUpdated = null)
    {
        var result = Start(command, launchMode, out var process, out var executable);
        if (!result.Succeeded)
        {
            process?.Dispose();
            return result;
        }

        var startedMessage = $"Started: {executable}";
        onStarted?.Invoke(startedMessage);
        if (process is null || _windowReadinessMonitor is null)
        {
            process?.Dispose();
            return result with { Message = startedMessage };
        }

        using (process)
        {
            var readiness = await _windowReadinessMonitor.WaitForVisibleWindowAsync(
                process,
                WindowReadinessTimeout);
            var readinessMessage = FormatReadinessMessage(readiness);
            var statusMessage = $"{startedMessage} | {readinessMessage}";
            onReadinessUpdated?.Invoke(statusMessage);
            return result with { Message = statusMessage };
        }
    }

    private CommandExecutionResult Start(
        ParsedCommand command,
        CommandLaunchMode launchMode,
        out Process? process,
        out string executable)
    {
        process = null;
        executable = string.Empty;
        if (!string.Equals(command.Definition.ExecutionHandler, Kind, StringComparison.OrdinalIgnoreCase))
        {
            return new CommandExecutionResult(false, $"Command handler '{command.Definition.ExecutionHandler}' is not supported.");
        }

        if (string.IsNullOrWhiteSpace(command.Action.TargetTemplate))
        {
            return new CommandExecutionResult(false, "An executable target is required.");
        }

        var arguments = new List<string>();

        if (command.Action.ArgumentTemplates.Count > 0)
        {
            var argumentNames = command.Action.Arguments
                .Select(argument => argument.Name)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var template in command.Action.ArgumentTemplates)
            {
                var unknownPlaceholder = ArgumentTemplatePlaceholder.Matches(template)
                    .Select(match => match.Groups[1].Value)
                    .FirstOrDefault(name => !argumentNames.Contains(name));
                if (unknownPlaceholder is not null)
                {
                    return new CommandExecutionResult(false, $"Argument template contains unknown placeholder '{{{unknownPlaceholder}}}'.");
                }

                var value = ArgumentTemplatePlaceholder.Replace(template, match =>
                    command.Arguments.TryGetValue(match.Groups[1].Value, out var argumentValue)
                        ? argumentValue
                        : string.Empty);
                arguments.Add(Environment.ExpandEnvironmentVariables(value));
            }
        }
        else
        {
            foreach (var argument in command.Action.Arguments)
            {
                if (command.Arguments.TryGetValue(argument.Name, out var value))
                {
                    arguments.Add(Environment.ExpandEnvironmentVariables(value));
                }
            }
        }

        var target = Environment.ExpandEnvironmentVariables(command.Action.TargetTemplate);
        var workingDirectory = string.IsNullOrWhiteSpace(command.Action.WorkingDirectoryTemplate)
            ? null
            : Environment.ExpandEnvironmentVariables(command.Action.WorkingDirectoryTemplate);
        var startInfo = _platformLauncher.CreateStartInfo(target, workingDirectory, arguments, launchMode);
        executable = startInfo.FileName;

        try
        {
            process = _processStarter.StartAndGetProcess(startInfo);
            var launchDescription = launchMode switch
            {
                CommandLaunchMode.Elevated => " elevated",
                CommandLaunchMode.DifferentUser => " as another user",
                _ => string.Empty
            };
            return new CommandExecutionResult(true, $"Started '{startInfo.FileName}'{launchDescription}.");
        }
        catch (Exception exception)
        {
            return new CommandExecutionResult(false, $"Unable to start '{startInfo.FileName}': {exception.Message}");
        }
    }

    private static string FormatReadinessMessage(ProcessWindowReadinessResult readiness)
    {
        var elapsed = readiness.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture);
        return readiness.Status switch
        {
            ProcessWindowReadinessStatus.VisibleWindowFound
                => $"Elapsed: {elapsed}s",
            ProcessWindowReadinessStatus.ProcessExited
                => $"Process exited before a visible window appeared ({elapsed}s).",
            ProcessWindowReadinessStatus.TimedOut
                => $"No visible window appeared within {WindowReadinessTimeout.TotalSeconds:0}s.",
            _ => throw new ArgumentOutOfRangeException(nameof(readiness), readiness.Status, "Unknown window readiness status.")
        };
    }
}
