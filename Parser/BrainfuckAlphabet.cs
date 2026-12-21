namespace Esolang.Brainfuck.Parser;

/// <summary>Predefined alphabets for Brainfuck source text.</summary>
/// <remarks>
/// This enum lives in <c>Esolang.Brainfuck.Parser</c>, mirroring
/// <c>Esolang.Whitespace.Parser.WhitespaceSyntax</c>: the source
/// generator emits its own internal <c>Esolang.Brainfuck.BrainfuckSyntax</c>
/// for attribute use (generated methods must not require a Parser
/// package reference), and the two would collide if this type were
/// also in <c>Esolang.Brainfuck</c>. When both namespaces are
/// imported, qualify the name.
/// </remarks>
public enum BrainfuckSyntax
{
    /// <summary>The language itself: <c>&gt; &lt; + - . , [ ]</c>.</summary>
    Standard,

    /// <summary>
    /// The Ook! dialect: each command is a pair of
    /// <c>Ook.</c>/<c>Ook?</c>/<c>Ook!</c> words.
    /// </summary>
    Ook,

    /// <summary>
    /// Not a predefined alphabet. The generator's own internal
    /// <c>Esolang.Brainfuck.BrainfuckSyntax</c> (a different type,
    /// used in generator attributes) has a corresponding
    /// <c>Custom</c> value marking an explicit custom alphabet
    /// given by the eight token fields; this value cannot be passed
    /// to those attributes. <see cref="BrainfuckAlphabet.FromSyntax"/>
    /// rejects it; use <see cref="BrainfuckAlphabet.Create"/> for
    /// custom tokens.
    /// </summary>
    Custom,
}

/// <summary>
/// The eight tokens that stand for the Brainfuck commands in source
/// text. An alphabet is only an encoding used at the parse boundary;
/// it is not part of a parsed program's identity.
/// </summary>
/// <remarks>
/// This is the improved settings method backported from Whitespace
/// (<c>WhitespaceAlphabet</c>): a validated, self-contained token set
/// with predefined presets, replacing ad-hoc partial
/// <see cref="BrainfuckOptions"/> strings where a complete syntax is
/// meant. The legacy options form remains available unchanged,
/// including empty-string-disables-a-command and duplicate tokens;
/// an alphabet instead requires every token to be non-empty and
/// pairwise distinct, so a syntax that disables a command cannot be
/// expressed as an alphabet. Convert with
/// <see cref="ToOptions"/>/<see cref="FromOptions"/>.
/// </remarks>
public sealed class BrainfuckAlphabet : IEquatable<BrainfuckAlphabet>
{
    BrainfuckAlphabet(
        string incrementPointer,
        string decrementPointer,
        string incrementCurrent,
        string decrementCurrent,
        string output,
        string input,
        string begin,
        string end)
    {
        IncrementPointer = incrementPointer;
        DecrementPointer = decrementPointer;
        IncrementCurrent = incrementCurrent;
        DecrementCurrent = decrementCurrent;
        Output = output;
        Input = input;
        Begin = begin;
        End = end;
    }

    /// <summary>The language itself: <c>&gt; &lt; + - . , [ ]</c>.</summary>
    public static BrainfuckAlphabet Standard { get; } = new(
        BrainfuckOptionsDefault.IncrementPointer,
        BrainfuckOptionsDefault.DecrementPointer,
        BrainfuckOptionsDefault.IncrementCurrent,
        BrainfuckOptionsDefault.DecrementCurrent,
        BrainfuckOptionsDefault.Output,
        BrainfuckOptionsDefault.Input,
        BrainfuckOptionsDefault.Begin,
        BrainfuckOptionsDefault.End);

    /// <summary>
    /// The Ook! dialect: <c>Ook. Ook?</c> (<c>&gt;</c>),
    /// <c>Ook? Ook.</c> (<c>&lt;</c>), <c>Ook. Ook.</c> (<c>+</c>),
    /// <c>Ook! Ook!</c> (<c>-</c>), <c>Ook! Ook.</c> (<c>.</c>),
    /// <c>Ook. Ook!</c> (<c>,</c>), <c>Ook! Ook?</c> (<c>[</c>),
    /// <c>Ook? Ook!</c> (<c>]</c>). Whitespace between commands
    /// tokenizes as <see cref="BrainfuckSequence.Comment"/> (a
    /// no-op), as with any non-command text.
    /// </summary>
    public static BrainfuckAlphabet Ook { get; } = new(
        "Ook. Ook?",
        "Ook? Ook.",
        "Ook. Ook.",
        "Ook! Ook!",
        "Ook! Ook.",
        "Ook. Ook!",
        "Ook! Ook?",
        "Ook? Ook!");

    /// <summary>Token standing for <see cref="BrainfuckSequence.IncrementPointer"/>.</summary>
    public string IncrementPointer { get; }

    /// <summary>Token standing for <see cref="BrainfuckSequence.DecrementPointer"/>.</summary>
    public string DecrementPointer { get; }

    /// <summary>Token standing for <see cref="BrainfuckSequence.IncrementCurrent"/>.</summary>
    public string IncrementCurrent { get; }

    /// <summary>Token standing for <see cref="BrainfuckSequence.DecrementCurrent"/>.</summary>
    public string DecrementCurrent { get; }

    /// <summary>Token standing for <see cref="BrainfuckSequence.Output"/>.</summary>
    public string Output { get; }

    /// <summary>Token standing for <see cref="BrainfuckSequence.Input"/>.</summary>
    public string Input { get; }

    /// <summary>Token standing for <see cref="BrainfuckSequence.Begin"/>.</summary>
    public string Begin { get; }

    /// <summary>Token standing for <see cref="BrainfuckSequence.End"/>.</summary>
    public string End { get; }

    /// <summary>Creates a validated custom alphabet.</summary>
    /// <param name="incrementPointer">Token standing for <see cref="BrainfuckSequence.IncrementPointer"/>.</param>
    /// <param name="decrementPointer">Token standing for <see cref="BrainfuckSequence.DecrementPointer"/>.</param>
    /// <param name="incrementCurrent">Token standing for <see cref="BrainfuckSequence.IncrementCurrent"/>.</param>
    /// <param name="decrementCurrent">Token standing for <see cref="BrainfuckSequence.DecrementCurrent"/>.</param>
    /// <param name="output">Token standing for <see cref="BrainfuckSequence.Output"/>.</param>
    /// <param name="input">Token standing for <see cref="BrainfuckSequence.Input"/>.</param>
    /// <param name="begin">Token standing for <see cref="BrainfuckSequence.Begin"/>.</param>
    /// <param name="end">Token standing for <see cref="BrainfuckSequence.End"/>.</param>
    /// <returns>The alphabet.</returns>
    /// <exception cref="ArgumentNullException">A token is null.</exception>
    /// <exception cref="ArgumentException">
    /// A token is empty or two tokens are identical. Prefix relations
    /// are allowed and resolved by longest match while tokenizing.
    /// Unlike the legacy <see cref="BrainfuckOptions"/> form, an empty
    /// token does not disable a command here; it is an error.
    /// </exception>
    public static BrainfuckAlphabet Create(
        string incrementPointer,
        string decrementPointer,
        string incrementCurrent,
        string decrementCurrent,
        string output,
        string input,
        string begin,
        string end)
    {
        var tokens = new (string Token, string Name)[]
        {
            (incrementPointer, nameof(incrementPointer)),
            (decrementPointer, nameof(decrementPointer)),
            (incrementCurrent, nameof(incrementCurrent)),
            (decrementCurrent, nameof(decrementCurrent)),
            (output, nameof(output)),
            (input, nameof(input)),
            (begin, nameof(begin)),
            (end, nameof(end)),
        };
        foreach (var (token, name) in tokens)
        {
            if (token is null)
                throw new ArgumentNullException(name);
            if (token.Length == 0)
                throw new ArgumentException("Alphabet tokens must not be empty.", name);
        }
        for (var i = 0; i < tokens.Length; i++)
            for (var j = i + 1; j < tokens.Length; j++)
                if (tokens[i].Token == tokens[j].Token)
                    throw new ArgumentException(
                        $"Alphabet tokens must be pairwise distinct, but {tokens[i].Name} and {tokens[j].Name} are both \"{tokens[i].Token}\".");
        return new(
            incrementPointer,
            decrementPointer,
            incrementCurrent,
            decrementCurrent,
            output,
            input,
            begin,
            end);
    }

    /// <summary>Returns a predefined alphabet.</summary>
    /// <param name="syntax">The predefined syntax.</param>
    /// <returns>The alphabet.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="syntax"/> is <see cref="BrainfuckSyntax.Custom"/>
    /// or not defined; custom alphabets are created with
    /// <see cref="Create"/>.
    /// </exception>
    public static BrainfuckAlphabet FromSyntax(BrainfuckSyntax syntax) => syntax switch
    {
        BrainfuckSyntax.Standard => Standard,
        BrainfuckSyntax.Ook => Ook,
        _ => throw new ArgumentOutOfRangeException(
            nameof(syntax), syntax,
            "Not a predefined Brainfuck syntax (Standard or Ook); use BrainfuckAlphabet.Create for custom tokens."),
    };

    /// <summary>
    /// Converts legacy syntax options to a validated alphabet.
    /// </summary>
    /// <param name="options">The options to convert.</param>
    /// <returns>The alphabet.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// A token is null, empty (a disabled command in the legacy
    /// form), or duplicated; such options have no alphabet form.
    /// </exception>
    public static BrainfuckAlphabet FromOptions(IBrainfuckOptions options)
    {
        if (options is null)
            throw new ArgumentNullException(nameof(options));
        return Create(
            options.IncrementPointer,
            options.DecrementPointer,
            options.IncrementCurrent,
            options.DecrementCurrent,
            options.Output,
            options.Input,
            options.Begin,
            options.End);
    }

    /// <summary>
    /// Converts this alphabet to legacy syntax options, for APIs
    /// that take <see cref="BrainfuckOptions"/>.
    /// </summary>
    /// <returns>The options.</returns>
    public BrainfuckOptions ToOptions() => new(
        IncrementPointer: IncrementPointer,
        DecrementPointer: DecrementPointer,
        IncrementCurrent: IncrementCurrent,
        DecrementCurrent: DecrementCurrent,
        Output: Output,
        Input: Input,
        Begin: Begin,
        End: End);

    /// <summary>Returns the token for a Brainfuck command.</summary>
    /// <param name="sequence">The command.</param>
    /// <returns>The alphabet token.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="sequence"/> is
    /// <see cref="BrainfuckSequence.Comment"/> or not defined;
    /// comments have no token.
    /// </exception>
    public string this[BrainfuckSequence sequence] => sequence switch
    {
        BrainfuckSequence.IncrementPointer => IncrementPointer,
        BrainfuckSequence.DecrementPointer => DecrementPointer,
        BrainfuckSequence.IncrementCurrent => IncrementCurrent,
        BrainfuckSequence.DecrementCurrent => DecrementCurrent,
        BrainfuckSequence.Output => Output,
        BrainfuckSequence.Input => Input,
        BrainfuckSequence.Begin => Begin,
        BrainfuckSequence.End => End,
        _ => throw new ArgumentOutOfRangeException(nameof(sequence), sequence, "Unknown Brainfuck sequence."),
    };

    /// <inheritdoc/>
    public bool Equals(BrainfuckAlphabet? other)
        => other is not null
        && IncrementPointer == other.IncrementPointer
        && DecrementPointer == other.DecrementPointer
        && IncrementCurrent == other.IncrementCurrent
        && DecrementCurrent == other.DecrementCurrent
        && Output == other.Output
        && Input == other.Input
        && Begin == other.Begin
        && End == other.End;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as BrainfuckAlphabet);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        unchecked
        {
            var hash = IncrementPointer.GetHashCode();
            hash = (hash * 397) ^ DecrementPointer.GetHashCode();
            hash = (hash * 397) ^ IncrementCurrent.GetHashCode();
            hash = (hash * 397) ^ DecrementCurrent.GetHashCode();
            hash = (hash * 397) ^ Output.GetHashCode();
            hash = (hash * 397) ^ Input.GetHashCode();
            hash = (hash * 397) ^ Begin.GetHashCode();
            return (hash * 397) ^ End.GetHashCode();
        }
    }

    /// <summary>Compares two alphabets for equality.</summary>
    public static bool operator ==(BrainfuckAlphabet? left, BrainfuckAlphabet? right)
        => left is null ? right is null : left.Equals(right);

    /// <summary>Compares two alphabets for inequality.</summary>
    public static bool operator !=(BrainfuckAlphabet? left, BrainfuckAlphabet? right) => !(left == right);

    /// <inheritdoc/>
    public override string ToString()
        => $"IncrementPointer={IncrementPointer}, DecrementPointer={DecrementPointer}, IncrementCurrent={IncrementCurrent}, DecrementCurrent={DecrementCurrent}, Output={Output}, Input={Input}, Begin={Begin}, End={End}";
}
