# dotnet-brainfuck (Esolang.Brainfuck.Interpreter)

Brainfuck .NET tool.

> **Note:** This README describes 4.3.0. The `step` execution and state-token
> features below are new in 4.0.0 and are not available in 3.2.2. The
> `state` subcommand (state-to-JSON inspection) and `--syntax-preset`
> are new in 4.2.0.

## Install

```bash
dotnet tool install -g dotnet-brainfuck
```

## Update

```bash
dotnet tool update -g dotnet-brainfuck
```

## Usage

```bash
dotnet-brainfuck "++++++[>++++++++<-]++++++++++[>.+<-]"
# 0123456789

dotnet-brainfuck parse "++>--"

dotnet-brainfuck step "++[>++<-]>." --steps 10
# program output on stdout; status/tape/stateToken report on stderr:
# status: paused (steps 10/10)
# output: 0 bytes (stdout)
# tape (length 2, pointer 1, cell 2): [0]=1 *[1]=2
# next: +   last: >
# input consumed: 0 bytes (input closed: false)
# stateToken: <token>
```

## Commands

| Command | Description |
| --- | --- |
| `dotnet-brainfuck <source>` | Execute source interactively (console stdin/stdout). |
| `dotnet-brainfuck [--state <token>] [--max-steps N] [source]` | Bounded execution: run to completion or a step limit, reporting status and a state token. |
| `dotnet-brainfuck parse <source>` | Print parsed sequence and syntax fragments. |
| `dotnet-brainfuck step [source] [--steps N]` | Execute up to a total step count and show the machine state. |
| `dotnet-brainfuck state <token>` | Inspect a state token read-only and print its contents as JSON. |
| `dotnet-brainfuck state --from-json <json>` | Validate state JSON (`-` reads stdin) and issue a state token from it. |

## Step Subcommand

`step` is the CLI counterpart of the MCP `brainfuck_step` tool, with the
same semantics: it statelessly re-executes from the start up to a total
step count (`--steps`, default 1,000, `0` shows the initial state; unlike
the MCP server there is no upper limit), or resumes incrementally from a
state token (`--state <token>` with `--advance-steps`, default 1,000).
One step is one executed instruction, comments included. Program output
(exact bytes) goes to stdout and the status/state report to stderr, so
stdout can be piped; the tape window marks the pointer cell with `*`, and
continuable results print a `stateToken` that can be passed back to
`step --state`, to the root `--state`, or to the MCP tools.

Input is supplied in full: `--input TEXT` is fed byte by byte as UTF-8,
and `--input -` reads all of stdin as text (which also closes the
input; the text is encoded as UTF-8, so non-UTF-8 stdin bytes are not
preserved — exact output bytes are available as `outputBase64` under
`--json`).
Exhausting the input stops before the input command with status
`waiting_input`; append input and call again (or resume from the token
with just the appended input), or pass `--input-closed` to declare the
input complete, in which case reads past the end yield NUL. When resuming
from a token, `--input` starts at the previous result's input-consumed
offset (the unconsumed remainder plus any appended input; after
`waiting_input` everything was consumed), output is only the increment
produced by the resuming call, and steps/input consumption are
cumulative. Input cannot be appended to a token issued with the input
closed.

`--json` prints the result as one JSON line on stdout with exactly the
MCP `brainfuck_step` shape (`status`, `outputText`, `outputBase64`,
`steps`, `requestedSteps`, `truncated`, `inputConsumed`, `inputClosed`,
`waitingForInput`, `state`, `stateToken`, `stateTokenUnavailableReason`,
`error`), including for `invalid_request` errors such as a malformed
token. `--timeout-ms` and `--max-output-bytes` apply only when given;
there are no default timeout or output limits.

```bash
dotnet-brainfuck step ",[.,]" --input Hi --steps 100
# stdout: Hi   (exit code 3, status waiting_input on stderr)
dotnet-brainfuck step ",[.,]" --input Hi --steps 100 --input-closed
# stdout: Hi   (exit code 0, status completed)

TOKEN=$(dotnet-brainfuck step "++>+." --steps 2 --json | jq -r .stateToken)
dotnet-brainfuck step --state "$TOKEN" --advance-steps 10
dotnet-brainfuck --state "$TOKEN"          # or run it to completion
```

## Bounded Root Execution and State Tokens

The root command without bounded-execution options is the historical
interactive execution. Giving any of `--state`, `--max-steps`, `--input`,
`--input-closed`, `--json`, `--timeout-ms`, or `--max-output-bytes`
switches to bounded execution through the same core as the MCP
`brainfuck_run` tool: input comes from `--input` (reads past the end
yield NUL; `--input -` reads stdin and closes the input), program output
goes to stdout, and the status and state token are reported on stderr
(or as the MCP `brainfuck_run` JSON shape with `--json`).
`--max-steps N` bounds the instructions executed by this invocation
(`0` is allowed and immediately reports `step_limit` with a token,
unless the program has already completed), so a
token from `step --steps 0` can be run source-less under a step limit:

```bash
TOKEN=$(dotnet-brainfuck step "++>+." --steps 0 --json | jq -r .stateToken)
dotnet-brainfuck --state "$TOKEN" --max-steps 3
dotnet-brainfuck --state "$TOKEN"          # no limit: run to completion
```

State tokens are interchangeable with the MCP server: a token issued by
`brainfuck_step`/`brainfuck_run` resumes here and vice versa, custom
alphabets included (the MCP tools take a `syntax`/`alphabet` argument
and the token stores its syntax). The one exception is a legacy syntax
(below): only the CLI resumes a syntax with a disabled or
duplicate command token; the MCP tools reject such a token as
`invalid_request` on resume, though `brainfuck_state` still inspects
it. A token that does
not embed the source (issued by the MCP tools with
`includeStateSource: false`) requires the same source again, hash-checked;
a supplied source that does not match the token is an error (exit code 1,
or `invalid_request` JSON with `--json`), as is a malformed token.

## State Subcommand

`state <token>` inspects a state token read-only — without resuming or
executing it — and prints its contents on stdout as one JSON line: the
state JSON envelope, with one- or two-character keys and
null / false / 0 fields omitted. The MCP `brainfuck_state` tool returns
the same envelope in its `state` field.

```bash
dotnet-brainfuck state "$TOKEN"
# {"v":1,"lg":1,"sr":"++>+.","st":3,"x":{"pc":3,"tp":1,"t":[2],"tl":2,"lc":1}}
```

| Key | Meaning |
| --- | --- |
| `v` | Envelope format version (currently `1`). |
| `lg` | Language tag (`1` = Brainfuck). |
| `sr` | Embedded source; omitted for a hash-only token. |
| `sh` | Source hash (hex) of a hash-only token; omitted when `sr` is present. A hash-only token needs no source for inspection. |
| `sy` | Preset syntax name (`"ook"`); omitted for the default syntax and for a custom alphabet. Neither `sy` nor `cu` means the default syntax. |
| `cu` | Custom alphabet, keyed by the standard command characters (`> < + - . , [ ]`); a legacy syntax is reported as stored (empty token = disabled command). |
| `st` / `ic` / `cl` | Cumulative steps / input bytes consumed / input closed; omitted when `0` / `0` / `false`. |
| `x` | Machine state: `pc` instruction index (equal to the program length for a completed state), `tp` tape pointer, `t` tape cells as a numeric array with trailing zeros trimmed, `tl` full tape length when trimmed, `lc` last command code (`0` comment, `1` `>`, `2` `<`, `3` `+`, `4` `-`, `5` `.`, `6` `,`, `7` `[`, `8` `]`; omitted before the first step). `pc`/`tp` are omitted when `0`. |

An optional `--source TEXT` is checked against the token (equality for
an embedded source, hash for a hash-only token). The syntax options do
not apply to `state`: the token carries its syntax (an unknown
preset name, or a preset combined with
`--syntax-no-use-default-value`, is still an error). A malformed, tampered, or other-language token prints the
`invalid_request` result JSON (`status`/`state`/`error`, the
`brainfuck_state` shape) on stdout and exits `1`.

The reverse direction (unreleased) is `state --from-json JSON`, or
`state --from-json -` to read the JSON from stdin: the envelope is
validated and the issued state token is printed on stdout, with any
warnings on stderr as `warning: [Code] message`. The source must be
embedded (`sr`); a hash-only (`sh`) envelope is rejected, as are a
legacy `cu` alphabet (empty or duplicate token) and a completed state
(`pc` at the end of the program). Unknown, duplicate, missing, or
wrongly typed fields are rejected, and the issued token is decoded
again and compared with the requested state before it is printed.
There is no `--force`: Brainfuck state JSON has no lossy fingerprint
state to restore, so there is nothing for a force flag to override.
The MCP `brainfuck_state` tool stays inspection-only.

## Exit Codes

| Status | `step` | `state` | Root bounded execution |
| --- | --- | --- | --- |
| `completed` | 0 | 0 | 0 |
| `paused` / `step_limit` / `output_limit` | 0 | — | 0 |
| `waiting_input` | 3 | — | — (root reads EOF as NUL) |
| `timeout` | 124 | — | 124 |
| `invalid_request` / `runtime_error` / argument errors | 1 | 1 | 1 |

Ctrl+C exits quietly with code 130. The interactive root execution keeps
its historical exit codes.

## Global Syntax Options

| Option | Short | Description |
| --- | --- | --- |
| `--syntax-no-use-default-value` | `-snd` | Disable default Brainfuck syntax assignment. Cannot be combined with `--syntax-preset`. |
| `--syntax-preset` | | Syntax preset to start from: `standard` or `ook` (case-insensitive). Individual `--syntax-*` options override the preset. |
| `--syntax-increment-pointer` | `-sip` | Configure token for pointer increment. |
| `--syntax-decrement-pointer` | `-sdp` | Configure token for pointer decrement. (The historical misspelling `--syntax-dencrement-pointer` is kept as an alias.) |
| `--syntax-increment-current` | `-sic` | Configure token for current cell increment. |
| `--syntax-decrement-current` | `-sdc` | Configure token for current cell decrement. |
| `--syntax-output` | `-so` | Configure output token. |
| `--syntax-input` | `-si` | Configure input token. |
| `--syntax-begin` | `-sb` | Configure loop-begin token. |
| `--syntax-end` | `-se` | Configure loop-end token. |

## Example with Custom Syntax

```bash
dotnet-brainfuck --syntax-increment-pointer R --syntax-decrement-pointer L "RRLL"
dotnet-brainfuck parse --syntax-increment-current A --syntax-decrement-current B "AABB"
dotnet-brainfuck step AAB --syntax-increment-current A --syntax-output B --steps 2
dotnet-brainfuck step "Ook. Ook. Ook! Ook." --syntax-preset ook --steps 2
# Ook base with one token replaced:
dotnet-brainfuck step "Ook. Ook.出" --syntax-preset ook --syntax-output 出 --steps 2
```

Syntax options are global and may be given before or after a subcommand.
`--syntax-preset` selects the base syntax and the individual options
override it one token at a time; an individual option given an empty
value counts as unspecified and keeps the base token. The preset cannot
be combined with `--syntax-no-use-default-value` (no base syntax at
all), which is an error, as is an unknown preset name. With `step` and
bounded root execution the effective syntax is stored in
issued state tokens, so resuming a custom-syntax token needs no syntax
options; explicitly repeating the same syntax is accepted, and a
different syntax is an error. State display (`next`/`last`) always uses
the standard command characters (`> < + - . , [ ]` / `comment`), matching
the MCP shape.

## See also

- [The official Brainfuck page](https://www.muppetlabs.com/~breadbox/bf/)
