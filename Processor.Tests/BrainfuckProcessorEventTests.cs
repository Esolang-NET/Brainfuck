using Esolang.Processor;
using static Esolang.Processor.IOEvent;

namespace Esolang.Brainfuck.Processor.Tests;

public class BrainfuckProcessorEventTests
{
    readonly TestContext TestContext;
    public BrainfuckProcessorEventTests() => TestContext = TestContext.Current!;

    [Test]
    public async Task RunAsyncEnumerable_ProducesOutputEvents(CancellationToken CancellationToken)
    {
        // "+" して "." するプログラム
        var processor = new BrainfuckProcessor("+.");
        var events = new List<IOEvent>();

        await foreach (var ev in processor.RunAsyncEnumerable(cancellationToken: CancellationToken))
        {
            events.Add(ev);
        }

        await Assert.That(events).Count().IsEqualTo(2); // OutputCharEvent, EndEvent
        await Assert.That(events[0]).IsTypeOf<OutputCharEvent>()
            .And.HasProperty(v => v.Output).IsEqualTo((char)1);
        await Assert.That(events[1]).IsTypeOf<EndEvent>();
    }

    [Test]
    public async Task RunAsyncEnumerable_HandlesInputEvent(CancellationToken CancellationToken)
    {
        // "," して "." するプログラム
        var processor = new BrainfuckProcessor(",.");
        var events = new List<IOEvent>();

        var enumerator = processor.RunAsyncEnumerable(cancellationToken: CancellationToken).GetAsyncEnumerator(CancellationToken);

        // Input 命令に到達
        await Assert.That(await enumerator.MoveNextAsync()).IsTrue();
        await Assert.That(enumerator.Current).IsTypeOf<InputCharEvent>();

        // 入力を提供
        ((InputCharEvent)enumerator.Current).Write('A');

        // 次の命令（出力）に到達
        await Assert.That(await enumerator.MoveNextAsync()).IsTrue();
        await Assert.That(enumerator.Current).IsTypeOf<OutputCharEvent>()
            .And.HasProperty(v => v.Output).IsEqualTo('A');

        // EndEvent
        await Assert.That(await enumerator.MoveNextAsync()).IsTrue();
        await Assert.That(enumerator.Current).IsTypeOf<EndEvent>();
    }

    [Test]
    public async Task RunAsyncEnumerable_EmitStepEvents_ProducesStepAfterEachInstruction(CancellationToken CancellationToken)
    {
        var processor = new BrainfuckProcessor("+.");
        var events = new List<IOEvent>();

        // Positional form: emitStepEvents first, cancellation token last.
        await foreach (var ev in processor.RunAsyncEnumerable(true, CancellationToken))
            events.Add(ev);

        await Assert.That(events).Count().IsEqualTo(4);
        await Assert.That(events[0]).IsTypeOf<StepEvent>()
            .And.HasProperty(v => v.Steps).IsEqualTo(1L);
        await Assert.That(events[1]).IsTypeOf<OutputCharEvent>()
            .And.HasProperty(v => v.Output).IsEqualTo((char)1);
        await Assert.That(events[2]).IsTypeOf<StepEvent>()
            .And.HasProperty(v => v.Steps).IsEqualTo(2L);
        await Assert.That(events[3]).IsTypeOf<EndEvent>();
    }

    [Test]
    public async Task RunAsyncEnumerable_EmitStepEvents_StepFollowsInputEvent(CancellationToken CancellationToken)
    {
        var processor = new BrainfuckProcessor(",.");
        var events = new List<IOEvent>();

        await foreach (var ev in processor.RunAsyncEnumerable(emitStepEvents: true, cancellationToken: CancellationToken))
        {
            events.Add(ev);
            if (ev is InputCharEvent input)
                input.Write('A');
        }

        await Assert.That(events).Count().IsEqualTo(5);
        await Assert.That(events[0]).IsTypeOf<InputCharEvent>();
        await Assert.That(events[1]).IsTypeOf<StepEvent>()
            .And.HasProperty(v => v.Steps).IsEqualTo(1L);
        await Assert.That(events[2]).IsTypeOf<OutputCharEvent>()
            .And.HasProperty(v => v.Output).IsEqualTo('A');
        await Assert.That(events[3]).IsTypeOf<StepEvent>()
            .And.HasProperty(v => v.Steps).IsEqualTo(2L);
        await Assert.That(events[4]).IsTypeOf<EndEvent>();
    }

    [Test]
    public async Task RunAsyncEnumerable_EmitStepEvents_EmptyProgramProducesOnlyEnd(CancellationToken CancellationToken)
    {
        var processor = new BrainfuckProcessor("");
        var events = new List<IOEvent>();

        await foreach (var ev in processor.RunAsyncEnumerable(emitStepEvents: true, cancellationToken: CancellationToken))
            events.Add(ev);

        await Assert.That(events).Count().IsEqualTo(1);
        await Assert.That(events[0]).IsTypeOf<EndEvent>();
    }

    [Test]
    public async Task RunAsyncEnumerable_StepEventsDisabledByDefault(CancellationToken CancellationToken)
    {
        var processor = new BrainfuckProcessor("+.");
        var events = new List<IOEvent>();

        await foreach (var ev in processor.RunAsyncEnumerable(cancellationToken: CancellationToken))
            events.Add(ev);

        await Assert.That(events.Any(static ev => ev is StepEvent)).IsFalse();
        await Assert.That(events[^1]).IsTypeOf<EndEvent>();
    }

    [Test]
    public async Task RunAsyncEnumerable_EmitStepEvents_CountsLoopInstructions(CancellationToken CancellationToken)
    {
        // ++[-]. executes: + + [ - ] - ] . (8 instructions)
        var processor = new BrainfuckProcessor("++[-].");
        var events = new List<IOEvent>();

        await foreach (var ev in processor.RunAsyncEnumerable(emitStepEvents: true, cancellationToken: CancellationToken))
            events.Add(ev);

        var steps = events.OfType<StepEvent>().Select(static ev => ev.Steps).ToArray();
        await Assert.That(steps).IsEquivalentTo(new long[] { 1, 2, 3, 4, 5, 6, 7, 8 });
        await Assert.That(events[^2]).IsTypeOf<StepEvent>()
            .And.HasProperty(v => v.Steps).IsEqualTo(8L);
        await Assert.That(events[^1]).IsTypeOf<EndEvent>();
    }

    [Test]
    public async Task RunAsyncEnumerable_EmitStepEvents_CancellationStopsWithoutEnd(CancellationToken CancellationToken)
    {
        // Empty loop: End jumps to itself (same index) yet each
        // execution still counts as a step.
        var processor = new BrainfuckProcessor("+[]");
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(CancellationToken);
        var steps = new List<long>();
        var sawEnd = false;

        await Assert.That(async () =>
        {
            await foreach (var ev in processor.RunAsyncEnumerable(emitStepEvents: true, cancellationToken: cts.Token))
            {
                if (ev is EndEvent)
                    sawEnd = true;
                if (ev is StepEvent step)
                {
                    steps.Add(step.Steps);
                    if (step.Steps >= 5)
                        cts.Cancel();
                }
            }
        }).Throws<OperationCanceledException>();

        await Assert.That(steps).IsEquivalentTo(new long[] { 1, 2, 3, 4, 5 });
        await Assert.That(sawEnd).IsFalse();
    }

    [Test]
    public async Task RunAsyncEnumerable_EmitStepEvents_UnwrittenInputIsNotCounted(CancellationToken CancellationToken)
    {
        var processor = new BrainfuckProcessor(",.");
        await using var enumerator = processor.RunAsyncEnumerable(emitStepEvents: true, cancellationToken: CancellationToken)
            .GetAsyncEnumerator(CancellationToken);

        // Input event offered; leave it unwritten and resume.
        await Assert.That(await enumerator.MoveNextAsync()).IsTrue();
        await Assert.That(enumerator.Current).IsTypeOf<InputCharEvent>();

        // The instruction has not completed: no StepEvent, input offered again.
        await Assert.That(await enumerator.MoveNextAsync()).IsTrue();
        await Assert.That(enumerator.Current).IsTypeOf<InputCharEvent>();

        ((InputCharEvent)enumerator.Current).Write('A');

        await Assert.That(await enumerator.MoveNextAsync()).IsTrue();
        await Assert.That(enumerator.Current).IsTypeOf<StepEvent>()
            .And.HasProperty(v => v.Steps).IsEqualTo(1L);

        await Assert.That(await enumerator.MoveNextAsync()).IsTrue();
        await Assert.That(enumerator.Current).IsTypeOf<OutputCharEvent>()
            .And.HasProperty(v => v.Output).IsEqualTo('A');

        await Assert.That(await enumerator.MoveNextAsync()).IsTrue();
        await Assert.That(enumerator.Current).IsTypeOf<StepEvent>()
            .And.HasProperty(v => v.Steps).IsEqualTo(2L);

        await Assert.That(await enumerator.MoveNextAsync()).IsTrue();
        await Assert.That(enumerator.Current).IsTypeOf<EndEvent>();
        await Assert.That(await enumerator.MoveNextAsync()).IsFalse();
    }
}
