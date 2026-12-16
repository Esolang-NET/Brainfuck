using System.Collections.Immutable;
using static Esolang.Brainfuck.BrainfuckSequence;
using Command = Esolang.Brainfuck.Processor.SequenceCommands.IncrementPointerCommand;

namespace Esolang.Brainfuck.Processor.SequenceCommands.Tests;

public class IncrementPointerCommandTests
{
    public TestContext TestContext { get; set; } = default!;
    internal static IEnumerable<object?[]> ExecuteTestData
    {
        get
        {
            {
                // stackPointer +1 (and extends stack)
                var sequences = new[] { IncrementPointer }.AsMemory();
                var stack = ImmutableArray.Create<byte>(0);
                BrainfuckContext context = new(
                    Sequences: sequences,
                    Stack: stack
                );
                yield return ExecuteAsyncTest(
                    context,
                    context with
                    {
                        Stack = [0, 0],
                        SequencesIndex = 1,
                        StackIndex = 1
                    }
                );
            }
            {
                // stackPointer +1
                var sequences = new[] { IncrementPointer }.AsMemory();
                var stack = ImmutableArray.Create<byte>(0, 0);
                BrainfuckContext context = new(
                    Sequences: sequences,
                    Stack: stack
                );
                yield return ExecuteAsyncTest(
                    context,
                    context with
                    {
                        SequencesIndex = 1,
                        StackIndex = 1
                    }
                );
            }
            {
                // stackPointer +1 at the tape end extends the stack even
                // when SequencesIndex is still small (regression: growth
                // was keyed off SequencesIndex, not StackIndex)
                var sequences = new[] { IncrementPointer }.AsMemory();
                var stack = ImmutableArray.Create<byte>(1, 2);
                BrainfuckContext context = new(
                    Sequences: sequences,
                    Stack: stack,
                    StackIndex: 1
                );
                yield return ExecuteAsyncTest(
                    context,
                    context with
                    {
                        Stack = [1, 2, 0],
                        SequencesIndex = 1,
                        StackIndex = 2
                    }
                );
            }
            {
                // A context whose StackIndex is already past the tape end
                // is padded with zero cells up to the new index.
                var sequences = new[] { IncrementPointer }.AsMemory();
                var stack = ImmutableArray.Create<byte>(42);
                BrainfuckContext context = new(
                    Sequences: sequences,
                    Stack: stack,
                    StackIndex: 3
                );
                yield return ExecuteAsyncTest(
                    context,
                    context with
                    {
                        Stack = [42, 0, 0, 0, 0],
                        SequencesIndex = 1,
                        StackIndex = 4
                    }
                );
            }
            {
                // Moving right within the existing tape does not grow it,
                // even when SequencesIndex is past the tape length
                // (the other half of the SequencesIndex regression).
                var sequences = new[] { IncrementPointer }.AsMemory();
                var stack = ImmutableArray.Create<byte>(1, 2, 3);
                BrainfuckContext context = new(
                    Sequences: sequences,
                    Stack: stack,
                    SequencesIndex: 10,
                    StackIndex: 0
                );
                yield return ExecuteAsyncTest(
                    context,
                    context with
                    {
                        SequencesIndex = 11,
                        StackIndex = 1
                    }
                );
            }
            static object?[] ExecuteAsyncTest(TestShared.BrainfuckContext context, TestShared.BrainfuckContext expected)
                => [context, expected];
        }
    }
    [Test]
    [MethodDataSource(nameof(ExecuteTestData))]
    public async Task ExecuteAsyncTest(TestShared.BrainfuckContext context, TestShared.BrainfuckContext expected, CancellationToken CancellationToken)
    {
        var actual = await new Command(context).ExecuteAsync(CancellationToken);
        await Assert.That(actual).IsEqualTo(expected);
    }
    [Test]
    [MethodDataSource(nameof(ExecuteTestData))]
    public async Task ExecuteTest(TestShared.BrainfuckContext context, TestShared.BrainfuckContext expected, CancellationToken CancellationToken)
    {
        var actual = new Command(context).Execute(CancellationToken);
        await Assert.That(actual).IsEqualTo(expected);
    }

    [Test]
    public async Task RequiredInputTest()
    {
        var command = new Command(default);
        await Assert.That(command.RequiredInput).IsFalse();
    }
    [Test]
    public async Task RequiredOutputTest()
    {
        var command = new Command(default);
        await Assert.That(command.RequiredOutput).IsFalse();
    }
}
