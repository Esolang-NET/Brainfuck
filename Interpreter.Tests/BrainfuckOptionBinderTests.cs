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
}
