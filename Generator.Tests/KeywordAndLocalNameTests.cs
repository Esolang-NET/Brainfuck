using Basic.Reference.Assemblies;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Extensions.Logging;
using System.Collections.Immutable;
using System.IO.Pipelines;

namespace Esolang.Brainfuck.Generator.Tests;

// Keyword-named user identifiers and collisions between generated
// local names and user names must not produce broken generated code:
// every shape here is compiled (generator output included) and must
// have no error diagnostics.
public sealed class KeywordAndLocalNameTests
{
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

    static (Compilation Output, ImmutableArray<Diagnostic> Diagnostics) Run(string source)
    {
        // Define the symbol a real .NET build defines, so the
        // generated #if branches (await using) are compiled too.
        var parseOptions = new CSharpParseOptions(
            LanguageVersion.CSharp12,
#if NET
            preprocessorSymbols: ["NETCOREAPP3_0_OR_GREATER"]);
#else
            preprocessorSymbols: []);
#endif
        var compilation = CSharpCompilation.Create(
            "KeywordAndLocalNameTests",
            [CSharpSyntaxTree.ParseText(source, parseOptions)],
            References,
            new CSharpCompilationOptions(
                OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            [new MethodGenerator().AsSourceGenerator()],
            parseOptions: parseOptions);
        driver = driver.RunGeneratorsAndUpdateCompilation(
            compilation, out var output, out var diagnostics);
        return (output, diagnostics);
    }

    static async Task AssertCompiles(string source, bool expectGeneratorError = false)
    {
        var (output, diagnostics) = Run(source);
        var generatorErrors = diagnostics
            .Where(static d => d.Severity == DiagnosticSeverity.Error)
            .Select(static d => d.ToString())
            .ToArray();
        await Assert.That(generatorErrors.Length > 0).IsEqualTo(expectGeneratorError).Because(string.Join("\n", generatorErrors));
        var errors = output.GetDiagnostics()
            .Where(static d => d.Severity == DiagnosticSeverity.Error)
            .Select(static d => d.ToString())
            .ToArray();
        await Assert.That(errors).IsEmpty()
            .Because("generated code must compile for keyword names and local-name collisions");
        using var stream = new MemoryStream();
        await Assert.That(output.Emit(stream).Success).IsTrue();
    }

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

    [Test]
    public Task KeywordNames_SuccessPathCompiles()
        => AssertCompiles(Header + """
            namespace @event.@namespace
            {
                public partial class @class
                {
                    // No input/output command: the parameter name
                    // appears only in the generated signature, which
                    // this generator emits. References to
                    // input/logger parameters in the body come from
                    // the shared binder's expressions and are
                    // covered there.
                    [GenerateBrainfuckMethod("+")]
                    public static partial string @event(string @class);

                    [GenerateBrainfuckMethod("+.")]
                    public static partial string @string<@event>() where @event : class;

                    // Contextual keywords are escaped too, so the
                    // generated declaration cannot be misparsed.
                    [GenerateBrainfuckMethod("+")]
                    public static partial string record(string value);

                    // Contextual-keyword type parameter names are
                    // not escaped by EscapeKeywordIdentifiers and
                    // would be misparsed as modifiers.
                    [GenerateBrainfuckMethod("+.")]
                    public static partial string Contextual<@partial, @async>()
                        where @partial : class where @async : @partial;
                }


                public partial class Outer
                {
                    public partial struct @struct
                    {
                        [GenerateBrainfuckMethod("+.")]
                        public partial string Run();
                    }
                }

                public partial class @file
                {
                    [GenerateBrainfuckMethod("+.")]
                    public partial string Run();
                }

                public partial record @record
                {
                    [GenerateBrainfuckMethod("+.")]
                    public partial string Run();
                }

                public partial class Constrained<@event> where @event : @class
                {
                    [GenerateBrainfuckMethod("+.")]
                    public partial string Run();
                }

                public partial class Contextual<@scoped>
                {
                    [GenerateBrainfuckMethod("+.")]
                    public partial string Run();
                }
            }

            namespace @global
            {
                public partial class Sample
                {
                    [GenerateBrainfuckMethod("+.")]
                    public static partial string Run();

                    [GenerateBrainfuckMethod("+.")]
                    public static partial System.Collections.Generic.IAsyncEnumerable<byte> Stream(
                        System.Threading.CancellationToken @event);
                }
            }
            """);

    [Test]
    public Task KeywordNames_ErrorStubCompiles()
        => AssertCompiles(Header + """
            namespace @event.@namespace
            {
                public partial class @class
                {
                    [GenerateBrainfuckMethod("+.")]
                    public static partial double @event(string @class, ILogger @object);

                    [GenerateBrainfuckMethod("+.")]
                    public static partial double @string<@event>() where @event : class;

                    [GenerateBrainfuckMethod("+.")]
                    public static partial double Params(params string[] @class);

                    [GenerateBrainfuckMethod("+.")]
                    public static partial double RefKinds(in int @event, ref int @object, out int @string);

                    [GenerateBrainfuckMethod("+.")]
                    public static partial double Scoped<@scoped>(@scoped value);

                    [GenerateBrainfuckMethod("+.")]
                    public static partial @async Async<@async>();

                    [GenerateBrainfuckMethod("+.")]
                    public static partial @partial Partial<@partial>();
                }
            }
            """, expectGeneratorError: true);

    [Test]
    public Task GeneratedLocals_DoNotCollideWithParameterNames()
        => AssertCompiles(Header + """
            namespace Demo;
            public static partial class Sample
            {
                [GenerateBrainfuckMethod(",.")]
                public static partial string Stack(string stack);

                [GenerateBrainfuckMethod(",.")]
                public static partial string StackIndex(string stackIndex);

                [GenerateBrainfuckMethod("+.")]
                public static partial void OutputPipe(TextWriter outputPipe);

                [GenerateBrainfuckMethod("+.")]
                public static partial void PipeWriterLocal(TextWriter pipeWriter);

                [GenerateBrainfuckMethod(",.")]
                public static partial string PipeReaderLocal(string pipeReader);

                [GenerateBrainfuckMethod(",.")]
                public static partial string InputPipe(string inputPipe);

                [GenerateBrainfuckMethod(",.")]
                public static partial string Bytes(string bytes);

                [GenerateBrainfuckMethod(",.")]
                public static partial Task<string> Text(TextReader text);

                [GenerateBrainfuckMethod("+.")]
                public static partial Task<string> Stream(CancellationToken stream);

                [GenerateBrainfuckMethod("+.")]
                public static partial Task<string> Reader(CancellationToken reader);

                [GenerateBrainfuckMethod("+.")]
                public static partial Task<string> ReturnString(CancellationToken returnString);

                [GenerateBrainfuckMethod("+.")]
                public static partial string ResultArray(CancellationToken resultArray);

                [GenerateBrainfuckMethod("+.")]
                public static partial string OutputResult(CancellationToken outputResult);

                [GenerateBrainfuckMethod("+.")]
                public static partial Task OutputText(TextWriter outputText);

                [GenerateBrainfuckMethod("+-.")]
                public static partial string Value(CancellationToken value);

                [GenerateBrainfuckMethod(",.")]
                public static partial Task<string> AsyncBytes(string bytes);

                [GenerateBrainfuckMethod(",.")]
                public static partial string SyncText(TextReader text);

                [GenerateBrainfuckMethod(",.")]
                public static partial string Result(string input, CancellationToken result);

                [GenerateBrainfuckMethod(",.")]
                public static partial string InputBuffer(string input, CancellationToken __bfInputBuffer);

                [GenerateBrainfuckMethod(",.")]
                public static partial string InputExhausted(string input, CancellationToken __bfInputExhausted);

                [GenerateBrainfuckMethod(",.")]
                public static partial string PipeReaderCapture(PipeReader __bfPipeReader);

                [GenerateBrainfuckMethod("+.")]
                public static partial void PipeWriterCapture(PipeWriter __bfPipeWriter);

                [GenerateBrainfuckMethod(",.")]
                public static partial string PipeReaderValue(string input, CancellationToken __bfPipeReaderValue);

                [GenerateBrainfuckMethod(",.")]
                public static partial string PipeReaderAdvance(string input, CancellationToken __bfPipeReaderAdvance);

                [GenerateBrainfuckMethod("+.")]
                public static partial string PipeWriterValue(CancellationToken __bfPipeWriterValue);

                [GenerateBrainfuckMethod("+.")]
                public static partial string AsMemoryLocal(CancellationToken AsMemory);

                [GenerateBrainfuckMethod("+.")]
                public static partial string Self(CancellationToken self);

                // The sync nullable and async nullable return
                // templates declare the same locals separately.
                [GenerateBrainfuckMethod("+.")]
                public static partial string? NullableReturnString(CancellationToken returnString);

                [GenerateBrainfuckMethod("+.")]
                public static partial Task<string?> NullableStream(CancellationToken stream);

                // Both the base name and the first prefixed form are
                // taken, so the prefix must grow again.
                [GenerateBrainfuckMethod(",.")]
                public static partial string DoubleCollision(string stack, CancellationToken __bf_stack);
            }
            """);

    [Test]
    public Task GeneratedLocals_DoNotCollideWithTypeParameterOrMemberNames()
        => AssertCompiles(Header + """
            namespace Demo;
            public partial class Generic<stack>
            {
                [GenerateBrainfuckMethod("+.")]
                public partial string Run<stackIndex>();
            }

            public partial class LoggerShadow
            {
                private readonly ILogger stack = null!;

                [GenerateBrainfuckMethod("+.")]
                public partial string Run();
            }

            public partial class LoggerShadowIndex
            {
                private readonly ILogger stackIndex = null!;

                [GenerateBrainfuckMethod("+.")]
                public partial string Run();
            }

            public partial class LoggerBase
            {
                protected readonly ILogger stack = null!;
            }

            public partial class LoggerDerived : LoggerBase
            {
                [GenerateBrainfuckMethod("+.")]
                public partial string Run();
            }

            public partial class PrimaryConstructorLogger(ILogger stack)
            {
                [GenerateBrainfuckMethod("+.")]
                public partial string Run();
            }

            public partial class SystemMember
            {
                private int System;

                [GenerateBrainfuckMethod("+.")]
                public partial Task<string> Generated();

                [GenerateBrainfuckMethod("+.")]
                public partial Task<string?> GeneratedNullable();
            }

            public partial class OuterGeneric<stack>
            {
                public partial class Inner
                {
                    [GenerateBrainfuckMethod("+.")]
                    public partial string Run();
                }
            }

            public partial class stack
            {
                [GenerateBrainfuckMethod("+.")]
                public partial string Run();
            }

            public static partial class SystemTypeParameter
            {
                [GenerateBrainfuckMethod("+.")]
                public static partial Task<string> Generated<System>();
            }
            """);

    [Test]
    public async Task GeneratedLocals_KeepUsualNamesWhenNothingCollides()
    {
        var (output, _) = Run(Header + """
            namespace Demo;
            public static partial class Sample
            {
                [GenerateBrainfuckMethod("+.")]
                public static partial string Run();
            }
            """);
        var generated = string.Join(
            "\n",
            output.SyntaxTrees
                .Where(static tree => tree.FilePath.EndsWith(".g.cs"))
                .Select(static tree => tree.ToString()));
        await Assert.That(generated).Contains("var stack =");
        await Assert.That(generated).DoesNotContain("__bf_stack");
    }

    // The shared binder returns the raw token name in Abstractions
    // 4.1.1 and the escaped form (@event) for keyword names from
    // the next release; the [EnumeratorCancellation] placement must
    // match either form or the token from GetAsyncEnumerator is
    // silently unconsumed (CS8425).
    [Test]
    public async Task KeywordCancellationToken_AsyncEnumerable_GetsEnumeratorCancellation()
    {
        var (output, _) = Run(Header + """
            namespace Demo;
            public static partial class Sample
            {
                [GenerateBrainfuckMethod("+.")]
                public static partial IAsyncEnumerable<byte> Stream(CancellationToken @event);
            }
            """);
        var generated = string.Join(
            "\n",
            output.SyntaxTrees
                .Where(static tree => tree.FilePath.EndsWith(".g.cs"))
                .Select(static tree => tree.ToString()));
        await Assert.That(generated)
            .Contains("[global::System.Runtime.CompilerServices.EnumeratorCancellation]");
        await Assert.That(output.GetDiagnostics()
            .Where(static d => d.Id == "CS8425")).IsEmpty();
        await Assert.That(output.GetDiagnostics()
            .Where(static d => d.Severity == DiagnosticSeverity.Error)).IsEmpty();
    }

    [Test]
    public async Task MatchesBinderName_AcceptsRawAndEscapedForms()
    {
        await Assert.That(Utils.MatchesBinderName("event", "event")).IsTrue();
        await Assert.That(Utils.MatchesBinderName("event", "@event")).IsTrue();
        await Assert.That(Utils.MatchesBinderName("record", "@record")).IsTrue();
        await Assert.That(Utils.MatchesBinderName("token", "token")).IsTrue();
        await Assert.That(Utils.MatchesBinderName("token", "@token")).IsTrue();
        await Assert.That(Utils.MatchesBinderName("token", "@@token")).IsFalse();
        await Assert.That(Utils.MatchesBinderName("event", "object")).IsFalse();
        await Assert.That(Utils.MatchesBinderName("event", null)).IsFalse();
    }
}
