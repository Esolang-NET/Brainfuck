using Esolang.Brainfuck.Parser;
using TUnit.Assertions.Enums;

namespace Esolang.Brainfuck.Processor.Tests;

public class BrainfuckProcessorTests
{
    readonly TestContext TestContext;
    public BrainfuckProcessorTests() => TestContext = TestContext.Current!;
    void LogWriteLine(string message) => TestContext.OutputWriter.WriteLine(message);
    internal static IEnumerable<object?[]> RunAndOutputStringTestData
    {
        get
        {
            yield return RunAndOutputStringTest(
                source: "+++++++++[>++++++++>+++++++++++>+++++<<<-]>.>++.+++++++..+++.>-.------------.<++++++++.--------.+++.------.--------.>+.",
                expected: "Hello, world!"
            );
            yield return RunAndOutputStringTest(
                source: "+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++.+.+.>++++++++++.",
                expected: "ABC\n"
            );
            yield return RunAndOutputStringTest(
                source: "++++++[>++++++++<-]++++++++++[>.+<-]",
                expected: "0123456789"
            );
            yield return RunAndOutputStringTest(
                source: ",>,<.>.",
                input: "AB",
                expected: "AB"
            );
            yield return RunAndOutputStringTest(
                source: ",.",
                input: null,
                expected: "\0"
            );
            yield return RunAndOutputStringTest(
                source: ",,.",
                input: "A",
                expected: "\0"
            );
            static object?[] RunAndOutputStringTest(string source, string? input = default, string? expected = default)
                => [source, input, expected];
        }
    }
    [Test]
    [MethodDataSource(nameof(RunAndOutputStringTestData))]
    public async Task RunAndOutputStringAsyncTest(string source, string? input, string? expected, CancellationToken CancellationToken)
    {
        var enumerable = new BrainfuckSequenceEnumerable(source);
        var sequences = enumerable.Select(v => v.Sequence).ToArray().AsMemory();
        var runner = new BrainfuckProcessor(sequences);

        var actual = await runner.RunAndOutputStringAsync(input, CancellationToken);

        await Assert.That(actual).IsEqualTo(expected);
    }

    [Test]
    public async Task RunAndOutputStringAsync_TapeExtendsRightward(CancellationToken CancellationToken)
    {
        // Regression: tape growth was keyed off the instruction index,
        // so programs that move right more often than the instruction
        // count grows (e.g. a loop) ran off the end of the tape.
        // 13 instructions that walk right 255 cells before outputting.
        var runner = new BrainfuckProcessor("-[-[>+<-]>]+.");
        var actual = await runner.RunAndOutputStringAsync(null, CancellationToken);
        await Assert.That(actual).IsEqualTo("\u0001");

        // A loop that moves right on every iteration must keep
        // extending the tape instead of running off its end.
        var sequences = new BrainfuckSequenceEnumerable("+[>+]")
            .Select(v => v.Sequence).ToArray().AsMemory();
        var context = new BrainfuckContext(sequences, Stack: [0]);
        for (var i = 0; i < 300; i++)
        {
            var found = SequenceCommands.BrainfuckSequenceCommand.TryGetCommand(context, out var command);
            await Assert.That(found).IsTrue();
            context = command.Execute(CancellationToken);
            await Assert.That(context.StackIndex).IsLessThan(context.Stack.Length);
        }
        await Assert.That(context.StackIndex).IsGreaterThan(50);
        await Assert.That(context.Stack.Length).IsEqualTo(context.StackIndex + 1);
        await Assert.That(context.Stack.Take(context.StackIndex).All(v => v == 1)).IsTrue();
    }

    [Test]
    public async Task BrainfuckProcessor_WithAlphabet_RunsOokProgram(CancellationToken CancellationToken)
    {
        var runner = BrainfuckProcessor.FromAlphabet("Ook. Ook. Ook! Ook.", BrainfuckAlphabet.Ook);
        var actual = await runner.RunAndOutputStringAsync(cancellationToken: CancellationToken);
        await Assert.That(actual).IsEqualTo("\u0001");
        await Assert.That(() => BrainfuckProcessor.FromAlphabet("+.", null!))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task BrainfuckProcessor_ReadOnlyMemorySource_RunsProgram(CancellationToken CancellationToken)
    {
        // Memory forms of the string constructors and of
        // FromAlphabet: a slice of a larger buffer parses only
        // the sliced program.
        var buffer = "xx++.yy".AsMemory(2, 3);
        var fromMemory = new BrainfuckProcessor(buffer);
        await Assert.That(await fromMemory.RunAndOutputStringAsync(cancellationToken: CancellationToken))
            .IsEqualTo("\u0002");

        var withInterfaceOptions = new BrainfuckProcessor(buffer, (IBrainfuckOptions?)null);
        await Assert.That(await withInterfaceOptions.RunAndOutputStringAsync(cancellationToken: CancellationToken))
            .IsEqualTo("\u0002");

        var withOptions = new BrainfuckProcessor("A.".AsMemory(), new BrainfuckOptions(IncrementCurrent: "A"));
        await Assert.That(await withOptions.RunAndOutputStringAsync(cancellationToken: CancellationToken))
            .IsEqualTo("\u0001");

        var fromAlphabet = BrainfuckProcessor.FromAlphabet(
            "xxOok. Ook. Ook! Ook.yy".AsMemory(2, 19), BrainfuckAlphabet.Ook);
        await Assert.That(await fromAlphabet.RunAndOutputStringAsync(cancellationToken: CancellationToken))
            .IsEqualTo("\u0001");
        await Assert.That(() => BrainfuckProcessor.FromAlphabet("++.".AsMemory(), null!))
            .Throws<ArgumentNullException>();

        // Null literals keep binding to the string forms
        // (overload resolution priority), not CS0121 against the
        // Memory forms.
        var fromNull = BrainfuckProcessor.FromAlphabet(null!, BrainfuckAlphabet.Standard);
        await Assert.That(await fromNull.RunAndOutputStringAsync(cancellationToken: CancellationToken)).IsNull();
        var nullWithOptions = new BrainfuckProcessor(null!, null);
        await Assert.That(await nullWithOptions.RunAndOutputStringAsync(cancellationToken: CancellationToken)).IsNull();
    }

    [Test]
    public async Task BrainfuckRunnerTest()
    {
        var runner = new BrainfuckProcessor("]");
        runner.Deconstruct(out var sequences);
        await Assert.That(sequences.ToArray()).IsEquivalentTo((BrainfuckSequence[])[BrainfuckSequence.End], CollectionOrdering.Matching);
        LogWriteLine(runner.ToString());
    }
    [Test]
    public async Task BrainfuckRunnerWithOptionTest()
    {
        {
            TestShared.BrainfuckOptions options = new();
            var runner = new BrainfuckProcessor("]", options);
            runner.Deconstruct(out var sequences);
            await Assert.That(sequences.ToArray()).IsEquivalentTo((BrainfuckSequence[])[BrainfuckSequence.End], CollectionOrdering.Matching);
            LogWriteLine(runner.ToString());
        }
        {
            TestShared.BrainfuckOptions options = new();
            var runner = new BrainfuckProcessor("[", options);
            runner.Deconstruct(out var sequences);
            await Assert.That(sequences.ToArray()).IsEquivalentTo((BrainfuckSequence[])[BrainfuckSequence.Begin], CollectionOrdering.Matching);
            LogWriteLine(runner.ToString());
        }

    }

}
