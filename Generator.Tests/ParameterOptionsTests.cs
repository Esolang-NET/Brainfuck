namespace Esolang.Brainfuck.Generator.Tests;

public class ParameterOptionsTests
{
    [Test]
    public async Task ParameterOptions_HasProperties_CorrectBehavior()
    {
        var options = new ParameterOptions(
            ParameterSymbols: "",
            VariableCancellation: null,
            VariablePipeWriter: "writer",
            VariableTextWriter: null,
            VariablePipeReader: "reader",
            VariableTextReader: null,
            VariableInputString: "input",
            VariableLogger: null,
            IsLoggerFromParameter: false
        );

        await Assert.That(options.HasPipeWriterParameter).IsTrue();
        await Assert.That(options.HasTextWriterParameter).IsFalse();
        await Assert.That(options.HasPipeReaderParameter).IsTrue();
        await Assert.That(options.HasTextReaderParameter).IsFalse();
        await Assert.That(options.HasInputStringParameter).IsTrue();
        await Assert.That(options.HasLoggerParameter).IsFalse();
    }
    [Test]
    public async Task ParameterOptions_HasLoggerParameter_WhenSet()
    {
        var options = new ParameterOptions(
            ParameterSymbols: "",
            VariableCancellation: null,
            VariablePipeWriter: null,
            VariableTextWriter: null,
            VariablePipeReader: null,
            VariableTextReader: null,
            VariableInputString: null,
            VariableLogger: "logger",
            IsLoggerFromParameter: true
        );

        await Assert.That(options.HasLoggerParameter).IsTrue();
    }
}
