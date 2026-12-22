using System;
using System.Collections.Generic;
using System.Linq;
using LaunchPad.Ignite.Core.Parsing;

namespace LaunchPad.Ignite.App.Services.Snippets;

public static class SnippetCompletion
{
    public static bool TryGetFilterPrefix(string inputText, out string prefix)
    {
        var trimmedInput = inputText.Trim();
        if (!trimmedInput.StartsWith('^'))
        {
            prefix = string.Empty;
            return false;
        }

        prefix = trimmedInput[1..].Trim();
        return true;
    }

    public static IReadOnlyList<string> Filter(IEnumerable<string> names, string inputText)
    {
        if (!TryGetFilterPrefix(inputText, out var prefix))
        {
            return Array.Empty<string>();
        }

        return names
            .Where(name => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .ToArray();
    }

    public static string BuildRunCommand(string name) => $"snippet run {name}";

    public static bool TryGetUsageText(string inputText, SnippetStore store, out string usage)
    {
        usage = string.Empty;
        var tokens = new CommandLineTokenizer().Tokenize(inputText);
        if (tokens.Count < 3
            || !string.Equals(tokens[0].Value, "snippet", StringComparison.OrdinalIgnoreCase)
            || !(string.Equals(tokens[1].Value, "run", StringComparison.OrdinalIgnoreCase)
                || string.Equals(tokens[1].Value, "show", StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        string? snippetName = null;
        foreach (var token in tokens.Skip(2))
        {
            var equalsIndex = token.Value.IndexOf('=');
            if (equalsIndex < 0)
            {
                if (snippetName is null)
                {
                    snippetName = token.Value;
                }
            }
            else if (string.Equals(token.Value[..equalsIndex], "name", StringComparison.OrdinalIgnoreCase))
            {
                snippetName = token.Value[(equalsIndex + 1)..];
            }
        }

        if (string.IsNullOrEmpty(snippetName) || store.Find(snippetName) is not { } snippet)
        {
            return false;
        }

        usage = string.Join(' ', new[] { $"snippet {tokens[1].Value.ToLowerInvariant()} {snippet.Metadata.Name}" }
            .Concat(snippet.Metadata.Arguments.Select(argument => $"{argument}=<{argument}>")));
        return true;
    }
}
