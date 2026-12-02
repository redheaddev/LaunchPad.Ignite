using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace LaunchPad.Ignite.App.Services.DirectFiles.Posix;

public abstract class PosixDirectFilePathPlatform : IDirectFilePathPlatform
{
    public const int MaximumSuggestions = 50;

    private readonly Func<string, IEnumerable<string>> _enumerateEntries;
    private readonly Func<string, bool> _directoryExists;
    private readonly Func<string?> _pathProvider;
    private readonly Func<string, bool> _isExecutableFile;

    protected PosixDirectFilePathPlatform(
        Func<string, IEnumerable<string>>? enumerateEntries = null,
        Func<string, bool>? directoryExists = null,
        Func<string?>? pathProvider = null,
        Func<string, bool>? isExecutableFile = null)
    {
        _enumerateEntries = enumerateEntries ?? Directory.EnumerateFileSystemEntries;
        _directoryExists = directoryExists ?? Directory.Exists;
        _pathProvider = pathProvider ?? (() => Environment.GetEnvironmentVariable("PATH"));
        _isExecutableFile = isExecutableFile ?? IsExecutableFile;
    }

    public bool IsDirectPath(string text)
        => !string.IsNullOrWhiteSpace(text)
            && string.Equals(text, text.Trim(), StringComparison.Ordinal)
            && text.StartsWith("/", StringComparison.Ordinal);

    public bool TryGetCompletionPath(string text, out string path)
    {
        path = text;
        if (text.Length >= 2 && text[0] == '"' && text[^1] == '"')
        {
            path = text[1..^1];
        }

        return IsDirectPath(path);
    }

    public IReadOnlyList<string> GetSuggestions(string text)
    {
        if (!TryGetCompletionPath(text, out var path))
        {
            return Array.Empty<string>();
        }

        var separatorIndex = path.LastIndexOf('/');
        var directory = path[..(separatorIndex + 1)];
        var prefix = path[(separatorIndex + 1)..];
        try
        {
            return _enumerateEntries(directory)
                .Where(entry => Path.GetFileName(entry).StartsWith(prefix, StringComparison.Ordinal))
                .Select(entry => (Path: entry, IsDirectory: _directoryExists(entry)))
                .OrderByDescending(entry => entry.IsDirectory)
                .ThenBy(entry => Path.GetFileName(entry.Path), StringComparer.Ordinal)
                .Take(MaximumSuggestions)
                .Select(entry => entry.IsDirectory && entry.Path[^1] != '/'
                    ? entry.Path + "/"
                    : entry.Path)
                .ToArray();
        }
        catch (IOException)
        {
            return Array.Empty<string>();
        }
        catch (UnauthorizedAccessException)
        {
            return Array.Empty<string>();
        }
        catch (ArgumentException)
        {
            return Array.Empty<string>();
        }
    }

    public bool TryAcceptNextPathSegment(string currentPath, string suggestion, out string acceptedPath)
    {
        acceptedPath = currentPath;
        if (!suggestion.StartsWith(currentPath, StringComparison.Ordinal)
            || suggestion.Length == currentPath.Length)
        {
            return false;
        }

        var remaining = suggestion[currentPath.Length..];
        var separatorStart = remaining.StartsWith("/", StringComparison.Ordinal) ? 1 : 0;
        var nextSeparatorIndex = remaining.IndexOf('/', separatorStart);
        var acceptedLength = nextSeparatorIndex < 0 ? remaining.Length : nextSeparatorIndex + 1;
        if (acceptedLength == 0)
        {
            return false;
        }

        acceptedPath = currentPath + remaining[..acceptedLength];
        return true;
    }

    public abstract ProcessStartInfo CreateOpenPathStartInfo(string path, bool isDirectory);

    public bool IsPathPrefix(string path, string prefix)
        => path.StartsWith(prefix, StringComparison.Ordinal);

    public bool IsUncDirectoryPathHint(string path) => false;

    public virtual bool TryCreateLaunchApplicationStartInfo(
        string path,
        bool isDirectory,
        IReadOnlyList<string> arguments,
        out ProcessStartInfo? startInfo)
    {
        startInfo = null;
        if (isDirectory || !_isExecutableFile(path))
        {
            return false;
        }

        startInfo = new ProcessStartInfo(path) { UseShellExecute = false };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        return true;
    }

    public bool TryResolveApplicationCommand(string command, out string executablePath)
    {
        executablePath = string.Empty;
        if (string.IsNullOrWhiteSpace(command)
            || command.Contains(Path.DirectorySeparatorChar)
            || command.Contains(Path.AltDirectorySeparatorChar))
        {
            return false;
        }

        foreach (var directory in (_pathProvider() ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(directory, command);
            if (_isExecutableFile(candidate))
            {
                executablePath = candidate;
                return true;
            }
        }

        return false;
    }

    private static bool IsExecutableFile(string path)
    {
        try
        {
            var mode = File.GetUnixFileMode(path);
            return (mode & (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute)) != 0;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            return false;
        }
    }
}
