#if NET11_0_OR_GREATER
using System.IO.Pipelines;
using System.Text;
using Esolang.Brainfuck.Generator.CoverageProbe;
using Microsoft.Extensions.Logging;

namespace Esolang.Brainfuck.Generator.Tests;

// Executes the methods generated into Generator.CoverageProbe so the
// emitted method bodies run under the coverage collector. The CI
// coverage gate measures the generated files of the probe assembly
// separately from product code; these tests are what drives it.
public sealed class GeneratedCodeCoverageProbeTests
{
    sealed class ListLogger : ILogger
    {
        public List<string> Logs { get; } = [];
        public bool Enabled { get; init; } = true;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => Enabled;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Logs.Add(formatter(state, exception));
    }

    sealed class GenericListLogger<T> : ILogger<T>
    {
        public List<string> Logs { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Logs.Add(formatter(state, exception));
    }

    static async Task<string> ReadPipeAsync(Pipe pipe, CancellationToken cancellationToken)
    {
        await pipe.Writer.CompleteAsync();
        var result = await pipe.Reader.ReadAsync(cancellationToken);
        var text = Encoding.UTF8.GetString(System.Buffers.BuffersExtensions.ToArray(result.Buffer));
        pipe.Reader.AdvanceTo(result.Buffer.End);
        return text;
    }

    static async Task<PipeReader> CompletedPipeReaderAsync(string input, CancellationToken cancellationToken)
    {
        var pipe = new Pipe();
        if (input.Length > 0)
            await pipe.Writer.WriteAsync(Encoding.UTF8.GetBytes(input), cancellationToken);
        await pipe.Writer.CompleteAsync();
        return pipe.Reader;
    }

    [Test]
    [Timeout(30000)]
    public async Task Probe_StringReturnShapes(CancellationToken cancellationToken)
    {
        await Assert.That(BrainfuckProbe.RunDigits()).IsEqualTo("0123456789");
        await Assert.That(BrainfuckProbe.RunDigitsNullable()).IsEqualTo("0123456789");
        await Assert.That(await BrainfuckProbe.RunDigitsTask()).IsEqualTo("0123456789");
        await Assert.That(await BrainfuckProbe.RunDigitsTaskNullable()).IsEqualTo("0123456789");
        await Assert.That(await BrainfuckProbe.RunDigitsValueTask()).IsEqualTo("0123456789");
        await Assert.That(await BrainfuckProbe.RunDigitsValueTaskNullable()).IsEqualTo("0123456789");
        await Assert.That(BrainfuckProbe.RunAllCommands()).IsEqualTo("\u0004\u0001");
        await Assert.That(BrainfuckProbe.RunSkippedLoop()).IsEqualTo("\u0002");
        _ = cancellationToken;
    }

    [Test]
    [Timeout(30000)]
    public async Task Probe_EmptyAndNulStringReturns(CancellationToken cancellationToken)
    {
        // Output command present but never executed, and NUL-only
        // output: both collapse to empty / null for string returns.
        await Assert.That(BrainfuckProbe.RunEmptyOutput()).IsEqualTo("");
        await Assert.That(BrainfuckProbe.RunEmptyOutputNullable()).IsNull();
        await Assert.That(await BrainfuckProbe.RunEmptyOutputTask()).IsEqualTo("");
        await Assert.That(await BrainfuckProbe.RunEmptyOutputTaskNullable()).IsNull();
        await Assert.That(BrainfuckProbe.RunNulOutput()).IsEqualTo("");
        await Assert.That(BrainfuckProbe.RunNulOutputNullable()).IsNull();
        await Assert.That(await BrainfuckProbe.RunNulOutputTask()).IsEqualTo("");
        await Assert.That(await BrainfuckProbe.RunNulOutputValueTaskNullable()).IsNull();
        _ = cancellationToken;
    }

    [Test]
    [Timeout(30000)]
    public async Task Probe_NoOutputShapes(CancellationToken cancellationToken)
    {
        BrainfuckProbe.RunNoOutputVoid();
        await Assert.That(BrainfuckProbe.RunNoOutputInt()).IsEqualTo(0);
        await BrainfuckProbe.RunNoOutputTask();
        await Assert.That(await BrainfuckProbe.RunNoOutputTaskInt()).IsEqualTo(0);
        await BrainfuckProbe.RunNoOutputValueTask();
        await Assert.That(await BrainfuckProbe.RunNoOutputValueTaskInt()).IsEqualTo(0);
        await Assert.That(BrainfuckProbe.RunNoOutputString()).IsEqualTo("");
        await Assert.That(BrainfuckProbe.RunNoOutputNullableString()).IsNull();
        await Assert.That(await BrainfuckProbe.RunNoOutputTaskString()).IsEqualTo("");
        await Assert.That(await BrainfuckProbe.RunNoOutputTaskNullableString()).IsNull();
        await Assert.That(await BrainfuckProbe.RunNoOutputValueTaskString()).IsEqualTo("");
        await Assert.That(await BrainfuckProbe.RunNoOutputValueTaskNullableString()).IsNull();
        await Assert.That(BrainfuckProbe.RunNoOutputEnumerable().ToArray()).IsEmpty();

        var asyncBytes = new List<byte>();
        await foreach (var b in BrainfuckProbe.RunNoOutputAsyncEnumerable())
            asyncBytes.Add(b);
        await Assert.That(asyncBytes).IsEmpty();
        _ = cancellationToken;
    }

    [Test]
    [Timeout(30000)]
    public async Task Probe_EnumerableShapes(CancellationToken cancellationToken)
    {
        await Assert.That(Encoding.UTF8.GetString([.. BrainfuckProbe.RunDigitsEnumerable()]))
            .IsEqualTo("0123456789");
        await Assert.That(BrainfuckProbe.RunWrapEnumerable().ToArray())
            .IsEquivalentTo(new byte[] { 255 });
        await Assert.That(Encoding.UTF8.GetString([.. BrainfuckProbe.RunEchoEnumerable("A")]))
            .IsEqualTo("A");

        var digits = new List<byte>();
        await foreach (var b in BrainfuckProbe.RunDigitsAsyncEnumerable(cancellationToken))
            digits.Add(b);
        await Assert.That(Encoding.UTF8.GetString([.. digits])).IsEqualTo("0123456789");

        var nul = new List<byte>();
        await foreach (var b in BrainfuckProbe.RunNulAsyncEnumerable())
            nul.Add(b);
        await Assert.That(nul.ToArray()).IsEquivalentTo(new byte[] { 0 });

        var echo = new List<byte>();
        await foreach (var b in BrainfuckProbe.RunEchoAsyncEnumerable("B", cancellationToken))
            echo.Add(b);
        await Assert.That(Encoding.UTF8.GetString([.. echo])).IsEqualTo("B");
    }

    [Test]
    [Timeout(30000)]
    public async Task Probe_InputShapes(CancellationToken cancellationToken)
    {
        await Assert.That(BrainfuckProbe.RunEchoString("A")).IsEqualTo("A");
        await Assert.That(BrainfuckProbe.RunEchoString("")).IsEqualTo("");
        await Assert.That(await BrainfuckProbe.RunEchoStringTask("A", cancellationToken)).IsEqualTo("A");
        await Assert.That(await BrainfuckProbe.RunEchoStringTask("", cancellationToken)).IsEqualTo("");
        await Assert.That(await BrainfuckProbe.RunEchoStringValueTask("A")).IsEqualTo("A");
        await Assert.That(BrainfuckProbe.RunEchoSecondString("AB")).IsEqualTo("B");
        // Second input at EOF leaves the cell unchanged.
        await Assert.That(BrainfuckProbe.RunEchoSecondString("A")).IsEqualTo("A");

        await Assert.That(BrainfuckProbe.RunEchoTextReader(new StringReader("A"))).IsEqualTo("A");
        await Assert.That(BrainfuckProbe.RunEchoTextReader(new StringReader(""))).IsEqualTo("");
        await Assert.That(await BrainfuckProbe.RunEchoTextReaderTask(new StringReader("A"), cancellationToken)).IsEqualTo("A");
        await Assert.That(await BrainfuckProbe.RunEchoTextReaderTask(new StringReader(""), cancellationToken)).IsEqualTo("");

        await Assert.That(BrainfuckProbe.RunEchoPipeReader(
            await CompletedPipeReaderAsync("A", cancellationToken))).IsEqualTo("A");
        await Assert.That(BrainfuckProbe.RunEchoPipeReader(
            await CompletedPipeReaderAsync("", cancellationToken))).IsEqualTo("");
        await Assert.That(await BrainfuckProbe.RunEchoPipeReaderTask(
            await CompletedPipeReaderAsync("A", cancellationToken), cancellationToken)).IsEqualTo("A");
        await Assert.That(await BrainfuckProbe.RunEchoPipeReaderTask(
            await CompletedPipeReaderAsync("", cancellationToken), cancellationToken)).IsEqualTo("");
        // Unread input bytes stay readable by the caller afterwards:
        // the generated finally must AdvanceTo the leftover buffer.
        var leftoverReader = await CompletedPipeReaderAsync("AB", cancellationToken);
        await Assert.That(BrainfuckProbe.RunEchoPipeReader(leftoverReader)).IsEqualTo("A");
        await Assert.That(leftoverReader.TryRead(out var leftover)).IsTrue();
        await Assert.That(Encoding.UTF8.GetString(
            System.Buffers.BuffersExtensions.ToArray(leftover.Buffer))).IsEqualTo("B");
        leftoverReader.AdvanceTo(leftover.Buffer.End);
        var leftoverReaderTask = await CompletedPipeReaderAsync("AB", cancellationToken);
        await Assert.That(await BrainfuckProbe.RunEchoPipeReaderTask(
            leftoverReaderTask, cancellationToken)).IsEqualTo("A");
        await Assert.That(leftoverReaderTask.TryRead(out var leftoverTask)).IsTrue();
        await Assert.That(Encoding.UTF8.GetString(
            System.Buffers.BuffersExtensions.ToArray(leftoverTask.Buffer))).IsEqualTo("B");
        leftoverReaderTask.AdvanceTo(leftoverTask.Buffer.End);
    }

    [Test]
    [Timeout(30000)]
    public async Task Probe_InputOnlyShapes(CancellationToken cancellationToken)
    {
        BrainfuckProbe.RunInputOnlyString("AB");
        BrainfuckProbe.RunInputOnlyString("");
        await Assert.That(await BrainfuckProbe.RunInputOnlyStringTask("AB")).IsEqualTo("");
        await Assert.That(await BrainfuckProbe.RunInputOnlyStringTask("")).IsEqualTo("");
        await Assert.That(await BrainfuckProbe.RunInputOnlyStringValueTask("AB")).IsNull();
        await Assert.That(BrainfuckProbe.RunInputOnlyTextReader(new StringReader("AB"))).IsEqualTo("");
        await Assert.That(BrainfuckProbe.RunInputOnlyTextReader(new StringReader(""))).IsEqualTo("");
        await Assert.That(await BrainfuckProbe.RunInputOnlyTextReaderTask(new StringReader("AB"))).IsNull();
        await Assert.That(await BrainfuckProbe.RunInputOnlyTextReaderTask(new StringReader(""))).IsNull();
        _ = cancellationToken;
    }

    [Test]
    [Timeout(30000)]
    public async Task Probe_PipeWriterShapes(CancellationToken cancellationToken)
    {
        var pipe = new Pipe();
        BrainfuckProbe.RunDigitsPipeWriter(pipe.Writer);
        await Assert.That(await ReadPipeAsync(pipe, cancellationToken)).IsEqualTo("0123456789");

        pipe = new Pipe();
        await BrainfuckProbe.RunDigitsPipeWriterTask(pipe.Writer, cancellationToken);
        await Assert.That(await ReadPipeAsync(pipe, cancellationToken)).IsEqualTo("0123456789");

        pipe = new Pipe();
        await BrainfuckProbe.RunDigitsPipeWriterValueTask(pipe.Writer);
        await Assert.That(await ReadPipeAsync(pipe, cancellationToken)).IsEqualTo("0123456789");

        pipe = new Pipe();
        await Assert.That(BrainfuckProbe.RunDigitsPipeWriterInt(pipe.Writer)).IsEqualTo(0);
        await Assert.That(await ReadPipeAsync(pipe, cancellationToken)).IsEqualTo("0123456789");

        pipe = new Pipe();
        await Assert.That(await BrainfuckProbe.RunDigitsPipeWriterTaskInt(pipe.Writer)).IsEqualTo(0);
        await Assert.That(await ReadPipeAsync(pipe, cancellationToken)).IsEqualTo("0123456789");

        pipe = new Pipe();
        await Assert.That(await BrainfuckProbe.RunDigitsPipeWriterValueTaskInt(pipe.Writer)).IsEqualTo(0);
        await Assert.That(await ReadPipeAsync(pipe, cancellationToken)).IsEqualTo("0123456789");
    }

    [Test]
    [Timeout(30000)]
    public async Task Probe_TextWriterShapes(CancellationToken cancellationToken)
    {
        var writer = new StringWriter();
        BrainfuckProbe.RunDigitsTextWriter(writer);
        await Assert.That(writer.ToString()).IsEqualTo("0123456789");

        writer = new StringWriter();
        await BrainfuckProbe.RunDigitsTextWriterTask(writer, cancellationToken);
        await Assert.That(writer.ToString()).IsEqualTo("0123456789");

        writer = new StringWriter();
        await BrainfuckProbe.RunDigitsTextWriterValueTask(writer);
        await Assert.That(writer.ToString()).IsEqualTo("0123456789");

        writer = new StringWriter();
        await Assert.That(BrainfuckProbe.RunDigitsTextWriterInt(writer)).IsEqualTo(0);
        await Assert.That(writer.ToString()).IsEqualTo("0123456789");

        writer = new StringWriter();
        await Assert.That(await BrainfuckProbe.RunDigitsTextWriterTaskInt(writer)).IsEqualTo(0);
        await Assert.That(writer.ToString()).IsEqualTo("0123456789");

        writer = new StringWriter();
        await Assert.That(await BrainfuckProbe.RunDigitsTextWriterValueTaskInt(writer)).IsEqualTo(0);
        await Assert.That(writer.ToString()).IsEqualTo("0123456789");

        writer = new StringWriter();
        BrainfuckProbe.RunEmptyTextWriter(writer);
        await Assert.That(writer.ToString()).IsEqualTo("");

        writer = new StringWriter();
        await BrainfuckProbe.RunEmptyTextWriterTask(writer);
        await Assert.That(writer.ToString()).IsEqualTo("");

        writer = new StringWriter();
        BrainfuckProbe.RunNulTextWriter(writer);
        await Assert.That(writer.ToString()).IsEqualTo("");

        writer = new StringWriter();
        await BrainfuckProbe.RunNulTextWriterTask(writer);
        await Assert.That(writer.ToString()).IsEqualTo("");

        writer = new StringWriter();
        BrainfuckProbe.RunNoOutputTextWriter(writer);
        await Assert.That(writer.ToString()).IsEqualTo("");

        writer = new StringWriter();
        await Assert.That(BrainfuckProbe.RunNoOutputTextWriterInt(writer)).IsEqualTo(0);
        await Assert.That(writer.ToString()).IsEqualTo("");
    }

    [Test]
    [Timeout(30000)]
    public async Task Probe_CombinedInputOutputShapes(CancellationToken cancellationToken)
    {
        var writer = new StringWriter();
        BrainfuckProbe.RunEchoTextReaderTextWriter(new StringReader("A"), writer);
        await Assert.That(writer.ToString()).IsEqualTo("A");

        writer = new StringWriter();
        await BrainfuckProbe.RunEchoTextReaderTextWriterTask(new StringReader("A"), writer);
        await Assert.That(writer.ToString()).IsEqualTo("A");

        writer = new StringWriter();
        await Assert.That(await BrainfuckProbe.RunEchoTextReaderTextWriterValueTaskInt(
            new StringReader("A"), writer)).IsEqualTo(0);
        await Assert.That(writer.ToString()).IsEqualTo("A");

        writer = new StringWriter();
        await Assert.That(BrainfuckProbe.RunEchoStringTextWriterInt("A", writer)).IsEqualTo(0);
        await Assert.That(writer.ToString()).IsEqualTo("A");

        var pipe = new Pipe();
        BrainfuckProbe.RunEchoPipeReaderPipeWriter(
            await CompletedPipeReaderAsync("A", cancellationToken), pipe.Writer);
        await Assert.That(await ReadPipeAsync(pipe, cancellationToken)).IsEqualTo("A");

        pipe = new Pipe();
        await BrainfuckProbe.RunEchoPipeReaderPipeWriterTask(
            await CompletedPipeReaderAsync("A", cancellationToken), pipe.Writer, cancellationToken);
        await Assert.That(await ReadPipeAsync(pipe, cancellationToken)).IsEqualTo("A");
    }

    [Test]
    [Timeout(30000)]
    public async Task Probe_LoggerShapes(CancellationToken cancellationToken)
    {
        var logger = new ListLogger();
        await Assert.That(BrainfuckProbe.RunAllCommandsWithLogger(logger)).IsEqualTo("\u0004\u0001");
        await Assert.That(logger.Logs).IsNotEmpty();

        var disabled = new ListLogger { Enabled = false };
        await Assert.That(BrainfuckProbe.RunAllCommandsWithLogger(disabled)).IsEqualTo("\u0004\u0001");
        await Assert.That(disabled.Logs).IsEmpty();

        await Assert.That(BrainfuckProbe.RunAllCommandsWithLogger(null!)).IsEqualTo("\u0004\u0001");

        var generic = new GenericListLogger<object>();
        await Assert.That(BrainfuckProbe.RunDigitsWithGenericLogger(generic)).IsEqualTo("0123456789");
        await Assert.That(generic.Logs).IsNotEmpty();

        var noOutput = new ListLogger();
        BrainfuckProbe.RunNoOutputWithLogger(noOutput);
        await Assert.That(noOutput.Logs).IsNotEmpty();

        var echo = new ListLogger();
        await Assert.That(await BrainfuckProbe.RunEchoWithLogger("A", echo, cancellationToken)).IsEqualTo("A");
        await Assert.That(echo.Logs).IsNotEmpty();

        var field = new ListLogger();
        await Assert.That(new BrainfuckFieldLoggerProbe(field).Run()).IsEqualTo("\u0004");
        await Assert.That(field.Logs).IsNotEmpty();
        await Assert.That(new BrainfuckFieldLoggerProbe(null).Run()).IsEqualTo("\u0004");

        var primary = new GenericListLogger<BrainfuckPrimaryConstructorLoggerProbe>();
        await Assert.That(new BrainfuckPrimaryConstructorLoggerProbe(primary).Run()).IsEqualTo("\u0004");
        await Assert.That(primary.Logs).IsNotEmpty();
    }

    [Test]
    [Timeout(30000)]
    public async Task Probe_CustomTokensAndContainingTypes(CancellationToken cancellationToken)
    {
        await Assert.That(BrainfuckProbe.RunCustomTokens("A")).IsEqualTo("A");
        await Assert.That(new BrainfuckInstanceProbe().Run()).IsEqualTo("\u0005");
        await Assert.That(BrainfuckGenericProbe<int>.Run()).IsEqualTo("\u0005");
        await Assert.That(BrainfuckOuterProbe.Inner.Run()).IsEqualTo("\u0005");
        _ = cancellationToken;
    }
}
#endif
