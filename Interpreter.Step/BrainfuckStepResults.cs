using Esolang.Brainfuck.Processor;
using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Esolang.Brainfuck.Interpreter.Step;

// Result records shared by the MCP server (dotnet-brainfuck-mcp) and
// the CLI (dotnet-brainfuck) so that the MCP *_run/*_step tools and
// the CLI step/root --json output have identical field names, status
// vocabulary, and state shape, and a stateToken issued by one host
// resumes in the other (a legacy-syntax token, with a disabled or
// duplicate command token, is the one exception: only the CLI
// resumes those among the tools, because the MCP tools speak alphabets
// only). This project is an internal implementation
// detail of the two tools: it is not packed as its own NuGet
// package, it is bundled into both tool packages.

/// <summary>
/// Structured result of a bounded Brainfuck run, shared by the
/// MCP <c>brainfuck_run</c> tool and the CLI root execution
/// (<c>--state</c> / <c>--max-steps</c> / <c>--json</c>).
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
    [property: Description("Opaque state token capturing the exact machine state at the stop point. Pass it back as the state argument of brainfuck_run or brainfuck_step (or the CLI --state option) to resume without re-executing from the start. Issued for step_limit, timeout, and output_limit; null when status is completed, invalid_request, or runtime_error, and when the state cannot be serialized (see stateTokenUnavailableReason).")]
    string? StateToken,
    [property: JsonPropertyName("stateTokenUnavailableReason")]
    [property: Description("Why no stateToken was issued for a state that did not complete (for example the state is too large to serialize, or a runtime error occurred). Null when a token was issued, and when no token applies (completed or invalid_request).")]
    string? StateTokenUnavailableReason,
    [property: JsonPropertyName("error")]
    [property: Description("Error or limit detail, or null when status is completed.")]
    string? Error);

/// <summary>
/// Snapshot of the Brainfuck machine state at a step boundary, as
/// reported by <c>brainfuck_step</c> and the CLI <c>step</c>
/// subcommand.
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
/// What a step execution is waiting for when its status is
/// <c>waiting_input</c>.
/// </summary>
/// <param name="Kind">Kind of input awaited; always <c>char</c> for Brainfuck.</param>
public sealed record BrainfuckStepWaitingForInput(
    [property: JsonPropertyName("kind")]
    [property: Description("Kind of input awaited. Brainfuck always awaits a single input byte, reported as char.")]
    string Kind);

/// <summary>
/// Structured result of a Brainfuck step execution, shared by the
/// MCP <c>brainfuck_step</c> tool and the CLI <c>step</c>
/// subcommand (its <c>--json</c> output has exactly this shape).
/// </summary>
/// <param name="Status">
/// One of <c>paused</c>, <c>waiting_input</c>, <c>completed</c>,
/// <c>timeout</c>, <c>output_limit</c>, <c>invalid_request</c>, or
/// <c>runtime_error</c>.
/// </param>
/// <param name="OutputText">Output up to the stop point (full output, or only the increment when resuming from a state token), decoded as UTF-8.</param>
/// <param name="OutputBase64">Output bytes up to the stop point (full, or increment only when resuming), base64-encoded.</param>
/// <param name="Steps">Cumulative number of instructions executed, including steps before a resumed state token.</param>
/// <param name="RequestedSteps">Requested step count as accepted by the host (total, or previous cumulative plus advance when resuming).</param>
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
    [property: Description("Requested step count as accepted by the host (the MCP server defaults to 1000 and caps at 100000000; the CLI has no cap): the total to reach when re-executing, or the previous cumulative steps plus advanceSteps when resuming from a state token. Also reported for invalid_request; when the request is rejected before a state token is read, it is the steps or advanceSteps request alone.")]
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
    [property: Description("Opaque state token capturing the exact machine state at the stop point. Pass it back as the state argument of brainfuck_step or brainfuck_run (or the CLI --state option) to resume incrementally from here without re-executing from the start. Issued for paused, waiting_input, timeout, and output_limit; null when status is completed, invalid_request, or runtime_error, and when the state cannot be serialized (see stateTokenUnavailableReason). The token is not human-readable; use state for inspection.")]
    string? StateToken,
    [property: JsonPropertyName("stateTokenUnavailableReason")]
    [property: Description("Why no stateToken was issued for a state that did not complete (for example the state is too large to serialize, or a runtime error occurred). Null when a token was issued, and when no token applies (completed or invalid_request).")]
    string? StateTokenUnavailableReason,
    [property: JsonPropertyName("error")]
    [property: Description("Error or limit detail, or null when status is paused, waiting_input, or completed.")]
    string? Error);


/// <summary>
/// A custom Brainfuck alphabet as supplied to the MCP
/// <c>brainfuck_run</c> / <c>brainfuck_step</c> tools: the eight
/// token strings that stand for the commands in source text.
/// Tokens must be non-empty and pairwise distinct; multi-character
/// tokens are allowed and resolved by longest match while
/// tokenizing, and text that does not start a token is a comment.
/// Unlike Whitespace, the alphabet is part of a Brainfuck program's
/// identity here: it is stored in issued state tokens, so resuming
/// needs no alphabet argument, and re-specifying a different
/// alphabet on resume is an <c>invalid_request</c>.
/// </summary>
/// <param name="IncrementPointer">Token standing for <c>&gt;</c>.</param>
/// <param name="DecrementPointer">Token standing for <c>&lt;</c>.</param>
/// <param name="IncrementCurrent">Token standing for <c>+</c>.</param>
/// <param name="DecrementCurrent">Token standing for <c>-</c>.</param>
/// <param name="Output">Token standing for <c>.</c>.</param>
/// <param name="Input">Token standing for <c>,</c>.</param>
/// <param name="Begin">Token standing for <c>[</c>.</param>
/// <param name="End">Token standing for <c>]</c>.</param>
public sealed record BrainfuckCustomAlphabet(
    [property: JsonPropertyName("incrementPointer")]
    [property: Description("Token standing for > (increment pointer). Non-empty, distinct from the other seven tokens, at most 1024 characters.")]
    string? IncrementPointer,
    [property: JsonPropertyName("decrementPointer")]
    [property: Description("Token standing for < (decrement pointer). Non-empty, distinct from the other seven tokens, at most 1024 characters.")]
    string? DecrementPointer,
    [property: JsonPropertyName("incrementCurrent")]
    [property: Description("Token standing for + (increment current cell). Non-empty, distinct from the other seven tokens, at most 1024 characters.")]
    string? IncrementCurrent,
    [property: JsonPropertyName("decrementCurrent")]
    [property: Description("Token standing for - (decrement current cell). Non-empty, distinct from the other seven tokens, at most 1024 characters.")]
    string? DecrementCurrent,
    [property: JsonPropertyName("output")]
    [property: Description("Token standing for . (output). Non-empty, distinct from the other seven tokens, at most 1024 characters.")]
    string? Output,
    [property: JsonPropertyName("input")]
    [property: Description("Token standing for , (input). Non-empty, distinct from the other seven tokens, at most 1024 characters.")]
    string? Input,
    [property: JsonPropertyName("begin")]
    [property: Description("Token standing for [ (loop begin). Non-empty, distinct from the other seven tokens, at most 1024 characters.")]
    string? Begin,
    [property: JsonPropertyName("end")]
    [property: Description("Token standing for ] (loop end). Non-empty, distinct from the other seven tokens, at most 1024 characters.")]
    string? End);

/// <summary>
/// Structured result of inspecting a state token read-only, shared
/// by the MCP <c>brainfuck_state</c> tool and the CLI <c>state</c>
/// subcommand (which prints the <see cref="State"/> envelope alone
/// as JSON). The envelope uses one- or two-character keys and omits
/// null / false / 0 fields; see <see cref="BrainfuckStateJson"/>.
/// </summary>
/// <param name="Status"><c>completed</c> when the token inspected to a valid state, otherwise <c>invalid_request</c>.</param>
/// <param name="State">The state JSON envelope, or <see langword="null"/> for <c>invalid_request</c>.</param>
/// <param name="Error">Error detail, or <see langword="null"/> on success.</param>
public sealed record BrainfuckStateResult(
    [property: JsonPropertyName("status")]
    [property: Description("Outcome of the inspection: completed when the token decoded to a valid state, otherwise invalid_request. Always check this field; a rejected token is reported here rather than as a protocol error.")]
    string Status,
    [property: JsonPropertyName("state")]
    [property: Description("The state JSON envelope: short keys (v format version, lg language tag 1 = Brainfuck, sr embedded source, sh source hash for a hash-only token, sy preset syntax name, cu custom alphabet keyed by command character, st cumulative steps, ic cumulative input consumed, cl input closed, x machine state with pc instruction index, tp tape pointer, t tape cells with trailing zeros trimmed, tl full tape length when trimmed, lc last command code), with null / false / 0 fields omitted. Neither sy nor cu means the default syntax. Null when status is invalid_request.")]
    BrainfuckStateJson? State,
    [property: JsonPropertyName("error")]
    [property: Description("Error detail, or null when status is completed.")]
    string? Error);

/// <summary>
/// Source-generated JSON metadata for the shared run/step result
/// shapes (Native AOT safe). The MCP server uses it as its tool
/// serializer resolver; the CLI uses it for <c>--json</c> output, so
/// both hosts emit and accept exactly the same field names.
/// </summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(BrainfuckRunResult))]
[JsonSerializable(typeof(BrainfuckStepResult))]
[JsonSerializable(typeof(BrainfuckStepState))]
[JsonSerializable(typeof(BrainfuckStepWaitingForInput))]
[JsonSerializable(typeof(BrainfuckCustomAlphabet))]
[JsonSerializable(typeof(BrainfuckStateResult))]
[JsonSerializable(typeof(BrainfuckStateJson))]
[JsonSerializable(typeof(BrainfuckStateJsonCustomAlphabet))]
[JsonSerializable(typeof(BrainfuckStateJsonMachineState))]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(long?))]
[JsonSerializable(typeof(int?))]
[JsonSerializable(typeof(bool?))]
public sealed partial class BrainfuckStepJsonContext : JsonSerializerContext;
