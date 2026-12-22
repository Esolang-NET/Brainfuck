using System.IO.Pipelines;
using Microsoft.Extensions.Logging;

namespace Esolang.Brainfuck.Generator.CoverageProbe;

// Generated-method declarations exercised by Generator.Tests so the
// emitted method bodies run under the coverage collector. The CI
// coverage gate measures the generated files of this assembly
// separately from product code; these declarations are what drives
// it.
//
// Brainfuck emission varies per program and signature, so the probe
// covers the supported return/input/output/logger shapes against a
// small set of programs: output, no output, output that produces no
// bytes at runtime, NUL output, input echo, and every command.
public static partial class BrainfuckProbe
{
    const string Digits = "++++++[>++++++++<-]++++++++++[>.+<-]";
    const string Echo = ",.";
    const string EchoSecond = ",,.";
    const string AllCommands = "comment ++[>++<-]>.--<+.";
    const string SkippedLoop = "[++]++.";
    const string SkippedOutput = "[.]";
    const string NulOutput = ".";
    const string WrapOutput = "-.";
    const string NoOutput = "++>++<";
    const string InputOnly = ",>,<";

    // String returns, with and without runtime output.
    [GenerateBrainfuckMethod(Digits)]
    public static partial string RunDigits();

    [GenerateBrainfuckMethod(Digits)]
    public static partial string? RunDigitsNullable();

    [GenerateBrainfuckMethod(Digits)]
    public static partial Task<string> RunDigitsTask();

    [GenerateBrainfuckMethod(Digits)]
    public static partial Task<string?> RunDigitsTaskNullable();

    [GenerateBrainfuckMethod(Digits)]
    public static partial ValueTask<string> RunDigitsValueTask();

    [GenerateBrainfuckMethod(Digits)]
    public static partial ValueTask<string?> RunDigitsValueTaskNullable();

    [GenerateBrainfuckMethod(SkippedOutput)]
    public static partial string RunEmptyOutput();

    [GenerateBrainfuckMethod(SkippedOutput)]
    public static partial string? RunEmptyOutputNullable();

    [GenerateBrainfuckMethod(SkippedOutput)]
    public static partial Task<string> RunEmptyOutputTask();

    [GenerateBrainfuckMethod(SkippedOutput)]
    public static partial Task<string?> RunEmptyOutputTaskNullable();

    [GenerateBrainfuckMethod(NulOutput)]
    public static partial string RunNulOutput();

    [GenerateBrainfuckMethod(NulOutput)]
    public static partial string? RunNulOutputNullable();

    [GenerateBrainfuckMethod(NulOutput)]
    public static partial Task<string> RunNulOutputTask();

    [GenerateBrainfuckMethod(NulOutput)]
    public static partial ValueTask<string?> RunNulOutputValueTaskNullable();

    [GenerateBrainfuckMethod(AllCommands)]
    public static partial string RunAllCommands();

    [GenerateBrainfuckMethod(SkippedLoop)]
    public static partial string RunSkippedLoop();

    // No-output programs across every return shape.
    [GenerateBrainfuckMethod(NoOutput)]
    public static partial void RunNoOutputVoid();

    [GenerateBrainfuckMethod(NoOutput)]
    public static partial int RunNoOutputInt();

    [GenerateBrainfuckMethod(NoOutput)]
    public static partial Task RunNoOutputTask();

    [GenerateBrainfuckMethod(NoOutput)]
    public static partial Task<int> RunNoOutputTaskInt();

    [GenerateBrainfuckMethod(NoOutput)]
    public static partial ValueTask RunNoOutputValueTask();

    [GenerateBrainfuckMethod(NoOutput)]
    public static partial ValueTask<int> RunNoOutputValueTaskInt();

    [GenerateBrainfuckMethod(NoOutput)]
    public static partial string RunNoOutputString();

    [GenerateBrainfuckMethod(NoOutput)]
    public static partial string? RunNoOutputNullableString();

    [GenerateBrainfuckMethod(NoOutput)]
    public static partial Task<string> RunNoOutputTaskString();

    [GenerateBrainfuckMethod(NoOutput)]
    public static partial Task<string?> RunNoOutputTaskNullableString();

    [GenerateBrainfuckMethod(NoOutput)]
    public static partial ValueTask<string> RunNoOutputValueTaskString();

    [GenerateBrainfuckMethod(NoOutput)]
    public static partial ValueTask<string?> RunNoOutputValueTaskNullableString();

    [GenerateBrainfuckMethod(NoOutput)]
    public static partial IEnumerable<byte> RunNoOutputEnumerable();

    [GenerateBrainfuckMethod(NoOutput)]
    public static partial IAsyncEnumerable<byte> RunNoOutputAsyncEnumerable();

    // Byte-sequence returns.
    [GenerateBrainfuckMethod(Digits)]
    public static partial IEnumerable<byte> RunDigitsEnumerable();

    [GenerateBrainfuckMethod(Digits)]
    public static partial IAsyncEnumerable<byte> RunDigitsAsyncEnumerable(CancellationToken cancellationToken = default);

    [GenerateBrainfuckMethod(WrapOutput)]
    public static partial IEnumerable<byte> RunWrapEnumerable();

    [GenerateBrainfuckMethod(NulOutput)]
    public static partial IAsyncEnumerable<byte> RunNulAsyncEnumerable();

    [GenerateBrainfuckMethod(Echo)]
    public static partial IEnumerable<byte> RunEchoEnumerable(string input);

    [GenerateBrainfuckMethod(Echo)]
    public static partial IAsyncEnumerable<byte> RunEchoAsyncEnumerable(string input, CancellationToken cancellationToken = default);

    // Input shapes.
    [GenerateBrainfuckMethod(Echo)]
    public static partial string RunEchoString(string input);

    [GenerateBrainfuckMethod(Echo)]
    public static partial Task<string> RunEchoStringTask(string input, CancellationToken cancellationToken = default);

    [GenerateBrainfuckMethod(Echo)]
    public static partial ValueTask<string?> RunEchoStringValueTask(string input);

    [GenerateBrainfuckMethod(EchoSecond)]
    public static partial string RunEchoSecondString(string input);

    [GenerateBrainfuckMethod(Echo)]
    public static partial string RunEchoTextReader(TextReader input);

    [GenerateBrainfuckMethod(Echo)]
    public static partial Task<string> RunEchoTextReaderTask(TextReader input, CancellationToken cancellationToken = default);

    [GenerateBrainfuckMethod(Echo)]
    public static partial string RunEchoPipeReader(PipeReader input);

    [GenerateBrainfuckMethod(Echo)]
    public static partial Task<string> RunEchoPipeReaderTask(PipeReader input, CancellationToken cancellationToken = default);

    [GenerateBrainfuckMethod(InputOnly)]
    public static partial void RunInputOnlyString(string input);

    [GenerateBrainfuckMethod(InputOnly)]
    public static partial Task<string> RunInputOnlyStringTask(string input);

    [GenerateBrainfuckMethod(InputOnly)]
    public static partial ValueTask<string?> RunInputOnlyStringValueTask(string input);

    [GenerateBrainfuckMethod(InputOnly)]
    public static partial string RunInputOnlyTextReader(TextReader input);

    [GenerateBrainfuckMethod(InputOnly)]
    public static partial Task<string?> RunInputOnlyTextReaderTask(TextReader input);

    // Output-parameter shapes.
    [GenerateBrainfuckMethod(Digits)]
    public static partial void RunDigitsPipeWriter(PipeWriter output);

    [GenerateBrainfuckMethod(Digits)]
    public static partial Task RunDigitsPipeWriterTask(PipeWriter output, CancellationToken cancellationToken = default);

    [GenerateBrainfuckMethod(Digits)]
    public static partial ValueTask RunDigitsPipeWriterValueTask(PipeWriter output);

    [GenerateBrainfuckMethod(Digits)]
    public static partial int RunDigitsPipeWriterInt(PipeWriter output);

    [GenerateBrainfuckMethod(Digits)]
    public static partial Task<int> RunDigitsPipeWriterTaskInt(PipeWriter output);

    [GenerateBrainfuckMethod(Digits)]
    public static partial ValueTask<int> RunDigitsPipeWriterValueTaskInt(PipeWriter output);

    [GenerateBrainfuckMethod(Digits)]
    public static partial void RunDigitsTextWriter(TextWriter output);

    [GenerateBrainfuckMethod(Digits)]
    public static partial Task RunDigitsTextWriterTask(TextWriter output, CancellationToken cancellationToken = default);

    [GenerateBrainfuckMethod(Digits)]
    public static partial ValueTask RunDigitsTextWriterValueTask(TextWriter output);

    [GenerateBrainfuckMethod(Digits)]
    public static partial int RunDigitsTextWriterInt(TextWriter output);

    [GenerateBrainfuckMethod(Digits)]
    public static partial Task<int> RunDigitsTextWriterTaskInt(TextWriter output);

    [GenerateBrainfuckMethod(Digits)]
    public static partial ValueTask<int> RunDigitsTextWriterValueTaskInt(TextWriter output);

    [GenerateBrainfuckMethod(SkippedOutput)]
    public static partial void RunEmptyTextWriter(TextWriter output);

    [GenerateBrainfuckMethod(SkippedOutput)]
    public static partial Task RunEmptyTextWriterTask(TextWriter output);

    [GenerateBrainfuckMethod(NulOutput)]
    public static partial void RunNulTextWriter(TextWriter output);

    [GenerateBrainfuckMethod(NulOutput)]
    public static partial Task RunNulTextWriterTask(TextWriter output);

    [GenerateBrainfuckMethod(NoOutput)]
    public static partial void RunNoOutputTextWriter(TextWriter output);

    [GenerateBrainfuckMethod(NoOutput)]
    public static partial int RunNoOutputTextWriterInt(TextWriter output);

    // Combined input/output shapes.
    [GenerateBrainfuckMethod(Echo)]
    public static partial void RunEchoTextReaderTextWriter(TextReader input, TextWriter output);

    [GenerateBrainfuckMethod(Echo)]
    public static partial Task RunEchoTextReaderTextWriterTask(TextReader input, TextWriter output);

    [GenerateBrainfuckMethod(Echo)]
    public static partial ValueTask<int> RunEchoTextReaderTextWriterValueTaskInt(TextReader input, TextWriter output);

    [GenerateBrainfuckMethod(Echo)]
    public static partial int RunEchoStringTextWriterInt(string input, TextWriter output);

    [GenerateBrainfuckMethod(Echo)]
    public static partial void RunEchoPipeReaderPipeWriter(PipeReader input, PipeWriter output);

    [GenerateBrainfuckMethod(Echo)]
    public static partial Task RunEchoPipeReaderPipeWriterTask(PipeReader input, PipeWriter output, CancellationToken cancellationToken = default);

    // Logger shapes.
    [GenerateBrainfuckMethod(AllCommands)]
    public static partial string RunAllCommandsWithLogger(ILogger logger);

    [GenerateBrainfuckMethod(Digits)]
    public static partial string RunDigitsWithGenericLogger(ILogger<object> logger);

    [GenerateBrainfuckMethod(NoOutput)]
    public static partial void RunNoOutputWithLogger(ILogger logger);

    [GenerateBrainfuckMethod(Echo)]
    public static partial Task<string> RunEchoWithLogger(string input, ILogger logger, CancellationToken cancellationToken = default);

    // Custom command tokens.
    [GenerateBrainfuckMethod("😄😃", Syntax = BrainfuckSyntax.Custom, IncrementPointer = ">", DecrementPointer = "<", IncrementCurrent = "+", DecrementCurrent = "-", Output = "😃", Input = "😄", Begin = "[", End = "]")]
    public static partial string RunCustomTokens(string input);
}

public partial class BrainfuckFieldLoggerProbe(ILogger? logger)
{
    readonly ILogger? logger = logger;

    [GenerateBrainfuckMethod("++[>++<-]>.")]
    public partial string Run();
}

public partial class BrainfuckPrimaryConstructorLoggerProbe(ILogger<BrainfuckPrimaryConstructorLoggerProbe> logger)
{
    [GenerateBrainfuckMethod("++[>++<-]>.")]
    public partial string Run();
}

public partial class BrainfuckInstanceProbe
{
    [GenerateBrainfuckMethod("+++++.")]
    public partial string Run();
}

public static partial class BrainfuckGenericProbe<T>
{
    [GenerateBrainfuckMethod("+++++.")]
    public static partial string Run();
}

public static partial class BrainfuckOuterProbe
{
    public static partial class Inner
    {
        [GenerateBrainfuckMethod("+++++.")]
        public static partial string Run();
    }
}
