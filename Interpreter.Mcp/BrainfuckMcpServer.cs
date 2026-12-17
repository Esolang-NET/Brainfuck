using Esolang.Brainfuck.Processor;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Esolang.Brainfuck.Interpreter.Mcp;

/// <summary>
/// Structured result of a single <c>brainfuck_run</c> MCP tool call.
/// </summary>
/// <param name="Status">
/// One of <c>completed</c>, <c>step_limit</c>, <c>timeout</c>,
/// <c>output_limit</c>, <c>invalid_request</c>, or <c>runtime_error</c>.
/// </param>
/// <param name="OutputText">Program output decoded as UTF-8 (invalid sequences are replaced); only this call's increment when resuming from a state token.</param>
/// <param name="OutputBase64">Program output bytes, base64-encoded; only this call's increment when resuming from a state token.</param>
/// <param name="Steps">Cumulative number of executed Brainfuck instructions, including steps before a resumed state token.</param>
/// <param name="Truncated">Whether output was cut off by the output limit.</param>
/// <param name="InputConsumed">Cumulative input bytes consumed, including input consumed before a resumed state token.</param>
/// <param name="InputClosed">Whether the input is closed at the stop point, so a continuation token rejects appended input.</param>
/// <param name="StateToken">Opaque token capturing the stop-point state for resumption, or <see langword="null"/> when the execution cannot be continued.</param>
/// <param name="StateTokenUnavailableReason">Why no state token was issued for a continuable state, otherwise <see langword="null"/>.</param>
/// <param name="Error">Error detail, or <see langword="null"/> on success.</param>
public sealed record BrainfuckRunResult(
    [property: JsonPropertyName("status")]
    [property: Description("Outcome of the run: one of completed, step_limit, timeout, output_limit, invalid_request, or runtime_error. Always check this field; a non-completed status is reported here rather than as a protocol error.")]
    string Status,
    [property: JsonPropertyName("outputText")]
    [property: Description("Program output bytes decoded as UTF-8. Without a state argument this is the full output; when resuming from a state token it is only the output produced by this call. Invalid UTF-8 sequences are replaced with U+FFFD; use outputBase64 for the exact bytes.")]
    string OutputText,
    [property: JsonPropertyName("outputBase64")]
    [property: Description("Exact program output bytes, base64-encoded. Full output, or only this call's increment when resuming from a state token.")]
    string OutputBase64,
    [property: JsonPropertyName("steps")]
    [property: Description("Cumulative number of Brainfuck instructions executed, including steps executed before a resumed state token. The maxSteps limit itself applies to this call only.")]
    long Steps,
    [property: JsonPropertyName("truncated")]
    [property: Description("Whether output was cut off by the maxOutputBytes limit.")]
    bool Truncated,
    [property: JsonPropertyName("inputConsumed")]
    [property: Description("Cumulative number of input bytes consumed, including input consumed before a resumed state token. When continuing from stateToken, pass input starting at this offset: the unconsumed remainder plus any appended input.")]
    long InputConsumed,
    [property: JsonPropertyName("inputClosed")]
    [property: Description("Whether the input is closed at the stop point: a continuation stateToken issued here rejects appended input. True when the resumed token was issued with the input closed, or when this run already read past the end of its input (EOF delivered as NUL).")]
    bool InputClosed,
    [property: JsonPropertyName("stateToken")]
    [property: Description("Opaque state token capturing the exact machine state at the stop point. Pass it back as the state argument of brainfuck_run or brainfuck_step to resume without re-executing from the start. Issued for step_limit, timeout, and output_limit; null when status is completed, invalid_request, or runtime_error, and when the state cannot be serialized (see stateTokenUnavailableReason).")]
    string? StateToken,
    [property: JsonPropertyName("stateTokenUnavailableReason")]
    [property: Description("Why no stateToken was issued for a state that did not complete (for example the state is too large to serialize, or a runtime error occurred). Null when a token was issued, and when no token applies (completed or invalid_request).")]
    string? StateTokenUnavailableReason,
    [property: JsonPropertyName("error")]
    [property: Description("Error or limit detail, or null when status is completed.")]
    string? Error);

/// <summary>
/// Snapshot of the Brainfuck machine state at a step boundary, as
/// reported by <c>brainfuck_step</c>.
/// </summary>
/// <param name="Tape">Tape cells in a window around the pointer (radius 32).</param>
/// <param name="TapeStart">Tape index of the first cell in <paramref name="Tape"/>.</param>
/// <param name="TapeLength">Total tape length in cells.</param>
/// <param name="Pointer">Current tape pointer index.</param>
/// <param name="Cell">Value of the cell at the pointer.</param>
/// <param name="SequenceIndex">Index of the next instruction to execute.</param>
/// <param name="NextCommand">Next instruction, or <see langword="null"/> when finished.</param>
/// <param name="LastCommand">Most recently executed instruction, or <see langword="null"/> before the first step.</param>
public sealed record BrainfuckStepState(
    [property: JsonPropertyName("tape")]
    [property: Description("Tape cell values in a window of radius 32 around the pointer, in tape order. The whole tape is returned while every cell is within the radius of the pointer.")]
    int[] Tape,
    [property: JsonPropertyName("tapeStart")]
    [property: Description("Tape index of the first cell in the tape window.")]
    long TapeStart,
    [property: JsonPropertyName("tapeLength")]
    [property: Description("Total tape length in cells, including cells outside the returned window.")]
    long TapeLength,
    [property: JsonPropertyName("pointer")]
    [property: Description("Current tape pointer index.")]
    long Pointer,
    [property: JsonPropertyName("cell")]
    [property: Description("Value (0-255) of the cell at the pointer.")]
    int Cell,
    [property: JsonPropertyName("sequenceIndex")]
    [property: Description("Index of the next instruction to execute within the parsed instruction sequence (comments count as instructions).")]
    long SequenceIndex,
    [property: JsonPropertyName("nextCommand")]
    [property: Description("Next instruction to execute: one of > < + - . , [ ], or comment for a non-command character. Null when the program has finished.")]
    string? NextCommand,
    [property: JsonPropertyName("lastCommand")]
    [property: Description("Most recently executed instruction, in the same form as nextCommand. Null before the first step.")]
    string? LastCommand);

/// <summary>
/// What a <c>brainfuck_step</c> execution is waiting for when its
/// status is <c>waiting_input</c>.
/// </summary>
/// <param name="Kind">Kind of input awaited; always <c>char</c> for Brainfuck.</param>
public sealed record BrainfuckStepWaitingForInput(
    [property: JsonPropertyName("kind")]
    [property: Description("Kind of input awaited. Brainfuck always awaits a single input byte, reported as char.")]
    string Kind);

/// <summary>
/// Structured result of a single <c>brainfuck_step</c> MCP tool call.
/// </summary>
/// <param name="Status">
/// One of <c>paused</c>, <c>waiting_input</c>, <c>completed</c>,
/// <c>timeout</c>, <c>output_limit</c>, <c>invalid_request</c>, or
/// <c>runtime_error</c>.
/// </param>
/// <param name="OutputText">Output up to the stop point (full output, or only the increment when resuming from a state token), decoded as UTF-8.</param>
/// <param name="OutputBase64">Output bytes up to the stop point (full, or increment only when resuming), base64-encoded.</param>
/// <param name="Steps">Cumulative number of instructions executed, including steps before a resumed state token.</param>
/// <param name="RequestedSteps">Requested step count after server-side clamping (total, or previous cumulative plus advance when resuming).</param>
/// <param name="Truncated">Whether output was cut off by the output limit.</param>
/// <param name="InputConsumed">Cumulative input bytes consumed, including input consumed before a resumed state token.</param>
/// <param name="InputClosed">Whether the input is closed at the stop point, so a continuation token rejects appended input.</param>
/// <param name="WaitingForInput">Awaited input when status is <c>waiting_input</c>, otherwise <see langword="null"/>.</param>
/// <param name="State">Machine state at the stop point, or <see langword="null"/> for <c>invalid_request</c>.</param>
/// <param name="StateToken">Opaque token capturing the stop-point state for incremental resumption, or <see langword="null"/> when the execution cannot be continued.</param>
/// <param name="StateTokenUnavailableReason">Why no state token was issued for a continuable state, otherwise <see langword="null"/>.</param>
/// <param name="Error">Error or limit detail, or <see langword="null"/> on success.</param>
public sealed record BrainfuckStepResult(
    [property: JsonPropertyName("status")]
    [property: Description("Outcome of the step execution: paused (requested step count reached), waiting_input (input exhausted before the requested step count; append input and call again or resume from stateToken with the appended input, or pass inputClosed), completed (program finished), timeout, output_limit, invalid_request, or runtime_error. Always check this field; a non-completed status is reported here rather than as a protocol error.")]
    string Status,
    [property: JsonPropertyName("outputText")]
    [property: Description("Program output bytes up to the stop point, decoded as UTF-8. Without a state argument this is the full output from the start; when resuming from a state token it is only the output produced by this call. Invalid UTF-8 sequences are replaced with U+FFFD; use outputBase64 for the exact bytes.")]
    string OutputText,
    [property: JsonPropertyName("outputBase64")]
    [property: Description("Exact program output bytes up to the stop point, base64-encoded. Full output from the start, or only this call's increment when resuming from a state token.")]
    string OutputBase64,
    [property: JsonPropertyName("steps")]
    [property: Description("Cumulative number of Brainfuck instructions executed, including steps executed before a resumed state token.")]
    long Steps,
    [property: JsonPropertyName("requestedSteps")]
    [property: Description("Requested step count after server-side clamping (default 1000, capped at 100000000): the total to reach when re-executing, or the previous cumulative steps plus the clamped advanceSteps when resuming from a state token. Also reported for invalid_request; when the request is rejected before a state token is read, it is the clamped steps or advanceSteps request alone.")]
    long RequestedSteps,
    [property: JsonPropertyName("truncated")]
    [property: Description("Whether output was cut off by the maxOutputBytes limit.")]
    bool Truncated,
    [property: JsonPropertyName("inputConsumed")]
    [property: Description("Cumulative number of input bytes consumed up to the stop point, including input consumed before a resumed state token.")]
    long InputConsumed,
    [property: JsonPropertyName("inputClosed")]
    [property: Description("Whether the input is closed at the stop point: a continuation stateToken issued here rejects appended input, and reads past the end yield NUL instead of waiting_input.")]
    bool InputClosed,
    [property: JsonPropertyName("waitingForInput")]
    [property: Description("What input is awaited when status is waiting_input; otherwise null.")]
    BrainfuckStepWaitingForInput? WaitingForInput,
    [property: JsonPropertyName("state")]
    [property: Description("Machine state at the stop point (tape window, pointer, next and last instruction). Null when status is invalid_request.")]
    BrainfuckStepState? State,
    [property: JsonPropertyName("stateToken")]
    [property: Description("Opaque state token capturing the exact machine state at the stop point. Pass it back as the state argument of brainfuck_step or brainfuck_run to resume incrementally from here without re-executing from the start. Issued for paused, waiting_input, timeout, and output_limit; null when status is completed, invalid_request, or runtime_error, and when the state cannot be serialized (see stateTokenUnavailableReason). The token is not human-readable; use state for inspection.")]
    string? StateToken,
    [property: JsonPropertyName("stateTokenUnavailableReason")]
    [property: Description("Why no stateToken was issued for a state that did not complete (for example the state is too large to serialize, or a runtime error occurred). Null when a token was issued, and when no token applies (completed or invalid_request).")]
    string? StateTokenUnavailableReason,
    [property: JsonPropertyName("error")]
    [property: Description("Error or limit detail, or null when status is paused, waiting_input, or completed.")]
    string? Error);

/// <summary>
/// Source-generated JSON metadata for the MCP tool surface (Native AOT safe).
/// </summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(BrainfuckRunResult))]
[JsonSerializable(typeof(BrainfuckStepResult))]
[JsonSerializable(typeof(BrainfuckStepState))]
[JsonSerializable(typeof(BrainfuckStepWaitingForInput))]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(long?))]
[JsonSerializable(typeof(int?))]
[JsonSerializable(typeof(bool?))]
sealed partial class BrainfuckMcpJsonContext : JsonSerializerContext;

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
    /// <summary>Default total step count for <c>brainfuck_step</c>.</summary>
    public const long DefaultSteps = 1_000;
    /// <summary>Default incremental step count when resuming from a state token.</summary>
    public const long DefaultAdvanceSteps = 1_000;
    /// <summary>Radius of the tape window reported by <c>brainfuck_step</c>.</summary>
    public const int TapeWindowRadius = 32;

    /// <summary>
    /// Runs a Brainfuck program once (one-shot, no session) and returns
    /// its output, or resumes from a state token and runs from there.
    /// </summary>
    /// <param name="source">Brainfuck source code using the default syntax (&gt; &lt; + - . , [ ]). Optional when <paramref name="state"/> embeds the source; required and hash-checked for hash-only tokens, and must match an embedded source when supplied.</param>
    /// <param name="input">Optional input text, encoded as UTF-8 and fed byte by byte to ',' instructions; reads past the end yield NUL. When resuming from <paramref name="state"/>, this is the input starting at the previous result's inputConsumed offset: the unconsumed remainder plus any appended input.</param>
    /// <param name="maxSteps">Maximum instructions executed by this call (default 10000000, capped at 100000000), including when resuming from <paramref name="state"/>.</param>
    /// <param name="timeoutMs">Execution timeout in milliseconds (default 5000, capped at 30000).</param>
    /// <param name="maxOutputBytes">Maximum output bytes returned by this call (default 65536, capped at 1048576).</param>
    /// <param name="state">State token from an earlier <c>brainfuck_step</c> or <c>brainfuck_run</c> result; resumes execution from that state instead of starting over.</param>
    /// <param name="includeStateSource">Whether a state token issued by this call embeds the source (default true); when false it carries only a source hash and resuming requires passing <paramref name="source"/> again.</param>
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
    [Description("Run a Brainfuck program with the default syntax and return its output. " +
        "Without state, source is required and execution starts from the beginning. " +
        "With state (a stateToken from an earlier brainfuck_step or brainfuck_run result), execution " +
        "resumes from that exact state and runs for up to maxSteps more instructions in this call; " +
        "source may be omitted when the token embeds it, a hash-only token requires the same source " +
        "again (hash-checked), and a supplied source that does not match the token is invalid_request. " +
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
        [Description("Brainfuck source code using the default syntax (> < + - . , [ ]). Required unless state embeds the source; when state carries only a source hash, source is required and must match the hash, and a supplied source must match an embedded source.")] string? source = null,
        [Description("Optional input text, encoded as UTF-8 (at most 65536 bytes) and fed byte by byte to ',' instructions. Reads past the end yield NUL. When resuming from state, pass the input starting at the previous result's inputConsumed offset: the unconsumed remainder plus any appended input. Input cannot be appended when the token was issued with the input closed; a run that has already delivered EOF as NUL issues its continuation token with the input closed.")] string? input = null,
        [Description("Maximum instructions executed by this call, including when resuming from state. Default 10000000, capped at 100000000. The reported steps count is cumulative across resumes.")] long? maxSteps = null,
        [Description("Execution timeout in milliseconds. Default 5000, capped at 30000.")] int? timeoutMs = null,
        [Description("Maximum output bytes returned by this call. Default 65536, capped at 1048576.")] int? maxOutputBytes = null,
        [Description("State token (stateToken) from an earlier brainfuck_step or brainfuck_run result. When given, execution resumes from that state instead of starting over. The token is opaque and must be passed back unchanged.")] string? state = null,
        [Description("Whether a stateToken issued by this call embeds the source. Default true, so resuming needs no source. When false, the token carries only a source hash (smaller) and resuming requires passing the same source again.")] bool? includeStateSource = null,
        CancellationToken cancellationToken = default)
    {
        if (state is null && source is null)
            return Invalid("source is required when state is not specified.");
        if (!TryValidateSourceAndInput(source, input, out var inputBytes, out var validationError))
            return Invalid(validationError);
        if (maxSteps is <= 0 || timeoutMs is <= 0 || maxOutputBytes is <= 0)
            return Invalid("maxSteps, timeoutMs, and maxOutputBytes must be positive when specified.");

        var effectiveMaxSteps = Math.Min(maxSteps ?? DefaultMaxSteps, MaxStepsCap);
        var effectiveTimeoutMs = Math.Min(timeoutMs ?? DefaultTimeoutMs, TimeoutMsCap);
        var effectiveMaxOutputBytes = Math.Min(maxOutputBytes ?? DefaultMaxOutputBytes, MaxOutputBytesCap);
        var effectiveIncludeStateSource = includeStateSource ?? true;

        // The processor loop never yields for non-I/O instructions, so run it on a
        // worker thread to keep the MCP transport responsive to cancellation.
        return await Task.Run(
            () => state is null
                ? RunCore(source!, inputBytes, effectiveMaxSteps, effectiveTimeoutMs, effectiveMaxOutputBytes, effectiveIncludeStateSource, cancellationToken)
                : ResumeRunCore(state, source, inputBytes, effectiveMaxSteps, effectiveTimeoutMs, effectiveMaxOutputBytes, effectiveIncludeStateSource, cancellationToken),
            CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>
    /// Executes a Brainfuck program up to a total step count
    /// (stateless re-execution), or resumes incrementally from a state
    /// token issued by an earlier call, and returns the machine state
    /// at the stop point.
    /// </summary>
    /// <param name="source">Brainfuck source code using the default syntax (&gt; &lt; + - . , [ ]). Optional when <paramref name="state"/> embeds the source.</param>
    /// <param name="input">Input text encoded as UTF-8: the full input when re-executing, or only the appended input when resuming from <paramref name="state"/>.</param>
    /// <param name="steps">Total step count to reach (default 1000, capped at 100000000; 0 observes the initial state). Mutually exclusive with <paramref name="state"/>.</param>
    /// <param name="inputClosed">Whether the input is complete; when true, reads past the end yield NUL instead of waiting.</param>
    /// <param name="timeoutMs">Execution timeout in milliseconds (default 5000, capped at 30000).</param>
    /// <param name="maxOutputBytes">Maximum output bytes returned (default 65536, capped at 1048576).</param>
    /// <param name="state">State token from an earlier <c>brainfuck_step</c> result; resumes incrementally from that state.</param>
    /// <param name="advanceSteps">Incremental step count when resuming from <paramref name="state"/> (default 1000, capped at 100000000).</param>
    /// <param name="includeStateSource">Whether the issued state token embeds the source (default true); when false it carries only a source hash and resuming requires passing <paramref name="source"/> again.</param>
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
        "The server is stateless and offers two ways to advance. " +
        "Without state, every call re-executes from the beginning up to the total steps count: " +
        "increase steps to advance, decrease it to go back, pass the full input text each time, " +
        "and output is the full output from the start. " +
        "With state (a stateToken from an earlier result), execution resumes incrementally from that " +
        "exact state for advanceSteps more steps: input starts at the previous result's inputConsumed " +
        "offset (the unconsumed remainder plus any appended input), output is only what this call " +
        "produced, and source may be omitted when the token embeds it. " +
        "steps and state are mutually exclusive. " +
        "Continuable results (paused, waiting_input, timeout, output_limit) carry a fresh stateToken; " +
        "completed results do not. " +
        "If the program needs more input than supplied, status is waiting_input unless inputClosed is true, " +
        "in which case reads past the end yield NUL as in brainfuck_run. " +
        "Execution is bounded by steps or advanceSteps, timeoutMs, and maxOutputBytes (server-side caps apply). " +
        "Check the status field of the result for the outcome.")]
    public static async Task<BrainfuckStepResult> StepAsync(
        [Description("Brainfuck source code using the default syntax (> < + - . , [ ]). Required unless state embeds the source; when state carries only a source hash, source is required and must match the hash.")] string? source = null,
        [Description("Input text, encoded as UTF-8 (at most 65536 bytes) and fed byte by byte to ',' instructions. Without state, pass the whole input on every call. With state, pass the input starting at the previous result's inputConsumed offset: the unconsumed remainder plus any appended input (after waiting_input everything was consumed, so just the appended input). The token does not store unconsumed input.")] string? input = null,
        [Description("Total step count to reach from the start. Default 1000, capped at 100000000. Zero observes the initial state. Comment (non-command) characters count as steps, as in brainfuck_run. Cannot be combined with state; use advanceSteps when resuming.")] long? steps = null,
        [Description("Declare the input complete. When true, reads past the end yield NUL; when false or omitted, exhausting the input stops with status waiting_input. The declaration is stored in the issued stateToken, so resuming keeps the input closed and cannot append more input.")] bool? inputClosed = null,
        [Description("Execution timeout in milliseconds. Default 5000, capped at 30000.")] int? timeoutMs = null,
        [Description("Maximum output bytes returned by this call. Default 65536, capped at 1048576.")] int? maxOutputBytes = null,
        [Description("State token (stateToken) from an earlier brainfuck_step result. When given, execution resumes incrementally from that state instead of re-executing from the start. The token is opaque and must be passed back unchanged.")] string? state = null,
        [Description("Incremental step count to advance when resuming from state. Default 1000, capped at 100000000. Zero observes the resumed state. Only valid together with state.")] long? advanceSteps = null,
        [Description("Whether the stateToken issued by this call embeds the source. Default true, so resuming needs no source. When false, the token carries only a source hash (smaller) and resuming requires passing the same source again.")] bool? includeStateSource = null,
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

        var effectiveTimeoutMs = Math.Min(timeoutMs ?? DefaultTimeoutMs, TimeoutMsCap);
        var effectiveMaxOutputBytes = Math.Min(maxOutputBytes ?? DefaultMaxOutputBytes, MaxOutputBytesCap);
        var effectiveIncludeStateSource = includeStateSource ?? true;

        // As in RunAsync, keep the transport responsive to cancellation.
        return await Task.Run(
            () => state is null
                ? StepCore(source!, inputBytes, requestedSteps, inputClosed ?? false, effectiveTimeoutMs, effectiveMaxOutputBytes, effectiveIncludeStateSource, cancellationToken)
                : ResumeCore(state, source, inputBytes, requestedSteps, inputClosed ?? false, effectiveTimeoutMs, effectiveMaxOutputBytes, effectiveIncludeStateSource, cancellationToken),
            CancellationToken.None).ConfigureAwait(false);
    }

    static BrainfuckRunResult Invalid(string error)
        => new("invalid_request", string.Empty, string.Empty, 0, false, 0, false, null, null, error);

    static BrainfuckStepResult InvalidStep(string error, long requestedSteps)
        => new("invalid_request", string.Empty, string.Empty, 0, requestedSteps, false, 0, false, null, null, null, null, error);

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

    // Internal so tests can exercise the defensive runtime_error path,
    // which no valid Brainfuck program can reach through RunAsync.
    internal static Task<BrainfuckRunResult> RunCore(
        string source,
        byte[] inputBytes,
        long maxSteps,
        int timeoutMs,
        int maxOutputBytes,
        CancellationToken cancellationToken)
        => RunCore(
            source, inputBytes, maxSteps, timeoutMs, maxOutputBytes,
            includeStateSource: true, cancellationToken);

    static Task<BrainfuckRunResult> RunCore(
        string source,
        byte[] inputBytes,
        long maxSteps,
        int timeoutMs,
        int maxOutputBytes,
        bool includeStateSource,
        CancellationToken cancellationToken)
        => ExecuteRunCore(
            source, initialContext: null, initialSteps: 0, initialInputConsumed: 0,
            lastCommandCode: -1, inputClosed: false,
            inputBytes, maxSteps, timeoutMs, maxOutputBytes,
            includeStateSource, cancellationToken);

    static async Task<BrainfuckRunResult> ResumeRunCore(
        string state,
        string? source,
        byte[] inputBytes,
        long maxSteps,
        int timeoutMs,
        int maxOutputBytes,
        bool includeStateSource,
        CancellationToken cancellationToken)
    {
        // Only the default syntax is accepted, and the source length
        // cap applies to embedded sources too; both are checked
        // during decoding, before the source is re-parsed, so a
        // custom-syntax token is never resumed here and re-issued as
        // a default-syntax token.
        if (!BrainfuckStateToken.TryDecode(
                state, source, allowCustomSyntax: false,
                maxSourceLength: MaxSourceLength, out var snapshot, out var error))
            return Invalid(error);
        var resumed = snapshot!;
        if (resumed.InputClosed && inputBytes.Length > 0)
            return Invalid(
                "input cannot be appended because the state token was issued with inputClosed.");
        return await ExecuteRunCore(
            resumed.Source, resumed.Context, resumed.Steps, resumed.InputConsumed,
            resumed.LastCommandCode, resumed.InputClosed,
            inputBytes, maxSteps, timeoutMs, maxOutputBytes,
            includeStateSource, cancellationToken).ConfigureAwait(false);
    }

    static async Task<BrainfuckRunResult> ExecuteRunCore(
        string source,
        Processor.BrainfuckContext? initialContext,
        long initialSteps,
        long initialInputConsumed,
        int lastCommandCode,
        bool inputClosed,
        byte[] inputBytes,
        long maxSteps,
        int timeoutMs,
        int maxOutputBytes,
        bool includeStateSource,
        CancellationToken cancellationToken)
    {
        var output = new List<byte>();
        long executedSteps = 0;
        var truncated = false;
        string status;
        string? error = null;
        var context = default(Processor.BrainfuckContext);
        var inputIndex = 0;
        var eofDelivered = false;

        using var timeoutSource = new CancellationTokenSource(timeoutMs);
        using var linkedSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutSource.Token);
        var token = linkedSource.Token;

        try
        {
            context = initialContext ?? new Processor.BrainfuckContext(
                new BrainfuckSequenceEnumerable(source)
                    .Select(static v => v.Sequence)
                    .ToArray()
                    .AsMemory(),
                Stack: [0], SequencesIndex: 0, StackIndex: 0);
            while (Processor.SequenceCommands.BrainfuckSequenceCommand.TryGetCommand(context, out var command))
            {
                if (executedSteps >= maxSteps)
                {
                    status = "step_limit";
                    error = $"Step limit of {maxSteps} reached.";
                    return Result(status, error);
                }
                var sequence = context.Sequences.Span[context.SequencesIndex];
                if (command.IsIoCommand)
                {
                    var ioEvent = await command.GetIoEventAsync(token).ConfigureAwait(false);
                    // Account for I/O only after the instruction has
                    // executed, as in ExecuteStepCore, so a token
                    // issued after a timeout neither skips nor
                    // duplicates a byte on resume.
                    var consumedInput = false;
                    var pendingEof = false;
                    byte? pendingOutput = null;
                    if (ioEvent is Esolang.Processor.IOEvent.InputCharEvent inputCharEvent)
                    {
                        consumedInput = inputIndex < inputBytes.Length;
                        pendingEof = !consumedInput;
                        inputCharEvent.Write(consumedInput ? (char)inputBytes[inputIndex] : '\0');
                    }
                    else if (ioEvent is Esolang.Processor.IOEvent.OutputCharEvent outputCharEvent)
                    {
                        if (output.Count >= maxOutputBytes)
                        {
                            truncated = true;
                            return Result(
                                "output_limit",
                                $"Output limit of {maxOutputBytes} bytes reached.");
                        }
                        pendingOutput = (byte)outputCharEvent.Output;
                    }
                    context = ioEvent is null
                        ? await command.ExecuteAsync(token).ConfigureAwait(false)
                        : await command.ExecuteAsync(ioEvent, token).ConfigureAwait(false);
                    if (consumedInput)
                        inputIndex++;
                    if (pendingEof)
                        eofDelivered = true;
                    if (pendingOutput is { } outputByte)
                        output.Add(outputByte);
                }
                else
                {
                    context = await command.ExecuteAsync(token).ConfigureAwait(false);
                }
                lastCommandCode = (int)sequence;
                executedSteps++;
            }

            status = "completed";
        }
        catch (OperationCanceledException) when (timeoutSource.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            status = "timeout";
            error = $"Execution timed out after {timeoutMs} ms.";
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            status = "runtime_error";
            error = ex.Message;
        }

        return Result(status, error);

        BrainfuckRunResult Result(string resultStatus, string? resultError)
        {
            var bytes = output.ToArray();
            var cumulativeSteps = initialSteps + executedSteps;
            var cumulativeInputConsumed = initialInputConsumed + inputIndex;
            // A run reads past the end of its input as NUL, so once
            // EOF has actually been delivered the input is closed for
            // any continuation: appending input afterwards would not
            // reproduce this execution. Before that point the token
            // stays open and the caller continues with the unconsumed
            // remainder plus any appended input.
            var closed = inputClosed || eofDelivered;
            var (stateToken, stateTokenUnavailableReason) = IssueStateToken(
                resultStatus, source, context, cumulativeSteps,
                cumulativeInputConsumed, lastCommandCode,
                closed, includeStateSource);
            return new(
                resultStatus,
                Encoding.UTF8.GetString(bytes),
                Convert.ToBase64String(bytes),
                cumulativeSteps,
                truncated,
                cumulativeInputConsumed,
                closed,
                stateToken,
                stateTokenUnavailableReason,
                resultError);
        }
    }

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
        => ExecuteStepCore(
            source, initialContext: null, initialSteps: 0, initialInputConsumed: 0,
            lastCommandCode: -1, stepBudget: requestedSteps, requestedSteps,
            inputBytes, inputClosed, timeoutMs, maxOutputBytes,
            includeStateSource, cancellationToken);

    static async Task<BrainfuckStepResult> ResumeCore(
        string state,
        string? source,
        byte[] inputBytes,
        long advanceSteps,
        bool inputClosed,
        int timeoutMs,
        int maxOutputBytes,
        bool includeStateSource,
        CancellationToken cancellationToken)
    {
        // brainfuck_step only accepts the default syntax. A token
        // issued elsewhere (for example by a future CLI step command)
        // with a custom syntax must not resume here: this server
        // would re-issue its continuation as a default-syntax token
        // for a source that only parses under the custom syntax. The
        // syntax and embedded-source length checks run during
        // decoding, before the source is re-parsed.
        if (!BrainfuckStateToken.TryDecode(
                state, source, allowCustomSyntax: false,
                maxSourceLength: MaxSourceLength, out var snapshot, out var error))
            return InvalidStep(error, advanceSteps);
        var resumed = snapshot!;
        // inputClosed is part of the token state: once the input was
        // declared complete (and EOF may already have been delivered),
        // a resume cannot reopen it or append more input.
        if (resumed.InputClosed && inputBytes.Length > 0)
            return InvalidStep(
                "input cannot be appended because the state token was issued with inputClosed.",
                resumed.Steps + advanceSteps);
        return await ExecuteStepCore(
            resumed.Source, resumed.Context, resumed.Steps, resumed.InputConsumed,
            resumed.LastCommandCode, stepBudget: advanceSteps,
            requestedSteps: resumed.Steps + advanceSteps,
            inputBytes, resumed.InputClosed || inputClosed, timeoutMs, maxOutputBytes,
            includeStateSource, cancellationToken).ConfigureAwait(false);
    }

    static async Task<BrainfuckStepResult> ExecuteStepCore(
        string source,
        Processor.BrainfuckContext? initialContext,
        long initialSteps,
        long initialInputConsumed,
        int lastCommandCode,
        long stepBudget,
        long requestedSteps,
        byte[] inputBytes,
        bool inputClosed,
        int timeoutMs,
        int maxOutputBytes,
        bool includeStateSource,
        CancellationToken cancellationToken)
    {
        var output = new List<byte>();
        long executedSteps = 0;
        var truncated = false;
        string status;
        string? error = null;
        var context = default(Processor.BrainfuckContext);
        var inputIndex = 0;

        using var timeoutSource = new CancellationTokenSource(timeoutMs);
        using var linkedSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutSource.Token);
        var token = linkedSource.Token;

        try
        {
            // A null initial context means re-execution from the start:
            // parse the source (default syntax only) here so a fault
            // still reports runtime_error with an empty state.
            context = initialContext ?? new Processor.BrainfuckContext(
                new BrainfuckSequenceEnumerable(source)
                    .Select(static v => v.Sequence)
                    .ToArray()
                    .AsMemory(),
                Stack: [0], SequencesIndex: 0, StackIndex: 0);
            while (Processor.SequenceCommands.BrainfuckSequenceCommand.TryGetCommand(context, out var command))
            {
                if (executedSteps >= stepBudget)
                {
                    return Result("paused", null, null);
                }
                if (command.RequiredInput && inputIndex >= inputBytes.Length && !inputClosed)
                {
                    // Stop before executing the input instruction so the
                    // caller can append input and continue; never fall
                    // through to the EOF (NUL) behavior undeclared.
                    return Result("waiting_input", new BrainfuckStepWaitingForInput("char"), null);
                }
                var sequence = context.Sequences.Span[context.SequencesIndex];
                if (command.IsIoCommand)
                {
                    var ioEvent = await command.GetIoEventAsync(token).ConfigureAwait(false);
                    // Account for I/O only after the instruction has
                    // executed: if the timeout fires inside
                    // ExecuteAsync, the returned state token still
                    // points at this instruction, so counting the
                    // input as consumed (or the output as emitted)
                    // here would skip or duplicate a byte on resume.
                    var consumedInput = false;
                    byte? pendingOutput = null;
                    if (ioEvent is Esolang.Processor.IOEvent.InputCharEvent inputCharEvent)
                    {
                        consumedInput = inputIndex < inputBytes.Length;
                        inputCharEvent.Write(consumedInput ? (char)inputBytes[inputIndex] : '\0');
                    }
                    else if (ioEvent is Esolang.Processor.IOEvent.OutputCharEvent outputCharEvent)
                    {
                        if (output.Count >= maxOutputBytes)
                        {
                            truncated = true;
                            return Result("output_limit", null,
                                $"Output limit of {maxOutputBytes} bytes reached.");
                        }
                        pendingOutput = (byte)outputCharEvent.Output;
                    }
                    context = ioEvent is null
                        ? await command.ExecuteAsync(token).ConfigureAwait(false)
                        : await command.ExecuteAsync(ioEvent, token).ConfigureAwait(false);
                    if (consumedInput)
                        inputIndex++;
                    if (pendingOutput is { } outputByte)
                        output.Add(outputByte);
                }
                else
                {
                    context = await command.ExecuteAsync(token).ConfigureAwait(false);
                }
                lastCommandCode = (int)sequence;
                executedSteps++;
            }

            status = "completed";
        }
        catch (OperationCanceledException) when (timeoutSource.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            status = "timeout";
            error = $"Execution timed out after {timeoutMs} ms.";
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            status = "runtime_error";
            error = ex.Message;
        }

        return Result(status, null, error);

        BrainfuckStepResult Result(
            string resultStatus,
            BrainfuckStepWaitingForInput? waitingForInput,
            string? resultError)
        {
            var bytes = output.ToArray();
            var cumulativeSteps = initialSteps + executedSteps;
            var cumulativeInputConsumed = initialInputConsumed + inputIndex;
            var (stateToken, stateTokenUnavailableReason) = IssueStateToken(
                resultStatus, source, context, cumulativeSteps,
                cumulativeInputConsumed, lastCommandCode, inputClosed, includeStateSource);
            return new(
                resultStatus,
                Encoding.UTF8.GetString(bytes),
                Convert.ToBase64String(bytes),
                cumulativeSteps,
                requestedSteps,
                truncated,
                cumulativeInputConsumed,
                inputClosed,
                waitingForInput,
                CaptureState(context, lastCommandCode < 0 ? null : CommandName((BrainfuckSequence)lastCommandCode)),
                stateToken,
                stateTokenUnavailableReason,
                resultError);
        }
    }

    // Internal so tests can exercise the token-unavailable branch with a
    // state too large to serialize, which no short program reaches.
    internal static (string? Token, string? UnavailableReason) IssueStateToken(
        string status,
        string source,
        Processor.BrainfuckContext context,
        long steps,
        long inputConsumed,
        int lastCommandCode,
        bool inputClosed,
        bool includeSource)
    {
        if (status == "completed")
            return (null, null);
        if (status == "runtime_error")
            return (null, "No state token is issued after a runtime error.");
        BrainfuckStateToken.TryIssue(
            source, context, steps, inputConsumed, lastCommandCode,
            inputClosed, includeSource, out var token, out var unavailableReason);
        return (token, unavailableReason);
    }

    // Internal so tests can capture the state of a default (empty)
    // context, which no execution path produces.
    internal static BrainfuckStepState CaptureState(Processor.BrainfuckContext context, string? lastCommand)
    {
        var tapeLength = context.Stack.IsDefault ? 0 : context.Stack.Length;
        var tapeStart = Math.Max(0, context.StackIndex - TapeWindowRadius);
        var tapeEnd = Math.Min(tapeLength, context.StackIndex + TapeWindowRadius + 1);
        var tape = new int[tapeEnd - tapeStart];
        for (var i = 0; i < tape.Length; i++)
            tape[i] = context.Stack[tapeStart + i];
        var nextCommand = context.SequencesIndex < context.Sequences.Length
            ? CommandName(context.Sequences.Span[context.SequencesIndex])
            : null;
        return new(
            tape,
            tapeStart,
            tapeLength,
            context.StackIndex,
            tapeLength == 0 ? 0 : context.Stack[context.StackIndex],
            context.SequencesIndex,
            nextCommand,
            lastCommand);
    }

    static string CommandName(BrainfuckSequence sequence) => sequence switch
    {
        BrainfuckSequence.IncrementPointer => ">",
        BrainfuckSequence.DecrementPointer => "<",
        BrainfuckSequence.IncrementCurrent => "+",
        BrainfuckSequence.DecrementCurrent => "-",
        BrainfuckSequence.Output => ".",
        BrainfuckSequence.Input => ",",
        BrainfuckSequence.Begin => "[",
        BrainfuckSequence.End => "]",
        _ => "comment",
    };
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
            TypeInfoResolver = BrainfuckMcpJsonContext.Default,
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
                "Use brainfuck_run to execute Brainfuck programs (default syntax) and verify their output, " +
                "either from source or by passing back a result's stateToken as state to resume from that " +
                "exact state. Use brainfuck_step to inspect the machine state (tape, pointer, next " +
                "instruction) when debugging: re-execute up to a total step count, or resume from a " +
                "stateToken incrementally. " +
                "Execution is one-shot and stateless, bounded by step, time, and output limits.",
            ToolCollection =
            [
                // Explicit registration only; no assembly scanning (Native AOT).
                McpServerTool.Create(
                    (Func<string?, string?, long?, int?, int?, string?, bool?, CancellationToken, Task<BrainfuckRunResult>>)BrainfuckMcpTools.RunAsync,
                    new McpServerToolCreateOptions { SerializerOptions = serializerOptions }),
                McpServerTool.Create(
                    (Func<string?, string?, long?, bool?, int?, int?, string?, long?, bool?, CancellationToken, Task<BrainfuckStepResult>>)BrainfuckMcpTools.StepAsync,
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
