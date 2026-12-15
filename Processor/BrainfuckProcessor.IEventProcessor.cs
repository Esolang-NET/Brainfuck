using Esolang.Brainfuck.Processor.SequenceCommands;
using Esolang.Processor;
using System.Diagnostics.CodeAnalysis;
using static Esolang.Processor.IOEvent;

namespace Esolang.Brainfuck.Processor;

public sealed partial class BrainfuckProcessor : IEventProcessor
{
    /// <summary>
    /// Runs the program, optionally emitting an
    /// <see cref="IOEvent.StepEvent"/> after each executed instruction.
    /// </summary>
    /// <param name="emitStepEvents">
    /// Whether to emit an <see cref="IOEvent.StepEvent"/> after each
    /// executed instruction. Defaults to <see langword="false"/>,
    /// preserving the historical event stream of I/O events only.
    /// </param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The stream of I/O events (and step events, when enabled).</returns>
    /// <remarks>
    /// One step is one executed instruction, matching the step count
    /// reported by <c>dotnet-brainfuck-mcp</c>. When enabled, a step
    /// event follows any I/O event produced by the instruction it
    /// marks, and its <see cref="IOEvent.StepEvent.Steps"/> value is
    /// the number of instructions executed so far. An instruction
    /// that does not complete (cancellation, exception, or an input
    /// event left unwritten) produces no step event, and if enumeration is cancelled or disposed
    /// right after an I/O event, the step event for that instruction
    /// may not be delivered. Enabling this adds one event per
    /// instruction to the stream; consumers that only handle I/O
    /// events should leave it disabled.
    /// </remarks>
    public async IAsyncEnumerable<IOEvent> RunAsyncEnumerable(
        bool emitStepEvents = false,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var context = Context;
        long steps = 0;

        while (BrainfuckSequenceCommand.TryGetCommand(context, out var command))
        {
            var completed = true;
            if (command.IsIoCommand)
            {
                var ioEvent = await command.GetIoEventAsync(cancellationToken);
                // The only I/O commands (Input/Output) always return an
                // event, so the null branch is unreachable. It is kept for
                // symmetry with the base GetIoEventAsync contract and
                // delegated to an excluded helper because
                // ExcludeFromCodeCoverage is method-scoped; excluding this
                // whole method would hide the entire event loop.
                if (ioEvent is null) context = await ExecuteWithoutIoEventAsync(command, cancellationToken);
                else
                {
                    yield return ioEvent;
                    var sequencesIndex = context.SequencesIndex;
                    context = await command.ExecuteAsync(ioEvent, cancellationToken);
                    // An input instruction whose event was not written
                    // does not advance the context; it has not completed,
                    // so it is not counted as a step and will be offered
                    // again. (Other instructions may legitimately keep
                    // the same index, e.g. an empty loop's End.)
                    completed = ioEvent is not InputCharEvent
                        || context.SequencesIndex != sequencesIndex;
                }
            }
            else
            {
                context = await command.ExecuteAsync(cancellationToken);
            }

            if (emitStepEvents && completed)
                yield return Step(++steps);
        }

        yield return End(0);
    }

    // Unreachable: see the ioEvent null branch in RunAsyncEnumerable.
    [ExcludeFromCodeCoverage]
    static ValueTask<BrainfuckContext> ExecuteWithoutIoEventAsync(BrainfuckSequenceCommand command, CancellationToken cancellationToken)
        => command.ExecuteAsync(cancellationToken);
}
