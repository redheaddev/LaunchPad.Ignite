using System.Collections.Generic;
using System.Diagnostics;

namespace LaunchPad.Ignite.App.Services.DirectFiles;

public interface IDirectFilePathPlatform
{
    bool IsDirectPath(string text);

    bool TryGetCompletionPath(string text, out string path);

    IReadOnlyList<string> GetSuggestions(string text);

    bool TryAcceptNextPathSegment(string currentPath, string suggestion, out string acceptedPath);

    bool IsPathPrefix(string path, string prefix);

    bool IsUncDirectoryPathHint(string path);

    ProcessStartInfo CreateOpenPathStartInfo(string path, bool isDirectory);

    bool TryCreateLaunchApplicationStartInfo(
        string path,
        bool isDirectory,
        IReadOnlyList<string> arguments,
        out ProcessStartInfo? startInfo);

    bool TryResolveApplicationCommand(string command, out string executablePath);
}
