using System.Collections.Immutable;

namespace Esolang.Brainfuck.Processor;

// Mutable execution core behind BrainfuckProcessor.RunAsyncEnumerable,
// BrainfuckProcessor.RunAndOutputStringAsync, and the shared
// Interpreter.Step engine (MCP brainfuck_run / brainfuck_step and the
// CLI bounded/step execution).
//
// The public surface keeps its immutable shape for compatibility:
// BrainfuckContext carries an ImmutableArray<byte> tape and the
// SequenceCommands records execute one instruction against a context.
// Driving a whole run through those records, however, allocated a
// command record per instruction and copied the entire tape on every
// cell write (ImmutableArray.SetItem) and tape growth (Add), so a
// run's allocation grew with steps x tape length. This machine keeps
// the tape in a growable byte[] and executes with a switch, so the
// per-instruction cost is allocation-free; conversion back to a
// BrainfuckContext (ToContext) happens only at observation
// boundaries: a step-engine stop point (result state / state token)
// or not at all (the processor event stream observes I/O and step
// events, never a mid-run context).
//
// The tape is copy-on-write: until the first cell write or tape
// extension the machine reads the context's ImmutableArray directly
// and ToContext returns it unchanged, so executions that stop
// without modifying the tape (a zero step budget, waiting_input, an
// output limit) copy nothing, matching the record loop.
//
// Semantics intentionally match the command records exactly,
// including the corners a hand-built context can reach:
// - moving left at (or below) cell 0 is a no-op that still advances;
// - moving right past the tape end grows the logical tape length to
//   pointer + 1 with zero cells (capacity may over-allocate, but the
//   logical length reported by ToContext matches the records);
// - reading or writing a cell outside the logical tape throws
//   IndexOutOfRangeException before any state changes, so a failed
//   instruction leaves the machine at its pre-instruction state;
// - an unmatched [ or ] advances as a no-op instead of jumping;
// - cancellation is checked before each non-I/O instruction (and by
//   the callers before completing an input instruction), matching
//   the records' ExecuteAsync; output completion does not check it,
//   matching OutputCommand.
// Bracket matching is precomputed lazily on the first bracket
// instruction that needs a jump target, replacing the records'
// per-jump linear scan; programs without brackets (or executions
// that stop before any bracket) never pay for the table. Stack
// pairing gives the same match the records' hierarchy scan finds,
// including unmatched brackets pairing with nothing. A caller that
// runs the same program repeatedly (BrainfuckProcessor) can pass a
// previously built table back in and read the built table from
// JumpTable afterwards; the table is read-only once built, so
// sharing it across concurrent runs is safe.
sealed class BrainfuckMachine
{
    readonly ReadOnlyMemory<BrainfuckSequence> sequences;
    readonly ImmutableArray<byte> originalStack;
    byte[]? tape;
    int tapeLength;
    int pointer;
    int index;
    int[]? jumpTable;

    public BrainfuckMachine(BrainfuckContext context, int[]? jumpTable = null)
    {
        sequences = context.Sequences;
        index = context.SequencesIndex;
        pointer = context.StackIndex;
        originalStack = context.Stack;
        tapeLength = context.Stack.IsDefault ? 0 : context.Stack.Length;
        this.jumpTable = jumpTable;
    }

    /// <summary>
    /// The bracket jump table built so far, or <see langword="null"/>
    /// when no bracket instruction has needed one yet. Callers may
    /// cache it and pass it to the next machine for the same program.
    /// </summary>
    public int[]? JumpTable => jumpTable;

    /// <summary>Whether an instruction remains at the current index.</summary>
    public bool HasNext => index < sequences.Length;

    /// <summary>The instruction at the current index.</summary>
    public BrainfuckSequence CurrentSequence => sequences.Span[index];

    /// <summary>The byte at the data pointer.</summary>
    /// <exception cref="IndexOutOfRangeException">
    /// The data pointer is outside the logical tape.
    /// </exception>
    public byte CurrentCell
    {
        get
        {
            var cell = CheckedPointer();
            return tape is not null ? tape[cell] : originalStack[cell];
        }
    }

    /// <summary>
    /// Stores <paramref name="value"/> at the data pointer and
    /// advances past the input instruction.
    /// </summary>
    /// <exception cref="IndexOutOfRangeException">
    /// The data pointer is outside the logical tape; the machine
    /// state is unchanged.
    /// </exception>
    public void SetCurrentCellAndAdvance(byte value)
    {
        var cell = CheckedPointer();
        MaterializeTape()[cell] = value;
        index++;
    }

    /// <summary>Advances past the current instruction.</summary>
    public void Advance() => index++;

    /// <summary>
    /// Executes the current non-I/O instruction. Input and output
    /// instructions are the caller's responsibility (they carry host
    /// I/O policy) and must not be passed here; comments and unknown
    /// sequence values advance as no-ops, matching
    /// <see cref="SequenceCommands.CommentCommand"/>.
    /// </summary>
    /// <param name="cancellationToken">
    /// Checked before the instruction executes; a cancelled token
    /// leaves the machine at its pre-instruction state.
    /// </param>
    public void ExecuteSimple(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        switch (CurrentSequence)
        {
            case BrainfuckSequence.IncrementPointer:
            {
                // Checked arithmetic: a hand-built context near
                // int.MaxValue must fault instead of wrapping the
                // pointer or the logical tape length negative.
                var nextPointer = checked(pointer + 1);
                if (nextPointer >= tapeLength)
                {
                    tapeLength = checked(nextPointer + 1);
                    EnsureCapacity(tapeLength);
                }
                pointer = nextPointer;
                index++;
                break;
            }
            case BrainfuckSequence.DecrementPointer:
                if (pointer > 0)
                    pointer--;
                index++;
                break;
            case BrainfuckSequence.IncrementCurrent:
            {
                var cell = CheckedPointer();
                MaterializeTape()[cell]++;
                index++;
                break;
            }
            case BrainfuckSequence.DecrementCurrent:
            {
                var cell = CheckedPointer();
                MaterializeTape()[cell]--;
                index++;
                break;
            }
            case BrainfuckSequence.Begin:
                index = CurrentCell == 0 ? JumpTargetOrNext() : index + 1;
                break;
            case BrainfuckSequence.End:
                index = CurrentCell != 0 ? JumpTargetOrNext() : index + 1;
                break;
            default:
                index++;
                break;
        }
    }

    /// <summary>
    /// Snapshots the current state as an immutable context. When the
    /// tape was never modified, the original
    /// <see cref="ImmutableArray{T}"/> is returned as-is; otherwise
    /// this is the only place the mutable tape is copied into one.
    /// </summary>
    public BrainfuckContext ToContext()
        => new(
            sequences,
            tape is null ? originalStack : ImmutableArray.Create(tape, 0, tapeLength),
            index,
            pointer);

    int CheckedPointer()
        => (uint)pointer < (uint)tapeLength
            ? pointer
            : throw new IndexOutOfRangeException();

    byte[] MaterializeTape()
    {
        if (tape is not null)
            return tape;
        tape = new byte[Math.Max(tapeLength, 16)];
        if (!originalStack.IsDefault)
            originalStack.CopyTo(tape);
        return tape;
    }

    void EnsureCapacity(int length)
    {
        var current = MaterializeTape();
        if (length <= current.Length)
            return;
        var grown = new byte[Math.Max(length, current.Length * 2)];
        Array.Copy(current, grown, current.Length);
        tape = grown;
    }

    // The index execution continues at when the current bracket
    // jumps: just past the matching bracket, or just past the
    // current instruction when there is no match (the records'
    // fall-through no-op).
    int JumpTargetOrNext()
    {
        var match = (jumpTable ??= BuildJumpTable())[index];
        return match >= 0 ? match + 1 : index + 1;
    }

    int[] BuildJumpTable()
    {
        var span = sequences.Span;
        var table = new int[span.Length];
        for (var i = 0; i < table.Length; i++)
            table[i] = -1;
        // The open-bracket stack grows with nesting depth only, not
        // with program length.
        var open = new int[Math.Min(span.Length, 16)];
        var depth = 0;
        for (var i = 0; i < span.Length; i++)
        {
            switch (span[i])
            {
                case BrainfuckSequence.Begin:
                    if (depth == open.Length)
                        Array.Resize(ref open, open.Length * 2);
                    open[depth++] = i;
                    break;
                case BrainfuckSequence.End when depth > 0:
                    var begin = open[--depth];
                    table[begin] = i;
                    table[i] = begin;
                    break;
            }
        }
        return table;
    }
}
