# Esolang.Brainfuck.Parser

Brainfuck source parser.

> **Note:** This README describes 4.1.2. The deprecation of
> `BrainfuckOptions` / `IBrainfuckOptions` / `BrainfuckOptionsDefault`
> and the `ReadOnlyMemory<char>` `FromAlphabet` form were added after
> 4.1.2 and are not yet released.

## Install

```bash
dotnet add package Esolang.Brainfuck.Parser
```

## Usage

```cs
using System;
using Esolang.Brainfuck;

var source = "[,+++++.]";
var sequences = new BrainfuckSequenceEnumerable(source);
foreach (var (sequence, syntax) in sequences)
{
    Console.WriteLine($"syntax:{syntax} sequence:{sequence}");
}
// output:
// syntax:[ sequence:Begin
// syntax:, sequence:Input
// syntax:+ sequence:IncrementCurrent
// syntax:+ sequence:IncrementCurrent
// syntax:+ sequence:IncrementCurrent
// syntax:+ sequence:IncrementCurrent
// syntax:+ sequence:IncrementCurrent
// syntax:. sequence:Output
// syntax:] sequence:End
```

## Default Syntax Options

| Sequence | Default syntax |
| --- | --- |
| IncrementPointer | `>` |
| DecrementPointer | `<` |
| IncrementCurrent | `+` |
| DecrementCurrent | `-` |
| Output | `.` |
| Input | `,` |
| Begin | `[` |
| End | `]` |

## Alphabets

`BrainfuckAlphabet` (in the `Esolang.Brainfuck.Parser` namespace) is a validated, self-contained set of the eight command tokens, with predefined presets and custom creation:

```cs
using Esolang.Brainfuck;
using Esolang.Brainfuck.Parser;

var ook = BrainfuckAlphabet.Ook;               // the Ook! dialect
var standard = BrainfuckAlphabet.Standard;     // > < + - . , [ ]
var custom = BrainfuckAlphabet.Create(
    "a", "b", "c", "d", "e", "f", "g", "h");   // validated custom tokens
var fromSyntax = BrainfuckAlphabet.FromSyntax(Esolang.Brainfuck.Parser.BrainfuckSyntax.Ook);

var sequences = BrainfuckSequenceEnumerable.FromAlphabet("Ook. Ook. Ook! Ook.", ook);
```

Custom tokens must be non-empty and pairwise distinct (prefix tokens are allowed and resolved by longest match). This differs from the legacy `BrainfuckOptions` form, which is deprecated (`[Obsolete]` warning, together with `IBrainfuckOptions` and `BrainfuckOptionsDefault`) but keeps its semantics unchanged: there, an empty string disables a command and duplicates keep the parser's deterministic resolution, so options that disable a command (or duplicate a token) have no alphabet form and no migration target yet. Convert between the forms with `BrainfuckAlphabet.ToOptions()` and `BrainfuckAlphabet.FromOptions(...)` (the latter throws for disabled or duplicate commands). `BrainfuckProcessor.FromAlphabet(source, BrainfuckAlphabet.Ook)` runs a program written in an alphabet (a factory, not a constructor overload, so existing `new BrainfuckProcessor(source, null)` calls stay unambiguous). Both `FromAlphabet` factories also accept a `ReadOnlyMemory<char>` source slice (the parser keeps the slice as-is; the processor parses it immediately and retains no source text), and `BrainfuckProcessor` has `ReadOnlyMemory<char>` source constructors matching its `string` ones. Note that the generator emits its own internal `Esolang.Brainfuck.BrainfuckSyntax` for attribute use; when both `Esolang.Brainfuck` and `Esolang.Brainfuck.Parser` are imported, the unqualified name `BrainfuckSyntax` is ambiguous, so qualify it as in the example above.

## Behavior Notes

- Parsing is tokenization-focused. Non-command text is returned as `BrainfuckSequence.Comment`.
- `BrainfuckSequenceEnumerable.RequiredInput` and `RequiredOutput` indicate whether the source contains input/output commands.
- Custom syntaxes are matched by longest token first.

## See also

- [The official Brainfuck page](https://www.muppetlabs.com/~breadbox/bf/)
