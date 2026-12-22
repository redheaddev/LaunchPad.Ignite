using LaunchPad.Ignite.Core.Execution;
using LaunchPad.Ignite.Core.Schema;

namespace LaunchPad.Ignite.Core.Lists;

public interface IArgumentValueProvider
{
    IReadOnlyList<string> GetValues(string reference);
}

public interface IArgumentValueDisplayProvider
{
    IReadOnlyList<string> GetDisplayValues(string reference);
}

public interface IAdditionalNamedArgumentProvider
{
    CommandArgumentDefinition? GetArgument(
        CommandDefinition command,
        CommandActionDefinition action,
        IReadOnlyDictionary<string, string> precedingArguments,
        string argumentName);
}

public interface ICommandListFunctionValueProvider
{
    event EventHandler? ValuesChanged;

    IReadOnlyList<CommandListItem> GetOrStart(string functionName, IReadOnlyList<string> arguments);
}
