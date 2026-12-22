// The legacy BrainfuckOptions form is the stored syntax
// representation (state tokens carry it verbatim, including
// disabled/duplicate command tokens that BrainfuckAlphabet
// cannot express); FromAlphabet is the migration surface.
#pragma warning disable CS0618
using Esolang.Brainfuck.Parser;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace Esolang.Brainfuck.Processor;

/// <summary>
/// Runner that executes Brainfuck instruction sequences.
/// </summary>
/// <remarks>
/// Initializes the processor from instruction sequences.
/// </remarks>
/// <param name="Program">The instruction sequences to execute.</param>
[DebuggerDisplay("{" + nameof(ToString) + "()}")]
public sealed partial class BrainfuckProcessor(ReadOnlyMemory<BrainfuckSequence> Program)
{

    /// <summary>
    /// Deconstructs and returns internal state.
    /// </summary>
    /// <param name="sequences">The instruction sequences.</param>
    public void Deconstruct(out ReadOnlyMemory<BrainfuckSequence> sequences)
        => sequences = Program;

    BrainfuckContext Context => new(Program, SequencesIndex: 0, Stack: [0], StackIndex: 0);

    // Bracket jump table for Program, built lazily by the first run
    // that executes a bracket jump and shared by later runs. The
    // table is read-only once built; concurrent runs may each build
    // one and race to store it, which is benign (identical content,
    // atomic reference assignment).
    int[]? jumpTableCache;

    /// <summary>
    /// Initializes the processor from source code.
    /// </summary>
    /// <param name="source">The Brainfuck source.</param>
    // Priority over the ReadOnlyMemory forms so a null or default
    // literal keeps binding to the string constructors, as it did
    // before the Memory forms existed.
    [OverloadResolutionPriority(1)]
    public BrainfuckProcessor(string source) : this(source, new BrainfuckOptions()) { }

    /// <summary>
    /// Initializes the processor from source code and syntax options.
    /// </summary>
    /// <param name="source">The Brainfuck source.</param>
    /// <param name="sourceOptions">The syntax options.</param>
    [OverloadResolutionPriority(1)]
    public BrainfuckProcessor(string source, IBrainfuckOptions? sourceOptions)
        : this(SourceToSequences(source, sourceOptions)) { }

    /// <summary>
    /// Initializes the processor from source code and syntax options.
    /// </summary>
    /// <param name="source">The Brainfuck source.</param>
    /// <param name="sourceOptions">The syntax options.</param>
    [OverloadResolutionPriority(1)]
    public BrainfuckProcessor(string source, BrainfuckOptions sourceOptions)
        : this(SourceToSequences(source, sourceOptions)) { }

    /// <summary>
    /// Initializes the processor from source code, matching the
    /// <see cref="BrainfuckProcessor(string)"/> constructor for a
    /// <see cref="ReadOnlyMemory{T}"/> slice. The source is parsed
    /// into instruction sequences immediately and not retained.
    /// </summary>
    /// <param name="source">The Brainfuck source.</param>
    public BrainfuckProcessor(ReadOnlyMemory<char> source)
        : this(source, new BrainfuckOptions()) { }

    /// <summary>
    /// Initializes the processor from source code and syntax options.
    /// </summary>
    /// <param name="source">The Brainfuck source.</param>
    /// <param name="sourceOptions">The syntax options; <see langword="null"/> uses the default Brainfuck syntax.</param>
    public BrainfuckProcessor(ReadOnlyMemory<char> source, IBrainfuckOptions? sourceOptions)
        : this(SourceToSequences(source, sourceOptions)) { }

    /// <summary>
    /// Initializes the processor from source code and syntax options.
    /// </summary>
    /// <param name="source">The Brainfuck source.</param>
    /// <param name="sourceOptions">The syntax options.</param>
    public BrainfuckProcessor(ReadOnlyMemory<char> source, BrainfuckOptions sourceOptions)
        : this(SourceToSequences(source, sourceOptions)) { }
    /// <summary>
    /// Creates a processor from source code written in an alphabet.
    /// This is a factory rather than a constructor overload so
    /// existing calls such as
    /// <c>new BrainfuckProcessor(source, null)</c> or target-typed
    /// <c>new()</c> options stay unambiguous.
    /// </summary>
    /// <param name="source">The Brainfuck source.</param>
    /// <param name="alphabet">The alphabet the source is written in.</param>
    /// <exception cref="ArgumentNullException"><paramref name="alphabet"/> is null.</exception>
    [OverloadResolutionPriority(1)]
    public static BrainfuckProcessor FromAlphabet(string source, BrainfuckAlphabet alphabet)
        => FromAlphabet(source.AsMemory(), alphabet);

    /// <summary>
    /// Creates a processor from source code written in an
    /// alphabet, from a <see cref="ReadOnlyMemory{T}"/> slice.
    /// The source is parsed into instruction sequences
    /// immediately and not retained, so no copy of the source
    /// text is kept.
    /// </summary>
    /// <param name="source">The Brainfuck source.</param>
    /// <param name="alphabet">The alphabet the source is written in.</param>
    /// <exception cref="ArgumentNullException"><paramref name="alphabet"/> is null.</exception>
    public static BrainfuckProcessor FromAlphabet(ReadOnlyMemory<char> source, BrainfuckAlphabet alphabet)
        => new(BrainfuckSequenceEnumerable.FromAlphabet(source, alphabet).Select(v => v.Sequence).ToArray().AsMemory());

    static ReadOnlyMemory<BrainfuckSequence> SourceToSequences(string source, IBrainfuckOptions? sourceOptions)
        => new BrainfuckSequenceEnumerable(source, sourceOptions).Select(v => v.Sequence).ToArray().AsMemory();
    static ReadOnlyMemory<BrainfuckSequence> SourceToSequences(string source, BrainfuckOptions sourceOptions)
        => new BrainfuckSequenceEnumerable(source, sourceOptions).Select(v => v.Sequence).ToArray().AsMemory();
    static ReadOnlyMemory<BrainfuckSequence> SourceToSequences(ReadOnlyMemory<char> source, IBrainfuckOptions? sourceOptions)
        => new BrainfuckSequenceEnumerable(source, sourceOptions).Select(v => v.Sequence).ToArray().AsMemory();
    static ReadOnlyMemory<BrainfuckSequence> SourceToSequences(ReadOnlyMemory<char> source, BrainfuckOptions sourceOptions)
        => new BrainfuckSequenceEnumerable(source, sourceOptions).Select(v => v.Sequence).ToArray().AsMemory();

    /// <summary>
    /// Runs the processor and returns output as a UTF-8 string.
    /// </summary>
    /// <param name="input">Optional input string for Input commands.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The output string, or <see langword="null"/> when output is empty.</returns>
    /// <remarks>
    /// Execution runs synchronously on the calling thread (as it
    /// effectively did when this consumed the event stream, whose
    /// awaits all complete synchronously); the returned
    /// <see cref="ValueTask{TResult}"/> is already completed, faulted,
    /// or canceled. Cancellation is observed between instructions,
    /// except that completing an output instruction does not observe
    /// it, matching <see cref="RunAsyncEnumerable"/>.
    /// </remarks>
    public ValueTask<string?> RunAndOutputStringAsync(string? input = null, CancellationToken cancellationToken = default)
    {
        // The run executes synchronously on the mutable machine
        // instead of round-tripping every instruction through the
        // event stream; input reads past the end yield NUL, as they
        // did when this consumed RunAsyncEnumerable. Failures are
        // returned as a faulted (or, for cancellation, canceled)
        // ValueTask rather than thrown synchronously, preserving the
        // observable shape of the previous async implementation.
        try
        {
            return new(RunToString(input, cancellationToken));
        }
        catch (Exception ex)
        {
            return ex is OperationCanceledException && cancellationToken.IsCancellationRequested ? new(Task.FromCanceled<string?>(cancellationToken)) : Faulted(ex);
        }
    }

    // No valid program faults inside RunToString (the tape grows on
    // demand and cell access is always in range), so this defensive
    // path is unreachable through the public API; it lives in an
    // excluded helper because ExcludeFromCodeCoverage is
    // method-scoped.
    [ExcludeFromCodeCoverage]
    static ValueTask<string?> Faulted(Exception ex)
        => new(Task.FromException<string?>(ex));

    string? RunToString(string? input, CancellationToken cancellationToken)
    {
        var machine = new BrainfuckMachine(Context, jumpTableCache);
        var output = new StringBuilder();
        var inputIndex = 0;

        try
        {
        while (machine.HasNext)
        {
            switch (machine.CurrentSequence)
            {
                case BrainfuckSequence.Input:
                    cancellationToken.ThrowIfCancellationRequested();
                    machine.SetCurrentCellAndAdvance((byte)(inputIndex < (input?.Length ?? 0)
                        ? input![inputIndex++]
                        : '\0'));
                    break;
                case BrainfuckSequence.Output:
                    output.Append((char)machine.CurrentCell);
                    machine.Advance();
                    break;
                default:
                    machine.ExecuteSimple(cancellationToken);
                    break;
            }
        }
        }
        finally
        {
            jumpTableCache ??= machine.JumpTable;
        }

        return output.Length == 0 ? null : output.ToString();
    }

    bool PrintMembers(StringBuilder builder)
    {
        builder.Append(nameof(Program) + " = [");
        builder.Append(string.Join(", ", Program));
        builder.Append(']');
        return true;
    }

    /// <inheritdoc />
    public override string ToString()
    {
        var builder = new StringBuilder();
        builder.Append(nameof(BrainfuckProcessor) + " { ");
        if (PrintMembers(builder))
            builder.Append(' ');
        builder.Append('}');
        return builder.ToString();
    }
}
