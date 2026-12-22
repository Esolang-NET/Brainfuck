# dotnet-brainfuck-mcp

Model Context Protocol (MCP) server for Brainfuck programs, served over stdio.

> **Note:** This README describes 4.1.2. The `brainfuck_step` tool and the
> state-token features below are new in 4.0.0 and are not available in 3.2.2.
> Custom syntax (`syntax`/`alphabet` arguments) and the `brainfuck_state`
> tool (state-to-JSON inspection) were added after 4.1.2 and are not
> yet released.

<!-- mcp-name: io.github.Esolang-NET/brainfuck-mcp -->

## Install

```bash
dotnet tool install -g dotnet-brainfuck-mcp
```

Or run it without installing, via `dnx`:

```bash
dnx dotnet-brainfuck-mcp --yes
```

MCP clients that support MCP Bundles (.mcpb) can instead install the
per-platform bundle attached to each
[GitHub Release](https://github.com/Esolang-NET/Brainfuck/releases)
(`dotnet-brainfuck-mcp-<tag>-<rid>.mcpb` for `win-x64`, `linux-x64`,
`osx-x64`, and `osx-arm64`); the bundle contains the native executable
and needs no .NET SDK. The bundles are also registered in the official
MCP Registry alongside the NuGet package. On platforms or architectures
without a bundle, use `dnx dotnet-brainfuck-mcp` above, which selects
the matching build automatically.

## Usage

The executable is an MCP server: it speaks JSON-RPC on stdin/stdout and takes no
arguments. Point your MCP client at it, for example:

```json
{
  "servers": {
    "brainfuck": {
      "type": "stdio",
      "command": "dnx",
      "args": ["dotnet-brainfuck-mcp", "--yes"]
    }
  }
}
```

## Tools

| Tool | Description |
| --- | --- |
| `brainfuck_run` | Run a Brainfuck program (from source or a state token) and return its output. |
| `brainfuck_step` | Execute a Brainfuck program up to a step count (re-execution or state-token resume) and return the machine state. |
| `brainfuck_state` | Inspect a state token read-only and return its contents as short-key JSON. |

`brainfuck_run` executes a program to completion or to a limit: input is
supplied up front, there is no interactive I/O, and the server keeps no
session — resumption state travels in the opaque state token. Input
text is encoded as UTF-8 and fed byte by byte to `,` instructions (reads
past the end yield NUL), so non-ASCII text round-trips through an echo
program. Output bytes are returned both decoded as UTF-8 (`outputText`,
invalid sequences replaced with U+FFFD) and base64-encoded
(`outputBase64`, exact bytes).

It also accepts a `state` argument: a `stateToken` from an earlier
`brainfuck_step` or `brainfuck_run` result. Execution then resumes from
that exact state and runs for up to `maxSteps` more instructions in this
call (`maxSteps` always bounds the current call, including on resume).
For example, take an initial token from `brainfuck_step` with `steps: 0`
and pass it to `brainfuck_run` to execute the program without repeating
the source. `source` may be omitted when the token embeds it; a hash-only
token requires the same `source` again (hash-checked), and a supplied
`source` that does not match the token is an `invalid_request`. Input
follows the same append convention as `brainfuck_step`: pass the input
starting at the previous result's `inputConsumed` offset (the unconsumed
remainder plus any appended input; the token does not store unconsumed
input), and appending is rejected when the token was issued with the
input closed. A run that has already read past the end of its input
(EOF delivered as NUL) likewise issues its continuation token with the
input closed; the `inputClosed` result field reports whether the input
is closed at the stop point. Output on resume is only the increment this call produced,
while `steps` and `inputConsumed` are cumulative across resumes.
Continuable results (`step_limit`, `timeout`, `output_limit`) carry a
fresh `stateToken` that can be resumed in either `brainfuck_run` or
`brainfuck_step`; `completed` and `invalid_request` results carry none.
Both execution tools accept a `syntax` argument selecting the alphabet
the source is written in: `"standard"` (the default, `> < + - . , [ ]`),
`"ook"` (the Ook! dialect), or `"custom"` together with an `alphabet`
object (`{incrementPointer, decrementPointer, incrementCurrent,
decrementCurrent, output, input, begin, end}`; passing the object alone
also means custom). Alphabet tokens must be non-empty and pairwise
distinct, at most 1,024 characters each; multi-character tokens resolve
by longest match and other text is a comment. Unlike Whitespace, the
alphabet is part of the program's identity here: it is stored in issued
state tokens, so resuming needs no syntax argument, re-specifying the
same syntax is allowed, and a different one is an `invalid_request`.
The one syntax these tools cannot express is a legacy syntax with a
disabled (empty) or duplicate command token, which an alphabet cannot express: such a token is an `invalid_request` on resume (but
`brainfuck_state` still inspects it, below). Otherwise state tokens
are interchangeable with the `dotnet-brainfuck` CLI: a token issued
here resumes in `dotnet-brainfuck step --state` or the bounded root
execution (`--state` / `--max-steps`), and a token issued by the CLI
resumes here, because both hosts share the same execution core and
result shape (the CLI `step --json` output is exactly the
`brainfuck_step` result shape, without the MCP server-side caps).

| Parameter | Default | Server-side cap | Meaning |
| --- | --- | --- | --- |
| `source` | (required unless `state` embeds it) | 1,000,000 characters | Brainfuck source, in the syntax selected by `syntax`/`alphabet` |
| `input` | none | 65,536 UTF-8 bytes | Input text, encoded as UTF-8; on resume, from the previous `inputConsumed` offset |
| `maxSteps` | 10,000,000 | 100,000,000 | Maximum instructions executed by this call, including on resume |
| `timeoutMs` | 5,000 | 30,000 | Execution timeout in milliseconds |
| `maxOutputBytes` | 65,536 | 1,048,576 | Maximum output bytes returned by this call |
| `state` | none | 1,000,000 characters | `stateToken` from an earlier `brainfuck_step`/`brainfuck_run` result; resumes from that state |
| `includeStateSource` | `true` | — | Embed the source in an issued `stateToken`; `false` issues a hash-only token |
| `syntax` | `standard` | — | `standard`, `ook`, or `custom` (with `alphabet`); on resume, omit it or repeat the token's syntax |
| `alphabet` | none | 1,024 characters per token | Custom alphabet object; passing it alone means `syntax: "custom"` |

The structured result contains `status` (`completed`, `step_limit`, `timeout`,
`output_limit`, `invalid_request`, or `runtime_error` — always check this
field for the outcome), `outputText`, `outputBase64` (full output, or only
this call's increment when resuming), `steps` and `inputConsumed`
(cumulative, including before a resumed token), `truncated`, `inputClosed`,
`stateToken`, `stateTokenUnavailableReason`, and `error`. `stateToken` is
issued for `step_limit`, `timeout`, and `output_limit`; it is `null` for
`completed`, `invalid_request`, and `runtime_error`, and also when the
state is too large to serialize
into a token, in which case `stateTokenUnavailableReason` explains why
(it is `null` otherwise).

`brainfuck_step` is for debugging: it executes the program up to a step
count and returns the machine state at that point. The server is
stateless — there is no session — and there are two ways to advance:

- **Re-execution** (no `state`): every call re-executes from the
  beginning up to the total `steps` count, so increase `steps` to
  advance, decrease it to go back, and pass the full `input` text on
  every call. Output is the full output from the start up to the stop
  point.
- **State-token resume** (`state` given): continuable results carry an
  opaque `stateToken` capturing the exact machine state (tape, pointer,
  instruction index, cumulative steps and input consumption). Pass it
  back as `state` to resume incrementally for `advanceSteps` more steps
  without re-executing (or pass it to `brainfuck_run` to run from there
  under that tool's limits). In this mode `input` starts at the previous
  result's `inputConsumed` offset — the unconsumed remainder plus any
  appended input (after `waiting_input` everything was consumed, so
  just the appended input; the token does not store unconsumed input) —
  and output is only what this call produced. An `inputClosed: true`
  declaration is stored in the token, so resuming keeps the input
  closed and cannot append more input. `steps` and `state` are mutually exclusive. By default the
  token embeds the source, so `source` may be omitted when resuming;
  pass `includeStateSource: false` to issue a smaller hash-only token
  instead, in which case resuming requires passing the same `source`
  again (it is hash-checked). A token issued for another language, a
  tampered token, or a mismatched `source` is an `invalid_request`.
  Tokens are not human-readable; use the `state` field for inspection.

If the program needs more input than supplied, the status is
`waiting_input` and the input instruction is not executed; append input
and call again (or resume from the `stateToken` with just the appended
input) to continue, or pass `inputClosed: true` to declare the input
complete, in which case reads past the end yield NUL as in
`brainfuck_run`.

| Parameter | Default | Server-side cap | Meaning |
| --- | --- | --- | --- |
| `source` | (required unless `state` embeds it) | 1,000,000 characters | Brainfuck source, in the syntax selected by `syntax`/`alphabet` |
| `input` | none | 65,536 UTF-8 bytes | Input text in full (re-execution) or from the previous `inputConsumed` offset (resume), encoded as UTF-8 |
| `steps` | 1,000 | 100,000,000 | Total step count to reach from the start (`0` observes the initial state); mutually exclusive with `state` |
| `inputClosed` | `false` | — | Declare the input complete (EOF yields NUL instead of `waiting_input`); stored in the issued token |
| `timeoutMs` | 5,000 | 30,000 | Execution timeout in milliseconds |
| `maxOutputBytes` | 65,536 | 1,048,576 | Maximum output bytes returned by this call |
| `state` | none | 1,000,000 characters | `stateToken` from an earlier result; resumes incrementally from that state |
| `advanceSteps` | 1,000 | 100,000,000 | Incremental step count when resuming from `state` (`0` observes the resumed state) |
| `includeStateSource` | `true` | — | Embed the source in the issued `stateToken`; `false` issues a hash-only token |
| `syntax` | `standard` | — | `standard`, `ook`, or `custom` (with `alphabet`); on resume, omit it or repeat the token's syntax |
| `alphabet` | none | 1,024 characters per token | Custom alphabet object; passing it alone means `syntax: "custom"` |

The structured result contains `status` (`paused` when the requested step
count was reached, `waiting_input`, `completed`, `timeout`,
`output_limit`, `invalid_request`, or `runtime_error`), `outputText`,
`outputBase64`, `steps` (cumulative instructions executed, including
steps before a resumed token), `requestedSteps` (after clamping; when
resuming, the previous cumulative steps plus the clamped
`advanceSteps`), `truncated`, `inputConsumed` (cumulative input bytes
read), `inputClosed`, `waitingForInput` (`{ "kind": "char" }` when waiting, otherwise
`null`), `state`, `stateToken`, `stateTokenUnavailableReason`, and
`error`. `stateToken` is issued for `paused`, `waiting_input`,
`timeout`, and `output_limit`; it is `null` for `completed`,
`invalid_request`, and `runtime_error`, and also when the state is too
large to serialize
into a token, in which case `stateTokenUnavailableReason` explains why
(it is `null` otherwise). `state` is `null` for `invalid_request`;
otherwise it holds `tape` (cell values in a window of radius 32 around
the pointer), `tapeStart`, `tapeLength`, `pointer`, `cell`,
`sequenceIndex`, `nextCommand`, and `lastCommand` (each one of
`> < + - . , [ ]` or `comment`, always the standard command characters
even for a custom-alphabet program; `nextCommand` is `null` once
finished and `lastCommand` is `null` before the first step). `error` is `null`
for `paused`, `waiting_input`, and `completed`. Comment (non-command)
characters count as steps, as in `brainfuck_run`, and `requestedSteps`
reports the clamped request even for `invalid_request`.

`brainfuck_state` inspects a state token read-only, without resuming
or executing it, and returns its contents in the `state` field as the
state JSON envelope: one- or two-character keys with
null / false / 0 fields omitted, meant for machines rather than
reading. The CLI `dotnet-brainfuck state <token>` subcommand prints
the same envelope alone as JSON.

| Parameter | Default | Server-side cap | Meaning |
| --- | --- | --- | --- |
| `state` | (required) | 1,000,000 characters | `stateToken` from an earlier result, or from the CLI |
| `source` | none | 1,000,000 characters | Optional; checked against the token when supplied. A hash-only token does not require it for inspection |

A token whose stored trimmed tape exceeds 1,048,576 cells is
`invalid_request`, so a compressed token cannot amplify into an
unbounded response; the CLI `state` subcommand has no such cap.

The structured result contains `status` (`completed` or `invalid_request`),
`state` (the envelope, or `null` for `invalid_request`), and `error`.
The envelope keys are `v` (format version, currently `1`), `lg`
(language tag, `1` = Brainfuck), `sr` (embedded source) or `sh`
(source hash hex of a hash-only token), `sy` (preset syntax name,
currently only `"ook"`) or `cu` (custom alphabet keyed by the standard
command characters `> < + - . , [ ]`; neither `sy` nor `cu` means the
default syntax, and a legacy syntax is reported as stored), `st`
(cumulative steps), `ic` (cumulative input consumed), `cl` (input
closed), and `x` (machine state: `pc` instruction index, equal to the
program length for a completed state; `tp` tape pointer; `t` tape
cells as a numeric array with trailing zeros trimmed; `tl` full tape
length when trimmed; `lc` last command code, `0` comment through `8`
`]`, omitted before the first step). For example, a token paused after
three steps of `++>+.` inspects as
`{"v":1,"lg":1,"sr":"++>+.","st":3,"x":{"pc":3,"tp":1,"t":[2],"tl":2,"lc":1}}`.

## See also

- [Esolang.Brainfuck](https://github.com/Esolang-NET/Brainfuck) — parser, processor, source generator, and the `dotnet-brainfuck` CLI.
