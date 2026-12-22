// The legacy BrainfuckOptions form is the step engine's syntax
// representation: state tokens store it verbatim, including
// disabled/duplicate command tokens that BrainfuckAlphabet
// cannot express (the CLI accepts every stored syntax).
#pragma warning disable CS0618
using Esolang.Brainfuck.Processor;
using System.Text;

namespace Esolang.Brainfuck.Interpreter.Step;

// Shared execution core behind the MCP brainfuck_run / brainfuck_step
// tools and the CLI root (--state / --max-steps) and step
// subcommand. Keeping one core is what guarantees the two hosts
// agree on step counting (one step is one executed instruction,
// comments included), input handling (waiting_input versus EOF as
// NUL), output accounting, the reported machine state, and the
// state tokens they issue and resume. Host policy stays with the
// hosts: the MCP server passes its caps (step/time/output limits,
// alphabet-only syntax policy, source length cap) as arguments,
// while the CLI passes no caps unless the user asked for them and
// accepts every stored syntax, including a legacy syntax with a
// disabled or duplicate command token.

/// <summary>
/// Stateless bounded execution of Brainfuck programs: run to
/// completion or a limit, execute up to a total step count, or resume
/// incrementally from a state token. Every call is self-contained;
/// continuation state travels in the opaque state token carried by
/// continuable results.
/// </summary>
public static class BrainfuckStepEngine
{
    /// <summary>Radius of the tape window reported in step results.</summary>
    public const int TapeWindowRadius = 32;

    /// <summary>
    /// Builds an <c>invalid_request</c> run result.
    /// </summary>
    /// <param name="error">Why the request was rejected.</param>
    /// <returns>The invalid-request result.</returns>
    public static BrainfuckRunResult InvalidRun(string error)
        => new("invalid_request", string.Empty, string.Empty, 0, false, 0, false, null, null, error);

    /// <summary>
    /// Builds an <c>invalid_request</c> step result.
    /// </summary>
    /// <param name="error">Why the request was rejected.</param>
    /// <param name="requestedSteps">Requested step count to report.</param>
    /// <returns>The invalid-request result.</returns>
    public static BrainfuckStepResult InvalidStep(string error, long requestedSteps)
        => new("invalid_request", string.Empty, string.Empty, 0, requestedSteps, false, 0, false, null, null, null, null, error);

    /// <summary>
    /// Builds an <c>invalid_request</c> state-inspection result.
    /// </summary>
    /// <param name="error">Why the request was rejected.</param>
    /// <returns>The invalid-request result.</returns>
    public static BrainfuckStateResult InvalidState(string error)
        => new("invalid_request", null, error);

    /// <summary>
    /// Inspects a state token read-only as the state JSON envelope,
    /// without resuming it. A hash-only token does not require the
    /// source (the envelope reports the stored hash instead; a
    /// supplied source is still checked against the token), a
    /// completed state is accepted, and any stored syntax is
    /// reported as stored, including a legacy syntax.
    /// </summary>
    /// <param name="state">State token to inspect.</param>
    /// <param name="source">Caller-supplied source, when available; checked against the token.</param>
    /// <param name="maxSourceLength">Maximum accepted source length in characters, checked before the source is re-parsed.</param>
    /// <param name="maxTapeLength">Maximum stored trimmed tape length in cells; a longer tape is rejected before the envelope's tape array is built.</param>
    /// <param name="cancellationToken">Host cancellation token; cancellation propagates as <see cref="OperationCanceledException"/>.</param>
    /// <returns>The structured inspection result.</returns>
    public static BrainfuckStateResult InspectState(
        string state,
        string? source,
        int maxSourceLength,
        int maxTapeLength,
        CancellationToken cancellationToken = default)
        => BrainfuckStateToken.TryInspect(
                state, source, maxSourceLength, maxTapeLength,
                cancellationToken, out var envelope, out var error)
            ? new BrainfuckStateResult("completed", envelope, null)
            : InvalidState(error);

    /// <summary>
    /// Runs a program from the start to completion or to a limit.
    /// Reads past the end of <paramref name="inputBytes"/> yield NUL.
    /// </summary>
    /// <param name="source">Brainfuck source code.</param>
    /// <param name="options">Effective syntax options the source is parsed with; stored in an issued state token when not the default syntax.</param>
    /// <param name="inputBytes">Input bytes fed to input instructions.</param>
    /// <param name="inputClosed">Whether the input is complete; stored in an issued state token so a resume cannot append input. Reads past the end yield NUL either way in a run.</param>
    /// <param name="maxSteps">Maximum instructions executed by this call, or <see langword="null"/> for no step limit.</param>
    /// <param name="timeoutMs">Execution timeout in milliseconds, or <see langword="null"/> for no timeout.</param>
    /// <param name="maxOutputBytes">Maximum output bytes returned by this call, or <see langword="null"/> for no output limit.</param>
    /// <param name="includeStateSource">Whether an issued state token embeds the source; when <see langword="false"/> it carries only a source hash.</param>
    /// <param name="cancellationToken">Host cancellation token; cancellation propagates as <see cref="OperationCanceledException"/>.</param>
    /// <returns>The structured run result.</returns>
    public static Task<BrainfuckRunResult> RunAsync(
        string source,
        BrainfuckOptions options,
        byte[] inputBytes,
        bool inputClosed,
        long? maxSteps,
        int? timeoutMs,
        long? maxOutputBytes,
        bool includeStateSource,
        CancellationToken cancellationToken)
        => ExecuteRunCore(
            source, options, initialContext: null, initialSteps: 0, initialInputConsumed: 0,
            lastCommandCode: -1, inputClosed,
            inputBytes, maxSteps, timeoutMs, maxOutputBytes,
            includeStateSource, cancellationToken);

    /// <summary>
    /// Resumes from a state token and runs from there to completion or
    /// to a limit. Output is only this call's increment; steps and
    /// input consumption are cumulative.
    /// </summary>
    /// <param name="state">State token from an earlier continuable result.</param>
    /// <param name="source">Caller-supplied source; optional when the token embeds it, required and hash-checked for hash-only tokens.</param>
    /// <param name="expectedOptions">Syntax options the caller explicitly requested, or <see langword="null"/> to accept the syntax stored in the token. A mismatch is <c>invalid_request</c>.</param>
    /// <param name="inputBytes">Input starting at the previous result's input-consumed offset: the unconsumed remainder plus any appended input.</param>
    /// <param name="inputClosed">Whether the input is now complete; a token issued with the input closed stays closed.</param>
    /// <param name="maxSteps">Maximum instructions executed by this call, or <see langword="null"/> for no step limit.</param>
    /// <param name="timeoutMs">Execution timeout in milliseconds, or <see langword="null"/> for no timeout.</param>
    /// <param name="maxOutputBytes">Maximum output bytes returned by this call, or <see langword="null"/> for no output limit.</param>
    /// <param name="includeStateSource">Whether an issued state token embeds the source.</param>
    /// <param name="syntaxPolicy">Which stored syntaxes may resume (the CLI accepts every syntax; the MCP tools accept an alphabet but reject a legacy syntax).</param>
    /// <param name="maxSourceLength">Maximum accepted source length in characters, checked before the source is re-parsed.</param>
    /// <param name="cancellationToken">Host cancellation token.</param>
    /// <returns>The structured run result.</returns>
    public static async Task<BrainfuckRunResult> ResumeRunAsync(
        string state,
        string? source,
        BrainfuckOptions? expectedOptions,
        byte[] inputBytes,
        bool inputClosed,
        long? maxSteps,
        int? timeoutMs,
        long? maxOutputBytes,
        bool includeStateSource,
        BrainfuckStateTokenSyntaxPolicy syntaxPolicy,
        int maxSourceLength,
        CancellationToken cancellationToken)
    {
        // The syntax and embedded-source length checks run during
        // decoding, before the source is re-parsed, so a token this
        // host would reject is never resumed and re-issued under a
        // different syntax.
        if (!BrainfuckStateToken.TryDecode(
                state, source, syntaxPolicy,
                maxSourceLength, cancellationToken,
                out var snapshot, out var error))
            return InvalidRun(error);
        var resumed = snapshot!;
        if (expectedOptions is { } expected && !SyntaxEquals(expected, resumed.Options))
            return InvalidRun(
                "the specified syntax options do not match the syntax stored in the state token.");
        if (resumed.InputClosed && inputBytes.Length > 0)
            return InvalidRun(
                "input cannot be appended because the state token was issued with inputClosed.");
        return await ExecuteRunCore(
            resumed.Source, resumed.Options, resumed.Context, resumed.Steps, resumed.InputConsumed,
            resumed.LastCommandCode, resumed.InputClosed || inputClosed,
            inputBytes, maxSteps, timeoutMs, maxOutputBytes,
            includeStateSource, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Executes a program from the start up to a total step count and
    /// reports the machine state at the stop point. Exhausting the
    /// input stops before the input instruction with
    /// <c>waiting_input</c> unless <paramref name="inputClosed"/> is
    /// declared, in which case reads past the end yield NUL.
    /// </summary>
    /// <param name="source">Brainfuck source code.</param>
    /// <param name="options">Effective syntax options the source is parsed with; stored in an issued state token when not the default syntax.</param>
    /// <param name="inputBytes">The full input bytes.</param>
    /// <param name="requestedSteps">Total step count to reach; <c>0</c> observes the initial state.</param>
    /// <param name="inputClosed">Whether the input is complete.</param>
    /// <param name="timeoutMs">Execution timeout in milliseconds, or <see langword="null"/> for no timeout.</param>
    /// <param name="maxOutputBytes">Maximum output bytes returned by this call, or <see langword="null"/> for no output limit.</param>
    /// <param name="includeStateSource">Whether an issued state token embeds the source.</param>
    /// <param name="cancellationToken">Host cancellation token.</param>
    /// <returns>The structured step result.</returns>
    public static Task<BrainfuckStepResult> StepAsync(
        string source,
        BrainfuckOptions options,
        byte[] inputBytes,
        long requestedSteps,
        bool inputClosed,
        int? timeoutMs,
        long? maxOutputBytes,
        bool includeStateSource,
        CancellationToken cancellationToken)
        => ExecuteStepCore(
            source, options, initialContext: null, initialSteps: 0, initialInputConsumed: 0,
            lastCommandCode: -1, stepBudget: requestedSteps, requestedSteps,
            inputBytes, inputClosed, timeoutMs, maxOutputBytes,
            includeStateSource, cancellationToken);

    /// <summary>
    /// Resumes from a state token and advances incrementally,
    /// reporting the machine state at the stop point. Output is only
    /// this call's increment; steps and input consumption are
    /// cumulative, and the reported requested step count is the
    /// previous cumulative count plus <paramref name="advanceSteps"/>.
    /// </summary>
    /// <param name="state">State token from an earlier continuable result.</param>
    /// <param name="source">Caller-supplied source; optional when the token embeds it, required and hash-checked for hash-only tokens.</param>
    /// <param name="expectedOptions">Syntax options the caller explicitly requested, or <see langword="null"/> to accept the syntax stored in the token. A mismatch is <c>invalid_request</c>.</param>
    /// <param name="inputBytes">Input starting at the previous result's input-consumed offset: the unconsumed remainder plus any appended input.</param>
    /// <param name="advanceSteps">Incremental step count to advance; <c>0</c> observes the resumed state.</param>
    /// <param name="inputClosed">Whether the input is now complete; a token issued with the input closed stays closed.</param>
    /// <param name="timeoutMs">Execution timeout in milliseconds, or <see langword="null"/> for no timeout.</param>
    /// <param name="maxOutputBytes">Maximum output bytes returned by this call, or <see langword="null"/> for no output limit.</param>
    /// <param name="includeStateSource">Whether an issued state token embeds the source.</param>
    /// <param name="syntaxPolicy">Which stored syntaxes may resume.</param>
    /// <param name="maxSourceLength">Maximum accepted source length in characters, checked before the source is re-parsed.</param>
    /// <param name="cancellationToken">Host cancellation token.</param>
    /// <returns>The structured step result.</returns>
    public static async Task<BrainfuckStepResult> ResumeStepAsync(
        string state,
        string? source,
        BrainfuckOptions? expectedOptions,
        byte[] inputBytes,
        long advanceSteps,
        bool inputClosed,
        int? timeoutMs,
        long? maxOutputBytes,
        bool includeStateSource,
        BrainfuckStateTokenSyntaxPolicy syntaxPolicy,
        int maxSourceLength,
        CancellationToken cancellationToken)
    {
        // As in ResumeRunAsync, the syntax and source-length checks
        // run during decoding, before re-parsing.
        if (!BrainfuckStateToken.TryDecode(
                state, source, syntaxPolicy,
                maxSourceLength, cancellationToken,
                out var snapshot, out var error))
            return InvalidStep(error, advanceSteps);
        var resumed = snapshot!;
        // Saturate instead of overflowing: the CLI has no advance
        // cap, so advanceSteps can be long.MaxValue.
        var requestedSteps = advanceSteps > long.MaxValue - resumed.Steps
            ? long.MaxValue
            : resumed.Steps + advanceSteps;
        if (expectedOptions is { } expected && !SyntaxEquals(expected, resumed.Options))
            return InvalidStep(
                "the specified syntax options do not match the syntax stored in the state token.",
                requestedSteps);
        // inputClosed is part of the token state: once the input was
        // declared complete (and EOF may already have been delivered),
        // a resume cannot reopen it or append more input.
        if (resumed.InputClosed && inputBytes.Length > 0)
            return InvalidStep(
                "input cannot be appended because the state token was issued with inputClosed.",
                requestedSteps);
        return await ExecuteStepCore(
            resumed.Source, resumed.Options, resumed.Context, resumed.Steps, resumed.InputConsumed,
            resumed.LastCommandCode, stepBudget: advanceSteps,
            requestedSteps,
            inputBytes, resumed.InputClosed || inputClosed, timeoutMs, maxOutputBytes,
            includeStateSource, cancellationToken).ConfigureAwait(false);
    }

    // Syntax comparison for the expected-options check. Null and
    // empty both disable a command in the parser and are stored as
    // empty in tokens, so they compare equal here.
    static bool SyntaxEquals(BrainfuckOptions left, BrainfuckOptions right)
        => Normalize(left) == Normalize(right);

    static BrainfuckOptions Normalize(BrainfuckOptions options) => new(
        options.IncrementPointer ?? string.Empty,
        options.DecrementPointer ?? string.Empty,
        options.IncrementCurrent ?? string.Empty,
        options.DecrementCurrent ?? string.Empty,
        options.Output ?? string.Empty,
        options.Input ?? string.Empty,
        options.Begin ?? string.Empty,
        options.End ?? string.Empty);

    static async Task<BrainfuckRunResult> ExecuteRunCore(
        string source,
        BrainfuckOptions options,
        BrainfuckContext? initialContext,
        long initialSteps,
        long initialInputConsumed,
        int lastCommandCode,
        bool inputClosed,
        byte[] inputBytes,
        long? maxSteps,
        int? timeoutMs,
        long? maxOutputBytes,
        bool includeStateSource,
        CancellationToken cancellationToken)
    {
        var output = new List<byte>();
        long executedSteps = 0;
        var truncated = false;
        string status;
        string? error = null;
        // The mutable machine drives the run; a BrainfuckContext is
        // materialized only at the stop point in Result (state
        // reporting / state token), never per instruction. It stays
        // null when parsing the initial program faults, which Result
        // reports as the default context exactly as before.
        BrainfuckMachine? machine = null;
        var inputIndex = 0;
        var eofDelivered = false;

        // The timeout is armed only after the source is parsed
        // (below), so it bounds execution, not parsing: a timeout
        // that fires during parsing would otherwise report a
        // default machine state and issue a token for a program
        // that never started. Host cancellation still applies to
        // parsing through the linked token.
        using var timeoutSource = new CancellationTokenSource();
        using var linkedSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutSource.Token);
        var token = linkedSource.Token;

        try
        {
            machine = new BrainfuckMachine(initialContext ?? new BrainfuckContext(
                new BrainfuckSequenceEnumerable(source, options, token)
                    .Select(static v => v.Sequence)
                    .ToArray()
                    .AsMemory(),
                Stack: [0], SequencesIndex: 0, StackIndex: 0));
            if (timeoutMs is { } timeout)
                timeoutSource.CancelAfter(timeout);
            while (machine.HasNext)
            {
                if (maxSteps is { } stepLimit && executedSteps >= stepLimit)
                {
                    status = "step_limit";
                    error = $"Step limit of {stepLimit} reached.";
                    return Result(status, error);
                }
                var sequence = machine.CurrentSequence;
                if (sequence is BrainfuckSequence.Input)
                {
                    // Account for input only after the instruction has
                    // executed, as in ExecuteStepCore, so a token
                    // issued after a timeout neither skips nor
                    // duplicates a byte on resume.
                    var consumedInput = inputIndex < inputBytes.Length;
                    var pendingEof = !consumedInput;
                    token.ThrowIfCancellationRequested();
                    machine.SetCurrentCellAndAdvance(consumedInput ? inputBytes[inputIndex] : (byte)0);
                    if (consumedInput)
                        inputIndex++;
                    if (pendingEof)
                        eofDelivered = true;
                }
                else if (sequence is BrainfuckSequence.Output)
                {
                    // Reading the cell before the limit check matches
                    // the previous event-based loop, where producing
                    // the output event read the cell first.
                    var outputByte = machine.CurrentCell;
                    if (maxOutputBytes is { } outputLimit && output.Count >= outputLimit)
                    {
                        truncated = true;
                        return Result(
                            "output_limit",
                            $"Output limit of {outputLimit} bytes reached.");
                    }
                    machine.Advance();
                    output.Add(outputByte);
                }
                else
                {
                    machine.ExecuteSimple(token);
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
            var context = machine?.ToContext() ?? default;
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
                resultStatus, source, options, context, cumulativeSteps,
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

    static async Task<BrainfuckStepResult> ExecuteStepCore(
        string source,
        BrainfuckOptions options,
        BrainfuckContext? initialContext,
        long initialSteps,
        long initialInputConsumed,
        int lastCommandCode,
        long stepBudget,
        long requestedSteps,
        byte[] inputBytes,
        bool inputClosed,
        int? timeoutMs,
        long? maxOutputBytes,
        bool includeStateSource,
        CancellationToken cancellationToken)
    {
        var output = new List<byte>();
        long executedSteps = 0;
        var truncated = false;
        string status;
        string? error = null;
        // As in ExecuteRunCore: mutable machine during the run,
        // immutable context only at the stop point in Result.
        BrainfuckMachine? machine = null;
        var inputIndex = 0;

        // The timeout is armed only after the source is parsed
        // (below), so it bounds execution, not parsing: a timeout
        // that fires during parsing would otherwise report a
        // default machine state and issue a token for a program
        // that never started. Host cancellation still applies to
        // parsing through the linked token.
        using var timeoutSource = new CancellationTokenSource();
        using var linkedSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutSource.Token);
        var token = linkedSource.Token;

        try
        {
            // A null initial context means re-execution from the start:
            // parse the source here so a fault still reports
            // runtime_error with an empty state.
            machine = new BrainfuckMachine(initialContext ?? new BrainfuckContext(
                new BrainfuckSequenceEnumerable(source, options, token)
                    .Select(static v => v.Sequence)
                    .ToArray()
                    .AsMemory(),
                Stack: [0], SequencesIndex: 0, StackIndex: 0));
            if (timeoutMs is { } timeout)
                timeoutSource.CancelAfter(timeout);
            while (machine.HasNext)
            {
                if (executedSteps >= stepBudget)
                {
                    return Result("paused", null, null);
                }
                var sequence = machine.CurrentSequence;
                if (sequence is BrainfuckSequence.Input && inputIndex >= inputBytes.Length && !inputClosed)
                {
                    // Stop before executing the input instruction so the
                    // caller can append input and continue; never fall
                    // through to the EOF (NUL) behavior undeclared.
                    return Result("waiting_input", new BrainfuckStepWaitingForInput("char"), null);
                }
                if (sequence is BrainfuckSequence.Input)
                {
                    // Account for input only after the instruction has
                    // executed: if the timeout fires while completing
                    // it, the returned state token still points at
                    // this instruction, so counting the input as
                    // consumed here would skip a byte on resume.
                    var consumedInput = inputIndex < inputBytes.Length;
                    token.ThrowIfCancellationRequested();
                    machine.SetCurrentCellAndAdvance(consumedInput ? inputBytes[inputIndex] : (byte)0);
                    if (consumedInput)
                        inputIndex++;
                }
                else if (sequence is BrainfuckSequence.Output)
                {
                    // As in ExecuteRunCore, the cell is read before
                    // the output-limit check, and the output byte is
                    // accounted only after the instruction advances,
                    // so a token issued at the limit neither skips
                    // nor duplicates a byte on resume.
                    var outputByte = machine.CurrentCell;
                    if (maxOutputBytes is { } outputLimit && output.Count >= outputLimit)
                    {
                        truncated = true;
                        return Result("output_limit", null,
                            $"Output limit of {outputLimit} bytes reached.");
                    }
                    machine.Advance();
                    output.Add(outputByte);
                }
                else
                {
                    machine.ExecuteSimple(token);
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
            var context = machine?.ToContext() ?? default;
            var bytes = output.ToArray();
            var cumulativeSteps = initialSteps + executedSteps;
            var cumulativeInputConsumed = initialInputConsumed + inputIndex;
            var (stateToken, stateTokenUnavailableReason) = IssueStateToken(
                resultStatus, source, options, context, cumulativeSteps,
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

    /// <summary>
    /// Issues a state token for a continuable stop point, or explains
    /// why none was issued. Completed executions need no token;
    /// runtime errors and states too large to serialize report a
    /// reason instead.
    /// </summary>
    /// <param name="status">Stop-point status.</param>
    /// <param name="source">Program source.</param>
    /// <param name="options">Effective syntax options the source was parsed with.</param>
    /// <param name="context">Machine state at the stop point.</param>
    /// <param name="steps">Cumulative executed instruction count.</param>
    /// <param name="inputConsumed">Cumulative input bytes consumed.</param>
    /// <param name="lastCommandCode">Last executed instruction (-1 = none).</param>
    /// <param name="inputClosed">Whether the input is closed at the stop point.</param>
    /// <param name="includeSource">Embed the source in the token; when <see langword="false"/>, only a source hash is stored.</param>
    /// <returns>The token or the reason none was issued.</returns>
    public static (string? Token, string? UnavailableReason) IssueStateToken(
        string status,
        string source,
        BrainfuckOptions options,
        BrainfuckContext context,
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
            source, options, context, steps, inputConsumed, lastCommandCode,
            inputClosed, includeSource, out var token, out var unavailableReason);
        return (token, unavailableReason);
    }

    /// <summary>
    /// Captures the reportable machine state (tape window of radius
    /// <see cref="TapeWindowRadius"/> around the pointer) from a
    /// context. Commands are reported as standard instruction
    /// characters (<c>&gt; &lt; + - . , [ ]</c> or <c>comment</c>)
    /// even for custom-syntax programs, matching the MCP shape.
    /// </summary>
    /// <param name="context">Machine state to capture.</param>
    /// <param name="lastCommand">Most recently executed instruction, or <see langword="null"/> before the first step.</param>
    /// <returns>The captured state.</returns>
    public static BrainfuckStepState CaptureState(BrainfuckContext context, string? lastCommand)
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
