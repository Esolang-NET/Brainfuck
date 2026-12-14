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
}
