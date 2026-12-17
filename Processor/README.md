# Esolang.Brainfuck.Processor

Brainfuck processor.

## Install

```bash
dotnet add package Esolang.Brainfuck.Processor
```

## Usage

```cs
using System;
using Esolang.Brainfuck.Processor;

var source = "+++++++++[>++++++++>+++++++++++>+++++<<<-]>.>++.+++++++..+++.>-.------------.<++++++++.--------.+++.------.--------.>+.";
var processor = new BrainfuckProcessor(source);
var result = await processor.RunAndOutputStringAsync();

Console.WriteLine(result);
// output:
// Hello, world!
```

## Execution Model

| Item | Behavior |
| --- | --- |
| Memory cell type | `byte` (0-255), increment/decrement wraps around. |
| Initial tape | One cell initialized to `0`. |
| `>` (pointer increment) | Moves right and grows tape with a new `0` cell when needed. |
| `<` (pointer decrement) | At index `0`, it becomes a no-op. |
| `[` and `]` | Standard loop jump when matching bracket exists; if not found, the command advances as no-op. |
| Input | Requests one byte via `InputCharEvent`. |
| Output | Emits one byte via `OutputCharEvent`. |

## Advanced API

- `RunAsyncEnumerable`: Asynchronous stream of I/O events. Pass `emitStepEvents: true` (e.g. `RunAsyncEnumerable(emitStepEvents: true, cancellationToken: cancellationToken)`) to also receive an `IOEvent.StepEvent` after each executed instruction (one step is one instruction, following any I/O event that instruction produced); the parameter defaults to `false`, preserving the I/O-only event stream.
- `RunAndOutputStringAsync`: High-level helper to execute and collect UTF-8 output.

- State tokens (net10.0 and later): `BrainfuckStateToken.TryIssue` serializes a continuable machine state (a `BrainfuckContext` plus cumulative steps/input consumption, the last executed instruction, and the input-closed flag) into an opaque, compressed, base58-encoded string, embedding the source or storing only a SHA-256 hash prefix of it. `BrainfuckStateToken.TryDecode` validates and restores it as a `BrainfuckStateSnapshot`, so execution can resume incrementally across calls or processes — this is what the MCP `brainfuck_step` tool uses, and the CLI can resume from the same tokens. Issuance reports a reason instead of a token when the state exceeds the format limits (1,000,000 token characters, 16 MB expanded payload/tape). The envelope codec (`StateTokenFormat`, `Base58`, `StateTokenPayloadWriter`/`Reader`) is shared across the Esolang-NET languages; the API is unavailable on netstandard2.0/2.1.

## See also

- [The official Brainfuck page](https://www.muppetlabs.com/~breadbox/bf/)
