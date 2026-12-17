# Esolang.Brainfuck

[![.NET](https://github.com/Esolang-NET/Brainfuck/actions/workflows/dotnet.yml/badge.svg)](https://github.com/Esolang-NET/Brainfuck/actions/workflows/dotnet.yml)

## Quick Start (Generator)

Write Brainfuck once, call it as a C# method.

```cs
using Esolang.Brainfuck;

Console.WriteLine(Program.SampleMethod1());

static partial class Program
{
	[GenerateBrainfuckMethod("++++++[>++++++++<-]++++++++++[>.+<-]")]
	public static partial string? SampleMethod1();
}

// output:
// 0123456789
```

The top-level statements are the entry point, and the generated method lives on
the `static partial class Program` declaration below them.

As far as we know, this is the first Brainfuck source generator for .NET.

## Generator Guide

For detailed Generator signatures and patterns, see:

- [Generator README](./Generator/README.md)

### Generator Signatures

| Attribute Argument | `partial` Method Parameters (Input) | `partial` Method Return Types (Output) |
| :--- | :--- | :--- |
| `string` (Source) | `TextReader?`, `PipeReader?`, `byte[]?` | `void`, `string`, `string?`, `int`, `Task`, `ValueTask`, `IEnumerable<byte>`, `IAsyncEnumerable<byte>` |

For runnable examples, see:

- [UseConsole sample](./samples/Generator.UseConsole/Esolang.Brainfuck.Generator.UseConsole.cs)

Generated methods embed a program chosen at compile time, so by design they
have no step counting, `MaxSteps`, `StepEvent`, resource limits, or state
tokens; the tape and pointer are local variables and the only observation
point is `ILogger` `Trace` logging. End of input also differs: generated
methods leave the cell unchanged, while the Processor/MCP/CLI hosts write
`'\0'` (or stop with `waiting_input` when stepping). See
[Execution Limits and State (By Design)](./Generator/README.md#execution-limits-and-state-by-design)
in the Generator README. For bounded, observable, resumable execution of a
runtime-supplied program, use the Processor, `dotnet-brainfuck step`, or the
MCP server instead.

## Implementation Status

| Area | Status |
|---|---|
| Core Brainfuck instructions | ✅ |
| `[` `]` matching | ✅ |
| Event-based I/O | ✅ |
| `TextReader` / `PipeReader` input (Adapter) | ✅ |
| `TextWriter` / `PipeWriter` output (Adapter) | ✅ |

## Install

```bash
dotnet add package Esolang.Brainfuck.Generator
dotnet add package Esolang.Brainfuck.Parser
dotnet add package Esolang.Brainfuck.Processor
dotnet tool install -g dotnet-brainfuck
dotnet tool install -g dotnet-brainfuck-mcp
```

## Choose Package

| Want to do | Package |
| --- | --- |
| Generate C# methods from Brainfuck at compile time | Esolang.Brainfuck.Generator |
| Parse source into sequence tokens | Esolang.Brainfuck.Parser |
| Execute Brainfuck in-process (Event-based) | Esolang.Brainfuck.Processor |
| Run Brainfuck from CLI | dotnet-brainfuck |
| Run Brainfuck from AI agents (MCP) | dotnet-brainfuck-mcp |

## License

This project is licensed under the MIT License - see the [LICENSE](./LICENSE) file for details.


## NuGet

| Project | NuGet | Summary |
| --- | --- | --- |
| [dotnet-brainfuck](./Interpreter/README.md) | [![NuGet: dotnet-brainfuck](https://img.shields.io/nuget/v/dotnet-brainfuck?logo=nuget)](https://www.nuget.org/packages/dotnet-brainfuck/) | brainfuck command line utility dotnet-brainfuck command. |
| [dotnet-brainfuck-mcp](./Interpreter.Mcp/README.md) | [![NuGet: dotnet-brainfuck-mcp](https://img.shields.io/nuget/v/dotnet-brainfuck-mcp?logo=nuget)](https://www.nuget.org/packages/dotnet-brainfuck-mcp/) | brainfuck Model Context Protocol (MCP) server. |
| [Esolang.Brainfuck.Generator](./Generator/README.md) | [![NuGet: Esolang.Brainfuck.Generator](https://img.shields.io/nuget/v/Esolang.Brainfuck.Generator?logo=nuget)](https://www.nuget.org/packages/Esolang.Brainfuck.Generator/) | brainfuck method generator. |
| [Esolang.Brainfuck.Parser](./Parser/README.md) | [![NuGet: Esolang.Brainfuck.Parser](https://img.shields.io/nuget/v/Esolang.Brainfuck.Parser?logo=nuget)](https://www.nuget.org/packages/Esolang.Brainfuck.Parser/) | brainfuck source parser. |
| [Esolang.Brainfuck.Processor](./Processor/README.md) | [![NuGet: Esolang.Brainfuck.Processor](https://img.shields.io/nuget/v/Esolang.Brainfuck.Processor?logo=nuget)](https://www.nuget.org/packages/Esolang.Brainfuck.Processor/) | brainfuck processor. |

## Framework Support

| Project | Target frameworks |
| --- | --- |
| Esolang.Brainfuck.Generator | netstandard2.0 |
| Esolang.Brainfuck.Parser | netstandard2.0, netstandard2.1, net10.0, net11.0 |
| Esolang.Brainfuck.Processor | netstandard2.0, netstandard2.1, net10.0, net11.0 |
| dotnet-brainfuck | net11.0 |
| dotnet-brainfuck-mcp | net11.0 |

## Changelog

- [CHANGELOG](./CHANGELOG.md)

## See also

- [The official Brainfuck page](https://www.muppetlabs.com/~breadbox/bf/)
