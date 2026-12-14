# dotnet-brainfuck-mcp

Model Context Protocol (MCP) server for Brainfuck programs, served over stdio.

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
state or interactive I/O. Execution is bounded by `maxSteps`, `timeoutMs`, and
`maxOutputBytes` (server-side caps apply). The structured result contains
`status` (`completed`, `step_limit`, `timeout`, `output_limit`,
`invalid_request`, or `runtime_error`), `outputText`, `outputBase64`, `steps`,
`truncated`, and `error`.

## See also

- [Esolang.Brainfuck](https://github.com/Esolang-NET/Brainfuck) — parser, processor, source generator, and the `dotnet-brainfuck` CLI.
