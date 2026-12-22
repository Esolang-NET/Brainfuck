using Basic.Reference.Assemblies;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using Microsoft.Extensions.Logging;
using System.Collections.Immutable;
using System.IO.Pipelines;
using System.Reflection;

namespace Esolang.Brainfuck.Generator.Tests;

// Nullable string input (the Piet-side normalization shape: null is
// empty input) and external file source (SourcePath, the Whitespace
// shape), driven in-process through the generator and executed.
public sealed class NullableStringAndSourcePathTests
{
    const string PrintA = "++++++++[>++++++++<-]>+.";
    const string PrintB = "++++++++[>++++++++<-]>++.";
    const string Echo = ",.";

    const string Header = """
        #nullable enable
        using System;
        using System.Collections.Generic;
        using System.IO;
        using System.IO.Pipelines;
        using System.Threading;
        using System.Threading.Tasks;
        using Microsoft.Extensions.Logging;
        using Esolang.Brainfuck;

        """;

    static readonly ImmutableArray<MetadataReference> References = CreateReferences();

    static ImmutableArray<MetadataReference> CreateReferences()
    {
        IEnumerable<PortableExecutableReference> references =
#if NET11_0_OR_GREATER
            Net110.References.All;
#elif NET10_0_OR_GREATER
            Net100.References.All;
#elif NET472_OR_GREATER
            Net472.References.All;
#else
            throw new InvalidOperationException("Unsupported target framework.");
#endif
        var list = references.Cast<MetadataReference>().ToList();
        void AddIfMissing(string name, string location)
        {
            if (!list.Any(r => string.Equals(
                    Path.GetFileNameWithoutExtension(r.Display), name,
                    StringComparison.OrdinalIgnoreCase))
                && !string.IsNullOrWhiteSpace(location))
                list.Add(MetadataReference.CreateFromFile(location));
        }
        AddIfMissing("System.IO.Pipelines", typeof(PipeReader).Assembly.Location);
        AddIfMissing("Microsoft.Extensions.Logging.Abstractions", typeof(ILogger).Assembly.Location);
#if !NET
        AddIfMissing("System.Memory", typeof(Memory<>).Assembly.Location);
        AddIfMissing(
            "System.Runtime.CompilerServices.Unsafe",
            typeof(System.Runtime.CompilerServices.Unsafe).Assembly.Location);
        list.Add(MetadataReference.CreateFromFile(typeof(ValueTask).Assembly.Location));
        list.Add(MetadataReference.CreateFromFile(typeof(IAsyncEnumerable<>).Assembly.Location));
#endif
        return [.. list];
    }

    sealed class TestAdditionalText(string path, string? text) : AdditionalText
    {
        public override string Path { get; } = path;

        public override SourceText? GetText(CancellationToken cancellationToken = default)
            => text is null ? null : SourceText.From(text);
    }

    sealed class TestAnalyzerConfigOptions(string? logicalPath) : AnalyzerConfigOptions
    {
        public override bool TryGetValue(string key, out string value)
        {
            value = key == "build_metadata.AdditionalFiles.BrainfuckLogicalPath"
                ? logicalPath!
                : null!;
            return value is not null;
        }
    }

    sealed class TestAnalyzerConfigOptionsProvider(
        IReadOnlyDictionary<string, string> logicalPaths)
        : AnalyzerConfigOptionsProvider
    {
        static readonly AnalyzerConfigOptions Empty = new TestAnalyzerConfigOptions(null);

        public override AnalyzerConfigOptions GlobalOptions => Empty;

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => Empty;

        public override AnalyzerConfigOptions GetOptions(AdditionalText text)
            => logicalPaths.TryGetValue(text.Path, out var logicalPath)
                ? new TestAnalyzerConfigOptions(logicalPath)
                : Empty;
    }

    static AnalyzerConfigOptionsProvider LogicalPaths(
        params (string PhysicalPath, string LogicalPath)[] paths)
        => new TestAnalyzerConfigOptionsProvider(
            paths.ToDictionary(static pair => pair.PhysicalPath, static pair => pair.LogicalPath));

    static (Compilation Output, ImmutableArray<Diagnostic> Diagnostics, string Generated) Run(
        string source,
        TestAdditionalText[]? files = null,
        AnalyzerConfigOptionsProvider? optionsProvider = null)
    {
        var parseOptions = new CSharpParseOptions(
            LanguageVersion.CSharp12,
#if NET
            preprocessorSymbols: ["NETCOREAPP3_0_OR_GREATER"]);
#else
            preprocessorSymbols: []);
#endif
        var compilation = CSharpCompilation.Create(
            "NullableStringAndSourcePathTests",
            [CSharpSyntaxTree.ParseText(source, parseOptions)],
            References,
            new CSharpCompilationOptions(
                OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            [new MethodGenerator().AsSourceGenerator()],
            files ?? [],
            parseOptions,
            optionsProvider);
        driver = driver.RunGeneratorsAndUpdateCompilation(
            compilation, out var output, out var diagnostics);
        var generated = string.Concat(
            driver.GetRunResult().GeneratedTrees.Select(static tree => tree.ToString()));
        return (output, diagnostics, generated);
    }

    static string Wrap(string body) => $$"""
        {{Header}}
        namespace Demo;
        public static partial class Sample
        {
        {{body}}
        }
        """;

    static async Task AssertNoErrors(Compilation output, ImmutableArray<Diagnostic> diagnostics)
    {
        await Assert.That(diagnostics
                .Where(static d => d.Severity == DiagnosticSeverity.Error)
                .Select(static d => d.ToString()))
            .IsEmpty();
        await Assert.That(output.GetDiagnostics()
                .Where(static d => d.Severity == DiagnosticSeverity.Error)
                .Select(static d => d.ToString()))
            .IsEmpty();
    }

    static async Task<object?> Invoke(
        Compilation output, string methodName, params object?[] args)
    {
        using var stream = new MemoryStream();
        var emitResult = output.Emit(stream);
        await Assert.That(emitResult.Success).IsTrue()
            .Because(string.Join("\n", emitResult.Diagnostics.Select(static d => d.ToString())));
        stream.Seek(0, SeekOrigin.Begin);
        using var context = new TestShared.AssemblyLoadContext();
        var assembly = context.LoadFromStream(stream);
        var type = assembly.GetType("Demo.Sample")!;
        var method = type.GetMethod(methodName, BindingFlags.Public | BindingFlags.Static)!;
        var result = method.Invoke(null, args);
        if (result is Task<string?> task)
            return await task;
        return result;
    }

    static async Task<string?> RunAndInvoke(
        string source,
        string methodName = "M",
        object?[]? args = null,
        TestAdditionalText[]? files = null,
        AnalyzerConfigOptionsProvider? optionsProvider = null)
    {
        var (output, diagnostics, _) = Run(source, files, optionsProvider);
        await AssertNoErrors(output, diagnostics);
        return (string?)await Invoke(output, methodName, args ?? []);
    }

    [Test]
    public async Task NullableStringInput_NullIsEmptyInput()
    {
        var source = Wrap($$"""
            [GenerateBrainfuckMethod("{{Echo}}")]
            public static partial string Echo(string? input);

            [GenerateBrainfuckMethod("{{Echo}}")]
            public static partial Task<string?> EchoAsync(string? @event);

            [GenerateBrainfuckMethod("{{Echo}}")]
            public static partial string EchoKeyword(string @class);
            """);
        var (output, diagnostics, generated) = Run(source);
        await AssertNoErrors(output, diagnostics);
        // The fallback is parenthesized, and no nullable warning
        // (CS8604) leaks into the consumer's build.
        await Assert.That(generated).Contains("(input ?? string.Empty)");
        await Assert.That(generated).Contains("(@event ?? string.Empty)");
        await Assert.That(output.GetDiagnostics()
                .Where(static d => d.Id == "CS8604"))
            .IsEmpty();

        // Null reads as empty input: the cell is left unchanged
        // (0), and the NUL output trims to the empty string.
        await Assert.That((string?)await Invoke(output, "Echo", [null])).IsEqualTo("");
        await Assert.That((string?)await Invoke(output, "Echo", ["A"])).IsEqualTo("A");
        // Task<string?> with empty output returns null (the
        // nullable-return shape), not the empty string.
        await Assert.That((string?)await Invoke(output, "EchoAsync", [null])).IsNull();
        await Assert.That((string?)await Invoke(output, "EchoAsync", ["B"])).IsEqualTo("B");
        await Assert.That((string?)await Invoke(output, "EchoKeyword", ["C"])).IsEqualTo("C");
    }

    [Test]
    public async Task ObliviousStringInput_NullIsEmptyInput()
    {
        // Without #nullable, a string parameter is oblivious; the
        // same normalization applies (the Piet shape).
        var source = $$"""
            using Esolang.Brainfuck;
            namespace Demo;
            public static partial class Sample
            {
                [GenerateBrainfuckMethod("{{Echo}}")]
                public static partial string M(string input);
            }
            """;
        await Assert.That(await RunAndInvoke(source, args: [null])).IsEqualTo("");
        await Assert.That(await RunAndInvoke(source, args: ["A"])).IsEqualTo("A");
    }

    [Test]
    public async Task NullableStringInput_UnusedAndEnumerableShapes()
    {
        var source = Wrap($$"""
            [GenerateBrainfuckMethod("{{PrintA}}")]
            public static partial string Print(string? input);

            [GenerateBrainfuckMethod("{{Echo}}")]
            public static partial IEnumerable<byte> EchoBytes(string? input);
            """);
        var (output, diagnostics, _) = Run(source);
        await AssertNoErrors(output, diagnostics);
        // BF0009 (Hidden) still fires for the unused nullable input.
        await Assert.That(diagnostics.Select(static d => d.Id)).Contains("BF0009");
        await Assert.That((string?)await Invoke(output, "Print", [null])).IsEqualTo("A");
        var bytes = (IEnumerable<byte>)(await Invoke(output, "EchoBytes", [null]))!;
        await Assert.That(bytes.ToArray()).IsEquivalentTo(new byte[] { 0 });
    }

    [Test]
    public async Task NullableStringDuplicates_ReportLikeOtherDuplicates()
    {
        (string Declaration, string Expected)[] cases =
        [
            // Same input kind twice: BF0004, as in Piet (PT0004).
            ("public static partial string M(string input, string? extra);", "BF0004"),
            ("public static partial string M(string? first, string? second);", "BF0004"),
            // A different explicit input kind plus string?: BF0005,
            // the mixed-input-combination diagnostic.
            ("public static partial string M(TextReader input, string? extra);", "BF0005"),
            ("public static partial string M(PipeReader input, string? extra);", "BF0005"),
            ("public static partial string M(string? extra, TextReader input);", "BF0005"),
            ("public static partial string M(string? extra, string input);", "BF0004"),
            ("public static partial string M(string? extra, PipeReader input);", "BF0005"),
            // Ref-kind string? is rejected like any ref-kind
            // parameter, never normalized into an input.
            ("public static partial string M(ref string? input);", "BF0005"),
            ("public static partial string M(out string? input);", "BF0005"),
            ("public static partial string M(in string? input);", "BF0005"),
            // string? next to an unsupported parameter stays an
            // unsupported-parameter error, not a silent binding.
            ("public static partial string M(int value, string? input);", "BF0003"),
            ("public static partial string M(string? input, int value);", "BF0003"),
        ];
        foreach (var (declaration, expected) in cases)
        {
            var (output, diagnostics, _) = Run(Wrap($$"""
                [GenerateBrainfuckMethod("{{Echo}}")]
                {{declaration}}
                """));
            await Assert.That(diagnostics.Select(static d => d.Id)).Contains(expected)
                .Because(declaration + ": " +
                    string.Join("\n", diagnostics.Select(static d => d.ToString())));
            // The error stub still compiles.
            await Assert.That(output.GetDiagnostics()
                    .Where(static d => d.Severity == DiagnosticSeverity.Error)
                    .Select(static d => d.ToString()))
                .IsEmpty().Because(declaration);
        }
    }

    [Test]
    public async Task NullableStringMixedWithUnsupported_ReportsUnsupportedParameter()
    {
        // BF0003 must point at the int parameter, not at the valid
        // string? input that precedes it.
        var (_, diagnostics, _) = Run(Wrap($$"""
            [GenerateBrainfuckMethod("{{Echo}}")]
            public static partial string M(string? input, int value);
            """));
        var diagnostic = diagnostics.First(static d => d.Id == "BF0003");
        await Assert.That(diagnostic.GetMessage()).Contains("int");
        await Assert.That(diagnostic.GetMessage()).DoesNotContain("string?");
    }

    [Test]
    public async Task SourceSelectionDiagnostics()
    {
        (string Body, string Expected)[] cases =
        [
            // BF0001: neither, null/blank SourcePath, null/empty inline.
            ("[GenerateBrainfuckMethod]\npublic static partial string M();", "BF0001"),
            ("[GenerateBrainfuckMethod(SourcePath = null)]\npublic static partial string M();", "BF0001"),
            ("[GenerateBrainfuckMethod(SourcePath = \"  \")]\npublic static partial string M();", "BF0001"),
            ("[GenerateBrainfuckMethod(null)]\npublic static partial string M();", "BF0001"),
            ("[GenerateBrainfuckMethod(\"\")]\npublic static partial string M();", "BF0001"),
            // A null/blank second source is BF0001, not BF0014:
            // the null/blank check runs before the both-specified
            // check, as in the Whitespace generator.
            ($"[GenerateBrainfuckMethod(\"{PrintA}\", SourcePath = null)]\npublic static partial string M();", "BF0001"),
            ($"[GenerateBrainfuckMethod(\"{PrintA}\", SourcePath = \"  \")]\npublic static partial string M();", "BF0001"),
            ("[GenerateBrainfuckMethod(null, SourcePath = \"program.bf\")]\npublic static partial string M();", "BF0001"),
            // BF0014: inline source and SourcePath together (the
            // conflicting-specification diagnostic, as WS0017).
            ($"[GenerateBrainfuckMethod(\"{PrintA}\", SourcePath = \"program.bf\")]\npublic static partial string M();", "BF0014"),
            // BF0015: SourcePath matches no AdditionalFiles entry.
            ("[GenerateBrainfuckMethod(SourcePath = \"missing.bf\")]\npublic static partial string M();", "BF0015"),
        ];
        foreach (var (body, expected) in cases)
        {
            var (output, diagnostics, _) = Run(Wrap(body));
            await Assert.That(diagnostics.Select(static d => d.Id)).Contains(expected)
                .Because(body + ": " +
                    string.Join("\n", diagnostics.Select(static d => d.ToString())));
            await Assert.That(output.GetDiagnostics()
                    .Where(static d => d.Severity == DiagnosticSeverity.Error)
                    .Select(static d => d.ToString()))
                .IsEmpty().Because(body);
        }
    }

    [Test]
    public async Task SourcePathNotFound_ErrorStubEscapesPath()
    {
        // Backslashes and quotes in SourcePath ride into the
        // BF0015 error stub message; the stub must still compile.
        foreach (var body in new[]
                 {
                     "[GenerateBrainfuckMethod(SourcePath = \"samples\\\\missing.bf\")]\npublic static partial string M();",
                     "[GenerateBrainfuckMethod(SourcePath = \"a\\\"b.bf\")]\npublic static partial string M();",
                 })
        {
            var (output, diagnostics, _) = Run(Wrap(body));
            await Assert.That(diagnostics.Select(static d => d.Id)).Contains("BF0015")
                .Because(body);
            await Assert.That(output.GetDiagnostics()
                    .Where(static d => d.Severity == DiagnosticSeverity.Error)
                    .Select(static d => d.ToString()))
                .IsEmpty().Because(body);
        }

        // A whitespace-only inline source is a valid comment-only
        // program, not BF0001 (only empty inline source is).
        await Assert.That(await RunAndInvoke(Wrap("""
            [GenerateBrainfuckMethod("   ")]
            public static partial string M();
            """))).IsEqualTo("");
    }

    [Test]
    public async Task SourcePathResolution()
    {
        static string Source(string sourcePath) => Wrap($$"""
            [GenerateBrainfuckMethod(SourcePath = "{{sourcePath}}")]
            public static partial string M();
            """);
        static TestAdditionalText File(string path, string? text) => new(path, text);

        // Exact match, path-suffix match, and the ".bf.txt"
        // intermediate suffix (program.bf -> program.bf.bf.txt) are
        // unambiguous.
        await Assert.That(await RunAndInvoke(
            Source("dir/program.bf"), files: [File("dir/program.bf", PrintA)])).IsEqualTo("A");
        await Assert.That(await RunAndInvoke(
            Source("program.bf"), files: [File("/home/user/program.bf", PrintA)])).IsEqualTo("A");
        await Assert.That(await RunAndInvoke(
            Source("program.bf"), files: [File("program.bf.bf.txt", PrintA)])).IsEqualTo("A");
        // Case and directory separators are normalized.
        await Assert.That(await RunAndInvoke(
            Source(@"DIR\\Program.BF"), files: [File("dir/program.bf", PrintA)])).IsEqualTo("A");
        // A null-text file and a non-matching file are skipped, and a
        // worse-ranked candidate after an exact match is ignored.
        await Assert.That(await RunAndInvoke(
            Source("program.bf"),
            files:
            [
                File("program.bf", null),
                File("other.bf", PrintB),
                File("program.bf", PrintA),
                File("/elsewhere/program.bf", PrintB),
            ])).IsEqualTo("A");
        // An empty file is a valid empty program.
        await Assert.That(await RunAndInvoke(
            Source("program.bf"), files: [File("program.bf", "")])).IsEqualTo("");
        // The same file listed twice is one candidate, not ambiguous.
        var (_, duplicateDiagnostics, _) = Run(
            Source("program.bf"),
            [File("/a/program.bf", PrintA), File("/a/program.bf", PrintA)]);
        await Assert.That(duplicateDiagnostics.Select(static d => d.Id))
            .DoesNotContain("BF0016");

        // File-name-only match: BF0016 even for a single candidate.
        var (output, diagnostics, _) = Run(
            Source("dir/program.bf"), [File("/elsewhere/program.bf", PrintA)]);
        await Assert.That(diagnostics.Select(static d => d.Id)).Contains("BF0016");
        await Assert.That((string?)await Invoke(output, "M")).IsEqualTo("A");

        // Two suffix candidates tie: BF0016, first candidate wins.
        (output, diagnostics, _) = Run(
            Source("program.bf"),
            [File("/a/program.bf", PrintA), File("/b/program.bf", PrintB)]);
        await Assert.That(diagnostics.Select(static d => d.Id)).Contains("BF0016");
        await Assert.That((string?)await Invoke(output, "M")).IsEqualTo("A");

        // "./" and leading "/" segments normalize away, so these
        // match exactly instead of warning BF0016.
        var (dotOutput, dotDiagnostics, _) = Run(
            Source("./dir/program.bf"), [File("dir/program.bf", PrintA)]);
        await Assert.That(dotDiagnostics.Select(static d => d.Id))
            .DoesNotContain("BF0016");
        await Assert.That((string?)await Invoke(dotOutput, "M")).IsEqualTo("A");
        await Assert.That(await RunAndInvoke(
            Source("/dir/program.bf"), files: [File("dir/program.bf", PrintA)])).IsEqualTo("A");
        // A worse-ranked candidate before an exact match is
        // discarded, not ambiguous.
        var (rankOutput, rankDiagnostics, _) = Run(
            Source("program.bf"),
            [File("/elsewhere/program.bf", PrintB), File("program.bf", PrintA)]);
        await Assert.That(rankDiagnostics.Select(static d => d.Id))
            .DoesNotContain("BF0016");
        await Assert.That((string?)await Invoke(rankOutput, "M")).IsEqualTo("A");
        // A directly added AdditionalFiles entry literally named
        // "*.bf.txt" is addressable by its full name, and the
        // stripped form still resolves the same file.
        await Assert.That(await RunAndInvoke(
            Source("program.bf.txt"), files: [File("program.bf.txt", PrintA)])).IsEqualTo("A");
        await Assert.That(await RunAndInvoke(
            Source("program"), files: [File("program.bf.txt", PrintA)])).IsEqualTo("A");

        // A SourcePath that normalizes to empty ("." / "/") names
        // no file, and a stripped ".bf.txt" form that is empty or
        // ends in "/" must not match it or anything else.
        foreach (var (path, files) in new (string, TestAdditionalText[])[]
                 {
                     (".", [File(".bf.txt", PrintA)]),
                     ("/", [File("dir/.bf.txt", PrintA)]),
                     ("program.bf", [File("dir/.bf.txt", PrintA)]),
                 })
        {
            var (_, emptyDiagnostics, _) = Run(Source(path), files);
            await Assert.That(emptyDiagnostics.Select(static d => d.Id)).Contains("BF0015")
                .Because(path);
        }

        // Logical path metadata wins over the physical path.
        await Assert.That(await RunAndInvoke(
            Source("program.bf"),
            files: [File("/tmp/intermediate.bf.txt", PrintA)],
            optionsProvider: LogicalPaths(("/tmp/intermediate.bf.txt", "program.bf"))))
            .IsEqualTo("A");
        // A blank logical path falls back to the physical path.
        await Assert.That(await RunAndInvoke(
            Source("program.bf"),
            files: [File("program.bf", PrintA)],
            optionsProvider: LogicalPaths(("program.bf", "  "))))
            .IsEqualTo("A");
        // Distinct physical files sharing one logical path stay
        // distinct candidates and are named in the warning.
        (output, diagnostics, _) = Run(
            Source("program.bf"),
            [File("/a/copy.bf.txt", PrintA), File("/b/copy.bf.txt", PrintB)],
            LogicalPaths(("/a/copy.bf.txt", "program.bf"), ("/b/copy.bf.txt", "program.bf")));
        await Assert.That(diagnostics.Select(static d => d.Id)).Contains("BF0016");
        var warning = diagnostics.First(static d => d.Id == "BF0016");
        await Assert.That(warning.GetMessage()).Contains("a/copy.bf.txt");
        await Assert.That((string?)await Invoke(output, "M")).IsEqualTo("A");
    }

    [Test]
    public async Task SourcePath_AlphabetSettingsStillApply()
    {
        static TestAdditionalText File(string path, string text) => new(path, text);
        const string ookPrintOne = "Ook. Ook. Ook! Ook.";

        // Predefined Syntax on the method.
        await Assert.That(await RunAndInvoke(
            Wrap("""
                [GenerateBrainfuckMethod(SourcePath = "program.bf", Syntax = BrainfuckSyntax.Ook)]
                public static partial string M();
                """),
            files: [File("program.bf", ookPrintOne)])).IsEqualTo("\u0001");
        // Shared defaults on the containing type.
        await Assert.That(await RunAndInvoke(
            $$"""
            {{Header}}
            namespace Demo;
            [BrainfuckDefaults(Syntax = BrainfuckSyntax.Ook)]
            public static partial class Sample
            {
                [GenerateBrainfuckMethod(SourcePath = "program.bf")]
                public static partial string M();
            }
            """,
            files: [File("program.bf", ookPrintOne)])).IsEqualTo("\u0001");
        // Legacy token fields on the method.
        await Assert.That(await RunAndInvoke(
            Wrap("""
                [GenerateBrainfuckMethod(SourcePath = "program.bf", IncrementCurrent = "A", Output = "B")]
                public static partial string M();
                """),
            files: [File("program.bf", "AB")])).IsEqualTo("\u0001");
        // Custom alphabet on the method.
        await Assert.That(await RunAndInvoke(
            Wrap("""
                [GenerateBrainfuckMethod(SourcePath = "program.bf", Syntax = BrainfuckSyntax.Custom,
                    IncrementPointer = "a", DecrementPointer = "b",
                    IncrementCurrent = "c", DecrementCurrent = "d",
                    Output = "e", Input = "f", Begin = "g", End = "h")]
                public static partial string M();
                """),
            files: [File("program.bf", "ce")])).IsEqualTo("\u0001");
    }

    [Test]
    public async Task SourcePath_WithNullableKeywordInput()
    {
        var source = Wrap("""
            [GenerateBrainfuckMethod(SourcePath = "echo.bf")]
            public static partial string M(string? @event);
            """);
        var files = new[] { new TestAdditionalText("echo.bf", Echo) };
        await Assert.That(await RunAndInvoke(source, args: [null], files: files)).IsEqualTo("");
        await Assert.That(await RunAndInvoke(source, args: ["Z"], files: files)).IsEqualTo("Z");
    }
}
