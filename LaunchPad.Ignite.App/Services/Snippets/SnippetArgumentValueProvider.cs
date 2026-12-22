using System;
using System.Collections.Generic;
using System.Linq;
using LaunchPad.Ignite.Core.Lists;
using LaunchPad.Ignite.Core.Schema;

namespace LaunchPad.Ignite.App.Services.Snippets;

public sealed class SnippetArgumentValueProvider(
    SnippetStore snippetStore,
    IArgumentValueProvider values) : IArgumentValueProvider, IArgumentValueDisplayProvider, IAdditionalNamedArgumentProvider
{
    public IReadOnlyList<string> GetValues(string reference) => values.GetValues(reference);

    public IReadOnlyList<string> GetDisplayValues(string reference)
        => values is IArgumentValueDisplayProvider display ? display.GetDisplayValues(reference) : [];

    public CommandArgumentDefinition? GetArgument(
        CommandDefinition command,
        CommandActionDefinition action,
        IReadOnlyDictionary<string, string> precedingArguments,
        string argumentName)
    {
        if (!string.Equals(command.QualifiedName, "snippet", StringComparison.OrdinalIgnoreCase)
            || !(string.Equals(action.Name, "show", StringComparison.OrdinalIgnoreCase)
                || string.Equals(action.Name, "run", StringComparison.OrdinalIgnoreCase))
            || !precedingArguments.TryGetValue("name", out var name))
        {
            return null;
        }

        var metadata = snippetStore.Find(name)?.Metadata;
        var reference = metadata?.ArgumentLists.FirstOrDefault(pair =>
            string.Equals(pair.Key, argumentName, StringComparison.OrdinalIgnoreCase)).Value;
        if (reference is null)
        {
            return null;
        }

        var source = reference.Trim();
        return source.StartsWith('@')
            ? new CommandArgumentDefinition(argumentName, ListMode: ListSelectionMode.Single, ListFunction: source)
            : new CommandArgumentDefinition(argumentName, Ref: source, ListMode: ListSelectionMode.Single);
    }
}
