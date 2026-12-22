// The legacy BrainfuckOptions form is the stored syntax
// representation (state tokens carry it verbatim, including
// disabled/duplicate command tokens that BrainfuckAlphabet
// cannot express); FromAlphabet is the migration surface.
#pragma warning disable CS0618
// The state token API is available on net10.0 and later only: the
// shared envelope codec in Esolang.Processor.Abstractions
// (StateTokenFormat / StateTokenBase58 / StateTokenPayloadWriter /
// StateTokenPayloadReader / StateTokenError, namespace
// Esolang.Processor) is net10.0+ because it uses Brotli, which
// netstandard2.0/2.1 do not provide. The MCP server and CLI
// (net11.0) share this code so a state token issued by one can be
// resumed by the other.
#if NET10_0_OR_GREATER
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Esolang.Processor;

namespace Esolang.Brainfuck.Processor;

// Brainfuck state token payload, carried inside the shared envelope
// (magic, version 1, language tag, compression/source flags, CRC32,
// base58; see StateTokenFormat in Esolang.Processor.Abstractions).
// Only the payload below is Brainfuck-specific; the envelope and the
// payload primitives (LEB128 varints, zigzag signed varints,
// length-prefixed UTF-8 strings and byte arrays) come from the
// Abstractions package shared by every Esolang-NET language, so a
// token issued before that move still decodes.
//
// Payload, in order:
//   source string (embedded) or 16-byte SHA-256 prefix of the source
//   UTF-8 bytes (hash only), custom-syntax flag (0 or 1), the eight
//   effective syntax strings in BrainfuckOptions order when the flag
//   is 1, sequences index, tape pointer index, cumulative steps,
//   cumulative input bytes consumed, last executed instruction
//   (-1 = none, otherwise the BrainfuckSequence value), full tape
//   length, input-closed flag (0 or 1), and the tape bytes with
//   trailing zero cells trimmed (the tape is re-extended with zeros
//   to the full length on decode, so the reported tape length matches
//   re-execution). The default syntax is represented by flag 0 and
//   stores no strings. A custom syntax is always stored in full,
//   including in hash-only tokens: the source hash covers only the
//   source, because resuming must re-parse the supplied source with
//   the syntax that produced the saved instruction index, and that
//   syntax cannot be recovered from a hash. The program is re-parsed
//   from the source plus the stored (or default) syntax on decode.

/// <summary>A decoded Brainfuck execution state, ready to resume.</summary>
/// <param name="Source">Program source (embedded in the token, or supplied and hash-checked).</param>
/// <param name="Options">Effective syntax options the source was parsed with (the default syntax when the token stored none).</param>
/// <param name="Context">Machine state at the stop point.</param>
/// <param name="Steps">Cumulative executed instruction count.</param>
/// <param name="InputConsumed">Cumulative input bytes consumed.</param>
/// <param name="LastCommandCode">Last executed instruction (-1 = none, otherwise the <see cref="BrainfuckSequence"/> value).</param>
/// <param name="InputClosed">Whether the input was declared complete.</param>
public sealed record BrainfuckStateSnapshot(
    string Source,
    BrainfuckOptions Options,
    BrainfuckContext Context,
    long Steps,
    long InputConsumed,
    int LastCommandCode,
    bool InputClosed);

/// <summary>
/// Which syntax stored in a state token a host accepts when
/// decoding. The syntax is stored in the token, so resuming needs
/// no syntax options; this policy only decides which stored
/// syntaxes the host is willing to resume and re-issue.
/// </summary>
public enum BrainfuckStateTokenSyntaxPolicy
{
    /// <summary>Only the default syntax.</summary>
    DefaultOnly,

    /// <summary>
    /// The default syntax, a preset, or a custom alphabet
    /// (non-empty, pairwise distinct tokens); a legacy syntax with
    /// a disabled (empty) or duplicate command token is rejected.
    /// This is the MCP tools' policy.
    /// </summary>
    AlphabetOnly,

    /// <summary>Every stored syntax, including a legacy syntax. This is the CLI's policy.</summary>
    Any,
}

/// <summary>
/// Issues and decodes Brainfuck state tokens: opaque, compressed,
/// base58-encoded snapshots of a <see cref="BrainfuckContext"/> plus
/// cumulative counters, for resuming execution incrementally across
/// calls or processes (MCP <c>brainfuck_step</c>, CLI step).
/// </summary>
public static partial class BrainfuckStateToken
{
    const int SourceHashLength = 16;

    // Sanity caps for decoded cumulative counters and the tape. The
    // tape cap matches the expanded-payload cap, so restoring a token
    // never allocates more tape than a payload could carry; states
    // past these caps are not issued tokens either (TryIssue reports
    // them unavailable instead of emitting a token TryDecode would
    // reject). The counters can legitimately accumulate past one
    // call's caps across resumes, so they get a generous bound that
    // still keeps requestedSteps arithmetic safe.
    /// <summary>Maximum cumulative step / input-consumed count a token may carry.</summary>
    public const long MaxCumulativeCount = 1_000_000_000_000;
    /// <summary>Maximum tape length a token may carry or restore.</summary>
    public const int MaxTapeLength = StateTokenFormat.MaxPayloadLength;
    /// <summary>Maximum length, in characters, of each stored syntax string.</summary>
    public const int MaxSyntaxLength = 1024;

    /// <summary>
    /// Issues a state token for a continuable state, or reports why the
    /// state cannot be serialized into one within the format limits.
    /// </summary>
    /// <param name="source">Program source (default syntax).</param>
    /// <param name="context">Machine state at the stop point.</param>
    /// <param name="steps">Cumulative executed instruction count.</param>
    /// <param name="inputConsumed">Cumulative input bytes consumed.</param>
    /// <param name="lastCommandCode">Last executed instruction (-1 = none, otherwise the <see cref="BrainfuckSequence"/> value).</param>
    /// <param name="inputClosed">Whether the input was declared complete.</param>
    /// <param name="includeSource">Embed the source in the token; when <see langword="false"/>, only a SHA-256 prefix is stored and decoding requires the source.</param>
    /// <param name="token">The issued token, or <see langword="null"/> when issuance was given up.</param>
    /// <param name="unavailableReason">Why issuance was given up, or <see langword="null"/> on success.</param>
    /// <returns><see langword="true"/> when a token was issued.</returns>
    public static bool TryIssue(
        string source,
        BrainfuckContext context,
        long steps,
        long inputConsumed,
        int lastCommandCode,
        bool inputClosed,
        bool includeSource,
        out string? token,
        out string? unavailableReason)
        => TryIssue(
            source, new BrainfuckOptions(), context, steps, inputConsumed,
            lastCommandCode, inputClosed, includeSource,
            out token, out unavailableReason);

    /// <summary>
    /// Issues a state token for a continuable state parsed with the
    /// given effective syntax options, or reports why the state cannot
    /// be serialized into one within the format limits. The default
    /// syntax is stored as a flag with no strings; any other syntax
    /// stores all eight strings, including in hash-only tokens, so
    /// decoding can re-parse the source exactly as it was parsed when
    /// the state was captured. Empty syntax strings disable that
    /// command and duplicate strings keep the parser's deterministic
    /// resolution, matching <see cref="BrainfuckSequenceEnumerable"/>;
    /// <see langword="null"/> strings are normalized to empty. Each
    /// syntax string is limited to <see cref="MaxSyntaxLength"/>
    /// characters and must not contain unpaired surrogates, which
    /// UTF-8 storage could not round-trip.
    /// </summary>
    /// <param name="source">Program source, parsed with <paramref name="options"/>.</param>
    /// <param name="options">Effective syntax options the source was parsed with.</param>
    /// <param name="context">Machine state at the stop point.</param>
    /// <param name="steps">Cumulative executed instruction count.</param>
    /// <param name="inputConsumed">Cumulative input bytes consumed.</param>
    /// <param name="lastCommandCode">Last executed instruction (-1 = none, otherwise the <see cref="BrainfuckSequence"/> value).</param>
    /// <param name="inputClosed">Whether the input was declared complete.</param>
    /// <param name="includeSource">Embed the source in the token; when <see langword="false"/>, only a SHA-256 prefix of the source is stored (a custom syntax is still stored in full) and decoding requires the source.</param>
    /// <param name="token">The issued token, or <see langword="null"/> when issuance was given up.</param>
    /// <param name="unavailableReason">Why issuance was given up, or <see langword="null"/> on success.</param>
    /// <returns><see langword="true"/> when a token was issued.</returns>
    public static bool TryIssue(
        string source,
        BrainfuckOptions options,
        BrainfuckContext context,
        long steps,
        long inputConsumed,
        int lastCommandCode,
        bool inputClosed,
        bool includeSource,
        out string? token,
        out string? unavailableReason)
    {
        token = null;
        unavailableReason = null;
        var tape = context.Stack;
        var fullTapeLength = tape.IsDefault ? 0 : tape.Length;
        if (fullTapeLength < 1
            || fullTapeLength > MaxTapeLength
            || context.StackIndex < 0
            || context.StackIndex >= fullTapeLength
            || steps < 0
            || steps > MaxCumulativeCount
            || inputConsumed < 0
            || inputConsumed > MaxCumulativeCount)
        {
            unavailableReason = "The state exceeds the limits for a state token.";
            return false;
        }
        var syntax = SyntaxStrings(options);
        if (!IsValidSyntax(syntax))
        {
            unavailableReason = "The syntax options cannot be serialized into a state token.";
            return false;
        }
        var tapeLength = fullTapeLength;
        while (tapeLength > 0 && tape[tapeLength - 1] == 0)
            tapeLength--;

        var writer = new StateTokenPayloadWriter();
        if (includeSource)
            writer.WriteString(source);
        else
            writer.WriteBytes(SourceHash(source));
        var isDefaultSyntax = IsDefaultSyntax(syntax);
        writer.WriteUnsigned(isDefaultSyntax ? 0UL : 1UL);
        if (!isDefaultSyntax)
        {
            foreach (var syntaxString in syntax)
                writer.WriteString(syntaxString);
        }
        writer.WriteSigned(context.SequencesIndex);
        writer.WriteSigned(context.StackIndex);
        writer.WriteSigned(steps);
        writer.WriteSigned(inputConsumed);
        writer.WriteSigned(lastCommandCode);
        writer.WriteSigned(fullTapeLength);
        writer.WriteUnsigned(inputClosed ? 1UL : 0UL);
        writer.WriteBytes(tape.AsSpan()[..tapeLength]);
        var payload = writer.ToArray();

        if (payload.Length > StateTokenFormat.MaxPayloadLength)
        {
            unavailableReason = "The state is too large to serialize into a state token.";
            return false;
        }
        var envelope = StateTokenFormat.EncodeEnvelope(
            StateTokenLanguage.Brainfuck, includeSource, payload);
        // Base58 expands bytes by log(256)/log(58) ~= 1.3657, so a
        // 732,000-byte envelope encodes to at most 999,662 characters,
        // inside the token length limit. Reject larger envelopes
        // before the quadratic base conversion; a state whose envelope
        // is just past the bound might have fit, which is accepted as
        // part of the size limit.
        if (envelope.Length > 732_000)
        {
            unavailableReason = "The state is too large to serialize into a state token.";
            return false;
        }
        token = StateTokenBase58.Encode(envelope);
        return true;
    }

    /// <summary>
    /// Decodes a state token, resolving the source from the token or
    /// from <paramref name="suppliedSource"/> (required and hash-checked
    /// for hash-only tokens, checked for equality when also supplied
    /// with an embedded source). The syntax stored in the token (or
    /// the default syntax when none was stored) is returned in the
    /// snapshot and used to re-parse the source; hash-only tokens
    /// still carry a custom syntax in full, so only the source needs
    /// to be supplied again.
    /// </summary>
    /// <param name="token">State token to decode.</param>
    /// <param name="suppliedSource">Caller-supplied source, when available.</param>
    /// <param name="snapshot">Decoded state, or <see langword="null"/> when decoding fails.</param>
    /// <param name="error">Human-readable failure reason (never includes token contents), or empty on success.</param>
    /// <returns><see langword="true"/> when the token decoded to a valid state.</returns>
    public static bool TryDecode(
        string token,
        string? suppliedSource,
        out BrainfuckStateSnapshot? snapshot,
        out string error)
        => TryDecode(
            token, suppliedSource, allowCustomSyntax: true,
            maxSourceLength: int.MaxValue, out snapshot, out error);

    /// <summary>
    /// Decodes a state token under caller constraints, rejecting a
    /// custom syntax or an over-length source before the source is
    /// re-parsed. Hosts with tighter limits than the token format
    /// (for example a host's syntax policy and
    /// source length cap) use this so a crafted token cannot make
    /// them re-parse a large source under a custom syntax only to
    /// reject it afterwards.
    /// </summary>
    /// <param name="token">State token to decode.</param>
    /// <param name="suppliedSource">Caller-supplied source, when available.</param>
    /// <param name="allowCustomSyntax">Whether a token carrying a custom syntax may decode.</param>
    /// <param name="maxSourceLength">Maximum accepted source length in characters.</param>
    /// <param name="snapshot">Decoded state, or <see langword="null"/> when decoding fails.</param>
    /// <param name="error">Human-readable failure reason (never includes token contents), or empty on success.</param>
    /// <returns><see langword="true"/> when the token decoded to a valid state.</returns>
    public static bool TryDecode(
        string token,
        string? suppliedSource,
        bool allowCustomSyntax,
        int maxSourceLength,
        out BrainfuckStateSnapshot? snapshot,
        out string error)
        => TryDecode(
            token, suppliedSource,
            allowCustomSyntax
                ? BrainfuckStateTokenSyntaxPolicy.Any
                : BrainfuckStateTokenSyntaxPolicy.DefaultOnly,
            maxSourceLength, CancellationToken.None, out snapshot, out error);

    /// <summary>
    /// Decodes a state token under a host syntax policy, rejecting
    /// a stored syntax the policy does not accept or an over-length
    /// source before the source is re-parsed. This is the form the
    /// MCP tools use (<see cref="BrainfuckStateTokenSyntaxPolicy.AlphabetOnly"/>:
    /// a custom alphabet resumes, a legacy syntax does not), which
    /// the <c>allowCustomSyntax</c> form cannot express.
    /// </summary>
    /// <param name="token">State token to decode.</param>
    /// <param name="suppliedSource">Caller-supplied source, when available.</param>
    /// <param name="syntaxPolicy">Which stored syntaxes may decode.</param>
    /// <param name="maxSourceLength">Maximum accepted source length in characters.</param>
    /// <param name="snapshot">Decoded state, or <see langword="null"/> when decoding fails.</param>
    /// <param name="error">Human-readable failure reason (never includes token contents), or empty on success.</param>
    /// <returns><see langword="true"/> when the token decoded to a valid state.</returns>
    public static bool TryDecode(
        string token,
        string? suppliedSource,
        BrainfuckStateTokenSyntaxPolicy syntaxPolicy,
        int maxSourceLength,
        out BrainfuckStateSnapshot? snapshot,
        out string error)
        => TryDecode(
            token, suppliedSource, syntaxPolicy, maxSourceLength,
            CancellationToken.None, out snapshot, out error);

    // Resume decode under a host syntax policy and cancellation
    // token; the shared step engine uses this so a host parse of
    // the embedded source observes host cancellation.
    internal static bool TryDecode(
        string token,
        string? suppliedSource,
        BrainfuckStateTokenSyntaxPolicy syntaxPolicy,
        int maxSourceLength,
        CancellationToken cancellationToken,
        out BrainfuckStateSnapshot? snapshot,
        out string error)
    {
        snapshot = null;
        if (!TryDecodeCore(
                token, suppliedSource, syntaxPolicy,
                maxSourceLength, forInspection: false, cancellationToken,
                out var decoded, out error))
            return false;
        var state = decoded!;
        // A resume decode always resolves the source: an embedded
        // source, or a supplied source hash-checked against a
        // hash-only token.
        var context = new BrainfuckContext(
            state.Sequences,
            ImmutableCollectionsMarshal.AsImmutableArray(state.Tape),
            (int)state.SequencesIndex,
            state.StackIndex);
        snapshot = new BrainfuckStateSnapshot(
            state.Source!, state.Options, context, state.Steps,
            state.InputConsumed, state.LastCommandCode, state.InputClosed);
        return true;
    }

    // A decoded token payload before it is shaped into a snapshot
    // (resume) or the state JSON envelope (inspection). Source is
    // null only for a hash-only token inspected without a supplied
    // source; Sequences is then empty and the instruction index
    // cannot be bounds-checked against the program. Tape is the
    // full tape for a resume decode and the stored trimmed tape
    // for an inspection decode (which never expands it to
    // TapeLength, so a mostly-zero tape cannot amplify a small
    // token into a large allocation or response).
    internal sealed record DecodedStateToken(
        string? Source,
        bool SourceEmbedded,
        string? SourceHashHex,
        BrainfuckOptions Options,
        ReadOnlyMemory<BrainfuckSequence> Sequences,
        long SequencesIndex,
        int StackIndex,
        long Steps,
        long InputConsumed,
        int LastCommandCode,
        bool InputClosed,
        byte[] Tape,
        int TapeLength);

    // Shared decode core. A resume decode (forInspection: false)
    // requires a continuable state: the source resolved (embedded,
    // or supplied and hash-checked) and a next instruction. An
    // inspection decode is read-only and accepts more of what a
    // token can carry: a hash-only token without the source (the
    // envelope then reports the hash instead) and a completed state
    // whose instruction index is at the end of the program.
    internal static bool TryDecodeCore(
        string token,
        string? suppliedSource,
        BrainfuckStateTokenSyntaxPolicy syntaxPolicy,
        int maxSourceLength,
        bool forInspection,
        CancellationToken cancellationToken,
        out DecodedStateToken? decoded,
        out string error)
    {
        decoded = null;
        error = string.Empty;
        if (!StateTokenFormat.TryDecode(
                token,
                StateTokenLanguage.Brainfuck,
                out var payload,
                out var sourceEmbedded,
                out _,
                out var formatError))
        {
            error = formatError switch
            {
                StateTokenError.VersionMismatch => "The state token version is not supported.",
                StateTokenError.LanguageMismatch => "The state token is for a different language.",
                StateTokenError.LimitExceeded => "The state token exceeds the size limit.",
                _ => "The state token is malformed.",
            };
            return false;
        }

        // The cap applies to a supplied source before it is hashed
        // or compared, so an over-length source is rejected without
        // encoding it in full.
        if (suppliedSource is not null && suppliedSource.Length > maxSourceLength)
        {
            error = "The state token exceeds the size limit.";
            return false;
        }

        var reader = new StateTokenPayloadReader(payload);
        string? source;
        string? sourceHashHex = null;
        if (sourceEmbedded)
        {
            if (!reader.TryReadString(out var embeddedSource))
            {
                error = "The state token is malformed.";
                return false;
            }
            if (suppliedSource is not null && suppliedSource != embeddedSource)
            {
                error = "source does not match the source embedded in the state token.";
                return false;
            }
            source = embeddedSource;
        }
        else
        {
            if (!reader.TryReadBytes(out var hash) || hash.Length != SourceHashLength)
            {
                error = "The state token is malformed.";
                return false;
            }
            sourceHashHex = Convert.ToHexStringLower(hash);
            if (suppliedSource is null)
            {
                if (!forInspection)
                {
                    error = "source is required because the state token does not embed it.";
                    return false;
                }
                source = null;
            }
            else
            {
                if (!CryptographicOperations.FixedTimeEquals(hash, SourceHash(suppliedSource)))
                {
                    error = "source does not match the state token.";
                    return false;
                }
                source = suppliedSource;
            }
        }
        if (source is not null && source.Length > maxSourceLength)
        {
            error = "The state token exceeds the size limit.";
            return false;
        }
        if (!TryReadSyntax(reader, out var options))
        {
            error = "The state token is malformed.";
            return false;
        }
        if (syntaxPolicy == BrainfuckStateTokenSyntaxPolicy.DefaultOnly
            && options != new BrainfuckOptions())
        {
            error = "The state token uses a custom syntax, which is not supported.";
            return false;
        }
        if (syntaxPolicy == BrainfuckStateTokenSyntaxPolicy.AlphabetOnly
            && IsLegacySyntax(options))
        {
            error = "The state token uses a legacy syntax with a disabled or duplicate command token, which is not supported.";
            return false;
        }
        if (!reader.TryReadSigned(out var sequencesIndex)
            || !reader.TryReadSigned(out var stackIndex)
            || !reader.TryReadSigned(out var steps)
            || !reader.TryReadSigned(out var inputConsumed)
            || !reader.TryReadSigned(out var lastCommandCode)
            || !reader.TryReadSigned(out var tapeLength)
            || !reader.TryReadUnsigned(out var inputClosed)
            || !reader.TryReadBytes(out var tape)
            || !reader.AtEnd)
        {
            error = "The state token is malformed.";
            return false;
        }

        // Inspection only bounds the instruction index against the
        // program length, so it counts instructions without
        // materializing them; resume keeps the parsed program. The
        // parse observes cancellation either way, so a crafted
        // long-token syntax cannot make a host tokenize unboundedly
        // past its own cancellation.
        var sequences = ReadOnlyMemory<BrainfuckSequence>.Empty;
        var sequencesLength = 0;
        if (source is not null)
        {
            var parsed = new BrainfuckSequenceEnumerable(
                source, options, cancellationToken);
            if (forInspection)
            {
                foreach (var _ in parsed)
                    sequencesLength++;
            }
            else
            {
                sequences = parsed
                    .Select(static v => v.Sequence)
                    .ToArray()
                    .AsMemory();
                sequencesLength = sequences.Length;
            }
        }
        // A continuable state always has a next instruction, a pointer
        // inside the tape, and a trimmed tape no longer than the full
        // tape; anything else was not issued by TryIssue. Inspection
        // additionally accepts the completed index at the end of the
        // program, and a hash-only token inspected without its source
        // has no program to bound the index against.
        var indexOutOfRange = source is not null && (forInspection
            ? sequencesIndex > sequencesLength
            : sequencesIndex >= sequencesLength);
        if (sequencesIndex < 0
            || indexOutOfRange
            || tapeLength < 1 || tapeLength > MaxTapeLength
            || stackIndex < 0 || stackIndex >= tapeLength
            || tape.Length > tapeLength
            || steps < 0 || steps > MaxCumulativeCount
            || inputConsumed < 0 || inputConsumed > MaxCumulativeCount
            || lastCommandCode < -1 || lastCommandCode > (int)BrainfuckSequence.End
            || inputClosed > 1)
        {
            error = "The state token is malformed.";
            return false;
        }

        byte[] decodedTape;
        if (forInspection)
        {
            decodedTape = tape;
        }
        else
        {
            decodedTape = new byte[(int)tapeLength];
            tape.CopyTo(decodedTape, 0);
        }
        decoded = new DecodedStateToken(
            source, sourceEmbedded, sourceHashHex, options, sequences,
            sequencesIndex, (int)stackIndex, steps, inputConsumed,
            (int)lastCommandCode, inputClosed == 1, decodedTape,
            (int)tapeLength);
        return true;
    }

    // A legacy syntax disables a command (empty token) or gives two
    // commands the same token; neither form is an alphabet
    // (BrainfuckAlphabet.Create rejects both), so hosts that only
    // speak alphabets reject such tokens instead of resuming them.
    static bool IsLegacySyntax(BrainfuckOptions options)
    {
        var syntax = SyntaxStrings(options);
        for (var i = 0; i < syntax.Length; i++)
        {
            if (syntax[i].Length == 0)
                return true;
            for (var j = i + 1; j < syntax.Length; j++)
                if (syntax[i] == syntax[j])
                    return true;
        }
        return false;
    }

    // Reads the custom-syntax flag and, when set, the eight syntax
    // strings in BrainfuckOptions order. A stored syntax must be a
    // valid non-default syntax: TryIssue omits the default syntax, so
    // storing it explicitly is not a token TryIssue would emit.
    static bool TryReadSyntax(StateTokenPayloadReader reader, out BrainfuckOptions options)
    {
        options = new BrainfuckOptions();
        if (!reader.TryReadUnsigned(out var customSyntax) || customSyntax > 1)
            return false;
        if (customSyntax == 0)
            return true;
        var syntax = new string[8];
        for (var i = 0; i < syntax.Length; i++)
        {
            if (!reader.TryReadString(out syntax[i]))
                return false;
        }
        if (!IsValidSyntax(syntax) || IsDefaultSyntax(syntax))
            return false;
        options = new BrainfuckOptions(
            syntax[0], syntax[1], syntax[2], syntax[3],
            syntax[4], syntax[5], syntax[6], syntax[7]);
        return true;
    }

    static string[] SyntaxStrings(BrainfuckOptions options) =>
    [
        options.IncrementPointer ?? string.Empty,
        options.DecrementPointer ?? string.Empty,
        options.IncrementCurrent ?? string.Empty,
        options.DecrementCurrent ?? string.Empty,
        options.Output ?? string.Empty,
        options.Input ?? string.Empty,
        options.Begin ?? string.Empty,
        options.End ?? string.Empty,
    ];

    static bool IsDefaultSyntax(string[] syntax) => syntax.SequenceEqual(
    [
        BrainfuckOptionsDefault.IncrementPointer,
        BrainfuckOptionsDefault.DecrementPointer,
        BrainfuckOptionsDefault.IncrementCurrent,
        BrainfuckOptionsDefault.DecrementCurrent,
        BrainfuckOptionsDefault.Output,
        BrainfuckOptionsDefault.Input,
        BrainfuckOptionsDefault.Begin,
        BrainfuckOptionsDefault.End,
    ]);

    // The parser itself imposes no syntax constraints beyond treating
    // an empty string as a disabled command (duplicates and prefixes
    // resolve deterministically by length, then declaration order),
    // so token validation only adds the storage limits: a per-string
    // length cap, bounding re-parse cost on decode, and well-formed
    // UTF-16, which UTF-8 storage can round-trip exactly.
    static bool IsValidSyntax(string[] syntax)
    {
        foreach (var syntaxString in syntax)
        {
            if (syntaxString.Length > MaxSyntaxLength || HasUnpairedSurrogate(syntaxString))
                return false;
        }
        return true;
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

    static byte[] SourceHash(string source)
        => SHA256.HashData(Encoding.UTF8.GetBytes(source)).AsSpan(0, SourceHashLength).ToArray();
}

#endif
