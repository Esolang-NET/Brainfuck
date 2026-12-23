// The legacy BrainfuckOptions form is the stored syntax
// representation (state tokens carry it verbatim, including
// disabled/duplicate command tokens that BrainfuckAlphabet
// cannot express); FromAlphabet is the migration surface.
#pragma warning disable CS0618
// JSON view of a Brainfuck state, in the short-key envelope
// shared in shape with the other Esolang-NET languages. Like the
// state token API it is net10.0 and later only. The keys are one
// or two characters and null / false / 0 fields are omitted, so
// the JSON stays small; it is meant for machines (the CLI `state`
// subcommand, the MCP `brainfuck_state` tool), not as a
// human-readable report. The reverse direction (JSON -> token)
// lives in StateJsonConversion.cs (TrySetState); the MCP tool
// stays inspection-only.
#if NET10_0_OR_GREATER
using System.ComponentModel;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Esolang.Brainfuck.Parser;
using Esolang.Processor;

namespace Esolang.Brainfuck.Processor;

/// <summary>
/// The state JSON envelope for a Brainfuck state: a short-key
/// view of a state token's contents, and the input shape
/// <see cref="BrainfuckStateToken.TrySetState(BrainfuckStateJson, out string?, out System.Collections.Generic.IReadOnlyList{BrainfuckStateJsonWarning})"/>
/// issues a token from. Fields that are
/// <see langword="null"/>, <see langword="false"/>, or <c>0</c> are
/// omitted when serialized, so an omitted field reads as that
/// default. The syntax is reported next to the source (characters
/// outside the syntax are comments, so the two belong together):
/// <c>sy</c> names a preset (<c>"ook"</c>), <c>cu</c> carries a
/// custom alphabet, and neither present means the default syntax.
/// </summary>
/// <param name="FormatVersion">Envelope format version (<c>v</c>); currently <c>1</c>.</param>
/// <param name="Language">Language tag (<c>lg</c>); <c>1</c> is Brainfuck, matching <see cref="StateTokenLanguage.Brainfuck"/>.</param>
/// <param name="Source">Program source (<c>sr</c>), when the token embeds it; omitted for a hash-only token.</param>
/// <param name="SourceHash">Lowercase hex of the stored source hash prefix (<c>sh</c>) for a hash-only token; omitted when the source is embedded.</param>
/// <param name="Syntax">Preset syntax name (<c>sy</c>), currently only <c>"ook"</c>; omitted for the default syntax and for a custom alphabet.</param>
/// <param name="CustomAlphabet">Custom alphabet (<c>cu</c>); omitted for the default and preset syntaxes.</param>
/// <param name="Steps">Cumulative executed instruction count (<c>st</c>); omitted when <c>0</c>.</param>
/// <param name="InputConsumed">Cumulative input bytes consumed (<c>ic</c>); omitted when <c>0</c>.</param>
/// <param name="InputClosed">Whether the input was declared complete (<c>cl</c>); omitted when <see langword="false"/>.</param>
/// <param name="State">Language-specific machine state (<c>x</c>).</param>
public sealed record BrainfuckStateJson(
    [property: JsonPropertyName("v")]
    [property: Description("Envelope format version; currently 1.")]
    int FormatVersion,
    [property: JsonPropertyName("lg")]
    [property: Description("Language tag; 1 is Brainfuck.")]
    int Language,
    [property: JsonPropertyName("sr")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: Description("Program source, when the token embeds it. Omitted for a hash-only token, which reports sh instead.")]
    string? Source,
    [property: JsonPropertyName("sh")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: Description("Lowercase hex of the stored source hash prefix, for a hash-only token. Omitted when the source is embedded (sr).")]
    string? SourceHash,
    [property: JsonPropertyName("sy")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: Description("Preset syntax name, currently only \"ook\". Omitted for the default syntax and for a custom alphabet (cu); neither sy nor cu means the default syntax.")]
    string? Syntax,
    [property: JsonPropertyName("cu")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: Description("Custom alphabet, keyed by the standard command characters. Omitted for the default and preset syntaxes; neither sy nor cu means the default syntax.")]
    BrainfuckStateJsonCustomAlphabet? CustomAlphabet,
    [property: JsonPropertyName("st")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    [property: Description("Cumulative executed instruction count. Omitted when 0.")]
    long Steps,
    [property: JsonPropertyName("ic")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    [property: Description("Cumulative input bytes consumed. Omitted when 0.")]
    long InputConsumed,
    [property: JsonPropertyName("cl")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    [property: Description("Whether the input was declared complete. Omitted when false.")]
    bool InputClosed,
    [property: JsonPropertyName("x")]
    [property: Description("Language-specific machine state.")]
    BrainfuckStateJsonMachineState State)
{
    /// <summary>
    /// Serializes this envelope as compact JSON with the short keys,
    /// omitting <see langword="null"/> / <see langword="false"/> /
    /// <c>0</c> fields. Non-ASCII text (a custom alphabet, source
    /// comments) is written as UTF-8 rather than <c>\uXXXX</c>
    /// escapes, keeping the output small.
    /// </summary>
    /// <returns>The JSON text.</returns>
    public string ToJsonString()
    {
        // Written by hand rather than through the source-generated
        // serializer: generated property names are pre-encoded with
        // the default encoder, which escapes the cu command
        // characters > < + as \u003E and friends. The relaxed
        // writer keeps those keys literal and writes non-ASCII
        // text as UTF-8 instead of \uXXXX escapes, so the output
        // stays small. The shape mirrors the record fields and
        // their JsonPropertyName keys, which the MCP structured
        // content serialization uses.
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(
            stream,
            new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("v", FormatVersion);
            writer.WriteNumber("lg", Language);
            if (Source is not null)
                writer.WriteString("sr", Source);
            if (SourceHash is not null)
                writer.WriteString("sh", SourceHash);
            if (Syntax is not null)
                writer.WriteString("sy", Syntax);
            if (CustomAlphabet is { } customAlphabet)
            {
                writer.WriteStartObject("cu");
                writer.WriteString(">", customAlphabet.IncrementPointer);
                writer.WriteString("<", customAlphabet.DecrementPointer);
                writer.WriteString("+", customAlphabet.IncrementCurrent);
                writer.WriteString("-", customAlphabet.DecrementCurrent);
                writer.WriteString(".", customAlphabet.Output);
                writer.WriteString(",", customAlphabet.Input);
                writer.WriteString("[", customAlphabet.Begin);
                writer.WriteString("]", customAlphabet.End);
                writer.WriteEndObject();
            }
            if (Steps != 0)
                writer.WriteNumber("st", Steps);
            if (InputConsumed != 0)
                writer.WriteNumber("ic", InputConsumed);
            if (InputClosed)
                writer.WriteBoolean("cl", true);
            writer.WriteStartObject("x");
            if (State.SequenceIndex != 0)
                writer.WriteNumber("pc", State.SequenceIndex);
            if (State.Pointer != 0)
                writer.WriteNumber("tp", State.Pointer);
            if (State.Tape is not null)
            {
                writer.WriteStartArray("t");
                foreach (var cell in State.Tape)
                    writer.WriteNumberValue(cell);
                writer.WriteEndArray();
            }
            if (State.TapeLength is { } tapeLength)
                writer.WriteNumber("tl", tapeLength);
            if (State.LastCommandCode is { } lastCommandCode)
                writer.WriteNumber("lc", lastCommandCode);
            writer.WriteEndObject();
            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }
}

/// <summary>
/// A custom alphabet in the state JSON envelope (<c>cu</c>), keyed
/// by the standard command character each token stands for. A
/// legacy syntax is reported as stored: an empty token disables
/// that command and duplicate tokens keep the parser's
/// deterministic resolution.
/// </summary>
/// <param name="IncrementPointer">Token standing for <c>&gt;</c>.</param>
/// <param name="DecrementPointer">Token standing for <c>&lt;</c>.</param>
/// <param name="IncrementCurrent">Token standing for <c>+</c>.</param>
/// <param name="DecrementCurrent">Token standing for <c>-</c>.</param>
/// <param name="Output">Token standing for <c>.</c>.</param>
/// <param name="Input">Token standing for <c>,</c>.</param>
/// <param name="Begin">Token standing for <c>[</c>.</param>
/// <param name="End">Token standing for <c>]</c>.</param>
public sealed record BrainfuckStateJsonCustomAlphabet(
    [property: JsonPropertyName(">")]
    [property: Description("Token standing for > (increment pointer). Empty disables the command in a legacy syntax.")]
    string IncrementPointer,
    [property: JsonPropertyName("<")]
    [property: Description("Token standing for < (decrement pointer). Empty disables the command in a legacy syntax.")]
    string DecrementPointer,
    [property: JsonPropertyName("+")]
    [property: Description("Token standing for + (increment current cell). Empty disables the command in a legacy syntax.")]
    string IncrementCurrent,
    [property: JsonPropertyName("-")]
    [property: Description("Token standing for - (decrement current cell). Empty disables the command in a legacy syntax.")]
    string DecrementCurrent,
    [property: JsonPropertyName(".")]
    [property: Description("Token standing for . (output). Empty disables the command in a legacy syntax.")]
    string Output,
    [property: JsonPropertyName(",")]
    [property: Description("Token standing for , (input). Empty disables the command in a legacy syntax.")]
    string Input,
    [property: JsonPropertyName("[")]
    [property: Description("Token standing for [ (loop begin). Empty disables the command in a legacy syntax.")]
    string Begin,
    [property: JsonPropertyName("]")]
    [property: Description("Token standing for ] (loop end). Empty disables the command in a legacy syntax.")]
    string End);

/// <summary>
/// The Brainfuck machine state in the state JSON envelope
/// (<c>x</c>). Fields that are <see langword="null"/> or <c>0</c>
/// are omitted when serialized.
/// </summary>
/// <param name="SequenceIndex">Index of the next instruction to execute (<c>pc</c>), counting comments; equal to the program length for a completed state. Omitted when <c>0</c>.</param>
/// <param name="Pointer">Tape pointer index (<c>tp</c>); omitted when <c>0</c>.</param>
/// <param name="Tape">Tape cell values (<c>t</c>) as a numeric array with trailing zero cells trimmed; omitted when every cell is zero.</param>
/// <param name="TapeLength">Full tape length in cells (<c>tl</c>), reported only when trailing zero cells were trimmed from <c>t</c>; otherwise the full length is the length of <c>t</c> (or <c>0</c> when both are omitted).</param>
/// <param name="LastCommandCode">Last executed instruction (<c>lc</c>) as a <see cref="BrainfuckSequence"/> value (<c>0</c> is a comment); omitted before the first step.</param>
public sealed record BrainfuckStateJsonMachineState(
    [property: JsonPropertyName("pc")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    [property: Description("Index of the next instruction to execute, counting comments; equal to the program length for a completed state. Omitted when 0.")]
    long SequenceIndex,
    [property: JsonPropertyName("tp")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    [property: Description("Tape pointer index. Omitted when 0.")]
    int Pointer,
    [property: JsonPropertyName("t")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: Description("Tape cell values as a numeric array, trailing zero cells trimmed. Omitted when every cell is zero.")]
    int[]? Tape,
    [property: JsonPropertyName("tl")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: Description("Full tape length in cells, reported only when trailing zero cells were trimmed from t; otherwise the full length is the length of t (or 0 when both are omitted).")]
    int? TapeLength,
    [property: JsonPropertyName("lc")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [property: Description("Last executed instruction as a BrainfuckSequence value (0 comment, 1 >, 2 <, 3 +, 4 -, 5 ., 6 comma, 7 [, 8 ]). Omitted before the first step.")]
    int? LastCommandCode);

public static partial class BrainfuckStateToken
{
    /// <summary>
    /// Inspects a state token read-only as the state JSON envelope,
    /// without resuming it. Unlike <see cref="TryDecode(string, string?, out BrainfuckStateSnapshot?, out string)"/>,
    /// a hash-only token does not require the source (the envelope
    /// reports the stored hash as <c>sh</c> instead of <c>sr</c>; a
    /// supplied source is still hash-checked) and a completed state
    /// is accepted. Any stored syntax is reported as stored,
    /// including a legacy syntax with a disabled or duplicate
    /// command token.
    /// </summary>
    /// <param name="token">State token to inspect.</param>
    /// <param name="suppliedSource">Caller-supplied source, when available; checked against the token.</param>
    /// <param name="state">The envelope, or <see langword="null"/> when inspection fails.</param>
    /// <param name="error">Human-readable failure reason (never includes token contents), or empty on success.</param>
    /// <returns><see langword="true"/> when the token inspected to a valid state.</returns>
    public static bool TryInspect(
        string token,
        string? suppliedSource,
        out BrainfuckStateJson? state,
        out string error)
        => TryInspect(
            token, suppliedSource, int.MaxValue, int.MaxValue,
            CancellationToken.None, out state, out error);

    /// <summary>
    /// Inspects a state token read-only as the state JSON envelope
    /// under a source length cap, checked before the source is
    /// re-parsed. Hosts with tighter limits than the token format
    /// (for example the MCP server's source length cap) use this.
    /// </summary>
    /// <param name="token">State token to inspect.</param>
    /// <param name="suppliedSource">Caller-supplied source, when available; checked against the token.</param>
    /// <param name="maxSourceLength">Maximum accepted source length in characters.</param>
    /// <param name="state">The envelope, or <see langword="null"/> when inspection fails.</param>
    /// <param name="error">Human-readable failure reason (never includes token contents), or empty on success.</param>
    /// <returns><see langword="true"/> when the token inspected to a valid state.</returns>
    public static bool TryInspect(
        string token,
        string? suppliedSource,
        int maxSourceLength,
        out BrainfuckStateJson? state,
        out string error)
        => TryInspect(
            token, suppliedSource, maxSourceLength, int.MaxValue,
            CancellationToken.None, out state, out error);

    // Inspection under host caps and a cancellation token; the
    // shared step engine uses this so the MCP brainfuck_state
    // tool's parse of the embedded source observes host
    // cancellation and its response tape stays bounded: a token
    // whose stored trimmed tape exceeds maxTapeLength cells is
    // rejected before the envelope's tape array is built.
    internal static bool TryInspect(
        string token,
        string? suppliedSource,
        int maxSourceLength,
        int maxTapeLength,
        CancellationToken cancellationToken,
        out BrainfuckStateJson? state,
        out string error)
    {
        state = null;
        if (!TryDecodeCore(
                token, suppliedSource,
                BrainfuckStateTokenSyntaxPolicy.Any,
                maxSourceLength, forInspection: true, cancellationToken,
                out var decoded, out error))
            return false;
        if (decoded!.Tape.Length > maxTapeLength)
        {
            error = "The state token exceeds the size limit.";
            return false;
        }
        var inspected = decoded!;
        // The envelope reflects what the token carries: an embedded
        // source as sr, a hash-only token as sh even when the source
        // was supplied again for checking.
        state = ToStateJson(
            inspected.SourceEmbedded ? inspected.Source : null,
            inspected.SourceEmbedded ? null : inspected.SourceHashHex,
            inspected.Options, inspected.Steps, inspected.InputConsumed,
            inspected.InputClosed, inspected.SequencesIndex,
            inspected.StackIndex, inspected.Tape, inspected.TapeLength,
            inspected.LastCommandCode);
        return true;
    }

    /// <summary>
    /// Shapes a decoded snapshot as the state JSON envelope. The
    /// snapshot always carries its source, so it is reported as
    /// <c>sr</c> even when the token it came from was hash-only.
    /// </summary>
    /// <param name="snapshot">The snapshot to shape.</param>
    /// <returns>The envelope.</returns>
    public static BrainfuckStateJson ToStateJson(BrainfuckStateSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var context = snapshot.Context;
        var tape = context.Stack.IsDefault
            ? []
            : context.Stack.ToArray();
        return ToStateJson(
            snapshot.Source, sourceHashHex: null, snapshot.Options,
            snapshot.Steps, snapshot.InputConsumed, snapshot.InputClosed,
            context.SequencesIndex, context.StackIndex, tape, tape.Length,
            snapshot.LastCommandCode);
    }

    static BrainfuckStateJson ToStateJson(
        string? source,
        string? sourceHashHex,
        BrainfuckOptions options,
        long steps,
        long inputConsumed,
        bool inputClosed,
        long sequenceIndex,
        int pointer,
        byte[] tape,
        int tapeLength,
        int lastCommandCode)
    {
        // The tape array may already be the stored trimmed tape
        // (token inspection), shorter than the full tapeLength; tl
        // reports the full length whenever trimming removed cells.
        // The default syntax reports neither sy nor cu; a preset
        // folds to its name; anything else (including a legacy
        // syntax) reports all eight tokens as stored.
        string? syntax = null;
        BrainfuckStateJsonCustomAlphabet? customAlphabet = null;
        if (options != new BrainfuckOptions())
        {
            if (options == BrainfuckAlphabet.Ook.ToOptions())
            {
                syntax = "ook";
            }
            else
            {
                var tokens = SyntaxStrings(options);
                customAlphabet = new BrainfuckStateJsonCustomAlphabet(
                    tokens[0], tokens[1], tokens[2], tokens[3],
                    tokens[4], tokens[5], tokens[6], tokens[7]);
            }
        }

        var trimmedLength = tape.Length;
        while (trimmedLength > 0 && tape[trimmedLength - 1] == 0)
            trimmedLength--;
        int[]? tapeValues = null;
        if (trimmedLength > 0)
        {
            tapeValues = new int[trimmedLength];
            for (var i = 0; i < trimmedLength; i++)
                tapeValues[i] = tape[i];
        }

        return new BrainfuckStateJson(
            FormatVersion: 1,
            Language: (int)StateTokenLanguage.Brainfuck,
            Source: source,
            SourceHash: sourceHashHex,
            Syntax: syntax,
            CustomAlphabet: customAlphabet,
            Steps: steps,
            InputConsumed: inputConsumed,
            InputClosed: inputClosed,
            State: new BrainfuckStateJsonMachineState(
                SequenceIndex: sequenceIndex,
                Pointer: pointer,
                Tape: tapeValues,
                TapeLength: trimmedLength < tapeLength ? tapeLength : null,
                LastCommandCode: lastCommandCode < 0 ? null : lastCommandCode));
    }
}

#endif
