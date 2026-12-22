using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace LaunchPad.Ignite.App.Services.Snippets;

public static class SnippetParameterResolver
{
    private static readonly Regex PowerShellReference = new(
        @"\$env:(?<name>[A-Za-z_][A-Za-z0-9_]*)\b|\$\{env:(?<bracedName>[A-Za-z_][A-Za-z0-9_]*)\}",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex ShellReference = new(
        @"\$(?<name>[A-Za-z_][A-Za-z0-9_]*)\b|\$\{(?<bracedName>[A-Za-z_][A-Za-z0-9_]*)\}",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static string Resolve(
        string type,
        string script,
        IReadOnlyDictionary<string, string> arguments,
        IReadOnlyList<string> allowedSecrets)
    {
        var referencePattern = string.Equals(type, "powershell", StringComparison.OrdinalIgnoreCase)
            ? PowerShellReference
            : ShellReference;
        var secrets = new HashSet<string>(allowedSecrets, StringComparer.OrdinalIgnoreCase);
        return referencePattern.Replace(script, match =>
        {
            var name = match.Groups["name"].Success
                ? match.Groups["name"].Value
                : match.Groups["bracedName"].Value;
            if (secrets.Contains(name))
            {
                return "[REDACTED]";
            }

            return arguments.TryGetValue(name, out var value) ? value : match.Value;
        });
    }
}
