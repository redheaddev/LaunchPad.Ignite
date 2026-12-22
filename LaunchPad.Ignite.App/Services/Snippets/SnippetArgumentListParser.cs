using System;
using System.Collections.Generic;

namespace LaunchPad.Ignite.App.Services.Snippets;

public static class SnippetArgumentListParser
{
    public static IReadOnlyDictionary<string, string> Parse(string text)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var start = 0;
        var depth = 0;
        for (var index = 0; index <= text.Length; index++)
        {
            if (index < text.Length && text[index] == '(')
            {
                depth++;
            }
            else if (index < text.Length && text[index] == ')')
            {
                depth--;
                if (depth < 0)
                {
                    throw new ArgumentException("Argument list functions have unmatched parentheses.");
                }
            }

            if (index == text.Length || (text[index] == ',' && depth == 0))
            {
                var item = text[start..index].Trim();
                if (item.Length > 0)
                {
                    var separator = item.IndexOf('=');
                    if (separator <= 0 || separator == item.Length - 1
                        || !result.TryAdd(item[..separator].Trim(), item[(separator + 1)..].Trim()))
                    {
                        throw new ArgumentException("Use one list reference per argument, such as project=enum:ado:project.");
                    }
                }

                start = index + 1;
            }
        }

        if (depth != 0)
        {
            throw new ArgumentException("Argument list functions have unmatched parentheses.");
        }

        return result;
    }
}
