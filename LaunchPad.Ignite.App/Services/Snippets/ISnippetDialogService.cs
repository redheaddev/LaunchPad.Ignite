using System.Collections.Generic;
using System.Threading.Tasks;
using LaunchPad.Ignite.App.Models;

namespace LaunchPad.Ignite.App.Services.Snippets;

public interface ISnippetDialogService
{
    Task<SnippetEditorResult?> ShowEditorAsync(
        string name,
        SnippetDefinition? snippet,
        IReadOnlyList<string> availableSecrets);

    Task<bool> ConfirmRemoveAsync(string name);

    Task<IReadOnlyDictionary<string, string>?> ShowArgumentsAsync(string name, IReadOnlyList<string> arguments);

    Task<bool> ShowPreviewAsync(string name, string type, string script);
}

public sealed record SnippetEditorResult(
    string Type,
    IReadOnlyList<string> Arguments,
    IReadOnlyList<string> AllowedSecrets,
    string Script)
{
    public IReadOnlyDictionary<string, string> ArgumentLists { get; init; } = new Dictionary<string, string>();
}
