# dotnet-brainfuck-mcp

Model Context Protocol (MCP) server for Brainfuck programs, served over stdio.

<!-- mcp-name: io.github.esolang-net/brainfuck-mcp -->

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

## See also

- [Esolang.Brainfuck](https://github.com/Esolang-NET/Brainfuck) — parser, processor, source generator, and the `dotnet-brainfuck` CLI.
