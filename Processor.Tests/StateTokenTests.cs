#if NET10_0_OR_GREATER
using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using Esolang.Processor;

namespace Esolang.Brainfuck.Processor.Tests;

public class StateTokenTests
{
    // The shared envelope codec (StateTokenFormat / StateTokenBase58 /
    // StateTokenPayloadWriter / Reader) lives in
    // Esolang.Processor.Abstractions and is tested there; these tests
    // cover the Brainfuck payload carried inside it.

    [Test]
    public async Task BrainfuckToken_ValidPayload_DecodesSnapshot()
    {
        var token = CraftBrainfuckToken(source: "++>+.", sequencesIndex: 3, stackIndex: 1,
            steps: 42, inputConsumed: 7, lastCommandCode: 0, tapeLength: 2, tape: [2, 1]);
        await Assert.That(BrainfuckStateToken.TryDecode(token, null, out var snapshot, out _)).IsTrue();
        var decoded = snapshot ?? throw new InvalidOperationException("snapshot missing");
        await Assert.That(decoded.Source).IsEqualTo("++>+.");
        await Assert.That(decoded.Options).IsEqualTo(new BrainfuckOptions());
        await Assert.That(decoded.Steps).IsEqualTo(42);
        await Assert.That(decoded.InputConsumed).IsEqualTo(7);
        await Assert.That(decoded.LastCommandCode).IsEqualTo(0);
        await Assert.That(decoded.Context.SequencesIndex).IsEqualTo(3);
        await Assert.That(decoded.Context.StackIndex).IsEqualTo(1);
        await Assert.That(decoded.Context.Stack.SequenceEqual(new byte[] { 2, 1 })).IsTrue();
        await Assert.That(decoded.InputClosed).IsFalse();
    }

    [Test]
    public async Task BrainfuckToken_PreAbstractionsCodecTokens_StillDecode()
    {
        // Format-version-1 tokens issued by the replicated codec this
        // repository carried before the envelope moved to
        // Esolang.Processor.Abstractions (4.0.0-alpha.3). The wire
        // format did not change, so they must keep decoding to the
        // same snapshots.
        await Assert.That(BrainfuckStateToken.TryDecode(
            "MbRsJQUr8TZ7dK3UHsmVyME29AmWeKDzzwYqVaZSmdNes", null,
            out var embedded, out _)).IsTrue();
        var embeddedSnapshot = embedded ?? throw new InvalidOperationException("snapshot missing");
        await Assert.That(embeddedSnapshot.Source).IsEqualTo("+++[>++<-]>.");
        await Assert.That(embeddedSnapshot.Options).IsEqualTo(new BrainfuckOptions());
        await Assert.That(embeddedSnapshot.Steps).IsEqualTo(17);
        await Assert.That(embeddedSnapshot.InputConsumed).IsEqualTo(0);
        await Assert.That(embeddedSnapshot.LastCommandCode).IsEqualTo(3);
        await Assert.That(embeddedSnapshot.InputClosed).IsFalse();
        await Assert.That(embeddedSnapshot.Context.SequencesIndex).IsEqualTo(4);
        await Assert.That(embeddedSnapshot.Context.StackIndex).IsEqualTo(1);
        await Assert.That(embeddedSnapshot.Context.Stack.SequenceEqual(new byte[] { 0, 6, 0, 0 })).IsTrue();

        // Hash-only token carrying a custom syntax in full.
        await Assert.That(BrainfuckStateToken.TryDecode(
            "He9Jiya8mYXPhqgfsJdLZpUcsLAwjRnFsUJfTXe8ve17UnmGrdPDMvoWqvYPQW1vemxGGF2",
            "ababa", out var custom, out _)).IsTrue();
        var customSnapshot = custom ?? throw new InvalidOperationException("snapshot missing");
        await Assert.That(customSnapshot.Options).IsEqualTo(new BrainfuckOptions(
            "a", "b", "c", "d", "e", "f", "g", "h"));
        await Assert.That(customSnapshot.Source).IsEqualTo("ababa");
        await Assert.That(customSnapshot.Steps).IsEqualTo(2);
        await Assert.That(customSnapshot.InputConsumed).IsEqualTo(1);
        await Assert.That(customSnapshot.LastCommandCode).IsEqualTo(-1);
        await Assert.That(customSnapshot.InputClosed).IsFalse();
        await Assert.That(customSnapshot.Context.SequencesIndex).IsEqualTo(2);
        await Assert.That(customSnapshot.Context.StackIndex).IsEqualTo(0);
        await Assert.That(customSnapshot.Context.Stack.SequenceEqual(new byte[] { 2 })).IsTrue();

        // Brotli-compressed token (5,000 tape cells of 7): the old
        // codec compressed at Brotli quality 6, the shared codec at
        // a higher quality for this size, so newly issued tokens for
        // the same state may differ as strings while old ones still
        // decode.
        await Assert.That(BrainfuckStateToken.TryDecode(
            "nGHQH1S27nuhrLcns1UNT4BzJXR38yug58tcAM8q9fCLiFYAkkYtx", null,
            out var brotli, out _)).IsTrue();
        var brotliSnapshot = brotli ?? throw new InvalidOperationException("snapshot missing");
        await Assert.That(brotliSnapshot.Source).IsEqualTo("+");
        await Assert.That(brotliSnapshot.Options).IsEqualTo(new BrainfuckOptions());
        await Assert.That(brotliSnapshot.Steps).IsEqualTo(123456);
        await Assert.That(brotliSnapshot.InputConsumed).IsEqualTo(0);
        await Assert.That(brotliSnapshot.LastCommandCode).IsEqualTo(3);
        await Assert.That(brotliSnapshot.InputClosed).IsFalse();
        await Assert.That(brotliSnapshot.Context.SequencesIndex).IsEqualTo(0);
        await Assert.That(brotliSnapshot.Context.StackIndex).IsEqualTo(4999);
        await Assert.That(brotliSnapshot.Context.Stack.Length).IsEqualTo(5000);
        await Assert.That(brotliSnapshot.Context.Stack.All(cell => cell == 7)).IsTrue();

        // Raw-Deflate-compressed token with the input closed: a
        // 201-character repetitive embedded source (50 x "abcd" plus
        // "+") at the initial state.
        await Assert.That(BrainfuckStateToken.TryDecode(
            "iMbLP8SeHCf48rXfwXUzdoULbijDiNyXhfNq4Q", null,
            out var deflate, out _)).IsTrue();
        var deflateSnapshot = deflate ?? throw new InvalidOperationException("snapshot missing");
        await Assert.That(deflateSnapshot.Source)
            .IsEqualTo(string.Concat(Enumerable.Repeat("abcd", 50)) + "+");
        await Assert.That(deflateSnapshot.Options).IsEqualTo(new BrainfuckOptions());
        await Assert.That(deflateSnapshot.Steps).IsEqualTo(0);
        await Assert.That(deflateSnapshot.InputConsumed).IsEqualTo(0);
        await Assert.That(deflateSnapshot.LastCommandCode).IsEqualTo(-1);
        await Assert.That(deflateSnapshot.InputClosed).IsTrue();
        await Assert.That(deflateSnapshot.Context.SequencesIndex).IsEqualTo(0);
        await Assert.That(deflateSnapshot.Context.StackIndex).IsEqualTo(0);
        await Assert.That(deflateSnapshot.Context.Stack.SequenceEqual(new byte[] { 1, 0 })).IsTrue();
    }

    [Test]
    public async Task BrainfuckToken_TruncatedPayloads_AreMalformed()
    {
        // Cut the payload after each successive field.
        for (var fields = 0; fields <= 9; fields++)
        {
            var writer = new StateTokenPayloadWriter();
            if (fields >= 1) writer.WriteString("++");
            if (fields >= 2) writer.WriteUnsigned(0); // default syntax
            if (fields >= 3) writer.WriteSigned(0);
            if (fields >= 4) writer.WriteSigned(0);
            if (fields >= 5) writer.WriteSigned(0);
            if (fields >= 6) writer.WriteSigned(0);
            if (fields >= 7) writer.WriteSigned(-1);
            if (fields >= 8) writer.WriteSigned(1);
            if (fields >= 9) writer.WriteUnsigned(0);
            // The tape field is always missing in this loop.
            var token = StateTokenFormat.Encode(StateTokenLanguage.Brainfuck, sourceEmbedded: true, writer.ToArray());
            await Assert.That(BrainfuckStateToken.TryDecode(token, null, out _, out var error)).IsFalse();
            await Assert.That(error).Contains("malformed");
        }

        // Trailing surplus byte after a complete payload.
        var complete = new StateTokenPayloadWriter();
        complete.WriteString("++");
        complete.WriteUnsigned(0); // default syntax
        complete.WriteSigned(0);
        complete.WriteSigned(0);
        complete.WriteSigned(0);
        complete.WriteSigned(0);
        complete.WriteSigned(-1);
        complete.WriteSigned(1);
        complete.WriteUnsigned(0);
        complete.WriteBytes([0]);
        var trailing = StateTokenFormat.Encode(
            StateTokenLanguage.Brainfuck, sourceEmbedded: true, [.. complete.ToArray(), 0x2A]);
        await Assert.That(BrainfuckStateToken.TryDecode(trailing, null, out _, out var trailingError)).IsFalse();
        await Assert.That(trailingError).Contains("malformed");
    }

    [Test]
    public async Task BrainfuckToken_OutOfRangeFields_AreMalformed()
    {
        var cases = new[]
        {
            CraftBrainfuckToken(sequencesIndex: -1),
            CraftBrainfuckToken(sequencesIndex: 2), // completed state, never issued
            CraftBrainfuckToken(tapeLength: 0),
            CraftBrainfuckToken(tapeLength: BrainfuckStateToken.MaxTapeLength + 1L),
            CraftBrainfuckToken(stackIndex: -1),
            CraftBrainfuckToken(stackIndex: 1), // pointer outside tapeLength 1
            CraftBrainfuckToken(tapeLength: 1, tape: [1, 2]), // trimmed longer than full
            CraftBrainfuckToken(steps: -1),
            CraftBrainfuckToken(steps: BrainfuckStateToken.MaxCumulativeCount + 1),
            CraftBrainfuckToken(inputConsumed: -1),
            CraftBrainfuckToken(inputConsumed: BrainfuckStateToken.MaxCumulativeCount + 1),
            CraftBrainfuckToken(lastCommandCode: -2),
            CraftBrainfuckToken(lastCommandCode: 9),
            CraftBrainfuckToken(inputClosed: 2),
        };
        foreach (var token in cases)
        {
            await Assert.That(BrainfuckStateToken.TryDecode(token, null, out _, out var error)).IsFalse();
            await Assert.That(error).Contains("malformed");
        }
    }

    [Test]
    public async Task BrainfuckToken_SourceResolutionErrors()
    {
        // Hash field of the wrong length.
        var badHash = new StateTokenPayloadWriter();
        badHash.WriteBytes([1, 2, 3]);
        var badHashToken = StateTokenFormat.Encode(StateTokenLanguage.Brainfuck, sourceEmbedded: false, badHash.ToArray());
        await Assert.That(BrainfuckStateToken.TryDecode(badHashToken, "++", out _, out var badHashError)).IsFalse();
        await Assert.That(badHashError).Contains("malformed");

        // Version mismatch and size limit surface distinctly.
        var versionToken = CraftToken((byte)'E', (byte)'S', 2, 1, 0, [1]);
        await Assert.That(BrainfuckStateToken.TryDecode(versionToken, null, out _, out var versionError)).IsFalse();
        await Assert.That(versionError).Contains("version");

        var huge = new string('1', StateTokenFormat.MaxTokenLength + 1);
        await Assert.That(BrainfuckStateToken.TryDecode(huge, null, out _, out var hugeError)).IsFalse();
        await Assert.That(hugeError).Contains("size limit");
    }

    [Test]
    public async Task BrainfuckToken_TryIssueLimits()
    {
        var sequences = new BrainfuckSequence[] { BrainfuckSequence.IncrementCurrent }.AsMemory();

        // Payload itself over the expanded-payload limit (dense tape
        // plus a maximum-length embedded source).
        var denseTape = new byte[16_000_000];
        Array.Fill(denseTape, (byte)1);
        var denseContext = new Processor.BrainfuckContext(
            sequences, ImmutableArray.Create(denseTape), 0, 0);
        await Assert.That(BrainfuckStateToken.TryIssue(
            new string('+', 1_000_000), denseContext, 1, 0, 3,
            inputClosed: false, includeSource: true,
            out var denseToken, out var denseReason)).IsFalse();
        await Assert.That(denseToken).IsNull();
        await Assert.That(denseReason ?? string.Empty).Contains("too large");

        // Tape past the tape-length cap, and pointer outside the tape:
        // reported unavailable instead of issuing an unresumable token.
        var longTapeContext = new Processor.BrainfuckContext(
            sequences,
            ImmutableArray.Create(new byte[BrainfuckStateToken.MaxTapeLength + 1]),
            0, 0);
        await Assert.That(BrainfuckStateToken.TryIssue(
            "+", longTapeContext, 1, 0, 3, inputClosed: false, includeSource: false,
            out var longTapeToken, out var longTapeReason)).IsFalse();
        await Assert.That(longTapeToken).IsNull();
        await Assert.That(longTapeReason ?? string.Empty).Contains("limits");

        foreach (var stackIndex in new[] { -1, 5 })
        {
            var badPointerContext = new Processor.BrainfuckContext(
                sequences, [0], 0, stackIndex);
            await Assert.That(BrainfuckStateToken.TryIssue(
                "+", badPointerContext, 1, 0, 3, inputClosed: false, includeSource: false,
                out var badPointerToken, out var badPointerReason)).IsFalse();
            await Assert.That(badPointerToken).IsNull();
            await Assert.That(badPointerReason ?? string.Empty).Contains("limits");
        }

        // Payload fits, but the encoded token exceeds the token limit.
        var randomTape = new byte[800_000];
        new Random(1234).NextBytes(randomTape);
        var randomContext = new Processor.BrainfuckContext(
            sequences, ImmutableArray.Create(randomTape), 0, 0);
        await Assert.That(BrainfuckStateToken.TryIssue(
            "+", randomContext, 1, 0, 3, inputClosed: false, includeSource: false,
            out var randomToken, out var randomReason)).IsFalse();
        await Assert.That(randomToken).IsNull();
        await Assert.That(randomReason ?? string.Empty).Contains("too large");
    }

    [Test]
    public async Task BrainfuckToken_HashOnlyPayload_DecodesWithSource()
    {
        var writer = new StateTokenPayloadWriter();
        writer.WriteBytes(SourceHashPrefix("++"));
        writer.WriteUnsigned(0); // default syntax
        writer.WriteSigned(1);
        writer.WriteSigned(0);
        writer.WriteSigned(5);
        writer.WriteSigned(0);
        writer.WriteSigned(3);
        writer.WriteSigned(1);
        writer.WriteUnsigned(1);
        writer.WriteBytes([2]);
        var token = StateTokenFormat.Encode(StateTokenLanguage.Brainfuck, sourceEmbedded: false, writer.ToArray());

        await Assert.That(BrainfuckStateToken.TryDecode(token, "++", out var snapshot, out _)).IsTrue();
        var decoded = snapshot ?? throw new InvalidOperationException("snapshot missing");
        await Assert.That(decoded.Source).IsEqualTo("++");
        await Assert.That(decoded.Steps).IsEqualTo(5);
        await Assert.That(decoded.InputClosed).IsTrue();

        await Assert.That(BrainfuckStateToken.TryDecode(token, null, out _, out var missingError)).IsFalse();
        await Assert.That(missingError).Contains("source is required");
        await Assert.That(BrainfuckStateToken.TryDecode(token, "+-", out _, out var mismatchError)).IsFalse();
        await Assert.That(mismatchError).Contains("does not match");
    }

    // ---------- custom syntax ----------

    static BrainfuckOptions CustomOptions() => new(
        IncrementPointer: "右",
        DecrementPointer: "左",
        IncrementCurrent: "増",
        DecrementCurrent: "減",
        Output: "出",
        Input: "入",
        Begin: "始",
        End: "終");

    static Processor.BrainfuckContext ContextFor(
        string source, BrainfuckOptions options, int sequencesIndex, byte[] tape, int stackIndex = 0)
        => new(
            new BrainfuckSequenceEnumerable(source, options)
                .Select(static v => v.Sequence).ToArray().AsMemory(),
            ImmutableArray.Create(tape), sequencesIndex, stackIndex);

    [Test]
    public async Task BrainfuckToken_CustomSyntax_EmbeddedSourceRoundTrips()
    {
        var options = CustomOptions();
        const string source = "増増右増出";
        var context = ContextFor(source, options, sequencesIndex: 3, tape: [2, 1], stackIndex: 1);
        await Assert.That(BrainfuckStateToken.TryIssue(
            source, options, context, steps: 3, inputConsumed: 0, lastCommandCode: 1,
            inputClosed: false, includeSource: true,
            out var token, out var reason)).IsTrue();
        await Assert.That(reason).IsNull();

        await Assert.That(BrainfuckStateToken.TryDecode(
            token!, null, out var snapshot, out _)).IsTrue();
        var decoded = snapshot ?? throw new InvalidOperationException("snapshot missing");
        await Assert.That(decoded.Source).IsEqualTo(source);
        await Assert.That(decoded.Options).IsEqualTo(options);
        // Re-parsed with the stored syntax, not the default syntax
        // (under which the whole source would be one comment).
        await Assert.That(decoded.Context.Sequences.ToArray()).IsEquivalentTo(
        [
            BrainfuckSequence.IncrementCurrent,
            BrainfuckSequence.IncrementCurrent,
            BrainfuckSequence.IncrementPointer,
            BrainfuckSequence.IncrementCurrent,
            BrainfuckSequence.Output,
        ]);
        await Assert.That(decoded.Context.SequencesIndex).IsEqualTo(3);
        await Assert.That(decoded.Context.Stack.SequenceEqual(new byte[] { 2, 1 })).IsTrue();
    }

    [Test]
    public async Task BrainfuckToken_CustomSyntax_HashOnlyStillStoresSyntax()
    {
        var options = CustomOptions();
        const string source = "増増右増出";
        var context = ContextFor(source, options, sequencesIndex: 3, tape: [2, 1], stackIndex: 1);
        await Assert.That(BrainfuckStateToken.TryIssue(
            source, options, context, steps: 3, inputConsumed: 0, lastCommandCode: 1,
            inputClosed: false, includeSource: false,
            out var token, out _)).IsTrue();

        // Only the source must be supplied again; the syntax comes
        // from the token even though the source is hash-only.
        await Assert.That(BrainfuckStateToken.TryDecode(
            token!, null, out _, out var missingError)).IsFalse();
        await Assert.That(missingError).Contains("source is required");
        await Assert.That(BrainfuckStateToken.TryDecode(
            token!, "増増右増入", out _, out var mismatchError)).IsFalse();
        await Assert.That(mismatchError).Contains("does not match");

        await Assert.That(BrainfuckStateToken.TryDecode(
            token!, source, out var snapshot, out _)).IsTrue();
        var decoded = snapshot ?? throw new InvalidOperationException("snapshot missing");
        await Assert.That(decoded.Options).IsEqualTo(options);
        await Assert.That(decoded.Context.SequencesIndex).IsEqualTo(3);
        await Assert.That(decoded.Context.Sequences.Span[3])
            .IsEqualTo(BrainfuckSequence.IncrementCurrent);
    }

    [Test]
    public async Task BrainfuckToken_DefaultSyntax_IsOmittedFromPayload()
    {
        var context = ContextFor("++", new BrainfuckOptions(), sequencesIndex: 1, tape: [1]);
        await Assert.That(BrainfuckStateToken.TryIssue(
            "++", new BrainfuckOptions(), context, steps: 1, inputConsumed: 0,
            lastCommandCode: 3, inputClosed: false, includeSource: true,
            out var token, out _)).IsTrue();

        // Payload shape: source, syntax flag 0 (no strings follow),
        // then the machine-state fields.
        await Assert.That(StateTokenFormat.TryDecode(
            token!, StateTokenLanguage.Brainfuck, out var payload, out var embedded, out _, out _)).IsTrue();
        await Assert.That(embedded).IsTrue();
        var reader = new StateTokenPayloadReader(payload);
        await Assert.That(reader.TryReadString(out var source) && source == "++").IsTrue();
        await Assert.That(reader.TryReadUnsigned(out var syntaxFlag) && syntaxFlag == 0).IsTrue();
        await Assert.That(reader.TryReadSigned(out var sequencesIndex) && sequencesIndex == 1).IsTrue();
    }

    [Test]
    public async Task BrainfuckToken_EmptyDuplicateAndNullSyntax_RoundTripsLikeParser()
    {
        // Empty disables a command, duplicates resolve in parser
        // declaration order, and null (as the CLI binder produces for
        // --syntax-no-use-default-value) normalizes to empty.
        var options = new BrainfuckOptions(
            IncrementPointer: "x",
            DecrementPointer: null!,
            IncrementCurrent: "x",
            DecrementCurrent: string.Empty,
            Output: null!,
            Input: string.Empty,
            Begin: null!,
            End: string.Empty);
        var context = ContextFor("xx", options, sequencesIndex: 1, tape: [0]);
        await Assert.That(BrainfuckStateToken.TryIssue(
            "xx", options, context, steps: 1, inputConsumed: 0, lastCommandCode: 1,
            inputClosed: false, includeSource: true,
            out var token, out _)).IsTrue();

        await Assert.That(BrainfuckStateToken.TryDecode(
            token!, null, out var snapshot, out _)).IsTrue();
        var decoded = snapshot ?? throw new InvalidOperationException("snapshot missing");
        await Assert.That(decoded.Options.IncrementPointer).IsEqualTo("x");
        await Assert.That(decoded.Options.IncrementCurrent).IsEqualTo("x");
        await Assert.That(decoded.Options.DecrementPointer).IsEqualTo(string.Empty);
        await Assert.That(decoded.Options.Output).IsEqualTo(string.Empty);
        await Assert.That(decoded.Options.Begin).IsEqualTo(string.Empty);
        await Assert.That(decoded.Context.Sequences.ToArray()).IsEquivalentTo(
        [
            BrainfuckSequence.IncrementPointer,
            BrainfuckSequence.IncrementPointer,
        ]);
    }

    [Test]
    public async Task BrainfuckToken_SyntaxValidationLimits()
    {
        // A syntax string at the length cap is stored; past it, and
        // unpaired surrogates (which UTF-8 cannot round-trip), are
        // reported unavailable instead of issuing an unresumable token.
        var atCap = new string('a', BrainfuckStateToken.MaxSyntaxLength);
        var atCapOptions = new BrainfuckOptions(IncrementCurrent: atCap);
        var atCapContext = ContextFor(atCap + atCap, atCapOptions, sequencesIndex: 1, tape: [1]);
        await Assert.That(BrainfuckStateToken.TryIssue(
            atCap + atCap, atCapOptions, atCapContext, steps: 1, inputConsumed: 0,
            lastCommandCode: 3, inputClosed: false, includeSource: true,
            out var atCapToken, out _)).IsTrue();
        await Assert.That(BrainfuckStateToken.TryDecode(
            atCapToken!, null, out var atCapSnapshot, out _)).IsTrue();
        await Assert.That(atCapSnapshot!.Options.IncrementCurrent).IsEqualTo(atCap);

        var context = ContextFor("++", new BrainfuckOptions(), sequencesIndex: 1, tape: [1]);
        foreach (var invalid in new[]
        {
            new BrainfuckOptions(IncrementCurrent: new string('a', BrainfuckStateToken.MaxSyntaxLength + 1)),
            new BrainfuckOptions(IncrementCurrent: "\uD800"),
            new BrainfuckOptions(IncrementCurrent: "\uDC00"),
            new BrainfuckOptions(IncrementCurrent: "a\uD800b"),
            new BrainfuckOptions(IncrementCurrent: "\uD800\uD800"),
            new BrainfuckOptions(IncrementCurrent: "\uDC00\uD800"),
            new BrainfuckOptions(IncrementCurrent: "\U0001F600\uD800"),
        })
        {
            await Assert.That(BrainfuckStateToken.TryIssue(
                "++", invalid, context, steps: 1, inputConsumed: 0, lastCommandCode: 3,
                inputClosed: false, includeSource: true,
                out var invalidToken, out var invalidReason)).IsFalse();
            await Assert.That(invalidToken).IsNull();
            await Assert.That(invalidReason ?? string.Empty).Contains("syntax");
        }

        // A valid surrogate pair round-trips.
        var pairOptions = new BrainfuckOptions(IncrementCurrent: "\U0001F600");
        var pairContext = ContextFor("\U0001F600\U0001F600", pairOptions, sequencesIndex: 1, tape: [1]);
        await Assert.That(BrainfuckStateToken.TryIssue(
            "\U0001F600\U0001F600", pairOptions, pairContext, steps: 1, inputConsumed: 0,
            lastCommandCode: 3, inputClosed: false, includeSource: true,
            out var pairToken, out _)).IsTrue();
        await Assert.That(BrainfuckStateToken.TryDecode(
            pairToken!, null, out var pairSnapshot, out _)).IsTrue();
        await Assert.That(pairSnapshot!.Options.IncrementCurrent).IsEqualTo("\U0001F600");
    }

    [Test]
    public async Task BrainfuckToken_MalformedSyntaxPayloads_AreRejected()
    {
        // Unknown syntax flag value.
        await Assert.That(BrainfuckStateToken.TryDecode(
            CraftSyntaxToken(syntaxFlag: 2), null, out _, out var flagError)).IsFalse();
        await Assert.That(flagError).Contains("malformed");

        // Custom flag but truncated before all eight strings: the
        // payload ends inside the syntax, with no machine-state
        // fields after it to be misread as further syntax strings.
        var truncatedWriter = new StateTokenPayloadWriter();
        truncatedWriter.WriteString("++");
        truncatedWriter.WriteUnsigned(1);
        truncatedWriter.WriteString("a");
        truncatedWriter.WriteString("b");
        var truncatedToken = StateTokenFormat.Encode(
            StateTokenLanguage.Brainfuck, sourceEmbedded: true, truncatedWriter.ToArray());
        await Assert.That(BrainfuckStateToken.TryDecode(
            truncatedToken, null, out _, out var truncatedError)).IsFalse();
        await Assert.That(truncatedError).Contains("malformed");

        // Custom flag storing the default syntax explicitly is not a
        // token TryIssue emits (the default is omitted).
        await Assert.That(BrainfuckStateToken.TryDecode(
            CraftSyntaxToken(syntaxFlag: 1, syntax: [">", "<", "+", "-", ".", ",", "[", "]"]),
            null, out _, out var defaultError)).IsFalse();
        await Assert.That(defaultError).Contains("malformed");

        // Stored syntax past the length cap.
        await Assert.That(BrainfuckStateToken.TryDecode(
            CraftSyntaxToken(
                syntaxFlag: 1,
                syntax: [new string('a', BrainfuckStateToken.MaxSyntaxLength + 1), "", "", "", "", "", "", ""]),
            null, out _, out var longError)).IsFalse();
        await Assert.That(longError).Contains("malformed");
    }

    static string CraftSyntaxToken(ulong syntaxFlag, string[]? syntax = null)
    {
        var writer = new StateTokenPayloadWriter();
        writer.WriteString("++");
        writer.WriteUnsigned(syntaxFlag);
        foreach (var syntaxString in syntax ?? [])
            writer.WriteString(syntaxString);
        writer.WriteSigned(0);
        writer.WriteSigned(0);
        writer.WriteSigned(0);
        writer.WriteSigned(0);
        writer.WriteSigned(-1);
        writer.WriteSigned(1);
        writer.WriteUnsigned(0);
        writer.WriteBytes([0]);
        return StateTokenFormat.Encode(StateTokenLanguage.Brainfuck, sourceEmbedded: true, writer.ToArray());
    }

    [Test]
    public async Task BrainfuckToken_ConstrainedDecode_RejectsBeforeReparse()
    {
        var options = CustomOptions();
        const string source = "増増右増出";
        var context = ContextFor(source, options, sequencesIndex: 3, tape: [2, 1], stackIndex: 1);
        await Assert.That(BrainfuckStateToken.TryIssue(
            source, options, context, steps: 3, inputConsumed: 0, lastCommandCode: 1,
            inputClosed: false, includeSource: true,
            out var customToken, out _)).IsTrue();

        await Assert.That(BrainfuckStateToken.TryDecode(
            customToken!, null, allowCustomSyntax: false, maxSourceLength: 100,
            out var rejected, out var customError)).IsFalse();
        await Assert.That(rejected).IsNull();
        await Assert.That(customError).Contains("custom syntax");

        await Assert.That(BrainfuckStateToken.TryDecode(
            customToken!, null, allowCustomSyntax: true, maxSourceLength: 4,
            out _, out var lengthError)).IsFalse();
        await Assert.That(lengthError).Contains("size limit");

        // The default syntax decodes under the same constraints.
        var defaultContext = ContextFor("++", new BrainfuckOptions(), sequencesIndex: 1, tape: [1]);
        await Assert.That(BrainfuckStateToken.TryIssue(
            "++", new BrainfuckOptions(), defaultContext, steps: 1, inputConsumed: 0,
            lastCommandCode: 3, inputClosed: false, includeSource: true,
            out var defaultToken, out _)).IsTrue();
        await Assert.That(BrainfuckStateToken.TryDecode(
            defaultToken!, null, allowCustomSyntax: false, maxSourceLength: 2,
            out var snapshot, out _)).IsTrue();
        await Assert.That(snapshot!.Options).IsEqualTo(new BrainfuckOptions());
    }

    // ---------- helpers ----------

    static string CraftToken(byte magic0, byte magic1, byte version, byte language, byte flags, byte[] payload)
    {
        var bytes = new byte[5 + payload.Length + 4];
        bytes[0] = magic0;
        bytes[1] = magic1;
        bytes[2] = version;
        bytes[3] = language;
        bytes[4] = flags;
        payload.CopyTo(bytes, 5);
        var crc = StateTokenFormat.Crc32(bytes.AsSpan(0, 5 + payload.Length));
        bytes[^4] = (byte)crc;
        bytes[^3] = (byte)(crc >> 8);
        bytes[^2] = (byte)(crc >> 16);
        bytes[^1] = (byte)(crc >> 24);
        return StateTokenBase58.Encode(bytes);
    }

    static string CraftBrainfuckToken(
        string source = "++",
        long sequencesIndex = 0,
        long stackIndex = 0,
        long steps = 0,
        long inputConsumed = 0,
        long lastCommandCode = -1,
        long tapeLength = 1,
        ulong inputClosed = 0,
        byte[]? tape = null)
    {
        var writer = new StateTokenPayloadWriter();
        writer.WriteString(source);
        writer.WriteUnsigned(0); // default syntax
        writer.WriteSigned(sequencesIndex);
        writer.WriteSigned(stackIndex);
        writer.WriteSigned(steps);
        writer.WriteSigned(inputConsumed);
        writer.WriteSigned(lastCommandCode);
        writer.WriteSigned(tapeLength);
        writer.WriteUnsigned(inputClosed);
        writer.WriteBytes(tape ?? [0]);
        return StateTokenFormat.Encode(StateTokenLanguage.Brainfuck, sourceEmbedded: true, writer.ToArray());
    }

    // Referenced so the hash-only payload shape stays documented in tests:
    // 16-byte prefix of the SHA-256 of the source UTF-8 bytes.
    static byte[] SourceHashPrefix(string source)
        => SHA256.HashData(Encoding.UTF8.GetBytes(source)).AsSpan(0, 16).ToArray();
}

#endif
