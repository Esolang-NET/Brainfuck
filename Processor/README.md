# Esolang.Brainfuck.Processor

Brainfuck processor.

> **Note:** This README describes 4.2.0. The step events
> (`emitStepEvents`) and the state-token API below are new in 4.0.0 and
> are not available in 3.2.2. State-to-JSON inspection
> (`BrainfuckStateToken.TryInspect` / `ToStateJson`), the
> `BrainfuckStateTokenSyntaxPolicy` decode overload, and the
> `ReadOnlyMemory<char>` source constructors / `FromAlphabet` form
> are new in 4.2.0.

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

- State tokens (net10.0 and later): `BrainfuckStateToken.TryIssue` serializes a continuable machine state (a `BrainfuckContext` plus cumulative steps/input consumption, the last executed instruction, and the input-closed flag) into an opaque, compressed, base58-encoded string, embedding the source or storing only a SHA-256 hash prefix of it. The overload taking `BrainfuckOptions` also stores the effective custom syntax (all eight strings) so the CLI `step` subcommand and bounded root execution can issue and resume tokens for custom-syntax programs; the default syntax is stored as a flag with no strings. A custom syntax is stored in full even in hash-only tokens — the hash covers only the source, because resuming must re-parse the supplied source with the syntax that produced the saved instruction index. Empty syntax strings disable that command and duplicates keep the parser's deterministic resolution, matching `BrainfuckSequenceEnumerable`; each syntax string is limited to 1,024 characters (`BrainfuckStateToken.MaxSyntaxLength`) and must not contain unpaired surrogates. `BrainfuckStateToken.TryDecode` validates and restores the state as a `BrainfuckStateSnapshot` (including the syntax as `Options`, the default syntax when none was stored), re-parsing the source with that syntax (an overload taking `allowCustomSyntax`/`maxSourceLength` rejects custom-syntax or over-length-source tokens before that re-parse; an overload taking a `BrainfuckStateTokenSyntaxPolicy` (`DefaultOnly`/`AlphabetOnly`/`Any`) is the form the MCP tools use, with `AlphabetOnly`), so execution can resume incrementally across calls or processes — this is what the MCP `brainfuck_step`/`brainfuck_run` tools (standard, Ook, or a custom alphabet; a legacy syntax with a disabled or duplicate command token is rejected) and the CLI `step` subcommand / bounded root execution (`--state`, every syntax included) use, so tokens resume across hosts. `BrainfuckStateToken.TryInspect` additionally shapes a token read-only as the short-key state JSON envelope (`BrainfuckStateJson`, `ToJsonString()`; `BrainfuckStateToken.ToStateJson` shapes a decoded snapshot the same way), which the CLI `state` subcommand prints and the MCP `brainfuck_state` tool returns; a hash-only token needs no source for inspection (the envelope reports the hash), and a completed state is accepted. The synchronous `TryGetState` / `TrySetState` pair (unreleased) converts between a token and the envelope in both directions, with a warning list (`BrainfuckStateJsonWarning` code + message) as the second `out` parameter: `TrySetState` (JSON text or envelope record) strictly reads and validates the envelope — embedded source only (hash-only rejected), no legacy `cu` alphabet, no completed state — issues a token, and verifies it by decoding it back; a rejection returns `false` with the reasons as warnings and success carries an empty list (Brainfuck has no lossy fingerprint state, so there is no force escape hatch). The CLI exposes the reverse direction as `state --from-json`; the MCP tool stays inspection-only. Issuance reports a reason instead of a token when the state exceeds the format limits (1,000,000 token characters, 16 MB expanded payload/tape). The envelope codec (`StateTokenFormat`, `StateTokenBase58`, `StateTokenPayloadWriter`/`Reader` in `Esolang.Processor.Abstractions`) is shared across the Esolang-NET languages; the API is unavailable on netstandard2.0/2.1.

## See also

- [The official Brainfuck page](https://www.muppetlabs.com/~breadbox/bf/)
