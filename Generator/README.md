# Esolang.Brainfuck.Generator

Brainfuck source generator for .NET.

## Install

```bash
dotnet add package Esolang.Brainfuck.Generator
```

## Usage

Use `GenerateBrainfuckMethodAttribute` on a `partial` method.

```cs
using Esolang.Brainfuck;
using System;

Console.WriteLine(Program.SampleMethod1());

static partial class Program
{
    [GenerateBrainfuckMethod("++++++[>++++++++<-]++++++++++[>.+<-]")]
    public static partial string? SampleMethod1();
}

// output:
// 0123456789
```

The top-level statements are the entry point; the generated method lives on the
`static partial class Program` declaration below them, which merges with the
`Program` class the compiler generates for the top-level statements. The same
shape is used by the runnable sample in
`samples/Generator.UseConsole/Esolang.Brainfuck.Generator.UseConsole.cs`.

## Features

- Determines whether input/output interfaces are required from the source.
- Supports synchronous and asynchronous method signatures.
- Supports string, `System.IO.TextReader`/`System.IO.TextWriter`, and `System.IO.Pipelines` based input/output patterns.

## Supported Method Signatures

| Category | Supported types |
| --- | --- |
| Input parameter | `string`, `System.IO.Pipelines.PipeReader`, `System.IO.TextReader` |
| Output parameter | `System.IO.Pipelines.PipeWriter`, `System.IO.TextWriter` |
| Return type | `void`, `int`, `string`, `string?`, `System.Threading.Tasks.Task`, `System.Threading.Tasks.Task<int>`, `System.Threading.Tasks.Task<string>`, `System.Threading.Tasks.Task<string?>`, `System.Threading.Tasks.ValueTask`, `System.Threading.Tasks.ValueTask<int>`, `System.Threading.Tasks.ValueTask<string>`, `System.Threading.Tasks.ValueTask<string?>`, `System.Collections.Generic.IEnumerable<byte>`, `System.Collections.Generic.IAsyncEnumerable<byte>` |
| Other parameter | `System.Threading.CancellationToken`, `Microsoft.Extensions.Logging.ILogger`, `Microsoft.Extensions.Logging.ILogger<T>` |

Reader input (`TextReader` / `PipeReader`) and output-sink (`TextWriter` / `PipeWriter`) parameters may also be declared in nullable form (`TextReader?`, `PipeWriter?`, and so on). Passing an actual `null` reader/writer is treated as `TextReader.Null` / `TextWriter.Null` (input reads as EOF, leaving the cell unchanged; output is discarded).

Output-related signatures are allowed even when the source does not contain `.`. In that case nullable string returns (`string?` / `Task<string?>` / `ValueTask<string?>`) produce `null`, non-nullable string returns (`string` / `Task<string>` / `ValueTask<string>`) produce the empty string, byte-sequence returns complete without values, and output parameters (`PipeWriter`/`TextWriter`) are simply left unused.

Exit-code signatures (`int` / `Task<int>` / `ValueTask<int>`) are also supported and currently return `0` for normal Brainfuck completion.

## Signature Patterns

The generator accepts one input source, one output destination, and an optional `CancellationToken`.

The patterns below show only the generated-method declarations; they can live on any `partial` class (here `BrainfuckSample`), or on `static partial class Program` below top-level statements as in the usage example above.

### 1. Return string directly

```cs
using Esolang.Brainfuck;

partial class BrainfuckSample
{
    [GenerateBrainfuckMethod("++++++[>++++++++<-]++++++++++[>.+<-]")]
    public static partial string? Digits();
}
```

Use when the Brainfuck source outputs bytes and you want the result as a string.

### 2. Async return (`Task<string?>` / `ValueTask<string?>`)

```cs
using Esolang.Brainfuck;
using System.Threading.Tasks;

partial class BrainfuckSample
{
    [GenerateBrainfuckMethod("1+++++++++[>++++++++>+++++++++++>+++++<<<-]>.>++.+++++++..+++.>-.------------.<++++++++.--------.+++.------.--------.>+.")]
    public static partial Task<string?> HelloWorldAsync();

    [GenerateBrainfuckMethod("++++++[>++++++++<-]++++++++++[>.+<-]")]
    public static partial ValueTask<string?> DigitsValueTaskAsync();
}
```

Use when the caller wants async-compatible signatures.

### 3. Input from `string`

```cs
using Esolang.Brainfuck;

partial class BrainfuckSample
{
    [GenerateBrainfuckMethod(",.")]
    public static partial string? ReadOneChar(string input);
}
```

Use when input is already in memory as text.

### 4. Input from `PipeReader`

```cs
using Esolang.Brainfuck;
using System.IO.Pipelines;
using System.Threading;
using System.Threading.Tasks;

partial class BrainfuckSample
{
    [GenerateBrainfuckMethod(",.")]
    public static partial Task<string?> ReadOneCharFromPipeAsync(PipeReader input, CancellationToken cancellationToken = default);
}
```

Use when input comes from a stream/pipeline (network, process, etc.).

### 5. Output to `PipeWriter`

```cs
using Esolang.Brainfuck;
using System.IO.Pipelines;
using System.Threading;
using System.Threading.Tasks;

partial class BrainfuckSample
{
    [GenerateBrainfuckMethod("++++++[>++++++++<-]++++++++++[>.+<-]")]
    public static partial Task WriteDigitsToPipeAsync(PipeWriter output, CancellationToken cancellationToken = default);
}
```

Use when you want to push output bytes to a pipeline sink instead of returning a string.

### 6. Input from `TextReader` / Output to `TextWriter`

```cs
using Esolang.Brainfuck;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

partial class BrainfuckSample
{
    [GenerateBrainfuckMethod(",.")]
    public static partial Task<string?> ReadOneCharFromTextReaderAsync(TextReader input, CancellationToken cancellationToken = default);

    [GenerateBrainfuckMethod("++++++[>++++++++<-]++++++++++[>.+<-]")]
    public static partial Task WriteDigitsToTextWriterAsync(TextWriter output, CancellationToken cancellationToken = default);
}
```

Use when your caller is already based on text-oriented reader/writer abstractions.

### 7. Byte sequence return

```cs
using Esolang.Brainfuck;

partial class BrainfuckSample
{
    [GenerateBrainfuckMethod("+++++.")]
    public static partial System.Collections.Generic.IEnumerable<byte> GetBytes();

    [GenerateBrainfuckMethod("+++++.")]
    public static partial System.Collections.Generic.IAsyncEnumerable<byte> GetBytesAsync();
}
```

Use when the consumer needs raw bytes and controls text decoding.

## Combination Rules

- Do not combine a string return (`string` / `string?` / `Task<string>` / `Task<string?>` / `ValueTask<string>` / `ValueTask<string?>`) with an output parameter (`PipeWriter` or `TextWriter`).
- Do not combine `IEnumerable<byte>` / `IAsyncEnumerable<byte>` returns with an output parameter (`PipeWriter` or `TextWriter`).
- Do not combine input sources in the same method. Choose one of: `string`, `PipeReader`, `TextReader`.
- Use at most one output sink parameter. Choose one of: `PipeWriter`, `TextWriter`.
- Use at most one `CancellationToken`.
- Use at most one logger parameter (`ILogger` / `ILogger<T>`); see Logger Support below for the other places a logger can come from.
- If source contains `,`, one input parameter (`string`, `PipeReader`, or `TextReader`) is required.
- If source contains `.`, one output target is required: a string return (`string` / `string?` / `Task<string>` / `Task<string?>` / `ValueTask<string>` / `ValueTask<string?>`), `IEnumerable<byte>`, `IAsyncEnumerable<byte>`, `PipeWriter`, or `TextWriter`.
- If source does not contain `.`, output-related signatures are still valid and produce no output; an unused `PipeWriter`/`TextWriter` parameter produces BF0012 (Hidden).
- If source does not contain `,`, input parameters are still accepted but produce BF0009 (Hidden).

## UseConsole Sample Run

You can run the sample project that includes all main signature patterns:

```bash
dotnet run --project samples/Generator.UseConsole/Esolang.Brainfuck.Generator.UseConsole.csproj --framework net11.0
```

Current sample methods in `samples/Generator.UseConsole/Esolang.Brainfuck.Generator.UseConsole.cs` include:

- `Task<string?>` return pattern.
- `ValueTask<string?>` return pattern.
- `string?` return pattern.
- `IEnumerable<byte>` / `IAsyncEnumerable<byte>` return pattern.
- `string` input pattern.
- `PipeReader` input pattern.
- `TextReader` input pattern.
- `PipeWriter` output pattern.
- `TextWriter` output pattern.
- Custom Brainfuck token mapping pattern.

Example output:

```text
SampleMethod1: 0123456789
SampleMethod2: Hello, world!
SampleMethod6: 0123456789
SampleMethod7: 0123456789
SampleMethod8: 0123456789
SampleMethod9: 0123456789
SampleMethod3: A
SampleMethod10: B
SampleMethod4: Z
SampleMethod11: 0123456789
SampleMethod5: 0123456789
```

## Logger Support

The generator automatically detects and injects logging support if an `ILogger` or `ILogger<T>` is available. It searches in the following order:

1. **Method Parameters**: If a parameter of type `ILogger` or `ILogger<T>` is declared, it is used directly.
2. **Class Fields**: If no method parameter is provided, the generator searches for a field of type `ILogger` or `ILogger<T>` within the containing class (including accessible fields in base classes).
3. **Primary Constructor Parameters**: If no method parameter or field is found and the generated method is an instance method, a primary constructor parameter of type `ILogger` or `ILogger<T>` on the containing class is used. Parameters of an ordinary (non-primary) constructor are not detected.

When a logger is detected, the generated code will emit `Trace` level logs for each Brainfuck command execution, including the instruction pointer (IP), command, data pointer, and the value at the data pointer.

**Example** (requires a reference to `Microsoft.Extensions.Logging.Abstractions`):
```csharp
using Esolang.Brainfuck;
using Microsoft.Extensions.Logging;

public partial class MyBrainfuck(ILogger<MyBrainfuck> logger)
{
    [GenerateBrainfuckMethod("+++")]
    public partial void Run(); // 'logger' from primary constructor will be used
}
```

## Execution Limits and State (By Design)

A generated method embeds a Brainfuck program chosen by the developer at
compile time. That is a different trust boundary from the Processor, the
MCP server, and the CLI `step` subcommand, which execute a program supplied
at runtime and therefore bound and observe it. The generated runtime is
intentionally not part of that machinery:

- No step counting, no `MaxSteps`, and no `StepEvent`: the program is
  emitted as straight-line code with loops, with no runtime step counter
  or external step reporting (the `Trace` log's instruction index is a
  compile-time constant per command site, not a counted step).
- No resource limits or gates: the tape grows as needed and output is
  unbounded, exactly like ordinary code the developer wrote.
- No state capture, resumption, or state token: the tape and data pointer
  are local variables of the generated method, so the machine state cannot
  be observed, serialized, or resumed from outside, and generated methods
  neither issue nor accept the state tokens used by the MCP tools and the
  CLI.
- The only observation point is the `ILogger` `Trace` log described above
  (instruction index, standard command character, data pointer, and cell
  value, once per non-comment command).
- A `CancellationToken` parameter is observed only at I/O awaits; a pure
  computation loop cannot be cancelled or bounded. An infinite loop in a
  generated method is a bug in the developer's own program, to be handled
  with ordinary debugging.

Semantic differences from the Processor-based hosts (Processor, MCP, CLI)
to be aware of:

- End of input leaves the current cell unchanged in generated methods.
  The Processor-based hosts instead write `'\0'` when the input is closed
  or exhausted (MCP `brainfuck_run`, bounded CLI root execution, and
  `step` with `--input-closed`, MCP `brainfuck_step` with
  `inputClosed: true`), or stop with `waiting_input` before the
  input command (`brainfuck_step` / CLI `step` without `--input-closed`).
- Comment (non-command) characters count as steps in the Processor, MCP,
  and CLI step counting; generated code has no step count and emits no
  log entry for them.

Cell wrapping (byte arithmetic), moving left at the first cell as a no-op,
and tape growth match the Processor. When a program is untrusted, needs a
step/time/output bound, or needs resumable state, run it through the
Processor (step events and the state token API) or the MCP/CLI step hosts
(state tokens issued and resumed for you) instead of embedding it with
the generator.

## Alphabets and Shared Defaults

The tokens that stand for the eight Brainfuck commands can be selected per method with `Syntax`, shared with `BrainfuckDefaults`, or given in the legacy token-field form. All three forms are supported; the legacy form is not obsolete.

```cs
using Esolang.Brainfuck;

// Predefined alphabet: the Ook! dialect.
partial class OokSample
{
    [GenerateBrainfuckMethod("Ook. Ook. Ook! Ook.", Syntax = BrainfuckSyntax.Ook)]
    public static partial string? SampleMethod();
}

// Custom alphabet: Syntax = Custom with all eight token fields,
// each non-empty and pairwise distinct (prefix tokens are allowed
// and resolved by longest match).
partial class CustomSample
{
    [GenerateBrainfuckMethod("ce", Syntax = BrainfuckSyntax.Custom,
        IncrementPointer = "a", DecrementPointer = "b",
        IncrementCurrent = "c", DecrementCurrent = "d",
        Output = "e", Input = "f", Begin = "g", End = "h")]
    public static partial string? SampleMethod();
}

// Shared defaults: every generated method in the type (including
// nested types) or assembly uses this alphabet unless it specifies
// its own.
[BrainfuckDefaults(Syntax = BrainfuckSyntax.Ook)]
partial class SharedSample
{
    [GenerateBrainfuckMethod("Ook. Ook. Ook! Ook.")]
    public static partial string? SampleMethod();
}

// Legacy form: token fields without Syntax. Omitted fields take
// the standard token, an empty field disables that command, and
// duplicate tokens keep the parser's deterministic resolution.
partial class LegacySample
{
    [GenerateBrainfuckMethod("A.", IncrementCurrent = "A")]
    public static partial string? SampleMethod();
}
```

Resolution order is method, then containing type from innermost to outermost, then assembly, then the standard alphabet (`> < + - . , [ ]`). Each scope is self-contained: tokens are never composed across scopes, so a custom alphabet requires all eight token fields in the scope that declares it. A `BrainfuckDefaults` that specifies nothing, an incomplete or invalid custom alphabet (including null or empty tokens), an undefined `Syntax` value, and token fields in `BrainfuckDefaults` without `Syntax = BrainfuckSyntax.Custom` are errors ([BF0013](Rules/BF0013.md)); a predefined `Syntax` combined with token fields in the same scope is an error ([BF0014](Rules/BF0014.md)). In a custom alphabet a null or empty token is an error, not a disabled command — disabling a command remains available through the legacy form.

The same alphabet model is available at runtime as `BrainfuckAlphabet` in the Parser package (`Esolang.Brainfuck.Parser` namespace, with `Standard`/`Ook` presets and validated `Create`); the generator emits its own internal `Esolang.Brainfuck.BrainfuckSyntax` enum so generated methods do not require a Parser package reference. When a project references both packages and imports both `Esolang.Brainfuck` and `Esolang.Brainfuck.Parser`, the unqualified name `BrainfuckSyntax` is ambiguous; qualify the runtime enum as `Esolang.Brainfuck.Parser.BrainfuckSyntax` (attribute arguments keep using the generator's enum, resolved through the `Esolang.Brainfuck` import).

## Diagnostics

| ID | Meaning |
| --- | --- |
| [BF0001](Rules/BF0001.md) | Invalid value parameter on attribute. |
| [BF0002](Rules/BF0002.md) | Unsupported return type. |
| [BF0003](Rules/BF0003.md) | Unsupported parameter type. |
| [BF0004](Rules/BF0004.md) | Duplicate unsupported parameter pattern. |
| [BF0005](Rules/BF0005.md) | Unsupported input parameter combination (`string` / `PipeReader` / `TextReader` mixed use). |
| [BF0006](Rules/BF0006.md) | Unsupported parameter and return type combination. |
| [BF0007](Rules/BF0007.md) | Source requires output interface (string return including nullable forms, byte sequence return, or `PipeWriter`/`TextWriter` parameter) (Error). |
| [BF0008](Rules/BF0008.md) | Source requires input interface (`string`/`PipeReader`/`TextReader` parameter) (Error). |
| [BF0009](Rules/BF0009.md) | Input parameter provided but source does not contain the input command (Hidden). |
| [BF0010](Rules/BF0010.md) | Language version too low (generated code requires C# 9.0 or later). |
| [BF0011](Rules/BF0011.md) | Method must be partial. |
| [BF0012](Rules/BF0012.md) | Output parameter provided but source does not contain the output command (Hidden). |
| [BF0013](Rules/BF0013.md) | Invalid alphabet specification (Error). |
| [BF0014](Rules/BF0014.md) | Conflicting specification (Error). |

## See also

- [The official Brainfuck page](https://www.muppetlabs.com/~breadbox/bf/)
