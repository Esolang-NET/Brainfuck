using Esolang.Processor;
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
        // The mutable machine executes the whole run; no context is
        // materialized per instruction (see BrainfuckMachine). The
        // event order and completion rules below match the previous
        // command-record loop: an input event is yielded before the
        // instruction completes, an unwritten input event leaves the
        // instruction unexecuted (offered again, not counted as a
        // step), and cancellation is observed when a non-I/O or input
        // instruction executes, not when an output completes.
        var machine = new BrainfuckMachine(Context, jumpTableCache);
        long steps = 0;

        try
        {
        while (machine.HasNext)
        {
            var completed = true;
            switch (machine.CurrentSequence)
            {
                case BrainfuckSequence.Input:
                {
                    var capture = new InputCapture();
                    yield return InputChar(capture.Write);
                    cancellationToken.ThrowIfCancellationRequested();
                    if (capture.Written)
                        machine.SetCurrentCellAndAdvance((byte)capture.Value);
                    else
                        completed = false;
                    break;
                }
                case BrainfuckSequence.Output:
                    yield return OutputChar((char)machine.CurrentCell);
                    machine.Advance();
                    break;
                default:
                    machine.ExecuteSimple(cancellationToken);
                    break;
            }

            if (emitStepEvents && completed)
                yield return Step(++steps);
        }

        yield return End(0);
        }
        finally
        {
            // Also runs when the consumer disposes the enumerator
            // early, so a table built before disposal is still cached.
            jumpTableCache ??= machine.JumpTable;
        }
    }

    // Receives the character a consumer writes to an input event.
    // The first write wins, matching the TaskCompletionSource the
    // InputCommand record used, including under concurrent writes
    // from multiple threads; a capture is discarded when its event
    // was left unwritten, so a late write to a stale event cannot
    // complete a later offer of the same instruction.
    sealed class InputCapture
    {
        public bool Written { get; private set; }
        public char Value { get; private set; }

        public void Write(char value)
        {
            lock (this)
            {
                if (Written)
                    return;
                Value = value;
                Written = true;
            }
        }
    }
}
