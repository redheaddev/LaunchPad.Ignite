using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using LaunchPad.Ignite.App.Commands;
using LaunchPad.Ignite.App.Models;
using LaunchPad.Ignite.App.Services;
using LaunchPad.Ignite.App.Services.Completion;
using LaunchPad.Ignite.App.Services.Profiles;
using LaunchPad.Ignite.App.Services.Snippets;
using LaunchPad.Ignite.App.Services.Secrets;
using LaunchPad.Ignite.App.Services.Terminals;
using LaunchPad.Ignite.Core.Execution;
using LaunchPad.Ignite.Core.Completion;
using LaunchPad.Ignite.Core.Lists;
using LaunchPad.Ignite.Core.Parsing;
using LaunchPad.Ignite.Core.Schema;

namespace LaunchPad.Ignite.Tests;

public sealed class SnippetSupportTests
{
    [Fact]
    public void StorePersistsMetadataAndScriptAndSupportsRenameAndRemove()
    {
        using var directory = new TemporaryDirectory();
        var store = new SnippetStore(directory.Path);

        var saved = store.Save("deploy", "powershell", ["PROJECT"], ["TOKEN"], "Write-Output $env:TOKEN");
        var snippetDirectory = Path.Combine(directory.Path, "deploy");
        var metadataPath = Path.Combine(snippetDirectory, "metadata.json");
        var scriptPath = Path.Combine(snippetDirectory, "script.ps1");

        Assert.True(File.Exists(metadataPath));
        Assert.Equal("Write-Output $env:TOKEN", File.ReadAllText(scriptPath));
        Assert.Contains("\"allowedSecrets\"", File.ReadAllText(metadataPath), StringComparison.Ordinal);
        Assert.Equal(["deploy"], store.GetNames());
        Assert.Equal("PROJECT", Assert.Single(store.Find("DEPLOY")!.Metadata.Arguments));

        Assert.True(store.Rename("deploy", "release"));
        Assert.Equal("release", Assert.Single(store.GetAll()).Metadata.Name);
        Assert.True(Directory.Exists(Path.Combine(directory.Path, "release")));
        Assert.False(Directory.Exists(snippetDirectory));
        Assert.True(store.Remove("release"));
        Assert.Empty(store.GetNames());
    }

    [Fact]
    public void StoreRemovalDeletesMetadataByStableSnippetId()
    {
        using var directory = new TemporaryDirectory();
        var settings = new ProfileSettingsStore(Path.Combine(directory.Path, "settings.json"));
        var store = new SnippetStore(Path.Combine(directory.Path, "snippets"), settings);
        var snippet = store.Save("deploy", "powershell", [], [], "Write-Output 'ok'");
        settings.SetObjectMetadata(new ObjectMetadataRecord(
            MetadataObjectType.Snippet,
            snippet.Metadata.Id,
            new Dictionary<string, string> { ["notes"] = "owned by team" }));

        Assert.True(store.Rename("deploy", "release"));
        Assert.Equal("owned by team", settings.GetObjectMetadata(MetadataObjectType.Snippet, snippet.Metadata.Id).Values["notes"]);
        Assert.True(store.Remove("release"));
        Assert.Empty(settings.GetObjectMetadata(MetadataObjectType.Snippet, snippet.Metadata.Id).Values);
    }

    [Fact]
    public void StoreMigratesLegacyIdDirectoryToSnippetName()
    {
        using var directory = new TemporaryDirectory();
        var id = Guid.NewGuid().ToString("N");
        var legacyDirectory = Path.Combine(directory.Path, id);
        Directory.CreateDirectory(legacyDirectory);
        File.WriteAllText(Path.Combine(legacyDirectory, "metadata.json"), $$"""
            {
              "id": "{{id}}",
              "name": "deploy",
              "type": "powershell",
              "arguments": [],
              "allowedSecrets": []
            }
            """);
        File.WriteAllText(Path.Combine(legacyDirectory, "script.ps1"), "Write-Output 'migrated'");
        var store = new SnippetStore(directory.Path);

        var migrated = Assert.Single(store.GetAll());

        Assert.Equal("deploy", migrated.Metadata.Name);
        Assert.Equal("Write-Output 'migrated'", migrated.Script);
        Assert.True(Directory.Exists(Path.Combine(directory.Path, "deploy")));
        Assert.False(Directory.Exists(legacyDirectory));
    }

    [Fact]
    public void StoreRefusesToMigrateLegacyDirectoryOverExistingNameDirectory()
    {
        using var directory = new TemporaryDirectory();
        var store = new SnippetStore(directory.Path);
        store.Save("deploy", "powershell", [], [], "Write-Output 'current'");
        var id = Guid.NewGuid().ToString("N");
        var legacyDirectory = Path.Combine(directory.Path, id);
        Directory.CreateDirectory(legacyDirectory);
        File.WriteAllText(Path.Combine(legacyDirectory, "metadata.json"), $$"""
            {
              "id": "{{id}}",
              "name": "deploy",
              "type": "powershell",
              "arguments": [],
              "allowedSecrets": []
            }
            """);
        File.WriteAllText(Path.Combine(legacyDirectory, "script.ps1"), "Write-Output 'legacy'");

        Assert.Throws<InvalidDataException>(() => store.GetAll());
        Assert.True(Directory.Exists(legacyDirectory));
        Assert.Equal("Write-Output 'current'", File.ReadAllText(Path.Combine(directory.Path, "deploy", "script.ps1")));
    }

    [Fact]
    public void StoreRejectsInvalidNamesTypesAndOverlappingEnvironmentNames()
    {
        using var directory = new TemporaryDirectory();
        var store = new SnippetStore(directory.Path);

        Assert.Throws<ArgumentException>(() => store.Save("has space", "powershell", [], [], "Write-Output"));
        Assert.Throws<ArgumentException>(() => store.Save("build", "python", [], [], "print(1)"));
        Assert.Throws<ArgumentException>(() => store.Save("build", "powershell", ["TOKEN"], ["token"], "Write-Output"));
    }

    [Fact]
    public void ArgumentListReferencesPersistAndRejectUndeclaredArguments()
    {
        using var directory = new TemporaryDirectory();
        var store = new SnippetStore(directory.Path);
        store.Save("deploy", "powershell", ["project"], [], "Write-Output $env:project",
            new Dictionary<string, string> { ["project"] = "enum:ado:project" });

        Assert.Equal("enum:ado:project", store.Find("deploy")!.Metadata.ArgumentLists["project"]);
        Assert.Throws<ArgumentException>(() => store.Save("deploy", "powershell", ["project"], [], "script",
            new Dictionary<string, string> { ["branch"] = "enum:ado:project" }));
        Assert.Throws<ArgumentException>(() => store.Save("deploy", "powershell", ["project"], [], "script",
            new Dictionary<string, string> { ["project"] = "enum:" }));
        Assert.Equal("enum:ado:project", store.Find("deploy")!.Metadata.ArgumentLists["project"]);
    }

    [Fact]
    public void ArgumentListParserHandlesMultipleFunctionDependencies()
    {
        var mappings = SnippetArgumentListParser.Parse(
            "project=enum:ado:project, repo=@ado:repos(<project>), branch=@ado:branches(<project>, <repo>)");

        Assert.Equal("enum:ado:project", mappings["project"]);
        Assert.Equal("@ado:repos(<project>)", mappings["repo"]);
        Assert.Equal("@ado:branches(<project>, <repo>)", mappings["branch"]);
        Assert.Throws<ArgumentException>(() => SnippetArgumentListParser.Parse("repo=@ado:repos(<project>"));
        Assert.Throws<ArgumentException>(() => SnippetArgumentListParser.Parse("repo=@ado:repos(<project>), REPO=enum:other"));
    }

    [Theory]
    [InlineData("run")]
    [InlineData("show")]
    public void DependentListFunctionUsesPreviouslySuppliedSnippetArguments(string action)
    {
        using var directory = new TemporaryDirectory();
        var store = new SnippetStore(directory.Path);
        var lists = SnippetArgumentListParser.Parse("project=enum:ado:project, repo=@ado:repos(<project>)");
        store.Save("deploy", "powershell", ["project", "repo"], [], "Write-Output $env:repo", lists);
        Assert.Equal("@ado:repos(<project>)", store.Find("deploy")!.Metadata.ArgumentLists["repo"]);
        Assert.Throws<ArgumentException>(() => store.Save(
            "bad", "powershell", ["repo"], [], "script",
            new Dictionary<string, string> { ["repo"] = "@ado:repos(<project>)" }));
        var function = new CommandFunctionDefinition(
            "repos", null, [new CommandFunctionParameterDefinition("project")],
            Namespace: "ado", ReturnType: CommandFunctionReturnType.List)
        {
            MatchMode = ListMatchMode.Contains
        };
        var schema = new CommandSchema(
            [new CommandListDefinition("enum", "project", ["Architecture", "Claims"], Namespace: "ado")],
            [SnippetCommandDefinition.Definition])
        {
            Functions = [function]
        };
        var provider = new SnippetArgumentValueProvider(store, new CommandSchemaValueProvider(
            schema, new SnippetNamesArgumentValueProvider(store)));
        var functions = new FakeRepoListFunctionProvider();
        var catalog = new CommandCatalog(schema, ["snippet"]);
        var session = new CommandCompletionSession(catalog, provider, functions: schema.Functions,
            listFunctionValueProvider: functions);

        Assert.Empty(session.UpdateInputText($"snippet {action} deploy repo=").Items);
        Assert.Equal(0, functions.CallCount);
        Assert.Empty(session.UpdateInputText($"snippet {action} deploy project= repo=").Items);
        Assert.Equal(0, functions.CallCount);
        Assert.Empty(session.UpdateInputText($"snippet {action} deploy project=aim").Items);
        var state = session.UpdateInputText($"snippet {action} deploy project=Architecture repo=gni");
        Assert.Equal(["Ignite"], state.Items.Select(item => item.Value));
        Assert.Equal("ado:repos", functions.Name);
        Assert.Equal(["Architecture"], functions.Arguments);
        var selected = session.HandleKey(CommandInputKey.Tab);
        Assert.Equal($"snippet {action} deploy project=Architecture repo=Ignite", selected.InputText);
        Assert.Equal(CommandParseStatus.Valid, new CommandLineParser(catalog, provider).Parse(selected.InputText).Status);
        session.UpdateInputText($"snippet {action} project=Claims name=deploy repo=");
        Assert.Equal(["Claims"], functions.Arguments);
    }

    [Fact]
    public void DependentListRefreshDisplaysResultsAfterTheyLoad()
    {
        using var directory = new TemporaryDirectory();
        var store = new SnippetStore(directory.Path);
        store.Save("deploy", "powershell", ["project", "repo"], [], "script",
            new Dictionary<string, string> { ["repo"] = "@ado:repos(<project>)" });
        var schema = new CommandSchema([], [SnippetCommandDefinition.Definition]);
        var provider = new SnippetArgumentValueProvider(store, new CommandSchemaValueProvider(schema));
        var functionProvider = new FakeRepoListFunctionProvider { IsReady = false };
        var session = new CommandCompletionSession(new CommandCatalog(schema, ["snippet"]), provider,
            listFunctionValueProvider: functionProvider);

        Assert.Empty(session.UpdateInputText("snippet show deploy project=Architecture repo=").Items);
        functionProvider.IsReady = true;
        var refreshed = session.RefreshListFunctionValues();

        Assert.Equal(["Ignite", "Other"], refreshed.Items.Select(item => item.Value));
    }

    [Theory]
    [InlineData("show")]
    [InlineData("run")]
    public void NamedSnippetArgumentsCompleteFromConfiguredNamespacedEnum(string action)
    {
        using var directory = new TemporaryDirectory();
        var store = new SnippetStore(directory.Path);
        store.Save("deploy", "powershell", ["project", "branch"], [], "Write-Output $env:project",
            new Dictionary<string, string> { ["project"] = "enum:ado:project" });
        var schema = new CommandSchema(
            [new CommandListDefinition("enum", "project", ["Architecture", "Claims"], Namespace: "ado")],
            [SnippetCommandDefinition.Definition]);
        var provider = new SnippetArgumentValueProvider(store, new CommandSchemaValueProvider(
            schema, new SnippetNamesArgumentValueProvider(store)));
        var catalog = new CommandCatalog(schema, ["snippet"]);
        var session = new CommandCompletionSession(catalog, provider);

        var state = session.UpdateInputText($"snippet {action} deploy branch=main project=cl");

        Assert.Equal(["Claims"], state.Items.Select(item => item.Value));
        var selected = session.HandleKey(CommandInputKey.Tab);
        Assert.Equal($"snippet {action} deploy branch=main project=Claims", selected.InputText);
        var parsed = new CommandLineParser(catalog, provider).Parse(selected.InputText);
        Assert.Equal(CommandParseStatus.Valid, parsed.Status);
        Assert.Equal("Claims", parsed.ParsedCommand!.Arguments["project"]);
        Assert.Empty(session.UpdateInputText($"snippet {action} deploy branch=").Items);
        Assert.Equal(["Architecture", "Claims"], session.UpdateInputText($"snippet {action} name=deploy project=").Items.Select(item => item.Value));
        Assert.Equal(CommandParseStatus.Valid, new CommandLineParser(catalog, provider)
            .Parse($"snippet {action} deploy project=custom").Status);
    }

    [Fact]
    public void CaretFilterMatchesSnippetNamesAndBuildsRunCommand()
    {
        var matches = SnippetCompletion.Filter(["build", "Deploy", "destroy"], " ^de ");

        Assert.Equal(["Deploy", "destroy"], matches);
        Assert.Empty(SnippetCompletion.Filter(["build"], "build"));
        Assert.Equal("snippet run Deploy", SnippetCompletion.BuildRunCommand("Deploy"));
    }

    [Theory]
    [InlineData("snippet run deploy", "snippet run deploy project=<project> branch=<branch>")]
    [InlineData("snippet show deploy project=claims", "snippet show deploy project=<project> branch=<branch>")]
    [InlineData("SNIPPET SHOW name=DEPLOY", "snippet show deploy project=<project> branch=<branch>")]
    [InlineData("snippet show project=claims name=deploy", "snippet show deploy project=<project> branch=<branch>")]
    public void UsageIncludesDeclaredNamedArguments(string input, string expected)
    {
        using var directory = new TemporaryDirectory();
        var store = new SnippetStore(directory.Path);
        store.Save("deploy", "powershell", ["project", "branch"], [], "Write-Output $env:project");

        Assert.True(SnippetCompletion.TryGetUsageText(input, store, out var usage));
        Assert.Equal(expected, usage);
    }

    [Fact]
    public void UsageFallsBackForUnknownSnippetAndOtherActions()
    {
        using var directory = new TemporaryDirectory();
        var store = new SnippetStore(directory.Path);
        store.Save("deploy", "powershell", [], [], "Write-Output 'ok'");

        Assert.False(SnippetCompletion.TryGetUsageText("snippet show unknown", store, out _));
        Assert.False(SnippetCompletion.TryGetUsageText("snippet edit deploy", store, out _));
        Assert.True(SnippetCompletion.TryGetUsageText("snippet show deploy", store, out var usage));
        Assert.Equal("snippet show deploy", usage);
    }

    [Theory]
    [InlineData("Deploy", "de", "ploy")]
    [InlineData("Deploy", "DEP", "loy")]
    [InlineData("Deploy", "deploy", "")]
    [InlineData("Deploy", "x", "")]
    public void GhostSuffixReturnsUnmatchedCaseInsensitivePrefix(string candidate, string prefix, string expected)
    {
        Assert.Equal(expected, CompletionText.GetGhostSuffix(candidate, prefix));
    }

    [Fact]
    public void SnippetNameArgumentsUseSingleChoiceCompletion()
    {
        var actions = SnippetCommandDefinition.Definition.Actions;

        Assert.All(actions, action => Assert.Equal(ListSelectionMode.Single, action.Arguments[0].ListMode));
        Assert.True(actions.Single(action => action.Name == "set").Arguments[0].AllowCustomValues);
        Assert.True(actions.Single(action => action.Name == "show").AllowAdditionalNamedArguments);
    }

    [Theory]
    [InlineData("powershell", "$env:PROJECT / ${env:PROJECT} / $env:OTHER", "resolved / resolved / $env:OTHER")]
    [InlineData("shell", "$PROJECT / ${PROJECT} / $OTHER", "resolved / resolved / $OTHER")]
    public void ParameterResolverSubstitutesDeclaredValuesAndRedactsAllowedSecrets(
        string type,
        string script,
        string expected)
    {
        var resolved = SnippetParameterResolver.Resolve(
            type,
            script,
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["PROJECT"] = "resolved" },
            ["TOKEN"]);

        Assert.Equal(expected, resolved);
    }

    [Fact]
    public async Task ShowResolvesInlineAndPromptedArgumentsAndMasksSecrets()
    {
        using var directory = new TemporaryDirectory();
        var store = new SnippetStore(directory.Path);
        store.Save("deploy", "powershell", ["PROJECT", "ENVIRONMENT"], ["TOKEN"],
            "Write-Output \"$env:PROJECT $env:ENVIRONMENT $env:TOKEN\"");
        var dialog = new FakeSnippetDialogService(new Dictionary<string, string>
        {
            ["ENVIRONMENT"] = "test"
        });
        var model = new SnippetCommandModel(
            store,
            new FakeSecretStore(new Dictionary<string, string>()),
            dialog,
            new FakeSecretAccessGate(),
            new FakeSecretEntryDialogService(null),
            new FakeTerminalLauncher());

        var result = await model.ExecuteAsync(CreateCommand(
            "show",
            "deploy",
            ("PROJECT", "ignite")));

        Assert.True(result.Succeeded, result.Message);
        Assert.Equal(["ENVIRONMENT"], dialog.RequestedArguments);
        Assert.Equal("deploy", dialog.PreviewName);
        Assert.Equal("powershell", dialog.PreviewType);
        Assert.Equal("Write-Output \"ignite test [REDACTED]\"", dialog.PreviewScript);
    }

    [Fact]
    public async Task RunPassesArgumentsAndOnlyAllowedStoredSecretsToTerminal()
    {
        using var directory = new TemporaryDirectory();
        var store = new SnippetStore(directory.Path);
        store.Save("deploy", "powershell", ["PROJECT"], ["TOKEN"], "Write-Output $env:TOKEN");
        var secrets = new FakeSecretStore(new Dictionary<string, string>
        {
            ["TOKEN"] = "secret-value",
            ["OTHER"] = "unapproved-value"
        });
        var terminal = new FakeTerminalLauncher();
        var secretGate = new FakeSecretAccessGate { HasMasterPassword = true };
        var secretDialog = new FakeSecretEntryDialogService("correct");
        var dialog = new FakeSnippetDialogService(new Dictionary<string, string> { ["PROJECT"] = "ignite" });
        var model = new SnippetCommandModel(store, secrets, dialog, secretGate, secretDialog, terminal);

        var result = await model.ExecuteAsync(CreateRunCommand("deploy"));

        Assert.True(result.Succeeded, result.Message);
        Assert.Equal("correct", secretGate.LastPassword);
        Assert.Equal("PROJECT", Assert.Single(dialog.RequestedArguments));
        Assert.Equal("secret-value", terminal.Environment!["TOKEN"]);
        Assert.Equal("ignite", terminal.Environment["PROJECT"]);
        Assert.DoesNotContain("OTHER", terminal.Environment.Keys);
        Assert.Equal("powershell", terminal.Type);
        Assert.True(File.Exists(terminal.ScriptPath));
    }

    [Fact]
    public async Task RunUsesInlineArgumentsWithoutShowingTheArgumentsDialog()
    {
        using var directory = new TemporaryDirectory();
        var store = new SnippetStore(directory.Path);
        store.Save("deploy", "powershell", ["PROJECT", "AD_USERNAME"], [], "Write-Output $env:PROJECT");
        var terminal = new FakeTerminalLauncher();
        var dialog = new FakeSnippetDialogService(new Dictionary<string, string>());
        var model = new SnippetCommandModel(
            store,
            new FakeSecretStore(new Dictionary<string, string>()),
            dialog,
            new FakeSecretAccessGate(),
            new FakeSecretEntryDialogService(null),
            terminal);

        var result = await model.ExecuteAsync(CreateRunCommand(
            "deploy",
            ("project", "ignite"),
            ("AD_USERNAME", "andmil")));

        Assert.True(result.Succeeded, result.Message);
        Assert.Empty(dialog.RequestedArguments);
        Assert.Equal("ignite", terminal.Environment!["PROJECT"]);
        Assert.Equal("andmil", terminal.Environment["AD_USERNAME"]);
    }

    [Fact]
    public async Task RunPromptsOnlyForArgumentsNotProvidedInline()
    {
        using var directory = new TemporaryDirectory();
        var store = new SnippetStore(directory.Path);
        store.Save("deploy", "powershell", ["PROJECT", "ENVIRONMENT"], [], "Write-Output $env:PROJECT");
        var terminal = new FakeTerminalLauncher();
        var dialog = new FakeSnippetDialogService(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["ENVIRONMENT"] = "test"
        });
        var model = new SnippetCommandModel(
            store,
            new FakeSecretStore(new Dictionary<string, string>()),
            dialog,
            new FakeSecretAccessGate(),
            new FakeSecretEntryDialogService(null),
            terminal);

        var result = await model.ExecuteAsync(CreateRunCommand("deploy", ("PROJECT", "ignite")));

        Assert.True(result.Succeeded, result.Message);
        Assert.Equal(["ENVIRONMENT"], dialog.RequestedArguments);
        Assert.Equal("ignite", terminal.Environment!["PROJECT"]);
        Assert.Equal("test", terminal.Environment["ENVIRONMENT"]);
    }

    [Fact]
    public async Task RunRejectsInlineArgumentNotDeclaredBySnippet()
    {
        using var directory = new TemporaryDirectory();
        var store = new SnippetStore(directory.Path);
        store.Save("deploy", "powershell", ["PROJECT"], [], "Write-Output $env:PROJECT");
        var dialog = new FakeSnippetDialogService(new Dictionary<string, string>());
        var model = new SnippetCommandModel(
            store,
            new FakeSecretStore(new Dictionary<string, string>()),
            dialog,
            new FakeSecretAccessGate(),
            new FakeSecretEntryDialogService(null),
            new FakeTerminalLauncher());

        var result = await model.ExecuteAsync(CreateRunCommand("deploy", ("UNKNOWN", "value")));

        Assert.False(result.Succeeded);
        Assert.Contains("does not declare", result.Message, StringComparison.Ordinal);
        Assert.Empty(dialog.RequestedArguments);
    }

    private static ParsedCommand CreateRunCommand(string name, params (string Name, string Value)[] arguments)
        => CreateCommand("run", name, arguments);

    private static ParsedCommand CreateCommand(
        string actionName,
        string name,
        params (string Name, string Value)[] arguments)
    {
        var definition = SnippetCommandDefinition.Definition;
        var action = definition.Actions.Single(candidate => candidate.Name == actionName);
        var suppliedArguments = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["name"] = name
        };
        foreach (var (argumentName, value) in arguments)
        {
            suppliedArguments.Add(argumentName, value);
        }

        return new ParsedCommand(
            definition,
            action,
            suppliedArguments);
    }

    private sealed class FakeSnippetDialogService : ISnippetDialogService
    {
        private readonly IReadOnlyDictionary<string, string> _argumentValues;

        public FakeSnippetDialogService(IReadOnlyDictionary<string, string> argumentValues)
        {
            _argumentValues = argumentValues;
        }

        public IReadOnlyList<string> RequestedArguments { get; private set; } = [];

        public string? PreviewName { get; private set; }

        public string? PreviewType { get; private set; }

        public string? PreviewScript { get; private set; }

        public Task<SnippetEditorResult?> ShowEditorAsync(string name, SnippetDefinition? snippet, IReadOnlyList<string> availableSecrets)
            => Task.FromResult<SnippetEditorResult?>(null);

        public Task<bool> ConfirmRemoveAsync(string name) => Task.FromResult(false);

        public Task<IReadOnlyDictionary<string, string>?> ShowArgumentsAsync(string name, IReadOnlyList<string> arguments)
        {
            RequestedArguments = arguments.ToArray();
            return Task.FromResult<IReadOnlyDictionary<string, string>?>(_argumentValues);
        }

        public Task<bool> ShowPreviewAsync(string name, string type, string script)
        {
            PreviewName = name;
            PreviewType = type;
            PreviewScript = script;
            return Task.FromResult(true);
        }
    }

    private sealed class FakeRepoListFunctionProvider : ICommandListFunctionValueProvider
    {
        public event EventHandler? ValuesChanged
        {
            add { }
            remove { }
        }

        public int CallCount { get; private set; }

        public string? Name { get; private set; }

        public bool IsReady { get; set; } = true;

        public IReadOnlyList<string> Arguments { get; private set; } = [];

        public IReadOnlyList<CommandListItem> GetOrStart(string functionName, IReadOnlyList<string> arguments)
        {
            CallCount++;
            Name = functionName;
            Arguments = arguments.ToArray();
            return IsReady ? [new CommandListItem("Ignite"), new CommandListItem("Other")] : [];
        }
    }

    private sealed class FakeSecretStore : ISecretStore
    {
        private readonly IReadOnlyDictionary<string, string> _values;

        public FakeSecretStore(IReadOnlyDictionary<string, string> values)
        {
            _values = values;
        }

        public IReadOnlyList<string> GetNames() => _values.Keys.ToArray();

        public bool TryGet(string name, out string value) => _values.TryGetValue(name, out value!);

        public void Set(string name, string value) => throw new NotSupportedException();

        public bool Remove(string name) => throw new NotSupportedException();
    }

    private sealed class FakeSecretAccessGate : ISecretAccessGate
    {
        public bool HasMasterPassword { get; init; }

        public bool IsUnlocked { get; private set; }

        public string? LastPassword { get; private set; }

        public bool TrySetMasterPassword(string password) => throw new NotSupportedException();

        public bool TryUnlock(string password)
        {
            LastPassword = password;
            IsUnlocked = password == "correct";
            return IsUnlocked;
        }

        public bool TryVerifyPassword(string password)
        {
            LastPassword = password;
            return password == "correct";
        }

        public void Lock() => IsUnlocked = false;
    }

    private sealed class FakeSecretEntryDialogService : ISecretEntryDialogService
    {
        private readonly string? _value;

        public FakeSecretEntryDialogService(string? value)
        {
            _value = value;
        }

        public Task<string?> ShowAsync(string title, bool requireConfirmation) => Task.FromResult(_value);

        public Task ShowSecretAsync(string title, string value) => Task.CompletedTask;
    }

    private sealed class FakeTerminalLauncher : ISecretTerminalLauncher
    {
        public string? ScriptPath { get; private set; }

        public string? Type { get; private set; }

        public IReadOnlyDictionary<string, string>? Environment { get; private set; }

        public void OpenShell(IReadOnlyDictionary<string, string> environment, string? workingDirectory)
            => throw new NotSupportedException();

        public void RunScript(string scriptPath, string type, IReadOnlyDictionary<string, string> environment)
        {
            ScriptPath = scriptPath;
            Type = type;
            Environment = new Dictionary<string, string>(environment, StringComparer.OrdinalIgnoreCase);
        }
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, recursive: true);
            }
        }
    }
}
