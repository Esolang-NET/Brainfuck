using Esolang.Brainfuck.Interpreter.Step;
using System.Collections.Immutable;
using Esolang.Brainfuck.Parser;
using Esolang.Brainfuck.Processor;

namespace Esolang.Brainfuck.Interpreter.Mcp.Tests;

// Custom syntax on the MCP tools (syntax + alphabet, Whitespace
// shape), token-syntax authority on resume, legacy-syntax token
// rejection, and the read-only brainfuck_state tool.
public class CustomSyntaxAndStateTests
{
    static BrainfuckCustomAlphabet ArrowsAlphabet() => new(
        IncrementPointer: "→",
        DecrementPointer: "←",
        IncrementCurrent: "↑",
        DecrementCurrent: "↓",
        Output: "出",
        Input: "入",
        Begin: "始",
        End: "終");

    [Test]
    public async Task RunAsync_OokSyntax_RunsOokProgram()
    {
        // Ook. Ook. is +, Ook! Ook. is .; the space between the
        // commands is a comment and counts as a step.
        var result = await BrainfuckMcpTools.RunAsync(
            "Ook. Ook. Ook! Ook.", syntax: "ook");

        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.OutputBase64).IsEqualTo("AQ==");
        await Assert.That(result.Steps).IsEqualTo(3);
    }

    [Test]
    public async Task RunAsync_CustomAlphabetAlone_RunsCustomProgram()
    {
        var result = await BrainfuckMcpTools.RunAsync(
            "↑↑出", alphabet: ArrowsAlphabet());

        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.OutputBase64).IsEqualTo("Ag==");
    }

    [Test]
    public async Task StepAsync_CustomAlphabet_TokenStoresSyntaxForResume()
    {
        var paused = await BrainfuckMcpTools.StepAsync(
            "↑↑出", steps: 1, alphabet: ArrowsAlphabet());
        await Assert.That(paused.Status).IsEqualTo("paused");
        await Assert.That(paused.State?.NextCommand).IsEqualTo("+");
        await Assert.That(paused.StateToken).IsNotNull();

        // No syntax argument: the token's stored syntax is used.
        var resumed = await BrainfuckMcpTools.StepAsync(
            state: paused.StateToken, advanceSteps: 10);
        await Assert.That(resumed.Status).IsEqualTo("completed");
        await Assert.That(resumed.OutputBase64).IsEqualTo("Ag==");
        await Assert.That(resumed.Steps).IsEqualTo(3);
    }

    [Test]
    public async Task StepAsync_ResumeWithSameSyntax_IsAccepted()
    {
        var paused = await BrainfuckMcpTools.StepAsync(
            "Ook. Ook. Ook. Ook. Ook! Ook.", steps: 1, syntax: "ook");
        await Assert.That(paused.StateToken).IsNotNull();

        var samePreset = await BrainfuckMcpTools.StepAsync(
            state: paused.StateToken, advanceSteps: 10, syntax: "ook");
        await Assert.That(samePreset.Status).IsEqualTo("completed");
        await Assert.That(samePreset.OutputBase64).IsEqualTo("Ag==");

        // The same alphabet spelled out as a custom alphabet also
        // matches the stored Ook syntax.
        var ook = BrainfuckAlphabet.Ook;
        var sameAlphabet = await BrainfuckMcpTools.RunAsync(
            state: paused.StateToken,
            alphabet: new BrainfuckCustomAlphabet(
                ook.IncrementPointer, ook.DecrementPointer,
                ook.IncrementCurrent, ook.DecrementCurrent,
                ook.Output, ook.Input, ook.Begin, ook.End));
        await Assert.That(sameAlphabet.Status).IsEqualTo("completed");
    }

    [Test]
    public async Task StepAsync_ResumeWithDifferentSyntax_IsInvalidRequest()
    {
        var paused = await BrainfuckMcpTools.StepAsync(
            "↑↑出", steps: 1, syntax: "custom", alphabet: ArrowsAlphabet());
        await Assert.That(paused.StateToken).IsNotNull();

        var standard = await BrainfuckMcpTools.StepAsync(
            state: paused.StateToken, advanceSteps: 10, syntax: "standard");
        await Assert.That(standard.Status).IsEqualTo("invalid_request");
        await Assert.That(standard.Error ?? string.Empty).Contains("do not match");

        var ook = await BrainfuckMcpTools.RunAsync(
            state: paused.StateToken, syntax: "ook");
        await Assert.That(ook.Status).IsEqualTo("invalid_request");
        await Assert.That(ook.Error ?? string.Empty).Contains("do not match");
    }

    [Test]
    public async Task StepAsync_CliCustomAlphabetToken_Resumes()
    {
        // A token issued elsewhere (for example by the CLI step
        // command) with a custom alphabet resumes here; the syntax
        // is stored in the token.
        var options = new BrainfuckOptions(IncrementCurrent: "増", Output: "出");
        const string source = "増増出";
        var context = new BrainfuckContext(
            new BrainfuckSequenceEnumerable(source, options)
                .Select(static v => v.Sequence).ToArray().AsMemory(),
            Stack: [1], SequencesIndex: 1, StackIndex: 0);
        await Assert.That(BrainfuckStateToken.TryIssue(
            source, options, context, steps: 1, inputConsumed: 0,
            lastCommandCode: (int)BrainfuckSequence.IncrementCurrent,
            inputClosed: false, includeSource: true,
            out var token, out _)).IsTrue();

        var result = await BrainfuckMcpTools.StepAsync(
            state: token, advanceSteps: 10);
        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.OutputBase64).IsEqualTo("Ag==");
    }

    [Test]
    public async Task StepAsync_LegacySyntaxTokens_AreInvalidRequest()
    {
        // A disabled command (empty token) and a duplicate token are
        // legacy syntaxes only the CLI resumes among the tools; the MCP
        // tools speak alphabets and reject both on resume, while
        // brainfuck_state still reports them as stored.
        foreach (var options in new[]
        {
            new BrainfuckOptions(Input: string.Empty),
            new BrainfuckOptions(IncrementPointer: "+", IncrementCurrent: "+"),
        })
        {
            const string source = "++.";
            var context = new BrainfuckContext(
                new BrainfuckSequenceEnumerable(source, options)
                    .Select(static v => v.Sequence).ToArray().AsMemory(),
                Stack: [1], SequencesIndex: 1, StackIndex: 0);
            await Assert.That(BrainfuckStateToken.TryIssue(
                source, options, context, steps: 1, inputConsumed: 0,
                lastCommandCode: (int)BrainfuckSequence.IncrementCurrent,
                inputClosed: false, includeSource: true,
                out var token, out _)).IsTrue();

            var step = await BrainfuckMcpTools.StepAsync(
                state: token, advanceSteps: 10);
            await Assert.That(step.Status).IsEqualTo("invalid_request");
            await Assert.That(step.Error ?? string.Empty).Contains("legacy syntax");
            await Assert.That(step.StateToken).IsNull();

            var run = await BrainfuckMcpTools.RunAsync(state: token);
            await Assert.That(run.Status).IsEqualTo("invalid_request");
            await Assert.That(run.Error ?? string.Empty).Contains("legacy syntax");

            var inspected = await BrainfuckMcpTools.StateAsync(state: token);
            await Assert.That(inspected.Status).IsEqualTo("completed");
            await Assert.That(inspected.State?.CustomAlphabet).IsNotNull();
        }
    }

    [Test]
    public async Task RunAndStep_InvalidSyntaxArguments_AreInvalidRequest()
    {
        var unknown = await BrainfuckMcpTools.RunAsync("+", syntax: "brainfuck");
        await Assert.That(unknown.Status).IsEqualTo("invalid_request");
        await Assert.That(unknown.Error ?? string.Empty)
            .Contains("syntax must be");

        var customWithoutAlphabet = await BrainfuckMcpTools.StepAsync(
            "+", steps: 1, syntax: "custom");
        await Assert.That(customWithoutAlphabet.Status).IsEqualTo("invalid_request");
        await Assert.That(customWithoutAlphabet.Error ?? string.Empty)
            .Contains("requires the alphabet object");

        var combined = await BrainfuckMcpTools.RunAsync(
            "+", syntax: "standard", alphabet: ArrowsAlphabet());
        await Assert.That(combined.Status).IsEqualTo("invalid_request");
        await Assert.That(combined.Error ?? string.Empty)
            .Contains("cannot be combined");
    }

    [Test]
    public async Task TryResolveSyntax_Matrix()
    {
        // Unspecified stays null so resume accepts the token syntax;
        // an empty or whitespace syntax is unspecified too.
        await Assert.That(BrainfuckMcpTools.TryResolveSyntax(
            null, null, out var unspecified, out _)).IsTrue();
        await Assert.That(unspecified).IsNull();
        await Assert.That(BrainfuckMcpTools.TryResolveSyntax(
            "  ", null, out var blank, out _)).IsTrue();
        await Assert.That(blank).IsNull();

        // Preset names are trimmed and case-insensitive.
        await Assert.That(BrainfuckMcpTools.TryResolveSyntax(
            " Standard ", null, out var standard, out _)).IsTrue();
        await Assert.That(standard).IsEqualTo(new BrainfuckOptions());
        await Assert.That(BrainfuckMcpTools.TryResolveSyntax(
            "OOK", null, out var ook, out _)).IsTrue();
        await Assert.That(ook).IsEqualTo(BrainfuckAlphabet.Ook.ToOptions());

        // A missing alphabet field, an empty token, a duplicate
        // token, and an over-length token are all rejected.
        var missing = ArrowsAlphabet() with { End = null };
        await Assert.That(BrainfuckMcpTools.TryResolveSyntax(
            null, missing, out _, out var missingError)).IsFalse();
        await Assert.That(missingError).Contains("alphabet requires");

        var empty = ArrowsAlphabet() with { Input = string.Empty };
        await Assert.That(BrainfuckMcpTools.TryResolveSyntax(
            "custom", empty, out _, out var emptyError)).IsFalse();
        await Assert.That(emptyError).Contains("Invalid custom alphabet");

        var duplicate = ArrowsAlphabet() with { End = "始" };
        await Assert.That(BrainfuckMcpTools.TryResolveSyntax(
            null, duplicate, out _, out var duplicateError)).IsFalse();
        await Assert.That(duplicateError).Contains("pairwise distinct");

        var tooLong = ArrowsAlphabet() with
        {
            Begin = new string('始', BrainfuckMcpTools.MaxAlphabetTokenLength + 1),
        };
        await Assert.That(BrainfuckMcpTools.TryResolveSyntax(
            null, tooLong, out _, out var tooLongError)).IsFalse();
        await Assert.That(tooLongError).Contains("at most 1024");
    }

    [Test]
    public async Task StateAsync_StepToken_ReportsEnvelope()
    {
        var paused = await BrainfuckMcpTools.StepAsync("++>+.", steps: 3);
        await Assert.That(paused.StateToken).IsNotNull();

        var result = await BrainfuckMcpTools.StateAsync(state: paused.StateToken);

        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.Error).IsNull();
        var state = result.State ?? throw new InvalidOperationException("state missing");
        await Assert.That(state.FormatVersion).IsEqualTo(1);
        await Assert.That(state.Language).IsEqualTo(1);
        await Assert.That(state.Source).IsEqualTo("++>+.");
        await Assert.That(state.Syntax).IsNull();
        await Assert.That(state.CustomAlphabet).IsNull();
        await Assert.That(state.Steps).IsEqualTo(3);
        await Assert.That(state.State.SequenceIndex).IsEqualTo(3);
        await Assert.That(state.State.Pointer).IsEqualTo(1);
        // Trailing zero cells are trimmed from t; tl keeps the
        // full tape length.
        await Assert.That(state.State.Tape).IsEquivalentTo([2]);
        await Assert.That(state.State.TapeLength).IsEqualTo(2);
    }

    [Test]
    public async Task StateAsync_HashOnlyToken_ReportsHashAndChecksSource()
    {
        var paused = await BrainfuckMcpTools.StepAsync(
            "++>+.", steps: 3, includeStateSource: false);
        await Assert.That(paused.StateToken).IsNotNull();

        var result = await BrainfuckMcpTools.StateAsync(state: paused.StateToken);
        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.State?.Source).IsNull();
        await Assert.That(result.State?.SourceHash).IsNotNull();
        await Assert.That(result.State?.SourceHash?.Length).IsEqualTo(32);

        var matching = await BrainfuckMcpTools.StateAsync(
            state: paused.StateToken, source: "++>+.");
        await Assert.That(matching.Status).IsEqualTo("completed");

        var mismatched = await BrainfuckMcpTools.StateAsync(
            state: paused.StateToken, source: "++>+");
        await Assert.That(mismatched.Status).IsEqualTo("invalid_request");
        await Assert.That(mismatched.State).IsNull();
    }

    [Test]
    public async Task StateAsync_CustomAndOokTokens_ReportSyntax()
    {
        var custom = await BrainfuckMcpTools.StepAsync(
            "↑↑出", steps: 1, alphabet: ArrowsAlphabet());
        var customState = await BrainfuckMcpTools.StateAsync(state: custom.StateToken);
        await Assert.That(customState.State?.Syntax).IsNull();
        await Assert.That(customState.State?.CustomAlphabet?.IncrementCurrent)
            .IsEqualTo("↑");

        var ook = await BrainfuckMcpTools.StepAsync(
            "Ook. Ook. Ook! Ook.", steps: 1, syntax: "ook");
        var ookState = await BrainfuckMcpTools.StateAsync(state: ook.StateToken);
        await Assert.That(ookState.State?.Syntax).IsEqualTo("ook");
        await Assert.That(ookState.State?.CustomAlphabet).IsNull();
    }

    [Test]
    public async Task StateAsync_InvalidArguments_AreInvalidRequest()
    {
        var missing = await BrainfuckMcpTools.StateAsync();
        await Assert.That(missing.Status).IsEqualTo("invalid_request");
        await Assert.That(missing.Error ?? string.Empty).Contains("state is required");

        var garbage = await BrainfuckMcpTools.StateAsync(state: "not-a-token");
        await Assert.That(garbage.Status).IsEqualTo("invalid_request");
        await Assert.That(garbage.State).IsNull();

        var longSource = await BrainfuckMcpTools.StateAsync(
            state: "not-a-token",
            source: new string('+', BrainfuckMcpTools.MaxSourceLength + 1));
        await Assert.That(longSource.Status).IsEqualTo("invalid_request");
        await Assert.That(longSource.Error ?? string.Empty).Contains("source must be");
    }

    [Test]
    public async Task StateAsync_EmbeddedSourceOverLimit_IsInvalidRequest()
    {
        var options = new BrainfuckOptions();
        var source = new string('+', BrainfuckMcpTools.MaxSourceLength + 1);
        var context = new BrainfuckContext(
            new BrainfuckSequenceEnumerable(source, options)
                .Select(static v => v.Sequence).ToArray().AsMemory(),
            Stack: [0], SequencesIndex: 0, StackIndex: 0);
        await Assert.That(BrainfuckStateToken.TryIssue(
            source, options, context, steps: 0, inputConsumed: 0,
            lastCommandCode: -1, inputClosed: false, includeSource: true,
            out var token, out _)).IsTrue();

        var result = await BrainfuckMcpTools.StateAsync(state: token);
        await Assert.That(result.Status).IsEqualTo("invalid_request");
        await Assert.That(result.Error ?? string.Empty).Contains("size limit");
    }

    [Test]
    public async Task RunAsync_CustomAlphabet_LongestMatchWins()
    {
        // IncrementCurrent is "++" and IncrementPointer is "+":
        // the source "++." is one increment then output, not two
        // pointer moves.
        var alphabet = new BrainfuckCustomAlphabet(
            IncrementPointer: "+",
            DecrementPointer: "<",
            IncrementCurrent: "++",
            DecrementCurrent: "-",
            Output: ".",
            Input: ",",
            Begin: "[",
            End: "]");

        var result = await BrainfuckMcpTools.RunAsync("++.", alphabet: alphabet);

        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.OutputBase64).IsEqualTo("AQ==");
        await Assert.That(result.Steps).IsEqualTo(2);
    }

    [Test]
    public async Task StepAsync_HashOnlyCustomToken_ResumeSyntaxMatching()
    {
        var paused = await BrainfuckMcpTools.StepAsync(
            "↑↑出", steps: 1, alphabet: ArrowsAlphabet(),
            includeStateSource: false);
        await Assert.That(paused.StateToken).IsNotNull();

        var withoutSource = await BrainfuckMcpTools.StepAsync(
            state: paused.StateToken, advanceSteps: 10);
        await Assert.That(withoutSource.Status).IsEqualTo("invalid_request");
        await Assert.That(withoutSource.Error ?? string.Empty)
            .Contains("source is required");

        var wrongSyntax = await BrainfuckMcpTools.StepAsync(
            "↑↑出", state: paused.StateToken, advanceSteps: 10,
            syntax: "standard");
        await Assert.That(wrongSyntax.Status).IsEqualTo("invalid_request");
        await Assert.That(wrongSyntax.Error ?? string.Empty).Contains("do not match");

        var resumed = await BrainfuckMcpTools.StepAsync(
            "↑↑出", state: paused.StateToken, advanceSteps: 10,
            alphabet: ArrowsAlphabet());
        await Assert.That(resumed.Status).IsEqualTo("completed");
        await Assert.That(resumed.OutputBase64).IsEqualTo("Ag==");
    }

    [Test]
    public async Task StepAsync_ResumeWithDifferentCustomAlphabet_IsInvalidRequest()
    {
        var paused = await BrainfuckMcpTools.StepAsync(
            "↑↑出", steps: 1, alphabet: ArrowsAlphabet());
        await Assert.That(paused.StateToken).IsNotNull();

        var different = ArrowsAlphabet() with { Output = "吐" };
        var result = await BrainfuckMcpTools.StepAsync(
            state: paused.StateToken, advanceSteps: 10, alphabet: different);

        await Assert.That(result.Status).IsEqualTo("invalid_request");
        await Assert.That(result.Error ?? string.Empty).Contains("do not match");
    }

    [Test]
    public async Task TryResolveSyntax_BoundaryAndCombinationCases()
    {
        // A token of exactly the cap length is accepted.
        var atCap = ArrowsAlphabet() with
        {
            Begin = new string('始', BrainfuckMcpTools.MaxAlphabetTokenLength),
        };
        await Assert.That(BrainfuckMcpTools.TryResolveSyntax(
            null, atCap, out var options, out _)).IsTrue();
        await Assert.That(options?.Begin?.Length)
            .IsEqualTo(BrainfuckMcpTools.MaxAlphabetTokenLength);

        // A preset name combined with the alphabet object is
        // rejected, as is an unpaired surrogate token.
        await Assert.That(BrainfuckMcpTools.TryResolveSyntax(
            "ook", ArrowsAlphabet(), out _, out var combinedError)).IsFalse();
        await Assert.That(combinedError).Contains("cannot be combined");

        var surrogate = ArrowsAlphabet() with { Begin = "\uD800" };
        await Assert.That(BrainfuckMcpTools.TryResolveSyntax(
            null, surrogate, out _, out var surrogateError)).IsFalse();
        await Assert.That(surrogateError).Contains("unpaired surrogates");

        var lowSurrogate = ArrowsAlphabet() with { End = "x\uDC00" };
        await Assert.That(BrainfuckMcpTools.TryResolveSyntax(
            null, lowSurrogate, out _, out var lowError)).IsFalse();
        await Assert.That(lowError).Contains("unpaired surrogates");

        // A well-formed surrogate pair is fine.
        var pair = ArrowsAlphabet() with { Begin = "\uD83D\uDE00" };
        await Assert.That(BrainfuckMcpTools.TryResolveSyntax(
            null, pair, out _, out _)).IsTrue();
    }

    [Test]
    public async Task StateAsync_CompletedAndEmbeddedSourceChecks()
    {
        var options = new BrainfuckOptions();
        var context = new BrainfuckContext(
            new BrainfuckSequenceEnumerable("+.", options)
                .Select(static v => v.Sequence).ToArray().AsMemory(),
            Stack: [1], SequencesIndex: 2, StackIndex: 0);
        await Assert.That(BrainfuckStateToken.TryIssue(
            "+.", options, context, steps: 2, inputConsumed: 0,
            lastCommandCode: (int)BrainfuckSequence.Output,
            inputClosed: false, includeSource: true,
            out var token, out _)).IsTrue();

        var completed = await BrainfuckMcpTools.StateAsync(state: token);
        await Assert.That(completed.Status).IsEqualTo("completed");
        await Assert.That(completed.State?.State.SequenceIndex).IsEqualTo(2);

        var matching = await BrainfuckMcpTools.StateAsync(
            state: token, source: "+.");
        await Assert.That(matching.Status).IsEqualTo("completed");

        var mismatched = await BrainfuckMcpTools.StateAsync(
            state: token, source: "+");
        await Assert.That(mismatched.Status).IsEqualTo("invalid_request");
        await Assert.That(mismatched.Error ?? string.Empty).Contains("embedded");

        var otherLanguage = Esolang.Processor.StateTokenFormat.Encode(
            Esolang.Processor.StateTokenLanguage.Piet,
            sourceEmbedded: true, [1, 2, 3]);
        var rejected = await BrainfuckMcpTools.StateAsync(state: otherLanguage);
        await Assert.That(rejected.Status).IsEqualTo("invalid_request");
        await Assert.That(rejected.Error ?? string.Empty)
            .Contains("different language");
    }

    [Test]
    public async Task StateAsync_CancelledToken_Throws()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.That(async () => await BrainfuckMcpTools.StateAsync(
                state: "not-a-token", cancellationToken: cancellation.Token))
            .Throws<OperationCanceledException>();
    }

    [Test]
    public async Task StateAsync_TapeOverCap_IsInvalidRequest()
    {
        // A trimmed tape one cell over the cap (a single non-zero
        // cell at the end) must be rejected before the envelope's
        // tape array is built, so a compressed token cannot amplify
        // into a multi-megabyte response.
        var options = new BrainfuckOptions();
        var tape = new byte[BrainfuckMcpTools.MaxStateTapeLength + 1];
        tape[^1] = 1;
        var context = new BrainfuckContext(
            new BrainfuckSequenceEnumerable("+", options)
                .Select(static v => v.Sequence).ToArray().AsMemory(),
            Stack: ImmutableArray.Create(tape), SequencesIndex: 0, StackIndex: 0);
        await Assert.That(BrainfuckStateToken.TryIssue(
            "+", options, context, steps: 0, inputConsumed: 0,
            lastCommandCode: -1, inputClosed: false,
            includeSource: true, out var token, out _)).IsTrue();

        var result = await BrainfuckMcpTools.StateAsync(state: token);

        await Assert.That(result.Status).IsEqualTo("invalid_request");
        await Assert.That(result.Error ?? string.Empty).Contains("size limit");
    }
}
