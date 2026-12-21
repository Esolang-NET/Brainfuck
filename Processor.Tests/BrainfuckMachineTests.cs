using Esolang.Brainfuck.Processor.SequenceCommands;
using Esolang.Processor;
using System.Collections.Immutable;
using TUnit.Assertions.Enums;

namespace Esolang.Brainfuck.Processor.Tests;

// The mutable BrainfuckMachine is internal, but it now drives every
// whole-program execution path, so its semantics are pinned here
// against the public command records it replaced in those loops:
// lockstep equivalence on generated programs, plus the corner cases
// a hand-built context can reach.
public class BrainfuckMachineTests
{
    static BrainfuckMachine Machine(
        string source,
        ImmutableArray<byte>? stack = null,
        int sequencesIndex = 0,
        int stackIndex = 0)
        => new(new BrainfuckContext(
            new BrainfuckSequenceEnumerable(source).Select(static v => v.Sequence).ToArray().AsMemory(),
            Stack: stack ?? [0],
            SequencesIndex: sequencesIndex,
            StackIndex: stackIndex));

    static void RunToEnd(BrainfuckMachine machine)
    {
        while (machine.HasNext)
        {
            switch (machine.CurrentSequence)
            {
                case BrainfuckSequence.Input:
                    machine.SetCurrentCellAndAdvance(0);
                    break;
                case BrainfuckSequence.Output:
                    machine.Advance();
                    break;
                default:
                    machine.ExecuteSimple(default);
                    break;
            }
        }
    }

    [Test]
    public async Task Machine_MatchesCommandRecordsStepByStep(CancellationToken cancellationToken)
    {
        // Deterministic generated programs (brackets deliberately
        // unbalanced in general) stepped in lockstep through the
        // command records and the machine. Input bytes are a fixed
        // function of how many were consumed, outputs and the full
        // context must agree after every single instruction.
        var random = new Random(20261221);
        const string alphabet = "><+-.,[]><+-[]ab";
        for (var program = 0; program < 200; program++)
        {
            var source = new string([.. Enumerable.Range(0, 40)
                .Select(_ => alphabet[random.Next(alphabet.Length)])]);
            var sequences = new BrainfuckSequenceEnumerable(source)
                .Select(static v => v.Sequence).ToArray().AsMemory();
            var context = new BrainfuckContext(sequences, Stack: [0]);
            var machine = new BrainfuckMachine(context);
            var inputConsumed = 0;
            var recordOutput = new List<byte>();
            var machineOutput = new List<byte>();

            for (var step = 0; step < 2000; step++)
            {
                var found = BrainfuckSequenceCommand.TryGetCommand(context, out var command);
                await Assert.That(machine.HasNext).IsEqualTo(found);
                if (!found)
                    break;
                var sequence = context.Sequences.Span[context.SequencesIndex];
                await Assert.That(machine.CurrentSequence).IsEqualTo(sequence);

                if (sequence is BrainfuckSequence.Input)
                {
                    var value = (byte)(inputConsumed * 37 + 11);
                    inputConsumed++;
                    var ioEvent = await command.GetIoEventAsync(cancellationToken);
                    ((IOEvent.InputCharEvent)ioEvent!).Write((char)value);
                    context = await command.ExecuteAsync(ioEvent!, cancellationToken);
                    machine.SetCurrentCellAndAdvance(value);
                }
                else if (sequence is BrainfuckSequence.Output)
                {
                    var ioEvent = await command.GetIoEventAsync(cancellationToken);
                    recordOutput.Add((byte)((IOEvent.OutputCharEvent)ioEvent!).Output);
                    context = await command.ExecuteAsync(ioEvent!, cancellationToken);
                    machineOutput.Add(machine.CurrentCell);
                    machine.Advance();
                }
                else
                {
                    context = command.Execute(cancellationToken);
                    machine.ExecuteSimple(cancellationToken);
                }

                await Assert.That(machine.ToContext()).IsEqualTo(context);
            }

            await Assert.That(machineOutput).IsEquivalentTo(recordOutput, CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task DecrementPointer_AtZero_IsNoOpThatAdvances()
    {
        var machine = Machine("<+");
        RunToEnd(machine);
        var context = machine.ToContext();
        await Assert.That(context.StackIndex).IsEqualTo(0);
        await Assert.That(context.Stack.ToArray()).IsEquivalentTo(new byte[] { 1 }, CollectionOrdering.Matching);
    }

    [Test]
    public async Task IncrementPointer_GrowsLogicalTapeWithZeros()
    {
        var machine = Machine(">>>+");
        RunToEnd(machine);
        var context = machine.ToContext();
        await Assert.That(context.StackIndex).IsEqualTo(3);
        await Assert.That(context.Stack.ToArray()).IsEquivalentTo(new byte[] { 0, 0, 0, 1 }, CollectionOrdering.Matching);
    }

    [Test]
    public async Task IncrementPointer_GrowsPastInitialCapacity()
    {
        var machine = Machine(new string('>', 100) + "+");
        RunToEnd(machine);
        var context = machine.ToContext();
        await Assert.That(context.Stack.Length).IsEqualTo(101);
        await Assert.That(context.Stack[100]).IsEqualTo((byte)1);
        await Assert.That(context.Stack.Take(100).All(static v => v == 0)).IsTrue();
    }

    [Test]
    public async Task InitialTape_LongerThanPointer_IsPreserved()
    {
        var machine = Machine("+", stack: [5, 0, 0, 0]);
        RunToEnd(machine);
        var context = machine.ToContext();
        await Assert.That(context.Stack.ToArray()).IsEquivalentTo(new byte[] { 6, 0, 0, 0 }, CollectionOrdering.Matching);
    }

    [Test]
    public async Task UnmatchedBegin_FallsThrough()
    {
        var machine = Machine("[+");
        RunToEnd(machine);
        await Assert.That(machine.ToContext().Stack[0]).IsEqualTo((byte)1);
    }

    [Test]
    public async Task UnmatchedEnd_FallsThrough()
    {
        var machine = Machine("+]++");
        RunToEnd(machine);
        await Assert.That(machine.ToContext().Stack[0]).IsEqualTo((byte)3);
    }

    [Test]
    public async Task NestedLoops_UseJumpTable()
    {
        var machine = Machine("++[>++[>+<-]<-]>>");
        RunToEnd(machine);
        var context = machine.ToContext();
        await Assert.That(context.StackIndex).IsEqualTo(2);
        await Assert.That(context.Stack.ToArray()).IsEquivalentTo(new byte[] { 0, 0, 4 }, CollectionOrdering.Matching);
    }

    [Test]
    public async Task EmptyLoop_EndJumpsToItself()
    {
        var machine = Machine("+[]");
        machine.ExecuteSimple(default);
        machine.ExecuteSimple(default);
        machine.ExecuteSimple(default);
        await Assert.That(machine.HasNext).IsTrue();
        await Assert.That(machine.CurrentSequence).IsEqualTo(BrainfuckSequence.End);
        await Assert.That(machine.ToContext().SequencesIndex).IsEqualTo(2);
    }

    [Test]
    public async Task NegativePointer_DecrementIsNoOp_IncrementReturnsToZero()
    {
        var machine = Machine("<>+", stackIndex: -1);
        RunToEnd(machine);
        var context = machine.ToContext();
        await Assert.That(context.StackIndex).IsEqualTo(0);
        await Assert.That(context.Stack.ToArray()).IsEquivalentTo(new byte[] { 1 }, CollectionOrdering.Matching);
    }

    [Test]
    public async Task CellAccess_OutsideTape_ThrowsAndLeavesStateUnchanged()
    {
        var machine = Machine("+", stackIndex: 5);
        await Assert.That(() => machine.ExecuteSimple(default)).Throws<IndexOutOfRangeException>();
        await Assert.That(() => machine.CurrentCell).Throws<IndexOutOfRangeException>();
        await Assert.That(() => machine.SetCurrentCellAndAdvance(1)).Throws<IndexOutOfRangeException>();
        var context = machine.ToContext();
        await Assert.That(context.SequencesIndex).IsEqualTo(0);
        await Assert.That(context.StackIndex).IsEqualTo(5);
        await Assert.That(context.Stack.ToArray()).IsEquivalentTo(new byte[] { 0 }, CollectionOrdering.Matching);
    }

    [Test]
    public async Task IncrementPointer_FromBeyondTape_ExtendsWithZeros()
    {
        // Matches IncrementPointerCommand's AddRange growth for a
        // hand-built context whose pointer starts past the tape end.
        var machine = Machine(">", stack: [7], stackIndex: 5);
        RunToEnd(machine);
        var context = machine.ToContext();
        await Assert.That(context.StackIndex).IsEqualTo(6);
        await Assert.That(context.Stack.ToArray())
            .IsEquivalentTo(new byte[] { 7, 0, 0, 0, 0, 0, 0 }, CollectionOrdering.Matching);
    }

    [Test]
    public async Task DefaultStack_CellAccessThrows_PointerIncrementExtends()
    {
        var increment = new BrainfuckMachine(new BrainfuckContext(
            ((BrainfuckSequence[])[BrainfuckSequence.IncrementCurrent]).AsMemory(),
            Stack: default));
        await Assert.That(() => increment.ExecuteSimple(default)).Throws<IndexOutOfRangeException>();

        var move = new BrainfuckMachine(new BrainfuckContext(
            ((BrainfuckSequence[])[BrainfuckSequence.IncrementPointer]).AsMemory(),
            Stack: default));
        move.ExecuteSimple(default);
        var context = move.ToContext();
        await Assert.That(context.StackIndex).IsEqualTo(1);
        await Assert.That(context.Stack.ToArray()).IsEquivalentTo(new byte[] { 0, 0 }, CollectionOrdering.Matching);
    }

    [Test]
    public async Task UnknownSequence_AdvancesAsComment()
    {
        var machine = new BrainfuckMachine(new BrainfuckContext(
            ((BrainfuckSequence[])[(BrainfuckSequence)99, BrainfuckSequence.IncrementCurrent]).AsMemory(),
            Stack: [0]));
        RunToEnd(machine);
        await Assert.That(machine.ToContext().Stack[0]).IsEqualTo((byte)1);
    }

    [Test]
    public async Task Cancellation_LeavesStateUnchanged()
    {
        var machine = Machine("++");
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.That(() => machine.ExecuteSimple(cts.Token)).Throws<OperationCanceledException>();
        await Assert.That(machine.ToContext().SequencesIndex).IsEqualTo(0);
    }


    [Test]
    public async Task RunAndOutputStringAsync_CancelledToken_ReturnsCanceledValueTask()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var processor = new BrainfuckProcessor("+.");
        var task = processor.RunAndOutputStringAsync(cancellationToken: cts.Token);
        await Assert.That(task.IsCanceled).IsTrue();
        await Assert.That(async () => await task).Throws<OperationCanceledException>();
    }

    [Test]
    public async Task RunAndOutputStringAsync_CancelledToken_InputInstructionCancels()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var processor = new BrainfuckProcessor(",.");
        var task = processor.RunAndOutputStringAsync("A", cts.Token);
        await Assert.That(task.IsCanceled).IsTrue();
    }

    [Test]
    public async Task RunAndOutputStringAsync_CancelledToken_OutputOnlyProgramCompletes()
    {
        // Output completion never observed cancellation in the
        // event-based loop (OutputCommand does not check the token),
        // and the direct loop preserves that.
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var processor = new BrainfuckProcessor(".");
        var actual = await processor.RunAndOutputStringAsync(cancellationToken: cts.Token);
        await Assert.That(actual).IsEqualTo("\0");
    }

    [Test]
    public async Task RunAsyncEnumerable_InputEvent_FirstWriteWins(CancellationToken cancellationToken)
    {
        var processor = new BrainfuckProcessor(",.");
        var events = new List<IOEvent>();
        await foreach (var ev in processor.RunAsyncEnumerable(cancellationToken: cancellationToken))
        {
            events.Add(ev);
            if (ev is IOEvent.InputCharEvent input)
            {
                input.Write('A');
                input.Write('B');
            }
        }
        await Assert.That(events.OfType<IOEvent.OutputCharEvent>().Single().Output).IsEqualTo('A');
    }


    [Test]
    public async Task UnmodifiedTape_IsReturnedAsOriginalImmutableArray()
    {
        // Copy-on-write: output/pointer moves within the tape do not
        // copy it, and the snapshot carries the original array.
        ImmutableArray<byte> stack = [1, 2];
        var machine = Machine(".><", stack: stack);
        RunToEnd(machine);
        await Assert.That(machine.ToContext().Stack == stack).IsTrue();

        var modified = Machine("+", stack: stack);
        RunToEnd(modified);
        await Assert.That(modified.ToContext().Stack == stack).IsFalse();
        await Assert.That(stack[0]).IsEqualTo((byte)1);
    }

    [Test]
    public async Task DefaultStack_Unmodified_RemainsDefault()
    {
        var machine = new BrainfuckMachine(new BrainfuckContext(
            ((BrainfuckSequence[])[BrainfuckSequence.Comment]).AsMemory(),
            Stack: default));
        RunToEnd(machine);
        await Assert.That(machine.ToContext().Stack.IsDefault).IsTrue();
    }

    [Test]
    public async Task EmptyStack_PointerIncrementExtends()
    {
        var machine = Machine(">", stack: []);
        RunToEnd(machine);
        var context = machine.ToContext();
        await Assert.That(context.StackIndex).IsEqualTo(1);
        await Assert.That(context.Stack.ToArray()).IsEquivalentTo(new byte[] { 0, 0 }, CollectionOrdering.Matching);
    }

    [Test]
    public async Task DeeplyNestedBrackets_BuildJumpTable()
    {
        var machine = Machine(new string('[', 20) + new string(']', 20));
        await Assert.That(machine.JumpTable).IsNull();
        RunToEnd(machine);
        await Assert.That(machine.JumpTable).IsNotNull();
        await Assert.That(machine.ToContext().SequencesIndex).IsEqualTo(40);
    }

    [Test]
    public async Task IncrementPointer_NearIntMaxValue_ThrowsAndLeavesStateUnchanged()
    {
        var machine = Machine(">", stackIndex: int.MaxValue - 1);
        await Assert.That(() => machine.ExecuteSimple(default)).Throws<OverflowException>();
        var context = machine.ToContext();
        await Assert.That(context.SequencesIndex).IsEqualTo(0);
        await Assert.That(context.StackIndex).IsEqualTo(int.MaxValue - 1);

        var atMax = Machine(">", stackIndex: int.MaxValue);
        await Assert.That(() => atMax.ExecuteSimple(default)).Throws<OverflowException>();
        await Assert.That(atMax.ToContext().StackIndex).IsEqualTo(int.MaxValue);
    }

    [Test]
    public async Task Processor_RepeatedRunsReuseJumpTable()
    {
        var processor = new BrainfuckProcessor("++[>++<-]>.");
        await Assert.That(await processor.RunAndOutputStringAsync()).IsEqualTo("\u0004");
        await Assert.That(await processor.RunAndOutputStringAsync()).IsEqualTo("\u0004");
        var events = new List<IOEvent>();
        await foreach (var ev in processor.RunAsyncEnumerable())
            events.Add(ev);
        await Assert.That(events.OfType<IOEvent.OutputCharEvent>().Single().Output).IsEqualTo((char)4);
    }

#if NET10_0_OR_GREATER
    [Test]
    public async Task RunAndOutputStringAsync_AllocatesLittlePerRun()
    {
        // Regression guard for the fast execution loop: driving
        // these programs through the command records allocated
        // ~58 KB (Hello World, 906 steps) and ~4.2 MB (loop-heavy,
        // 66,666 steps) per run. The bound is deliberately loose so
        // runtime differences do not flake it; the measured values
        // are recorded in the pull request that introduced the
        // machine.
        const string helloWorld =
            "++++++++[>++++[>++>+++>+++>+<<<<-]>+>+>->>+[<]<-]>>.>---.+++++++..+++." +
            ">>.<-.<.+++.------.--------.>>+.>++.";
        const string loopHeavy = "++++++++++[>++++++++++[>++++++++++[>++++++++++[>+<-]<-]<-]<-]>>>>.";
        foreach (var source in new[] { helloWorld, loopHeavy })
        {
            var processor = new BrainfuckProcessor(source);
            for (var i = 0; i < 3; i++)
                _ = await processor.RunAndOutputStringAsync();
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 100; i++)
                _ = await processor.RunAndOutputStringAsync();
            var perRun = (GC.GetAllocatedBytesForCurrentThread() - before) / 100;
            await Assert.That(perRun).IsLessThan(8192);
        }
    }
#endif
}
