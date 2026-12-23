// The legacy BrainfuckOptions form is the stored syntax
// representation (state tokens carry it verbatim); the JSON ->
// token direction builds it from the envelope's sy / cu fields
// and rejects the legacy shapes (empty / duplicate tokens) that
// an alphabet cannot express.
#pragma warning disable CS0618
// State JSON <-> token conversion in the TryGetState /
// TrySetState shape shared in intent with the other Esolang-NET
// languages: synchronous, the converted value in the first out
// parameter and a warning list (code + message) in the second.
// A rejected conversion returns false with at least one warning;
// a clean conversion returns true with an empty list. Brainfuck
// has no fingerprint state, so there is no lossy field to warn
// about on success and no force escape hatch: every warning here
// is a rejection reason. Like the rest of the state token API
// this is net10.0 and later only.
#if NET10_0_OR_GREATER
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Esolang.Brainfuck.Parser;
using Esolang.Processor;

namespace Esolang.Brainfuck.Processor;

/// <summary>
/// Why a state JSON conversion (<see cref="BrainfuckStateToken.TryGetState(string, string?, out BrainfuckStateJson?, out IReadOnlyList{BrainfuckStateJsonWarning})"/>
/// / <see cref="BrainfuckStateToken.TrySetState(string, out string?, out IReadOnlyList{BrainfuckStateJsonWarning})"/>)
/// was rejected. Brainfuck state JSON has no lossy field, so a
/// warning always accompanies a <see langword="false"/> result.
/// </summary>
public enum BrainfuckStateJsonWarningCode
{
    /// <summary>The JSON text does not parse as JSON.</summary>
    MalformedJson,

    /// <summary>A field is present more than once in the same object.</summary>
    DuplicateField,

    /// <summary>A field the envelope does not define is present.</summary>
    UnknownField,

    /// <summary>A required field (<c>v</c>, <c>lg</c>, <c>x</c>, or a <c>cu</c> command key) is missing.</summary>
    MissingField,

    /// <summary>A field has the wrong JSON type (including a non-integer or out-of-range number, and an explicit <see langword="null"/>).</summary>
    InvalidFieldType,

    /// <summary><c>v</c> is not the supported envelope format version (<c>1</c>).</summary>
    UnsupportedFormatVersion,

    /// <summary><c>lg</c> is not the Brainfuck language tag (<c>1</c>).</summary>
    LanguageMismatch,

    /// <summary>Neither <c>sr</c> nor <c>sh</c> is present; the source is required to issue a token.</summary>
    MissingSource,

    /// <summary>Only <c>sh</c> is present. A hash-only envelope cannot be turned back into a token; embed the source as <c>sr</c>.</summary>
    HashOnlySourceNotSupported,

    /// <summary>Both <c>sr</c> and <c>sh</c> are present; they are mutually exclusive.</summary>
    ConflictingSourceFields,

    /// <summary>The source contains an unpaired surrogate, which UTF-8 token storage cannot round-trip.</summary>
    InvalidSource,

    /// <summary>Both <c>sy</c> and <c>cu</c> are present; they are mutually exclusive.</summary>
    ConflictingSyntaxFields,

    /// <summary><c>sy</c> names a preset other than <c>"ook"</c>.</summary>
    UnknownSyntax,

    /// <summary><c>cu</c> disables a command (empty token) or duplicates a token; that legacy syntax is rejected when issuing from JSON.</summary>
    LegacySyntaxNotSupported,

    /// <summary>A <c>cu</c> token exceeds the stored-syntax length limit or contains an unpaired surrogate.</summary>
    InvalidSyntaxToken,

    /// <summary><c>st</c> or <c>ic</c> is negative or past the cumulative count limit.</summary>
    CounterOutOfRange,

    /// <summary><c>pc</c> is negative or past the end of the program.</summary>
    SequenceIndexOutOfRange,

    /// <summary><c>pc</c> is at the end of the program: a completed state cannot be issued as a resumable token.</summary>
    CompletedStateNotSupported,

    /// <summary><c>tp</c> is outside the tape.</summary>
    PointerOutOfRange,

    /// <summary>A <c>t</c> cell is outside <c>0</c>–<c>255</c>.</summary>
    TapeCellOutOfRange,

    /// <summary>The tape length (<c>tl</c>, or the length of <c>t</c>) is not between <c>1</c> and the token tape limit, or <c>tl</c> is shorter than <c>t</c>.</summary>
    TapeLengthOutOfRange,

    /// <summary><c>lc</c> is not a <see cref="BrainfuckSequence"/> value (or <c>-1</c> for none).</summary>
    LastCommandOutOfRange,

    /// <summary>The state exceeds the state token size limits.</summary>
    StateTooLarge,

    /// <summary>The issued token did not decode back to the requested state.</summary>
    RoundTripMismatch,

    /// <summary>The token given to <see cref="BrainfuckStateToken.TryGetState(string, string?, out BrainfuckStateJson?, out IReadOnlyList{BrainfuckStateJsonWarning})"/> did not inspect to a valid state.</summary>
    InvalidStateToken,
}

/// <summary>
/// One warning from a state JSON conversion: a machine-readable
/// <see cref="Code"/> plus a human-readable <see cref="Message"/>
/// (which never includes token or source contents).
/// </summary>
/// <param name="Code">Machine-readable warning code.</param>
/// <param name="Message">Human-readable detail.</param>
public sealed record BrainfuckStateJsonWarning(
    BrainfuckStateJsonWarningCode Code,
    string Message);

public static partial class BrainfuckStateToken
{
    /// <summary>
    /// Gets the state JSON envelope for a state token, in the
    /// TryGetState / TrySetState shape: the envelope in the first
    /// <see langword="out"/> parameter and a warning list in the
    /// second. This is <see cref="TryInspect(string, string?, out BrainfuckStateJson?, out string)"/>
    /// with the failure reason reported as a
    /// <see cref="BrainfuckStateJsonWarningCode.InvalidStateToken"/>
    /// warning; a hash-only token and a completed state inspect
    /// fine, and Brainfuck has no lossy field, so success always
    /// carries an empty warning list.
    /// </summary>
    /// <param name="token">State token to inspect.</param>
    /// <param name="suppliedSource">Caller-supplied source, when available; checked against the token.</param>
    /// <param name="state">The envelope, or <see langword="null"/> when inspection fails.</param>
    /// <param name="warnings">Empty on success; the rejection reason on failure.</param>
    /// <returns><see langword="true"/> when the token inspected to a valid state.</returns>
    public static bool TryGetState(
        string token,
        string? suppliedSource,
        [NotNullWhen(true)] out BrainfuckStateJson? state,
        out IReadOnlyList<BrainfuckStateJsonWarning> warnings)
    {
        ArgumentNullException.ThrowIfNull(token);
        if (TryInspect(token, suppliedSource, out var inspected, out var error))
        {
            state = inspected!;
            warnings = [];
            return true;
        }
        state = null;
        warnings = [new(BrainfuckStateJsonWarningCode.InvalidStateToken, error)];
        return false;
    }

    /// <summary>
    /// Sets a state token from state JSON text (the envelope
    /// <see cref="TryGetState(string, string?, out BrainfuckStateJson?, out IReadOnlyList{BrainfuckStateJsonWarning})"/>
    /// and <see cref="BrainfuckStateJson.ToJsonString"/> produce):
    /// the issued token in the first <see langword="out"/>
    /// parameter and a warning list in the second. The JSON is
    /// read strictly (unknown, duplicate, missing, or wrongly
    /// typed fields are rejected; omitted fields read as their
    /// <see langword="null"/> / <see langword="false"/> / <c>0</c>
    /// defaults), then validated as a resumable state: the source
    /// must be embedded (<c>sr</c>; a hash-only <c>sh</c> envelope
    /// is rejected), a <c>cu</c> alphabet must be non-empty and
    /// pairwise distinct (the legacy empty / duplicate form is
    /// rejected), and a completed state (<c>pc</c> at the end of
    /// the program) is rejected. The issued token is decoded
    /// again and compared with the requested state before it is
    /// returned. Any rejection returns <see langword="false"/>
    /// with the reasons as warnings; success carries an empty
    /// warning list (Brainfuck has no lossy field to drop, so
    /// there is no force escape hatch).
    /// </summary>
    /// <param name="json">State JSON text.</param>
    /// <param name="token">The issued token, or <see langword="null"/> when rejected.</param>
    /// <param name="warnings">Empty on success; the rejection reasons on failure.</param>
    /// <returns><see langword="true"/> when a token was issued.</returns>
    public static bool TrySetState(
        string json,
        [NotNullWhen(true)] out string? token,
        out IReadOnlyList<BrainfuckStateJsonWarning> warnings)
    {
        ArgumentNullException.ThrowIfNull(json);
        token = null;
        if (HasUnpairedSurrogate(json))
        {
            // JsonDocument.Parse would silently replace a lone
            // surrogate in the UTF-16 text with U+FFFD, issuing
            // a token for a corrupted source or syntax.
            warnings =
            [
                new(BrainfuckStateJsonWarningCode.MalformedJson,
                    "The state JSON contains an unpaired surrogate."),
            ];
            return false;
        }
        var collected = new List<BrainfuckStateJsonWarning>();
        var state = ReadStateJson(json, collected);
        if (collected.Count != 0)
        {
            warnings = collected;
            return false;
        }
        return TrySetState(state!, out token, out warnings);
    }

    /// <summary>
    /// Sets a state token from a state JSON envelope record, with
    /// the same validation as
    /// <see cref="TrySetState(string, out string?, out IReadOnlyList{BrainfuckStateJsonWarning})"/>:
    /// embedded source only, no legacy <c>cu</c> alphabet, no
    /// completed state, and a decode round-trip check of the
    /// issued token.
    /// </summary>
    /// <param name="state">The envelope to issue a token for.</param>
    /// <param name="token">The issued token, or <see langword="null"/> when rejected.</param>
    /// <param name="warnings">Empty on success; the rejection reasons on failure.</param>
    /// <returns><see langword="true"/> when a token was issued.</returns>
    public static bool TrySetState(
        BrainfuckStateJson state,
        [NotNullWhen(true)] out string? token,
        out IReadOnlyList<BrainfuckStateJsonWarning> warnings)
    {
        ArgumentNullException.ThrowIfNull(state);
        token = null;
        var collected = new List<BrainfuckStateJsonWarning>();
        var prepared = PrepareState(state, collected);
        if (prepared is null)
        {
            warnings = collected;
            return false;
        }
        return TryIssuePrepared(prepared, out token, out warnings);
    }

    // Issues a prepared state and verifies the token by decoding
    // it back. Internal so tests can drive the round-trip
    // mismatch rejection with a prepared state the public
    // validation would never produce.
    internal static bool TryIssuePrepared(
        PreparedState prepared,
        [NotNullWhen(true)] out string? token,
        out IReadOnlyList<BrainfuckStateJsonWarning> warnings)
    {
        token = null;
        // Issuance reads only the instruction index and tape from
        // the context, so the parsed program is not materialized
        // here; the round-trip decode below re-parses it.
        var context = new BrainfuckContext(
            ReadOnlyMemory<BrainfuckSequence>.Empty,
            ImmutableArray.Create(prepared.Tape),
            prepared.SequenceIndex,
            prepared.Pointer);
        if (!TryIssue(
                prepared.Source, prepared.Options, context,
                prepared.Steps, prepared.InputConsumed,
                prepared.LastCommandCode, prepared.InputClosed,
                includeSource: true, out var issued, out var reason))
        {
            warnings =
            [
                new(BrainfuckStateJsonWarningCode.StateTooLarge,
                    reason!),
            ];
            return false;
        }
        if (VerifyRoundTrip(issued!, prepared) is { } mismatch)
        {
            warnings = [mismatch];
            return false;
        }
        token = issued!;
        warnings = [];
        return true;
    }

    // A validated envelope ready to issue: syntax resolved to
    // options, tape expanded to its full length.
    internal sealed record PreparedState(
        string Source,
        BrainfuckOptions Options,
        int SequenceIndex,
        int Pointer,
        byte[] Tape,
        long Steps,
        long InputConsumed,
        int LastCommandCode,
        bool InputClosed);

    // Decodes an issued token under the alphabet-only resume
    // policy and compares it with the requested state, so a
    // token that would not resume as exactly this state is never
    // handed out. Returns null on an exact match.
    internal static BrainfuckStateJsonWarning? VerifyRoundTrip(
        string token, PreparedState prepared)
    {
        if (!TryDecode(
                token, null, BrainfuckStateTokenSyntaxPolicy.AlphabetOnly,
                int.MaxValue, out var snapshot, out _)
            || snapshot!.Source != prepared.Source
            || snapshot.Options != prepared.Options
            || snapshot.Context.SequencesIndex != prepared.SequenceIndex
            || snapshot.Context.StackIndex != prepared.Pointer
            || !snapshot.Context.Stack.AsSpan().SequenceEqual(prepared.Tape)
            || snapshot.Steps != prepared.Steps
            || snapshot.InputConsumed != prepared.InputConsumed
            || snapshot.LastCommandCode != prepared.LastCommandCode
            || snapshot.InputClosed != prepared.InputClosed)
        {
            return new(
                BrainfuckStateJsonWarningCode.RoundTripMismatch,
                "The issued state token did not decode back to the requested state.");
        }
        return null;
    }

    // Structural validation of an envelope record, collecting
    // every applicable rejection reason. Returns the prepared
    // state only when no warning was collected.
    static PreparedState? PrepareState(
        BrainfuckStateJson state,
        List<BrainfuckStateJsonWarning> warnings)
    {
        if (state.FormatVersion != 1)
            warnings.Add(new(
                BrainfuckStateJsonWarningCode.UnsupportedFormatVersion,
                "v must be 1."));
        if (state.Language != (int)StateTokenLanguage.Brainfuck)
            warnings.Add(new(
                BrainfuckStateJsonWarningCode.LanguageMismatch,
                "lg must be 1 (Brainfuck)."));

        var source = state.Source;
        if (source is not null && state.SourceHash is not null)
            warnings.Add(new(
                BrainfuckStateJsonWarningCode.ConflictingSourceFields,
                "sr and sh are mutually exclusive."));
        else if (source is null && state.SourceHash is not null)
            warnings.Add(new(
                BrainfuckStateJsonWarningCode.HashOnlySourceNotSupported,
                "A hash-only state (sh) cannot be turned back into a token; embed the source as sr."));
        else if (source is null)
            warnings.Add(new(
                BrainfuckStateJsonWarningCode.MissingSource,
                "sr is required to issue a token."));
        if (source is not null && HasUnpairedSurrogate(source))
            warnings.Add(new(
                BrainfuckStateJsonWarningCode.InvalidSource,
                "sr contains an unpaired surrogate."));

        var options = ResolveSyntax(state, warnings);

        if (state.Steps is < 0 or > MaxCumulativeCount)
            warnings.Add(new(
                BrainfuckStateJsonWarningCode.CounterOutOfRange,
                "st is outside the cumulative count limit."));
        if (state.InputConsumed is < 0 or > MaxCumulativeCount)
            warnings.Add(new(
                BrainfuckStateJsonWarningCode.CounterOutOfRange,
                "ic is outside the cumulative count limit."));

        var machine = state.State;
        if (machine is null)
        {
            warnings.Add(new(
                BrainfuckStateJsonWarningCode.MissingField,
                "x is required."));
            return null;
        }

        var tape = PrepareTape(machine, warnings);
        if (machine.Pointer < 0
            || tape is not null && machine.Pointer >= tape.Length)
            warnings.Add(new(
                BrainfuckStateJsonWarningCode.PointerOutOfRange,
                "tp is outside the tape."));

        var lastCommandCode = machine.LastCommandCode ?? -1;
        if (lastCommandCode is < -1 or > (int)BrainfuckSequence.End)
            warnings.Add(new(
                BrainfuckStateJsonWarningCode.LastCommandOutOfRange,
                "lc is not a BrainfuckSequence value."));

        // The instruction index is bounded against the program
        // parsed with the envelope's syntax; without a usable
        // source and syntax there is no program to bound it
        // against, and those rejections already stand.
        if (machine.SequenceIndex < 0)
        {
            warnings.Add(new(
                BrainfuckStateJsonWarningCode.SequenceIndexOutOfRange,
                "pc is outside the program."));
        }
        else if (source is not null
            && !HasUnpairedSurrogate(source)
            && options is { } syntax)
        {
            // Only the relation to pc matters, so counting
            // stops one past it instead of parsing a huge
            // program in full just to bound a small index.
            long programLength = 0;
            foreach (var _ in new BrainfuckSequenceEnumerable(source, syntax))
            {
                programLength++;
                if (programLength > machine.SequenceIndex)
                    break;
            }
            if (programLength < machine.SequenceIndex)
                warnings.Add(new(
                    BrainfuckStateJsonWarningCode.SequenceIndexOutOfRange,
                    "pc is outside the program."));
            else if (programLength == machine.SequenceIndex)
                warnings.Add(new(
                    BrainfuckStateJsonWarningCode.CompletedStateNotSupported,
                    "pc is at the end of the program; a completed state cannot be issued as a resumable token."));
        }

        if (warnings.Count != 0)
            return null;
        return new PreparedState(
            source!, options!.Value, (int)machine.SequenceIndex,
            machine.Pointer, tape!, state.Steps, state.InputConsumed,
            lastCommandCode, state.InputClosed);
    }

    // Resolves sy / cu to syntax options, or null when the
    // syntax fields are rejected (the warning says why).
    static BrainfuckOptions? ResolveSyntax(
        BrainfuckStateJson state,
        List<BrainfuckStateJsonWarning> warnings)
    {
        if (state.Syntax is not null && state.CustomAlphabet is not null)
        {
            warnings.Add(new(
                BrainfuckStateJsonWarningCode.ConflictingSyntaxFields,
                "sy and cu are mutually exclusive."));
            return null;
        }
        if (state.Syntax is { } syntax)
        {
            if (syntax != "ook")
            {
                warnings.Add(new(
                    BrainfuckStateJsonWarningCode.UnknownSyntax,
                    "sy must be \"ook\" when present."));
                return null;
            }
            return BrainfuckAlphabet.Ook.ToOptions();
        }
        if (state.CustomAlphabet is not { } custom)
            return new BrainfuckOptions();
        string?[] tokens =
        [
            custom.IncrementPointer, custom.DecrementPointer,
            custom.IncrementCurrent, custom.DecrementCurrent,
            custom.Output, custom.Input, custom.Begin, custom.End,
        ];
        if (tokens.Any(static token => token is null))
        {
            warnings.Add(new(
                BrainfuckStateJsonWarningCode.InvalidFieldType,
                "Every cu token must be a string."));
            return null;
        }
        var syntaxTokens = tokens.Select(static token => token!).ToArray();
        if (!IsValidSyntax(syntaxTokens))
        {
            warnings.Add(new(
                BrainfuckStateJsonWarningCode.InvalidSyntaxToken,
                "A cu token exceeds the syntax length limit or contains an unpaired surrogate."));
            return null;
        }
        if (syntaxTokens.Any(static token => token.Length == 0)
            || syntaxTokens.Distinct().Count() != syntaxTokens.Length)
        {
            warnings.Add(new(
                BrainfuckStateJsonWarningCode.LegacySyntaxNotSupported,
                "cu must not disable a command (empty token) or duplicate a token."));
            return null;
        }
        return new BrainfuckOptions(
            syntaxTokens[0], syntaxTokens[1], syntaxTokens[2],
            syntaxTokens[3], syntaxTokens[4], syntaxTokens[5],
            syntaxTokens[6], syntaxTokens[7]);
    }

    // Expands t / tl to the full tape, or null when the tape
    // fields are rejected. Explicit equivalents of the writer's
    // trimmed form (trailing zero cells in t, tl equal to the
    // length of t, an empty t with tl) are accepted; the issued
    // token stores the canonical trimmed form either way.
    static byte[]? PrepareTape(
        BrainfuckStateJsonMachineState machine,
        List<BrainfuckStateJsonWarning> warnings)
    {
        var cells = machine.Tape ?? [];
        var valid = true;
        foreach (var cell in cells)
        {
            if (cell is < 0 or > 255)
            {
                warnings.Add(new(
                    BrainfuckStateJsonWarningCode.TapeCellOutOfRange,
                    "Every t cell must be between 0 and 255."));
                valid = false;
                break;
            }
        }
        var fullLength = machine.TapeLength ?? cells.Length;
        if (fullLength is < 1 or > MaxTapeLength
            || fullLength < cells.Length)
        {
            warnings.Add(new(
                BrainfuckStateJsonWarningCode.TapeLengthOutOfRange,
                "The tape length (tl, or the length of t) must be at least 1, at least the length of t, and within the tape limit; give tl for an all-zero tape."));
            valid = false;
        }
        if (!valid)
            return null;
        var tape = new byte[fullLength];
        for (var i = 0; i < cells.Length; i++)
            tape[i] = (byte)cells[i];
        return tape;
    }

    // Strict reader for the hand-written writer's shape: exact
    // short keys, no unknown / duplicate fields, exact JSON
    // types, omitted fields at their defaults. Structural
    // problems are collected as warnings and the envelope is
    // built with placeholder defaults for the bad fields; the
    // caller rejects whenever any warning was collected, so a
    // placeholder never reaches issuance.
    static BrainfuckStateJson? ReadStateJson(
        string json, List<BrainfuckStateJsonWarning> warnings)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            warnings.Add(new(
                BrainfuckStateJsonWarningCode.MalformedJson,
                "The state JSON does not parse."));
            return null;
        }
        using (document)
        {
            var root = ReadObject(
                document.RootElement, "(root)",
                ["v", "lg", "sr", "sh", "sy", "cu", "st", "ic", "cl", "x"],
                warnings);
            if (root is null)
                return null;
            foreach (var required in (string[])["v", "lg", "x"])
            {
                if (!root.ContainsKey(required))
                    warnings.Add(new(
                        BrainfuckStateJsonWarningCode.MissingField,
                        $"{required} is required."));
            }
            return new BrainfuckStateJson(
                FormatVersion: ReadInt(root, "v", warnings) ?? 0,
                Language: ReadInt(root, "lg", warnings) ?? 0,
                Source: ReadString(root, "sr", warnings),
                SourceHash: ReadString(root, "sh", warnings),
                Syntax: ReadString(root, "sy", warnings),
                CustomAlphabet: ReadCustomAlphabet(root, warnings),
                Steps: ReadLong(root, "st", warnings),
                InputConsumed: ReadLong(root, "ic", warnings),
                InputClosed: ReadBool(root, "cl", warnings),
                State: ReadMachineState(root, warnings));
        }
    }

    static BrainfuckStateJsonCustomAlphabet? ReadCustomAlphabet(
        Dictionary<string, JsonElement> root,
        List<BrainfuckStateJsonWarning> warnings)
    {
        if (!root.TryGetValue("cu", out var element))
            return null;
        string[] keys = [">", "<", "+", "-", ".", ",", "[", "]"];
        var fields = ReadObject(element, "cu", keys, warnings);
        if (fields is null)
            return null;
        foreach (var key in keys)
        {
            if (!fields.ContainsKey(key))
                warnings.Add(new(
                    BrainfuckStateJsonWarningCode.MissingField,
                    $"cu.{key} is required."));
        }
        return new BrainfuckStateJsonCustomAlphabet(
            ReadString(fields, ">", warnings) ?? string.Empty,
            ReadString(fields, "<", warnings) ?? string.Empty,
            ReadString(fields, "+", warnings) ?? string.Empty,
            ReadString(fields, "-", warnings) ?? string.Empty,
            ReadString(fields, ".", warnings) ?? string.Empty,
            ReadString(fields, ",", warnings) ?? string.Empty,
            ReadString(fields, "[", warnings) ?? string.Empty,
            ReadString(fields, "]", warnings) ?? string.Empty);
    }

    static BrainfuckStateJsonMachineState ReadMachineState(
        Dictionary<string, JsonElement> root,
        List<BrainfuckStateJsonWarning> warnings)
    {
        var placeholder = new BrainfuckStateJsonMachineState(
            SequenceIndex: 0, Pointer: 0, Tape: null,
            TapeLength: null, LastCommandCode: null);
        if (!root.TryGetValue("x", out var element))
            return placeholder;
        var fields = ReadObject(
            element, "x", ["pc", "tp", "t", "tl", "lc"], warnings);
        if (fields is null)
            return placeholder;
        return new BrainfuckStateJsonMachineState(
            SequenceIndex: ReadLong(fields, "pc", warnings),
            Pointer: ReadInt(fields, "tp", warnings) ?? 0,
            Tape: ReadTape(fields, warnings),
            TapeLength: ReadInt(fields, "tl", warnings),
            LastCommandCode: ReadInt(fields, "lc", warnings));
    }

    static int[]? ReadTape(
        Dictionary<string, JsonElement> fields,
        List<BrainfuckStateJsonWarning> warnings)
    {
        if (!fields.TryGetValue("t", out var element))
            return null;
        if (element.ValueKind != JsonValueKind.Array)
        {
            warnings.Add(new(
                BrainfuckStateJsonWarningCode.InvalidFieldType,
                "t must be an array of integers."));
            return null;
        }
        var cells = new int[element.GetArrayLength()];
        var index = 0;
        var reported = false;
        foreach (var cell in element.EnumerateArray())
        {
            if (cell.ValueKind != JsonValueKind.Number
                || !cell.TryGetInt32(out var value))
            {
                if (!reported)
                {
                    warnings.Add(new(
                        BrainfuckStateJsonWarningCode.InvalidFieldType,
                        "Every t cell must be an integer."));
                    reported = true;
                }
                value = 0;
            }
            cells[index++] = value;
        }
        return cells;
    }

    // Reads one JSON object into a field map, rejecting unknown
    // and duplicate fields. Returns null when the value is not
    // an object at all.
    static Dictionary<string, JsonElement>? ReadObject(
        JsonElement element,
        string path,
        string[] knownKeys,
        List<BrainfuckStateJsonWarning> warnings)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            warnings.Add(new(
                BrainfuckStateJsonWarningCode.InvalidFieldType,
                $"{path} must be an object."));
            return null;
        }
        var fields = new Dictionary<string, JsonElement>();
        foreach (var property in element.EnumerateObject())
        {
            string name;
            try
            {
                name = property.Name;
            }
            catch (InvalidOperationException)
            {
                // An unpaired surrogate escape in a property
                // name cannot transcode; it is not a known field.
                warnings.Add(new(
                    BrainfuckStateJsonWarningCode.UnknownField,
                    $"{path} has an unknown field."));
                continue;
            }
            if (!knownKeys.Contains(name))
                warnings.Add(new(
                    BrainfuckStateJsonWarningCode.UnknownField,
                    $"{path} has an unknown field."));
            else if (!fields.TryAdd(name, property.Value))
                warnings.Add(new(
                    BrainfuckStateJsonWarningCode.DuplicateField,
                    $"{path}.{name} is present more than once."));
        }
        return fields;
    }

    static long ReadLong(
        Dictionary<string, JsonElement> fields,
        string key,
        List<BrainfuckStateJsonWarning> warnings)
    {
        if (!fields.TryGetValue(key, out var element))
            return 0;
        if (element.ValueKind != JsonValueKind.Number
            || !element.TryGetInt64(out var value))
        {
            warnings.Add(new(
                BrainfuckStateJsonWarningCode.InvalidFieldType,
                $"{key} must be an integer."));
            return 0;
        }
        return value;
    }

    static int? ReadInt(
        Dictionary<string, JsonElement> fields,
        string key,
        List<BrainfuckStateJsonWarning> warnings)
    {
        if (!fields.TryGetValue(key, out var element))
            return null;
        if (element.ValueKind != JsonValueKind.Number
            || !element.TryGetInt32(out var value))
        {
            warnings.Add(new(
                BrainfuckStateJsonWarningCode.InvalidFieldType,
                $"{key} must be an integer."));
            return null;
        }
        return value;
    }

    static string? ReadString(
        Dictionary<string, JsonElement> fields,
        string key,
        List<BrainfuckStateJsonWarning> warnings)
    {
        if (!fields.TryGetValue(key, out var element))
            return null;
        if (element.ValueKind != JsonValueKind.String)
        {
            warnings.Add(new(
                BrainfuckStateJsonWarningCode.InvalidFieldType,
                $"{key} must be a string."));
            return null;
        }
        try
        {
            return element.GetString();
        }
        catch (InvalidOperationException)
        {
            // An unpaired surrogate escape cannot transcode to a
            // string; hand the semantic checks a lone surrogate
            // so they reject it with the field's own code
            // (InvalidSource, InvalidSyntaxToken, ...).
            return "\ud800";
        }
    }

    static bool ReadBool(
        Dictionary<string, JsonElement> fields,
        string key,
        List<BrainfuckStateJsonWarning> warnings)
    {
        if (!fields.TryGetValue(key, out var element))
            return false;
        if (element.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            warnings.Add(new(
                BrainfuckStateJsonWarningCode.InvalidFieldType,
                $"{key} must be a boolean."));
            return false;
        }
        return element.GetBoolean();
    }
}

#endif
