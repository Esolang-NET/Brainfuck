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
/// <param name="OutputText">Program output decoded as UTF-8 (invalid sequences are replaced).</param>
/// <param name="OutputBase64">Program output bytes, base64-encoded.</param>
/// <param name="Steps">Number of executed Brainfuck instructions.</param>
/// <param name="Truncated">Whether output was cut off by the output limit.</param>
/// <param name="Error">Error detail, or <see langword="null"/> on success.</param>
public sealed record BrainfuckRunResult(
    [property: JsonPropertyName("status")]
    [property: Description("Outcome of the run: one of completed, step_limit, timeout, output_limit, invalid_request, or runtime_error. Always check this field; a non-completed status is reported here rather than as a protocol error.")]
    string Status,
    [property: JsonPropertyName("outputText")]
    [property: Description("Program output bytes decoded as UTF-8. Invalid UTF-8 sequences are replaced with U+FFFD; use outputBase64 for the exact bytes.")]
    string OutputText,
    [property: JsonPropertyName("outputBase64")]
    [property: Description("Exact program output bytes, base64-encoded.")]
    string OutputBase64,
    [property: JsonPropertyName("steps")]
    [property: Description("Number of Brainfuck instructions actually executed.")]
    long Steps,
    [property: JsonPropertyName("truncated")]
    [property: Description("Whether output was cut off by the maxOutputBytes limit.")]
    bool Truncated,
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
/// <param name="OutputText">Output from the start up to the stop point, decoded as UTF-8.</param>
/// <param name="OutputBase64">Output bytes from the start up to the stop point, base64-encoded.</param>
/// <param name="Steps">Number of instructions actually executed.</param>
/// <param name="RequestedSteps">Requested total step count, after server-side clamping.</param>
/// <param name="Truncated">Whether output was cut off by the output limit.</param>
/// <param name="InputConsumed">Input bytes consumed so far.</param>
/// <param name="WaitingForInput">Awaited input when status is <c>waiting_input</c>, otherwise <see langword="null"/>.</param>
/// <param name="State">Machine state at the stop point, or <see langword="null"/> for <c>invalid_request</c>.</param>
/// <param name="Error">Error or limit detail, or <see langword="null"/> on success.</param>
public sealed record BrainfuckStepResult(
    [property: JsonPropertyName("status")]
    [property: Description("Outcome of the step execution: paused (requested step count reached), waiting_input (input exhausted before the requested step count; append input and call again, or pass inputClosed), completed (program finished), timeout, output_limit, invalid_request, or runtime_error. Always check this field; a non-completed status is reported here rather than as a protocol error.")]
    string Status,
    [property: JsonPropertyName("outputText")]
    [property: Description("Program output bytes from the start up to the stop point, decoded as UTF-8. Invalid UTF-8 sequences are replaced with U+FFFD; use outputBase64 for the exact bytes.")]
    string OutputText,
    [property: JsonPropertyName("outputBase64")]
    [property: Description("Exact program output bytes from the start up to the stop point, base64-encoded.")]
    string OutputBase64,
    [property: JsonPropertyName("steps")]
    [property: Description("Number of Brainfuck instructions actually executed.")]
    long Steps,
    [property: JsonPropertyName("requestedSteps")]
    [property: Description("Requested total step count after server-side clamping (default 1000, capped at 100000000), also reported for invalid_request.")]
    long RequestedSteps,
    [property: JsonPropertyName("truncated")]
    [property: Description("Whether output was cut off by the maxOutputBytes limit.")]
    bool Truncated,
    [property: JsonPropertyName("inputConsumed")]
    [property: Description("Number of input bytes consumed up to the stop point.")]
    long InputConsumed,
    [property: JsonPropertyName("waitingForInput")]
    [property: Description("What input is awaited when status is waiting_input; otherwise null.")]
    BrainfuckStepWaitingForInput? WaitingForInput,
    [property: JsonPropertyName("state")]
    [property: Description("Machine state at the stop point (tape window, pointer, next and last instruction). Null when status is invalid_request.")]
    BrainfuckStepState? State,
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
    /// <summary>Radius of the tape window reported by <c>brainfuck_step</c>.</summary>
    public const int TapeWindowRadius = 32;

    /// <summary>
    /// Runs a Brainfuck program once (one-shot, no session) and returns its output.
    /// </summary>
    /// <param name="source">Brainfuck source code using the default syntax (&gt; &lt; + - . , [ ]).</param>
    /// <param name="input">Optional input text, encoded as UTF-8 and fed byte by byte to ',' instructions; reads past the end yield NUL.</param>
    /// <param name="maxSteps">Maximum executed instructions (default 10000000, capped at 100000000).</param>
    /// <param name="timeoutMs">Execution timeout in milliseconds (default 5000, capped at 30000).</param>
    /// <param name="maxOutputBytes">Maximum output bytes returned (default 65536, capped at 1048576).</param>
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
    [Description("Run a Brainfuck program once with the default syntax and return its output. " +
        "Input text is encoded as UTF-8 and fed byte by byte; output bytes are returned both " +
        "decoded as UTF-8 (outputText) and base64-encoded (outputBase64). " +
        "Execution is bounded by maxSteps, timeoutMs, and maxOutputBytes (server-side caps apply). " +
        "Input is supplied up front; there is no interactive I/O or session state. " +
        "Check the status field of the result for the outcome.")]
    public static async Task<BrainfuckRunResult> RunAsync(
        [Description("Brainfuck source code using the default syntax (> < + - . , [ ]).")] string source,
        [Description("Optional input text, encoded as UTF-8 (at most 65536 bytes) and fed byte by byte to ',' instructions. Reads past the end yield NUL.")] string? input = null,
        [Description("Maximum executed instructions. Default 10000000, capped at 100000000.")] long? maxSteps = null,
        [Description("Execution timeout in milliseconds. Default 5000, capped at 30000.")] int? timeoutMs = null,
        [Description("Maximum output bytes returned. Default 65536, capped at 1048576.")] int? maxOutputBytes = null,
        CancellationToken cancellationToken = default)
    {
        if (!TryValidateSourceAndInput(source, input, out var inputBytes, out var validationError))
            return Invalid(validationError);
        if (maxSteps is <= 0 || timeoutMs is <= 0 || maxOutputBytes is <= 0)
            return Invalid("maxSteps, timeoutMs, and maxOutputBytes must be positive when specified.");

        var effectiveMaxSteps = Math.Min(maxSteps ?? DefaultMaxSteps, MaxStepsCap);
        var effectiveTimeoutMs = Math.Min(timeoutMs ?? DefaultTimeoutMs, TimeoutMsCap);
        var effectiveMaxOutputBytes = Math.Min(maxOutputBytes ?? DefaultMaxOutputBytes, MaxOutputBytesCap);

        // The processor loop never yields for non-I/O instructions, so run it on a
        // worker thread to keep the MCP transport responsive to cancellation.
        return await Task.Run(
            () => RunCore(source, inputBytes, effectiveMaxSteps, effectiveTimeoutMs, effectiveMaxOutputBytes, cancellationToken),
            CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>
    /// Executes a Brainfuck program from the start up to a total step
    /// count (stateless re-execution) and returns the machine state at
    /// that point.
    /// </summary>
    /// <param name="source">Brainfuck source code using the default syntax (&gt; &lt; + - . , [ ]).</param>
    /// <param name="input">Optional input text in full, encoded as UTF-8 and fed byte by byte to ',' instructions.</param>
    /// <param name="steps">Total step count to reach (default 1000, capped at 100000000; 0 observes the initial state).</param>
    /// <param name="inputClosed">Whether the input is complete; when true, reads past the end yield NUL instead of waiting.</param>
    /// <param name="timeoutMs">Execution timeout in milliseconds (default 5000, capped at 30000).</param>
    /// <param name="maxOutputBytes">Maximum output bytes returned (default 65536, capped at 1048576).</param>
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
    [Description("Execute a Brainfuck program from the start up to a total step count and return the machine state " +
        "(tape window, pointer, next and last instruction) at that point, for debugging. " +
        "The server is stateless: every call re-executes from the beginning, so increase steps to advance, " +
        "decrease it to go back, and pass the full input text each time. " +
        "If the program needs more input than supplied, status is waiting_input unless inputClosed is true, " +
        "in which case reads past the end yield NUL as in brainfuck_run. " +
        "Output is the full output from the start up to the stop point. " +
        "Execution is bounded by steps, timeoutMs, and maxOutputBytes (server-side caps apply). " +
        "Check the status field of the result for the outcome.")]
    public static async Task<BrainfuckStepResult> StepAsync(
        [Description("Brainfuck source code using the default syntax (> < + - . , [ ]).")] string source,
        [Description("Optional input text in full, encoded as UTF-8 (at most 65536 bytes) and fed byte by byte to ',' instructions. Pass the whole input on every call; inputConsumed in the result reports how much was read.")] string? input = null,
        [Description("Total step count to reach from the start. Default 1000, capped at 100000000. Zero observes the initial state. Comment (non-command) characters count as steps, as in brainfuck_run.")] long? steps = null,
        [Description("Declare the input complete. When true, reads past the end yield NUL; when false or omitted, exhausting the input stops with status waiting_input.")] bool? inputClosed = null,
        [Description("Execution timeout in milliseconds. Default 5000, capped at 30000.")] int? timeoutMs = null,
        [Description("Maximum output bytes returned. Default 65536, capped at 1048576.")] int? maxOutputBytes = null,
        CancellationToken cancellationToken = default)
    {
        var requestedSteps = Math.Clamp(steps ?? DefaultSteps, 0, MaxStepsCap);
        if (!TryValidateSourceAndInput(source, input, out var inputBytes, out var validationError))
            return InvalidStep(validationError, requestedSteps);
        if (steps is < 0 || timeoutMs is <= 0 || maxOutputBytes is <= 0)
            return InvalidStep("steps must not be negative, and timeoutMs and maxOutputBytes must be positive when specified.", requestedSteps);

        var effectiveTimeoutMs = Math.Min(timeoutMs ?? DefaultTimeoutMs, TimeoutMsCap);
        var effectiveMaxOutputBytes = Math.Min(maxOutputBytes ?? DefaultMaxOutputBytes, MaxOutputBytesCap);

        // As in RunAsync, keep the transport responsive to cancellation.
        return await Task.Run(
            () => StepCore(source, inputBytes, requestedSteps, inputClosed ?? false, effectiveTimeoutMs, effectiveMaxOutputBytes, cancellationToken),
            CancellationToken.None).ConfigureAwait(false);
    }

    static BrainfuckRunResult Invalid(string error)
        => new("invalid_request", string.Empty, string.Empty, 0, false, error);

    static BrainfuckStepResult InvalidStep(string error, long requestedSteps)
        => new("invalid_request", string.Empty, string.Empty, 0, requestedSteps, false, 0, null, null, error);

    static bool TryValidateSourceAndInput(
        string source,
        string? input,
        out byte[] inputBytes,
        out string validationError)
    {
        inputBytes = [];
        validationError = string.Empty;
        if (source is null || source.Length > MaxSourceLength)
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
    internal static async Task<BrainfuckRunResult> RunCore(
        string source,
        byte[] inputBytes,
        long maxSteps,
        int timeoutMs,
        int maxOutputBytes,
        CancellationToken cancellationToken)
    {
        var output = new List<byte>();
        long steps = 0;
        var truncated = false;
        string status;
        string? error = null;

        using var timeoutSource = new CancellationTokenSource(timeoutMs);
        using var linkedSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutSource.Token);
        var token = linkedSource.Token;

        try
        {
            var sequences = new BrainfuckSequenceEnumerable(source)
                .Select(static v => v.Sequence)
                .ToArray()
                .AsMemory();
            var context = new Processor.BrainfuckContext(sequences, Stack: [0], SequencesIndex: 0, StackIndex: 0);
            var inputIndex = 0;

            while (Processor.SequenceCommands.BrainfuckSequenceCommand.TryGetCommand(context, out var command))
            {
                if (steps >= maxSteps)
                {
                    status = "step_limit";
                    error = $"Step limit of {maxSteps} reached.";
                    return Result(status, output, steps, truncated, error);
                }
                if (command.IsIoCommand)
                {
                    var ioEvent = await command.GetIoEventAsync(token).ConfigureAwait(false);
                    if (ioEvent is Esolang.Processor.IOEvent.InputCharEvent inputCharEvent)
                    {
                        inputCharEvent.Write(inputIndex < inputBytes.Length ? (char)inputBytes[inputIndex++] : '\0');
                    }
                    else if (ioEvent is Esolang.Processor.IOEvent.OutputCharEvent outputCharEvent)
                    {
                        if (output.Count >= maxOutputBytes)
                        {
                            truncated = true;
                            return Result("output_limit", output, steps, truncated,
                                $"Output limit of {maxOutputBytes} bytes reached.");
                        }
                        output.Add((byte)outputCharEvent.Output);
                    }
                    context = ioEvent is null
                        ? await command.ExecuteAsync(token).ConfigureAwait(false)
                        : await command.ExecuteAsync(ioEvent, token).ConfigureAwait(false);
                }
                else
                {
                    context = await command.ExecuteAsync(token).ConfigureAwait(false);
                }
                steps++;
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

        return Result(status, output, steps, truncated, error);

        static BrainfuckRunResult Result(string status, List<byte> output, long steps, bool truncated, string? error)
        {
            var bytes = output.ToArray();
            return new(
                status,
                Encoding.UTF8.GetString(bytes),
                Convert.ToBase64String(bytes),
                steps,
                truncated,
                error);
        }
    }

    // Internal so tests can exercise the defensive runtime_error path,
    // as with RunCore.
    internal static async Task<BrainfuckStepResult> StepCore(
        string source,
        byte[] inputBytes,
        long requestedSteps,
        bool inputClosed,
        int timeoutMs,
        int maxOutputBytes,
        CancellationToken cancellationToken)
    {
        var output = new List<byte>();
        long steps = 0;
        var truncated = false;
        string status;
        string? error = null;
        var context = default(Processor.BrainfuckContext);
        string? lastCommand = null;
        var inputIndex = 0;

        using var timeoutSource = new CancellationTokenSource(timeoutMs);
        using var linkedSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutSource.Token);
        var token = linkedSource.Token;

        try
        {
            var sequences = new BrainfuckSequenceEnumerable(source)
                .Select(static v => v.Sequence)
                .ToArray()
                .AsMemory();
            context = new Processor.BrainfuckContext(sequences, Stack: [0], SequencesIndex: 0, StackIndex: 0);

            while (Processor.SequenceCommands.BrainfuckSequenceCommand.TryGetCommand(context, out var command))
            {
                if (steps >= requestedSteps)
                {
                    return Result("paused", output, steps, requestedSteps, truncated,
                        inputIndex, null, CaptureState(context, lastCommand), null);
                }
                if (command.RequiredInput && inputIndex >= inputBytes.Length && !inputClosed)
                {
                    // Stop before executing the input instruction so the
                    // caller can append input and re-execute; never fall
                    // through to the EOF (NUL) behavior undeclared.
                    return Result("waiting_input", output, steps, requestedSteps, truncated,
                        inputIndex, new BrainfuckStepWaitingForInput("char"),
                        CaptureState(context, lastCommand), null);
                }
                var commandName = CommandName(context.Sequences.Span[context.SequencesIndex]);
                if (command.IsIoCommand)
                {
                    var ioEvent = await command.GetIoEventAsync(token).ConfigureAwait(false);
                    if (ioEvent is Esolang.Processor.IOEvent.InputCharEvent inputCharEvent)
                    {
                        inputCharEvent.Write(inputIndex < inputBytes.Length ? (char)inputBytes[inputIndex++] : '\0');
                    }
                    else if (ioEvent is Esolang.Processor.IOEvent.OutputCharEvent outputCharEvent)
                    {
                        if (output.Count >= maxOutputBytes)
                        {
                            truncated = true;
                            return Result("output_limit", output, steps, requestedSteps, truncated,
                                inputIndex, null, CaptureState(context, lastCommand),
                                $"Output limit of {maxOutputBytes} bytes reached.");
                        }
                        output.Add((byte)outputCharEvent.Output);
                    }
                    context = ioEvent is null
                        ? await command.ExecuteAsync(token).ConfigureAwait(false)
                        : await command.ExecuteAsync(ioEvent, token).ConfigureAwait(false);
                }
                else
                {
                    context = await command.ExecuteAsync(token).ConfigureAwait(false);
                }
                lastCommand = commandName;
                steps++;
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

        return Result(status, output, steps, requestedSteps, truncated,
            inputIndex, null, CaptureState(context, lastCommand), error);

        static BrainfuckStepResult Result(
            string status,
            List<byte> output,
            long steps,
            long requestedSteps,
            bool truncated,
            long inputConsumed,
            BrainfuckStepWaitingForInput? waitingForInput,
            BrainfuckStepState? state,
            string? error)
        {
            var bytes = output.ToArray();
            return new(
                status,
                Encoding.UTF8.GetString(bytes),
                Convert.ToBase64String(bytes),
                steps,
                requestedSteps,
                truncated,
                inputConsumed,
                waitingForInput,
                state,
                error);
        }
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
                "Use brainfuck_run to execute Brainfuck programs (default syntax) and verify their output. " +
                "Use brainfuck_step to re-execute up to a total step count and inspect the machine state " +
                "(tape, pointer, next instruction) when debugging. " +
                "Execution is one-shot and stateless, bounded by step, time, and output limits.",
            ToolCollection =
            [
                // Explicit registration only; no assembly scanning (Native AOT).
                McpServerTool.Create(
                    (Func<string, string?, long?, int?, int?, CancellationToken, Task<BrainfuckRunResult>>)BrainfuckMcpTools.RunAsync,
                    new McpServerToolCreateOptions { SerializerOptions = serializerOptions }),
                McpServerTool.Create(
                    (Func<string, string?, long?, bool?, int?, int?, CancellationToken, Task<BrainfuckStepResult>>)BrainfuckMcpTools.StepAsync,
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
