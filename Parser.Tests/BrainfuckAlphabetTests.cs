using Esolang.Brainfuck.Parser;

namespace Esolang.Brainfuck.Tests;

public class BrainfuckAlphabetTests
{
    [Test]
    public async Task Standard_MatchesDefaultOptions()
    {
        var alphabet = BrainfuckAlphabet.Standard;
        await Assert.That(alphabet.IncrementPointer).IsEqualTo(">");
        await Assert.That(alphabet.DecrementPointer).IsEqualTo("<");
        await Assert.That(alphabet.IncrementCurrent).IsEqualTo("+");
        await Assert.That(alphabet.DecrementCurrent).IsEqualTo("-");
        await Assert.That(alphabet.Output).IsEqualTo(".");
        await Assert.That(alphabet.Input).IsEqualTo(",");
        await Assert.That(alphabet.Begin).IsEqualTo("[");
        await Assert.That(alphabet.End).IsEqualTo("]");
        await Assert.That(alphabet.ToOptions()).IsEqualTo(new BrainfuckOptions());
        await Assert.That(BrainfuckAlphabet.FromSyntax(BrainfuckSyntax.Standard)).IsEqualTo(alphabet);
    }

    [Test]
    public async Task Ook_ParsesOokProgram()
    {
        // "Ook. Ook. Ook! Ook." is "+." in Ook!; the separator space
        // between commands tokenizes as a comment (a no-op), as with
        // any non-command text.
        var sequences = BrainfuckSequenceEnumerable.FromAlphabet(
            "Ook. Ook. Ook! Ook.", BrainfuckAlphabet.Ook)
            .Select(static v => v.Sequence)
            .ToArray();
        await Assert.That(sequences).IsEquivalentTo(
            (BrainfuckSequence[])[BrainfuckSequence.IncrementCurrent, BrainfuckSequence.Comment, BrainfuckSequence.Output]);
        await Assert.That(BrainfuckAlphabet.FromSyntax(BrainfuckSyntax.Ook))
            .IsEqualTo(BrainfuckAlphabet.Ook);
    }

    [Test]
    public async Task FromSyntax_CustomOrUnknown_Throws()
    {
        await Assert.That(() => BrainfuckAlphabet.FromSyntax(BrainfuckSyntax.Custom))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => BrainfuckAlphabet.FromSyntax((BrainfuckSyntax)99))
            .Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task Create_ValidCustomAlphabet_RoundTripsThroughOptions()
    {
        var alphabet = BrainfuckAlphabet.Create("a", "b", "c", "d", "e", "f", "g", "h");
        await Assert.That(BrainfuckAlphabet.FromOptions(alphabet.ToOptions())).IsEqualTo(alphabet);
        await Assert.That(alphabet[BrainfuckSequence.IncrementPointer]).IsEqualTo("a");
        await Assert.That(alphabet[BrainfuckSequence.DecrementPointer]).IsEqualTo("b");
        await Assert.That(alphabet[BrainfuckSequence.IncrementCurrent]).IsEqualTo("c");
        await Assert.That(alphabet[BrainfuckSequence.DecrementCurrent]).IsEqualTo("d");
        await Assert.That(alphabet[BrainfuckSequence.Output]).IsEqualTo("e");
        await Assert.That(alphabet[BrainfuckSequence.Input]).IsEqualTo("f");
        await Assert.That(alphabet[BrainfuckSequence.Begin]).IsEqualTo("g");
        await Assert.That(alphabet[BrainfuckSequence.End]).IsEqualTo("h");
        await Assert.That(alphabet.ToString()).Contains("IncrementPointer=a");
    }

    [Test]
    public async Task Create_PrefixTokens_AreAllowed()
    {
        // Prefix relations resolve by longest match while tokenizing.
        var alphabet = BrainfuckAlphabet.Create("a", "aa", "b", "c", "d", "e", "f", "g");
        var sequences = BrainfuckSequenceEnumerable.FromAlphabet("aaa", alphabet)
            .Select(static v => v.Sequence)
            .ToArray();
        await Assert.That(sequences).IsEquivalentTo(
            (BrainfuckSequence[])[BrainfuckSequence.DecrementPointer, BrainfuckSequence.IncrementPointer]);
    }

    [Test]
    public async Task Create_NullToken_Throws()
    {
        await Assert.That(() => BrainfuckAlphabet.Create(null!, "<", "+", "-", ".", ",", "[", "]"))
            .Throws<ArgumentNullException>();
        await Assert.That(() => BrainfuckAlphabet.Create(">", "<", "+", "-", ".", ",", "[", null!))
            .Throws<ArgumentNullException>();
    }

    [Test]
    // Empty disables a command in the legacy options form; in an
    // alphabet it is an error.
    public async Task Create_EmptyToken_Throws()
        => await Assert.That(() => BrainfuckAlphabet.Create(">", "<", "+", "-", ".", "", "[", "]"))
            .Throws<ArgumentException>();

    [Test]
    public async Task Create_DuplicateTokens_Throws()
    {
        await Assert.That(() => BrainfuckAlphabet.Create(">", ">", "+", "-", ".", ",", "[", "]"))
            .Throws<ArgumentException>();
        await Assert.That(() => BrainfuckAlphabet.Create(">", "<", "+", "-", ".", ",", "[", "["))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task FromOptions_Null_Throws()
        => await Assert.That(() => BrainfuckAlphabet.FromOptions(null!))
            .Throws<ArgumentNullException>();

    [Test]
    public async Task FromOptions_DisabledOrDuplicateCommand_Throws()
    {
        await Assert.That(() => BrainfuckAlphabet.FromOptions(new BrainfuckOptions(Input: "")))
            .Throws<ArgumentException>();
        await Assert.That(() => BrainfuckAlphabet.FromOptions(new BrainfuckOptions(Input: ".")))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task Indexer_CommentOrUnknown_Throws()
    {
        await Assert.That(() => BrainfuckAlphabet.Standard[BrainfuckSequence.Comment])
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => BrainfuckAlphabet.Standard[(BrainfuckSequence)99])
            .Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task Equality_OperatorsAndHashCode()
    {
        var left = BrainfuckAlphabet.Create("a", "b", "c", "d", "e", "f", "g", "h");
        var right = BrainfuckAlphabet.Create("a", "b", "c", "d", "e", "f", "g", "h");
        var different = BrainfuckAlphabet.Create("a", "b", "c", "d", "e", "f", "g", "i");
        await Assert.That(left == right).IsTrue();
        await Assert.That(left != right).IsFalse();
        await Assert.That(left == different).IsFalse();
        await Assert.That(left != different).IsTrue();
        await Assert.That(left.Equals(right)).IsTrue();
        await Assert.That(left.Equals((object)right)).IsTrue();
        await Assert.That(left.Equals((object)different)).IsFalse();
        await Assert.That(left.Equals(null)).IsFalse();
        await Assert.That(left!.GetHashCode()).IsEqualTo(right!.GetHashCode());
        BrainfuckAlphabet? nullAlphabet = null;
        await Assert.That(nullAlphabet! == null).IsTrue();
        await Assert.That(left == null).IsFalse();
        await Assert.That(nullAlphabet! != left).IsTrue();
    }

    [Test]
    public async Task SequenceEnumerable_NullAlphabet_Throws()
        => await Assert.That(() => BrainfuckSequenceEnumerable.FromAlphabet("+", null!))
            .Throws<ArgumentNullException>();
}
