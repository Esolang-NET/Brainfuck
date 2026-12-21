using Basic.Reference.Assemblies;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Extensions.Logging;
using System.Collections.Immutable;
using System.Text;

namespace Esolang.Brainfuck.Generator.Tests;

// Alphabet specification in generator attributes: predefined Syntax,
// Syntax = Custom with all eight token fields, the legacy token-field
// form, and BrainfuckDefaultsAttribute resolution
// (method > containing type innermost-first > assembly > standard,
// no composition across scopes).
public class BrainfuckAlphabetGeneratorTests
{
    readonly Compilation baseCompilation;

    public BrainfuckAlphabetGeneratorTests()
    {
        var references =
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
                .Append(typeof(System.IO.Pipelines.Pipe).Assembly.Location)
                .Append(typeof(ILogger).Assembly.Location)
#elif NET9_0_OR_GREATER
                .Append(typeof(ILogger).Assembly.Location)
#elif NET472_OR_GREATER
                .Append(typeof(System.IO.Pipelines.Pipe).Assembly.Location)
                .Append(typeof(Span<>).Assembly.Location)
                .Append(typeof(System.Runtime.CompilerServices.Unsafe).Assembly.Location)
                .Append(typeof(ValueTask<>).Assembly.Location)
                .Append(typeof(IAsyncEnumerable<>).Assembly.Location)
                .Append(typeof(ILogger).Assembly.Location)
#else
                .Append(throw new InvalidOperationException())
#endif
                .Select(x => MetadataReference.CreateFromFile(x)));
#endif
        baseCompilation = CSharpCompilation.Create("generatortest",
            references: references,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    }

    Compilation RunGenerator(string source, out ImmutableArray<Diagnostic> diagnostics, LanguageVersion languageVersion = LanguageVersion.CSharp11)
    {
        var parseOptions = new CSharpParseOptions(languageVersion);
        var driver = CSharpGeneratorDriver.Create(
            generators: [new MethodGenerator().AsSourceGenerator()],
            driverOptions: new(default, trackIncrementalGeneratorSteps: true)
        ).WithUpdatedParseOptions(parseOptions);
        var compilation = baseCompilation.AddSyntaxTrees(
            CSharpSyntaxTree.ParseText(source, parseOptions, path: "direct.cs", encoding: Encoding.UTF8));
        driver.RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out diagnostics);
        return outputCompilation;
    }

    async Task<string?> InvokeSample(string source, CancellationToken cancellationToken, string typeName = "TestProject.TestClass")
    {
        cancellationToken.ThrowIfCancellationRequested();
        var compilation = RunGenerator(source, out var diagnostics);
        await Assert.That(diagnostics.Where(static d => d.Severity > DiagnosticSeverity.Hidden)).IsEmpty();
        using var stream = new MemoryStream();
        var emitResult = compilation.Emit(stream);
        await Assert.That(emitResult.Success).IsTrue();
        stream.Seek(0, SeekOrigin.Begin);
        using var context = new TestShared.AssemblyLoadContext();
        var assembly = context.LoadFromStream(stream);
        var type = assembly.GetType(typeName);
        Assert.NotNull(type);
        var method = type.GetMethod("SampleMethod");
        Assert.NotNull(method);
        return (string?)method.Invoke(null, []);
    }

    async Task AssertDiagnostic(string source, string diagnosticId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var compilation = RunGenerator(source, out var diagnostics);
        await Assert.That(diagnostics.Any(d => d.Id == diagnosticId && d.Severity == DiagnosticSeverity.Error)).IsTrue();
        // The error stub still compiles: the compilation itself has
        // no errors beyond the generator diagnostic.
        var errors = compilation.GetDiagnostics(cancellationToken)
            .Where(static d => d.Severity == DiagnosticSeverity.Error)
            .Select(static d => d.Id)
            .Distinct()
            .ToArray();
        await Assert.That(errors).IsEmpty();
    }

    static string Wrap(string attribute, string source = "+.", string classAttribute = "")
        => $$"""
        using Esolang.Brainfuck;
        namespace TestProject;
        #nullable enable
        {{classAttribute}}
        partial class TestClass
        {
            [GenerateBrainfuckMethod("{{source}}"{{attribute}})]
            public static partial string? SampleMethod();
        }
        """;

    [Test]
    [Timeout(30000)]
    public async Task MethodSyntax_Ook(CancellationToken cancellationToken)
    {
        var actual = await InvokeSample(Wrap(
            ", Syntax = BrainfuckSyntax.Ook",
            source: "Ook. Ook. Ook! Ook."), cancellationToken);
        await Assert.That(actual).IsEqualTo("\u0001");
    }

    [Test]
    [Timeout(30000)]
    public async Task MethodSyntax_StandardExplicit(CancellationToken cancellationToken)
    {
        var actual = await InvokeSample(Wrap(", Syntax = BrainfuckSyntax.Standard"), cancellationToken);
        await Assert.That(actual).IsEqualTo("\u0001");
    }

    [Test]
    [Timeout(30000)]
    public async Task MethodSyntax_CustomAllEightTokens(CancellationToken cancellationToken)
    {
        var actual = await InvokeSample(Wrap(
            ", Syntax = BrainfuckSyntax.Custom, IncrementPointer = \"a\", DecrementPointer = \"b\", IncrementCurrent = \"c\", DecrementCurrent = \"d\", Output = \"e\", Input = \"f\", Begin = \"g\", End = \"h\"",
            source: "ce"), cancellationToken);
        await Assert.That(actual).IsEqualTo("\u0001");
    }

    [Test]
    [Timeout(30000)]
    public async Task LegacyPartialTokenFields_KeepDefaultsForOmitted(CancellationToken cancellationToken)
    {
        var actual = await InvokeSample(Wrap(", IncrementCurrent = \"A\"", source: "A."), cancellationToken);
        await Assert.That(actual).IsEqualTo("\u0001");
    }

    [Test]
    [Timeout(30000)]
    public async Task LegacyEmptyToken_DisablesCommand(CancellationToken cancellationToken)
    {
        // Input disabled: "," is a comment, so no input parameter is
        // required and the program is "+.".
        var actual = await InvokeSample(Wrap(", Input = \"\"", source: ",+."), cancellationToken);
        await Assert.That(actual).IsEqualTo("\u0001");
    }

    [Test]
    [Timeout(30000)]
    public async Task LegacyDuplicateTokens_KeepDeterministicResolution(CancellationToken cancellationToken)
    {
        // "." is both IncrementCurrent and Output; the parser's
        // deterministic order resolves it as IncrementCurrent, so
        // nothing is output.
        var actual = await InvokeSample(Wrap(
            ", IncrementCurrent = \".\", Output = \".\"", source: ".."), cancellationToken);
        await Assert.That(actual).IsNull();
    }

    [Test]
    [Timeout(30000)]
    public async Task ClassDefaults_OokAppliesToMethod(CancellationToken cancellationToken)
    {
        var actual = await InvokeSample(Wrap(
            "",
            source: "Ook. Ook. Ook! Ook.",
            classAttribute: "[BrainfuckDefaults(Syntax = BrainfuckSyntax.Ook)]"), cancellationToken);
        await Assert.That(actual).IsEqualTo("\u0001");
    }

    [Test]
    [Timeout(30000)]
    public async Task AssemblyDefaults_OokAppliesToMethod(CancellationToken cancellationToken)
    {
        var actual = await InvokeSample($$"""
            using Esolang.Brainfuck;
            [assembly: BrainfuckDefaults(Syntax = BrainfuckSyntax.Ook)]
            namespace TestProject;
            #nullable enable
            partial class TestClass
            {
                [GenerateBrainfuckMethod("Ook. Ook. Ook! Ook.")]
                public static partial string? SampleMethod();
            }
            """, cancellationToken);
        await Assert.That(actual).IsEqualTo("\u0001");
    }

    [Test]
    [Timeout(30000)]
    public async Task NestedType_OuterDefaultsApply_InnerDefaultsWin(CancellationToken cancellationToken)
    {
        var outerOnly = await InvokeSample($$"""
            using Esolang.Brainfuck;
            namespace TestProject;
            #nullable enable
            [BrainfuckDefaults(Syntax = BrainfuckSyntax.Ook)]
            partial class Outer
            {
                public partial class TestClass
                {
                    [GenerateBrainfuckMethod("Ook. Ook. Ook! Ook.")]
                    public static partial string? SampleMethod();
                }
            }
            """, cancellationToken, typeName: "TestProject.Outer+TestClass");
        await Assert.That(outerOnly).IsEqualTo("\u0001");

        var innerWins = await InvokeSample($$"""
            using Esolang.Brainfuck;
            namespace TestProject;
            #nullable enable
            [BrainfuckDefaults(Syntax = BrainfuckSyntax.Ook)]
            partial class Outer
            {
                [BrainfuckDefaults(Syntax = BrainfuckSyntax.Standard)]
                public partial class TestClass
                {
                    [GenerateBrainfuckMethod("+.")]
                    public static partial string? SampleMethod();
                }
            }
            """, cancellationToken, typeName: "TestProject.Outer+TestClass");
        await Assert.That(innerWins).IsEqualTo("\u0001");
    }

    [Test]
    [Timeout(30000)]
    public async Task StructDefaults_ApplyToMethod(CancellationToken cancellationToken)
    {
        var actual = await InvokeSample($$"""
            using Esolang.Brainfuck;
            namespace TestProject;
            #nullable enable
            [BrainfuckDefaults(Syntax = BrainfuckSyntax.Ook)]
            partial struct TestClass
            {
                [GenerateBrainfuckMethod("Ook. Ook. Ook! Ook.")]
                public static partial string? SampleMethod();
            }
            """, cancellationToken);
        await Assert.That(actual).IsEqualTo("\u0001");
    }

    [Test]
    [Timeout(30000)]
    public async Task MethodSpecification_WinsOverClassDefaults(CancellationToken cancellationToken)
    {
        var actual = await InvokeSample(Wrap(
            ", Syntax = BrainfuckSyntax.Standard",
            classAttribute: "[BrainfuckDefaults(Syntax = BrainfuckSyntax.Ook)]"), cancellationToken);
        await Assert.That(actual).IsEqualTo("\u0001");
    }

    [Test]
    [Timeout(30000)]
    public async Task MethodLegacyTokens_WinOverClassDefaults(CancellationToken cancellationToken)
    {
        var actual = await InvokeSample(Wrap(
            ", IncrementCurrent = \"A\"",
            source: "A.",
            classAttribute: "[BrainfuckDefaults(Syntax = BrainfuckSyntax.Ook)]"), cancellationToken);
        await Assert.That(actual).IsEqualTo("\u0001");
    }

    [Test]
    [Timeout(30000)]
    public async Task ClassDefaults_CustomAlphabet(CancellationToken cancellationToken)
    {
        var actual = await InvokeSample(Wrap(
            "",
            source: "ce",
            classAttribute: "[BrainfuckDefaults(Syntax = BrainfuckSyntax.Custom, IncrementPointer = \"a\", DecrementPointer = \"b\", IncrementCurrent = \"c\", DecrementCurrent = \"d\", Output = \"e\", Input = \"f\", Begin = \"g\", End = \"h\")]"), cancellationToken);
        await Assert.That(actual).IsEqualTo("\u0001");
    }

    [Test]
    [Timeout(30000)]
    public async Task ClassWithOtherAttribute_NoDefaults_UsesStandard(CancellationToken cancellationToken)
    {
        var actual = await InvokeSample(Wrap(
            "",
            classAttribute: "[System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]"), cancellationToken);
        await Assert.That(actual).IsEqualTo("\u0001");
    }

    [Test]
    [Timeout(30000)]
    public async Task AssemblyDefaults_TypeDefaultsWin(CancellationToken cancellationToken)
    {
        var actual = await InvokeSample($$"""
            using Esolang.Brainfuck;
            [assembly: BrainfuckDefaults(Syntax = BrainfuckSyntax.Ook)]
            namespace TestProject;
            #nullable enable
            [BrainfuckDefaults(Syntax = BrainfuckSyntax.Standard)]
            partial class TestClass
            {
                [GenerateBrainfuckMethod("+.")]
                public static partial string? SampleMethod();
            }
            """, cancellationToken);
        await Assert.That(actual).IsEqualTo("\u0001");
    }

    [Test]
    [Timeout(30000)]
    public async Task EmptyOuterDefaults_InnerDefaultsWinWithoutEvaluatingOuter(CancellationToken cancellationToken)
    {
        // The nearest scope wins as a whole: an empty (invalid)
        // outer BrainfuckDefaults is never evaluated when an inner
        // scope specifies an alphabet.
        var actual = await InvokeSample($$"""
            using Esolang.Brainfuck;
            namespace TestProject;
            #nullable enable
            [BrainfuckDefaults]
            partial class Outer
            {
                [BrainfuckDefaults(Syntax = BrainfuckSyntax.Ook)]
                public partial class TestClass
                {
                    [GenerateBrainfuckMethod("Ook. Ook. Ook! Ook.")]
                    public static partial string? SampleMethod();
                }
            }
            """, cancellationToken, typeName: "TestProject.Outer+TestClass");
        await Assert.That(actual).IsEqualTo("\u0001");
    }

    [Test]
    [Timeout(30000)]
    public async Task LegacyNullToken_DisablesWithoutWarning(CancellationToken cancellationToken)
    {
        // The generated attribute source stays nullable-oblivious,
        // so the legacy Input = null form keeps compiling without
        // CS8625 (InvokeSample asserts no diagnostics above Hidden).
        var actual = await InvokeSample(Wrap(", Input = null", source: ",+."), cancellationToken);
        await Assert.That(actual).IsEqualTo("\u0001");
    }

    [Test]
    [Timeout(30000)]
    public async Task AttributeSource_CompilesUnderCSharp73(CancellationToken cancellationToken)
    {
        // The post-initialization attribute source is added
        // unconditionally, so it must stay C# 7.3 compatible
        // (netstandard2.0 default) even though generated methods
        // require C# 9 (BF0010 warning, not an error).
        var compilation = RunGenerator(Wrap(""), out _, LanguageVersion.CSharp7_3);
        var errors = compilation.GetDiagnostics(cancellationToken)
            .Where(static d => d.Severity == DiagnosticSeverity.Error
                && d.Location.SourceTree is { } tree
                && tree.FilePath.Contains("GenerateBrainfuckMethodAttribute"))
            .Select(static d => d.Id)
            .ToArray();
        await Assert.That(errors).IsEmpty();
    }

    [Test]
    [Timeout(30000)]
    public async Task SyntaxPresetWithTokenField_IsConflicting(CancellationToken cancellationToken)
    {
        await AssertDiagnostic(Wrap(", Syntax = BrainfuckSyntax.Standard, IncrementCurrent = \"A\""), "BF0014", cancellationToken);
        await AssertDiagnostic(Wrap("", classAttribute: "[BrainfuckDefaults(Syntax = BrainfuckSyntax.Ook, IncrementCurrent = \"A\")]"), "BF0014", cancellationToken);
    }

    [Test]
    [Timeout(30000)]
    public async Task SyntaxCustomMissingTokens_IsInvalid(CancellationToken cancellationToken)
    {
        await AssertDiagnostic(Wrap(", Syntax = BrainfuckSyntax.Custom, IncrementCurrent = \"c\""), "BF0013", cancellationToken);
        await AssertDiagnostic(Wrap("", classAttribute: "[BrainfuckDefaults(Syntax = BrainfuckSyntax.Custom, IncrementCurrent = \"c\")]"), "BF0013", cancellationToken);
    }

    [Test]
    [Timeout(30000)]
    public async Task SyntaxCustomEmptyOrDuplicateToken_IsInvalid(CancellationToken cancellationToken)
    {
        await AssertDiagnostic(Wrap(
            ", Syntax = BrainfuckSyntax.Custom, IncrementPointer = \"a\", DecrementPointer = \"b\", IncrementCurrent = \"c\", DecrementCurrent = \"d\", Output = \"e\", Input = \"\", Begin = \"g\", End = \"h\""), "BF0013", cancellationToken);
        await AssertDiagnostic(Wrap(
            ", Syntax = BrainfuckSyntax.Custom, IncrementPointer = \"a\", DecrementPointer = \"a\", IncrementCurrent = \"c\", DecrementCurrent = \"d\", Output = \"e\", Input = \"f\", Begin = \"g\", End = \"h\""), "BF0013", cancellationToken);
    }

    [Test]
    [Timeout(30000)]
    public async Task SyntaxCustomNullToken_IsInvalid(CancellationToken cancellationToken)
        => await AssertDiagnostic(Wrap(
            ", Syntax = BrainfuckSyntax.Custom, IncrementPointer = \"a\", DecrementPointer = \"b\", IncrementCurrent = \"c\", DecrementCurrent = \"d\", Output = \"e\", Input = null, Begin = \"g\", End = \"h\""),
            "BF0013", cancellationToken);

    [Test]
    [Timeout(30000)]
    public async Task SyntaxUndefinedValue_IsInvalid(CancellationToken cancellationToken)
        => await AssertDiagnostic(Wrap(", Syntax = (BrainfuckSyntax)99"), "BF0013", cancellationToken);

    [Test]
    [Timeout(30000)]
    public async Task DefaultsSpecifyingNothing_IsInvalid(CancellationToken cancellationToken)
        => await AssertDiagnostic(Wrap("", classAttribute: "[BrainfuckDefaults]"), "BF0013", cancellationToken);

    [Test]
    [Timeout(30000)]
    // Token fields without Syntax are only the legacy method
    // form; defaults must say Syntax = BrainfuckSyntax.Custom.
    public async Task DefaultsTokensWithoutSyntax_IsInvalid(CancellationToken cancellationToken)
        => await AssertDiagnostic(Wrap("", classAttribute: "[BrainfuckDefaults(IncrementCurrent = \"c\")]"), "BF0013", cancellationToken);
}
