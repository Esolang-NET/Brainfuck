using Esolang.Processor;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using System.IO.Pipes;
using System.Text;
using System.Threading.Channels;

namespace Esolang.Brainfuck.Interpreter.Mcp.Tests;

public class BrainfuckMcpToolsTests
{
    [Test]
    public async Task RunAsync_HelloWorld_Completes()
    {
        var result = await BrainfuckMcpTools.RunAsync(
            "++++++++[>++++[>++>+++>+++>+<<<<-]>+>+>->>+[<]<-]>>.>---.+++++++..+++." +
            ">>.<-.<.+++.------.--------.>>+.>++.");

        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.OutputText).IsEqualTo("Hello World!\n");
        await Assert.That(result.OutputBase64).IsEqualTo("SGVsbG8gV29ybGQhCg==");
        await Assert.That(result.Truncated).IsFalse();
        await Assert.That(result.Error).IsNull();
    }

    [Test]
    public async Task RunAsync_EchoInput_Completes()
    {
        var result = await BrainfuckMcpTools.RunAsync(",[.,]", input: "Hi!");

        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.OutputText).IsEqualTo("Hi!");
    }

    [Test]
    public async Task RunAsync_InfiniteLoop_HitsStepLimit()
    {
        var result = await BrainfuckMcpTools.RunAsync("+[]", maxSteps: 10_000);

        await Assert.That(result.Status).IsEqualTo("step_limit");
        await Assert.That(result.Steps).IsEqualTo(10_000);
    }

    [Test]
    public async Task RunCore_UnexpectedFault_ReportsRuntimeError()
    {
        // No valid Brainfuck program faults at runtime, so the
        // defensive runtime_error path is exercised through the
        // internal core with a null input buffer, simulating an
        // unexpected fault instead of crashing the server.
        var result = await BrainfuckMcpTools.RunCore(
            ",", null!, maxSteps: 100, timeoutMs: 5_000,
            maxOutputBytes: 65_536, cancellationToken: default);

        await Assert.That(result.Status).IsEqualTo("runtime_error");
        await Assert.That(result.Error).IsNotNull();
        await Assert.That(result.StateToken).IsNull();
        await Assert.That(result.StateTokenUnavailableReason ?? string.Empty)
            .Contains("runtime error");
    }

    [Test]
    public async Task RunAsync_EndlessOutput_HitsOutputLimit()
    {
        var result = await BrainfuckMcpTools.RunAsync("+[.+]", maxOutputBytes: 16);

        await Assert.That(result.Status).IsEqualTo("output_limit");
        await Assert.That(result.Truncated).IsTrue();
        await Assert.That(Convert.FromBase64String(result.OutputBase64).Length).IsEqualTo(16);
    }

    [Test]
    public async Task RunAsync_InfiniteLoop_TimesOut()
    {
        // timeoutMs: 1 is deterministic, not racy: the timeout is
        // armed after parsing and bounds execution only, the loop
        // never completes, and the 100M step cap cannot be reached
        // within 1 ms (a longer timeout only widens the window in
        // which a fast runner reaches the cap first and reports
        // step_limit instead).
        var result = await BrainfuckMcpTools.RunAsync("+[]", maxSteps: BrainfuckMcpTools.MaxStepsCap, timeoutMs: 1);

        await Assert.That(result.Status).IsEqualTo("timeout");
    }

    [Test]
    public async Task RunAsync_NonPositiveLimit_IsInvalidRequest()
    {
        var result = await BrainfuckMcpTools.RunAsync("+", maxSteps: 0);

        await Assert.That(result.Status).IsEqualTo("invalid_request");
    }

    [Test]
    public async Task RunAsync_JapaneseEcho_RoundTripsUtf8()
    {
        var result = await BrainfuckMcpTools.RunAsync(",[.,]", input: "こんにちは");

        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.OutputText).IsEqualTo("こんにちは");
        await Assert.That(result.OutputBase64)
            .IsEqualTo(Convert.ToBase64String(Encoding.UTF8.GetBytes("こんにちは")));
    }

    [Test]
    public async Task RunAsync_OutputLimit_StepsCountExecutedOnly()
    {
        // +, ., + execute; the second '.' is not executed (output limit).
        var result = await BrainfuckMcpTools.RunAsync("+.+.", maxOutputBytes: 1);

        await Assert.That(result.Status).IsEqualTo("output_limit");
        await Assert.That(result.Steps).IsEqualTo(3);
        await Assert.That(result.Truncated).IsTrue();
    }

    [Test]
    public async Task RunAsync_ExactlyAtLimits_Completes()
    {
        var bySteps = await BrainfuckMcpTools.RunAsync("+.", maxSteps: 2);
        await Assert.That(bySteps.Status).IsEqualTo("completed");
        await Assert.That(bySteps.Steps).IsEqualTo(2);

        var byOutput = await BrainfuckMcpTools.RunAsync("+.+.", maxOutputBytes: 2);
        await Assert.That(byOutput.Status).IsEqualTo("completed");
        await Assert.That(Convert.FromBase64String(byOutput.OutputBase64).Length).IsEqualTo(2);
    }

    [Test]
    public async Task RunAsync_OutputBytesAboveCap_IsClamped()
    {
        // Producing the full 1 MiB cap takes ~5M steps, which can exceed the



        // default 5s timeout on slow (Debug) CI runners; allow the cap.



        var result = await BrainfuckMcpTools.RunAsync(


            "+[>.+<]",

            timeoutMs: BrainfuckMcpTools.TimeoutMsCap,

            maxOutputBytes: int.MaxValue);

        await Assert.That(result.Status).IsEqualTo("output_limit");
        await Assert.That(Convert.FromBase64String(result.OutputBase64).Length)
            .IsEqualTo(BrainfuckMcpTools.MaxOutputBytesCap);
    }

    [Test]
    public async Task RunAsync_NonUtf8Output_IsReplacedInTextButExactInBase64()
    {
        var result = await BrainfuckMcpTools.RunAsync("-.");

        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.OutputText).IsEqualTo("\uFFFD");
        await Assert.That(result.OutputBase64).IsEqualTo("/w==");
    }

    [Test]
    public async Task RunAsync_ReadPastEnd_YieldsNul()
    {
        var result = await BrainfuckMcpTools.RunAsync(",.");

        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.OutputBase64).IsEqualTo("AA==");
    }

    [Test]
    public async Task RunAsync_InputOverUtf8ByteLimit_IsInvalidRequest()
    {
        // 30,000 Japanese characters are 90,000 UTF-8 bytes, over the 65,536-byte cap.
        var result = await BrainfuckMcpTools.RunAsync(",[.,]", input: new string('あ', 30_000));

        await Assert.That(result.Status).IsEqualTo("invalid_request");
    }

    [Test]
    public async Task RunAsync_SourceOverLengthLimit_IsInvalidRequest()
    {
        var result = await BrainfuckMcpTools.RunAsync(
            new string('+', BrainfuckMcpTools.MaxSourceLength + 1));

        await Assert.That(result.Status).IsEqualTo("invalid_request");
        await Assert.That(result.Error ?? string.Empty).Contains("source must be at most");
        await Assert.That(result.Steps).IsEqualTo(0);
    }

    [Test]
    public async Task RunAsync_InputOverLengthLimit_IsInvalidRequest()
    {
        // Length alone exceeds the cap, so the cheap length guard rejects it
        // before UTF-8 encoding (the byte-count guard is covered separately
        // by the Japanese-input test above).
        var result = await BrainfuckMcpTools.RunAsync(
            ",[.,]", input: new string('a', BrainfuckMcpTools.MaxInputBytes + 1));

        await Assert.That(result.Status).IsEqualTo("invalid_request");
        await Assert.That(result.Error ?? string.Empty).Contains("input must be at most");
        await Assert.That(result.Steps).IsEqualTo(0);
    }

    [Test]
    public async Task RunAsync_CallerCancellation_Rethrows()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        var cancelled = false;
        try
        {
            // timeoutMs at the cap so only the caller's token can cancel;
            // host cancellation must propagate, not be reported as timeout.
            await BrainfuckMcpTools.RunAsync(
                "+",
                timeoutMs: BrainfuckMcpTools.TimeoutMsCap,
                cancellationToken: cancellation.Token);
        }
        catch (OperationCanceledException)
        {
            cancelled = true;
        }

        await Assert.That(cancelled).IsTrue();
    }

    [Test]
    public async Task RunAsync_TapeExtendsRightward_ReportsStepLimit()
    {
        // Moving the pointer right on every loop iteration grows the
        // tape without bound (regression: growth was keyed off the
        // instruction index and the run faulted with runtime_error);
        // the step limit must bound it instead.
        var result = await BrainfuckMcpTools.RunAsync(
            "+[>+]", maxSteps: 10_000, timeoutMs: 5_000);

        await Assert.That(result.Status).IsEqualTo("step_limit");
        await Assert.That(result.Steps).IsEqualTo(10_000);
    }

    [Test]
    public async Task StepAsync_PausesAtRequestedStepsWithState()
    {
        var result = await BrainfuckMcpTools.StepAsync("++>+.", steps: 2);

        await Assert.That(result.Status).IsEqualTo("paused");
        await Assert.That(result.Steps).IsEqualTo(2);
        await Assert.That(result.RequestedSteps).IsEqualTo(2);
        await Assert.That(result.OutputText).IsEqualTo(string.Empty);
        await Assert.That(result.InputConsumed).IsEqualTo(0);
        await Assert.That(result.WaitingForInput).IsNull();
        await Assert.That(result.Error).IsNull();
        var state = result.State ?? throw new InvalidOperationException("state missing");
        await Assert.That(state.Tape).IsEquivalentTo([2]);
        await Assert.That(state.TapeStart).IsEqualTo(0);
        await Assert.That(state.TapeLength).IsEqualTo(1);
        await Assert.That(state.Pointer).IsEqualTo(0);
        await Assert.That(state.Cell).IsEqualTo(2);
        await Assert.That(state.SequenceIndex).IsEqualTo(2);
        await Assert.That(state.NextCommand).IsEqualTo(">");
        await Assert.That(state.LastCommand).IsEqualTo("+");
    }

    [Test]
    public async Task StepAsync_ZeroSteps_ObservesInitialState()
    {
        var result = await BrainfuckMcpTools.StepAsync("+.", steps: 0);

        await Assert.That(result.Status).IsEqualTo("paused");
        await Assert.That(result.Steps).IsEqualTo(0);
        var state = result.State ?? throw new InvalidOperationException("state missing");
        await Assert.That(state.Tape).IsEquivalentTo([0]);
        await Assert.That(state.Cell).IsEqualTo(0);
        await Assert.That(state.SequenceIndex).IsEqualTo(0);
        await Assert.That(state.NextCommand).IsEqualTo("+");
        await Assert.That(state.LastCommand).IsNull();
    }

    [Test]
    public async Task StepAsync_CompletesBeforeRequestedSteps()
    {
        var result = await BrainfuckMcpTools.StepAsync("+.", steps: 100);

        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.Steps).IsEqualTo(2);
        await Assert.That(result.RequestedSteps).IsEqualTo(100);
        await Assert.That(result.OutputBase64).IsEqualTo("AQ==");
        var state = result.State ?? throw new InvalidOperationException("state missing");
        await Assert.That(state.NextCommand).IsNull();
        await Assert.That(state.LastCommand).IsEqualTo(".");
        await Assert.That(state.SequenceIndex).IsEqualTo(2);
    }

    [Test]
    public async Task StepAsync_CompletesExactlyAtRequestedSteps()
    {
        var result = await BrainfuckMcpTools.StepAsync("+.", steps: 2);

        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.Steps).IsEqualTo(2);
    }

    [Test]
    public async Task StepAsync_DefaultSteps_PausesAt1000()
    {
        var result = await BrainfuckMcpTools.StepAsync("+[]");

        await Assert.That(result.Status).IsEqualTo("paused");
        await Assert.That(result.Steps).IsEqualTo(BrainfuckMcpTools.DefaultSteps);
        await Assert.That(result.RequestedSteps).IsEqualTo(BrainfuckMcpTools.DefaultSteps);
    }

    [Test]
    public async Task StepAsync_StepsAboveCap_IsClamped()
    {
        var result = await BrainfuckMcpTools.StepAsync("+.", steps: long.MaxValue);

        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.RequestedSteps).IsEqualTo(BrainfuckMcpTools.MaxStepsCap);
    }

    [Test]
    public async Task StepAsync_WaitsForInputThenAdvancesWithAppendedInput()
    {
        // Stateless dialogue: the same call with more input appended
        // re-executes from the start and gets further.
        var waiting = await BrainfuckMcpTools.StepAsync(",[.,]", input: "Hi", steps: 100);

        await Assert.That(waiting.Status).IsEqualTo("waiting_input");
        await Assert.That(waiting.OutputText).IsEqualTo("Hi");
        await Assert.That(waiting.InputConsumed).IsEqualTo(2);
        var waitingFor = waiting.WaitingForInput ?? throw new InvalidOperationException("waitingForInput missing");
        await Assert.That(waitingFor.Kind).IsEqualTo("char");
        var waitingState = waiting.State ?? throw new InvalidOperationException("state missing");
        await Assert.That(waitingState.NextCommand).IsEqualTo(",");
        await Assert.That(waiting.Error).IsNull();

        var advanced = await BrainfuckMcpTools.StepAsync(",[.,]", input: "Hi!", steps: 100, inputClosed: true);

        await Assert.That(advanced.Status).IsEqualTo("completed");
        await Assert.That(advanced.OutputText).IsEqualTo("Hi!");
        await Assert.That(advanced.InputConsumed).IsEqualTo(3);
    }

    [Test]
    public async Task StepAsync_InputClosed_ReadsPastEndAsNul()
    {
        var result = await BrainfuckMcpTools.StepAsync(",.", steps: 10, inputClosed: true);

        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.OutputBase64).IsEqualTo("AA==");
        await Assert.That(result.InputConsumed).IsEqualTo(0);
    }

    [Test]
    public async Task StepAsync_PausedBeforeInput_DoesNotWait()
    {
        // Reaching the requested step count takes precedence over the
        // pending input instruction.
        var result = await BrainfuckMcpTools.StepAsync("+.,", steps: 2);

        await Assert.That(result.Status).IsEqualTo("paused");
        await Assert.That(result.WaitingForInput).IsNull();
        var state = result.State ?? throw new InvalidOperationException("state missing");
        await Assert.That(state.NextCommand).IsEqualTo(",");
    }

    [Test]
    public async Task StepAsync_OutputIsFullPrefixAndLimitKeepsState()
    {
        var prefix = await BrainfuckMcpTools.StepAsync("+.+.+.", steps: 4);
        await Assert.That(prefix.Status).IsEqualTo("paused");
        await Assert.That(prefix.OutputBase64).IsEqualTo("AQI=");

        var limited = await BrainfuckMcpTools.StepAsync("+.+.", steps: 100, maxOutputBytes: 1);
        await Assert.That(limited.Status).IsEqualTo("output_limit");
        await Assert.That(limited.Truncated).IsTrue();
        await Assert.That(limited.Steps).IsEqualTo(3);
        await Assert.That(Convert.FromBase64String(limited.OutputBase64).Length).IsEqualTo(1);
        var state = limited.State ?? throw new InvalidOperationException("state missing");
        await Assert.That(state.NextCommand).IsEqualTo(".");
        await Assert.That(state.LastCommand).IsEqualTo("+");
        await Assert.That(state.Cell).IsEqualTo(2);
    }

    [Test]
    public async Task StepAsync_InfiniteLoop_TimesOutWithState()
    {
        var result = await BrainfuckMcpTools.StepAsync(
            "+[]", steps: BrainfuckMcpTools.MaxStepsCap, timeoutMs: 1);

        await Assert.That(result.Status).IsEqualTo("timeout");
        await Assert.That(result.Steps).IsLessThan(BrainfuckMcpTools.MaxStepsCap);
        await Assert.That(result.State).IsNotNull();
        await Assert.That(result.Error).IsNotNull();
    }

    [Test]
    public async Task StepCore_UnexpectedFault_ReportsRuntimeError()
    {
        var result = await BrainfuckMcpTools.StepCore(
            ",", null!, requestedSteps: 100, inputClosed: false,
            timeoutMs: 5_000, maxOutputBytes: 65_536,
            includeStateSource: true, cancellationToken: default);

        await Assert.That(result.Status).IsEqualTo("runtime_error");
        await Assert.That(result.Error).IsNotNull();
        await Assert.That(result.State).IsNotNull();
    }

    [Test]
    public async Task StepAsync_NegativeSteps_IsInvalidRequest()
    {
        var result = await BrainfuckMcpTools.StepAsync("+", steps: -1);

        await Assert.That(result.Status).IsEqualTo("invalid_request");
        await Assert.That(result.RequestedSteps).IsEqualTo(0);
        await Assert.That(result.State).IsNull();
    }

    [Test]
    public async Task StepAsync_NonPositiveTimeout_IsInvalidRequest()
    {
        var result = await BrainfuckMcpTools.StepAsync("+", timeoutMs: 0);

        await Assert.That(result.Status).IsEqualTo("invalid_request");
        await Assert.That(result.RequestedSteps).IsEqualTo(BrainfuckMcpTools.DefaultSteps);
    }

    [Test]
    public async Task StepAsync_SourceOverLengthLimit_IsInvalidRequest()
    {
        var result = await BrainfuckMcpTools.StepAsync(
            new string('+', BrainfuckMcpTools.MaxSourceLength + 1), steps: 5);

        await Assert.That(result.Status).IsEqualTo("invalid_request");
        await Assert.That(result.Error ?? string.Empty).Contains("source must be at most");
        await Assert.That(result.RequestedSteps).IsEqualTo(5);
        await Assert.That(result.State).IsNull();
    }

    [Test]
    public async Task StepAsync_InputOverLimit_IsInvalidRequest()
    {
        var byLength = await BrainfuckMcpTools.StepAsync(
            ",", input: new string('a', BrainfuckMcpTools.MaxInputBytes + 1));
        await Assert.That(byLength.Status).IsEqualTo("invalid_request");
        await Assert.That(byLength.Error ?? string.Empty).Contains("input must be at most");

        var byBytes = await BrainfuckMcpTools.StepAsync(
            ",", input: new string('あ', 30_000));
        await Assert.That(byBytes.Status).IsEqualTo("invalid_request");
        await Assert.That(byBytes.Error ?? string.Empty).Contains("input must be at most");
    }

    [Test]
    public async Task StepAsync_CallerCancellation_Rethrows()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        var cancelled = false;
        try
        {
            await BrainfuckMcpTools.StepAsync(
                "+",
                timeoutMs: BrainfuckMcpTools.TimeoutMsCap,
                cancellationToken: cancellation.Token);
        }
        catch (OperationCanceledException)
        {
            cancelled = true;
        }

        await Assert.That(cancelled).IsTrue();
    }

    [Test]
    public async Task StepAsync_TapeWindow_FollowsPointer()
    {
        var result = await BrainfuckMcpTools.StepAsync(
            new string('>', 40) + "+", steps: 41);

        await Assert.That(result.Status).IsEqualTo("completed");
        var state = result.State ?? throw new InvalidOperationException("state missing");
        await Assert.That(state.Pointer).IsEqualTo(40);
        await Assert.That(state.TapeLength).IsEqualTo(41);
        await Assert.That(state.TapeStart).IsEqualTo(40 - BrainfuckMcpTools.TapeWindowRadius);
        await Assert.That(state.Tape.Length).IsEqualTo(BrainfuckMcpTools.TapeWindowRadius + 1);
        await Assert.That(state.Tape[^1]).IsEqualTo(1);
        await Assert.That(state.Cell).IsEqualTo(1);
    }

    [Test]
    [Arguments(">", ">")]
    [Arguments("<", "<")]
    [Arguments("+", "+")]
    [Arguments("-", "-")]
    [Arguments(".", ".")]
    [Arguments("[", "[")]
    [Arguments("]", "]")]
    [Arguments("a", "comment")]
    public async Task StepAsync_LastCommand_NamesEachInstruction(string source, string expected)
    {
        var result = await BrainfuckMcpTools.StepAsync(source, steps: 1);

        await Assert.That(result.Status).IsEqualTo("completed");
        var state = result.State ?? throw new InvalidOperationException("state missing");
        await Assert.That(state.LastCommand).IsEqualTo(expected);
    }

    [Test]
    public async Task StepAsync_InputCommand_IsNamedAndConsumesByte()
    {
        var result = await BrainfuckMcpTools.StepAsync(",", input: "A", steps: 1);

        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.InputConsumed).IsEqualTo(1);
        var state = result.State ?? throw new InvalidOperationException("state missing");
        await Assert.That(state.LastCommand).IsEqualTo(",");
        await Assert.That(state.Cell).IsEqualTo('A');
    }

    [Test]
    public async Task StepAsync_TapeWindow_ClipsBothSides()
    {
        var result = await BrainfuckMcpTools.StepAsync(
            new string('>', 80) + new string('<', 40), steps: 120);

        await Assert.That(result.Status).IsEqualTo("completed");
        var state = result.State ?? throw new InvalidOperationException("state missing");
        await Assert.That(state.Pointer).IsEqualTo(40);
        await Assert.That(state.TapeLength).IsEqualTo(81);
        await Assert.That(state.TapeStart).IsEqualTo(40 - BrainfuckMcpTools.TapeWindowRadius);
        await Assert.That(state.Tape.Length).IsEqualTo(BrainfuckMcpTools.TapeWindowRadius * 2 + 1);
    }

    [Test]
    public async Task StepAsync_EmptySource_CompletesImmediately()
    {
        var result = await BrainfuckMcpTools.StepAsync(string.Empty, steps: 10);

        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.Steps).IsEqualTo(0);
        var state = result.State ?? throw new InvalidOperationException("state missing");
        await Assert.That(state.NextCommand).IsNull();
        await Assert.That(state.LastCommand).IsNull();
    }

    [Test]
    public async Task StepAsync_ZeroStepsBeforeInput_Pauses()
    {
        var result = await BrainfuckMcpTools.StepAsync(",", steps: 0);

        await Assert.That(result.Status).IsEqualTo("paused");
        await Assert.That(result.WaitingForInput).IsNull();
    }

    [Test]
    public async Task StepAsync_InputClosedAfterConsuming_ReadsNul()
    {
        var result = await BrainfuckMcpTools.StepAsync(
            ",,.", input: "A", steps: 10, inputClosed: true);

        await Assert.That(result.Status).IsEqualTo("completed");
        await Assert.That(result.InputConsumed).IsEqualTo(1);
        await Assert.That(result.OutputBase64).IsEqualTo("AA==");
    }

    [Test]
    public async Task StepAsync_NonPositiveOutputLimit_IsInvalidRequest()
    {
        var result = await BrainfuckMcpTools.StepAsync("+", maxOutputBytes: 0);

        await Assert.That(result.Status).IsEqualTo("invalid_request");
    }

    [Test]
    public async Task CaptureState_DefaultContext_IsEmpty()
    {
        var state = BrainfuckMcpTools.CaptureState(default, lastCommand: null);

        await Assert.That(state.Tape.Length).IsEqualTo(0);
        await Assert.That(state.TapeLength).IsEqualTo(0);
        await Assert.That(state.Cell).IsEqualTo(0);
        await Assert.That(state.NextCommand).IsNull();
    }

    [Test]
    public async Task ServerRunAsync_CancelledWhileRunning_ExitsQuietlyWithZero()
    {
        // Host cancellation (Ctrl+C / shutdown) must exit quietly with 0,
        // even when the transport's message channel faults with
        // OperationCanceledException at the same time.
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        var options = BrainfuckMcpServer.CreateOptions();
        var transport = new CancellingTransport(cancellation.Token);

        var exitCode = await BrainfuckMcpServer.RunAsync(transport, options, cancellation.Token)
            .WaitAsync(TimeSpan.FromSeconds(10));

        await Assert.That(exitCode).IsEqualTo(0);
    }

    sealed class CancellingTransport : ITransport
    {
        readonly Channel<JsonRpcMessage> channel = Channel.CreateUnbounded<JsonRpcMessage>();

        public CancellingTransport(CancellationToken cancellationToken)
            => channel.Writer.TryComplete(new OperationCanceledException(cancellationToken));

        public string? SessionId => null;

        public ChannelReader<JsonRpcMessage> MessageReader => channel.Reader;

        public Task SendMessageAsync(JsonRpcMessage message, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public ValueTask DisposeAsync() => default;
    }

    [Test]
    public async Task Protocol_ListToolsAndCall_RoundTrips()
    {
        using var clientToServer = new AnonymousPipeServerStream(PipeDirection.In);
        using var serverToClient = new AnonymousPipeServerStream(PipeDirection.Out);
        using var clientWrite = new AnonymousPipeClientStream(PipeDirection.Out, clientToServer.ClientSafePipeHandle);
        using var clientRead = new AnonymousPipeClientStream(PipeDirection.In, serverToClient.ClientSafePipeHandle);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(30));

        var options = BrainfuckMcpServer.CreateOptions();
        var transport = new StreamServerTransport(clientToServer, serverToClient, "dotnet-brainfuck-mcp", loggerFactory: null);
        var serverTask = BrainfuckMcpServer.RunAsync(transport, options, cancellation.Token);
        try
        {
            await using var client = await McpClient.CreateAsync(
                new StreamClientTransport(clientWrite, clientRead, loggerFactory: null),
                cancellationToken: cancellation.Token);

            await Assert.That(client.ServerInfo?.Name).IsEqualTo("dotnet-brainfuck-mcp");
            await Assert.That(client.ServerInfo?.Version).DoesNotEndWith(".0.0.0");

            var tools = await client.ListToolsAsync(cancellationToken: cancellation.Token);
            await Assert.That(tools.Count).IsEqualTo(3);
            await Assert.That(tools[0].Name).IsEqualTo("brainfuck_run");
            await Assert.That(tools[1].Name).IsEqualTo("brainfuck_step");
            await Assert.That(tools[2].Name).IsEqualTo("brainfuck_state");

            var outputSchema = tools[0].ReturnJsonSchema?.GetRawText() ?? string.Empty;
            await Assert.That(outputSchema).Contains("completed");
            await Assert.That(outputSchema).Contains("output_limit");
            await Assert.That(outputSchema).Contains("base64");
            await Assert.That(outputSchema).Contains("stateToken");
            await Assert.That(outputSchema).Contains("inputConsumed");
            await Assert.That(outputSchema).Contains("inputClosed");

            var stepSchema = tools[1].ReturnJsonSchema?.GetRawText() ?? string.Empty;
            await Assert.That(stepSchema).Contains("paused");
            await Assert.That(stepSchema).Contains("waiting_input");
            await Assert.That(stepSchema).Contains("tape");
            await Assert.That(stepSchema).Contains("stateToken");
            await Assert.That(stepSchema).Contains("stateTokenUnavailableReason");
            await Assert.That(stepSchema).Contains("inputClosed");

            var stateSchema = tools[2].ReturnJsonSchema?.GetRawText() ?? string.Empty;
            await Assert.That(stateSchema).Contains("invalid_request");
            await Assert.That(stateSchema).Contains("\"lg\"");
            await Assert.That(stateSchema).Contains("custom alphabet");

            // A custom alphabet object round-trips through the
            // protocol, and its token inspects through
            // brainfuck_state with the alphabet under cu.
            var customResult = await client.CallToolAsync(
                "brainfuck_step",
                new Dictionary<string, object?>
                {
                    ["source"] = "↑↑出",
                    ["steps"] = 1,
                    ["alphabet"] = new Dictionary<string, object?>
                    {
                        ["incrementPointer"] = "→",
                        ["decrementPointer"] = "←",
                        ["incrementCurrent"] = "↑",
                        ["decrementCurrent"] = "↓",
                        ["output"] = "出",
                        ["input"] = "入",
                        ["begin"] = "始",
                        ["end"] = "終",
                    },
                },
                cancellationToken: cancellation.Token);
            var customStructured = customResult.StructuredContent
                ?? throw new InvalidOperationException("structuredContent missing");
            await Assert.That(customStructured.GetProperty("status").GetString()).IsEqualTo("paused");
            var customToken = customStructured.GetProperty("stateToken").GetString()
                ?? throw new InvalidOperationException("stateToken missing");
            var inspectResult = await client.CallToolAsync(
                "brainfuck_state",
                new Dictionary<string, object?> { ["state"] = customToken },
                cancellationToken: cancellation.Token);
            var inspectStructured = inspectResult.StructuredContent
                ?? throw new InvalidOperationException("structuredContent missing");
            await Assert.That(inspectStructured.GetProperty("status").GetString()).IsEqualTo("completed");
            var envelope = inspectStructured.GetProperty("state");
            await Assert.That(envelope.GetProperty("v").GetInt32()).IsEqualTo(1);
            await Assert.That(envelope.GetProperty("lg").GetInt32()).IsEqualTo(1);
            await Assert.That(envelope.GetProperty("sr").GetString()).IsEqualTo("↑↑出");
            await Assert.That(envelope.GetProperty("cu").GetProperty("+").GetString()).IsEqualTo("↑");
            await Assert.That(envelope.GetProperty("st").GetInt64()).IsEqualTo(1);
            await Assert.That(envelope.TryGetProperty("sy", out _)).IsFalse();
            await Assert.That(envelope.TryGetProperty("cl", out _)).IsFalse();

            var callResult = await client.CallToolAsync(
                "brainfuck_run",
                new Dictionary<string, object?> { ["source"] = ",[.,]", ["input"] = "やあ" },
                cancellationToken: cancellation.Token);
            var structured = callResult.StructuredContent
                ?? throw new InvalidOperationException("structuredContent missing");
            await Assert.That(structured.GetProperty("status").GetString()).IsEqualTo("completed");
            await Assert.That(structured.GetProperty("outputText").GetString()).IsEqualTo("やあ");

            var stepResult = await client.CallToolAsync(
                "brainfuck_step",
                new Dictionary<string, object?>
                {
                    ["source"] = ",[.,]",
                    ["input"] = "や",
                    ["steps"] = 100,
                },
                cancellationToken: cancellation.Token);
            var stepStructured = stepResult.StructuredContent
                ?? throw new InvalidOperationException("structuredContent missing");
            await Assert.That(stepStructured.GetProperty("status").GetString()).IsEqualTo("waiting_input");
            await Assert.That(stepStructured.GetProperty("outputText").GetString()).IsEqualTo("や");
            await Assert.That(stepStructured.GetProperty("inputConsumed").GetInt64()).IsEqualTo(3);
            await Assert.That(stepStructured.GetProperty("waitingForInput").GetProperty("kind").GetString())
                .IsEqualTo("char");
            var stepState = stepStructured.GetProperty("state");
            await Assert.That(stepState.GetProperty("nextCommand").GetString()).IsEqualTo(",");
            await Assert.That(stepState.GetProperty("tape").GetArrayLength()).IsEqualTo(1);

            // Resume incrementally from the waiting_input state token,
            // passing only the appended input.
            var stateToken = stepStructured.GetProperty("stateToken").GetString()
                ?? throw new InvalidOperationException("stateToken missing");
            var resumedResult = await client.CallToolAsync(
                "brainfuck_step",
                new Dictionary<string, object?>
                {
                    ["state"] = stateToken,
                    ["input"] = "!",
                    ["advanceSteps"] = 100,
                },
                cancellationToken: cancellation.Token);
            var resumedStructured = resumedResult.StructuredContent
                ?? throw new InvalidOperationException("structuredContent missing");
            await Assert.That(resumedStructured.GetProperty("status").GetString()).IsEqualTo("waiting_input");
            await Assert.That(resumedStructured.GetProperty("outputText").GetString()).IsEqualTo("!");
            await Assert.That(resumedStructured.GetProperty("inputConsumed").GetInt64()).IsEqualTo(4);

            // The same token can be handed to brainfuck_run, which
            // resumes without the source and runs to completion
            // (EOF yields NUL, ending the echo loop).
            var runResumeToken = resumedStructured.GetProperty("stateToken").GetString()
                ?? throw new InvalidOperationException("stateToken missing");
            var runResumeResult = await client.CallToolAsync(
                "brainfuck_run",
                new Dictionary<string, object?> { ["state"] = runResumeToken },
                cancellationToken: cancellation.Token);
            var runResumeStructured = runResumeResult.StructuredContent
                ?? throw new InvalidOperationException("structuredContent missing");
            await Assert.That(runResumeStructured.GetProperty("status").GetString()).IsEqualTo("completed");
            await Assert.That(runResumeStructured.GetProperty("outputText").GetString()).IsEqualTo(string.Empty);
            await Assert.That(runResumeStructured.GetProperty("inputConsumed").GetInt64()).IsEqualTo(4);
            await Assert.That(runResumeStructured.GetProperty("stateToken").ValueKind)
                .IsEqualTo(System.Text.Json.JsonValueKind.Null);

            // A tampered token is an invalid_request, not a protocol error.
            var tamperedResult = await client.CallToolAsync(
                "brainfuck_step",
                new Dictionary<string, object?>
                {
                    ["state"] = stateToken[..^2] + "11",
                    ["advanceSteps"] = 100,
                },
                cancellationToken: cancellation.Token);
            var tamperedStructured = tamperedResult.StructuredContent
                ?? throw new InvalidOperationException("structuredContent missing");
            await Assert.That(tamperedStructured.GetProperty("status").GetString()).IsEqualTo("invalid_request");
            await Assert.That(tamperedStructured.GetProperty("error").GetString() ?? string.Empty)
                .Contains("malformed");

            // A token for another language (Piet) is rejected distinctly.
            var otherLanguageResult = await client.CallToolAsync(
                "brainfuck_step",
                new Dictionary<string, object?>
                {
                    ["state"] = StateTokenFormat.Encode(StateTokenLanguage.Piet, sourceEmbedded: true, [1, 2, 3]),
                    ["advanceSteps"] = 100,
                },
                cancellationToken: cancellation.Token);
            var otherLanguageStructured = otherLanguageResult.StructuredContent
                ?? throw new InvalidOperationException("structuredContent missing");
            await Assert.That(otherLanguageStructured.GetProperty("status").GetString()).IsEqualTo("invalid_request");
            await Assert.That(otherLanguageStructured.GetProperty("error").GetString() ?? string.Empty)
                .Contains("different language");

            // Hash-only tokens require the source again on resume.
            var hashOnlyResult = await client.CallToolAsync(
                "brainfuck_step",
                new Dictionary<string, object?>
                {
                    ["source"] = ",[.,]",
                    ["input"] = "や",
                    ["steps"] = 100,
                    ["includeStateSource"] = false,
                },
                cancellationToken: cancellation.Token);
            var hashOnlyStructured = hashOnlyResult.StructuredContent
                ?? throw new InvalidOperationException("structuredContent missing");
            var hashOnlyToken = hashOnlyStructured.GetProperty("stateToken").GetString()
                ?? throw new InvalidOperationException("stateToken missing");
            var hashResumeResult = await client.CallToolAsync(
                "brainfuck_step",
                new Dictionary<string, object?>
                {
                    ["state"] = hashOnlyToken,
                    ["advanceSteps"] = 100,
                    ["inputClosed"] = true,
                },
                cancellationToken: cancellation.Token);
            var hashResumeStructured = hashResumeResult.StructuredContent
                ?? throw new InvalidOperationException("structuredContent missing");
            await Assert.That(hashResumeStructured.GetProperty("status").GetString()).IsEqualTo("invalid_request");
            await Assert.That(hashResumeStructured.GetProperty("error").GetString() ?? string.Empty)
                .Contains("source is required");
            var hashResumeWithSourceResult = await client.CallToolAsync(
                "brainfuck_step",
                new Dictionary<string, object?>
                {
                    ["source"] = ",[.,]",
                    ["state"] = hashOnlyToken,
                    ["advanceSteps"] = 100,
                    ["inputClosed"] = true,
                },
                cancellationToken: cancellation.Token);
            var hashResumeWithSourceStructured = hashResumeWithSourceResult.StructuredContent
                ?? throw new InvalidOperationException("structuredContent missing");
            await Assert.That(hashResumeWithSourceStructured.GetProperty("status").GetString()).IsEqualTo("completed");
            await Assert.That(hashResumeWithSourceStructured.GetProperty("stateToken").ValueKind)
                .IsEqualTo(System.Text.Json.JsonValueKind.Null);

            var closedResult = await client.CallToolAsync(
                "brainfuck_step",
                new Dictionary<string, object?>
                {
                    ["source"] = ",[.,]",
                    ["input"] = "や",
                    ["steps"] = 100,
                    ["inputClosed"] = true,
                },
                cancellationToken: cancellation.Token);
            var closedStructured = closedResult.StructuredContent
                ?? throw new InvalidOperationException("structuredContent missing");
            await Assert.That(closedStructured.GetProperty("status").GetString()).IsEqualTo("completed");
            await Assert.That(closedStructured.GetProperty("outputText").GetString()).IsEqualTo("や");
        }
        finally
        {
            await cancellation.CancelAsync();
            await serverTask;
        }
    }
}
