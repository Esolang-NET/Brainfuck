using System.CommandLine;

namespace Esolang.Brainfuck.Interpreter.Tests;

public class BrainfuckOptionBinderTests
{
    [Test]
    public async Task DeconstructTest()
    {
        var noUseDefaultValue = new Option<bool>("--syntax-no-use-default-value");
        var incrementPointer = new Option<string?>("--syntax-increment-pointer");
        var decrementPointer = new Option<string?>("--syntax-dencrement-pointer");
        var incrementCurrent = new Option<string?>("--syntax-increment-current");
        var decrementCurrent = new Option<string?>("--syntax-decrement-current");
        var output = new Option<string?>("--syntax-output");
        var input = new Option<string?>("--syntax-input");
        var begin = new Option<string?>("--syntax-begin");
        var end = new Option<string?>("--syntax-end");
        var binder = new BrainfuckOptionBinder(
            noUseDefaultValue,
            incrementPointer,
            decrementPointer,
            incrementCurrent,
            decrementCurrent,
            output,
            input,
            begin,
            end);

        var (
            actualNoUseDefaultValue,
            actualIncrementPointer,
            actualDecrementPointer,
            actualIncrementCurrent,
            actualDecrementCurrent,
            actualOutput,
            actualInput,
            actualBegin,
            actualEnd) = binder;

        await Assert.That(ReferenceEquals(actualNoUseDefaultValue, noUseDefaultValue)).IsTrue();
        await Assert.That(ReferenceEquals(actualIncrementPointer, incrementPointer)).IsTrue();
        await Assert.That(ReferenceEquals(actualDecrementPointer, decrementPointer)).IsTrue();
        await Assert.That(ReferenceEquals(actualIncrementCurrent, incrementCurrent)).IsTrue();
        await Assert.That(ReferenceEquals(actualDecrementCurrent, decrementCurrent)).IsTrue();
        await Assert.That(ReferenceEquals(actualOutput, output)).IsTrue();
        await Assert.That(ReferenceEquals(actualInput, input)).IsTrue();
        await Assert.That(ReferenceEquals(actualBegin, begin)).IsTrue();
        await Assert.That(ReferenceEquals(actualEnd, end)).IsTrue();
    }

    [Test]
    public async Task DeconstructWithPresetTest()
    {
        var preset = new Option<string?>("--syntax-preset");
        var binder = new BrainfuckOptionBinder(
            new Option<bool>("--syntax-no-use-default-value"),
            new Option<string?>("--syntax-increment-pointer"),
            new Option<string?>("--syntax-decrement-pointer"),
            new Option<string?>("--syntax-increment-current"),
            new Option<string?>("--syntax-decrement-current"),
            new Option<string?>("--syntax-output"),
            new Option<string?>("--syntax-input"),
            new Option<string?>("--syntax-begin"),
            new Option<string?>("--syntax-end"),
            preset);

        var (_, _, _, _, _, _, _, _, _, actualPreset) = binder;

        await Assert.That(ReferenceEquals(actualPreset, preset)).IsTrue();
    }

    [Test]
    public async Task BinderWithoutPreset_UsesDefaultSyntaxAndValidatesClean()
    {
        // A binder constructed without a preset option (the
        // pre-preset constructor shape) keeps the default syntax.
        var noUseDefaultValue = new Option<bool>("--syntax-no-use-default-value");
        var incrementCurrent = new Option<string?>("--syntax-increment-current");
        var binder = new BrainfuckOptionBinder(
            noUseDefaultValue,
            new Option<string?>("--syntax-increment-pointer"),
            new Option<string?>("--syntax-decrement-pointer"),
            incrementCurrent,
            new Option<string?>("--syntax-decrement-current"),
            new Option<string?>("--syntax-output"),
            new Option<string?>("--syntax-input"),
            new Option<string?>("--syntax-begin"),
            new Option<string?>("--syntax-end"));
        var root = new RootCommand();
        root.Options.Add(noUseDefaultValue);
        root.Options.Add(incrementCurrent);

        var unspecified = root.Parse([]);
        await Assert.That(binder.GetSyntaxValidationError(unspecified)).IsNull();
        await Assert.That(binder.HasExplicitSyntaxOptions(unspecified)).IsFalse();
        var options = binder.GetValue(unspecified);
        await Assert.That(options.IncrementCurrent).IsEqualTo("+");
        await Assert.That(options.IncrementPointer).IsEqualTo(">");

        var specified = root.Parse(["--syntax-increment-current", "増"]);
        await Assert.That(binder.HasExplicitSyntaxOptions(specified)).IsTrue();
        await Assert.That(binder.GetValue(specified).IncrementCurrent).IsEqualTo("増");
    }

    [Test]
    public async Task BinderWithPreset_ResolvesBaseAndOverrides()
    {
        var root = new RootCommand();
        var binder = root.AddDefaultGlobalOptions();

        var ook = root.Parse(["--syntax-preset", "ook"]);
        await Assert.That(binder.GetSyntaxValidationError(ook)).IsNull();
        var ookOptions = binder.GetValue(ook);
        await Assert.That(ookOptions.IncrementCurrent).IsEqualTo("Ook. Ook.");
        await Assert.That(ookOptions.Output).IsEqualTo("Ook! Ook.");

        var overridden = root.Parse(
            ["--syntax-preset", "ook", "--syntax-output", "出"]);
        await Assert.That(binder.GetValue(overridden).Output).IsEqualTo("出");
        await Assert.That(binder.GetValue(overridden).IncrementCurrent)
            .IsEqualTo("Ook. Ook.");

        var invalid = root.Parse(["--syntax-preset", "brainfuck"]);
        await Assert.That(binder.GetSyntaxValidationError(invalid))
            .IsNotNull();
        // An unknown preset name falls back to the default syntax
        // in GetValue; the validation error is the report.
        await Assert.That(binder.GetValue(invalid).IncrementCurrent)
            .IsEqualTo("+");

        var conflict = root.Parse(
            ["--syntax-preset", "ook", "--syntax-no-use-default-value"]);
        await Assert.That(binder.GetSyntaxValidationError(conflict))
            .IsNotNull();
    }
}
