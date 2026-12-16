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
        var result = await BrainfuckMcpTools.RunAsync("+[]", maxSteps: BrainfuckMcpTools.MaxStepsCap, timeoutMs: 200);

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
            await Assert.That(tools.Count).IsEqualTo(1);
            await Assert.That(tools[0].Name).IsEqualTo("brainfuck_run");

            var outputSchema = tools[0].ReturnJsonSchema?.GetRawText() ?? string.Empty;
            await Assert.That(outputSchema).Contains("completed");
            await Assert.That(outputSchema).Contains("output_limit");
            await Assert.That(outputSchema).Contains("base64");

            var callResult = await client.CallToolAsync(
                "brainfuck_run",
                new Dictionary<string, object?> { ["source"] = ",[.,]", ["input"] = "やあ" },
                cancellationToken: cancellation.Token);
            var structured = callResult.StructuredContent
                ?? throw new InvalidOperationException("structuredContent missing");
            await Assert.That(structured.GetProperty("status").GetString()).IsEqualTo("completed");
            await Assert.That(structured.GetProperty("outputText").GetString()).IsEqualTo("やあ");
        }
        finally
        {
            await cancellation.CancelAsync();
            await serverTask;
        }
    }
}
