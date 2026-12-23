#if NET10_0_OR_GREATER
using Esolang.Brainfuck.Parser;

namespace Esolang.Brainfuck.Processor.Tests;

// State JSON -> token (TrySetState) and the TryGetState shape:
// strict reader, structural validation with warning codes, the
// encode-time rejections (hash-only, legacy cu, completed), and
// the decode round-trip check of the issued token.
public class StateJsonToTokenTests
{
    static string Accept(string json)
    {
        var accepted = BrainfuckStateToken.TrySetState(
            json, out var token, out var warnings);
        if (!accepted || token is null || warnings.Count != 0)
            throw new InvalidOperationException(
                $"expected acceptance, got warnings: {string.Join(", ", warnings.Select(static w => w.Code))}");
        return token;
    }

    static async Task Reject(
        string json, BrainfuckStateJsonWarningCode code)
    {
        await Assert.That(BrainfuckStateToken.TrySetState(
            json, out var token, out var warnings)).IsFalse();
        await Assert.That(token).IsNull();
        await Assert.That(warnings.Select(static w => w.Code))
            .Contains(code);
        await Assert.That(warnings.All(
            static w => w.Message.Length != 0)).IsTrue();
    }

    static string InspectJson(string token)
    {
        if (!BrainfuckStateToken.TryGetState(
                token, null, out var state, out var warnings)
            || warnings.Count != 0)
            throw new InvalidOperationException("inspection failed");
        return state!.ToJsonString();
    }

    [Test]
    public async Task TrySetState_DefaultSyntax_RoundTripsExactly()
    {
        const string json =
            "{\"v\":1,\"lg\":1,\"sr\":\"++>+.\",\"st\":3," +
            "\"x\":{\"pc\":3,\"tp\":1,\"t\":[2],\"tl\":2,\"lc\":1}}";

        var token = Accept(json);

        await Assert.That(InspectJson(token)).IsEqualTo(json);
        await Assert.That(BrainfuckStateToken.TryDecode(
            token, null, BrainfuckStateTokenSyntaxPolicy.AlphabetOnly,
            int.MaxValue, out var snapshot, out _)).IsTrue();
        await Assert.That(snapshot!.Source).IsEqualTo("++>+.");
        await Assert.That(snapshot.Steps).IsEqualTo(3);
        await Assert.That(snapshot.Context.SequencesIndex).IsEqualTo(3);
        await Assert.That(snapshot.Context.StackIndex).IsEqualTo(1);
        await Assert.That(snapshot.Context.Stack.ToArray())
            .IsEquivalentTo(new byte[] { 2, 0 });
    }

    [Test]
    public async Task TrySetState_InitialStateAndExplicitDefaults()
    {
        // The writer's initial-state shape: all-zero tape via tl.
        var initial = Accept(
            "{\"v\":1,\"lg\":1,\"sr\":\"+\",\"x\":{\"tl\":1}}");
        await Assert.That(InspectJson(initial)).IsEqualTo(
            "{\"v\":1,\"lg\":1,\"sr\":\"+\",\"x\":{\"tl\":1}}");

        // Explicit defaults and untrimmed equivalents of the
        // writer's omitted / trimmed forms are accepted and
        // canonicalized in the issued token.
        var explicitDefaults = Accept(
            "{\"v\":1,\"lg\":1,\"sr\":\"++\",\"st\":0,\"ic\":0," +
            "\"cl\":false,\"x\":{\"pc\":0,\"tp\":0,\"t\":[0,0]," +
            "\"tl\":2,\"lc\":-1}}");
        await Assert.That(InspectJson(explicitDefaults)).IsEqualTo(
            "{\"v\":1,\"lg\":1,\"sr\":\"++\",\"x\":{\"tl\":2}}");

        var emptyTapeArray = Accept(
            "{\"v\":1,\"lg\":1,\"sr\":\"++\",\"x\":{\"t\":[],\"tl\":3,\"tp\":2}}");
        await Assert.That(InspectJson(emptyTapeArray)).IsEqualTo(
            "{\"v\":1,\"lg\":1,\"sr\":\"++\",\"x\":{\"tp\":2,\"tl\":3}}");
    }

    [Test]
    public async Task TrySetState_CountersClosedInputAndCommentCode()
    {
        const string json =
            "{\"v\":1,\"lg\":1,\"sr\":\"a+,\",\"st\":2,\"ic\":1," +
            "\"cl\":true,\"x\":{\"pc\":2,\"t\":[65],\"lc\":0}}";

        var token = Accept(json);

        await Assert.That(InspectJson(token)).IsEqualTo(json);
    }

    [Test]
    public async Task TrySetState_OokAndCustomAlphabet_RoundTrip()
    {
        const string ook =
            "{\"v\":1,\"lg\":1,\"sr\":\"Ook. Ook. Ook. Ook.\"," +
            "\"sy\":\"ook\",\"st\":1,\"x\":{\"pc\":1,\"t\":[1],\"lc\":3}}";
        await Assert.That(InspectJson(Accept(ook))).IsEqualTo(ook);

        const string custom =
            "{\"v\":1,\"lg\":1,\"sr\":\"↑↑出\"," +
            "\"cu\":{\">\":\"→\",\"<\":\"←\",\"+\":\"↑\",\"-\":\"↓\"," +
            "\".\":\"出\",\",\":\"入\",\"[\":\"始\",\"]\":\"終\"}," +
            "\"st\":2,\"x\":{\"pc\":2,\"t\":[2],\"lc\":3}}";
        await Assert.That(InspectJson(Accept(custom))).IsEqualTo(custom);
    }

    [Test]
    public async Task TrySetState_CuSpellingDefaultOrOok_Normalizes()
    {
        // cu that spells the default syntax issues a default
        // token (no cu on inspection); cu that spells Ook folds
        // to the preset name.
        var defaultCu = Accept(
            "{\"v\":1,\"lg\":1,\"sr\":\"++\"," +
            "\"cu\":{\">\":\">\",\"<\":\"<\",\"+\":\"+\",\"-\":\"-\"," +
            "\".\":\".\",\",\":\",\",\"[\":\"[\",\"]\":\"]\"}," +
            "\"x\":{\"pc\":1,\"t\":[1]}}");
        await Assert.That(InspectJson(defaultCu)).IsEqualTo(
            "{\"v\":1,\"lg\":1,\"sr\":\"++\",\"x\":{\"pc\":1,\"t\":[1]}}");

        var ook = BrainfuckAlphabet.Ook;
        var state = new BrainfuckStateJson(
            FormatVersion: 1, Language: 1,
            Source: "Ook. Ook. Ook. Ook.", SourceHash: null,
            Syntax: null,
            CustomAlphabet: new BrainfuckStateJsonCustomAlphabet(
                ook.IncrementPointer, ook.DecrementPointer,
                ook.IncrementCurrent, ook.DecrementCurrent,
                ook.Output, ook.Input, ook.Begin, ook.End),
            Steps: 1, InputConsumed: 0, InputClosed: false,
            State: new BrainfuckStateJsonMachineState(
                SequenceIndex: 1, Pointer: 0, Tape: [1],
                TapeLength: null, LastCommandCode: 3));
        await Assert.That(BrainfuckStateToken.TrySetState(
            state, out var token, out var warnings)).IsTrue();
        await Assert.That(warnings).IsEmpty();
        await Assert.That(InspectJson(token!)).Contains("\"sy\":\"ook\"");
    }

    [Test]
    public async Task TryGetState_SuccessEmptyWarningsFailureWarning()
    {
        var token = Accept(
            "{\"v\":1,\"lg\":1,\"sr\":\"++\",\"x\":{\"pc\":1,\"t\":[1]}}");

        await Assert.That(BrainfuckStateToken.TryGetState(
            token, "++", out var state, out var warnings)).IsTrue();
        await Assert.That(warnings).IsEmpty();
        await Assert.That(state!.Source).IsEqualTo("++");

        await Assert.That(BrainfuckStateToken.TryGetState(
            "not-a-token", null, out var rejected, out var failure))
            .IsFalse();
        await Assert.That(rejected).IsNull();
        await Assert.That(failure.Select(static w => w.Code))
            .IsEquivalentTo(
                [BrainfuckStateJsonWarningCode.InvalidStateToken]);
        await Assert.That(failure[0].Message).IsNotEmpty();
    }

    [Test]
    public async Task TrySetState_HashOnlyAndCompletedInspectedButRejected()
    {
        // Inspection accepts both shapes; issuing rejects them.
        await Reject(
            "{\"v\":1,\"lg\":1,\"sh\":\"0123456789abcdef0123456789abcdef\"," +
            "\"x\":{\"tl\":1}}",
            BrainfuckStateJsonWarningCode.HashOnlySourceNotSupported);
        await Reject(
            "{\"v\":1,\"lg\":1,\"sr\":\"+.\",\"st\":2," +
            "\"x\":{\"pc\":2,\"t\":[1],\"lc\":5}}",
            BrainfuckStateJsonWarningCode.CompletedStateNotSupported);
        await Reject(
            "{\"v\":1,\"lg\":1,\"sr\":\"\",\"x\":{\"tl\":1}}",
            BrainfuckStateJsonWarningCode.CompletedStateNotSupported);
    }

    [Test]
    public async Task TrySetState_LegacyCuRejected()
    {
        await Reject(
            "{\"v\":1,\"lg\":1,\"sr\":\"++\",\"cu\":{\">\":\"a\",\"<\":\"b\"," +
            "\"+\":\"c\",\"-\":\"d\",\".\":\"e\",\",\":\"\",\"[\":\"f\",\"]\":\"g\"}," +
            "\"x\":{\"tl\":1}}",
            BrainfuckStateJsonWarningCode.LegacySyntaxNotSupported);
        await Reject(
            "{\"v\":1,\"lg\":1,\"sr\":\"++\",\"cu\":{\">\":\"a\",\"<\":\"a\"," +
            "\"+\":\"c\",\"-\":\"d\",\".\":\"e\",\",\":\"h\",\"[\":\"f\",\"]\":\"g\"}," +
            "\"x\":{\"tl\":1}}",
            BrainfuckStateJsonWarningCode.LegacySyntaxNotSupported);
    }

    [Test]
    public async Task TrySetState_StructuralRejections()
    {
        await Reject("{", BrainfuckStateJsonWarningCode.MalformedJson);
        await Reject("", BrainfuckStateJsonWarningCode.MalformedJson);
        await Reject("[]", BrainfuckStateJsonWarningCode.InvalidFieldType);
        await Reject("\"state\"", BrainfuckStateJsonWarningCode.InvalidFieldType);
        await Reject(
            "{\"v\":1,\"v\":1,\"lg\":1,\"sr\":\"+\",\"x\":{\"tl\":1}}",
            BrainfuckStateJsonWarningCode.DuplicateField);
        await Reject(
            "{\"v\":1,\"lg\":1,\"sr\":\"+\",\"x\":{\"pc\":0,\"pc\":0,\"tl\":1}}",
            BrainfuckStateJsonWarningCode.DuplicateField);
        await Reject(
            "{\"v\":1,\"lg\":1,\"sr\":\"+\",\"zz\":1,\"x\":{\"tl\":1}}",
            BrainfuckStateJsonWarningCode.UnknownField);
        await Reject(
            "{\"v\":1,\"lg\":1,\"sr\":\"+\",\"x\":{\"tl\":1,\"zz\":1}}",
            BrainfuckStateJsonWarningCode.UnknownField);
        await Reject(
            "{\"lg\":1,\"sr\":\"+\",\"x\":{\"tl\":1}}",
            BrainfuckStateJsonWarningCode.MissingField);
        await Reject(
            "{\"v\":1,\"sr\":\"+\",\"x\":{\"tl\":1}}",
            BrainfuckStateJsonWarningCode.MissingField);
        await Reject(
            "{\"v\":1,\"lg\":1,\"sr\":\"+\"}",
            BrainfuckStateJsonWarningCode.MissingField);
        await Reject(
            "{\"v\":1,\"lg\":1,\"sr\":\"+\",\"cu\":{\">\":\"a\"},\"x\":{\"tl\":1}}",
            BrainfuckStateJsonWarningCode.MissingField);
        await Reject(
            "{\"v\":\"1\",\"lg\":1,\"sr\":\"+\",\"x\":{\"tl\":1}}",
            BrainfuckStateJsonWarningCode.InvalidFieldType);
        await Reject(
            "{\"v\":1.5,\"lg\":1,\"sr\":\"+\",\"x\":{\"tl\":1}}",
            BrainfuckStateJsonWarningCode.InvalidFieldType);
        await Reject(
            "{\"v\":4294967297,\"lg\":1,\"sr\":\"+\",\"x\":{\"tl\":1}}",
            BrainfuckStateJsonWarningCode.InvalidFieldType);
        await Reject(
            "{\"v\":1,\"lg\":1,\"sr\":1,\"x\":{\"tl\":1}}",
            BrainfuckStateJsonWarningCode.InvalidFieldType);
        await Reject(
            "{\"v\":1,\"lg\":1,\"sr\":null,\"x\":{\"tl\":1}}",
            BrainfuckStateJsonWarningCode.InvalidFieldType);
        await Reject(
            "{\"v\":1,\"lg\":1,\"sr\":\"+\",\"cl\":\"true\",\"x\":{\"tl\":1}}",
            BrainfuckStateJsonWarningCode.InvalidFieldType);
        await Reject(
            "{\"v\":1,\"lg\":1,\"sr\":\"+\",\"st\":\"3\",\"x\":{\"tl\":1}}",
            BrainfuckStateJsonWarningCode.InvalidFieldType);
        await Reject(
            "{\"v\":1,\"lg\":1,\"sr\":\"+\",\"x\":[]}",
            BrainfuckStateJsonWarningCode.InvalidFieldType);
        await Reject(
            "{\"v\":1,\"lg\":1,\"sr\":\"+\",\"cu\":[],\"x\":{\"tl\":1}}",
            BrainfuckStateJsonWarningCode.InvalidFieldType);
        await Reject(
            "{\"v\":1,\"lg\":1,\"sr\":\"+\",\"cu\":{\">\":1,\"<\":\"b\",\"+\":\"c\"," +
            "\"-\":\"d\",\".\":\"e\",\",\":\"h\",\"[\":\"f\",\"]\":\"g\"},\"x\":{\"tl\":1}}",
            BrainfuckStateJsonWarningCode.InvalidFieldType);
        await Reject(
            "{\"v\":1,\"lg\":1,\"sr\":\"+\",\"cu\":{\">\":\"a\",\"<\":\"b\",\"+\":\"c\"," +
            "\"-\":\"d\",\".\":\"e\",\",\":\"h\",\"[\":\"f\",\"]\":\"g\",\"z\":\"i\"}," +
            "\"x\":{\"tl\":1}}",
            BrainfuckStateJsonWarningCode.UnknownField);
        await Reject(
            "{\"v\":1,\"lg\":1,\"sr\":\"+\",\"cu\":{\">\":\"a\",\">\":\"b\",\"<\":\"b\"," +
            "\"+\":\"c\",\"-\":\"d\",\".\":\"e\",\",\":\"h\",\"[\":\"f\",\"]\":\"g\"}," +
            "\"x\":{\"tl\":1}}",
            BrainfuckStateJsonWarningCode.DuplicateField);
        await Reject(
            "{\"v\":1,\"lg\":1,\"sr\":\"+\",\"x\":{\"t\":{},\"tl\":1}}",
            BrainfuckStateJsonWarningCode.InvalidFieldType);
        await Reject(
            "{\"v\":1,\"lg\":1,\"sr\":\"+\",\"x\":{\"t\":[1.5]}}",
            BrainfuckStateJsonWarningCode.InvalidFieldType);
        await Reject(
            "{\"v\":1,\"lg\":1,\"sr\":\"+\",\"x\":{\"t\":[\"a\"]}}",
            BrainfuckStateJsonWarningCode.InvalidFieldType);
        await Reject(
            "{\"v\":1,\"lg\":1,\"sr\":\"+\",\"x\":{\"tp\":\"0\",\"tl\":1}}",
            BrainfuckStateJsonWarningCode.InvalidFieldType);
        await Reject(
            "{\"v\":1,\"lg\":1,\"sr\":\"+\",\"x\":{\"pc\":\"0\",\"tl\":1}}",
            BrainfuckStateJsonWarningCode.InvalidFieldType);
    }

    [Test]
    public async Task TrySetState_SemanticRejections()
    {
        await Reject(
            "{\"v\":2,\"lg\":1,\"sr\":\"+\",\"x\":{\"tl\":1}}",
            BrainfuckStateJsonWarningCode.UnsupportedFormatVersion);
        await Reject(
            "{\"v\":1,\"lg\":2,\"sr\":\"+\",\"x\":{\"tl\":1}}",
            BrainfuckStateJsonWarningCode.LanguageMismatch);
        await Reject(
            "{\"v\":1,\"lg\":1,\"x\":{\"tl\":1}}",
            BrainfuckStateJsonWarningCode.MissingSource);
        await Reject(
            "{\"v\":1,\"lg\":1,\"sr\":\"+\",\"sh\":\"00\",\"x\":{\"tl\":1}}",
            BrainfuckStateJsonWarningCode.ConflictingSourceFields);
        await Reject(
            "{\"v\":1,\"lg\":1,\"sr\":\"\\ud800+\",\"x\":{\"tl\":1}}",
            BrainfuckStateJsonWarningCode.InvalidSource);
        await Reject(
            "{\"v\":1,\"lg\":1,\"sr\":\"+\",\"sy\":\"ook\",\"cu\":{\">\":\"a\"," +
            "\"<\":\"b\",\"+\":\"c\",\"-\":\"d\",\".\":\"e\",\",\":\"h\",\"[\":\"f\"," +
            "\"]\":\"g\"},\"x\":{\"tl\":1}}",
            BrainfuckStateJsonWarningCode.ConflictingSyntaxFields);
        await Reject(
            "{\"v\":1,\"lg\":1,\"sr\":\"+\",\"sy\":\"standard\",\"x\":{\"tl\":1}}",
            BrainfuckStateJsonWarningCode.UnknownSyntax);
        await Reject(
            "{\"v\":1,\"lg\":1,\"sr\":\"+\",\"st\":-1,\"x\":{\"tl\":1}}",
            BrainfuckStateJsonWarningCode.CounterOutOfRange);
        await Reject(
            "{\"v\":1,\"lg\":1,\"sr\":\"+\",\"ic\":-1,\"x\":{\"tl\":1}}",
            BrainfuckStateJsonWarningCode.CounterOutOfRange);
        await Reject(
            "{\"v\":1,\"lg\":1,\"sr\":\"+\",\"st\":1000000000001,\"x\":{\"tl\":1}}",
            BrainfuckStateJsonWarningCode.CounterOutOfRange);
        await Reject(
            "{\"v\":1,\"lg\":1,\"sr\":\"++\",\"x\":{\"pc\":-1,\"tl\":1}}",
            BrainfuckStateJsonWarningCode.SequenceIndexOutOfRange);
        await Reject(
            "{\"v\":1,\"lg\":1,\"sr\":\"++\",\"x\":{\"pc\":3,\"tl\":1}}",
            BrainfuckStateJsonWarningCode.SequenceIndexOutOfRange);
        await Reject(
            "{\"v\":1,\"lg\":1,\"sr\":\"++\",\"x\":{\"tp\":-1,\"tl\":1}}",
            BrainfuckStateJsonWarningCode.PointerOutOfRange);
        await Reject(
            "{\"v\":1,\"lg\":1,\"sr\":\"++\",\"x\":{\"tp\":1,\"tl\":1}}",
            BrainfuckStateJsonWarningCode.PointerOutOfRange);
        await Reject(
            "{\"v\":1,\"lg\":1,\"sr\":\"++\",\"x\":{\"t\":[256]}}",
            BrainfuckStateJsonWarningCode.TapeCellOutOfRange);
        await Reject(
            "{\"v\":1,\"lg\":1,\"sr\":\"++\",\"x\":{\"t\":[-1]}}",
            BrainfuckStateJsonWarningCode.TapeCellOutOfRange);
        await Reject(
            "{\"v\":1,\"lg\":1,\"sr\":\"++\",\"x\":{\"tl\":0}}",
            BrainfuckStateJsonWarningCode.TapeLengthOutOfRange);
        await Reject(
            "{\"v\":1,\"lg\":1,\"sr\":\"++\",\"x\":{\"t\":[1,2],\"tl\":1}}",
            BrainfuckStateJsonWarningCode.TapeLengthOutOfRange);
        await Reject(
            "{\"v\":1,\"lg\":1,\"sr\":\"++\",\"x\":{}}",
            BrainfuckStateJsonWarningCode.TapeLengthOutOfRange);
        await Reject(
            "{\"v\":1,\"lg\":1,\"sr\":\"++\",\"x\":{\"tl\":1,\"lc\":9}}",
            BrainfuckStateJsonWarningCode.LastCommandOutOfRange);
        await Reject(
            "{\"v\":1,\"lg\":1,\"sr\":\"++\",\"x\":{\"tl\":1,\"lc\":-2}}",
            BrainfuckStateJsonWarningCode.LastCommandOutOfRange);
    }

    [Test]
    public async Task TrySetState_CollectsMultipleWarnings()
    {
        await Assert.That(BrainfuckStateToken.TrySetState(
            "{\"v\":2,\"lg\":9,\"sr\":\"+\",\"st\":-1," +
            "\"x\":{\"pc\":1,\"tl\":1,\"lc\":9}}",
            out var token, out var warnings)).IsFalse();
        await Assert.That(token).IsNull();
        var codes = warnings.Select(static w => w.Code).ToArray();
        await Assert.That(codes).Contains(
            BrainfuckStateJsonWarningCode.UnsupportedFormatVersion);
        await Assert.That(codes).Contains(
            BrainfuckStateJsonWarningCode.LanguageMismatch);
        await Assert.That(codes).Contains(
            BrainfuckStateJsonWarningCode.CounterOutOfRange);
        await Assert.That(codes).Contains(
            BrainfuckStateJsonWarningCode.CompletedStateNotSupported);
        await Assert.That(codes).Contains(
            BrainfuckStateJsonWarningCode.LastCommandOutOfRange);

        await Assert.That(BrainfuckStateToken.TrySetState(
            "{\"v\":1,\"v\":1,\"zz\":0}",
            out _, out var structural)).IsFalse();
        var structuralCodes = structural.Select(static w => w.Code).ToArray();
        await Assert.That(structuralCodes).Contains(
            BrainfuckStateJsonWarningCode.DuplicateField);
        await Assert.That(structuralCodes).Contains(
            BrainfuckStateJsonWarningCode.UnknownField);
        await Assert.That(structuralCodes).Contains(
            BrainfuckStateJsonWarningCode.MissingField);
    }

    [Test]
    public async Task TrySetState_RecordFormRejections()
    {
        static BrainfuckStateJson Envelope(
            BrainfuckStateJsonMachineState? machine = null,
            BrainfuckStateJsonCustomAlphabet? custom = null,
            string? source = "++",
            string? hash = null)
            => new(
                FormatVersion: 1, Language: 1, Source: source,
                SourceHash: hash, Syntax: null, CustomAlphabet: custom,
                Steps: 0, InputConsumed: 0, InputClosed: false,
                State: machine ?? new BrainfuckStateJsonMachineState(
                    SequenceIndex: 0, Pointer: 0, Tape: null,
                    TapeLength: 1, LastCommandCode: null));

        await Assert.That(BrainfuckStateToken.TrySetState(
            Envelope(machine: null) with { State = null! },
            out _, out var missing)).IsFalse();
        await Assert.That(missing.Select(static w => w.Code)).Contains(
            BrainfuckStateJsonWarningCode.MissingField);

        await Assert.That(BrainfuckStateToken.TrySetState(
            Envelope(custom: new BrainfuckStateJsonCustomAlphabet(
                null!, "b", "c", "d", "e", "h", "f", "g")),
            out _, out var nullToken)).IsFalse();
        await Assert.That(nullToken.Select(static w => w.Code)).Contains(
            BrainfuckStateJsonWarningCode.InvalidFieldType);

        await Assert.That(BrainfuckStateToken.TrySetState(
            Envelope(custom: new BrainfuckStateJsonCustomAlphabet(
                new string('a', BrainfuckStateToken.MaxSyntaxLength + 1),
                "b", "c", "d", "e", "h", "f", "g")),
            out _, out var longToken)).IsFalse();
        await Assert.That(longToken.Select(static w => w.Code)).Contains(
            BrainfuckStateJsonWarningCode.InvalidSyntaxToken);

        await Assert.That(BrainfuckStateToken.TrySetState(
            Envelope(custom: new BrainfuckStateJsonCustomAlphabet(
                "\ud800", "b", "c", "d", "e", "h", "f", "g")),
            out _, out var surrogateToken)).IsFalse();
        await Assert.That(surrogateToken.Select(static w => w.Code))
            .Contains(BrainfuckStateJsonWarningCode.InvalidSyntaxToken);

        await Assert.That(BrainfuckStateToken.TrySetState(
            Envelope(machine: new BrainfuckStateJsonMachineState(
                SequenceIndex: 0, Pointer: 0, Tape: null,
                TapeLength: BrainfuckStateToken.MaxTapeLength + 1,
                LastCommandCode: null)),
            out _, out var hugeTape)).IsFalse();
        await Assert.That(hugeTape.Select(static w => w.Code)).Contains(
            BrainfuckStateJsonWarningCode.TapeLengthOutOfRange);

        await Assert.That(BrainfuckStateToken.TrySetState(
            Envelope(source: "\ud800+"),
            out _, out var surrogateSource)).IsFalse();
        await Assert.That(surrogateSource.Select(static w => w.Code))
            .Contains(BrainfuckStateJsonWarningCode.InvalidSource);
    }

    [Test]
    public async Task TrySetState_OversizedSource_StateTooLarge()
    {
        var json = "{\"v\":1,\"lg\":1,\"sr\":\""
            + new string('+', 17_000_000)
            + "\",\"x\":{\"tl\":1}}";

        await Reject(json, BrainfuckStateJsonWarningCode.StateTooLarge);
    }

    [Test]
    public async Task VerifyRoundTrip_MismatchAndMalformedToken()
    {
        var token = Accept(
            "{\"v\":1,\"lg\":1,\"sr\":\"++\",\"st\":1," +
            "\"x\":{\"pc\":1,\"t\":[1],\"lc\":3}}");
        var prepared = new BrainfuckStateToken.PreparedState(
            Source: "++", Options: new BrainfuckOptions(),
            SequenceIndex: 1, Pointer: 0, Tape: [1],
            Steps: 1, InputConsumed: 0, LastCommandCode: 3,
            InputClosed: false);

        await Assert.That(BrainfuckStateToken.VerifyRoundTrip(
            token, prepared)).IsNull();
        await Assert.That(BrainfuckStateToken.VerifyRoundTrip(
            token, prepared with { Steps = 2 })?.Code).IsEqualTo(
            BrainfuckStateJsonWarningCode.RoundTripMismatch);
        await Assert.That(BrainfuckStateToken.VerifyRoundTrip(
            "not-a-token", prepared)?.Code).IsEqualTo(
            BrainfuckStateJsonWarningCode.RoundTripMismatch);
    }

    [Test]
    public async Task TryIssuePrepared_RoundTripMismatchRejects()
    {
        // A completed prepared state issues a token that resume
        // decoding rejects, so the round-trip check must refuse
        // to hand it out. Public validation rejects completed
        // states earlier; this drives the final defense directly.
        var prepared = new BrainfuckStateToken.PreparedState(
            Source: "+", Options: new BrainfuckOptions(),
            SequenceIndex: 1, Pointer: 0, Tape: [1],
            Steps: 1, InputConsumed: 0, LastCommandCode: 3,
            InputClosed: false);

        await Assert.That(BrainfuckStateToken.TryIssuePrepared(
            prepared, out var token, out var warnings)).IsFalse();
        await Assert.That(token).IsNull();
        await Assert.That(warnings.Select(static w => w.Code)).Contains(
            BrainfuckStateJsonWarningCode.RoundTripMismatch);
    }

    [Test]
    public async Task TrySetState_SurrogateFormsRejectedWithoutThrowing()
    {
        // Escaped unpaired surrogate in a property name.
        await Reject(
            "{\"\\ud800\":1,\"v\":1,\"lg\":1,\"sr\":\"+\",\"x\":{\"tl\":1}}",
            BrainfuckStateJsonWarningCode.UnknownField);
        // Literal unpaired surrogate in the JSON text itself
        // must not be silently replaced with U+FFFD.
        await Reject(
            "{\"v\":1,\"lg\":1,\"sr\":\"\ud800+\",\"x\":{\"tl\":1}}",
            BrainfuckStateJsonWarningCode.MalformedJson);
        // Escaped surrogate in sr: InvalidSource only, no
        // spurious pc warning from the shortened program.
        await Assert.That(BrainfuckStateToken.TrySetState(
            "{\"v\":1,\"lg\":1,\"sr\":\"\\ud800+\",\"x\":{\"tl\":1}}",
            out _, out var sourceWarnings)).IsFalse();
        await Assert.That(sourceWarnings.Select(static w => w.Code))
            .IsEquivalentTo(
                [BrainfuckStateJsonWarningCode.InvalidSource]);
        // Two cu tokens with distinct surrogate escapes are an
        // invalid token, not a legacy duplicate.
        await Assert.That(BrainfuckStateToken.TrySetState(
            "{\"v\":1,\"lg\":1,\"sr\":\"++\",\"cu\":{\">\":\"a\\ud800\"," +
            "\"<\":\"b\\ud801\",\"+\":\"c\",\"-\":\"d\",\".\":\"e\"," +
            "\",\":\"h\",\"[\":\"f\",\"]\":\"g\"},\"x\":{\"tl\":1}}",
            out _, out var cuWarnings)).IsFalse();
        var cuCodes = cuWarnings.Select(static w => w.Code).ToArray();
        await Assert.That(cuCodes).Contains(
            BrainfuckStateJsonWarningCode.InvalidSyntaxToken);
        await Assert.That(cuCodes).DoesNotContain(
            BrainfuckStateJsonWarningCode.LegacySyntaxNotSupported);
    }

    [Test]
    public async Task TrySetState_NegativeIndexAndPointerCollectedIndependently()
    {
        await Assert.That(BrainfuckStateToken.TrySetState(
            "{\"v\":1,\"lg\":1,\"x\":{\"pc\":-1,\"tp\":-1,\"tl\":0}}",
            out _, out var warnings)).IsFalse();
        var codes = warnings.Select(static w => w.Code).ToArray();
        await Assert.That(codes).Contains(
            BrainfuckStateJsonWarningCode.MissingSource);
        await Assert.That(codes).Contains(
            BrainfuckStateJsonWarningCode.SequenceIndexOutOfRange);
        await Assert.That(codes).Contains(
            BrainfuckStateJsonWarningCode.PointerOutOfRange);
        await Assert.That(codes).Contains(
            BrainfuckStateJsonWarningCode.TapeLengthOutOfRange);

        // Bad tape cells report once, not once per cell.
        await Assert.That(BrainfuckStateToken.TrySetState(
            "{\"v\":1,\"lg\":1,\"sr\":\"+\",\"x\":{\"t\":[\"a\",\"b\",\"c\"]}}",
            out _, out var tapeWarnings)).IsFalse();
        await Assert.That(tapeWarnings.Count(
            static w => w.Code
                == BrainfuckStateJsonWarningCode.InvalidFieldType))
            .IsEqualTo(1);
    }

    [Test]
    public async Task Conversion_NullArgumentsThrow()
    {
        await Assert.That(() => BrainfuckStateToken.TrySetState(
            (string)null!, out _, out _))
            .Throws<ArgumentNullException>();
        await Assert.That(() => BrainfuckStateToken.TrySetState(
            (BrainfuckStateJson)null!, out _, out _))
            .Throws<ArgumentNullException>();
        await Assert.That(() => BrainfuckStateToken.TryGetState(
            null!, null, out _, out _))
            .Throws<ArgumentNullException>();
    }
}
#endif
