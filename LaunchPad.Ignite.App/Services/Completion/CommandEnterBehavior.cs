using Avalonia.Input;
using LaunchPad.Ignite.App.Services.Profiles;

namespace LaunchPad.Ignite.App.Services.Completion;

public readonly record struct CommandEnterOptions(bool NewWindow, CommandLaunchMode LaunchMode, bool InvertCompletion);

public static class CommandEnterBehavior
{
    public const string SettingName = "app:acceptGhostTextOnEnter";

    public static bool AcceptGhostText(ProfileSettingsStore settings, bool invertCompletion)
        => string.Equals(settings.GetValue(SettingName, "On"), "On", System.StringComparison.OrdinalIgnoreCase)
            != invertCompletion;

    public static string GetSubmittedText(string input, string ghostText, bool acceptGhostText)
        => acceptGhostText ? input + ghostText : input;

    public static CommandEnterOptions GetOptions(KeyModifiers modifiers)
    {
        var control = modifiers.HasFlag(KeyModifiers.Control);
        var alt = modifiers.HasFlag(KeyModifiers.Alt);
        return new CommandEnterOptions(
            control && !alt,
            control && alt ? CommandLaunchMode.Elevated : alt ? CommandLaunchMode.DifferentUser : CommandLaunchMode.Normal,
            modifiers.HasFlag(KeyModifiers.Shift));
    }
}
