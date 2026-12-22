using Esolang.Brainfuck.Parser;
using System.Runtime.CompilerServices;

// The legacy options type is this parser's syntax representation
// (and the only form that can disable or duplicate a command
// token); BrainfuckAlphabet converts to it at the boundary.
#pragma warning disable CS0618
using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace Esolang.Brainfuck;

/// <summary>
/// brainfuck source to sequence parser.
/// </summary>
/// <param name="Source">brainfuck source code</param>
/// <param name="Options">brainfuck parse options</param>
public sealed partial record BrainfuckSequenceEnumerable(ReadOnlyMemory<char> Source, BrainfuckOptions Options) : IEnumerable<(BrainfuckSequence Sequence, ReadOnlyMemory<char> Syntax)>
{
    /// <summary>
    /// brainfuck source code
    /// </summary>
    public readonly ReadOnlyMemory<char> Source = Source;

    /// <summary>
    /// brainfuck parse options
    /// </summary>
    public readonly BrainfuckOptions Options = Options;

    /// <summary>
    /// brainfuck source to sequence parser.
    /// </summary>
    /// <param name="source">The Brainfuck source code to parse.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public BrainfuckSequenceEnumerable(string source, CancellationToken cancellationToken = default)
        : this(source.AsMemory(), (IBrainfuckOptions?)null, cancellationToken) { }

    /// <summary>
    /// brainfuck source to sequence parser.
    /// </summary>
    /// <param name="source">The Brainfuck source code to parse.</param>
    /// <param name="options">The syntax options; <see langword="null"/> uses the default Brainfuck syntax.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public BrainfuckSequenceEnumerable(string source, BrainfuckOptions? options, CancellationToken cancellationToken = default)
        : this(source.AsMemory(), (IBrainfuckOptions?)options, cancellationToken) { }

    /// <summary>
    /// brainfuck source to sequence parser.
    /// </summary>
    /// <param name="source">The Brainfuck source code to parse.</param>
    /// <param name="options">The syntax options; <see langword="null"/> uses the default Brainfuck syntax.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public BrainfuckSequenceEnumerable(string source, IBrainfuckOptions? options, CancellationToken cancellationToken = default)
        : this(source.AsMemory(), options, cancellationToken) { }

    /// <summary>
    /// Creates a parser for source written in an alphabet. This is a
    /// factory rather than a constructor overload so existing calls
    /// such as <c>new BrainfuckSequenceEnumerable(source, null)</c>
    /// stay unambiguous.
    /// </summary>
    /// <param name="source">The Brainfuck source code to parse.</param>
    /// <param name="alphabet">The alphabet the source is written in.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <exception cref="ArgumentNullException"><paramref name="alphabet"/> is null.</exception>
    // Priority over the ReadOnlyMemory<char> form so a null or
    // default literal keeps binding here (it converts to both
    // string and ReadOnlyMemory<char> via char[]), as it did
    // before the Memory form existed.
    [OverloadResolutionPriority(1)]
    public static BrainfuckSequenceEnumerable FromAlphabet(string source, BrainfuckAlphabet alphabet, CancellationToken cancellationToken = default)
        => FromAlphabet(source.AsMemory(), alphabet, cancellationToken);

    /// <summary>
    /// Creates a parser for source written in an alphabet, from a
    /// <see cref="ReadOnlyMemory{T}"/> slice that is kept as-is
    /// (not copied), matching the
    /// <see cref="BrainfuckSequenceEnumerable(ReadOnlyMemory{char}, IBrainfuckOptions, CancellationToken)"/>
    /// constructor. There is no <see cref="ReadOnlySpan{T}"/> form:
    /// the parser retains the source, so a span would have to be
    /// copied into a string or array first.
    /// </summary>
    /// <param name="source">The Brainfuck source code to parse.</param>
    /// <param name="alphabet">The alphabet the source is written in.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <exception cref="ArgumentNullException"><paramref name="alphabet"/> is null.</exception>
    public static BrainfuckSequenceEnumerable FromAlphabet(ReadOnlyMemory<char> source, BrainfuckAlphabet alphabet, CancellationToken cancellationToken = default)
        => new(source, (alphabet ?? throw new ArgumentNullException(nameof(alphabet))).ToOptions(), cancellationToken);

    /// <summary>
    /// brainfuck source to sequence parser.
    /// </summary>
    /// <param name="source">The Brainfuck source code to parse.</param>
    /// <param name="options">The syntax options; <see langword="null"/> uses the default Brainfuck syntax.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public BrainfuckSequenceEnumerable(ReadOnlyMemory<char> source, IBrainfuckOptions? options = null, CancellationToken cancellationToken = default)
        : this(source, options switch
        {
            BrainfuckOptions bo => bo,
            not null => new(options),
            _ => new(),
        })
        => CancellationToken = cancellationToken;

    /// <summary>
    /// The token to monitor for cancellation requests during parsing.
    /// </summary>
    public CancellationToken CancellationToken { get; init; }

    [MemberNotNull(nameof(_needInput), nameof(_needOutput))]
    void InitializeRequired()
    {
        if (_needInput is not null && _needOutput is not null) return;
        foreach (var (sequence, _) in this)
        {
            if (_needInput is not null && _needOutput is not null)
                return;
            if (_needInput is null && sequence is BrainfuckSequence.Input) _needInput = true;
            if (_needOutput is null && sequence is BrainfuckSequence.Output) _needOutput = true;
        }
        _needInput ??= false;
        _needOutput ??= false;
    }
    bool? _needInput;

    /// <summary>
    /// <see cref="Source"/> is in required input.
    /// </summary>
    public bool RequiredInput
    {
        get
        {
            InitializeRequired();
            return _needInput.Value;
        }
    }

    bool? _needOutput;

    /// <summary>
    /// <see cref="Source"/> is in required output.
    /// </summary>
    public bool RequiredOutput
    {
        get
        {
            InitializeRequired();
            return _needOutput.Value;
        }
    }

    /// <inheritdoc cref="IEnumerable{T}.GetEnumerator"/>
    public Enumerator GetEnumerator() => new(Source, [.. OptionSyntaxes.OrderByDescending(v => v.Syntax.Length)], CancellationToken);
    IEnumerator<(BrainfuckSequence, ReadOnlyMemory<char>)> IEnumerable<(BrainfuckSequence Sequence, ReadOnlyMemory<char> Syntax)>.GetEnumerator() => GetEnumerator();
    IEnumerable<(BrainfuckSequence Sequence, ReadOnlyMemory<char> Syntax)> OptionSyntaxes
    {
        get
        {
            if (!string.IsNullOrEmpty(Options.IncrementPointer))
                yield return (BrainfuckSequence.IncrementPointer, Options.IncrementPointer.AsMemory());
            if (!string.IsNullOrEmpty(Options.DecrementPointer))
                yield return (BrainfuckSequence.DecrementPointer, Options.DecrementPointer.AsMemory());
            if (!string.IsNullOrEmpty(Options.IncrementCurrent))
                yield return (BrainfuckSequence.IncrementCurrent, Options.IncrementCurrent.AsMemory());
            if (!string.IsNullOrEmpty(Options.DecrementCurrent))
                yield return (BrainfuckSequence.DecrementCurrent, Options.DecrementCurrent.AsMemory());
            if (!string.IsNullOrEmpty(Options.Input))
                yield return (BrainfuckSequence.Input, Options.Input.AsMemory());
            if (!string.IsNullOrEmpty(Options.Output))
                yield return (BrainfuckSequence.Output, Options.Output.AsMemory());
            if (!string.IsNullOrEmpty(Options.Begin))
                yield return (BrainfuckSequence.Begin, Options.Begin.AsMemory());
            if (!string.IsNullOrEmpty(Options.End))
                yield return (BrainfuckSequence.End, Options.End.AsMemory());
        }
    }
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    bool PrintMembers(StringBuilder builder)
    {
        builder.Append(nameof(Source) + ": ");
        if (!Source.IsEmpty)
            builder.Append(string.Join("", Source));
        builder.Append(", " + nameof(Options) + ": ");
        builder.Append(Options.ToString());
        if (!Source.IsEmpty)
        {
            builder.Append(", " + nameof(RequiredInput) + ": ");
            builder.Append(RequiredInput);
            builder.Append(", " + nameof(RequiredOutput) + ": ");
            builder.Append(RequiredOutput);
        }
        return true;
    }

    /// <inheritdoc cref="object.ToString"/>
    public override string ToString()
    {
        var builder = new StringBuilder();
        builder.Append(nameof(BrainfuckSequenceEnumerable) + "{ ");
        if (PrintMembers(builder))
            builder.Append(' ');
        builder.Append('}');
        return builder.ToString();
    }
}
