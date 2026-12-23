// The CLI --syntax-* options deliberately keep the legacy
// semantics (an empty token disables a command, duplicates
// resolve deterministically) that BrainfuckAlphabet cannot
// express, so the legacy form is the CLI's syntax type.
#pragma warning disable CS0618
using Esolang.Brainfuck.Interpreter.Step;
using Esolang.Brainfuck.Processor;
using Esolang.Interpreter;
using System.CommandLine;
using System.Text;
using System.Text.Json;


namespace Esolang.Brainfuck.Interpreter;

/// <summary>
/// Extension methods that compose Brainfuck CLI commands.
/// </summary>
public static class BrainfuckInterpreterExtensions
{
    /// <summary>
    /// Adds a command that executes Brainfuck code with the specified syntax options.
    /// </summary>
    /// <typeparam name="T">The command type.</typeparam>
    /// <param name="command">The command to add the Brainfuck commands to.</param>
    /// <returns>The same command, for chaining.</returns>
    public static T AddBrainfuckCommands<T>(this T command)
        where T : Command
    {
        var binder = command.AddDefaultGlobalOptions();
        return command
                .AddDefaultCommand(binder)
                .AddParseCommand(binder)
                .AddStepCommand(binder)
                .AddStateCommand(binder);
    }
    /// <summary>
    /// Adds global options that represent Brainfuck syntax configuration.
    /// The options are recursive so they can be given before or after
    /// a subcommand (<c>parse</c> / <c>step</c>), not only at the root.
    /// <c>--syntax-preset standard|ook</c> selects the base syntax the
    /// individual <c>--syntax-*</c> options override; it cannot be
    /// combined with <c>--syntax-no-use-default-value</c>.
    /// </summary>
    /// <param name="rootCommand">The target root command.</param>
    /// <returns>A binder that groups the added options.</returns>
    public static BrainfuckOptionBinder AddDefaultGlobalOptions<T>(this T rootCommand)
        where T : Command
    {
        var noUseDefaultValue = new Option<bool>("--syntax-no-use-default-value", "-snd")
        {
            Description = SR.Get("SyntaxNoUseDefaultValueDescription"),
            DefaultValueFactory = _ => false,
            Recursive = true,
        };
        rootCommand.Options.Add(noUseDefaultValue);
        var preset = new Option<string?>("--syntax-preset")
        {
            DefaultValueFactory = _ => null,
            Description = SR.Get("SyntaxPresetDescription"),
            Recursive = true,
        };
        rootCommand.Options.Add(preset);
        var incrementPointer = new Option<string?>("--syntax-increment-pointer", "-sip")
        {
            DefaultValueFactory = _ => null,
            Description = SR.Get("SyntaxIncrementPointerDescription"),
            Recursive = true,
        };
        rootCommand.Options.Add(incrementPointer);
        var decrementPointer = new Option<string?>("--syntax-decrement-pointer", "--syntax-dencrement-pointer", "-sdp")
        {
            DefaultValueFactory = _ => null,
            Description = SR.Get("SyntaxDecrementPointerDescription"),
            Recursive = true,
        };
        rootCommand.Options.Add(decrementPointer);
        var incrementCurrent = new Option<string?>("--syntax-increment-current", "-sic")
        {
            DefaultValueFactory = _ => null,
            Description = SR.Get("SyntaxIncrementCurrentDescription"),
            Recursive = true,
        };
        rootCommand.Options.Add(incrementCurrent);
        var decrementCurrent = new Option<string?>("--syntax-decrement-current", "-sdc")
        {
            DefaultValueFactory = _ => null,
            Description = SR.Get("SyntaxDecrementCurrentDescription"),
            Recursive = true,
        };
        rootCommand.Options.Add(decrementCurrent);
        var output = new Option<string?>("--syntax-output", "-so")
        {
            DefaultValueFactory = _ => null,
            Description = SR.Get("SyntaxOutputDescription"),
            Recursive = true,
        };
        rootCommand.Options.Add(output);
        var input = new Option<string?>("--syntax-input", "-si")
        {
            DefaultValueFactory = _ => null,
            Description = SR.Get("SyntaxInputDescription"),
            Recursive = true,
        };
        rootCommand.Options.Add(input);
        var begin = new Option<string?>("--syntax-begin", "-sb") { DefaultValueFactory = _ => null, Description = SR.Get("SyntaxBeginDescription"), Recursive = true };
        rootCommand.Options.Add(begin);
        var end = new Option<string?>("--syntax-end", "-se") { DefaultValueFactory = _ => null, Description = SR.Get("SyntaxEndDescription"), Recursive = true };
        rootCommand.Options.Add(end);
        return new(
            noUseDefaultValue: noUseDefaultValue,
            incrementPointer: incrementPointer,
            decrementPointer: decrementPointer,
            incrementCurrent: incrementCurrent,
            decrementCurrent: decrementCurrent,
            output: output,
            input: input,
            begin: begin,
            end: end,
            preset: preset
        );
    }
    /// <summary>
    /// Configures the default execution command. Without the bounded
    /// execution options (<c>--state</c>, <c>--max-steps</c>,
    /// <c>--input</c>, <c>--input-closed</c>, <c>--json</c>,
    /// <c>--timeout-ms</c>, <c>--max-output-bytes</c>) this is the
    /// historical interactive execution: source is required and I/O
    /// is connected to the console. With any of them, execution goes
    /// through the shared step engine (the same core as the MCP
    /// <c>brainfuck_run</c> tool): source may be omitted when
    /// <c>--state</c> embeds it, input comes from <c>--input</c>
    /// (reads past the end yield NUL), program output goes to stdout,
    /// and the status and state token are reported on stderr (or as
    /// JSON on stdout with <c>--json</c>). Unlike the MCP tools there
    /// are no server-side caps, and custom-syntax state tokens resume
    /// because the token stores the effective syntax.
    /// </summary>
    /// <param name="rootCommand">The target root command.</param>
    /// <param name="option">The syntax option binder.</param>
    /// <returns>The configured root command.</returns>
    public static T AddDefaultCommand<T>(this T rootCommand, BrainfuckOptionBinder option)
        where T : Command
    {
        rootCommand.Description = SR.Get("RootCommandDescription");
        Argument<string?> sourceArgument = new("source")
        {
            Description = SR.Get("SourceArgumentDescription"),
            Arity = ArgumentArity.ZeroOrOne,
        };
        rootCommand.Arguments.Add(sourceArgument);
        var stateOption = StateOption();
        var maxStepsOption = new Option<long?>("--max-steps")
        {
            Description = SR.Get("MaxStepsOptionDescription"),
            DefaultValueFactory = _ => null,
            Recursive = false,
        };
        var inputOption = InputOption();
        var inputClosedOption = InputClosedOption();
        var jsonOption = JsonOption();
        var timeoutOption = TimeoutOption();
        var maxOutputOption = MaxOutputOption();
        rootCommand.Options.Add(stateOption);
        rootCommand.Options.Add(maxStepsOption);
        rootCommand.Options.Add(inputOption);
        rootCommand.Options.Add(inputClosedOption);
        rootCommand.Options.Add(jsonOption);
        rootCommand.Options.Add(timeoutOption);
        rootCommand.Options.Add(maxOutputOption);
        rootCommand.SetAction(async (result, cancellationToken) =>
        {
            var source = result.GetValue(sourceArgument);
            var state = result.GetValue(stateOption);
            var maxSteps = result.GetValue(maxStepsOption);
            var input = result.GetValue(inputOption);
            var inputClosed = result.GetValue(inputClosedOption);
            var json = result.GetValue(jsonOption);
            var timeoutMs = result.GetValue(timeoutOption);
            var maxOutputBytes = result.GetValue(maxOutputOption);
            var bounded = state is not null || maxSteps is not null
                || input is not null || inputClosed || json
                || timeoutMs is not null || maxOutputBytes is not null;
            if (!bounded)
            {
                if (option.GetSyntaxValidationError(result) is { } syntaxError)
                {
                    result.InvocationConfiguration.Error.WriteLine(syntaxError);
                    return 1;
                }
                if (source is null)
                {
                    result.InvocationConfiguration.Error.WriteLine(
                        SR.Get("SourceOrStateRequiredError"));
                    return 1;
                }
                var processor = new BrainfuckProcessor(
                    source: source, sourceOptions: option.GetValue(result));
                return await processor.RunToConsoleAsync(cancellationToken);
            }
            return await ExecuteRootAsync(
                result, option, source, state, maxSteps, input,
                inputClosed, json, timeoutMs, maxOutputBytes,
                cancellationToken);
        });
        return rootCommand;
    }

    static async Task<int> ExecuteRootAsync(
        ParseResult result,
        BrainfuckOptionBinder option,
        string? source,
        string? state,
        long? maxSteps,
        string? input,
        bool inputClosed,
        bool json,
        int? timeoutMs,
        long? maxOutputBytes,
        CancellationToken cancellationToken)
    {
        var output = result.InvocationConfiguration.Output;
        var error = result.InvocationConfiguration.Error;
        var validationError = option.GetSyntaxValidationError(result)
            ?? (state is null && source is null
                ? SR.Get("SourceOrStateRequiredError")
                : maxSteps is < 0
                    ? SR.Get("MaxStepsNegativeError")
                    : timeoutMs is <= 0 || maxOutputBytes is <= 0
                        ? SR.Get("TimeoutOutputPositiveError")
                        : null);
        if (validationError is not null)
            return BrainfuckStepDisplay.WriteRunResult(
                BrainfuckStepEngine.InvalidRun(validationError), json, output, error);
        try
        {
            var (inputBytes, stdinClosed) = await ReadInputAsync(input, cancellationToken);
            var effectiveOptions = EffectiveOptions(option, result);
            var expectedOptions = state is not null && option.HasExplicitSyntaxOptions(result)
                ? effectiveOptions
                : (BrainfuckOptions?)null;
            var runResult = state is null
                ? await BrainfuckStepEngine.RunAsync(
                    source!, effectiveOptions, inputBytes,
                    inputClosed || stdinClosed, maxSteps, timeoutMs,
                    maxOutputBytes, includeStateSource: true, cancellationToken)
                : await BrainfuckStepEngine.ResumeRunAsync(
                    state, source, expectedOptions, inputBytes,
                    inputClosed || stdinClosed, maxSteps, timeoutMs,
                    maxOutputBytes, includeStateSource: true,
                    BrainfuckStateTokenSyntaxPolicy.Any, maxSourceLength: int.MaxValue,
                    cancellationToken);
            return BrainfuckStepDisplay.WriteRunResult(runResult, json, output, error);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Ctrl+C: exit quietly with the shell convention code.
            return 130;
        }
    }

    /// <summary>
    /// Adds the <c>step</c> subcommand: execute up to a total step
    /// count (default 1,000, <c>0</c> for the initial state, no upper
    /// limit) and show the machine state, or resume incrementally
    /// from a <c>--state</c> token with <c>--advance-steps</c>. This
    /// is the CLI counterpart of the MCP <c>brainfuck_step</c> tool
    /// with the same semantics and, under <c>--json</c>, the same
    /// result shape including <c>stateToken</c>; program output goes
    /// to stdout and the state report to stderr. Input is supplied
    /// in full with <c>--input</c> (<c>-</c> reads stdin and closes
    /// the input); exhausting it stops with <c>waiting_input</c>
    /// (exit code 3) unless <c>--input-closed</c> declares it
    /// complete. Timeout and output limits apply only when
    /// <c>--timeout-ms</c> / <c>--max-output-bytes</c> are given.
    /// Custom syntax (<c>--syntax-preset</c> and the individual
    /// <c>--syntax-*</c> options) is supported and stored in issued
    /// state tokens, so resuming needs no syntax options; explicitly
    /// specifying a different syntax than the token's is an error.
    /// </summary>
    /// <param name="rootCommand">The target root command.</param>
    /// <param name="option">The syntax option binder.</param>
    /// <returns>The configured command.</returns>
    /// <typeparam name="T">The type of the root command.</typeparam>
    public static T AddStepCommand<T>(this T rootCommand, BrainfuckOptionBinder option)
        where T : Command
    {
        var stepCommand = new Command("step", SR.Get("StepCommandDescription"));
        var sourceArgument = new Argument<string?>("source")
        {
            Description = SR.Get("SourceArgumentDescription"),
            Arity = ArgumentArity.ZeroOrOne,
        };
        stepCommand.Arguments.Add(sourceArgument);
        var stepsOption = new Option<long?>("--steps")
        {
            Description = SR.Get("StepsOptionDescription"),
            DefaultValueFactory = _ => null,
            Recursive = false,
        };
        var advanceStepsOption = new Option<long?>("--advance-steps")
        {
            Description = SR.Get("AdvanceStepsOptionDescription"),
            DefaultValueFactory = _ => null,
            Recursive = false,
        };
        var stateOption = StateOption();
        var inputOption = InputOption();
        var inputClosedOption = InputClosedOption();
        var jsonOption = JsonOption();
        var timeoutOption = TimeoutOption();
        var maxOutputOption = MaxOutputOption();
        stepCommand.Options.Add(stepsOption);
        stepCommand.Options.Add(advanceStepsOption);
        stepCommand.Options.Add(stateOption);
        stepCommand.Options.Add(inputOption);
        stepCommand.Options.Add(inputClosedOption);
        stepCommand.Options.Add(jsonOption);
        stepCommand.Options.Add(timeoutOption);
        stepCommand.Options.Add(maxOutputOption);
        stepCommand.SetAction(async (result, cancellationToken) =>
            await ExecuteStepAsync(
                result, option,
                result.GetValue(sourceArgument),
                result.GetValue(stepsOption),
                result.GetValue(advanceStepsOption),
                result.GetValue(stateOption),
                result.GetValue(inputOption),
                result.GetValue(inputClosedOption),
                result.GetValue(jsonOption),
                result.GetValue(timeoutOption),
                result.GetValue(maxOutputOption),
                cancellationToken));
        rootCommand.Add(stepCommand);
        return rootCommand;
    }

    static async Task<int> ExecuteStepAsync(
        ParseResult result,
        BrainfuckOptionBinder option,
        string? source,
        long? steps,
        long? advanceSteps,
        string? state,
        string? input,
        bool inputClosed,
        bool json,
        int? timeoutMs,
        long? maxOutputBytes,
        CancellationToken cancellationToken)
    {
        var output = result.InvocationConfiguration.Output;
        var error = result.InvocationConfiguration.Error;
        // Reported requestedSteps mirrors the MCP tool: the steps
        // request when re-executing, the advance request when
        // resuming (the engine adds the previous cumulative count
        // once the token is read), clamped at zero for negatives.
        var requestedSteps = state is null
            ? Math.Max(0, steps ?? DefaultSteps)
            : Math.Max(0, advanceSteps ?? DefaultSteps);
        var validationError = option.GetSyntaxValidationError(result)
            ?? (state is not null && steps is not null
                ? SR.Get("StepsAndStateError")
                : state is null && advanceSteps is not null
                    ? SR.Get("AdvanceStepsRequiresStateError")
                    : state is null && source is null
                        ? SR.Get("SourceOrStateRequiredError")
                        : steps is < 0 || advanceSteps is < 0
                            ? SR.Get("StepsNegativeError")
                            : timeoutMs is <= 0 || maxOutputBytes is <= 0
                                ? SR.Get("TimeoutOutputPositiveError")
                                : null);
        if (validationError is not null)
            return BrainfuckStepDisplay.WriteStepResult(
                BrainfuckStepEngine.InvalidStep(validationError, requestedSteps),
                json, output, error);
        try
        {
            var (inputBytes, stdinClosed) = await ReadInputAsync(input, cancellationToken);
            var effectiveOptions = EffectiveOptions(option, result);
            var expectedOptions = state is not null && option.HasExplicitSyntaxOptions(result)
                ? effectiveOptions
                : (BrainfuckOptions?)null;
            var stepResult = state is null
                ? await BrainfuckStepEngine.StepAsync(
                    source!, effectiveOptions, inputBytes, requestedSteps,
                    inputClosed || stdinClosed, timeoutMs, maxOutputBytes,
                    includeStateSource: true, cancellationToken)
                : await BrainfuckStepEngine.ResumeStepAsync(
                    state, source, expectedOptions, inputBytes, requestedSteps,
                    inputClosed || stdinClosed, timeoutMs, maxOutputBytes,
                    includeStateSource: true,
                    BrainfuckStateTokenSyntaxPolicy.Any, maxSourceLength: int.MaxValue,
                    cancellationToken);
            return BrainfuckStepDisplay.WriteStepResult(stepResult, json, output, error);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Ctrl+C: exit quietly with the shell convention code.
            return 130;
        }
    }

    /// <summary>Default total/advance step count for the step subcommand, matching the MCP tool.</summary>
    public const long DefaultSteps = 1_000;

    // --input TEXT is the full input text (UTF-8 bytes); --input -
    // reads stdin to the end, which also closes the input because
    // its end is known. No --input means empty, still-open input.
    static async Task<(byte[] Bytes, bool StdinClosed)> ReadInputAsync(
        string? input, CancellationToken cancellationToken)
    {
        if (input is null)
            return ([], false);
        if (input != "-")
            return (Encoding.UTF8.GetBytes(input), false);
        var text = await Console.In.ReadToEndAsync(cancellationToken);
        return (Encoding.UTF8.GetBytes(text), true);
    }

    // Effective syntax as a BrainfuckOptions with disabled commands
    // normalized to empty strings (the binder reports null for
    // unspecified commands under --syntax-no-use-default-value, and
    // state tokens store empty), so fresh execution, token issuance,
    // and the explicit-syntax match check all see the same value.
    static BrainfuckOptions EffectiveOptions(BrainfuckOptionBinder option, ParseResult result)
    {
        var o = option.GetValue(result);
        return new BrainfuckOptions(
            o.IncrementPointer ?? string.Empty,
            o.DecrementPointer ?? string.Empty,
            o.IncrementCurrent ?? string.Empty,
            o.DecrementCurrent ?? string.Empty,
            o.Output ?? string.Empty,
            o.Input ?? string.Empty,
            o.Begin ?? string.Empty,
            o.End ?? string.Empty);
    }

    static Option<string?> StateOption() => new("--state")
    {
        Description = SR.Get("StateOptionDescription"),
        DefaultValueFactory = _ => null,
        Recursive = false,
    };

    static Option<string?> InputOption() => new("--input")
    {
        Description = SR.Get("InputOptionDescription"),
        DefaultValueFactory = _ => null,
        Recursive = false,
    };

    static Option<bool> InputClosedOption() => new("--input-closed")
    {
        Description = SR.Get("InputClosedOptionDescription"),
        DefaultValueFactory = _ => false,
        Recursive = false,
    };

    static Option<bool> JsonOption() => new("--json")
    {
        Description = SR.Get("JsonOptionDescription"),
        DefaultValueFactory = _ => false,
        Recursive = false,
    };

    static Option<int?> TimeoutOption() => new("--timeout-ms")
    {
        Description = SR.Get("TimeoutMsOptionDescription"),
        DefaultValueFactory = _ => null,
        Recursive = false,
    };

    static Option<long?> MaxOutputOption() => new("--max-output-bytes")
    {
        Description = SR.Get("MaxOutputBytesOptionDescription"),
        DefaultValueFactory = _ => null,
        Recursive = false,
    };

    /// <summary>
    /// Adds the <c>state</c> subcommand, both directions of the
    /// state JSON envelope. With a token argument it inspects the
    /// token read-only and prints its contents as the envelope
    /// (one- or two-character keys, <see langword="null"/> /
    /// <see langword="false"/> / <c>0</c> fields omitted; the same
    /// envelope the MCP <c>brainfuck_state</c> tool returns in its
    /// <c>state</c> field) on stdout: a hash-only token needs no
    /// source (the envelope reports the stored hash; an optional
    /// <c>--source</c> is checked against the token), and a
    /// completed state and a legacy syntax are reported as stored.
    /// With <c>--from-json JSON</c> (or <c>--from-json -</c> to
    /// read the JSON from stdin) it runs the reverse direction:
    /// the envelope is validated and the issued state token is
    /// printed on stdout, with any warnings on stderr. That
    /// direction requires the embedded source (<c>sr</c>; a
    /// hash-only <c>sh</c> envelope is rejected), rejects a legacy
    /// <c>cu</c> alphabet (empty or duplicate token) and a
    /// completed state, and has no <c>--force</c>: Brainfuck state
    /// JSON has no lossy fingerprint state to restore, so there is
    /// nothing for a force flag to override. The MCP
    /// <c>brainfuck_state</c> tool stays inspection-only. The
    /// syntax options do not apply in either direction: the token
    /// or the JSON carries its syntax (an unknown preset name or a
    /// preset combined with <c>--syntax-no-use-default-value</c>
    /// is still an error, as on every surface). A malformed,
    /// tampered, or other-language token prints the
    /// <c>invalid_request</c> result JSON on stdout and exits
    /// <c>1</c>; a rejected <c>--from-json</c> prints its warnings
    /// on stderr and exits <c>1</c>.
    /// </summary>
    /// <param name="rootCommand">The target root command.</param>
    /// <param name="option">The syntax option binder, used to validate the preset selection.</param>
    /// <returns>The configured command.</returns>
    /// <typeparam name="T">The type of the root command.</typeparam>
    public static T AddStateCommand<T>(this T rootCommand, BrainfuckOptionBinder option)
        where T : Command
    {
        var stateCommand = new Command("state", SR.Get("StateCommandDescription"));
        var tokenArgument = new Argument<string?>("token")
        {
            Description = SR.Get("StateTokenArgumentDescription"),
            Arity = ArgumentArity.ZeroOrOne,
        };
        stateCommand.Arguments.Add(tokenArgument);
        var sourceOption = new Option<string?>("--source")
        {
            Description = SR.Get("StateSourceOptionDescription"),
            DefaultValueFactory = _ => null,
            Recursive = false,
        };
        stateCommand.Options.Add(sourceOption);
        var fromJsonOption = new Option<string?>("--from-json")
        {
            Description = SR.Get("StateFromJsonOptionDescription"),
            DefaultValueFactory = _ => null,
            Recursive = false,
        };
        stateCommand.Options.Add(fromJsonOption);
        stateCommand.SetAction(async (result, cancellationToken) =>
        {
            var output = result.InvocationConfiguration.Output;
            var error = result.InvocationConfiguration.Error;
            if (option.GetSyntaxValidationError(result) is { } syntaxError)
            {
                output.WriteLine(JsonSerializer.Serialize(
                    BrainfuckStepEngine.InvalidState(syntaxError),
                    BrainfuckStepJsonContext.Default.BrainfuckStateResult));
                return 1;
            }
            var token = result.GetValue(tokenArgument);
            var fromJson = result.GetValue(fromJsonOption);
            var source = result.GetValue(sourceOption);
            var usageError = token is not null && fromJson is not null
                ? SR.Get("StateTokenAndFromJsonError")
                : token is null && fromJson is null
                    ? SR.Get("StateTokenOrFromJsonRequiredError")
                    : fromJson is not null && source is not null
                        ? SR.Get("StateSourceWithFromJsonError")
                        : null;
            if (usageError is not null)
            {
                error.WriteLine(usageError);
                return 1;
            }
            if (fromJson is not null)
            {
                try
                {
                    var json = fromJson == "-"
                        ? await Console.In.ReadToEndAsync(cancellationToken)
                        : fromJson;
                    var issued = BrainfuckStateToken.TrySetState(
                        json, out var stateToken, out var warnings);
                    foreach (var warning in warnings)
                        error.WriteLine($"warning: [{warning.Code}] {warning.Message}");
                    if (!issued)
                        return 1;
                    output.WriteLine(stateToken);
                    return 0;
                }
                catch (OperationCanceledException)
                    when (cancellationToken.IsCancellationRequested)
                {
                    // Ctrl+C: exit quietly with the shell convention code.
                    return 130;
                }
            }
            var inspection = BrainfuckStepEngine.InspectState(
                token!,
                source,
                maxSourceLength: int.MaxValue, maxTapeLength: int.MaxValue,
                cancellationToken);
            if (inspection.State is { } envelope)
            {
                output.WriteLine(envelope.ToJsonString());
                return 0;
            }
            output.WriteLine(JsonSerializer.Serialize(
                inspection, BrainfuckStepJsonContext.Default.BrainfuckStateResult));
            return 1;
        });
        rootCommand.Add(stateCommand);
        return rootCommand;
    }

    /// <summary>
    /// Adds a subcommand that prints parse results.
    /// </summary>
    /// <param name="rootCommand">The target root command.</param>
    /// <param name="option">The syntax option binder.</param>
    /// <returns>The configured command.</returns>
    /// <typeparam name="T">The type of the root command.</typeparam>
    public static T AddParseCommand<T>(this T rootCommand, BrainfuckOptionBinder option)
        where T : Command
    {
        var parseCommand = new Command("parse", SR.Get("ParseCommandDescription"));

        var sourceArgument = new Argument<string>("source")
        {
            Description = SR.Get("SourceArgumentDescription"),
        };
        parseCommand.Arguments.Add(sourceArgument);
        parseCommand.SetAction((parseResult, cancellationToken) =>
        {
            if (option.GetSyntaxValidationError(parseResult) is { } syntaxError)
            {
                parseResult.InvocationConfiguration.Error.WriteLine(syntaxError);
                return Task.FromResult(1);
            }
            var output = parseResult.InvocationConfiguration.Output;
            var o = option.GetValue(parseResult);
            var source = parseResult.GetRequiredValue(sourceArgument);
            foreach (var (sequence, syntaxes) in new BrainfuckSequenceEnumerable(source, o, cancellationToken))
            {
                output.WriteLine($"{sequence}: {syntaxes}");
            }
            return Task.FromResult(0);
        });
        rootCommand.Add(parseCommand);
        return rootCommand;
    }
}
