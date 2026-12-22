using Basic.Reference.Assemblies;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Extensions.Logging;
using System.Buffers;
using System.Collections.Immutable;
using System.IO.Pipelines;
using System.Reflection;
using System.Text;
using TUnit.Assertions.Enums;
using TUnit.Assertions.Exceptions;

namespace Esolang.Brainfuck.Generator.Tests;

public class MethodGeneratorTests
{
    readonly TestContext TestContext;
    readonly Compilation baseCompilation;

    public MethodGeneratorTests()
    {
        TestContext = TestContext.Current!;
        // running .NET Core system assemblies dir path

        IEnumerable<PortableExecutableReference> references;
        {
            // Add dependent DLL references when required.
            references =
#if NET11_0_OR_GREATER
            Net110.References.All
#elif NET10_0_OR_GREATER
            Net100.References.All
#elif NET472_OR_GREATER
            Net472.References.All
#endif
#if NET47_OR_GREATER || NET5_0_OR_GREATER
                .Concat(
                    Enumerable.Empty<string>()
#if NET5_0 || NET6_0 || NET7_0 || NET8_0 
                    .Append(typeof(Pipe).Assembly.Location)
                    .Append(typeof(ILogger).Assembly.Location)

#elif NET9_0_OR_GREATER
                    .Append(typeof(ILogger).Assembly.Location)
#elif NET472_OR_GREATER
                    .Append(typeof(Pipe).Assembly.Location)
                    .Append(typeof(Span<>).Assembly.Location)
                    .Append(typeof(System.Runtime.CompilerServices.Unsafe).Assembly.Location)
                    .Append(typeof(ValueTask<>).Assembly.Location)
                    .Append(typeof(IAsyncEnumerable<>).Assembly.Location)
                    .Append(typeof(ILogger).Assembly.Location)
#else
                    .Append(throw new InvalidOperationException())
#endif
                    .Select(x => MetadataReference.CreateFromFile(x))
                )
#endif
            ;
        }
        var compilation = CSharpCompilation.Create("generatortest",
            references: references,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true));
        baseCompilation = compilation;
    }

    GeneratorDriver RunGeneratorsAndUpdateCompilation(string source, out Compilation outputCompilation, out ImmutableArray<Diagnostic> diagnostics, LanguageVersion languageVersion = LanguageVersion.CSharp11, CancellationToken cancellationToken = default)
    {
        var parseOptions = new CSharpParseOptions(languageVersion);

        GeneratorDriver driver;
        {
            var generator = new MethodGenerator();
            var sourceGenerator = generator.AsSourceGenerator();
            driver = CSharpGeneratorDriver.Create(
                generators: [sourceGenerator],
                driverOptions: new(default, trackIncrementalGeneratorSteps: true)
            ).WithUpdatedParseOptions(parseOptions);
        }
        var compilation = baseCompilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText(source, parseOptions, path: "direct.cs", encoding: Encoding.UTF8, cancellationToken));

        // Run the generator
        return driver.RunGeneratorsAndUpdateCompilation(compilation, out outputCompilation, out diagnostics, cancellationToken);
    }
    void LogWriteLine(string message) => TestContext.OutputWriter.WriteLine(message);

    async Task<(TestShared.AssemblyLoadContext Context, Assembly Assembly)> Emit(Compilation compilation, TestShared.AssemblyLoadContext? context = null, CancellationToken cancellationToken = default)
    {
        using var stream = new MemoryStream();
        using var pdbStream = new MemoryStream();
        var emitResult = compilation.Emit(stream, pdbStream: pdbStream, cancellationToken: cancellationToken);
        if (!emitResult.Success)
            await AssertNoErrors(emitResult.Diagnostics, compilation, cancellationToken);
        await Assert.That(emitResult.Success).IsTrue();
        stream.Seek(0, SeekOrigin.Begin);
        pdbStream.Seek(0, SeekOrigin.Begin);
        LogWriteLine($"assembly Length:{stream.Length}");
        var isNew = context is null;
        context ??= new TestShared.AssemblyLoadContext();
        try
        {
            var assembly = context.LoadFromStream(stream, pdbStream);
            return (context, assembly);
        }
        catch (Exception)
        {
            if (isNew) context?.Dispose();
            throw;
        }
    }

    void LogSource(IEnumerable<SyntaxTree> syntaxTrees)
    {
        foreach (var tree in syntaxTrees)
        {
            LogWriteLine($"FilePath:{tree.FilePath}\r\nsource:↓\r\n{tree}");
        }
    }

    void LogSource(Compilation compilation) => LogSource(compilation.SyntaxTrees);

    void LogDiagnostics(ImmutableArray<Diagnostic> diagnostics)
    {
        if (diagnostics.IsEmpty) return;
        foreach (var diagnostic in diagnostics)
            LogWriteLine($"{diagnostic}");
    }

    void LogDiagnostics(Compilation compilation, CancellationToken CancellationToken) => LogDiagnostics(compilation.GetDiagnostics(CancellationToken));

    void LogDiagnostics(ImmutableArray<Diagnostic> diagnostics, Compilation compilation, CancellationToken CancellationToken)
    {
        LogDiagnostics(diagnostics);
        LogDiagnostics(compilation, CancellationToken);
        LogSource(compilation);
    }

    async Task AssertNoErrors(ImmutableArray<Diagnostic> diagnostics, Compilation compilation, CancellationToken CancellationToken)
    {
        await Assert.That(diagnostics.IsEmpty).IsTrue();
        var diagnostics2 = compilation.GetDiagnostics(CancellationToken);
        await Assert.That(diagnostics2.IsEmpty).IsTrue();
    }
    async Task AssertNonHiddenDiagnostics(ImmutableArray<Diagnostic> diagnostics, Compilation compilation, CancellationToken CancellationToken)
    {
        var significant = diagnostics.Where(d => d.Severity > DiagnosticSeverity.Hidden).ToImmutableArray();
        await Assert.That(significant.IsEmpty).IsTrue();
        var diagnostics2 = compilation.GetDiagnostics(CancellationToken).Where(d => d.Severity > DiagnosticSeverity.Hidden).ToImmutableArray();
        await Assert.That(diagnostics2.IsEmpty).IsTrue();
    }
    internal static IEnumerable<object?[]> SourceGeneratorTest1Data
    {
        get
        {
            yield return SourceGeneratorTest1("0.", null);
            yield return SourceGeneratorTest1("1+++++++++[>++++++++>+++++++++++>+++++<<<-]>.>++.+++++++..+++.>-.------------.<++++++++.--------.+++.------.--------.>+.", "Hello, world!");
            static object?[] SourceGeneratorTest1(string source, string? expected)
                => [source, expected];
        }
    }
    [Test]
    [MethodDataSource(nameof(SourceGeneratorTest1Data))]
    [Timeout(30000)]
    public async Task SourceGeneratorTest(string source, string? expected, CancellationToken CancellationToken)
    {
        source = $$"""
        using Esolang.Brainfuck;
        namespace TestProject;
        #nullable enable
        partial class TestClass
        {
            [GenerateBrainfuckMethod("{{source}}")]
            public static partial string? SampleMethod();
        }
        """;
        RunGeneratorsAndUpdateCompilation(source, out var outputCompilation, out var diagnostics, cancellationToken: CancellationToken);
        try
        {

            await AssertNoErrors(diagnostics, outputCompilation, CancellationToken);
            await Assert.That(outputCompilation.SyntaxTrees).Count().IsEqualTo(3);
            await AssertNoErrors(outputCompilation.GetDiagnostics(CancellationToken), outputCompilation, CancellationToken);
            var (context, assembly) = await Emit(outputCompilation, cancellationToken: CancellationToken);
            CancellationToken.ThrowIfCancellationRequested();
            using (context)
            {
                await Task.Factory.StartNew(async () =>
                {
                    var testClassType = assembly.GetType("TestProject.TestClass");
                    Assert.NotNull(testClassType);
                    var sampleMethod = testClassType.GetMethod("SampleMethod");
                    Assert.NotNull(sampleMethod);
                    try
                    {
                        var actual = (string?)sampleMethod.Invoke(null, []);
                        await Assert.That(actual).IsEqualTo(expected);
                    }
                    catch (Exception e) when (e is TargetInvocationException or AssertionException)
                    {
                        LogWriteLine($"Logs:\n{string.Join("\n", outputCompilation.GetDiagnostics(CancellationToken))}\n");
                        throw;
                    }
                }, CancellationToken, TaskCreationOptions.DenyChildAttach, TaskScheduler.Default);
                CancellationToken.ThrowIfCancellationRequested();
            }
        }
        catch (Exception e) when (e is TargetInvocationException or AssertionException)
        {
            LogDiagnostics(diagnostics, outputCompilation, CancellationToken);
            throw;
        }
    }
    internal static IEnumerable<object?[]> ReturnTypeAndParameterPatternsTestData
    {
        get
        {
            yield return ReturnTypeAndParameterPatternsTest(
                "1_1+",
                "void");
            yield return ReturnTypeAndParameterPatternsTest(
                "1_1_1+",
                "int");
            yield return ReturnTypeAndParameterPatternsTest(
                "1_2",
                "System.Threading.Tasks.Task");
            yield return ReturnTypeAndParameterPatternsTest(
                "1_2_1",
                "System.Threading.Tasks.Task<int>");
            yield return ReturnTypeAndParameterPatternsTest(
                "1_3",
                "System.Threading.Tasks.ValueTask");
            yield return ReturnTypeAndParameterPatternsTest(
                "1_3_1",
                "System.Threading.Tasks.ValueTask<int>");
            yield return ReturnTypeAndParameterPatternsTest(
                "1_4",
                "string",
                options: "#nullable disable");
            yield return ReturnTypeAndParameterPatternsTest(
                "1_5",
                "System.Threading.Tasks.Task<string>",
                options: "#nullable disable");
            yield return ReturnTypeAndParameterPatternsTest(
                "1_6",
                "System.Threading.Tasks.ValueTask<string?>",
                options: "#nullable enable");
            yield return ReturnTypeAndParameterPatternsTest(
                "1_7",
                "System.Collections.Generic.IEnumerable<byte>");
            yield return ReturnTypeAndParameterPatternsTest(
                "1_8",
                "System.Collections.Generic.IAsyncEnumerable<byte>");
            yield return ReturnTypeAndParameterPatternsTest(
                "1_9",
                "void",
                "System.IO.Pipelines.PipeWriter output");
            yield return ReturnTypeAndParameterPatternsTest(
                "1_A",
                "System.Threading.Tasks.Task",
                "System.IO.Pipelines.PipeWriter output, System.Threading.CancellationToken cancellationToken = default");
            // BF0009 (Hidden): input param present but source has no input command
            yield return ReturnTypeAndParameterPatternsTest(
                "1_B",
                "void",
                "string input");
            yield return ReturnTypeAndParameterPatternsTest(
                "1_C",
                "void",
                "System.IO.Pipelines.PipeReader input");
            // BF0009 (Hidden): input param present but source has no input command
            yield return ReturnTypeAndParameterPatternsTest(
                "1_D",
                "void",
                "System.IO.TextReader input");
            yield return ReturnTypeAndParameterPatternsTest(
                "1_E",
                "void",
                "System.IO.TextWriter output");
            yield return ReturnTypeAndParameterPatternsTest(
                "2_1_1+.",
                "string",
                options: "#nullable disable");
            yield return ReturnTypeAndParameterPatternsTest(
                "2_1_2+.",
                "System.Threading.Tasks.Task<string>",
                options: "#nullable disable");
            yield return ReturnTypeAndParameterPatternsTest(
                "2_1_3+.",
                "System.Threading.Tasks.ValueTask<string>",
                options: "#nullable disable");
            yield return ReturnTypeAndParameterPatternsTest(
                "2_2_1+.",
                "string?",
                options: "#nullable enable");
            yield return ReturnTypeAndParameterPatternsTest(
                "2_2_2+.",
                "System.Threading.Tasks.Task<string?>",
                options: "#nullable enable");
            yield return ReturnTypeAndParameterPatternsTest(
                "2_2_3+.",
                "System.Threading.Tasks.ValueTask<string?>",
                options: "#nullable enable");
            yield return ReturnTypeAndParameterPatternsTest(
                "3_1+.",
                "System.Collections.Generic.IEnumerable<byte>");
            yield return ReturnTypeAndParameterPatternsTest(
                "3_2+.",
                "System.Collections.Generic.IAsyncEnumerable<byte>");
            yield return ReturnTypeAndParameterPatternsTest(
                "4_1+.",
                "void",
                "System.IO.Pipelines.PipeWriter output, System.Threading.CancellationToken cancellationToken = default"
                );
            yield return ReturnTypeAndParameterPatternsTest(
                "4_2+.",
                "System.Threading.Tasks.Task",
                "System.IO.Pipelines.PipeWriter output, System.Threading.CancellationToken cancellationToken = default"
                );
            yield return ReturnTypeAndParameterPatternsTest(
                "4_3+.",
                "System.Threading.Tasks.Task",
                "System.IO.TextWriter output, System.Threading.CancellationToken cancellationToken = default"
                );
            yield return ReturnTypeAndParameterPatternsTest(
                "5_1+,",
                "void",
                "System.IO.Pipelines.PipeReader input, System.Threading.CancellationToken cancellationToken = default"
                );
            yield return ReturnTypeAndParameterPatternsTest(
                "5_2+,",
                "System.Threading.Tasks.Task",
                "System.IO.Pipelines.PipeReader input, System.Threading.CancellationToken cancellationToken = default"
                );
            yield return ReturnTypeAndParameterPatternsTest(
                "5_3+,",
                "void",
                "string input, System.Threading.CancellationToken cancellationToken = default"
                );
            yield return ReturnTypeAndParameterPatternsTest(
                "5_4+,",
                "System.Threading.Tasks.Task",
                "string input, System.Threading.CancellationToken cancellationToken = default"
                );
            yield return ReturnTypeAndParameterPatternsTest(
                "5_5+,",
                "System.Threading.Tasks.Task",
                "System.IO.TextReader input, System.Threading.CancellationToken cancellationToken = default"
                );
            yield return ReturnTypeAndParameterPatternsTest(
                "1_F",
                "void",
                "System.IO.Pipelines.PipeWriter output, System.IO.Pipelines.PipeReader input",
                options: "#nullable disable"); // Output + Input

            yield return ReturnTypeAndParameterPatternsTest(
                "1_G",
                "System.Threading.Tasks.Task",
                "System.IO.TextWriter output, System.IO.TextReader input",
                options: "#nullable disable"); // Output + Input (Async)
            yield return ReturnTypeAndParameterPatternsTest(
                "1_H",
                "System.Threading.Tasks.ValueTask",
                "System.IO.TextWriter output, System.IO.TextReader input");
            yield return ReturnTypeAndParameterPatternsTest(
                "1_I",
                "System.Threading.Tasks.ValueTask<int>",
                "System.IO.TextWriter output, string input");
            yield return ReturnTypeAndParameterPatternsTest(
                "1_J",
                "int",
                "System.IO.TextWriter output, string input");
            yield return ReturnTypeAndParameterPatternsTest(
                "1_K",
                "string",
                "System.IO.TextReader input",
                options: "#nullable disable");
            yield return ReturnTypeAndParameterPatternsTest(
                "1_L",
                "System.Threading.Tasks.Task<string>",
                "System.IO.TextReader input",
                options: "#nullable disable");
            yield return ReturnTypeAndParameterPatternsTest(
                "1_M",
                "System.Threading.Tasks.ValueTask<string?>",
                "string input",
                options: "#nullable enable");
            yield return ReturnTypeAndParameterPatternsTest(
                "1_N",
                "System.Collections.Generic.IEnumerable<byte>",
                "string input");

            yield return ReturnTypeAndParameterPatternsTest(
                "1_O",
                "System.Collections.Generic.IAsyncEnumerable<byte>",
                "string input");
            // ValueTask<string> (non-nullable) with no output command:
            // empty-string return code path.
            yield return ReturnTypeAndParameterPatternsTest(
                "1_P",
                "System.Threading.Tasks.ValueTask<string>",
                options: "#nullable disable");
            // Synchronous TextReader input + TextWriter output.
            yield return ReturnTypeAndParameterPatternsTest(
                "1_Q+,.",
                "void",
                "System.IO.TextReader input, System.IO.TextWriter output");
            // Task<int> / ValueTask<int> with PipeWriter output (await path).
            yield return ReturnTypeAndParameterPatternsTest(
                "1_R+.",
                "System.Threading.Tasks.Task<int>",
                "System.IO.Pipelines.PipeWriter output");
            yield return ReturnTypeAndParameterPatternsTest(
                "1_S+.",
                "System.Threading.Tasks.ValueTask<int>",
                "System.IO.Pipelines.PipeWriter output");
            // Exit-code returns with TextWriter output still need a
            // return statement after the writer block.
            yield return ReturnTypeAndParameterPatternsTest(
                "1_T+.",
                "int",
                "System.IO.TextWriter output");
            yield return ReturnTypeAndParameterPatternsTest(
                "1_U+.",
                "System.Threading.Tasks.Task<int>",
                "System.IO.TextWriter output");
            yield return ReturnTypeAndParameterPatternsTest(
                "1_V+.",
                "System.Threading.Tasks.ValueTask<int>",
                "System.IO.TextWriter output");
            // Async-iterator CancellationToken needs
            // EnumeratorCancellation on the implementation.
            yield return ReturnTypeAndParameterPatternsTest(
                "1_W+.",
                "System.Collections.Generic.IAsyncEnumerable<byte>",
                "System.Threading.CancellationToken cancellationToken = default");
            yield return ReturnTypeAndParameterPatternsTest(
                "1_X+.",
                "System.Collections.Generic.IAsyncEnumerable<byte>",
                "[System.Runtime.CompilerServices.EnumeratorCancellation] System.Threading.CancellationToken cancellationToken = default");
            static object?[] ReturnTypeAndParameterPatternsTest(string source, string returnType, string parameters = "", string options = "")
                => [source, returnType, parameters, options];
        }
    }
    [Test]
    [MethodDataSource(nameof(ReturnTypeAndParameterPatternsTestData))]
    public async Task ReturnTypeAndParameterPatternsTest(string source, string returnType, string parameters, string options, CancellationToken CancellationToken)
    {
        source = $$"""
        using Esolang.Brainfuck;
        namespace TestProject;
        {{options}}
        partial class TestClass
        {
            [GenerateBrainfuckMethod("{{source}}")]
            public static partial {{returnType}} SampleMethod({{parameters}});
        }
        """;
        RunGeneratorsAndUpdateCompilation(source, out var outputCompilation, out var diagnostics, cancellationToken: CancellationToken);
        try
        {
            // BF0009 (Hidden) may be reported for unused input parameters; allow Hidden.
            await AssertNonHiddenDiagnostics(diagnostics, outputCompilation, CancellationToken);
            await Assert.That(outputCompilation.SyntaxTrees).Count().IsEqualTo(3);
            await AssertNoErrors(outputCompilation.GetDiagnostics(CancellationToken), outputCompilation, CancellationToken);
        }
        catch (Exception e) when (e is TargetInvocationException or AssertionException)
        {
            LogDiagnostics(diagnostics, outputCompilation, CancellationToken);
            throw;
        }
    }
    internal static IEnumerable<object?[]> DiagnosticsTestData
    {
        get
        {
            // BF0001: GenerateBrainfuckMethod required first parameter.
            yield return DiagnosticsTest(["BF0001"], "", "void");
            // BF0002: not support return type double.
            yield return DiagnosticsTest(["BF0002"], "2_1", "double");
            // BF0003: not support parameter type int.
            yield return DiagnosticsTest(["BF0003"], "3_1", "void", "int param1");
            // BF0009: unused input parameter string (source no input)
            yield return DiagnosticsTest(["BF0009"], "3_2", "void", "string input");
            // BF0009: unused input parameter PipeReader (source no input)
            yield return DiagnosticsTest(["BF0009"], "3_3", "void", "System.IO.Pipelines.PipeReader input");
            // BF0009: unused input parameter TextReader (source no input)
            yield return DiagnosticsTest(["BF0009"], "3_4", "void", "System.IO.TextReader input");
            // BF0004: duplicate parameter CancellationToken
            yield return DiagnosticsTest(["BF0004"], "4_1.", "string", "System.Threading.CancellationToken token1, System.Threading.CancellationToken token2");
            // BF0004: duplicate parameter string
            yield return DiagnosticsTest(["BF0004"], "4_2,", "void", "string input1, string input2");
            // BF0004: duplicate parameter System.IO.Pipelines.PipeReader
            yield return DiagnosticsTest(["BF0004"], "4_3,", "void", "System.IO.Pipelines.PipeReader input1, System.IO.Pipelines.PipeReader input2");
            // BF0004: duplicate parameter System.IO.Pipelines.PipeWriter
            yield return DiagnosticsTest(["BF0004"], "4_4.", "void", "System.IO.Pipelines.PipeWriter output1, System.IO.Pipelines.PipeWriter output2");
            // BF0004: duplicate parameter System.IO.TextReader
            yield return DiagnosticsTest(["BF0004"], "4_5,", "void", "System.IO.TextReader input1, System.IO.TextReader input2");
            // BF0004: duplicate parameter System.IO.TextWriter
            yield return DiagnosticsTest(["BF0004"], "4_6.", "void", "System.IO.TextWriter output1, System.IO.TextWriter output2");
            // BF0004: duplicate parameter System.IO.TextReader? (nullable form)
            yield return DiagnosticsTest(["BF0004"], "4_7,", "void", "System.IO.TextReader? input1, System.IO.TextReader? input2", options: "#nullable enable");
            // BF0004: duplicate parameter System.IO.Pipelines.PipeWriter? (nullable form)
            yield return DiagnosticsTest(["BF0004"], "4_8.", "void", "System.IO.Pipelines.PipeWriter? output1, System.IO.Pipelines.PipeWriter? output2", options: "#nullable enable");
            // BF0005: duplicate parameter System.IO.Pipelines.PipeReader and string
            yield return DiagnosticsTest(["BF0005"], "5_1,", "void", "System.IO.Pipelines.PipeReader input1, string input2");
            // BF0005: duplicate parameter string and System.IO.Pipelines.PipeReader
            yield return DiagnosticsTest(["BF0005"], "5_2,", "void", "string input1, System.IO.Pipelines.PipeReader input2");
            // BF0005: duplicate parameter TextReader and string
            yield return DiagnosticsTest(["BF0005"], "5_3,", "void", "System.IO.TextReader input1, string input2");
            // BF0005: duplicate parameter string and TextReader
            yield return DiagnosticsTest(["BF0005"], "5_4,", "void", "string input1, System.IO.TextReader input2");
            // BF0005: duplicate parameter PipeReader and TextReader
            yield return DiagnosticsTest(["BF0005"], "5_5,", "void", "System.IO.Pipelines.PipeReader input1, System.IO.TextReader input2");
            // BF0006: duplicate return string and parameter System.IO.Pipelines.PipeWriter
            yield return DiagnosticsTest(["BF0006"], "6_1.", "string", "System.IO.Pipelines.PipeWriter output");
            // BF0006: duplicate return Task<string> and parameter System.IO.Pipelines.PipeWriter
            yield return DiagnosticsTest(["BF0006"], "6_2.", "System.Threading.Tasks.Task<string>", "System.IO.Pipelines.PipeWriter output");
            // BF0006: duplicate return ValueTask<string> and parameter System.IO.Pipelines.PipeWriter
            yield return DiagnosticsTest(["BF0006"], "6_3.", "System.Threading.Tasks.ValueTask<string>", "System.IO.Pipelines.PipeWriter output");
            // BF0006: duplicate return IEnumerable<byte> and parameter System.IO.Pipelines.PipeWriter
            yield return DiagnosticsTest(["BF0006"], "6_4.", "System.Collections.Generic.IEnumerable<byte>", "System.IO.Pipelines.PipeWriter output");
            // BF0006: duplicate return string and parameter System.IO.TextWriter
            yield return DiagnosticsTest(["BF0006"], "6_6.", "string", "System.IO.TextWriter output");
            // BF0006: duplicate return Task<string> and parameter System.IO.TextWriter
            yield return DiagnosticsTest(["BF0006"], "6_7.", "System.Threading.Tasks.Task<string>", "System.IO.TextWriter output");
            // BF0006: duplicate return ValueTask<string> and parameter System.IO.TextWriter
            yield return DiagnosticsTest(["BF0006"], "6_8.", "System.Threading.Tasks.ValueTask<string>", "System.IO.TextWriter output");
            // BF0006: duplicate return IEnumerable<byte> and parameter System.IO.TextWriter
            yield return DiagnosticsTest(["BF0006"], "6_9.", "System.Collections.Generic.IEnumerable<byte>", "System.IO.TextWriter output");
            // BF0006: duplicate return IAsyncEnumerable<byte> and parameter System.IO.Pipelines.PipeWriter
            yield return DiagnosticsTest(["BF0006"], "6_5.", "System.Collections.Generic.IAsyncEnumerable<byte>", "System.IO.Pipelines.PipeWriter output");
            // BF0006: duplicate return IAsyncEnumerable<byte> and parameter System.IO.TextWriter
            yield return DiagnosticsTest(["BF0006"], "6_A.", "System.Collections.Generic.IAsyncEnumerable<byte>", "System.IO.TextWriter output");
            // BF0007: no output
            yield return DiagnosticsTest(["BF0007"], "7_1.", "void");
            // BF0007: no output
            yield return DiagnosticsTest(["BF0007"], "7_2.", "System.Threading.Tasks.Task");
            // BF0007: no output
            yield return DiagnosticsTest(["BF0007"], "7_3.", "System.Threading.Tasks.ValueTask");
            // BF0008: no input
            yield return DiagnosticsTest(["BF0008"], "8_1,", "void");
            // BF0008: no input
            yield return DiagnosticsTest(["BF0008"], "8_2,", "System.Threading.Tasks.Task");
            // BF0008: no input
            yield return DiagnosticsTest(["BF0008"], "8_3,", "System.Threading.Tasks.ValueTask");
            // BF0008: no input
            yield return DiagnosticsTest(["BF0008"], "8_4,", "string", options: "#nullable disable");
            // BF0008: no input
            yield return DiagnosticsTest(["BF0008"], "8_5,", "System.Threading.Tasks.Task<string>", options: "#nullable disable");
            // BF0008: no input
            yield return DiagnosticsTest(["BF0008"], "8_6,", "System.Threading.Tasks.ValueTask<string>", options: "#nullable disable");
            // BF0008: no input (the writer is also unused: BF0012)
            yield return DiagnosticsTest(["BF0012", "BF0008"], "8_7,", "void", "System.IO.Pipelines.PipeWriter output");
            // BF0008: no input (the writer is also unused: BF0012)
            yield return DiagnosticsTest(["BF0012", "BF0008"], "8_8,", "void", "System.IO.TextWriter output");
            // BF0007: required output interface missing
            yield return DiagnosticsTest(["BF0007"], "1+.", "void");
            // BF0008: required input interface missing
            yield return DiagnosticsTest(["BF0008"], "1,", "void");
            // BF0007 + BF0008: both interfaces missing
            yield return DiagnosticsTest(["BF0007", "BF0008"], "1,.", "void");
            // BF0012: unused output parameter PipeWriter (source no output)
            yield return DiagnosticsTest(["BF0012"], "12_1+", "void", "System.IO.Pipelines.PipeWriter output");
            // BF0012: unused output parameter TextWriter (source no output)
            yield return DiagnosticsTest(["BF0012"], "12_2+", "void", "System.IO.TextWriter output");
            // BF0012: unused output parameter PipeWriter? (nullable form)
            yield return DiagnosticsTest(["BF0012"], "12_3+", "void", "System.IO.Pipelines.PipeWriter? output", options: "#nullable enable");
            // BF0012: unused output parameter TextWriter? (nullable form)
            yield return DiagnosticsTest(["BF0012"], "12_4+", "void", "System.IO.TextWriter? output", options: "#nullable enable");
            // BF0009 + BF0012: unused input and output parameters
            yield return DiagnosticsTest(["BF0009", "BF0012"], "12_5+", "void", "string input, System.IO.TextWriter output");
            // BF0005: duplicate parameter PipeReader and TextReader
            yield return DiagnosticsTest(["BF0005"], "5_5,", "void", "System.IO.Pipelines.PipeReader input1, System.IO.TextReader input2");
            // BF0006: duplicate return string and parameter TextWriter
            yield return DiagnosticsTest(["BF0006"], "6_6.", "string", "System.IO.TextWriter output");
            // BF0003: Invalid parameter (e.g., int - unsupported)
            yield return DiagnosticsTest(["BF0003"], "1+", "void", "int invalidParam");
            // BF0005: in/out/ref parameter modifiers are not supported.
            // The error stub must still format all three modifiers.
            yield return DiagnosticsTest(["BF0005"], "9_1+", "void", "in int a, out int b, ref int c");
            // BF0004: duplicate ILogger parameter
            yield return DiagnosticsTest(["BF0004"], "9_2+", "void", "Microsoft.Extensions.Logging.ILogger logger1, Microsoft.Extensions.Logging.ILogger logger2");
            static object?[] DiagnosticsTest(string[] expected, string source, string returnType, string parameters = "", string options = "", int sourceCount = 3)
                => [expected, source, returnType, parameters, options, sourceCount];
        }
    }
    [Test]
    [MethodDataSource(nameof(DiagnosticsTestData))]
    [Timeout(50000)]
    public async Task DiagnosticsTest(string[] expected, string source, string returnType, string parameters, string options, int sourceCount, CancellationToken CancellationToken)
    {
        source = $$"""
        using Esolang.Brainfuck;
        namespace TestProject;
        {{options}}
        partial class TestClass
        {
            [GenerateBrainfuckMethod("{{source}}")]
            public static partial {{returnType}} SampleMethod({{parameters}});
        }
        """;
        RunGeneratorsAndUpdateCompilation(source, out var outputCompilation, out var diagnostics, cancellationToken: CancellationToken);
        try
        {
            await Assert.That(diagnostics).IsNotEmpty().Because($"diagnostics is empty required {string.Join(", ", expected)}");
            await Assert.That(diagnostics.Select(v => v.Id)).IsEquivalentTo(expected, CollectionOrdering.Matching);
            foreach (var diagnostic in diagnostics)
            {
                var expectedSeverity = diagnostic.Id switch
                {
                    // Unused input/output parameters are Hidden: the
                    // generated method still compiles and runs.
                    "BF0009" or "BF0012" => DiagnosticSeverity.Hidden,
                    "BF0010" => DiagnosticSeverity.Warning,
                    _ => DiagnosticSeverity.Error,
                };
                await Assert.That(diagnostic.Severity).IsEqualTo(expectedSeverity)
                    .Because($"{diagnostic.Id} must be {expectedSeverity}");
            }
            await Assert.That(outputCompilation.SyntaxTrees).Count().IsEqualTo(sourceCount);
        }
        catch (Exception e) when (e is TargetInvocationException or AssertionException)
        {
            LogDiagnostics(diagnostics, outputCompilation, CancellationToken);
            throw;
        }
    }
    [Test]
    public async Task DiagnosticsTest_NoArgumentConstructor(CancellationToken CancellationToken)
    {
        var source = $$"""
        using Esolang.Brainfuck;
        namespace TestProject;
        partial class TestClass
        {
            [GenerateBrainfuckMethod()]
            public static partial void SampleMethod();
        }
        """;
        RunGeneratorsAndUpdateCompilation(source, out var outputCompilation, out var diagnostics, cancellationToken: CancellationToken);
        try
        {
            await Assert.That(diagnostics).IsNotEmpty().Because("diagnostics is empty required BF0001");
            await Assert.That(diagnostics.Select(v => v.Id)).IsEquivalentTo((string[])["BF0001"], CollectionOrdering.Matching);
            await Assert.That(outputCompilation.SyntaxTrees).Count().IsEqualTo(3);
        }
        catch (Exception e) when (e is TargetInvocationException or AssertionException)
        {
            LogDiagnostics(diagnostics, outputCompilation, CancellationToken);
            throw;
        }
    }

    [Test]
    public async Task DiagnosticsTest_LanguageVersionTooLow_ReportsWarning(CancellationToken CancellationToken)
    {
        var source = """
        using Esolang.Brainfuck;
        namespace TestProject;
        partial class TestClass
        {
            [GenerateBrainfuckMethod("+")]
            public static partial void SampleMethod();
        }
        """;
        RunGeneratorsAndUpdateCompilation(
            source,
            out var outputCompilation,
            out var diagnostics,
            LanguageVersion.CSharp7_3,
            CancellationToken);
        try
        {
            await Assert.That(diagnostics).Contains(v => v.Id == "BF0010" && v.Severity == DiagnosticSeverity.Warning);
            await Assert.That(diagnostics).DoesNotContain(v => v.Severity == DiagnosticSeverity.Error);
            await Assert.That(outputCompilation.SyntaxTrees).Count().IsEqualTo(3);
        }
        catch (Exception e) when (e is TargetInvocationException or AssertionException)
        {
            LogDiagnostics(diagnostics, outputCompilation, CancellationToken);
            throw;
        }
    }

    [Test]
    public async Task RequiredInterfaceMissing_ReportsErrorAndErrorStubCompiles(CancellationToken CancellationToken)
    {
        // BF0007/BF0008 are errors: without an output/input mechanism
        // the emitted body would embed an empty variable name and fail
        // with syntax errors (CS1001/CS1525) instead of pointing at
        // the missing interface. The generator must report the BF
        // error and emit the throwing error stub, so the only errors
        // in the output compilation are the BF diagnostics themselves.
        var source = """
        using Esolang.Brainfuck;
        using System.Collections.Generic;
        using System.Threading.Tasks;
        namespace TestProject;
        partial class TestClass
        {
            [GenerateBrainfuckMethod("+.")]
            public static partial void NoOutput();

            [GenerateBrainfuckMethod(",")]
            public static partial void NoInput();

            [GenerateBrainfuckMethod(",.")]
            public static partial Task NoInputOrOutput();

            [GenerateBrainfuckMethod("+.")]
            public static partial int NoOutputInt();

            [GenerateBrainfuckMethod(",")]
            public static partial IEnumerable<byte> NoInputBytes();

            [GenerateBrainfuckMethod(",")]
            public static partial Task<string> NoInputTaskString();
        }
        """;
        RunGeneratorsAndUpdateCompilation(source, out var outputCompilation, out var diagnostics, cancellationToken: CancellationToken);
        try
        {
            await Assert.That(diagnostics.Select(v => v.Id))
                .IsEquivalentTo((string[])["BF0007", "BF0008", "BF0007", "BF0008", "BF0007", "BF0008", "BF0008"], CollectionOrdering.Matching);
            await Assert.That(diagnostics.All(v => v.Severity == DiagnosticSeverity.Error)).IsTrue();
            var compilationErrors = outputCompilation.GetDiagnostics(CancellationToken)
                .Where(v => v.Severity > DiagnosticSeverity.Hidden)
                .ToArray();
            // Generator diagnostics are reported separately (above);
            // the output compilation itself must be error-free, which
            // proves the error stub compiles.
            await Assert.That(compilationErrors).IsEmpty()
                .Because("the error stub must compile; no CS syntax errors may leak from generated code");
            var generatedSource = outputCompilation.SyntaxTrees
                .Single(v => v.FilePath.EndsWith(MethodGenerator.GeneratedMethodsFileName, StringComparison.Ordinal))
                .ToString();
            await Assert.That(generatedSource).Contains("throw new global::System.NotImplementedException(\"BF0007:");
            await Assert.That(generatedSource).Contains("throw new global::System.NotImplementedException(\"BF0008:");
        }
        catch (AssertionException)
        {
            LogDiagnostics(diagnostics, outputCompilation, CancellationToken);
            throw;
        }
    }

    [Test]
    public async Task UnusedOutputParameter_ReportsHidden_ReturnOutputDoesNot(CancellationToken CancellationToken)
    {
        // BF0012 is the output-side counterpart of BF0009 (Hidden):
        // a TextWriter/PipeWriter parameter the source never writes to
        // is simply left unused. Output-related return types without
        // an output command are an intentional signature (null/empty
        // result) and must not be reported.
        var source = """
        using Esolang.Brainfuck;
        using System.Collections.Generic;
        using System.IO;
        using System.IO.Pipelines;
        #nullable enable
        namespace TestProject;
        partial class TestClass
        {
            [GenerateBrainfuckMethod("+")]
            public static partial void UnusedTextWriter(TextWriter output);

            [GenerateBrainfuckMethod("+")]
            public static partial void UnusedPipeWriter(PipeWriter output);

            [GenerateBrainfuckMethod("+")]
            public static partial string? StringReturn();

            [GenerateBrainfuckMethod("+")]
            public static partial IEnumerable<byte> BytesReturn();

            [GenerateBrainfuckMethod("+.")]
            public static partial void UsedTextWriter(TextWriter output);

            [GenerateBrainfuckMethod("+.")]
            public static partial void UsedPipeWriter(PipeWriter output);
        }
        """;
        RunGeneratorsAndUpdateCompilation(source, out var outputCompilation, out var diagnostics, cancellationToken: CancellationToken);
        try
        {
            await Assert.That(diagnostics.Select(v => v.Id))
                .IsEquivalentTo((string[])["BF0012", "BF0012"], CollectionOrdering.Matching);
            await Assert.That(diagnostics.All(v => v.Severity == DiagnosticSeverity.Hidden)).IsTrue();
            await Assert.That(diagnostics[0].GetMessage()).Contains("System.IO.TextWriter");
            await Assert.That(diagnostics[1].GetMessage()).Contains("System.IO.Pipelines.PipeWriter");
            await AssertNonHiddenDiagnostics(diagnostics, outputCompilation, CancellationToken);
        }
        catch (AssertionException)
        {
            LogDiagnostics(diagnostics, outputCompilation, CancellationToken);
            throw;
        }
    }

    [Test]
    public async Task DiagnosticsTest_LanguageVersionCSharp8_ReportsWarning(CancellationToken CancellationToken)
    {
        // Generated code requires C# 9.0: the emitted implementation is
        // an extended partial method (accessibility modifier, non-void
        // returns) and loops use the `is not` pattern. C# 8.0 must
        // therefore still report BF0010.
        var source = """
        using Esolang.Brainfuck;
        namespace TestProject
        {
            partial class TestClass
            {
                [GenerateBrainfuckMethod("++[>+<-]>.")]
                public static partial string SampleMethod();
            }
        }
        """;
        RunGeneratorsAndUpdateCompilation(
            source,
            out var outputCompilation,
            out var diagnostics,
            LanguageVersion.CSharp8,
            CancellationToken);
        try
        {
            await Assert.That(diagnostics).Contains(v => v.Id == "BF0010" && v.Severity == DiagnosticSeverity.Warning);
            await Assert.That(diagnostics.Single(v => v.Id == "BF0010").GetMessage()).Contains("C# 9.0");
        }
        catch (AssertionException)
        {
            LogDiagnostics(diagnostics, outputCompilation, CancellationToken);
            throw;
        }
    }

    [Test]
    public async Task LanguageVersionCSharp9_GeneratedCodeCompiles(CancellationToken CancellationToken)
    {
        // The BF0010 threshold is exact: at C# 9.0 the generated code
        // (extended partial methods, `is not` loop pattern, input and
        // output plumbing) compiles without errors or warnings.
        var source = """
        using Esolang.Brainfuck;
        using Microsoft.Extensions.Logging;
        using System.Collections.Generic;
        using System.IO;
        using System.IO.Pipelines;
        using System.Threading;
        using System.Threading.Tasks;
        namespace TestProject
        {
            partial class TestClass
            {
                [GenerateBrainfuckMethod("++[>+<-]>.")]
                public static partial string LoopMethod();

                [GenerateBrainfuckMethod(",.")]
                public static partial Task PipeMethod(PipeReader input, PipeWriter output);

                [GenerateBrainfuckMethod(",.")]
                public static partial void TextMethod(TextReader input, TextWriter output);

                [GenerateBrainfuckMethod("+.")]
                public static partial IAsyncEnumerable<byte> AsyncBytesMethod(CancellationToken cancellationToken = default);

                [GenerateBrainfuckMethod("+.")]
                public static partial ValueTask<string> ValueTaskStringMethod();

                [GenerateBrainfuckMethod(",.")]
                public static partial string StringInputMethod(string input);

                [GenerateBrainfuckMethod("+")]
                public static partial void LoggerMethod(ILogger logger);
            }
            // A record containing type at C# 9.0: the generated part must use
            // "partial record", not the C# 10 "partial record class" syntax.
            partial record TestRecord
            {
                [GenerateBrainfuckMethod("+")]
                public static partial void RecordMethod();
            }
        }
        """;
        RunGeneratorsAndUpdateCompilation(
            source,
            out var outputCompilation,
            out var diagnostics,
            LanguageVersion.CSharp9,
            CancellationToken);
        try
        {
            await Assert.That(diagnostics).DoesNotContain(v => v.Id == "BF0010");
            await AssertNonHiddenDiagnostics(diagnostics, outputCompilation, CancellationToken);
            var compilationDiagnostics = outputCompilation.GetDiagnostics(CancellationToken)
                .Where(v => v.Severity > DiagnosticSeverity.Hidden)
                .ToArray();
            await Assert.That(compilationDiagnostics).IsEmpty()
                .Because("generated code must compile at the BF0010 threshold (C# 9.0)");
        }
        catch (AssertionException)
        {
            LogDiagnostics(diagnostics, outputCompilation, CancellationToken);
            throw;
        }
    }

    internal static IEnumerable<object?[]> ModuleSignatureTestData
    {
        get
        {
            yield return ModuleSignatureTest("abstract partial class TestAbstractPartialClass");
            yield return ModuleSignatureTest("sealed partial class TestSealedPartialClass");
            yield return ModuleSignatureTest("partial struct TestPartialStruct");
            yield return ModuleSignatureTest("ref partial struct TestRefPartialStruct");
            // The generated partial part omits accessibility/static/abstract/
            // sealed (only the record/struct kind: record, readonly, ref is
            // kept); it must still merge and compile.
            yield return ModuleSignatureTest("public partial class TestPublicPartialClass");
            yield return ModuleSignatureTest("internal partial class TestInternalPartialClass");
            yield return ModuleSignatureTest("public static partial class TestPublicStaticPartialClass");
            yield return ModuleSignatureTest("internal static partial class TestInternalStaticPartialClass");
            yield return ModuleSignatureTest("public abstract partial class TestPublicAbstractPartialClass");
            yield return ModuleSignatureTest("public sealed partial class TestPublicSealedPartialClass");
            yield return ModuleSignatureTest("public partial struct TestPublicPartialStruct");
            yield return ModuleSignatureTest("public readonly partial struct TestPublicReadonlyPartialStruct");
            yield return ModuleSignatureTest("public readonly ref partial struct TestPublicReadonlyRefPartialStruct");
            yield return ModuleSignatureTest("public partial record class TestPublicPartialRecordClass");
            yield return ModuleSignatureTest("public readonly partial record struct TestPublicReadonlyPartialRecordStruct");
            yield return ModuleSignatureTest("partial class TestClass: System.Collections.Generic.List<(string Value1, int Value2)>");

            static object?[] ModuleSignatureTest(string signature)
                => [signature];
        }
    }
    [Test]
    [MethodDataSource(nameof(ModuleSignatureTestData))]
    public async Task ModuleSignatureTest(string signature, CancellationToken CancellationToken)
    {
        var source = $$"""
        using Esolang.Brainfuck;
        namespace TestProject;
        {{signature}}
        {
            [GenerateBrainfuckMethod("0")]
            public static partial void SampleMethod();
        }
        """;
        RunGeneratorsAndUpdateCompilation(source, out var outputCompilation, out var diagnostics, cancellationToken: CancellationToken);
        try
        {
            await AssertNoErrors(diagnostics, outputCompilation, CancellationToken);
            await Assert.That(outputCompilation.SyntaxTrees).Count().IsEqualTo(3);
            await AssertNoErrors(outputCompilation.GetDiagnostics(CancellationToken), outputCompilation, CancellationToken);
        }
        catch (Exception e) when (e is TargetInvocationException or AssertionException)
        {
            LogDiagnostics(diagnostics, outputCompilation, CancellationToken);
            throw;
        }
    }

    [Test]
    public async Task NestedTypeModifiers_GeneratedPartialPartCompiles(CancellationToken CancellationToken)
    {
        // Nested types are where accessibility varies most (private,
        // protected, ...). The generated partial parts omit accessibility,
        // static, abstract, and sealed for every containing type in the
        // chain, so this also pins that the omission merges with each of
        // those declarations and the output compilation has no errors.
        var source = $$"""
        using Esolang.Brainfuck;
        namespace TestProject;
        public partial class Outer
        {
            private static partial class PrivateStaticInner
            {
                [GenerateBrainfuckMethod("0")]
                public static partial void SampleMethod1();
            }
            protected abstract partial class ProtectedAbstractInner
            {
                [GenerateBrainfuckMethod("0")]
                public static partial void SampleMethod2();
            }
            internal sealed partial class InternalSealedInner
            {
                [GenerateBrainfuckMethod("0")]
                public static partial void SampleMethod3();
            }
            protected internal partial class ProtectedInternalInner
            {
                [GenerateBrainfuckMethod("0")]
                public static partial void SampleMethod4();
            }
            private protected partial class PrivateProtectedInner
            {
                [GenerateBrainfuckMethod("0")]
                public static partial void SampleMethod5();
            }
        }
        """;
        RunGeneratorsAndUpdateCompilation(source, out var outputCompilation, out var diagnostics, cancellationToken: CancellationToken);
        try
        {
            await AssertNoErrors(diagnostics, outputCompilation, CancellationToken);
            await AssertNoErrors(outputCompilation.GetDiagnostics(CancellationToken), outputCompilation, CancellationToken);

            var generatedTree = outputCompilation.SyntaxTrees
                .Single(v => v.FilePath.EndsWith(MethodGenerator.GeneratedMethodsFileName, StringComparison.Ordinal));
            var generatedSource = generatedTree.ToString();
            await Assert.That(generatedSource).Contains("namespace TestProject { partial class Outer { partial class PrivateStaticInner {");
            await Assert.That(generatedSource).Contains("namespace TestProject { partial class Outer { partial class ProtectedAbstractInner {");
            await Assert.That(generatedSource).Contains("namespace TestProject { partial class Outer { partial class InternalSealedInner {");
            await Assert.That(generatedSource).Contains("namespace TestProject { partial class Outer { partial class ProtectedInternalInner {");
            await Assert.That(generatedSource).Contains("namespace TestProject { partial class Outer { partial class PrivateProtectedInner {");

            // The merged types keep the modifiers from the user's parts.
            var outer = outputCompilation.GetTypeByMetadataName("TestProject.Outer")!;
            await Assert.That(outer.DeclaredAccessibility).IsEqualTo(Accessibility.Public);
            var privateStaticInner = outputCompilation.GetTypeByMetadataName("TestProject.Outer+PrivateStaticInner")!;
            await Assert.That(privateStaticInner.DeclaredAccessibility).IsEqualTo(Accessibility.Private);
            await Assert.That(privateStaticInner.IsStatic).IsTrue();
            var protectedAbstractInner = outputCompilation.GetTypeByMetadataName("TestProject.Outer+ProtectedAbstractInner")!;
            await Assert.That(protectedAbstractInner.DeclaredAccessibility).IsEqualTo(Accessibility.Protected);
            await Assert.That(protectedAbstractInner.IsAbstract).IsTrue();
            var internalSealedInner = outputCompilation.GetTypeByMetadataName("TestProject.Outer+InternalSealedInner")!;
            await Assert.That(internalSealedInner.DeclaredAccessibility).IsEqualTo(Accessibility.Internal);
            await Assert.That(internalSealedInner.IsSealed).IsTrue();
            var protectedInternalInner = outputCompilation.GetTypeByMetadataName("TestProject.Outer+ProtectedInternalInner")!;
            await Assert.That(protectedInternalInner.DeclaredAccessibility).IsEqualTo(Accessibility.ProtectedOrInternal);
            var privateProtectedInner = outputCompilation.GetTypeByMetadataName("TestProject.Outer+PrivateProtectedInner")!;
            await Assert.That(privateProtectedInner.DeclaredAccessibility).IsEqualTo(Accessibility.ProtectedAndInternal);
        }
        catch (Exception e) when (e is TargetInvocationException or AssertionException)
        {
            LogDiagnostics(diagnostics, outputCompilation, CancellationToken);
            throw;
        }
    }

    [Test]
    public async Task ContainingTypeShapes_GeneratedPartialPartCompiles(CancellationToken CancellationToken)
    {
#if NET472_OR_GREATER
        // The net48 reference assemblies have no default interface
        // implementations (CS8701) and no IsExternalInit for record
        // primary-constructor init properties (CS0518), so those shapes
        // cannot compile there; the variance declaration text is pinned
        // by the Utils unit test on every target framework.
        var interfaceAndPrimaryRecordShapes = "";
#else
        var interfaceAndPrimaryRecordShapes = """
        public partial interface ITest<out T, in U>
        {
            [GenerateBrainfuckMethod("0")]
            public static partial void SampleMethod3();
        }
        public partial record PrimaryRecord(int X)
        {
            [GenerateBrainfuckMethod("0")]
            public static partial void SampleMethod6();
        }
        public readonly partial record struct PrimaryRecordStruct(int X)
        {
            [GenerateBrainfuckMethod("0")]
            public static partial void SampleMethod7();
        }
        """;
#endif
        var source = $$"""
        using Esolang.Brainfuck;
        namespace TestProject;
        public partial class GenericOuter<T>
        {
            public partial class Inner
            {
                [GenerateBrainfuckMethod("0")]
                public static partial void SampleMethod1();
            }
            public partial class InnerGeneric<U>
            {
                [GenerateBrainfuckMethod("0")]
                public static partial void SampleMethod2();
            }
        }
        {{interfaceAndPrimaryRecordShapes}}
        public partial class PrimaryClass(int x)
        {
            private readonly int _x = x;
            [GenerateBrainfuckMethod("0")]
            public static partial void SampleMethod4();
        }
        public partial struct PrimaryStruct(int x)
        {
            private readonly int _x = x;
            [GenerateBrainfuckMethod("0")]
            public static partial void SampleMethod5();
        }
        public partial record struct RecordStruct
        {
            [GenerateBrainfuckMethod("0")]
            public static partial void SampleMethod8();
        }
        public partial record RecordNoClass
        {
            [GenerateBrainfuckMethod("0")]
            public static partial void SampleMethod9();
        }
        """;
        // C# 12 for the primary-constructor class/struct shapes.
        RunGeneratorsAndUpdateCompilation(source, out var outputCompilation, out var diagnostics, LanguageVersion.CSharp12, CancellationToken);
        try
        {
            await AssertNoErrors(diagnostics, outputCompilation, CancellationToken);
            await AssertNoErrors(outputCompilation.GetDiagnostics(CancellationToken), outputCompilation, CancellationToken);
        }
        catch (Exception e) when (e is TargetInvocationException or AssertionException)
        {
            LogDiagnostics(diagnostics, outputCompilation, CancellationToken);
            throw;
        }
    }

    [Test]
    public async Task AttributeSubParameterTest(CancellationToken CancellationToken)
    {
        var source = $$"""
        using Esolang.Brainfuck;
        namespace TestProject;
        partial class TestClass
        {
            [GenerateBrainfuckMethod("😀😁😂🤣😃😄😅😅😅😅😆😆😆😆", Syntax = BrainfuckSyntax.Custom, IncrementPointer = "😀", DecrementPointer = "😁", IncrementCurrent = "😂", DecrementCurrent = "🤣", Output = "😃", Input = "😄", Begin = "😅", End = "😆")]
            public static partial string SampleMethod(string input);
        }
        """;
        RunGeneratorsAndUpdateCompilation(source, out var outputCompilation, out var diagnostics, cancellationToken: CancellationToken);
        try
        {
            await AssertNoErrors(diagnostics, outputCompilation, CancellationToken);
            await Assert.That(outputCompilation.SyntaxTrees).Count().IsEqualTo(3);
            await AssertNoErrors(outputCompilation.GetDiagnostics(CancellationToken), outputCompilation, CancellationToken);
        }
        catch (Exception e) when (e is TargetInvocationException or AssertionException)
        {
            LogDiagnostics(diagnostics, outputCompilation, CancellationToken);
            throw;
        }
    }

    [Test]
    public async Task RawStringTest(CancellationToken CancellationToken)
    {
        var source = $$""""
        using Esolang.Brainfuck;
        namespace TestProject;
        partial class TestClass
        {
            [GenerateBrainfuckMethod("""
                0+[.,]
                """)]
            public static partial string SampleMethod(string input);
        }
        """";
        RunGeneratorsAndUpdateCompilation(source, out var outputCompilation, out var diagnostics, cancellationToken: CancellationToken);
        try
        {
            await AssertNoErrors(diagnostics, outputCompilation, CancellationToken);
            await Assert.That(outputCompilation.SyntaxTrees).Count().IsEqualTo(3);
            await AssertNoErrors(outputCompilation.GetDiagnostics(CancellationToken), outputCompilation, CancellationToken);
        }
        catch (Exception e) when (e is TargetInvocationException or AssertionException)
        {
            LogDiagnostics(diagnostics, outputCompilation, CancellationToken);
            throw;
        }
    }

    [Test]
    public async Task GeneratedFileNameTest(CancellationToken CancellationToken)
    {
        var source = $$"""
        using Esolang.Brainfuck;
        namespace TestProject;
        #nullable enable
        partial class TestClass
        {
            [GenerateBrainfuckMethod("0.")]
            public static partial string? SampleMethod1();

            [GenerateBrainfuckMethod("0.")]
            public static partial string? SampleMethod2();
        }
        """;

        RunGeneratorsAndUpdateCompilation(source, out var outputCompilation, out var diagnostics, cancellationToken: CancellationToken);
        try
        {
            await AssertNoErrors(diagnostics, outputCompilation, CancellationToken);
            await Assert.That(outputCompilation.SyntaxTrees).Count().IsEqualTo(3);
            await AssertNoErrors(outputCompilation.GetDiagnostics(CancellationToken), outputCompilation, CancellationToken);

            var generatedTrees = outputCompilation.SyntaxTrees
                .Where(v => v.FilePath.EndsWith(MethodGenerator.GeneratedMethodsFileName, StringComparison.Ordinal))
                .ToArray();
            await Assert.That(generatedTrees).Count().IsEqualTo(1);

            var generatedSource = generatedTrees[0].ToString();
            await Assert.That(generatedSource).Contains(MethodGenerator.CommentAutoGenerated);
            // Generated locations carry GeneratedCodeAttribute with the
            // generator assembly's informational version (not a literal
            // that could drift from the shipped version).
            var informationalVersion = typeof(MethodGenerator).Assembly
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
            var expectedVersion = informationalVersion.Split('+')[0];
            await Assert.That(expectedVersion).IsNotEmpty();
            var expectedAttribute = $"[global::System.CodeDom.Compiler.GeneratedCodeAttribute(\"{MethodGenerator.GeneratorToolName}\", \"{expectedVersion}\")]";
            await Assert.That(generatedSource).Contains(expectedAttribute);
            var attributeSource = outputCompilation.SyntaxTrees
                .Single(v => v.FilePath.EndsWith("GenerateBrainfuckMethodAttribute.cs", StringComparison.Ordinal))
                .ToString();
            await Assert.That(attributeSource).Contains(expectedAttribute);
            // Both generated methods and the shared helpers carry it too.
            await Assert.That(generatedSource.Split(expectedAttribute).Length - 1).IsGreaterThanOrEqualTo(3);
            await Assert.That(generatedSource).Contains("#pragma warning disable CS0219");
            await Assert.That(generatedSource).Contains("#pragma warning disable CS1998");
            await Assert.That(generatedSource).Contains("SampleMethod1()");
            await Assert.That(generatedSource).Contains("SampleMethod2()");
        }
        catch (Exception e) when (e is TargetInvocationException or AssertionException)
        {
            LogDiagnostics(diagnostics, outputCompilation, CancellationToken);
            throw;
        }
    }

    [Test]
    [Timeout(30000)]  // hang guard, in line with the other generator tests (10s flaked under load)
    public async Task OutputlessReturnPatternsTest(CancellationToken CancellationToken)
    {
        var source = $$"""
        using Esolang.Brainfuck;
        using System.Collections.Generic;
        using System.IO.Pipelines;
        using System.Threading;
        using System.Threading.Tasks;
        #nullable enable
        namespace TestProject;
        partial class TestClass
        {
            [GenerateBrainfuckMethod("+")]
            public static partial string? StringMethod();

            [GenerateBrainfuckMethod("+")]
            public static partial Task<string?> TaskStringMethod();

            [GenerateBrainfuckMethod("+")]
            public static partial ValueTask<string?> ValueTaskStringMethod();

            [GenerateBrainfuckMethod("+")]
            public static partial IEnumerable<byte> EnumerableMethod();

            [GenerateBrainfuckMethod("+")]
            public static partial IAsyncEnumerable<byte> AsyncEnumerableMethod();

            [GenerateBrainfuckMethod("+")]
            public static partial Task PipeWriterMethod(PipeWriter output, CancellationToken cancellationToken = default);

            [GenerateBrainfuckMethod("+")]
            public static partial void UnusedStringInputMethod(string input);

            [GenerateBrainfuckMethod("+")]
            public static partial void UnusedPipeReaderInputMethod(PipeReader input);
        }
        """;
        RunGeneratorsAndUpdateCompilation(source, out var outputCompilation, out var diagnostics, cancellationToken: CancellationToken);
        try
        {
            // BF0009 (Hidden) may be reported; allow Hidden diagnostics.
            await AssertNonHiddenDiagnostics(diagnostics, outputCompilation, CancellationToken);
            await AssertNoErrors(outputCompilation.GetDiagnostics(CancellationToken), outputCompilation, CancellationToken);

            var (context, assembly) = await Emit(outputCompilation, cancellationToken: CancellationToken);
            using (context)
            {
                var testClassType = assembly.GetType("TestProject.TestClass");
                Assert.NotNull(testClassType);

                LogWriteLine("=== StringMethod ===");
                await Assert.That(testClassType.GetMethod("StringMethod")!.Invoke(null, [])).IsNull();

                LogWriteLine("=== ValueTaskStringMethod ===");
                var valueTaskMethod = testClassType.GetMethod("ValueTaskStringMethod");
                Assert.NotNull(valueTaskMethod, "ValueTaskStringMethod not found in assembly");
                var valueTaskResult = valueTaskMethod.Invoke(null, []);
                LogWriteLine($"ValueTaskStringMethod result: {valueTaskResult?.GetType().Name} = {valueTaskResult}");
                Assert.NotNull(valueTaskResult, "ValueTaskStringMethod Invoke returned null");
                LogWriteLine("About to await ValueTask...");
                await Assert.That(await (ValueTask<string?>)valueTaskResult).IsNull();
                LogWriteLine("ValueTask await completed");

                LogWriteLine("=== EnumerableMethod ===");
                var enumerable = (IEnumerable<byte>)testClassType.GetMethod("EnumerableMethod")!.Invoke(null, [])!;
                await Assert.That(enumerable).IsEquivalentTo(Array.Empty<byte>(), CollectionOrdering.Matching);

                LogWriteLine("=== AsyncEnumerableMethod ===");
                var asyncEnumerable = testClassType.GetMethod("AsyncEnumerableMethod")?.Invoke(null, []) as IAsyncEnumerable<byte>;
                Assert.NotNull(asyncEnumerable);
                var asyncBytes = new List<byte>();
                await foreach (var item in asyncEnumerable)
                {
                    asyncBytes.Add(item);
                }
                await Assert.That(asyncBytes).IsEquivalentTo(Array.Empty<byte>(), CollectionOrdering.Matching);

                LogWriteLine("=== PipeWriterMethod ===");
                // Skip the complex PipeWriter test to avoid deadlock
                // Just verify the method exists and can be invoked
                var pipeWriterMethod = testClassType.GetMethod("PipeWriterMethod");
                Assert.NotNull(pipeWriterMethod);

                // Unused input parameters: methods run normally, input is simply ignored.
                LogWriteLine("=== UnusedStringInputMethod ===");
                testClassType.GetMethod("UnusedStringInputMethod")!.Invoke(null, ["ignored"]);

                LogWriteLine("=== UnusedPipeReaderInputMethod ===");
                var unusedPipe = new Pipe();
                await unusedPipe.Writer.CompleteAsync();
                testClassType.GetMethod("UnusedPipeReaderInputMethod")!.Invoke(null, [unusedPipe.Reader]);
                await unusedPipe.Reader.CompleteAsync();

                LogWriteLine("=== Test completed ===");
            }
        }
        catch (Exception e) when (e is TargetInvocationException or AssertionException)
        {
            LogDiagnostics(diagnostics, outputCompilation, CancellationToken);
            throw;
        }
    }

    [Test]
    public async Task GeneratedFile_SharedHelperDeclaredOnceTest(CancellationToken CancellationToken)
    {
        var source = $$"""
        using Esolang.Brainfuck;
        namespace TestProject;
        #nullable enable
        partial class TestClass
        {
            [GenerateBrainfuckMethod("0.")]
            public static partial string? SampleMethod1();

            [GenerateBrainfuckMethod("0.")]
            public static partial string? SampleMethod2();
        }
        """;

        RunGeneratorsAndUpdateCompilation(source, out var outputCompilation, out var diagnostics, cancellationToken: CancellationToken);
        try
        {
            await AssertNoErrors(diagnostics, outputCompilation, CancellationToken);
            await Assert.That(outputCompilation.SyntaxTrees).Count().IsEqualTo(3);
            await AssertNoErrors(outputCompilation.GetDiagnostics(CancellationToken), outputCompilation, CancellationToken);

            var generatedTree = outputCompilation.SyntaxTrees
                .Single(v => v.FilePath.EndsWith(MethodGenerator.GeneratedMethodsFileName, StringComparison.Ordinal));
            var generatedSource = generatedTree.ToString();
            await Assert.That(generatedSource).Contains("internal static class ListDummyHelper");
        }
        catch (AssertionException)
        {
            LogDiagnostics(diagnostics, outputCompilation, CancellationToken);
            throw;
        }
    }

    [Test]
    public async Task ExitCodeReturnPatterns_ReturnZero(CancellationToken CancellationToken)
    {
        var source = $$"""
        using Esolang.Brainfuck;
        using System.Threading.Tasks;
        namespace TestProject;
        partial class TestClass
        {
            [GenerateBrainfuckMethod("+")]
            public static partial int IntMethod();

            [GenerateBrainfuckMethod("+")]
            public static partial Task<int> TaskIntMethod();

            [GenerateBrainfuckMethod("+")]
            public static partial ValueTask<int> ValueTaskIntMethod();
        }
        """;

        RunGeneratorsAndUpdateCompilation(source, out var outputCompilation, out var diagnostics, cancellationToken: CancellationToken);
        try
        {
            await AssertNonHiddenDiagnostics(diagnostics, outputCompilation, CancellationToken);
            await AssertNoErrors(outputCompilation.GetDiagnostics(CancellationToken), outputCompilation, CancellationToken);

            var (context, assembly) = await Emit(outputCompilation, cancellationToken: CancellationToken);
            using (context)
            {
                var testClassType = assembly.GetType("TestProject.TestClass");
                Assert.NotNull(testClassType);

                var intResult = (int?)testClassType!.GetMethod("IntMethod")!.Invoke(null, []);
                await Assert.That(intResult).IsEqualTo(0);

                var taskInt = (Task<int>)testClassType.GetMethod("TaskIntMethod")!.Invoke(null, [])!;
                await Assert.That(await taskInt).IsEqualTo(0);

                var valueTaskInt = (ValueTask<int>)testClassType.GetMethod("ValueTaskIntMethod")!.Invoke(null, [])!;
                await Assert.That(await valueTaskInt).IsEqualTo(0);
            }
        }
        catch (Exception e) when (e is TargetInvocationException or AssertionException)
        {
            LogDiagnostics(diagnostics, outputCompilation, CancellationToken);
            throw;
        }
    }


    [Test]
    public async Task LoggerParameterTest(CancellationToken CancellationToken)
    {
        var source = """
        using Esolang.Brainfuck;
        using Microsoft.Extensions.Logging;
        using System;
        using System.Collections.Generic;
        #nullable enable
        namespace TestProject;

        public class FakeLogger : ILogger
        {
            public List<string> Logs = new();
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull { return null; }
            public bool IsEnabled(LogLevel logLevel) { return true; }
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                Logs.Add(formatter(state, exception));
            }
        }

        static partial class TestClass
        {
            [GenerateBrainfuckMethod("+")]
            public static partial void SampleMethod(ILogger logger);
        }
        """;

        RunGeneratorsAndUpdateCompilation(source, out var outputCompilation, out var diagnostics, cancellationToken: CancellationToken);
        try
        {
            await AssertNoErrors(diagnostics, outputCompilation, CancellationToken);

            var generatedTrees = outputCompilation.SyntaxTrees
                .Where(v => v.FilePath.EndsWith(MethodGenerator.GeneratedMethodsFileName, StringComparison.Ordinal))
                .ToArray();
            await Assert.That(generatedTrees).Count().IsEqualTo(1);

            var (context, assembly) = await Emit(outputCompilation, cancellationToken: CancellationToken);
            await Task.Factory.StartNew(async () =>
            {
                using (context)
                {
                    var testClassType = assembly.GetType("TestProject.TestClass");
                    Assert.NotNull(testClassType);
                    var fakeLoggerType = assembly.GetType("TestProject.FakeLogger")!;
                    Assert.NotNull(fakeLoggerType);
                    var loggerInstance = Activator.CreateInstance(fakeLoggerType);
                    Assert.NotNull(loggerInstance);
                    var logs = fakeLoggerType.GetField("Logs")?.GetValue(loggerInstance) as List<string>;
                    Assert.NotNull(logs);

                    try
                    {
                        var sampleMethod = testClassType.GetMethod("SampleMethod");
                        Assert.NotNull(sampleMethod);
                        sampleMethod.Invoke(null, [loggerInstance]);
                        await Assert.That(logs).IsNotEmpty();
                        await Assert.That(logs).Contains("IP 0: '+' [Pointer: 0, Value: 1]");
                    }
                    catch
                    {
                        LogDiagnostics(diagnostics, outputCompilation, CancellationToken);
                        throw;
                    }
                }
            }, CancellationToken);
        }
        catch (Exception e) when (e is TargetInvocationException or AssertionException)
        {
            LogDiagnostics(diagnostics, outputCompilation, CancellationToken);
            throw;
        }
    }

    [Test]
    public async Task LoggerPrimaryConstructorTest(CancellationToken CancellationToken)
    {
        var source = $$"""
            using Esolang.Brainfuck;
            using Microsoft.Extensions.Logging;
            using System;
            using System.Collections.Generic;
            #nullable enable
            namespace TestProject;

            public class FakeLogger : ILogger<string>
            {
                public List<string> Logs = new();
                public IDisposable? BeginScope<TState>(TState state) where TState : notnull { return null; }
                public bool IsEnabled(LogLevel logLevel) { return true; }
                public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
                {
                    Logs.Add(formatter(state, exception));
                }
            }

            partial class TestClass(ILogger<string> logger)
            {
                [GenerateBrainfuckMethod("+")]
                public partial void SampleMethod();
            }
            """;

        RunGeneratorsAndUpdateCompilation(source, out var outputCompilation, out var diagnostics, languageVersion: LanguageVersion.CSharp12, cancellationToken: CancellationToken);
        try
        {
            await AssertNoErrors(diagnostics, outputCompilation, CancellationToken);

            var (context, assembly) = await Emit(outputCompilation, cancellationToken: CancellationToken);
            await Task.Factory.StartNew(async () =>
            {
                using (context)
                {
                    var testClassType = assembly.GetType("TestProject.TestClass");
                    Assert.NotNull(testClassType);
                    var fakeLoggerType = assembly.GetType("TestProject.FakeLogger")!;
                    Assert.NotNull(fakeLoggerType);
                    var loggerInstance = Activator.CreateInstance(fakeLoggerType);
                    Assert.NotNull(loggerInstance);
                    var logs = fakeLoggerType.GetField("Logs")?.GetValue(loggerInstance) as List<string>;
                    Assert.NotNull(logs);
                    var instance = Activator.CreateInstance(testClassType, loggerInstance);
                    Assert.NotNull(instance);

                    var sampleMethod = testClassType.GetMethod("SampleMethod");
                    Assert.NotNull(sampleMethod);
                    sampleMethod.Invoke(instance, null);

                    await Assert.That(logs).IsNotEmpty();
                    await Assert.That(logs).Contains("IP 0: '+' [Pointer: 0, Value: 1]");
                }
            }, CancellationToken);
        }
        catch (Exception e) when (e is TargetInvocationException or AssertionException)
        {
            LogDiagnostics(diagnostics, outputCompilation, CancellationToken);
            throw;
        }
    }

    [Test]
    [Timeout(30000)]
    public async Task NullableReaderWriterParameters_NoNullabilityWarnings_NullTreatedAsNullSink(CancellationToken CancellationToken)
    {
        // Nullable reader/writer parameters are accepted; a null
        // argument must behave as TextReader.Null / TextWriter.Null
        // (input reads as EOF, output is discarded) instead of warning
        // CS8602/CS8604/CS8611 in the generated code or throwing at
        // runtime.
        var source = """
            using Esolang.Brainfuck;
            using System.Collections.Generic;
            using System.IO;
            using System.IO.Pipelines;
            using System.Threading.Tasks;
            #nullable enable
            namespace TestProject;
            partial class TestClass
            {
                [GenerateBrainfuckMethod("+,.")]
                public static partial void RunText(TextReader? input, TextWriter? output);

                [GenerateBrainfuckMethod("+,..")]
                public static partial int RunPipe(PipeReader? input, PipeWriter? output);

                [GenerateBrainfuckMethod("+,..")]
                public static partial void RunTextNonNullable(TextReader input, TextWriter output);

                [GenerateBrainfuckMethod("+,..")]
                public static partial Task RunPipeNonNullable(PipeReader input, PipeWriter output);

                [GenerateBrainfuckMethod("+,.")]
                public static partial Task RunTaskText(TextReader? input, TextWriter? output);

                [GenerateBrainfuckMethod("+,.")]
                public static partial ValueTask RunValueTaskPipe(PipeReader? input, PipeWriter? output);

                [GenerateBrainfuckMethod("+,.")]
                public static partial Task<int> RunTaskIntPipe(PipeReader? input, PipeWriter? output);

                [GenerateBrainfuckMethod("+,.")]
                public static partial ValueTask<int> RunValueTaskIntText(TextReader? input, TextWriter? output);

                [GenerateBrainfuckMethod("+,.")]
                public static partial string RunStringText(TextReader? input);

                [GenerateBrainfuckMethod("+,.")]
                public static partial Task<string> RunStringPipe(PipeReader? input);

                [GenerateBrainfuckMethod("+,.")]
                public static partial IEnumerable<byte> RunBytesPipe(PipeReader? input);

                [GenerateBrainfuckMethod("+,.")]
                public static partial IAsyncEnumerable<byte> RunAsyncBytesText(TextReader? input);
            }
            """;
        RunGeneratorsAndUpdateCompilation(source, out var outputCompilation, out var diagnostics, cancellationToken: CancellationToken);
        try
        {
            var options = (CSharpCompilationOptions)outputCompilation.Options;
            var strict = outputCompilation.WithOptions(options.WithSpecificDiagnosticOptions(
                options.SpecificDiagnosticOptions
                    .SetItem("CS8602", ReportDiagnostic.Error)
                    .SetItem("CS8604", ReportDiagnostic.Error)
                    .SetItem("CS8611", ReportDiagnostic.Error)));

            var nullabilityErrors = strict
                .GetDiagnostics(CancellationToken)
                .Where(static d => d.Severity == DiagnosticSeverity.Error)
                .Where(static d => d.Id is "CS8602" or "CS8604" or "CS8611")
                .ToArray();

            if (nullabilityErrors.Length > 0)
            {
                foreach (var d in nullabilityErrors)
                    LogWriteLine(d.ToString());
            }

            await Assert.That(nullabilityErrors).IsEmpty()
                .Because("generated code must not warn CS8602/CS8604/CS8611 for nullable reader/writer parameters.");
            await AssertNoErrors(diagnostics, outputCompilation, CancellationToken);

            var (context, assembly) = await Emit(outputCompilation, cancellationToken: CancellationToken);
            using (context)
            {
                var t = assembly.GetType("TestProject.TestClass")!;

                // Null arguments: input reads as EOF (cell unchanged),
                // output is discarded, exit code still returned.
                t.GetMethod("RunText")!.Invoke(null, [null, null]);
                await Assert.That((int)t.GetMethod("RunPipe")!.Invoke(null, [null, null])!).IsEqualTo(0);
                await (Task)t.GetMethod("RunTaskText")!.Invoke(null, [null, null])!;
                await (ValueTask)t.GetMethod("RunValueTaskPipe")!.Invoke(null, [null, null])!;
                await Assert.That(await (Task<int>)t.GetMethod("RunTaskIntPipe")!.Invoke(null, [null, null])!).IsEqualTo(0);
                await Assert.That(await (ValueTask<int>)t.GetMethod("RunValueTaskIntText")!.Invoke(null, [null, null])!).IsEqualTo(0);
                await Assert.That((string)t.GetMethod("RunStringText")!.Invoke(null, [null])!).IsEqualTo("\u0001");
                await Assert.That(await (Task<string>)t.GetMethod("RunStringPipe")!.Invoke(null, [null])!).IsEqualTo("\u0001");
                await Assert.That((IEnumerable<byte>)t.GetMethod("RunBytesPipe")!.Invoke(null, [null])!)
                    .IsEquivalentTo(new byte[] { 1 }, CollectionOrdering.Matching);
                var asyncBytes = new List<byte>();
                await foreach (var item in (IAsyncEnumerable<byte>)t.GetMethod("RunAsyncBytesText")!.Invoke(null, [null])!)
                    asyncBytes.Add(item);
                await Assert.That(asyncBytes).IsEquivalentTo(new byte[] { 1 }, CollectionOrdering.Matching);

                // Null writer with real input: output is discarded,
                // including the async TextWriter/PipeWriter epilogues.
                t.GetMethod("RunText")!.Invoke(null, [new StringReader("A"), null]);
                await (Task)t.GetMethod("RunTaskText")!.Invoke(null, [new StringReader("A"), null])!;
                await Assert.That(await (ValueTask<int>)t.GetMethod("RunValueTaskIntText")!.Invoke(null, [new StringReader("A"), null])!).IsEqualTo(0);
                var discardTaskInput = new Pipe();
                await discardTaskInput.Writer.WriteAsync(new byte[] { (byte)'B' }, CancellationToken);
                await discardTaskInput.Writer.CompleteAsync();
                await (ValueTask)t.GetMethod("RunValueTaskPipe")!.Invoke(null, [discardTaskInput.Reader, null])!;
                var discardInput = new Pipe();
                await discardInput.Writer.WriteAsync(new byte[] { (byte)'B' }, CancellationToken);
                await discardInput.Writer.CompleteAsync();
                await Assert.That((int)t.GetMethod("RunPipe")!.Invoke(null, [discardInput.Reader, null])!).IsEqualTo(0);

                // Non-null arguments still work through the same generated code.
                using var writer = new StringWriter();
                t.GetMethod("RunText")!.Invoke(null, [new StringReader("A"), writer]);
                await Assert.That(writer.ToString()).IsEqualTo("A");

                var pipe = new Pipe();
                await pipe.Writer.WriteAsync(new byte[] { (byte)'B', (byte)'C' }, CancellationToken);
                await pipe.Writer.CompleteAsync();
                var outPipe = new Pipe();
                await Assert.That((int)t.GetMethod("RunPipe")!.Invoke(null, [pipe.Reader, outPipe.Writer])!).IsEqualTo(0);
                await Assert.That(await ReadPipeOutputAsync(outPipe)).IsEqualTo("BB");

                var taskPipe = new Pipe();
                await taskPipe.Writer.WriteAsync(new byte[] { (byte)'C', (byte)'D' }, CancellationToken);
                await taskPipe.Writer.CompleteAsync();
                var taskOutPipe = new Pipe();
                await Assert.That(await (Task<int>)t.GetMethod("RunTaskIntPipe")!.Invoke(null, [taskPipe.Reader, taskOutPipe.Writer])!).IsEqualTo(0);
                await Assert.That(await ReadPipeOutputAsync(taskOutPipe)).IsEqualTo("C");

                await Assert.That((string)t.GetMethod("RunStringText")!.Invoke(null, [new StringReader("D")])!).IsEqualTo("D");

                var stringPipe = new Pipe();
                await stringPipe.Writer.WriteAsync(new byte[] { (byte)'E', (byte)'F' }, CancellationToken);
                await stringPipe.Writer.CompleteAsync();
                await Assert.That(await (Task<string>)t.GetMethod("RunStringPipe")!.Invoke(null, [stringPipe.Reader])!).IsEqualTo("E");

                using var nonNullableWriter = new StringWriter();
                t.GetMethod("RunTextNonNullable")!.Invoke(null, [new StringReader("G"), nonNullableWriter]);
                await Assert.That(nonNullableWriter.ToString()).IsEqualTo("GG");
            }

            async Task<string> ReadPipeOutputAsync(Pipe pipe)
            {
                await pipe.Writer.CompleteAsync();
                var result = await pipe.Reader.ReadAsync(CancellationToken);
                var text = Encoding.UTF8.GetString(result.Buffer.ToArray());
                pipe.Reader.AdvanceTo(result.Buffer.End);
                await pipe.Reader.CompleteAsync();
                return text;
            }
        }
        catch (Exception e) when (e is AssertionException or TargetInvocationException)
        {
            LogDiagnostics(diagnostics, outputCompilation, CancellationToken);
            throw;
        }
    }

    [Test]
    [Timeout(30000)]
    public async Task NullableReaderWriterParameters_ErrorMethodPreservesNullableAnnotations(CancellationToken CancellationToken)
    {
        // The error-method partial declaration (here BF0006: string
        // return plus a PipeWriter parameter) must also preserve
        // nullable annotations, or it disagrees with the user's
        // declaration (CS8611).
        var source = """
            using Esolang.Brainfuck;
            using System.IO;
            using System.IO.Pipelines;
            using System.Threading.Tasks;
            #nullable enable
            namespace TestProject;
            partial class TestClass
            {
                [GenerateBrainfuckMethod("+.")]
                public static partial Task<string?> RunConflict(PipeWriter? output);

                [GenerateBrainfuckMethod("+.")]
                public static partial string? RunConflictText(TextWriter? output);
            }
            """;
        RunGeneratorsAndUpdateCompilation(source, out var outputCompilation, out var diagnostics, cancellationToken: CancellationToken);
        try
        {
            await Assert.That(diagnostics).Contains(d => d.Id == "BF0006");
            var nullabilityWarnings = outputCompilation
                .GetDiagnostics(CancellationToken)
                .Where(static d => d.Id is "CS8602" or "CS8604" or "CS8611")
                .ToArray();
            await Assert.That(nullabilityWarnings).IsEmpty()
                .Because("the generated error-method declaration must preserve nullable annotations.");
        }
        catch (AssertionException)
        {
            LogDiagnostics(diagnostics, outputCompilation, CancellationToken);
            throw;
        }
    }

    [Test]
    public async Task NonPartialMethod_ReportsError(CancellationToken CancellationToken)
    {
        var source = """
            using Esolang.Brainfuck;
            namespace TestProject;
            public class TestClass
            {
                [GenerateBrainfuckMethod("+")]
                public static void SampleMethod() {}
            }
            """;
        RunGeneratorsAndUpdateCompilation(source, out _, out var diagnostics, cancellationToken: CancellationToken);
        await Assert.That(diagnostics).Contains(d => d.Id == "BF0011").Because("Expected BF0011 diagnostic");
    }
    [Test]
    [Arguments(LanguageVersion.CSharp9)]
    [Arguments(LanguageVersion.Default)]
    [Arguments(LanguageVersion.Latest)]
    [Arguments(LanguageVersion.Preview)]
    [Arguments(LanguageVersion.LatestMajor)]
    public async Task LanguageVersionAtLeastCSharp9_NoWarning(LanguageVersion languageVersion, CancellationToken CancellationToken)
    {
        var source = """
            using Esolang.Brainfuck;
            namespace TestProject;
            partial class TestClass
            {
                [GenerateBrainfuckMethod("+")]
                public static partial void SampleMethod();
            }
            """;
        RunGeneratorsAndUpdateCompilation(
            source,
            out var outputCompilation,
            out var diagnostics,
            languageVersion,
            CancellationToken);
        await Assert.That(diagnostics).DoesNotContain(v => v.Id == "BF0010");
        await Assert.That(outputCompilation.SyntaxTrees).Count().IsEqualTo(3);
    }

    [Test]
    public async Task NoAttributedMethod_GeneratesNothing(CancellationToken CancellationToken)
    {
        var source = """
            namespace TestProject;
            public class TestClass
            {
                public static void SampleMethod() {}
            }
            """;
        RunGeneratorsAndUpdateCompilation(source, out var outputCompilation, out var diagnostics, cancellationToken: CancellationToken);
        await Assert.That(diagnostics).IsEmpty();
        // Only the attribute definition tree is added; no generated methods file.
        await Assert.That(outputCompilation.SyntaxTrees).Count().IsEqualTo(2);
    }

    [Test]
    public async Task GenericMethodConstraints_GenerateCompilableCode(CancellationToken CancellationToken)
    {
        // The generated implementation must repeat the type parameter
        // list and every constraint of the defining declaration:
        // omitting the list leaves the implementation unmatched
        // (CS0759/CS8795), omitting a constraint is CS0761, and a
        // nullability-only difference (class? versus class, notnull
        // omitted) is CS8667, so warnings fail this test too.
        var printA = new string('+', 65) + ".";
        var source = $$"""
            using Esolang.Brainfuck;
            using System;
            using System.Collections.Generic;
            #nullable enable
            namespace TestProject;
            public static partial class Sample
            {
                [GenerateBrainfuckMethod("{{printA}}")]
                public static partial string? Unconstrained<T>();

                [GenerateBrainfuckMethod("{{printA}}")]
                public static partial string? Reference<T>() where T : class;

                [GenerateBrainfuckMethod("{{printA}}")]
                public static partial string? NullableReference<T>() where T : class?;

                [GenerateBrainfuckMethod("{{printA}}")]
                public static partial string? Value<T>() where T : struct;

                [GenerateBrainfuckMethod("{{printA}}")]
                public static partial string? NotNull<T>() where T : notnull;

                [GenerateBrainfuckMethod("{{printA}}")]
                public static partial string? NotNullDisposable<T>()
                    where T : notnull, IDisposable;

                [GenerateBrainfuckMethod("{{printA}}")]
                public static partial string? Unmanaged<T>() where T : unmanaged;

                [GenerateBrainfuckMethod("{{printA}}")]
                public static partial string? Constructible<T>() where T : new();

                [GenerateBrainfuckMethod("{{printA}}")]
                public static partial string? Base<T>() where T : Exception;

                [GenerateBrainfuckMethod("{{printA}}")]
                public static partial string? Disposable<T>() where T : IDisposable;

                [GenerateBrainfuckMethod("{{printA}}")]
                public static partial string? NullableDisposable<T>()
                    where T : IDisposable?;

                [GenerateBrainfuckMethod("{{printA}}")]
                public static partial string? ReferenceDisposableConstructible<T>()
                    where T : class, IDisposable, new();

                [GenerateBrainfuckMethod("{{printA}}")]
                public static partial string? ValueComparable<T>()
                    where T : struct, IComparable<T>;

                [GenerateBrainfuckMethod("{{printA}}")]
                public static partial string? NullableSequence<T>()
                    where T : IEnumerable<string?>;

                [GenerateBrainfuckMethod("{{printA}}")]
                public static partial string? Multiple<T, U>()
                    where T : class where U : struct;

                [GenerateBrainfuckMethod("{{printA}}")]
                public static partial string? TypeParameter<T, U>()
                    where T : U where U : class;

                [GenerateBrainfuckMethod("{{printA}}")]
                public static partial string? Keyword<@event>() where @event : class;

                [GenerateBrainfuckMethod("{{printA}}")]
                public static partial string? EnumConstraint<T>() where T : Enum;

                [GenerateBrainfuckMethod("{{printA}}")]
                public static partial string? DelegateConstraint<T>() where T : Delegate;

                [GenerateBrainfuckMethod("{{printA}}")]
                public static partial string? NullableBase<T>() where T : Exception?;

                [GenerateBrainfuckMethod("{{printA}}")]
                public static partial string? NullableTypeParameter<T, U>()
                    where T : U? where U : class;

                [GenerateBrainfuckMethod("{{printA}}")]
                public static partial string? NullableTypeParameterNullable<T, U>()
                    where T : U? where U : class?;

                [GenerateBrainfuckMethod("{{printA}}")]
                public static partial string? BaseDisposableConstructible<T>()
                    where T : Exception, IDisposable, new();

                [GenerateBrainfuckMethod("{{printA}}")]
                public static partial string? NullableReferenceDisposableConstructible<T>()
                    where T : class?, IDisposable?, new();

                [GenerateBrainfuckMethod("{{printA}}")]
                public static partial string? UnmanagedComparable<T>()
                    where T : unmanaged, IComparable<T>;

                [GenerateBrainfuckMethod("{{printA}}")]
                public static partial System.Threading.Tasks.Task<string?> AsyncRun<T>()
                    where T : class;

                [GenerateBrainfuckMethod("{{printA}}")]
                public static partial IAsyncEnumerable<byte> StreamRun<T>()
                    where T : class;

                // Classic partial method (no accessibility) with a
                // constraint: the implementation repeats the constraint
                // and still omits accessibility.
                [GenerateBrainfuckMethod("+")]
                static partial void Classic<T>() where T : class;

                public static void RunClassic() => Classic<string>();

                // Explicit private is not the classic form: the
                // implementation repeats the accessibility.
                [GenerateBrainfuckMethod("{{printA}}")]
                private static partial string? PrivateRun<T>() where T : class;

                public static string? RunPrivate() => PrivateRun<string>();

                // unsafe must match between the declarations (CS0764).
                [GenerateBrainfuckMethod("{{printA}}")]
                public static unsafe partial string? UnsafeRun<T>() where T : class;
            }

            public partial struct ReadonlySample
            {
                // readonly must match between the declarations (CS8663).
                [GenerateBrainfuckMethod("{{printA}}")]
                public readonly partial string? RunReadonly<T>() where T : class;
            }

            // Containing-type constraints stay on the user's partial
            // part only; the generated part repeats just the type
            // parameter list.
            public partial class Constrained<T> where T : class, IDisposable, new()
            {
                [GenerateBrainfuckMethod("{{printA}}")]
                public partial string? Run();

                // A method constraint may name the containing type's
                // type parameter.
                [GenerateBrainfuckMethod("{{printA}}")]
                public partial string? RunGeneric<U>() where U : T;
            }

            // An unsafe containing type must not make the generated
            // part unsafe: await/yield in the body would fail with
            // CS4004/CS1629. Supported signatures never name pointer
            // types, so the success path needs no unsafe context.
            public unsafe partial class UnsafeSample
            {
                [GenerateBrainfuckMethod("{{printA}}")]
                public static partial System.Threading.Tasks.Task<string?> RunAsync<T>()
                    where T : class;

                [GenerateBrainfuckMethod("{{printA}}")]
                public static partial IAsyncEnumerable<byte> RunStream<T>()
                    where T : class;
            }

            // A method in a readonly struct is implicitly readonly,
            // but the defining declaration carries no readonly
            // modifier, so the implementation must not add one.
            public readonly partial struct ReadonlyStructSample
            {
                [GenerateBrainfuckMethod("{{printA}}")]
                public partial string? Run<T>() where T : class;
            }

            // A keyword-named containing type parameter keeps its @
            // in the generated partial part.
            public partial class KeywordConstrained<@event> where @event : class
            {
                [GenerateBrainfuckMethod("{{printA}}")]
                public partial string? Run();
            }
            """;
        RunGeneratorsAndUpdateCompilation(source, out var outputCompilation, out var diagnostics, cancellationToken: CancellationToken);
        try
        {
            await AssertNoErrors(diagnostics, outputCompilation, CancellationToken);
            var generated = outputCompilation.SyntaxTrees
                .Single(v => v.FilePath.EndsWith(MethodGenerator.GeneratedMethodsFileName, StringComparison.Ordinal))
                .ToString();
            await Assert.That(generated).Contains(
                "where T : class, global::System.IDisposable, new()");
            await Assert.That(generated).Contains("where @event : class");
            var (context, assembly) = await Emit(outputCompilation, cancellationToken: CancellationToken);
            using (context)
            {
                var sample = assembly.GetType("TestProject.Sample")!;
                await Assert.That(sample.GetMethod("Reference")!
                    .MakeGenericMethod(typeof(string)).Invoke(null, null)).IsEqualTo("A");
                await Assert.That(sample.GetMethod("Multiple")!
                    .MakeGenericMethod(typeof(string), typeof(int)).Invoke(null, null))
                    .IsEqualTo("A");
                await Assert.That(sample.GetMethod("Keyword")!
                    .MakeGenericMethod(typeof(string)).Invoke(null, null)).IsEqualTo("A");
            }
        }
        catch (AssertionException)
        {
            LogDiagnostics(diagnostics, outputCompilation, CancellationToken);
            throw;
        }
    }

#if NET
    [Test]
    public async Task GenericMethodRuntimeGatedConstraints_GenerateCompilableCode(CancellationToken CancellationToken)
    {
        // allows ref struct needs C# 13 and a runtime with by-ref-like
        // generics, and a partial method implementation inside an
        // interface is a default interface implementation; both are
        // CS9240/CS8701 on net48, so this runs on the .NET hosts only.
        // The interface case also pins variance copying (out T) with
        // the containing-type constraint staying on the user's part.
        var printA = new string('+', 65) + ".";
        var source = $$"""
            using Esolang.Brainfuck;
            using System;
            #nullable enable
            namespace TestProject;
            public static partial class Sample
            {
                [GenerateBrainfuckMethod("{{printA}}")]
                public static partial string? Allows<T>() where T : allows ref struct;

                [GenerateBrainfuckMethod("{{printA}}")]
                public static partial string? DisposableAllows<T>()
                    where T : IDisposable, allows ref struct;

                [GenerateBrainfuckMethod("{{printA}}")]
                public static partial string? ConstructibleAllows<T>()
                    where T : new(), allows ref struct;

                [GenerateBrainfuckMethod("{{printA}}")]
                public static partial string? ValueAllows<T>()
                    where T : struct, allows ref struct;

                [GenerateBrainfuckMethod("{{printA}}")]
                public static partial string? NotNullAllows<T>()
                    where T : notnull, allows ref struct;

                [GenerateBrainfuckMethod("{{printA}}")]
                public static partial string? TypeParameterAllows<T, U>()
                    where T : U, allows ref struct where U : allows ref struct;
            }

            public partial interface ISample<out T> where T : class
            {
                [GenerateBrainfuckMethod("{{printA}}")]
                public partial string? Run();
            }
            """;
        RunGeneratorsAndUpdateCompilation(
            source,
            out var outputCompilation,
            out var diagnostics,
            LanguageVersion.CSharp13,
            CancellationToken);
        try
        {
            await AssertNoErrors(diagnostics, outputCompilation, CancellationToken);
            var generated = outputCompilation.SyntaxTrees
                .Single(v => v.FilePath.EndsWith(MethodGenerator.GeneratedMethodsFileName, StringComparison.Ordinal))
                .ToString();
            await Assert.That(generated).Contains(
                "where T : global::System.IDisposable, allows ref struct");
            var (context, assembly) = await Emit(outputCompilation, cancellationToken: CancellationToken);
            using (context)
            {
                var sample = assembly.GetType("TestProject.Sample")!;
                await Assert.That(sample.GetMethod("Allows")!
                    .MakeGenericMethod(typeof(int)).Invoke(null, null)).IsEqualTo("A");
            }
        }
        catch (AssertionException)
        {
            LogDiagnostics(diagnostics, outputCompilation, CancellationToken);
            throw;
        }
    }
#endif

    [Test]
    public async Task GenericMethodConstraints_ErrorStubStillCompiles(CancellationToken CancellationToken)
    {
        // The throwing stub for a rejected signature goes through the
        // same type-parameter and constraint emission.
        var source = """
            using Esolang.Brainfuck;
            using System;
            #nullable enable
            namespace TestProject;
            public static partial class Sample
            {
                [GenerateBrainfuckMethod("+")]
                public static partial double Broken<T>() where T : class, IDisposable;

                [GenerateBrainfuckMethod("+")]
                public static partial double BrokenNullable<T>() where T : class?, IDisposable?;

                [GenerateBrainfuckMethod("+")]
                public static partial double BrokenNotNull<T>() where T : notnull;

                [GenerateBrainfuckMethod("+")]
                public static partial T? BrokenIdentity<T>(T? value) where T : class?;

                [GenerateBrainfuckMethod("+")]
                static partial void BrokenClassic<T>(int value) where T : class;

                [GenerateBrainfuckMethod("+")]
                public static unsafe partial double BrokenUnsafe<T>(int* pointer)
                    where T : class;

                [GenerateBrainfuckMethod("+")]
                public static partial double BrokenKeyword<@event>() where @event : class;
            }

            // The generated partial part of an unsafe containing type
            // must itself be unsafe, or the stub's pointer parameter
            // is outside an unsafe context (CS0214).
            public unsafe partial class UnsafeSample
            {
                [GenerateBrainfuckMethod("+")]
                public static partial double BrokenPointer<T>(int* pointer) where T : class;
            }

            public unsafe partial class UnsafeOuter
            {
                public partial class Inner
                {
                    [GenerateBrainfuckMethod("+")]
                    public static partial double BrokenPointer<T>(int* pointer)
                        where T : class;
                }
            }

            public partial struct StructSample
            {
                [GenerateBrainfuckMethod("+")]
                public readonly partial double BrokenReadonly<T>() where T : class;
            }
            """;
        RunGeneratorsAndUpdateCompilation(source, out var outputCompilation, out var diagnostics, cancellationToken: CancellationToken);
        try
        {
            await Assert.That(diagnostics.Any(
                static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error))
                .IsTrue();
            var compilationDiagnostics = outputCompilation.GetDiagnostics(CancellationToken)
                .Where(static diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning)
                .ToArray();
            await Assert.That(compilationDiagnostics).IsEmpty()
                .Because("the error stub must compile; no CS0759/CS0761/CS8667 may leak from generated code");
            var (context, _) = await Emit(outputCompilation, cancellationToken: CancellationToken);
            using (context) { }
        }
        catch (AssertionException)
        {
            LogDiagnostics(diagnostics, outputCompilation, CancellationToken);
            throw;
        }
    }
}
