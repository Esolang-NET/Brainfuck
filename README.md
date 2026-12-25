# Esolang.Brainfuck

[![.NET](https://github.com/Esolang-NET/Brainfuck/actions/workflows/dotnet.yml/badge.svg)](https://github.com/Esolang-NET/Brainfuck/actions/workflows/dotnet.yml)

> **Note:** This README describes 4.3.0. The step-execution and state-token
> features below are new in 4.0.0 and are not available in 3.2.2. The
> `string?` generator input, external `.bf` source (`SourcePath`), MCP
> custom syntax, the `brainfuck_state` tool and CLI `state` subcommand
> (state-to-JSON inspection), `--syntax-preset`, the BF0017/BF0018
> generator warnings, the `BrainfuckOptions` deprecation, and the
> `ReadOnlyMemory<char>` source forms are new in 4.2.0.

## Quick Start (Generator)

Write Brainfuck once, call it as a C# method.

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

The top-level statements are the entry point, and the generated method lives on
the `static partial class Program` declaration below them.

As far as we know, this is the first Brainfuck source generator for .NET.

## Generator Guide

For detailed Generator signatures and patterns, see:

- [Generator README](./Generator/README.md)

### Generator Signatures

| Attribute Argument | `partial` Method Parameters | `partial` Method Return Types |
| :--- | :--- | :--- |
| `string` (inline source) or `SourcePath` (`.bf` file, `BrainfuckProgram` item) | Input: `string` / `string?`, `TextReader`, `PipeReader`; Output: `TextWriter`, `PipeWriter`; Other: `CancellationToken`, `ILogger` / `ILogger<T>` | `void`, `int`, `string`, `string?`, `Task`, `Task<int>`, `Task<string>`, `Task<string?>`, `ValueTask`, `ValueTask<int>`, `ValueTask<string>`, `ValueTask<string?>`, `IEnumerable<byte>`, `IAsyncEnumerable<byte>` |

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

## CLI and MCP: Step Execution and State Tokens

Programs supplied at runtime can be executed with bounds and resumed from
an opaque state token, through either host:

- **MCP** (`dotnet-brainfuck-mcp`): the `brainfuck_run` tool runs a program
  to completion or to a step/time/output limit, `brainfuck_step`
  executes up to a step count and returns the machine state (tape window,
  pointer, next/last instruction) for debugging, and `brainfuck_state`
  inspects a state token read-only as short-key JSON. Continuable results
  carry a `stateToken` that resumes execution in either execution tool.
  Both execution tools accept a `syntax` argument (`standard`, `ook`, or
  `custom` with an `alphabet` object). See the
  [MCP README](./Interpreter.Mcp/README.md).
- **CLI** (`dotnet-brainfuck`): the `step` subcommand is the CLI counterpart
  of `brainfuck_step` (same semantics and, with `--json`, the same result
  shape), bounded root execution (`--state` / `--max-steps`) mirrors
  `brainfuck_run`, and the `state` subcommand prints a token's contents as
  the same short-key JSON envelope `brainfuck_state` returns; the reverse
  direction, `state --from-json JSON` (or `-` for stdin), validates such
  an envelope and issues a token from it (unreleased; the MCP tool stays
  inspection-only). Syntax
  is selected with `--syntax-preset standard|ook` plus individual
  `--syntax-*` overrides. See the [CLI README](./Interpreter/README.md).

State tokens are interchangeable between the CLI and the MCP server, with
one exception: a legacy-syntax token (a disabled or duplicate command
token) resumes only in the CLI among the tools, because the
MCP tools speak alphabets only; inspecting such a token works in both. The Processor exposes
the same machinery in-process (`emitStepEvents` step events and the
`BrainfuckStateToken` API); see the
[Processor README](./Processor/README.md).

## Implementation Status

| Area | Status |
|---|---|
| Core Brainfuck instructions | ✅ |
| `[` `]` matching | ✅ |
| Event-based I/O | ✅ |
| `TextReader` / `PipeReader` input (Adapter) | ✅ |
| `TextWriter` / `PipeWriter` output (Adapter) | ✅ |
| Bounded step execution + state tokens (CLI / MCP / Processor) | ✅ |
| MCP server (`brainfuck_run` / `brainfuck_step` / `brainfuck_state`) | ✅ |

## Install

```bash
dotnet add package Esolang.Brainfuck.Generator
dotnet add package Esolang.Brainfuck.Parser
dotnet add package Esolang.Brainfuck.Processor
dotnet tool install -g dotnet-brainfuck
dotnet tool install -g dotnet-brainfuck-mcp
```

The MCP server is also distributed as per-platform MCP Bundles (.mcpb)
attached to each [GitHub Release](https://github.com/Esolang-NET/Brainfuck/releases)
(`dotnet-brainfuck-mcp-<tag>-<rid>.mcpb` for `win-x64`, `linux-x64`,
`osx-x64`, and `osx-arm64`) and registered in the official MCP Registry
alongside the NuGet package, for bundle-capable MCP clients without a
.NET SDK. See the [MCP README](./Interpreter.Mcp/README.md). On
platforms or architectures without a bundle, `dnx dotnet-brainfuck-mcp`
selects the matching build automatically.

## Choose Package

| Want to do | Package |
| --- | --- |
| Generate C# methods from Brainfuck at compile time | Esolang.Brainfuck.Generator |
| Parse source into sequence tokens | Esolang.Brainfuck.Parser |
| Execute Brainfuck in-process (Event-based) | Esolang.Brainfuck.Processor |
| Run Brainfuck from CLI (including `step` debugging and state-token resume) | dotnet-brainfuck |
| Run Brainfuck from AI agents (MCP `brainfuck_run` / `brainfuck_step` / `brainfuck_state`) | dotnet-brainfuck-mcp |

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
