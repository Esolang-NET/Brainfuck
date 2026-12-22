// Alphabets are converted to the legacy BrainfuckOptions form
// for the shared step engine, whose stored syntax it is; the
// MCP surface itself takes syntax/alphabet arguments.
#pragma warning disable CS0618
using Esolang.Brainfuck.Interpreter.Step;
using Esolang.Brainfuck.Parser;
using Esolang.Brainfuck.Processor;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace Esolang.Brainfuck.Interpreter.Mcp;

/// <summary>
/// MCP tools exposed by <c>dotnet-brainfuck-mcp</c>.
/// </summary>
[McpServerToolType]
public static class BrainfuckMcpTools
{
    /// <summary>Default maximum number of executed instructions.</summary>
    public const long DefaultMaxSteps = 10_000_000;
    /// <summary>Server-side cap for the maximum number of executed instructions.</summary>
    public const long MaxStepsCap = 100_000_000;
    /// <summary>Default execution timeout in milliseconds.</summary>
    public const int DefaultTimeoutMs = 5_000;
    /// <summary>Server-side cap for the execution timeout in milliseconds.</summary>
    public const int TimeoutMsCap = 30_000;
    /// <summary>Default maximum number of output bytes returned.</summary>
    public const int DefaultMaxOutputBytes = 65_536;
    /// <summary>Server-side cap for the maximum number of output bytes returned.</summary>
    public const int MaxOutputBytesCap = 1_048_576;
    /// <summary>Maximum accepted source length in characters.</summary>
    public const int MaxSourceLength = 1_000_000;
    /// <summary>Maximum accepted input length in UTF-8 bytes.</summary>
    public const int MaxInputBytes = 65_536;
    /// <summary>Maximum accepted custom alphabet token length in characters.</summary>
    public const int MaxAlphabetTokenLength = BrainfuckStateToken.MaxSyntaxLength;
    /// <summary>Maximum stored trimmed tape length in cells reported by <c>brainfuck_state</c>.</summary>
    public const int MaxStateTapeLength = 1_048_576;
    /// <summary>Default total step count for <c>brainfuck_step</c>.</summary>
    public const long DefaultSteps = 1_000;
    /// <summary>Default incremental step count when resuming from a state token.</summary>
    public const long DefaultAdvanceSteps = 1_000;
    /// <summary>Radius of the tape window reported by <c>brainfuck_step</c>.</summary>
    public const int TapeWindowRadius = BrainfuckStepEngine.TapeWindowRadius;

    const string SyntaxDescription =
        "Syntax the source is written in: \"standard\" (the default, > < + - . , [ ]), " +
        "\"ook\" (the Ook! dialect), or \"custom\" together with the alphabet object. " +
        "Passing the alphabet object alone also means custom. When resuming from state, " +
        "the token stores its syntax, so syntax may be omitted; re-specifying the same " +
        "syntax is allowed and a different one is invalid_request.";
    const string AlphabetDescription =
        "Custom alphabet object {incrementPointer, decrementPointer, incrementCurrent, " +
        "decrementCurrent, output, input, begin, end} of token strings standing for " +
        "> < + - . , [ ]. Pass with syntax omitted or \"custom\". Tokens must be " +
        "non-empty, pairwise distinct, and at most 1024 characters each; " +
        "multi-character tokens are allowed (longest match wins) and text that does " +
        "not start a token is a comment.";

    /// <summary>
    /// Runs a Brainfuck program once (one-shot, no session) and returns
    /// its output, or resumes from a state token and runs from there.
    /// </summary>
    /// <param name="source">Brainfuck source code, in the syntax selected by <paramref name="syntax"/>/<paramref name="alphabet"/>. Optional when <paramref name="state"/> embeds the source; required and hash-checked for hash-only tokens, and must match an embedded source when supplied.</param>
    /// <param name="input">Optional input text, encoded as UTF-8 and fed byte by byte to ',' instructions; reads past the end yield NUL. When resuming from <paramref name="state"/>, this is the input starting at the previous result's inputConsumed offset: the unconsumed remainder plus any appended input.</param>
    /// <param name="maxSteps">Maximum instructions executed by this call (default 10000000, capped at 100000000), including when resuming from <paramref name="state"/>.</param>
    /// <param name="timeoutMs">Execution timeout in milliseconds (default 5000, capped at 30000).</param>
    /// <param name="maxOutputBytes">Maximum output bytes returned by this call (default 65536, capped at 1048576).</param>
    /// <param name="state">State token from an earlier <c>brainfuck_step</c> or <c>brainfuck_run</c> result; resumes execution from that state instead of starting over.</param>
    /// <param name="includeStateSource">Whether a state token issued by this call embeds the source (default true); when false it carries only a source hash and resuming requires passing <paramref name="source"/> again.</param>
    /// <param name="syntax">Syntax the source is written in: <c>"standard"</c> (default), <c>"ook"</c>, or <c>"custom"</c> with <paramref name="alphabet"/>. On resume the token's stored syntax is authoritative: omitting this resumes with it, re-specifying the same syntax is allowed, and a different one is <c>invalid_request</c>.</param>
    /// <param name="alphabet">Custom alphabet object; passing it alone also means <c>syntax: "custom"</c>.</param>
    /// <param name="cancellationToken">Cancellation token supplied by the MCP host.</param>
    /// <returns>The structured run result.</returns>
    [McpServerTool(
        Name = "brainfuck_run",
        Title = "Run Brainfuck",
        ReadOnly = true,
        Destructive = false,
        Idempotent = true,
        OpenWorld = false,
        UseStructuredContent = true,
        OutputSchemaType = typeof(BrainfuckRunResult))]
    [Description("Run a Brainfuck program and return its output. " +
        "The syntax argument selects the alphabet the source is written in: \"standard\" " +
        "(the default, > < + - . , [ ]), \"ook\" (the Ook! dialect), or \"custom\" with " +
        "the alphabet object (the alphabet object alone also means custom); alphabet tokens " +
        "must be non-empty and pairwise distinct, multi-character tokens resolve by longest " +
        "match, and other text is a comment. " +
        "Without state, source is required and execution starts from the beginning. " +
        "With state (a stateToken from an earlier brainfuck_step or brainfuck_run result), execution " +
        "resumes from that exact state and runs for up to maxSteps more instructions in this call; " +
        "source may be omitted when the token embeds it, a hash-only token requires the same source " +
        "again (hash-checked), and a supplied source that does not match the token is invalid_request. " +
        "The token also stores its syntax, so syntax and alphabet may be omitted on resume; " +
        "re-specifying the same syntax is allowed, a different one is invalid_request, and a token " +
        "carrying a legacy syntax (a disabled or duplicate command token, which the MCP tools cannot express) is invalid_request. " +
        "For example, take an initial token from brainfuck_step with steps 0, then run it here without " +
        "repeating the source. Input text is encoded as UTF-8 and fed byte by byte; when resuming, " +
        "input starts at the previous result's inputConsumed offset (the unconsumed remainder plus any " +
        "appended input; the token does not store unconsumed input), reads past the end yield NUL, and " +
        "input cannot be appended to a token issued with the input closed; a run that has already " +
        "delivered EOF as NUL issues its continuation token with the input closed (see the " +
        "inputClosed result field). Output is the full output " +
        "without state and only this call's increment with state, returned both decoded as UTF-8 " +
        "(outputText) and base64-encoded (outputBase64); steps and inputConsumed are cumulative across " +
        "resumes. Continuable results (step_limit, timeout, output_limit) carry a fresh stateToken for " +
        "resuming in brainfuck_run or brainfuck_step; completed results do not. " +
        "Execution is bounded by maxSteps, timeoutMs, and maxOutputBytes (server-side caps apply). " +
        "Check the status field of the result for the outcome.")]
    public static async Task<BrainfuckRunResult> RunAsync(
        [Description("Brainfuck source code, in the syntax selected by syntax/alphabet (standard by default: > < + - . , [ ]). Required unless state embeds the source; when state carries only a source hash, source is required and must match the hash, and a supplied source must match an embedded source.")] string? source = null,
        [Description("Optional input text, encoded as UTF-8 (at most 65536 bytes) and fed byte by byte to ',' instructions. Reads past the end yield NUL. When resuming from state, pass the input starting at the previous result's inputConsumed offset: the unconsumed remainder plus any appended input. Input cannot be appended when the token was issued with the input closed; a run that has already delivered EOF as NUL issues its continuation token with the input closed.")] string? input = null,
        [Description("Maximum instructions executed by this call, including when resuming from state. Default 10000000, capped at 100000000. The reported steps count is cumulative across resumes.")] long? maxSteps = null,
        [Description("Execution timeout in milliseconds. Default 5000, capped at 30000.")] int? timeoutMs = null,
        [Description("Maximum output bytes returned by this call. Default 65536, capped at 1048576.")] int? maxOutputBytes = null,
        [Description("State token (stateToken) from an earlier brainfuck_step or brainfuck_run result. When given, execution resumes from that state instead of starting over. The token is opaque and must be passed back unchanged.")] string? state = null,
        [Description("Whether a stateToken issued by this call embeds the source. Default true, so resuming needs no source. When false, the token carries only a source hash (smaller) and resuming requires passing the same source again.")] bool? includeStateSource = null,
        [Description(SyntaxDescription)] string? syntax = null,
        [Description(AlphabetDescription)] BrainfuckCustomAlphabet? alphabet = null,
        CancellationToken cancellationToken = default)
    {
        if (state is null && source is null)
            return Invalid("source is required when state is not specified.");
        if (!TryValidateSourceAndInput(source, input, out var inputBytes, out var validationError))
            return Invalid(validationError);
        if (maxSteps is <= 0 || timeoutMs is <= 0 || maxOutputBytes is <= 0)
            return Invalid("maxSteps, timeoutMs, and maxOutputBytes must be positive when specified.");
        if (!TryResolveSyntax(syntax, alphabet, out var syntaxOptions, out var syntaxError))
            return Invalid(syntaxError);

        var effectiveMaxSteps = Math.Min(maxSteps ?? DefaultMaxSteps, MaxStepsCap);
        var effectiveTimeoutMs = Math.Min(timeoutMs ?? DefaultTimeoutMs, TimeoutMsCap);
        var effectiveMaxOutputBytes = Math.Min(maxOutputBytes ?? DefaultMaxOutputBytes, MaxOutputBytesCap);
        var effectiveIncludeStateSource = includeStateSource ?? true;

        // The processor loop never yields for non-I/O instructions, so run it on a
        // worker thread to keep the MCP transport responsive to cancellation.
        return await Task.Run(
            () => state is null
                ? RunCore(source!, inputBytes, effectiveMaxSteps, effectiveTimeoutMs, effectiveMaxOutputBytes, effectiveIncludeStateSource, syntaxOptions ?? new BrainfuckOptions(), cancellationToken)
                : ResumeRunCore(state, source, inputBytes, effectiveMaxSteps, effectiveTimeoutMs, effectiveMaxOutputBytes, effectiveIncludeStateSource, syntaxOptions, cancellationToken),
            CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>
    /// Executes a Brainfuck program up to a total step count
    /// (stateless re-execution), or resumes incrementally from a state
    /// token issued by an earlier call, and returns the machine state
    /// at the stop point.
    /// </summary>
    /// <param name="source">Brainfuck source code, in the syntax selected by <paramref name="syntax"/>/<paramref name="alphabet"/>. Optional when <paramref name="state"/> embeds the source; required and hash-checked for hash-only tokens, and must match an embedded source when supplied.</param>
    /// <param name="input">Input text encoded as UTF-8: the full input when re-executing, or, when resuming from <paramref name="state"/>, the input starting at the previous result's <c>inputConsumed</c> offset (the unconsumed remainder plus any appended input; after <c>waiting_input</c> everything was consumed, so just the appended input).</param>
    /// <param name="steps">Total step count to reach (default 1000, capped at 100000000; 0 observes the initial state). Mutually exclusive with <paramref name="state"/>.</param>
    /// <param name="inputClosed">Whether the input is complete; when true, reads past the end yield NUL instead of waiting.</param>
    /// <param name="timeoutMs">Execution timeout in milliseconds (default 5000, capped at 30000).</param>
    /// <param name="maxOutputBytes">Maximum output bytes returned (default 65536, capped at 1048576).</param>
    /// <param name="state">State token from an earlier <c>brainfuck_step</c> or <c>brainfuck_run</c> result (or from the <c>dotnet-brainfuck</c> CLI); resumes incrementally from that state.</param>
    /// <param name="advanceSteps">Incremental step count when resuming from <paramref name="state"/> (default 1000, capped at 100000000).</param>
    /// <param name="includeStateSource">Whether the issued state token embeds the source (default true); when false it carries only a source hash and resuming requires passing <paramref name="source"/> again.</param>
    /// <param name="syntax">Syntax the source is written in: <c>"standard"</c> (default), <c>"ook"</c>, or <c>"custom"</c> with <paramref name="alphabet"/>. On resume the token's stored syntax is authoritative: omitting this resumes with it, re-specifying the same syntax is allowed, and a different one is <c>invalid_request</c>.</param>
    /// <param name="alphabet">Custom alphabet object; passing it alone also means <c>syntax: "custom"</c>.</param>
    /// <param name="cancellationToken">Cancellation token supplied by the MCP host.</param>
    /// <returns>The structured step result.</returns>
    [McpServerTool(
        Name = "brainfuck_step",
        Title = "Step Brainfuck",
        ReadOnly = true,
        Destructive = false,
        Idempotent = true,
        OpenWorld = false,
        UseStructuredContent = true,
        OutputSchemaType = typeof(BrainfuckStepResult))]
    [Description("Execute a Brainfuck program up to a step count and return the machine state " +
        "(tape window, pointer, next and last instruction) at that point, for debugging. " +
        "The syntax argument selects the alphabet the source is written in: \"standard\" " +
        "(the default, > < + - . , [ ]), \"ook\" (the Ook! dialect), or \"custom\" with " +
        "the alphabet object (the alphabet object alone also means custom); alphabet tokens " +
        "must be non-empty and pairwise distinct, multi-character tokens resolve by longest " +
        "match, and other text is a comment. Next and last instructions are always reported " +
        "as the standard command characters. " +
        "The server is stateless and offers two ways to advance. " +
        "Without state, every call re-executes from the beginning up to the total steps count: " +
        "increase steps to advance, decrease it to go back, pass the full input text each time, " +
        "and output is the full output from the start. " +
        "With state (a stateToken from an earlier result), execution resumes incrementally from that " +
        "exact state for advanceSteps more steps: input starts at the previous result's inputConsumed " +
        "offset (the unconsumed remainder plus any appended input), output is only what this call " +
        "produced, and source may be omitted when the token embeds it. The token also stores its " +
        "syntax, so syntax and alphabet may be omitted on resume; re-specifying the same syntax is " +
        "allowed, a different one is invalid_request, and a token carrying a legacy syntax (a " +
        "disabled or duplicate command token, which the MCP tools cannot express) is " +
        "invalid_request. " +
        "steps and state are mutually exclusive. " +
        "Continuable results (paused, waiting_input, timeout, output_limit) carry a fresh stateToken; " +
        "completed results do not. " +
        "If the program needs more input than supplied, status is waiting_input unless inputClosed is true, " +
        "in which case reads past the end yield NUL as in brainfuck_run. " +
        "Execution is bounded by steps or advanceSteps, timeoutMs, and maxOutputBytes (server-side caps apply). " +
        "Check the status field of the result for the outcome.")]
    public static async Task<BrainfuckStepResult> StepAsync(
        [Description("Brainfuck source code, in the syntax selected by syntax/alphabet (standard by default: > < + - . , [ ]). Required unless state embeds the source; when state carries only a source hash, source is required and must match the hash.")] string? source = null,
        [Description("Input text, encoded as UTF-8 (at most 65536 bytes) and fed byte by byte to ',' instructions. Without state, pass the whole input on every call. With state, pass the input starting at the previous result's inputConsumed offset: the unconsumed remainder plus any appended input (after waiting_input everything was consumed, so just the appended input). The token does not store unconsumed input.")] string? input = null,
        [Description("Total step count to reach from the start. Default 1000, capped at 100000000. Zero observes the initial state. Comment (non-command) characters count as steps, as in brainfuck_run. Cannot be combined with state; use advanceSteps when resuming.")] long? steps = null,
        [Description("Declare the input complete. When true, reads past the end yield NUL; when false or omitted, exhausting the input stops with status waiting_input. The declaration is stored in the issued stateToken, so resuming keeps the input closed and cannot append more input.")] bool? inputClosed = null,
        [Description("Execution timeout in milliseconds. Default 5000, capped at 30000.")] int? timeoutMs = null,
        [Description("Maximum output bytes returned by this call. Default 65536, capped at 1048576.")] int? maxOutputBytes = null,
        [Description("State token (stateToken) from an earlier brainfuck_step or brainfuck_run result, or from the dotnet-brainfuck CLI. When given, execution resumes incrementally from that state instead of re-executing from the start. The token is opaque and must be passed back unchanged.")] string? state = null,
        [Description("Incremental step count to advance when resuming from state. Default 1000, capped at 100000000. Zero observes the resumed state. Only valid together with state.")] long? advanceSteps = null,
        [Description("Whether the stateToken issued by this call embeds the source. Default true, so resuming needs no source. When false, the token carries only a source hash (smaller) and resuming requires passing the same source again.")] bool? includeStateSource = null,
        [Description(SyntaxDescription)] string? syntax = null,
        [Description(AlphabetDescription)] BrainfuckCustomAlphabet? alphabet = null,
        CancellationToken cancellationToken = default)
    {
        var requestedSteps = state is null
            ? Math.Clamp(steps ?? DefaultSteps, 0, MaxStepsCap)
            : Math.Clamp(advanceSteps ?? DefaultAdvanceSteps, 0, MaxStepsCap);
        if (state is not null && steps is not null)
            return InvalidStep("steps and state cannot be combined; use advanceSteps to resume from a state token.", requestedSteps);
        if (state is null && advanceSteps is not null)
            return InvalidStep("advanceSteps is only valid together with state.", requestedSteps);
        if (state is null && source is null)
            return InvalidStep("source is required when state is not specified.", requestedSteps);
        if (!TryValidateSourceAndInput(source, input, out var inputBytes, out var validationError))
            return InvalidStep(validationError, requestedSteps);
        if (steps is < 0 || advanceSteps is < 0 || timeoutMs is <= 0 || maxOutputBytes is <= 0)
            return InvalidStep("steps and advanceSteps must not be negative, and timeoutMs and maxOutputBytes must be positive when specified.", requestedSteps);
        if (!TryResolveSyntax(syntax, alphabet, out var syntaxOptions, out var syntaxError))
            return InvalidStep(syntaxError, requestedSteps);

        var effectiveTimeoutMs = Math.Min(timeoutMs ?? DefaultTimeoutMs, TimeoutMsCap);
        var effectiveMaxOutputBytes = Math.Min(maxOutputBytes ?? DefaultMaxOutputBytes, MaxOutputBytesCap);
        var effectiveIncludeStateSource = includeStateSource ?? true;

        // As in RunAsync, keep the transport responsive to cancellation.
        return await Task.Run(
            () => state is null
                ? StepCore(source!, inputBytes, requestedSteps, inputClosed ?? false, effectiveTimeoutMs, effectiveMaxOutputBytes, effectiveIncludeStateSource, syntaxOptions ?? new BrainfuckOptions(), cancellationToken)
                : ResumeCore(state, source, inputBytes, requestedSteps, inputClosed ?? false, effectiveTimeoutMs, effectiveMaxOutputBytes, effectiveIncludeStateSource, syntaxOptions, cancellationToken),
            CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>
    /// Inspects a state token read-only and returns its contents as
    /// the state JSON envelope, without resuming or executing it.
    /// </summary>
    /// <param name="state">State token from an earlier <c>brainfuck_step</c> or <c>brainfuck_run</c> result (or from the <c>dotnet-brainfuck</c> CLI).</param>
    /// <param name="source">Optional source, checked against the token when supplied; a hash-only token does not require it for inspection.</param>
    /// <param name="cancellationToken">Cancellation token supplied by the MCP host.</param>
    /// <returns>The structured inspection result.</returns>
    [McpServerTool(
        Name = "brainfuck_state",
        Title = "Inspect Brainfuck State",
        ReadOnly = true,
        Destructive = false,
        Idempotent = true,
        OpenWorld = false,
        UseStructuredContent = true,
        OutputSchemaType = typeof(BrainfuckStateResult))]
    [Description("Inspect a state token (stateToken from an earlier brainfuck_step or brainfuck_run " +
        "result, or from the dotnet-brainfuck CLI) read-only, without resuming or executing it, " +
        "and return its contents as the state JSON envelope in the state field. The envelope uses " +
        "one- or two-character keys and omits null / false / 0 fields: v is the format version, " +
        "lg the language tag (1 = Brainfuck), sr the embedded source, sh the source hash of a " +
        "hash-only token, sy a preset syntax name (\"ook\"), cu a custom alphabet keyed by the " +
        "standard command characters, st cumulative steps, ic cumulative input consumed, cl input " +
        "closed, and x the machine state (pc instruction index, tp tape pointer, t tape cells as a " +
        "numeric array with trailing zeros trimmed, tl full tape length when trimmed, lc last " +
        "command code). Neither sy nor cu means the default syntax. A hash-only token needs no " +
        "source for inspection (sh is reported instead of sr); a supplied source is checked " +
        "against the token. A completed state and a legacy syntax (a disabled or duplicate " +
        "command token) are reported as stored. The CLI dotnet-brainfuck state subcommand prints " +
        "the same envelope alone as JSON. Check the status field: completed, or invalid_request for a " +
        "malformed, tampered, other-language, or mismatched-source token.")]
    public static async Task<BrainfuckStateResult> StateAsync(
        [Description("State token (stateToken) from an earlier brainfuck_step or brainfuck_run result, or from the dotnet-brainfuck CLI. The token is opaque and must be passed back unchanged.")] string? state = null,
        [Description("Optional source, checked against the token when supplied (equality for an embedded source, hash for a hash-only token). Not required for inspection: a hash-only token reports its source hash (sh) instead of the source.")] string? source = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (state is null)
            return InvalidState("state is required.");
        if (source is not null && source.Length > MaxSourceLength)
            return InvalidState($"source must be at most {MaxSourceLength} characters.");

        // Decoding re-parses the source, so keep the transport
        // responsive as in RunAsync; the parse observes the host
        // cancellation token.
        return await Task.Run(
            () => BrainfuckStepEngine.InspectState(
                state, source, MaxSourceLength, MaxStateTapeLength, cancellationToken),
            CancellationToken.None).ConfigureAwait(false);
    }

    static BrainfuckRunResult Invalid(string error)
        => BrainfuckStepEngine.InvalidRun(error);

    static BrainfuckStepResult InvalidStep(string error, long requestedSteps)
        => BrainfuckStepEngine.InvalidStep(error, requestedSteps);

    static BrainfuckStateResult InvalidState(string error)
        => BrainfuckStepEngine.InvalidState(error);

    // Resolves the syntax/alphabet arguments to explicit syntax
    // options, or null when neither was specified. The distinction
    // matters on resume: unspecified accepts the syntax stored in
    // the token, while an explicit syntax must match it exactly
    // (the step engine checks that). Fresh execution treats
    // unspecified as the standard syntax. Internal so tests can
    // cover the matrix without going through a tool call.
    internal static bool TryResolveSyntax(
        string? syntax,
        BrainfuckCustomAlphabet? alphabet,
        out BrainfuckOptions? options,
        out string error)
    {
        options = null;
        error = string.Empty;
        var normalizedSyntax = syntax?.Trim().ToLowerInvariant();
        if (normalizedSyntax is "")
            normalizedSyntax = null;
        if (alphabet is not null)
        {
            if (normalizedSyntax is not null and not "custom")
            {
                error = "syntax and alphabet cannot be combined; omit syntax or pass \"custom\" with the alphabet object.";
                return false;
            }
            if (alphabet.IncrementPointer is null
                || alphabet.DecrementPointer is null
                || alphabet.IncrementCurrent is null
                || alphabet.DecrementCurrent is null
                || alphabet.Output is null
                || alphabet.Input is null
                || alphabet.Begin is null
                || alphabet.End is null)
            {
                error = "alphabet requires incrementPointer, decrementPointer, incrementCurrent, decrementCurrent, output, input, begin, and end tokens.";
                return false;
            }
            if (alphabet.IncrementPointer.Length > MaxAlphabetTokenLength
                || alphabet.DecrementPointer.Length > MaxAlphabetTokenLength
                || alphabet.IncrementCurrent.Length > MaxAlphabetTokenLength
                || alphabet.DecrementCurrent.Length > MaxAlphabetTokenLength
                || alphabet.Output.Length > MaxAlphabetTokenLength
                || alphabet.Input.Length > MaxAlphabetTokenLength
                || alphabet.Begin.Length > MaxAlphabetTokenLength
                || alphabet.End.Length > MaxAlphabetTokenLength)
            {
                error = $"alphabet tokens must be at most {MaxAlphabetTokenLength} characters.";
                return false;
            }
            if (HasUnpairedSurrogate(alphabet.IncrementPointer)
                || HasUnpairedSurrogate(alphabet.DecrementPointer)
                || HasUnpairedSurrogate(alphabet.IncrementCurrent)
                || HasUnpairedSurrogate(alphabet.DecrementCurrent)
                || HasUnpairedSurrogate(alphabet.Output)
                || HasUnpairedSurrogate(alphabet.Input)
                || HasUnpairedSurrogate(alphabet.Begin)
                || HasUnpairedSurrogate(alphabet.End))
            {
                // A state token stores the alphabet as UTF-8, which
                // cannot round-trip an unpaired surrogate; reject it
                // here instead of issuing a tokenless paused result.
                error = "Invalid custom alphabet: alphabet tokens must not contain unpaired surrogates.";
                return false;
            }
            try
            {
                options = BrainfuckAlphabet.Create(
                    alphabet.IncrementPointer,
                    alphabet.DecrementPointer,
                    alphabet.IncrementCurrent,
                    alphabet.DecrementCurrent,
                    alphabet.Output,
                    alphabet.Input,
                    alphabet.Begin,
                    alphabet.End).ToOptions();
            }
            catch (ArgumentException ex)
            {
                error = $"Invalid custom alphabet: {ex.Message}";
                return false;
            }
            return true;
        }
        switch (normalizedSyntax)
        {
            case null:
                options = null;
                return true;
            case "standard":
                options = BrainfuckAlphabet.Standard.ToOptions();
                return true;
            case "ook":
                options = BrainfuckAlphabet.Ook.ToOptions();
                return true;
            case "custom":
                error = "syntax \"custom\" requires the alphabet object with incrementPointer, decrementPointer, incrementCurrent, decrementCurrent, output, input, begin, and end tokens.";
                return false;
            default:
                error = "syntax must be \"standard\", \"ook\", or \"custom\".";
                return false;
        }
    }

    static bool HasUnpairedSurrogate(string value)
    {
        for (var i = 0; i < value.Length; i++)
        {
            if (char.IsHighSurrogate(value[i]))
            {
                if (i + 1 >= value.Length || !char.IsLowSurrogate(value[i + 1]))
                    return true;
                i++;
            }
            else if (char.IsLowSurrogate(value[i]))
            {
                return true;
            }
        }
        return false;
    }

    static bool TryValidateSourceAndInput(
        string? source,
        string? input,
        out byte[] inputBytes,
        out string validationError)
    {
        inputBytes = [];
        validationError = string.Empty;
        if (source is not null && source.Length > MaxSourceLength)
        {
            validationError = $"source must be at most {MaxSourceLength} characters.";
            return false;
        }
        // UTF-8 byte count is never smaller than the UTF-16 length, so the
        // length check is a cheap guard before encoding.
        if (input is not null && input.Length > MaxInputBytes)
        {
            validationError = $"input must be at most {MaxInputBytes} UTF-8 bytes.";
            return false;
        }
        inputBytes = input is null ? [] : Encoding.UTF8.GetBytes(input);
        if (inputBytes.Length > MaxInputBytes)
        {
            validationError = $"input must be at most {MaxInputBytes} UTF-8 bytes.";
            return false;
        }
        return true;
    }

    // The execution cores live in BrainfuckStepEngine
    // (Interpreter.Step), shared with the CLI so both hosts agree on
    // step counting, input handling, state reporting, and state
    // tokens. This class only adds MCP policy: argument validation,
    // server-side caps, the alphabet-only syntax policy, and the
    // source length cap. Internal so tests can exercise the defensive
    // runtime_error path, which no valid Brainfuck program can reach
    // through RunAsync.
    internal static Task<BrainfuckRunResult> RunCore(
        string source,
        byte[] inputBytes,
        long maxSteps,
        int timeoutMs,
        int maxOutputBytes,
        CancellationToken cancellationToken)
        => BrainfuckStepEngine.RunAsync(
            source, new BrainfuckOptions(), inputBytes, inputClosed: false, maxSteps, timeoutMs,
            maxOutputBytes, includeStateSource: true, cancellationToken);

    static Task<BrainfuckRunResult> RunCore(
        string source,
        byte[] inputBytes,
        long maxSteps,
        int timeoutMs,
        int maxOutputBytes,
        bool includeStateSource,
        BrainfuckOptions options,
        CancellationToken cancellationToken)
        => BrainfuckStepEngine.RunAsync(
            source, options, inputBytes, inputClosed: false, maxSteps, timeoutMs,
            maxOutputBytes, includeStateSource, cancellationToken);

    static Task<BrainfuckRunResult> ResumeRunCore(
        string state,
        string? source,
        byte[] inputBytes,
        long maxSteps,
        int timeoutMs,
        int maxOutputBytes,
        bool includeStateSource,
        BrainfuckOptions? expectedOptions,
        CancellationToken cancellationToken)
        // The syntax stored in the token is authoritative: an
        // explicit syntax argument must match it (checked by the
        // engine), a legacy syntax is rejected, and the source
        // length cap applies to embedded sources too. The policy
        // and length checks run during decoding, before the source
        // is re-parsed, so a rejected token is never resumed here
        // and re-issued under a different syntax.
        => BrainfuckStepEngine.ResumeRunAsync(
            state, source, expectedOptions, inputBytes, inputClosed: false, maxSteps,
            timeoutMs, maxOutputBytes, includeStateSource,
            BrainfuckStateTokenSyntaxPolicy.AlphabetOnly, maxSourceLength: MaxSourceLength,
            cancellationToken);

    // Internal so tests can exercise the defensive runtime_error path,
    // as with RunCore.
    internal static Task<BrainfuckStepResult> StepCore(
        string source,
        byte[] inputBytes,
        long requestedSteps,
        bool inputClosed,
        int timeoutMs,
        int maxOutputBytes,
        bool includeStateSource,
        CancellationToken cancellationToken)
        => StepCore(
            source, inputBytes, requestedSteps, inputClosed, timeoutMs,
            maxOutputBytes, includeStateSource, new BrainfuckOptions(),
            cancellationToken);

    static Task<BrainfuckStepResult> StepCore(
        string source,
        byte[] inputBytes,
        long requestedSteps,
        bool inputClosed,
        int timeoutMs,
        int maxOutputBytes,
        bool includeStateSource,
        BrainfuckOptions options,
        CancellationToken cancellationToken)
        => BrainfuckStepEngine.StepAsync(
            source, options, inputBytes, requestedSteps,
            inputClosed, timeoutMs, maxOutputBytes, includeStateSource,
            cancellationToken);

    static Task<BrainfuckStepResult> ResumeCore(
        string state,
        string? source,
        byte[] inputBytes,
        long advanceSteps,
        bool inputClosed,
        int timeoutMs,
        int maxOutputBytes,
        bool includeStateSource,
        BrainfuckOptions? expectedOptions,
        CancellationToken cancellationToken)
        // As in ResumeRunCore: the token's stored syntax is
        // authoritative, an explicit syntax must match it, and a
        // legacy syntax (which the MCP tools cannot express) is rejected
        // during decoding, before the source is re-parsed, so this
        // server never re-issues a continuation under a syntax it
        // cannot itself express.
        => BrainfuckStepEngine.ResumeStepAsync(
            state, source, expectedOptions, inputBytes, advanceSteps,
            inputClosed, timeoutMs, maxOutputBytes, includeStateSource,
            BrainfuckStateTokenSyntaxPolicy.AlphabetOnly, maxSourceLength: MaxSourceLength,
            cancellationToken);

    // Internal so tests can exercise the token-unavailable branch with a
    // state too large to serialize, which no short program reaches.
    internal static (string? Token, string? UnavailableReason) IssueStateToken(
        string status,
        string source,
        BrainfuckContext context,
        long steps,
        long inputConsumed,
        int lastCommandCode,
        bool inputClosed,
        bool includeSource)
        => BrainfuckStepEngine.IssueStateToken(
            status, source, new BrainfuckOptions(), context, steps,
            inputConsumed, lastCommandCode, inputClosed, includeSource);

    // Internal so tests can capture the state of a default (empty)
    // context, which no execution path produces.
    internal static BrainfuckStepState CaptureState(BrainfuckContext context, string? lastCommand)
        => BrainfuckStepEngine.CaptureState(context, lastCommand);
}

/// <summary>
/// Hosts the Brainfuck MCP server over stdio.
/// </summary>
public static class BrainfuckMcpServer
{
    /// <summary>
    /// Runs the MCP server on stdin/stdout until the client disconnects or
    /// <paramref name="cancellationToken"/> is cancelled. Nothing is written to
    /// stdout except MCP protocol messages.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Process exit code.</returns>
    // Stdio entry point: binds the server to this process's stdin/stdout,
    // so it cannot run in-process without hijacking the test runner's
    // stdio. The server loop itself is covered through the internal
    // RunAsync(ITransport, ...) overload over pipe transports.
    [ExcludeFromCodeCoverage]
    public static async Task<int> RunAsync(CancellationToken cancellationToken = default)
    {
        var options = CreateOptions();
        var transport = new StdioServerTransport(options, loggerFactory: null);
        return await RunAsync(transport, options, cancellationToken).ConfigureAwait(false);
    }

    internal static McpServerOptions CreateOptions()
    {
        var serializerOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            TypeInfoResolver = BrainfuckStepJsonContext.Default,
        };

        return new McpServerOptions
        {
            ServerInfo = new Implementation
            {
                Name = "dotnet-brainfuck-mcp",
                Title = "Brainfuck (Esolang-NET)",
                Version = ServerVersion,
            },
            ServerInstructions =
                "Use brainfuck_run to execute Brainfuck programs and verify their output, either from " +
                "source or by passing back a result's stateToken as state to resume from that exact " +
                "state. Use brainfuck_step to inspect the machine state (tape, pointer, next " +
                "instruction) when debugging: re-execute up to a total step count, or resume from a " +
                "stateToken incrementally. Use brainfuck_state to inspect a stateToken's contents " +
                "read-only as short-key JSON, without resuming it. " +
                "The syntax argument selects the alphabet (standard by default, ook, or custom with " +
                "the alphabet object); a state token stores its syntax, so resuming needs no syntax " +
                "argument, and re-specifying a different syntax is invalid_request. " +
                "Execution is one-shot and stateless, bounded by step, time, and output limits. " +
                "State tokens are interchangeable with the dotnet-brainfuck CLI (step subcommand and root --state), " +
                "except legacy-syntax tokens (a disabled or duplicate command token), which only the CLI resumes among the tools.",
            ToolCollection =
            [
                // Explicit registration only; no assembly scanning (Native AOT).
                McpServerTool.Create(
                    (Func<string?, string?, long?, int?, int?, string?, bool?, string?, BrainfuckCustomAlphabet?, CancellationToken, Task<BrainfuckRunResult>>)BrainfuckMcpTools.RunAsync,
                    new McpServerToolCreateOptions { SerializerOptions = serializerOptions }),
                McpServerTool.Create(
                    (Func<string?, string?, long?, bool?, int?, int?, string?, long?, bool?, string?, BrainfuckCustomAlphabet?, CancellationToken, Task<BrainfuckStepResult>>)BrainfuckMcpTools.StepAsync,
                    new McpServerToolCreateOptions { SerializerOptions = serializerOptions }),
                McpServerTool.Create(
                    (Func<string?, string?, CancellationToken, Task<BrainfuckStateResult>>)BrainfuckMcpTools.StateAsync,
                    new McpServerToolCreateOptions { SerializerOptions = serializerOptions }),
            ],
        };
    }

    internal static async Task<int> RunAsync(ITransport transport, McpServerOptions options, CancellationToken cancellationToken = default)
    {
        await using var server = McpServer.Create(transport, options, loggerFactory: null, serviceProvider: null);
        await RunQuietlyAsync(server, cancellationToken).ConfigureAwait(false);
        return 0;
    }

    // Defensive: McpServer.RunAsync currently completes gracefully on
    // cancellation (verified for a pre-cancelled token, mid-run
    // cancellation, and a transport channel faulting with
    // OperationCanceledException), so the catch is unreachable through
    // the SDK today. It stays so a future SDK that propagates
    // cancellation still exits quietly on Ctrl+C / host shutdown
    // instead of dumping a stack trace.
    [ExcludeFromCodeCoverage]
    static async Task RunQuietlyAsync(McpServer server, CancellationToken cancellationToken)
    {
        try
        {
            await server.RunAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Ctrl+C / host shutdown: exit quietly.
        }
    }

    static string ServerVersion
    {
        get
        {
            var assembly = typeof(BrainfuckMcpServer).Assembly;
            return assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                ?? assembly.GetName().Version?.ToString(3)
                ?? "0.0.0";
        }
    }
}
