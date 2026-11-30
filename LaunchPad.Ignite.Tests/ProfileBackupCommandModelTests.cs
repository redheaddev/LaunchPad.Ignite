using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using LaunchPad.Ignite.App.Commands;
using LaunchPad.Ignite.App.Models;
using LaunchPad.Ignite.App.Services.Profiles;
using LaunchPad.Ignite.App.Services.Secrets;
using LaunchPad.Ignite.Core.Parsing;
using Xunit;

namespace LaunchPad.Ignite.Tests;

public sealed class ProfileBackupCommandModelTests
{
    [Fact]
    public async Task SecretBackupUsesMasterForAuthorizationAndSeparatePasswordForEncryption()
    {
        using var directory = new TemporaryDirectory();
        var backupService = new ProfileBackupService(Path.Combine(directory.Path, "profile"), "1.0.0");
        var dialog = new FakeSecretEntryDialogService("short", "backup-encryption-password");
        var secretStore = new FakeSecretStore(("api-key", "secret-value"));
        var model = new ProfileBackupCommandModel(
            backupService,
            secretStore,
            new FakeSecretAccessGate("short"),
            dialog);
        var commandDefinition = ProfileBackupCommandDefinitions.Backup;
        var defaultAction = commandDefinition.Actions.Single(action => action.Name == "default");
        var command = new ParsedCommand(
            commandDefinition,
            defaultAction,
            new Dictionary<string, string>())
        {
            Options = new HashSet<string>(["--with-secrets"], StringComparer.OrdinalIgnoreCase)
        };

        var result = await model.ExecuteAsync(command);

        Assert.True(result.Succeeded);
        Assert.Equal([false, true], dialog.ConfirmationRequests);
        Assert.Equal(
            ["Verify master password before backing up secrets", "Enter a password to encrypt backup secrets"],
            dialog.Titles);
        var backupPath = Assert.Single(backupService.GetBackupFiles());
        Assert.Equal("secret-value", backupService.ReadSecrets(backupPath, "backup-encryption-password")["api-key"]);
        Assert.Throws<InvalidDataException>(() => backupService.ReadSecrets(backupPath, "wrong-encryption-password"));

        var restoredSecretStore = new FakeSecretStore();
        var restoreDialog = new FakeSecretEntryDialogService("short", "backup-encryption-password");
        var restoreModel = new ProfileRestoreCommandModel(
            backupService,
            _ => Task.FromResult(ProfileRestoreChoice.RestoreWithoutBackup),
            restoredSecretStore,
            new FakeSecretAccessGate("short"),
            restoreDialog);
        var restoreDefinition = ProfileBackupCommandDefinitions.Restore;
        var restoreAction = restoreDefinition.Actions.Single(action => action.Name == "default");
        var restoreCommand = new ParsedCommand(
            restoreDefinition,
            restoreAction,
            new Dictionary<string, string> { ["file"] = Path.GetFileName(backupPath) });

        var restoreResult = await restoreModel.ExecuteAsync(restoreCommand);

        Assert.True(restoreResult.Succeeded);
        Assert.True(restoredSecretStore.TryGet("api-key", out var restoredSecret));
        Assert.Equal("secret-value", restoredSecret);
        Assert.Equal([false, false], restoreDialog.ConfirmationRequests);
    }

    private sealed class FakeSecretStore(params (string Name, string Value)[] secrets) : ISecretStore
    {
        private readonly Dictionary<string, string> _secrets = secrets.ToDictionary(
            secret => secret.Name,
            secret => secret.Value,
            StringComparer.OrdinalIgnoreCase);

        public IReadOnlyList<string> GetNames() => _secrets.Keys.ToArray();

        public bool TryGet(string name, out string value) => _secrets.TryGetValue(name, out value!);

        public void Set(string name, string value) => _secrets[name] = value;

        public bool Remove(string name) => _secrets.Remove(name);
    }

    private sealed class FakeSecretAccessGate(string masterPassword) : ISecretAccessGate
    {
        public bool HasMasterPassword => true;
        public bool IsUnlocked => false;
        public bool TrySetMasterPassword(string password) => false;
        public bool TryUnlock(string password) => TryVerifyPassword(password);
        public bool TryVerifyPassword(string password) => password == masterPassword;
        public void Lock()
        {
        }
    }

    private sealed class FakeSecretEntryDialogService(params string[] values) : ISecretEntryDialogService
    {
        private int _index;

        public List<string> Titles { get; } = [];
        public List<bool> ConfirmationRequests { get; } = [];

        public Task<string?> ShowAsync(string title, bool requireConfirmation)
        {
            Titles.Add(title);
            ConfirmationRequests.Add(requireConfirmation);
            return Task.FromResult<string?>(_index < values.Length ? values[_index++] : null);
        }

        public Task ShowSecretAsync(string title, string value) => Task.CompletedTask;
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            $"ignite-profile-backup-command-test-{Guid.NewGuid():N}");

        public TemporaryDirectory() => Directory.CreateDirectory(Path);

        public void Dispose()
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, recursive: true);
            }
        }
    }
}
