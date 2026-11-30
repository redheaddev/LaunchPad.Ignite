using System;
using System.Collections.Generic;
using System.Linq;
using LaunchPad.Ignite.App.Models;
using LaunchPad.Ignite.App.Services.DirectFiles;
using LaunchPad.Ignite.Core.Execution;
using LaunchPad.Ignite.Core.Parsing;

namespace LaunchPad.Ignite.App.Services;

public sealed record CommandInputRoutingResult(
    CommandParseResult ParseResult,
    bool ParsedWithNewWindowOption,
    CommandExecutionResult? ExecutionResult);

public sealed class CommandInputRouter
{
    private readonly CommandLineParser _parser;
    private readonly DirectFilePathHandler _directFilePathHandler;
    private readonly UrlCommandModel _urlCommandModel;

    public CommandInputRouter(
        CommandLineParser parser,
        DirectFilePathHandler directFilePathHandler,
        UrlCommandModel urlCommandModel)
    {
        _parser = parser;
        _directFilePathHandler = directFilePathHandler;
        _urlCommandModel = urlCommandModel;
    }

    public CommandInputRoutingResult Route(
        string input,
        bool allowDirectExecution,
        bool newWindow,
        Func<ParsedCommand, bool> supportsNewWindowOption,
        Func<ParsedCommand, bool>? supportsWithSecretsOption = null)
    {
        var parseResult = _parser.Parse(input);
        if (allowDirectExecution && _directFilePathHandler.TryOpen(input, out var directFileResult))
        {
            return new CommandInputRoutingResult(parseResult, false, directFileResult);
        }

        if (allowDirectExecution
            && parseResult.Status == CommandParseStatus.Invalid
            && _directFilePathHandler.TryLaunchCommand(input, out var directCommandResult))
        {
            return new CommandInputRoutingResult(parseResult, false, directCommandResult);
        }

        var hasNewWindowOption = UrlCommandModel.TryRemoveNewWindowOption(input, out var textWithoutNewWindowOption);
        if (allowDirectExecution
            && _urlCommandModel.TryExecuteDirectUrl(input, out var directUrlResult, newWindow))
        {
            return new CommandInputRoutingResult(parseResult, false, directUrlResult);
        }

        if (allowDirectExecution
            && hasNewWindowOption
            && _urlCommandModel.TryExecuteDirectUrl(textWithoutNewWindowOption, out directUrlResult, newWindow: true))
        {
            return new CommandInputRoutingResult(parseResult, false, directUrlResult);
        }

        var hasWithSecretsOption = TryRemoveOption(input, "--with-secrets", out _);
        var optionFreeInput = hasNewWindowOption ? textWithoutNewWindowOption : input;
        if (hasWithSecretsOption)
        {
            TryRemoveOption(optionFreeInput, "--with-secrets", out optionFreeInput);
        }

        var parsedWithNewWindowOption = false;
        if (hasNewWindowOption || hasWithSecretsOption)
        {
            var optionFreeParseResult = _parser.Parse(optionFreeInput);
            if (optionFreeParseResult.Status == CommandParseStatus.Valid)
            {
                var parsedCommand = optionFreeParseResult.ParsedCommand!;
                if ((!hasNewWindowOption || supportsNewWindowOption(parsedCommand))
                    && (!hasWithSecretsOption || supportsWithSecretsOption?.Invoke(parsedCommand) == true))
                {
                    if (hasWithSecretsOption)
                    {
                        var options = new HashSet<string>(parsedCommand.Options, StringComparer.OrdinalIgnoreCase)
                        {
                            "--with-secrets"
                        };
                        parsedCommand = parsedCommand with { Options = options };
                    }

                    parseResult = optionFreeParseResult with { ParsedCommand = parsedCommand };
                    parsedWithNewWindowOption = hasNewWindowOption;
                }
            }
        }

        return new CommandInputRoutingResult(parseResult, parsedWithNewWindowOption, null);
    }

    private static bool TryRemoveOption(string input, string option, out string textWithoutOption)
    {
        var tokens = new CommandLineTokenizer().Tokenize(input)
            .Where(token => string.Equals(token.Value, option, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(token => token.Start)
            .ToArray();
        if (tokens.Length == 0)
        {
            textWithoutOption = input;
            return false;
        }

        textWithoutOption = input;
        foreach (var token in tokens)
        {
            textWithoutOption = textWithoutOption.Remove(token.Start, token.Length);
        }

        textWithoutOption = textWithoutOption.Trim();
        return true;
    }
}
