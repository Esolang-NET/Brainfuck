using Esolang.Brainfuck.Processor;
using System.Collections.Immutable;

namespace Esolang.Brainfuck.Interpreter.Mcp.Tests;

public class StateTokenTests
{
    // ---------- brainfuck_step state token round trips ----------

    [Test]
    public async Task StepAsync_PausedToken_ResumesIncrementallyToCompletion()
    {
        var paused = await BrainfuckMcpTools.StepAsync("++>+.", steps: 2);
        await Assert.That(paused.Status).IsEqualTo("paused");
        await Assert.That(paused.Steps).IsEqualTo(2);
        await Assert.That(paused.StateToken).IsNotNull();
        await Assert.That(paused.StateTokenUnavailableReason).IsNull();

        var advanced = await BrainfuckMcpTools.StepAsync(
            state: paused.StateToken, advanceSteps: 1);
        await Assert.That(advanced.Status).IsEqualTo("paused");
        await Assert.That(advanced.Steps).IsEqualTo(3);
        await Assert.That(advanced.RequestedSteps).IsEqualTo(3);
        await Assert.That(advanced.OutputText).IsEqualTo(string.Empty);
        var advancedState = advanced.State ?? throw new InvalidOperationException("state missing");
        await Assert.That(advancedState.LastCommand).IsEqualTo(">");
        await Assert.That(advancedState.Pointer).IsEqualTo(1);

        var completed = await BrainfuckMcpTools.StepAsync(
            state: advanced.StateToken, advanceSteps: 100);
        await Assert.That(completed.Status).IsEqualTo("completed");
        await Assert.That(completed.Steps).IsEqualTo(5);
        await Assert.That(completed.RequestedSteps).IsEqualTo(103);
        await Assert.That(completed.OutputBase64).IsEqualTo("AQ==");
        await Assert.That(completed.StateToken).IsNull();
        await Assert.That(completed.StateTokenUnavailableReason).IsNull();
    }

    [Test]
    public async Task StepAsync_ResumeDefaultsAndClampsAdvanceSteps()
    {
        var paused = await BrainfuckMcpTools.StepAsync("+[]", steps: 10);
        var resumed = await BrainfuckMcpTools.StepAsync(state: paused.StateToken);
        await Assert.That(resumed.Status).IsEqualTo("paused");
        await Assert.That(resumed.Steps).IsEqualTo(10 + BrainfuckMcpTools.DefaultAdvanceSteps);
        await Assert.That(resumed.RequestedSteps).IsEqualTo(10 + BrainfuckMcpTools.DefaultAdvanceSteps);

        var clamped = await BrainfuckMcpTools.StepAsync(
            state: paused.StateToken, advanceSteps: long.MaxValue, timeoutMs: 200);
        await Assert.That(clamped.RequestedSteps).IsEqualTo(10 + BrainfuckMcpTools.MaxStepsCap);
    }

    [Test]
    public async Task StepAsync_ZeroAdvance_ObservesResumedState()
    {
        var paused = await BrainfuckMcpTools.StepAsync(">>>+<<<", steps: 4);
        var observed = await BrainfuckMcpTools.StepAsync(
            state: paused.StateToken, advanceSteps: 0);
        await Assert.That(observed.Status).IsEqualTo("paused");
        await Assert.That(observed.Steps).IsEqualTo(4);
        var state = observed.State ?? throw new InvalidOperationException("state missing");
        await Assert.That(state.Pointer).IsEqualTo(3);
        await Assert.That(state.Cell).IsEqualTo(1);
        await Assert.That(state.LastCommand).IsEqualTo("+");
        await Assert.That(observed.StateToken).IsNotNull();
    }

    [Test]
    public async Task StepAsync_TrailingZeroTape_RestoresPointerExtent()
    {
        var paused = await BrainfuckMcpTools.StepAsync(">>>>+", steps: 4);
        var observed = await BrainfuckMcpTools.StepAsync(
            state: paused.StateToken, advanceSteps: 0);
        var state = observed.State ?? throw new InvalidOperationException("state missing");
        await Assert.That(state.Pointer).IsEqualTo(4);
        await Assert.That(state.TapeLength).IsEqualTo(5);
    }

    [Test]
    public async Task StepAsync_WaitingInputToken_ResumesWithAppendedInputOnly()
    {
        var waiting = await BrainfuckMcpTools.StepAsync(",[.,]", input: "Hi", steps: 100);
        await Assert.That(waiting.Status).IsEqualTo("waiting_input");
        await Assert.That(waiting.OutputText).IsEqualTo("Hi");
        await Assert.That(waiting.InputConsumed).IsEqualTo(2);
        await Assert.That(waiting.StateToken).IsNotNull();

        var appended = await BrainfuckMcpTools.StepAsync(
            state: waiting.StateToken, input: "!", advanceSteps: 100);
        await Assert.That(appended.Status).IsEqualTo("waiting_input");
        // Only the increment produced by this call, not the full output.
        await Assert.That(appended.OutputText).IsEqualTo("!");
        await Assert.That(appended.InputConsumed).IsEqualTo(3);

        var closed = await BrainfuckMcpTools.StepAsync(
            state: appended.StateToken, advanceSteps: 100, inputClosed: true);
        await Assert.That(closed.Status).IsEqualTo("completed");
        await Assert.That(closed.OutputText).IsEqualTo(string.Empty);
        await Assert.That(closed.InputConsumed).IsEqualTo(3);
    }

    [Test]
    public async Task StepAsync_HashOnlyToken_RequiresMatchingSource()
    {
        var paused = await BrainfuckMcpTools.StepAsync(
            "++>+.", steps: 2, includeStateSource: false);
        await Assert.That(paused.StateToken).IsNotNull();

        var missing = await BrainfuckMcpTools.StepAsync(
            state: paused.StateToken, advanceSteps: 100);
        await Assert.That(missing.Status).IsEqualTo("invalid_request");
        await Assert.That(missing.Error ?? string.Empty).Contains("source is required");
        await Assert.That(missing.StateToken).IsNull();

        var mismatched = await BrainfuckMcpTools.StepAsync(
            "++>+,", state: paused.StateToken, advanceSteps: 100);
        await Assert.That(mismatched.Status).IsEqualTo("invalid_request");
        await Assert.That(mismatched.Error ?? string.Empty).Contains("does not match");

        var completed = await BrainfuckMcpTools.StepAsync(
            "++>+.", state: paused.StateToken, advanceSteps: 100);
        await Assert.That(completed.Status).IsEqualTo("completed");
        await Assert.That(completed.OutputBase64).IsEqualTo("AQ==");
    }

    [Test]
    public async Task StepAsync_EmbeddedToken_RejectsMismatchedSourceAcceptsSame()
    {
        var paused = await BrainfuckMcpTools.StepAsync("++>+.", steps: 2);

        var mismatched = await BrainfuckMcpTools.StepAsync(
            "++>+,", state: paused.StateToken, advanceSteps: 100);
        await Assert.That(mismatched.Status).IsEqualTo("invalid_request");
        await Assert.That(mismatched.Error ?? string.Empty).Contains("embedded");

        var completed = await BrainfuckMcpTools.StepAsync(
            "++>+.", state: paused.StateToken, advanceSteps: 100);
        await Assert.That(completed.Status).IsEqualTo("completed");
    }

    [Test]
    public async Task StepAsync_ResumeCanDowngradeToHashOnlyToken()
    {
        var paused = await BrainfuckMcpTools.StepAsync("+[]", steps: 10);
        var resumed = await BrainfuckMcpTools.StepAsync(
            state: paused.StateToken, advanceSteps: 10, includeStateSource: false);
        await Assert.That(resumed.StateToken).IsNotNull();

        var missing = await BrainfuckMcpTools.StepAsync(
            state: resumed.StateToken, advanceSteps: 10);
        await Assert.That(missing.Status).IsEqualTo("invalid_request");
        await Assert.That(missing.Error ?? string.Empty).Contains("source is required");
    }

    [Test]
    public async Task StepAsync_OutputLimitToken_ResumesPastOutput()
    {
        var limited = await BrainfuckMcpTools.StepAsync(
            "+.+.", steps: 100, maxOutputBytes: 1);
        await Assert.That(limited.Status).IsEqualTo("output_limit");
        await Assert.That(limited.OutputBase64).IsEqualTo("AQ==");
        await Assert.That(limited.StateToken).IsNotNull();

        var completed = await BrainfuckMcpTools.StepAsync(
            state: limited.StateToken, advanceSteps: 100, maxOutputBytes: 10);
        await Assert.That(completed.Status).IsEqualTo("completed");
        await Assert.That(completed.OutputBase64).IsEqualTo("Ag==");
    }

    [Test]
    public async Task StepAsync_TimeoutToken_Resumes()
    {
        var timedOut = await BrainfuckMcpTools.StepAsync(
            "+[]", steps: BrainfuckMcpTools.MaxStepsCap, timeoutMs: 200);
        await Assert.That(timedOut.Status).IsEqualTo("timeout");
        await Assert.That(timedOut.StateToken).IsNotNull();

        var resumed = await BrainfuckMcpTools.StepAsync(
            state: timedOut.StateToken, advanceSteps: 10);
        await Assert.That(resumed.Status).IsEqualTo("paused");
        await Assert.That(resumed.Steps).IsEqualTo(timedOut.Steps + 10);
    }

    [Test]
    public async Task StepAsync_TamperedOrGarbageToken_IsInvalidRequest()
    {
        var paused = await BrainfuckMcpTools.StepAsync("++>+.", steps: 2);
        var token = paused.StateToken ?? throw new InvalidOperationException("token missing");
        var middle = token.Length / 2;
        var replacement = token[middle] == '2' ? '3' : '2';
        var tampered = token[..middle] + replacement + token[(middle + 1)..];

        foreach (var bad in new[] { tampered, token[..^3], "0OIl", string.Empty, "1" })
        {
            var result = await BrainfuckMcpTools.StepAsync(state: bad, advanceSteps: 10);
            await Assert.That(result.Status).IsEqualTo("invalid_request");
            await Assert.That(result.Error ?? string.Empty).Contains("malformed");
            await Assert.That(result.State).IsNull();
            await Assert.That(result.StateToken).IsNull();
            await Assert.That(result.RequestedSteps).IsEqualTo(10);
        }
    }

    [Test]
    public async Task StepAsync_OtherLanguageToken_IsInvalidRequest()
    {
        // Piet language tag (2) and Funge language tag (3) tokens must
        // be rejected as a language mismatch, not as malformed.
        foreach (var tag in new byte[] { 2, 3 })
        {
            var token = StateTokenFormat.Encode(tag, sourceEmbedded: true, [1, 2, 3]);
            var result = await BrainfuckMcpTools.StepAsync(state: token, advanceSteps: 10);
            await Assert.That(result.Status).IsEqualTo("invalid_request");
            await Assert.That(result.Error ?? string.Empty).Contains("different language");
        }
    }

    [Test]
    public async Task StepAsync_ArgumentCombinations_AreValidated()
    {
        var paused = await BrainfuckMcpTools.StepAsync("+", steps: 0);

        var both = await BrainfuckMcpTools.StepAsync(
            "+", steps: 1, state: paused.StateToken);
        await Assert.That(both.Status).IsEqualTo("invalid_request");
        await Assert.That(both.Error ?? string.Empty).Contains("cannot be combined");

        var advanceOnly = await BrainfuckMcpTools.StepAsync("+", advanceSteps: 1);
        await Assert.That(advanceOnly.Status).IsEqualTo("invalid_request");
        await Assert.That(advanceOnly.Error ?? string.Empty).Contains("advanceSteps");

        var noSource = await BrainfuckMcpTools.StepAsync();
        await Assert.That(noSource.Status).IsEqualTo("invalid_request");
        await Assert.That(noSource.Error ?? string.Empty).Contains("source is required");
        await Assert.That(noSource.RequestedSteps).IsEqualTo(BrainfuckMcpTools.DefaultSteps);

        var negative = await BrainfuckMcpTools.StepAsync(
            state: paused.StateToken, advanceSteps: -1);
        await Assert.That(negative.Status).IsEqualTo("invalid_request");
        await Assert.That(negative.RequestedSteps).IsEqualTo(0);
    }

    [Test]
    public async Task RunAsync_NullSource_IsInvalidRequest()
    {
        var result = await BrainfuckMcpTools.RunAsync(null!);
        await Assert.That(result.Status).IsEqualTo("invalid_request");
    }

    [Test]
    public async Task IssueStateToken_OversizedState_ReportsUnavailable()
    {
        var tape = new byte[800_000];
        new Random(42).NextBytes(tape);
        var context = new Processor.BrainfuckContext(
            new BrainfuckSequence[] { BrainfuckSequence.IncrementCurrent }.AsMemory(),
            ImmutableArray.Create(tape),
            SequencesIndex: 0,
            StackIndex: 0);
        var (token, reason) = BrainfuckMcpTools.IssueStateToken(
            "paused", "+", context, steps: 1, inputConsumed: 0,
            lastCommandCode: 3, inputClosed: false, includeSource: false);
        await Assert.That(token).IsNull();
        await Assert.That(reason ?? string.Empty).Contains("too large");
    }
    [Test]
    public async Task StepAsync_ChunkedResume_MatchesReExecution()
    {
        // Pointer backtracking over zero cells, comments, loops, I/O:
        // chunked resume must report the same state as re-execution,
        // including tapeLength (trailing zero cells are restored).
        const string source = ">>>><<<<++[>+<-]>.comment,";
        var whole = await BrainfuckMcpTools.StepAsync(source, input: "A", steps: 10_000);
        await Assert.That(whole.Status).IsEqualTo("completed");

        string? token = null;
        BrainfuckStepResult? last = null;
        var output = new List<byte>();
        for (var chunk = 0; chunk < 50; chunk++)
        {
            last = token is null
                ? await BrainfuckMcpTools.StepAsync(source, input: "A", steps: 3)
                : await BrainfuckMcpTools.StepAsync(
                    state: token,
                    // Input starts at the inputConsumed offset: keep
                    // passing "A" until it has been consumed.
                    input: last!.InputConsumed == 0 ? "A" : null,
                    advanceSteps: 3);
            output.AddRange(Convert.FromBase64String(last.OutputBase64));
            token = last.StateToken;
            if (last.Status == "completed")
                break;
        }
        var finished = last ?? throw new InvalidOperationException("no result");
        await Assert.That(finished.Status).IsEqualTo("completed");
        await Assert.That(finished.Steps).IsEqualTo(whole.Steps);
        await Assert.That(finished.InputConsumed).IsEqualTo(whole.InputConsumed);
        await Assert.That(Convert.ToBase64String([.. output])).IsEqualTo(whole.OutputBase64);
        var wholeState = whole.State ?? throw new InvalidOperationException("state missing");
        var chunkedState = finished.State ?? throw new InvalidOperationException("state missing");
        await Assert.That(chunkedState.TapeLength).IsEqualTo(wholeState.TapeLength);
        await Assert.That(chunkedState.Tape.SequenceEqual(wholeState.Tape)).IsTrue();
        await Assert.That(chunkedState.Pointer).IsEqualTo(wholeState.Pointer);
    }

    [Test]
    public async Task StepAsync_TapeLengthSurvivesResumePastZeroCells()
    {
        var paused = await BrainfuckMcpTools.StepAsync(">>>><<<<+", steps: 8);
        var observed = await BrainfuckMcpTools.StepAsync(
            state: paused.StateToken, advanceSteps: 0);
        var state = observed.State ?? throw new InvalidOperationException("state missing");
        await Assert.That(state.TapeLength).IsEqualTo(5);
        await Assert.That(state.Pointer).IsEqualTo(0);
    }

    [Test]
    public async Task StepAsync_InputClosedPersistsAcrossResume()
    {
        // Pause after declaring the input closed; resuming without
        // repeating inputClosed must keep EOF-as-NUL behavior, and
        // appending input must be rejected.
        var paused = await BrainfuckMcpTools.StepAsync(
            ",.,.", input: "A", steps: 2, inputClosed: true);
        await Assert.That(paused.Status).IsEqualTo("paused");
        await Assert.That(paused.OutputText).IsEqualTo("A");

        var completed = await BrainfuckMcpTools.StepAsync(
            state: paused.StateToken, advanceSteps: 100);
        await Assert.That(completed.Status).IsEqualTo("completed");
        await Assert.That(completed.OutputBase64).IsEqualTo("AA==");

        var appended = await BrainfuckMcpTools.StepAsync(
            state: paused.StateToken, input: "B", advanceSteps: 100);
        await Assert.That(appended.Status).IsEqualTo("invalid_request");
        await Assert.That(appended.Error ?? string.Empty).Contains("inputClosed");
        await Assert.That(appended.RequestedSteps).IsEqualTo(paused.Steps + 100);
    }

    [Test]
    public async Task StepAsync_UnconsumedInput_ResumeFromConsumedOffset()
    {
        var paused = await BrainfuckMcpTools.StepAsync(",,.", input: "AB", steps: 1);
        await Assert.That(paused.Status).IsEqualTo("paused");
        await Assert.That(paused.InputConsumed).IsEqualTo(1);

        // The token does not store the unconsumed "B"; the caller
        // passes input starting at the inputConsumed offset.
        var completed = await BrainfuckMcpTools.StepAsync(
            state: paused.StateToken, input: "B", advanceSteps: 100);
        await Assert.That(completed.Status).IsEqualTo("completed");
        await Assert.That(completed.OutputText).IsEqualTo("B");
        await Assert.That(completed.InputConsumed).IsEqualTo(2);
    }

    [Test]
    public async Task StepAsync_CommentAndInitialTokens_Resume()
    {
        var initial = await BrainfuckMcpTools.StepAsync("a+", steps: 0);
        var afterComment = await BrainfuckMcpTools.StepAsync(
            state: initial.StateToken, advanceSteps: 1);
        await Assert.That(afterComment.Status).IsEqualTo("paused");
        var state = afterComment.State ?? throw new InvalidOperationException("state missing");
        await Assert.That(state.LastCommand).IsEqualTo("comment");

        var observed = await BrainfuckMcpTools.StepAsync(
            state: afterComment.StateToken, advanceSteps: 0);
        var observedState = observed.State ?? throw new InvalidOperationException("state missing");
        await Assert.That(observedState.LastCommand).IsEqualTo("comment");
    }

    [Test]
    public async Task StepAsync_HashOnlyToken_CanUpgradeToEmbedded()
    {
        var paused = await BrainfuckMcpTools.StepAsync(
            "+[]", steps: 10, includeStateSource: false);
        var resumed = await BrainfuckMcpTools.StepAsync(
            "+[]", state: paused.StateToken, advanceSteps: 10);
        await Assert.That(resumed.StateToken).IsNotNull();

        var withoutSource = await BrainfuckMcpTools.StepAsync(
            state: resumed.StateToken, advanceSteps: 10);
        await Assert.That(withoutSource.Status).IsEqualTo("paused");
    }

    [Test]
    public async Task IssueStateToken_RuntimeErrorAndLimits_ReportUnavailable()
    {
        var context = new Processor.BrainfuckContext(
            new BrainfuckSequence[] { BrainfuckSequence.IncrementCurrent }.AsMemory(),
            [0],
            SequencesIndex: 0,
            StackIndex: 0);
        var (errorToken, errorReason) = BrainfuckMcpTools.IssueStateToken(
            "runtime_error", "+", context, steps: 1, inputConsumed: 0,
            lastCommandCode: 3, inputClosed: false, includeSource: true);
        await Assert.That(errorToken).IsNull();
        await Assert.That(errorReason ?? string.Empty).Contains("runtime error");

        // States past the decode caps are not issued tokens that the
        // server itself would reject as malformed.
        foreach (var (steps, consumed) in new[]
        {
            (BrainfuckStateToken.MaxCumulativeCount + 1, 0L),
            (0L, BrainfuckStateToken.MaxCumulativeCount + 1),
            (-1L, 0L),
            (0L, -1L),
        })
        {
            var (token, reason) = BrainfuckMcpTools.IssueStateToken(
                "paused", "+", context, steps, consumed,
                lastCommandCode: 3, inputClosed: false, includeSource: true);
            await Assert.That(token).IsNull();
            await Assert.That(reason ?? string.Empty).Contains("limits");
        }

        var (defaultToken, defaultReason) = BrainfuckMcpTools.IssueStateToken(
            "paused", "+", default, steps: 0, inputConsumed: 0,
            lastCommandCode: -1, inputClosed: false, includeSource: true);
        await Assert.That(defaultToken).IsNull();
        await Assert.That(defaultReason ?? string.Empty).Contains("limits");
    }

    [Test]
    public async Task StepAsync_EmbeddedSourceOverLimit_IsInvalidRequest()
    {
        // The Processor layer decodes any embedded source; the MCP
        // source length limit is enforced by the tool.
        var writer = new StateTokenPayloadWriter();
        writer.WriteString(new string('+', BrainfuckMcpTools.MaxSourceLength + 1));
        writer.WriteSigned(0);
        writer.WriteSigned(0);
        writer.WriteSigned(0);
        writer.WriteSigned(0);
        writer.WriteSigned(-1);
        writer.WriteSigned(1);
        writer.WriteUnsigned(0);
        writer.WriteBytes([0]);
        var token = StateTokenFormat.Encode(1, sourceEmbedded: true, writer.ToArray());
        var result = await BrainfuckMcpTools.StepAsync(state: token, advanceSteps: 1);
        await Assert.That(result.Status).IsEqualTo("invalid_request");
        await Assert.That(result.Error ?? string.Empty).Contains("size limit");
    }
}
