# dotnet-brainfuck-mcp

Model Context Protocol (MCP) server for Brainfuck programs, served over stdio.

<!-- mcp-name: io.github.Esolang-NET/brainfuck-mcp -->

## Install

```bash
dotnet tool install -g dotnet-brainfuck-mcp
```

Or run it without installing, via `dnx`:

```bash
dnx dotnet-brainfuck-mcp --yes
```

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
| `brainfuck_run` | Run a Brainfuck program once (default syntax) and return its output. |
| `brainfuck_step` | Re-execute a Brainfuck program up to a total step count and return the machine state. |

`brainfuck_run` is one-shot: input is supplied up front and there is no session
state or interactive I/O. Input text is encoded as UTF-8 and fed byte by byte
to `,` instructions (reads past the end yield NUL), so non-ASCII text
round-trips through an echo program. Output bytes are returned both decoded as
UTF-8 (`outputText`, invalid sequences replaced with U+FFFD) and
base64-encoded (`outputBase64`, exact bytes).

| Parameter | Default | Server-side cap | Meaning |
| --- | --- | --- | --- |
| `source` | (required) | 1,000,000 characters | Brainfuck source, default syntax (`> < + - . , [ ]`) |
| `input` | none | 65,536 UTF-8 bytes | Input text, encoded as UTF-8 |
| `maxSteps` | 10,000,000 | 100,000,000 | Maximum executed instructions |
| `timeoutMs` | 5,000 | 30,000 | Execution timeout in milliseconds |
| `maxOutputBytes` | 65,536 | 1,048,576 | Maximum output bytes returned |

The structured result contains `status` (`completed`, `step_limit`, `timeout`,
`output_limit`, `invalid_request`, or `runtime_error` — always check this
field for the outcome), `outputText`, `outputBase64`, `steps` (instructions
actually executed), `truncated`, and `error`.

`brainfuck_step` is for debugging: it re-executes the program from the start
up to a total step count and returns the machine state at that point. The
server is stateless — there is no session — so increase `steps` to advance,
decrease it to go back, and pass the full `input` text on every call. If the
program needs more input than supplied, the status is `waiting_input` and the
input instruction is not executed; append input and call again to continue,
or pass `inputClosed: true` to declare the input complete, in which case
reads past the end yield NUL as in `brainfuck_run`. Output is the full output
from the start up to the stop point.

| Parameter | Default | Server-side cap | Meaning |
| --- | --- | --- | --- |
| `source` | (required) | 1,000,000 characters | Brainfuck source, default syntax (`> < + - . , [ ]`) |
| `input` | none | 65,536 UTF-8 bytes | Input text in full, encoded as UTF-8 |
| `steps` | 1,000 | 100,000,000 | Total step count to reach from the start (`0` observes the initial state) |
| `inputClosed` | `false` | — | Declare the input complete (EOF yields NUL instead of `waiting_input`) |
| `timeoutMs` | 5,000 | 30,000 | Execution timeout in milliseconds |
| `maxOutputBytes` | 65,536 | 1,048,576 | Maximum output bytes returned |

The structured result contains `status` (`paused` when the requested step
count was reached, `waiting_input`, `completed`, `timeout`, `output_limit`,
`invalid_request`, or `runtime_error`), `outputText`, `outputBase64`,
`steps` (instructions actually executed), `requestedSteps` (after clamping),
`truncated`, `inputConsumed` (input bytes read), `waitingForInput`
(`{ "kind": "char" }` when waiting, otherwise `null`), `state`, and `error`.
`state` is `null` for `invalid_request`; otherwise it holds `tape` (cell
values in a window of radius 32 around the pointer), `tapeStart`,
`tapeLength`, `pointer`, `cell`, `sequenceIndex`, `nextCommand`, and
`lastCommand` (each one of `> < + - . , [ ]` or `comment`; `nextCommand` is
`null` once finished and `lastCommand` is `null` before the first step).
`error` is `null` for `paused`, `waiting_input`, and `completed`.
Comment (non-command) characters count as steps, as in `brainfuck_run`, and
`requestedSteps` reports the clamped request even for `invalid_request`.

## See also

- [Esolang.Brainfuck](https://github.com/Esolang-NET/Brainfuck) — parser, processor, source generator, and the `dotnet-brainfuck` CLI.
