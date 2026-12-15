using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using System.IO.Pipes;
using System.Text;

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
