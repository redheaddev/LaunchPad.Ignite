using Avalonia.Input;
using LaunchPad.Ignite.App.Services;
using LaunchPad.Ignite.App.Services.Completion;
using LaunchPad.Ignite.App.Services.Profiles;

namespace LaunchPad.Ignite.Tests;

public sealed class CommandEnterBehaviorTests
{
    [Fact]
    public void ApplicationSettingsExposeGhostTextDefault()
    {
        var setting = Assert.Single(new ApplicationSettingsLoader().Load(),
            item => item.QualifiedName == CommandEnterBehavior.SettingName);
        var options = Assert.IsAssignableFrom<IEnumerable<string>>(setting.Options);

        Assert.Equal("On", setting.DefaultValue);
        Assert.Contains("Off", options);
        Assert.Contains("On", options);
    }

    [Theory]
    [InlineData(KeyModifiers.None, false, CommandLaunchMode.Normal, false)]
    [InlineData(KeyModifiers.Shift, false, CommandLaunchMode.Normal, true)]
    [InlineData(KeyModifiers.Control, true, CommandLaunchMode.Normal, false)]
    [InlineData(KeyModifiers.Control | KeyModifiers.Shift, true, CommandLaunchMode.Normal, true)]
    [InlineData(KeyModifiers.Alt, false, CommandLaunchMode.DifferentUser, false)]
    [InlineData(KeyModifiers.Alt | KeyModifiers.Shift, false, CommandLaunchMode.DifferentUser, true)]
    [InlineData(KeyModifiers.Control | KeyModifiers.Alt, false, CommandLaunchMode.Elevated, false)]
    [InlineData(KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Shift, false, CommandLaunchMode.Elevated, true)]
    public void EnterModifiersChooseLaunchAndCompletionOverride(
        KeyModifiers modifiers, bool newWindow, CommandLaunchMode launchMode, bool invertCompletion)
    {
        var options = CommandEnterBehavior.GetOptions(modifiers);

        Assert.Equal(newWindow, options.NewWindow);
        Assert.Equal(launchMode, options.LaunchMode);
        Assert.Equal(invertCompletion, options.InvertCompletion);
    }

    [Theory]
    [InlineData(null, false, "example")]
    [InlineData(null, true, "exam")]
    [InlineData("Off", false, "exam")]
    [InlineData("Off", true, "example")]
    [InlineData("On", false, "example")]
    [InlineData("On", true, "exam")]
    public void EnterUsesConfiguredDefaultAndShiftInvertsIt(string? setting, bool shift, string expected)
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.Path, "settings.json");
        var settings = new ProfileSettingsStore(path);
        if (setting is not null)
        {
            settings.SetValue(CommandEnterBehavior.SettingName, setting);
        }

        var reloaded = new ProfileSettingsStore(path);
        var accept = CommandEnterBehavior.AcceptGhostText(reloaded, shift);

        Assert.Equal(expected, CommandEnterBehavior.GetSubmittedText("exam", "ple", accept));
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString());

        public TemporaryDirectory() => Directory.CreateDirectory(Path);

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
