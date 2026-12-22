#if NET10_0_OR_GREATER
using Esolang.Brainfuck.Parser;
using Esolang.Processor;
using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;

namespace Esolang.Brainfuck.Processor.Tests;

// Read-only state JSON envelope (token -> JSON): short keys,
// null / false / 0 omission, syntax reporting next to the source,
// and the inspection-only allowances (hash-only without source,
// completed state) that resume decoding does not make.
public class StateJsonTests
{
    static BrainfuckContext Context(
        string source,
        BrainfuckOptions options,
        int sequencesIndex,
        int stackIndex,
        params byte[] tape)
        => new(
            new BrainfuckSequenceEnumerable(source, options)
                .Select(static v => v.Sequence).ToArray().AsMemory(),
            ImmutableArray.Create(tape),
            sequencesIndex,
            stackIndex);

    static string Issue(
        string source,
        BrainfuckOptions options,
        BrainfuckContext context,
        long steps = 0,
        long inputConsumed = 0,
        int lastCommandCode = -1,
        bool inputClosed = false,
        bool includeSource = true)
    {
        if (!BrainfuckStateToken.TryIssue(
                source, options, context, steps, inputConsumed,
                lastCommandCode, inputClosed, includeSource,
                out var token, out var reason))
            throw new InvalidOperationException($"token issuance failed: {reason}");
        return token!;
    }

    static BrainfuckStateJson Inspect(string token, string? source = null)
    {
        if (!BrainfuckStateToken.TryInspect(token, source, out var state, out var error))
            throw new InvalidOperationException($"inspection failed: {error}");
        return state!;
    }

    [Test]
    public async Task Inspect_DefaultSyntax_ReportsEnvelopeWithoutSyntaxFields()
    {
        var options = new BrainfuckOptions();
        var token = Issue(
            "++>+.", options,
            Context("++>+.", options, sequencesIndex: 3, stackIndex: 1, 2, 1),
            steps: 3, lastCommandCode: (int)BrainfuckSequence.IncrementPointer);

        var state = Inspect(token);

        await Assert.That(state.FormatVersion).IsEqualTo(1);
        await Assert.That(state.Language).IsEqualTo(1);
        await Assert.That(state.Source).IsEqualTo("++>+.");
        await Assert.That(state.SourceHash).IsNull();
        await Assert.That(state.Syntax).IsNull();
        await Assert.That(state.CustomAlphabet).IsNull();
        await Assert.That(state.ToJsonString()).IsEqualTo(
            "{\"v\":1,\"lg\":1,\"sr\":\"++>+.\",\"st\":3," +
            "\"x\":{\"pc\":3,\"tp\":1,\"t\":[2,1],\"lc\":1}}");
    }

    [Test]
    public async Task Inspect_InitialState_OmitsZeroFalseAndNullFields()
    {
        var options = new BrainfuckOptions();
        var token = Issue(
            "+", options,
            Context("+", options, sequencesIndex: 0, stackIndex: 0, 0));

        await Assert.That(Inspect(token).ToJsonString()).IsEqualTo(
            "{\"v\":1,\"lg\":1,\"sr\":\"+\",\"x\":{\"tl\":1}}");
    }

    [Test]
    public async Task Inspect_OokSyntax_FoldsToPresetName()
    {
        var options = BrainfuckAlphabet.Ook.ToOptions();
        const string source = "Ook. Ook. Ook. Ook.";
        var token = Issue(
            source, options,
            Context(source, options, sequencesIndex: 1, stackIndex: 0, 1),
            steps: 1, lastCommandCode: (int)BrainfuckSequence.IncrementCurrent);

        var state = Inspect(token);

        await Assert.That(state.Syntax).IsEqualTo("ook");
        await Assert.That(state.CustomAlphabet).IsNull();
        await Assert.That(state.ToJsonString()).Contains("\"sy\":\"ook\"");
        await Assert.That(state.ToJsonString()).DoesNotContain("\"cu\"");
    }

    [Test]
    public async Task Inspect_CustomAlphabet_ReportsCuKeyedByCommandCharacters()
    {
        var options = BrainfuckAlphabet.Create(
            "→", "←", "↑", "↓", "出", "入", "始", "終").ToOptions();
        const string source = "↑↑出";
        var token = Issue(
            source, options,
            Context(source, options, sequencesIndex: 2, stackIndex: 0, 2),
            steps: 2, inputConsumed: 0, inputClosed: true,
            lastCommandCode: (int)BrainfuckSequence.IncrementCurrent);

        var state = Inspect(token);
        var json = state.ToJsonString();

        await Assert.That(state.Syntax).IsNull();
        await Assert.That(state.CustomAlphabet?.IncrementCurrent).IsEqualTo("↑");
        await Assert.That(json).Contains(
            "\"cu\":{\">\":\"→\",\"<\":\"←\",\"+\":\"↑\",\"-\":\"↓\"," +
            "\".\":\"出\",\",\":\"入\",\"[\":\"始\",\"]\":\"終\"}");
        // Non-ASCII text is written as UTF-8, not \uXXXX escapes.
        await Assert.That(json).DoesNotContain("\\u");
        await Assert.That(json).Contains("\"cl\":true");
    }

    [Test]
    public async Task Inspect_LegacySyntax_ReportsStoredTokensAsIs()
    {
        // A disabled command (empty token) and a duplicate token:
        // inspection is read-only, so both are reported as stored.
        var options = new BrainfuckOptions(
            IncrementPointer: "a", DecrementPointer: "a", Input: string.Empty);
        const string source = "a+";
        var token = Issue(
            source, options,
            Context(source, options, sequencesIndex: 1, stackIndex: 0, 0),
            steps: 1, lastCommandCode: (int)BrainfuckSequence.IncrementPointer);

        var json = Inspect(token).ToJsonString();

        await Assert.That(json).Contains("\">\":\"a\",\"<\":\"a\"");
        await Assert.That(json).Contains("\",\":\"\"");
    }

    [Test]
    public async Task Inspect_HashOnlyToken_ReportsHashWithoutSource()
    {
        var options = new BrainfuckOptions();
        var token = Issue(
            "++>+.", options,
            Context("++>+.", options, sequencesIndex: 3, stackIndex: 1, 2, 1),
            steps: 3, includeSource: false);
        var expectedHash = Convert.ToHexStringLower(
            SHA256.HashData(Encoding.UTF8.GetBytes("++>+.")).AsSpan(0, 16));

        // No source is required for inspection; the hash is
        // reported instead of the source.
        var state = Inspect(token);
        await Assert.That(state.Source).IsNull();
        await Assert.That(state.SourceHash).IsEqualTo(expectedHash);
        await Assert.That(state.ToJsonString()).DoesNotContain("\"sr\"");

        // A supplied source is checked, but the envelope still
        // reflects what the token carries: the hash, not the source.
        var checkedState = Inspect(token, "++>+.");
        await Assert.That(checkedState.Source).IsNull();
        await Assert.That(checkedState.SourceHash).IsEqualTo(expectedHash);

        await Assert.That(BrainfuckStateToken.TryInspect(
            token, "++>+", out var rejected, out var error)).IsFalse();
        await Assert.That(rejected).IsNull();
        await Assert.That(error).Contains("does not match");
    }

    [Test]
    public async Task Inspect_EmbeddedToken_RejectsMismatchedSuppliedSource()
    {
        var options = new BrainfuckOptions();
        var token = Issue(
            "+", options,
            Context("+", options, sequencesIndex: 0, stackIndex: 0, 0));

        await Assert.That(BrainfuckStateToken.TryInspect(
            token, "-", out _, out var error)).IsFalse();
        await Assert.That(error).Contains("embedded");
        await Assert.That(Inspect(token, "+").Source).IsEqualTo("+");
    }

    [Test]
    public async Task Inspect_CompletedState_IsAcceptedUnlikeResumeDecode()
    {
        var options = new BrainfuckOptions();
        var token = Issue(
            "+.", options,
            Context("+.", options, sequencesIndex: 2, stackIndex: 0, 1),
            steps: 2, lastCommandCode: (int)BrainfuckSequence.Output);

        // Resume decoding requires a next instruction.
        await Assert.That(BrainfuckStateToken.TryDecode(
            token, null, out _, out _)).IsFalse();

        var state = Inspect(token);
        await Assert.That(state.Steps).IsEqualTo(2);
        await Assert.That(state.State.SequenceIndex).IsEqualTo(2);
        await Assert.That(state.ToJsonString()).Contains("\"pc\":2");
    }

    [Test]
    public async Task Inspect_EmptyProgram_CompletedAtIndexZero()
    {
        var options = new BrainfuckOptions();
        var token = Issue(
            string.Empty, options,
            Context(string.Empty, options, sequencesIndex: 0, stackIndex: 0, 0));

        await Assert.That(Inspect(token).ToJsonString()).IsEqualTo(
            "{\"v\":1,\"lg\":1,\"sr\":\"\",\"x\":{\"tl\":1}}");
    }

    [Test]
    public async Task Inspect_Tape_TrimsTrailingZerosAndReportsFullLength()
    {
        var options = new BrainfuckOptions();

        var trimmed = Issue(
            ">>>+", options,
            Context(">>>+", options, sequencesIndex: 3, stackIndex: 3, 5, 0, 0, 0),
            steps: 3, lastCommandCode: (int)BrainfuckSequence.IncrementPointer);
        var trimmedState = Inspect(trimmed).State;
        await Assert.That(trimmedState.Tape).IsEquivalentTo([5]);
        await Assert.That(trimmedState.TapeLength).IsEqualTo(4);

        var untrimmed = Issue(
            ">+", options,
            Context(">+", options, sequencesIndex: 1, stackIndex: 1, 0, 5),
            steps: 1, lastCommandCode: (int)BrainfuckSequence.IncrementPointer);
        var untrimmedState = Inspect(untrimmed).State;
        await Assert.That(untrimmedState.Tape).IsEquivalentTo([0, 5]);
        await Assert.That(untrimmedState.TapeLength).IsNull();
    }

    [Test]
    public async Task Inspect_CommentLastCommand_ReportsZeroCode()
    {
        var options = new BrainfuckOptions();
        var token = Issue(
            "a+", options,
            Context("a+", options, sequencesIndex: 1, stackIndex: 0, 0),
            steps: 1, lastCommandCode: (int)BrainfuckSequence.Comment);

        // lc 0 (comment) is present; only "no step yet" omits lc.
        await Assert.That(Inspect(token).ToJsonString()).Contains("\"lc\":0");
    }

    [Test]
    public async Task Inspect_MalformedAndOtherLanguageTokens_AreRejected()
    {
        await Assert.That(BrainfuckStateToken.TryInspect(
            "not-a-token", null, out var state, out var error)).IsFalse();
        await Assert.That(state).IsNull();
        await Assert.That(error).IsNotEmpty();

        var otherLanguage = StateTokenFormat.Encode(
            StateTokenLanguage.Piet, sourceEmbedded: true, [1, 2, 3]);
        await Assert.That(BrainfuckStateToken.TryInspect(
            otherLanguage, null, out _, out var languageError)).IsFalse();
        await Assert.That(languageError).Contains("different language");
    }

    [Test]
    public async Task Inspect_SourceOverLengthCap_IsRejected()
    {
        var options = new BrainfuckOptions();
        var token = Issue(
            "++++", options,
            Context("++++", options, sequencesIndex: 0, stackIndex: 0, 0));

        await Assert.That(BrainfuckStateToken.TryInspect(
            token, null, maxSourceLength: 3, out _, out var error)).IsFalse();
        await Assert.That(error).Contains("size limit");
        await Assert.That(BrainfuckStateToken.TryInspect(
            token, null, maxSourceLength: 4, out _, out _)).IsTrue();
    }

    [Test]
    public async Task ToStateJson_Snapshot_ReportsSourceAndSyntax()
    {
        var ook = BrainfuckAlphabet.Ook.ToOptions();
        var snapshot = new BrainfuckStateSnapshot(
            "Ook. Ook.", ook,
            Context("Ook. Ook.", ook, sequencesIndex: 1, stackIndex: 0, 1),
            Steps: 1, InputConsumed: 2,
            LastCommandCode: (int)BrainfuckSequence.IncrementCurrent,
            InputClosed: false);

        var state = BrainfuckStateToken.ToStateJson(snapshot);

        await Assert.That(state.Source).IsEqualTo("Ook. Ook.");
        await Assert.That(state.SourceHash).IsNull();
        await Assert.That(state.Syntax).IsEqualTo("ook");
        await Assert.That(state.InputConsumed).IsEqualTo(2);
    }

    [Test]
    public async Task ToStateJson_DefaultContext_OmitsTape()
    {
        var snapshot = new BrainfuckStateSnapshot(
            "+", new BrainfuckOptions(), default,
            Steps: 0, InputConsumed: 0, LastCommandCode: -1,
            InputClosed: false);

        var state = BrainfuckStateToken.ToStateJson(snapshot);

        await Assert.That(state.State.Tape).IsNull();
        await Assert.That(state.State.TapeLength).IsNull();
        await Assert.That(state.ToJsonString()).IsEqualTo(
            "{\"v\":1,\"lg\":1,\"sr\":\"+\",\"x\":{}}");
    }

    [Test]
    public async Task ToJsonString_AllFields_ExactShapeAndOrder()
    {
        var state = new BrainfuckStateJson(
            FormatVersion: 1,
            Language: 1,
            Source: null,
            SourceHash: "0123abcd",
            Syntax: "ook",
            CustomAlphabet: null,
            Steps: 906,
            InputConsumed: 3,
            InputClosed: true,
            State: new BrainfuckStateJsonMachineState(
                SequenceIndex: 41,
                Pointer: 3,
                Tape: [0, 72, 101],
                TapeLength: 5,
                LastCommandCode: 5));

        await Assert.That(state.ToJsonString()).IsEqualTo(
            "{\"v\":1,\"lg\":1,\"sh\":\"0123abcd\",\"sy\":\"ook\"," +
            "\"st\":906,\"ic\":3,\"cl\":true," +
            "\"x\":{\"pc\":41,\"tp\":3,\"t\":[0,72,101],\"tl\":5,\"lc\":5}}");
    }

    [Test]
    public async Task ToStateJson_NullSnapshot_Throws()
        => await Assert.That(() => BrainfuckStateToken.ToStateJson(null!))
            .Throws<ArgumentNullException>();

    [Test]
    public async Task Inspect_IndexPastEnd_IsRejected()
    {
        var options = new BrainfuckOptions();
        var token = Issue(
            "+.", options,
            Context("+.", options, sequencesIndex: 3, stackIndex: 0, 1),
            steps: 2, lastCommandCode: (int)BrainfuckSequence.Output);

        await Assert.That(BrainfuckStateToken.TryInspect(
            token, null, out var state, out var error)).IsFalse();
        await Assert.That(state).IsNull();
        await Assert.That(error).Contains("malformed");
    }

    [Test]
    public async Task Inspect_HashOnlySuppliedSourceOverCap_IsRejected()
    {
        var options = new BrainfuckOptions();
        var token = Issue(
            "++++", options,
            Context("++++", options, sequencesIndex: 0, stackIndex: 0, 0),
            includeSource: false);

        // The cap is checked before the supplied source is hashed.
        await Assert.That(BrainfuckStateToken.TryInspect(
            token, "++++", maxSourceLength: 3, out _, out var error)).IsFalse();
        await Assert.That(error).Contains("size limit");
    }

    [Test]
    public async Task ToStateJson_CustomAndLegacySnapshots_ReportCu()
    {
        var custom = BrainfuckAlphabet.Create(
            "→", "←", "↑", "↓", "出", "入", "始", "終").ToOptions();
        var customState = BrainfuckStateToken.ToStateJson(
            new BrainfuckStateSnapshot(
                "↑出", custom,
                Context("↑出", custom, sequencesIndex: 1, stackIndex: 0, 1),
                Steps: 1, InputConsumed: 0,
                LastCommandCode: (int)BrainfuckSequence.IncrementCurrent,
                InputClosed: false));
        await Assert.That(customState.Syntax).IsNull();
        await Assert.That(customState.CustomAlphabet?.Output).IsEqualTo("出");

        // A legacy snapshot with null tokens (as the CLI binder
        // reports disabled commands) reports them as empty.
        var legacy = new BrainfuckOptions(
            IncrementPointer: null!, Input: null!);
        var legacyState = BrainfuckStateToken.ToStateJson(
            new BrainfuckStateSnapshot(
                "+", legacy,
                Context("+", new BrainfuckOptions(),
                    sequencesIndex: 0, stackIndex: 0, 0),
                Steps: 0, InputConsumed: 0, LastCommandCode: -1,
                InputClosed: false));
        await Assert.That(legacyState.CustomAlphabet?.IncrementPointer)
            .IsEqualTo(string.Empty);
        await Assert.That(legacyState.CustomAlphabet?.Input)
            .IsEqualTo(string.Empty);
    }

    [Test]
    public async Task TryDecode_SyntaxPolicy_AlphabetOnlyRejectsLegacyAnyAccepts()
    {
        var legacy = new BrainfuckOptions(Input: string.Empty);
        var token = Issue(
            "+.", legacy,
            Context("+.", new BrainfuckOptions(),
                sequencesIndex: 0, stackIndex: 0, 0));

        await Assert.That(BrainfuckStateToken.TryDecode(
            token, null, BrainfuckStateTokenSyntaxPolicy.AlphabetOnly,
            int.MaxValue, out var rejected, out var error)).IsFalse();
        await Assert.That(rejected).IsNull();
        await Assert.That(error).Contains("legacy syntax");

        await Assert.That(BrainfuckStateToken.TryDecode(
            token, null, BrainfuckStateTokenSyntaxPolicy.Any,
            int.MaxValue, out var accepted, out _)).IsTrue();
        await Assert.That(accepted?.Options.Input).IsEqualTo(string.Empty);
    }
}
#endif
