# dotnet-brainfuck (Esolang.Brainfuck.Interpreter)

Brainfuck .NET tool.

> **Note:** This README describes 4.1.2. The `step` execution and state-token
> features below are new in 4.0.0 and are not available in 3.2.2.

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
`brainfuck_step`/`brainfuck_run` resumes here and vice versa. The one
exception is custom syntax (below): the CLI stores the effective syntax
in the token and resumes it, while the MCP tools are default-syntax only
and reject custom-syntax tokens as `invalid_request`. A token that does
not embed the source (issued by the MCP tools with
`includeStateSource: false`) requires the same source again, hash-checked;
a supplied source that does not match the token is an error (exit code 1,
or `invalid_request` JSON with `--json`), as is a malformed token.

## Exit Codes

| Status | `step` | Root bounded execution |
| --- | --- | --- |
| `completed` / `paused` / `step_limit` / `output_limit` | 0 | 0 |
| `waiting_input` | 3 | — (root reads EOF as NUL) |
| `timeout` | 124 | 124 |
| `invalid_request` / `runtime_error` / argument errors | 1 | 1 |

Ctrl+C exits quietly with code 130. The interactive root execution keeps
its historical exit codes.

## Global Syntax Options

| Option | Short | Description |
| --- | --- | --- |
| `--syntax-no-use-default-value` | `-snd` | Disable default Brainfuck syntax assignment. |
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
```

Syntax options are global and may be given before or after a subcommand.
With `step` and bounded root execution the effective syntax is stored in
issued state tokens, so resuming a custom-syntax token needs no syntax
options; explicitly repeating the same syntax is accepted, and a
different syntax is an error. State display (`next`/`last`) always uses
the standard command characters (`> < + - . , [ ]` / `comment`), matching
the MCP shape.

## See also

- [The official Brainfuck page](https://www.muppetlabs.com/~breadbox/bf/)
