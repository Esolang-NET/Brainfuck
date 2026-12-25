# Changelog

All notable changes to this repository are documented in this file.

The format is based on Keep a Changelog.

## [Unreleased]

## [4.3.0] - 2026-12-25

### Added

- `Esolang.Brainfuck.Processor` (net10.0 and later) / `dotnet-brainfuck`: state JSON can now be turned back into a state token. The synchronous `BrainfuckStateToken.TryGetState` / `TrySetState` pair converts between a token and the short-key envelope (`BrainfuckStateJson`) in both directions, with a warning list (`BrainfuckStateJsonWarning`: `BrainfuckStateJsonWarningCode` + message) as the second `out` parameter — a rejection returns `false` with the reasons as warnings, success an empty list. `TrySetState` accepts JSON text (strict reader: unknown, duplicate, missing, or wrongly typed fields are rejected; omitted fields read as their null/false/0 defaults) or an envelope record, then validates the state as resumable: the source must be embedded (`sr`; a hash-only `sh` envelope is rejected), a `cu` alphabet must be non-empty and pairwise distinct (the legacy empty/duplicate form is rejected at encode time), and a completed state (`pc` at the end of the program) is rejected. Structural checks cover the format version and language tag, `sr`/`sh` and `sy`/`cu` exclusivity, counter, tape-cell, tape-length, pointer, instruction-index, and last-command ranges; the issued token is decoded again under the alphabet-only resume policy and compared with the requested state before it is returned. The CLI exposes this as `dotnet-brainfuck state --from-json JSON` (`-` reads stdin): the token goes to stdout, warnings to stderr as `warning: [Code] message`, exit `1` on rejection. There is no `--force` and no MCP reverse tool: Brainfuck has no fingerprint state, so the envelope has no lossy field for a force flag to restore, and `brainfuck_state` stays inspection-only.

## [4.2.0] - 2026-12-23

### Added

- `Esolang.Brainfuck.Generator`: a `string?` input parameter is now accepted, matching the Piet generator's language-side normalization until the shared binder accepts it. Passing `null` reads as empty input (the generated body uses the parenthesized `input ?? string.Empty` form, so no nullable warning leaks into the consumer's build); an oblivious `string` parameter (no `#nullable`) is treated the same way. Duplicates report like other duplicate inputs: `string` + `string?` and `string?` + `string?` are BF0004, and a `string?` next to a `TextReader`/`PipeReader` input is BF0005.
- `Esolang.Brainfuck.Generator`: external file source, in the Whitespace generator's shape. `GenerateBrainfuckMethodAttribute` gains a parameterless constructor and a `SourcePath` field; exactly one of inline source and `SourcePath` must be specified. Add the `.bf` file as a `BrainfuckProgram` item (the package's buildTransitive targets copy it to an intermediate `.bf.txt` AdditionalFiles entry and record its project-relative path as `BrainfuckLogicalPath` metadata, which can be set explicitly to disambiguate; a directly added `AdditionalFiles` entry also works). Matching ranks exact path over path suffix over file name only, case- and separator-insensitively; the file extension is not validated. New diagnostics: BF0015 (SourcePath matches no AdditionalFiles entry, Error) and BF0016 (ambiguous or file-name-only match, Warning, first candidate used). Inline source combined with `SourcePath` is BF0014 (conflicting specification, as Whitespace WS0017), and neither, a null source, an empty inline source, or a blank `SourcePath` is BF0001, whose title and message now say so. Alphabet settings (`Syntax`, custom/legacy token fields, `BrainfuckDefaults`) apply to file source exactly as to inline source, and an empty file is a valid empty program (an empty inline source remains BF0001). The attribute source stays nullable-oblivious and C# 7.3 compatible, so `SourcePath` is declared `string` rather than `string?`; `null` is still accepted and reported as BF0001. The UseConsole sample gains a `SourcePath` method over `samples/digits.bf`.

- `dotnet-brainfuck-mcp`: `brainfuck_run` and `brainfuck_step` now accept a custom syntax, in the Whitespace tools' shape: a `syntax` argument (`"standard"` by default, `"ook"`, or `"custom"`) plus an `alphabet` object (`{incrementPointer, decrementPointer, incrementCurrent, decrementCurrent, output, input, begin, end}`; the object alone also means custom). Alphabet tokens must be non-empty and pairwise distinct (`BrainfuckAlphabet.Create` validation) and at most 1,024 characters each; multi-character tokens resolve by longest match and other text is a comment. The tools are no longer default-syntax only: a custom-alphabet state token (for example from a CLI step command) resumes here, because the token stores its syntax — on resume the stored syntax is authoritative, so `syntax`/`alphabet` may be omitted, re-specifying the same syntax is allowed, and a different one is `invalid_request`. A legacy-syntax token (a disabled/empty or duplicate command token, which an alphabet cannot express) is still `invalid_request` on resume. Next/last instructions in step results remain the standard command characters.
- `dotnet-brainfuck`: added `--syntax-preset standard|ook` (case-insensitive), selecting the base syntax the individual `--syntax-*` options override one token at a time (for example an Ook program with only the output token replaced); it applies to the interactive root execution, `parse`, `step`, and bounded root execution, and the effective syntax is stored in issued state tokens as before, so resuming with the same preset is accepted and a different syntax is an error. `--syntax-preset` cannot be combined with `--syntax-no-use-default-value`, and an unknown preset name is an error on every surface. An individual option given an empty value still counts as unspecified and keeps the base (preset or default) token. `BrainfuckOptionBinder` gains a constructor overload taking the preset option, a ten-option `Deconstruct`, and `GetSyntaxValidationError`; the existing constructor and nine-option `Deconstruct` are unchanged.
- `dotnet-brainfuck` / `dotnet-brainfuck-mcp`: state tokens can now be inspected read-only as JSON — the CLI `state <token> [--source TEXT]` subcommand prints the envelope alone, and the new MCP `brainfuck_state` tool returns it in its `state` field (`status` `completed`/`invalid_request`). The envelope uses one- or two-character keys with null/false/0 fields omitted, in the order `v` (format version, `1`), `lg` (language tag, `1` = Brainfuck), `sr` (embedded source) or `sh` (source hash hex of a hash-only token), `sy` (preset name, currently only `"ook"`) or `cu` (custom alphabet keyed by the standard command characters `> < + - . , [ ]`; neither means the default syntax, and a legacy syntax is reported as stored), `st` (cumulative steps), `ic` (cumulative input consumed), `cl` (input closed), and `x` (machine state: `pc` instruction index, `tp` tape pointer, `t` tape cells as a numeric array with trailing zeros trimmed, `tl` full tape length when trimmed, `lc` last command code). Inspection is read-only (no JSON-to-token direction): a hash-only token needs no source (the hash is reported; a supplied source is still checked), and a completed state is accepted even though resume decoding requires a next instruction. A malformed token prints the `invalid_request` JSON and exits `1` on the CLI. The MCP server instructions and the registry description now mention the third tool.
- `Esolang.Brainfuck.Processor` (net10.0 and later): `BrainfuckStateToken.TryInspect` shapes a token as the state JSON envelope (`BrainfuckStateJson` with `BrainfuckStateJsonCustomAlphabet`/`BrainfuckStateJsonMachineState`, short `JsonPropertyName` keys, `ToJsonString()` for the compact form) `BrainfuckStateToken.ToStateJson` shapes a decoded snapshot the same way, and a `TryDecode` overload taking a `BrainfuckStateTokenSyntaxPolicy` (`DefaultOnly`/`AlphabetOnly`/`Any`) expresses the MCP tools' alphabet-only resume policy, which the `allowCustomSyntax` form cannot. No Abstractions change: the envelope is duplicated language-side, as in the other Esolang-NET languages.

- `Esolang.Brainfuck.Generator`: two new warnings. BF0017 reports the legacy token-field form (token fields on `GenerateBrainfuckMethodAttribute` without `Syntax`), which is deprecated in favour of the alphabet forms (`Syntax = BrainfuckSyntax.Custom` with all eight token fields, a predefined `Syntax`, or `BrainfuckDefaults`); the diagnostic comes from the generator rather than `[Obsolete]` on the token fields, because `Syntax = Custom` requires the same fields and that regular use must not warn. Generation continues with the legacy semantics unchanged, and a legacy form relying on omitted fields taking the standard token, an empty field disabling a command, or duplicate tokens has no alphabet equivalent (the message says so). BF0018 reports unbalanced brackets in the parsed source (counts of unmatched Begin/End in the message): an unmatched bracket is generated as a no-op, the same fall-through the Processor defines, so it is a warning rather than an error, and it is suppressed when pairing is impossible by construction (a disabled bracket token, which makes brackets in the source act as comments, or a bracket token duplicated by another command token). The UseConsole sample's custom-token method and the coverage probe now use `Syntax = BrainfuckSyntax.Custom`; the sample's emoji program also gained its two missing closing brackets, which BF0018 found.
- `Esolang.Brainfuck.Parser` / `Esolang.Brainfuck.Processor`: `ReadOnlyMemory<char>` source forms matching the existing `string` ones — `BrainfuckSequenceEnumerable.FromAlphabet(ReadOnlyMemory<char>, BrainfuckAlphabet, ...)` (the slice is retained as-is, not copied; there is no `ReadOnlySpan<char>` form because the parser retains the source), `BrainfuckProcessor.FromAlphabet(ReadOnlyMemory<char>, BrainfuckAlphabet)`, and `BrainfuckProcessor` constructors taking `ReadOnlyMemory<char>` with no options, `IBrainfuckOptions?`, or `BrainfuckOptions` (the processor parses immediately and retains no source text). Existing calls stay unambiguous: a `string` argument still binds to the `string` forms, and the `string` forms carry `[OverloadResolutionPriority(1)]` (polyfilled for netstandard) so a `null`/`default` literal — which converts to both `string` and `ReadOnlyMemory<char>` — keeps binding to `string` instead of becoming CS0121 (compilers older than C# 13 ignore the priority and report the ambiguity for such literals).

### Deprecated

- `Esolang.Brainfuck.Parser`: `BrainfuckOptions`, `IBrainfuckOptions`, and `BrainfuckOptionsDefault` are now `[Obsolete]` (warning, not error), superseding the 4.1.0 note that the legacy form was not obsolete. The message points at `BrainfuckAlphabet` (`Standard`/`Ook`, `Create`, and the `FromAlphabet` factories) and states that a syntax disabling a command (empty token) or duplicating a token has no `BrainfuckAlphabet` equivalent and keeps working only through the legacy form. Semantics are unchanged: the legacy form remains the internal syntax representation (generator resolution result, step engine, state-token storage, CLI `--syntax-*`), and the repository's own uses carry file-scoped CS0618 suppressions with that rationale (the legacy type is woven through those files as the stored syntax representation); test projects suppress CS0618 in `Directory.Build.props` because they deliberately cover the legacy API, with the deprecation itself asserted by reflection.

### Changed

- Version set to `4.2.0`, aligned with the shared Abstractions 4.2.0 release. Updated `Esolang.Generator.Abstractions`, `Esolang.Interpreter.Abstractions`, and `Esolang.Processor.Abstractions` dependencies to `4.2.0`.
- `dotnet-brainfuck` / `dotnet-brainfuck-mcp` (shared step engine): `--timeout-ms` / `timeoutMs` now bounds execution only; the timeout is armed after the source is parsed instead of before, so a timeout can no longer fire during parsing and report a default machine state with a token for a program that never started. Host cancellation still applies to parsing. The timeout tests use `timeoutMs: 1` (and an unreachable step budget on the CLI), which is deterministic under the new arming instead of racing the step cap at 200 ms.
- Documentation: README version notes are unified — each README states it describes 4.2.0 and lists the features that are new in 4.2.0 (the Generator and Parser READMEs gained the note). The Generator and Parser READMEs no longer describe the legacy form as not obsolete.
- CI: the `dotnet.yml` Pack step is followed by a `.snupkg` existence assertion (Parser, Processor, and the two portable tool packages; the Generator and pointer packages have symbols disabled by design), and `aot.yml` now probes the osx-x64, osx-arm64, and `any` MCP packages with initialize/tools-list next to the existing win-x64 smoke (osx-x64 under Rosetta on the arm64 runner; `any` through a wrapper running its dll with the SDK's dotnet host), so every packed MCP shape is launched in PR CI.

## [4.1.2] - 2026-12-22

### Changed

- Version set to `4.1.2`, aligned with the shared Abstractions 4.1.2 release. Updated `Esolang.Generator.Abstractions`, `Esolang.Interpreter.Abstractions`, and `Esolang.Processor.Abstractions` dependencies to `4.1.2`, which escapes keyword names in binder expressions and fixes logger auto-detection accessibility.

### Added

- `dotnet-brainfuck-mcp`: the MCP server is now also distributed as per-platform MCP Bundles (.mcpb) — `dotnet-brainfuck-mcp-<tag>-<rid>.mcpb` for `win-x64`, `linux-x64`, `osx-x64`, and `osx-arm64`, attached to each GitHub Release with build-provenance attestation — for bundle-capable MCP clients without a .NET SDK. Each bundle wraps the same standalone Native AOT executable as the release asset of that RID, with a manifest whose static `initialize` / `tools/list` responses are captured from the linux-x64 build (the tool definitions are platform-independent) and whose description points at the `dnx dotnet-brainfuck-mcp` fallback for platforms or architectures without a bundle. The MCP Registry submission now registers the four bundles (`registryType: "mcpb"`, asset URL and SHA-256 computed at publish time) alongside the existing NuGet package; the repository `server.json` remains NuGet-only.

### Fixed

- `Esolang.Brainfuck.Generator`: keyword-named methods, parameters, and containing types (for example `partial class @class` with `partial string @event(string @class)`) now compile in both the success path and the throwing error stub; the generated declaration escapes keyword and contextual-keyword identifiers instead of emitting the bare keyword. Generated local names (and the `AsMemory` local function) no longer collide with user names in scope: when a parameter, a method type parameter, or a containing-type member already uses a generated name (for example a `string stack` input parameter, a `<stackIndex>` type parameter, or a logger field named `stack`), every generated local is prefixed until it is unique, instead of failing with CS0136/CS0412 or shadowing the member. The generated `StreamReader` construction now qualifies `global::System.Text.Encoding`, so a member or type parameter named `System` no longer breaks it. The `[EnumeratorCancellation]` placement for `IAsyncEnumerable<byte>` methods now matches the shared binder's cancellation-token name in both its raw and escaped (`@event`) forms, so a keyword-named token keeps the attribute when Abstractions starts returning escaped names; token references in the generated body are likewise escaped at emission, which is idempotent for the escaped form.

## [4.1.1] - 2026-12-21

### Changed

- Version set to `4.1.1`, aligned with the shared Abstractions 4.1.1 release. Updated `Esolang.Generator.Abstractions`, `Esolang.Interpreter.Abstractions`, and `Esolang.Processor.Abstractions` dependencies to `4.1.1`, which includes a fix to the binder's automatic logger detection.

### Fixed

- Generator README: corrected the documented logger detection order. Class fields are searched before primary constructor parameters; a primary constructor parameter is used only for instance methods, and parameters of an ordinary (non-primary) constructor are not detected.

- CI: the coverage job now adds the GitHub Packages NuGet source like the other jobs, so it can restore a just-released Abstractions version before NuGet.org promotion.

## [4.1.0] - 2026-12-21

### Added

- `Esolang.Brainfuck.Parser`: added `BrainfuckAlphabet` and `BrainfuckSyntax` (namespace `Esolang.Brainfuck.Parser`, mirroring `Esolang.Whitespace.Parser.WhitespaceAlphabet`/`WhitespaceSyntax` the generator emits its own internal `Esolang.Brainfuck.BrainfuckSyntax` for attribute use, so when both namespaces are imported the unqualified name is ambiguous and the runtime enum must be qualified) — the improved settings method backported from Whitespace. An alphabet is a validated, self-contained set of the eight command tokens: predefined presets `Standard` (`> < + - . , [ ]`) and `Ook` (the Ook! dialect), plus `BrainfuckAlphabet.Create(...)` for custom tokens, which must be non-empty and pairwise distinct (prefix tokens are allowed and resolved by longest match). `BrainfuckSequenceEnumerable.FromAlphabet(...)` and `BrainfuckProcessor.FromAlphabet(...)` accept an alphabet directly (factories rather than constructor overloads, so existing `null`-options constructor calls stay unambiguous), and `ToOptions()`/`FromOptions(...)` convert to and from the legacy `BrainfuckOptions` form. The legacy form is unchanged and not obsolete: empty strings still disable a command and duplicates keep the parser's deterministic resolution there, while in an alphabet an empty or duplicate token is an error (`FromOptions` therefore throws for options that disable a command). State tokens are unaffected: an alphabet converts to the same eight syntax strings a token already stores.
- `Esolang.Brainfuck.Generator`: generated methods can select an alphabet with the new `Syntax` field on `GenerateBrainfuckMethodAttribute` (`BrainfuckSyntax.Standard`, `BrainfuckSyntax.Ook`, or `BrainfuckSyntax.Custom` together with all eight token fields), and `BrainfuckDefaultsAttribute` (assembly, class, or struct) shares an alphabet specification with every generated method in that scope. Resolution order is method, then containing type from innermost to outermost, then assembly, then the standard alphabet; each scope is self-contained and tokens are never composed across scopes. Token fields without `Syntax` remain the legacy form with its existing semantics (omitted fields take the standard token, empty disables a command, duplicates resolve deterministically) and win over defaults as a method specification. New diagnostics: BF0013 (invalid alphabet specification: undefined `Syntax` value, incomplete/invalid custom alphabet, or a `BrainfuckDefaults` that specifies nothing or token fields without `Syntax = BrainfuckSyntax.Custom`) and BF0014 (conflicting specification: a predefined `Syntax` combined with token fields in the same scope), both errors with a throwing error stub. The error stub now emits its message as an escaped string literal, so diagnostic details containing arbitrary token text (quotes, backslashes) cannot break the generated code.

### Changed

- Version set to `4.1.0`, aligned with the shared Abstractions 4.1.0 release. Updated `Esolang.Generator.Abstractions`, `Esolang.Interpreter.Abstractions`, and `Esolang.Processor.Abstractions` dependencies to `4.1.0`, which adds the `StateTokenLanguage.Whitespace` tag and Span forms of the state token codec; the token format and Brainfuck tokens are unchanged.
- `Esolang.Brainfuck.Processor` / `dotnet-brainfuck` / `dotnet-brainfuck-mcp`: whole-program execution (`BrainfuckProcessor.RunAsyncEnumerable`, `RunAndOutputStringAsync`, and the shared step engine behind the MCP `brainfuck_run` / `brainfuck_step` tools and the CLI bounded/step execution) now runs on an internal mutable machine (growable `byte[]` tape, switch dispatch, lazily precomputed bracket jump table) instead of allocating a command record per instruction and copying the whole tape on every cell write (`ImmutableArray.SetItem`) and tape growth (`Add`). The public surface is unchanged: `BrainfuckContext` still carries an `ImmutableArray<byte>` tape, the `SequenceCommands` records still execute single instructions against a context, and event order, step counting, input/output accounting, cancellation points, unmatched-bracket fall-through, and state-token contents are preserved (the immutable context is materialized only at observation boundaries such as a step-engine stop point). Measured with `GC.GetAllocatedBytesForCurrentThread` (Release, .NET 11, processor instance reused so its bracket jump table is cached after the first run): Hello World (906 steps) via `RunAndOutputStringAsync` drops from 58,360 to 320 allocated bytes per run, a 66,666-step loop program from 4,231,616 to 296 bytes, and 20,000 increments on a 513-cell tape from 12,011,025 to 2,457 bytes; the step engine (including parsing) drops from 59,928 to 2,728 bytes for Hello World.

### Fixed

- `Esolang.Brainfuck.Generator`: generic generated methods now compile. The emitted implementation (and the throwing error stub for a rejected signature) repeats the defining declaration's type parameter list and `where` constraints; previously neither was emitted, so every generic method failed in the consumer's build with CS0759/CS8795 (and a keyword-named type parameter such as `<@event>` was not escaped in a containing type's generated partial part, failing with CS0264/CS1001). Containing-type constraints remain on the user's partial part only, as partial types carry constraints on one part. The generated declaration's modifiers now also match the defining declaration (omitted accessibility on a classic partial method, `unsafe`, and `readonly`), which previously failed with CS8799/CS0764/CS8663, and the error stub's generated partial part of an `unsafe` containing type is now `unsafe` too, so a stub naming a pointer parameter no longer fails with CS0214 (the success path deliberately does not copy it, so `await`/`yield` bodies in an `unsafe` containing type still compile).

## [4.0.1] - 2026-12-18

### Changed

- Version set to `4.0.1`. The `Esolang.Generator.Abstractions`, `Esolang.Interpreter.Abstractions`, and `Esolang.Processor.Abstractions` dependencies remain at `4.0.0`.
- `dotnet-brainfuck` / `dotnet-brainfuck-mcp`: the top-level NuGet packages are now RID pointer packages (no implementation, only a `DotnetToolSettings.xml` listing the RID packages), so `dotnet tool install` and `dnx` automatically download the matching Native AOT package (`win-x64` / `linux-x64` / `osx-x64` / `osx-arm64`) instead of the portable DLL build, falling back to the framework-dependent `any` package on unlisted platforms. The MCP pointer package keeps the `McpServer` package type and `.mcp/server.json` for MCP Registry validation. The release workflow verifies the pointer shape and that every pointed-at RID package exists before staging, and CI's tool E2E now installs through the pointer and asserts the runner's RID package was selected.
- CI: the release workflow now extracts the standalone Native AOT executables for `dotnet-brainfuck` and `dotnet-brainfuck-mcp` (win-x64, linux-x64, osx-x64, osx-arm64) from the RID-specific tool packages and uploads them to the GitHub Release as `dotnet-brainfuck[-mcp]-<tag>-<rid>[.exe]`, instead of adding them by hand after the release (as was done for v4.0.0).

## [4.0.0] - 2026-12-18

This is the stable 4.0.0 release, consolidating the changes developed during the 4.0.0 prerelease line (tracked against the shared Abstractions alphas, up to 4.0.0-alpha.4); see the 4.0.0-alpha.2 section below for the step events (`emitStepEvents`) introduced since 3.2.2, and this section for the step execution, state tokens, and other changes since then.

### Added

- `dotnet-brainfuck`: the pointer-decrement syntax option now also accepts the correctly spelled `--syntax-decrement-pointer`; the historical misspelling `--syntax-dencrement-pointer` is kept as an alias.
- `dotnet-brainfuck`: added a `step` subcommand, the CLI counterpart of the MCP `brainfuck_step` tool with the same semantics (stateless re-execution up to a total `--steps` count, default 1,000, `0` for the initial state; `--input TEXT` in full or `--input -` for stdin, exhausting it stops with `waiting_input` unless `--input-closed` declares EOF as NUL) and, under `--json`, exactly the same result shape including `stateToken`. Program output (exact bytes) goes to stdout and the status/tape/stateToken report to stderr. There are no MCP-style server caps: `--steps` is unlimited and `--timeout-ms` / `--max-output-bytes` apply only when given. Exit codes: `completed`/`paused`/`output_limit` 0, `waiting_input` 3, `timeout` 124, errors 1 (malformed tokens included, as `invalid_request` JSON under `--json`). Custom syntax (`--syntax-*`) is supported and stored in issued tokens.
- `dotnet-brainfuck`: state tokens can now be resumed from the CLI, in `step --state <token> [--advance-steps N]` (source optional when the token embeds it, hash-only tokens require the source again) and in bounded root execution (`--state <token> [--max-steps N]`, also `--input` / `--input-closed` / `--json` / `--timeout-ms` / `--max-output-bytes` from source), which reports status and a fresh state token on stderr or as the MCP `brainfuck_run` JSON shape. Tokens are interchangeable with the MCP tools, except custom-syntax tokens, which only the CLI resumes (the token stores the effective syntax, so resuming needs no syntax options; explicitly specifying a different syntax is an error). The interactive root execution without bounded-execution options is unchanged.
- `Esolang.Brainfuck.Processor` (net10.0 and later): added the state token API — `BrainfuckStateToken.TryIssue`/`TryDecode` with `BrainfuckStateSnapshot`, on top of the shared envelope codec from `Esolang.Processor.Abstractions` (`StateTokenFormat`, `StateTokenBase58`, `StateTokenPayloadWriter`/`Reader`, `StateTokenError`). A state token is an opaque, compressed, base58-encoded snapshot of the machine state (tape, pointer, instruction index, cumulative steps and input consumption, input-closed flag, and the source embedded or as a SHA-256 hash prefix) that resumes execution incrementally across calls or processes, so the MCP server and the CLI can resume from the same state. A `TryIssue` overload taking `BrainfuckOptions` stores the effective custom syntax (all eight strings) in the token and `TryDecode` returns it as `BrainfuckStateSnapshot.Options`, re-parsing the source with that syntax, so the CLI `step` subcommand can issue and resume custom-syntax tokens; the default syntax is stored as a flag with no strings, and a custom syntax is stored in full even in hash-only tokens (the hash covers only the source, since the syntax is needed to re-parse it). Empty syntax strings disable that command and duplicates keep the parser's deterministic resolution; each syntax string is limited to 1,024 characters and must not contain unpaired surrogates. The envelope format (magic, version, language tag, compression/source flags, CRC32, base58) is shared across the Esolang-NET languages. The API is not available on netstandard2.0/2.1 (the shared codec uses Brotli, and the payload code uses `SHA256.HashData`).
- `dotnet-brainfuck-mcp`: `brainfuck_step` now also supports incremental execution through state tokens, alongside the stateless re-execution mode. Continuable results (`paused`, `waiting_input`, `timeout`, `output_limit`) carry an opaque `stateToken` (compressed, base58-encoded machine state: tape, pointer, instruction index, cumulative steps and input consumption, and the source embedded by default or as a SHA-256 hash prefix with `includeStateSource: false`); passing it back as `state` with `advanceSteps` (default 1,000, capped at 100,000,000) resumes from that exact state, with `input` carrying only appended input and output reporting only the increment. `steps` and `state` are mutually exclusive, `source` may be omitted when the token embeds it (a supplied source must match), and tampered, oversized, or other-language tokens are `invalid_request` with distinct error wording. When a state is too large to serialize, `stateToken` is `null` and `stateTokenUnavailableReason` explains why; `completed` results carry no token. The token envelope format (magic, version, language tag, compression/source flags, CRC32, base58) is shared across the Esolang-NET MCP servers.
- `dotnet-brainfuck-mcp`: `brainfuck_run` now also accepts a `state` argument (a `stateToken` from an earlier `brainfuck_step` or `brainfuck_run` result) and resumes execution from that state for up to `maxSteps` more instructions in that call, so an initial token from `brainfuck_step` with `steps: 0` can be run to completion without repeating the source. `source` is optional when the token embeds it, required and hash-checked for hash-only tokens, and must match an embedded source when supplied; mismatches are `invalid_request`. Input follows the same append convention as `brainfuck_step` (input starting at the previous `inputConsumed` offset; appending is rejected when the token was issued with the input closed, and a run that has already delivered EOF as NUL issues its continuation token with the input closed). Output is only the increment produced by the resuming call, while `steps` and the new `inputConsumed` result field are cumulative across resumes, and a new `inputClosed` result field on both tools reports whether the input is closed at the stop point. Continuable `brainfuck_run` results (`step_limit`, `timeout`, `output_limit`) now also carry a fresh `stateToken` (plus `stateTokenUnavailableReason`, and an `includeStateSource` argument mirroring `brainfuck_step`) for resuming in either tool; `completed` and `invalid_request` results carry none. Both tools remain default-syntax only: a custom-syntax token is `invalid_request` rather than being resumed and re-issued as default syntax.

- `dotnet-brainfuck-mcp`: added a `brainfuck_step` tool for debugging. It statelessly re-executes the program from the start up to a requested total step count (`steps`, default 1,000, capped at 100,000,000; `0` observes the initial state) and returns the machine state at that point (tape window of radius 32 around the pointer, pointer, cell, sequence index, next and last instruction) together with the full output from the start and the consumed input byte count. Exhausting the supplied input stops before the input instruction with status `waiting_input` (append input and call again to continue); passing `inputClosed: true` declares the input complete and reads past the end yield NUL as in `brainfuck_run`. This is the prototype for the shared `*_step` shape across the Esolang-NET MCP servers.
- `Esolang.Brainfuck.Generator`: added BF0012 (Hidden), the output-side counterpart of BF0009, reported when the Brainfuck source contains no output command (`.`) but the method provides a `TextWriter`/`PipeWriter` parameter, which is then simply left unused. Output-related return types without an output command remain an intentional signature (null/empty result) and are not reported.

### Changed

- `dotnet-brainfuck` / `dotnet-brainfuck-mcp`: the bounded run/step execution core (step counting, input handling, state reporting, state-token issuance/resumption, and the result records) moved into a shared internal project, `Interpreter.Step` (`Esolang.Brainfuck.Interpreter.Step`), referenced by both tools and bundled into both tool packages (not packed as its own NuGet package), so the MCP tools and the CLI cannot drift apart in semantics or JSON shape. Host policy stays with the hosts: the MCP server keeps its caps and default-syntax-only rule, the CLI is uncapped unless limits are given and accepts custom-syntax tokens. The MCP server instructions now mention CLI token interchange.
- `dotnet-brainfuck`: `--syntax-*` options are now recursive, so they can be given after a subcommand as well as before it (`dotnet-brainfuck step AAB --syntax-increment-current A ...` and the documented `parse` example now work as written).
- Documentation: the Generator README (and the root README) now state by design that generated methods have no step counting, `MaxSteps`, `StepEvent`, resource limits/gates, or state capture/state tokens — a compile-time-embedded program is a different trust boundary from the Processor/MCP/CLI hosts, the tape and pointer are local variables, and `ILogger` `Trace` is the only observation point — including the semantic differences (end of input leaves the cell unchanged in generated methods, while Processor-based hosts write NUL or stop with `waiting_input`; comment characters count as steps only in the Processor-based hosts).
- Documentation: README/source-comment audit fixes ahead of 4.0.0 — the root README gained an MCP/CLI step-execution and state-token overview and a corrected Generator signature table (input `string`/`TextReader`/`PipeReader`, output `TextWriter`/`PipeWriter`, `CancellationToken`, `ILogger`/`ILogger<T>`, and the full return-type list including `Task`/`ValueTask` and the nullable string forms; the unsupported `byte[]?` input is gone), the Generator README signature table/combination rules now match the generator (including that a no-output source yields `null` only for nullable string returns and the empty string otherwise, compilable `using`s in the signature-pattern and logger examples, and a new `Rules/BF0010.md` for the previously broken diagnostics link), `Rules/BF0003.md` namespace corrections (`System.IO.Pipelines.PipeReader`/`PipeWriter`), install instructions unified without `--prerelease` for the 4.0.0 release with a short note where step/state-token features are described (new in 4.0.0, not in 3.2.2), the MCP Registry `server.json` description now mentions `brainfuck_step` and state tokens, empty XML documentation tags filled in, the `brainfuck_step` XML parameter docs aligned with the tool description, and assorted comment typos and commented-out code removed.
- Documentation and samples: the Generator quick-start examples (root and Generator READMEs) and the `samples/Generator.UseConsole` sample now declare the generated methods on `static partial class Program` below their top-level statements, merging with the compiler-generated `Program` class, instead of on a separate sample class; the `dotnet-brainfuck-mcp` entry point was likewise rewritten from an explicit `static async Task<int> Main()` to top-level statements with an `[ExcludeFromCodeCoverage] static partial class Program` declaration, and the `dotnet-brainfuck` entry point's `Program` declaration is now `static partial`. Also fixed the Generator README's sample run command to target `net11.0` (the sample no longer targets `net8.0`) and closed its logger example code fence.
- Updated `Esolang.Generator.Abstractions`, `Esolang.Interpreter.Abstractions`, and `Esolang.Processor.Abstractions` dependencies to `4.0.0`, which adds the shared state token base (`StateTokenLanguage` on every target framework; the `StateTokenFormat` envelope codec, `StateTokenBase58`, `StateTokenPayloadWriter`/`Reader`, and `StateTokenError` on net10.0 and later) that the state token API above is built on, and fixes base58 encoding of inputs past the chunk power table (large state tokens); only the Brainfuck payload lives in this repository.
- Version set to `4.0.0`, aligned with the shared Abstractions 4.0.0 release.
- `Esolang.Brainfuck.Generator`: generated locations (the generated methods, the `GenerateBrainfuckMethodAttribute` class, and the shared `ListDummyHelper`/`LoggerUtilities` helpers) now carry `[GeneratedCode("Esolang.Brainfuck.Generator", "<version>")]`, with the version read from the generator assembly's informational version at generation time. Coverage tools can now include or exclude the generated code by attribute instead of by file-name pattern; this repository's coverage probe keeps measuring it.
- CI: coverage reports are now written to the solution-level `TestResults` directory via an absolute `--results-directory` (GUID-named cobertura files, one per test project) instead of per-project `--coverage-output` paths, matching the Abstractions repository.
- `Esolang.Brainfuck.Generator`: the generated partial type declaration no longer copies the containing type's accessibility, `static`, or `abstract` modifiers (it is now emitted as `partial class Name`, matching the Piet and Funge generators; `sealed` was already not copied). The record/struct kind (`record`, `readonly`, `ref`) is still copied so the generated part declares the same kind of type, and a record class is now emitted as `partial record Name` instead of the C# 10 `partial record class Name` syntax. The omitted modifiers are carried by the user's own partial declaration, so generated code for `public`/`internal`/`static`/`abstract`/`sealed` containing types (including nested `private`/`protected` types) still merges and compiles.
- `Esolang.Brainfuck.Generator`: BF0007/BF0008 (the source requires output/input but the method provides no output/input mechanism) are now errors instead of hidden diagnostics, and the generator emits the throwing error stub for them. Previously the method body was emitted anyway with an empty variable name for the absent reader/writer, so the consumer build failed with syntax errors (CS1001/CS1525) in generated code and no visible diagnostic pointing at the signature.
- `Esolang.Brainfuck.Generator`: the BF0010 language-version threshold is now C# 9.0 instead of C# 8.0. The generated code has always required C# 9.0 — the emitted implementation is an extended partial method (accessibility modifier, non-void returns) and loops use the `is not` pattern — so C# 8.0 projects now get the warning instead of unexplained CS8400 errors in generated code.

### Fixed

- `Esolang.Brainfuck.Generator`: nullable reader/writer parameters (`TextReader?` / `PipeReader?` / `TextWriter?` / `PipeWriter?`) no longer produce CS8602/CS8604/CS8611 warnings in the generated code; a null argument is treated as `TextReader.Null` / `TextWriter.Null` (input reads as EOF, leaving the cell unchanged; output is discarded), and the generated partial declaration now preserves nullable annotations on parameter and return types.
- `Esolang.Brainfuck.Generator`: fixed several generated-method shapes found by executing generated code in a coverage probe: `IAsyncEnumerable<byte>` methods with a `CancellationToken` parameter now emit `[EnumeratorCancellation]` (previously CS8425); `int`/`Task<int>`/`ValueTask<int>` methods with a `TextWriter` output parameter and an output command now return `0` (previously CS0161); a generic containing type parameter named `T` no longer collides with the generated `AsMemory` helper; repeated `PipeReader` input commands retain the unread remainder of the last buffer instead of advancing past it (previously the second input could fault with "Reading is already in progress"); input-only `Task<string?>`/`ValueTask<string?>` methods return `null` instead of `""`. The string/TextWriter epilogues were also simplified to drop unreachable branches.
- CI: coverage results are now published to the job summary and maintained as a single PR comment, and generated-code coverage is measured separately through a `Generator.CoverageProbe` project that compiles and executes methods emitted for many shapes (97.37% of generated lines when introduced, gated by a 97% ratchet plus a generated-line-count floor).
- `Esolang.Brainfuck.Processor`: fixed tape growth in `IncrementPointerCommand`, which keyed extension of the tape off the instruction index instead of the tape index. Programs that move right more often than the instruction count grows (for example a loop such as `+[>+]`) ran off the end of the tape and faulted; the tape now extends whenever the pointer moves past its current end. Moving left at the first cell remains a no-op, matching the Generator.
- `Esolang.Brainfuck.Generator`: moved the BF0011 diagnostic, shipped in 2.0.0, from `AnalyzerReleases.Unshipped.md` to a `Release 2.0.0` section in `AnalyzerReleases.Shipped.md`, so the analyzer release tracking matches the released diagnostics; no diagnostic behavior changes.
- `Esolang.Brainfuck.Generator`: generated partial declarations for containing types that are non-generic types nested in a generic type no longer emit an empty type-parameter list (`partial class Inner<>`, which failed with CS1001/CS0759), variance modifiers on a containing interface are now copied (`partial interface I<out T>`; omitting them failed with CS1067), and a record containing type in a C# 9.0 project no longer gets the C# 10 `partial record class` syntax (see the Changed entry above).

## [4.0.0-alpha.2] - 2026-12-15

### Added

- `Esolang.Brainfuck.Processor`: added an `emitStepEvents` parameter to `BrainfuckProcessor.RunAsyncEnumerable` (`RunAsyncEnumerable(bool emitStepEvents = false, CancellationToken cancellationToken = default)`, following the `IEventProcessor` interface; the cancellation token moved after it); when enabled, an `IOEvent.StepEvent` is yielded after each executed instruction, following any I/O event that instruction produced. One step is one executed instruction, matching the `steps` count reported by `dotnet-brainfuck-mcp`.

### Changed

- Updated `Esolang.Generator.Abstractions`, `Esolang.Interpreter.Abstractions`, and `Esolang.Processor.Abstractions` dependencies to `4.0.0-alpha.2`, which adds `IOEvent.StepEvent` and the `emitStepEvents` parameter on `IEventProcessor.RunAsyncEnumerable`.
- Version aligned to `4.0.0-alpha.2` with the shared Abstractions and Piet prerelease line.

## [3.2.2] - 2026-12-15

### Fixed

- `dotnet-brainfuck-mcp`: corrected the MCP Registry server name casing to `io.github.Esolang-NET/brainfuck-mcp` (and the matching `mcp-name` ownership marker in the package README). The registry's GitHub namespace permission check is case-sensitive against the organization login, so the lowercase name from 3.2.1 was rejected with 403 on publish.

## [3.2.1] - 2026-12-15

### Changed

- `dotnet-brainfuck-mcp`: prepared for listing in the official MCP Registry. Added the ownership-verification marker (`mcp-name: io.github.esolang-net/brainfuck-mcp`) to the package README, corrected `registryBaseUrl` in `.mcp/server.json` to `https://api.nuget.org/v3/index.json`, and added `"runtimeHint": "dnx"` so registry clients invoke the server via `dnx`.

## [3.2.0] - 2026-12-15

### Added

- Added `dotnet-brainfuck-mcp` (`Esolang.Brainfuck.Interpreter.Mcp`): a Model Context Protocol (MCP) server over stdio exposing a single `brainfuck_run` tool for one-shot Brainfuck execution with step, time, and output limits. Input text is encoded as UTF-8 and fed byte by byte; output is returned as UTF-8 text plus base64 bytes. It ships as a separate Native AOT dotnet tool package with the `McpServer` package type and `.mcp/server.json`, keeping the MCP SDK out of the `dotnet-brainfuck` CLI binary.

### Changed

- Version aligned to `3.2.0` across the Esolang-NET language repositories (Brainfuck, Piet, and Funge); `3.1.0` was skipped for this repository. The shared Abstractions dependencies remain at `3.0.0`.
- `dotnet-brainfuck`: enabled `StripSymbols` for Native AOT tool packages, separating native symbols into a `.dbg` file instead of embedding them in the executable, and excluding symbol files from the publish output so they are not shipped in the RID tool packages. This reduces the linux-x64 executable from about 9.9 MB to about 3.7 MB.

## [3.0.0] - 2026-12-04

### Added

- Added `.NET 11` (`net11.0`) target framework support across libraries, tests, and `dotnet-brainfuck` CLI tool, and upgraded C# language version to C# 15 (`LangVersion=15`).
- Added package `<Description>` metadata to `Esolang.Brainfuck.Generator`, `Esolang.Brainfuck.Parser`, `Esolang.Brainfuck.Processor`, and `dotnet-brainfuck`.

### Changed

- **Breaking**: Dropped EOL `.NET 8` (`net8.0`) and `.NET 9` (`net9.0`) target frameworks across packages and tests; updated `dotnet-brainfuck` CLI tool to target `net11.0`.
- Updated `Esolang.Generator.Abstractions`, `Esolang.Interpreter.Abstractions`, and `Esolang.Processor.Abstractions` dependencies to `3.0.0`.
- `Esolang.Brainfuck.Interpreter`: included `osx-x64` in `ToolPackageRuntimeIdentifiers` to match the published Native AOT tool packages.
- CI & Release workflows: installed both `.NET 10` and `.NET 11` runtimes, upgraded artifact actions to `v7`/`v8`, added per-RID build provenance attestation, and cleaned up unused `Directory.Build.targets` entries.

## [2.0.5] - 2026-12-03

### Added

- Added SLSA build provenance attestations (`actions/attest-build-provenance`) for `.nupkg` and `.snupkg` artifacts in the release workflow.

### Changed

- Enabled `ContinuousIntegrationBuild=true` during release builds and packing for reproducible builds.

## [2.0.4] - 2026-12-02

### Added

- `Esolang.Brainfuck.Parser`: Added `CancellationToken` support to `BrainfuckSequenceEnumerable` via a new `CancellationToken` init-only property and constructor overloads accepting `CancellationToken`. The token is checked on every `MoveNext()` call and throws `OperationCanceledException` when cancellation is requested.
- `Esolang.Brainfuck.Generator`: `SourceProductionContext.CancellationToken` is now propagated from the source generator pipeline into `BrainfuckSequenceEnumerable` during code generation.
- `Esolang.Brainfuck.Interpreter`: The `parse` sub-command now propagates the CLI cancellation token into `BrainfuckSequenceEnumerable`.

### Changed

- Upgraded the .NET SDK version to `11.0.0` in `global.json` and CI workflows.
- Migrated NuGet.org release workflow to Trusted Publishing (OIDC) and Staged Publishing (`dotnet package stage push`).
- Updated `Esolang.Generator.Abstractions`, `Esolang.Processor.Abstractions`, and `Esolang.Interpreter.Abstractions` package references to `2.0.4`.

### Fixed

- CI: Added `--no-symbols` flag to RID-specific (NativeAOT) package uploads in the release workflow to prevent automatic `.snupkg` uploads for packages without valid symbol packages.

## [2.0.1] - 2026-06-04

### Changed

- `Esolang.Brainfuck.Processor`: Removed `System.IO.Pipelines` package reference (no longer required after event-based I/O migration).
- `Esolang.Brainfuck.Processor`: Removed `Microsoft.Bcl.AsyncInterfaces` package reference from `netstandard2.0` target (no longer required).
- `Esolang.Brainfuck.Processor`: Scoped `System.Collections.Immutable` package reference to `netstandard2.0` and `netstandard2.1` targets only (not needed for .NET 5+).

## [2.0.0]- 2026-06-03

### Added
- `Esolang.Brainfuck.Generator`: Added BF0011 diagnostic for enforcing partial method declaration.
- `Esolang.Brainfuck.Generator`: Integrated `Esolang.Generator.Abstractions` (v2.0.0) for standardized type resolution and shared generator logic.
- `Esolang.Brainfuck.Processor`: Introduced `IOEvent` and `IEventProcessor` for a pure event-based execution model.

### Changed
- **Breaking Change**: Refactored `BrainfuckProcessor` and `BrainfuckContext` to remove direct dependencies on `System.IO.Pipelines` (`PipeReader`/`PipeWriter`).
- **Breaking Change**: Transitioned all `SequenceCommands` (`InputCommand`, `OutputCommand`) to use events instead of direct stream/pipe I/O.
- `BrainfuckProcessor`: Now implements `IEventProcessor` as a partial class, optimizing the execution loop for event-based state transitions.
- `Esolang.Brainfuck.Generator`: Updated code generation to align with the new event-based I/O model while maintaining backward compatibility for supported method signatures.
- Updated all projects to target .NET 10.0, .NET 9.0, and .NET 8.0 where applicable.

### Improved
- Optimized `BrainfuckProcessor` execution performance by streamlining state transitions in the main loop.
- Improved repository independence by standardizing common abstractions into the `Esolang.Abstractions` ecosystem.
- Cleaned up internal project structures and removed redundant dependencies.

### Fixed
- Fixed a packaging issue where `Esolang.Generator.Abstractions` was not correctly included in the `Esolang.Brainfuck.Generator` NuGet package.
- Corrected local reference patterns in samples to ensure consistent behavior between development and production builds.


## [1.1.3] - 2026-05-25

### Added
- `Esolang.Brainfuck.Generator`: Implement logging support for runtime instructions and events (instruction execution).
- `Esolang.Brainfuck.Generator.Tests`: Standardized test utility methods and improved diagnostic logging for test failures.

### Improved
- **Generator**: Refactored the Brainfuck source generator to simplify and unify type analysis logic.
  - Introduced `KnownTypes` struct to cache and centralize type symbol resolution during compilation.
  - Replaced fragile string-based type checks with robust `INamedTypeSymbol` comparisons using `SymbolEqualityComparer`.
  - Restored explicit handling of Nullable reference types (e.g., `string?`) in return type analysis to ensure correct code generation.
- Refactored `MethodGenerator.Initialize` to use tuple deconstruction for cleaner input processing.
- Increased robustness of diagnostic reporting by ensuring proper parameter and return type validation.


## [1.1.2] - 2026-05-09

### Changed

- `Esolang.Brainfuck.Generator` now supports `string`, `Task<string>`, and `ValueTask<string>` as return types.

## [1.1.1]

### Changed

- Package metadata: added NuGet `PackageTags` for packable Brainfuck packages (`Generator`, `Parser`, `Processor`, `dotnet-brainfuck`) to improve search/discovery.
- Fixed a Source Generator load failure where the Generator could not resolve `Esolang.Brainfuck.Parser` at build time; added a `buildTransitive` `.targets` file to ensure Parser assemblies are included as analyzers.
- `Esolang.Brainfuck.Generator`: `PT0008` / `PT0007` Severity `Error`→ `Hidden`

## [1.1.0] - 2026-05-08

### Added

- `Esolang.Processor.Abstractions` (`Esolang.Processor` namespace): shared execution abstractions package (`IProcessor<TProgram>`, `ITextProcessor<TProgram>`, `IPipeProcessor<TProgram>`).
- `Esolang.Brainfuck.Processor/BrainfuckProcessor.IProcessor.cs`: partial implementation for unified execution interfaces, including text/pipe adapter paths.
- `Esolang.Brainfuck.Processor.Tests`: coverage for `RunToEnd(...)` text I/O and `RunToEndAsync(...)` pipe I/O.

### Changed

- `Esolang.Brainfuck.Processor`: `BrainfuckProcessor` now implements `ITextProcessor<ReadOnlyMemory<BrainfuckSequence>>` and `IPipeProcessor<ReadOnlyMemory<BrainfuckSequence>>`.
- `Esolang.Brainfuck.Processor`: switched abstraction source from local `Processor/IProcessor.cs` to `Esolang.Processor.Abstractions` package.
- `Esolang.Brainfuck.Generator`: added return-type support for `int`, `Task<int>`, and `ValueTask<int>` (returns `0` on normal completion).

## [1.0.0] - 2026-05-06

### Added

- Generator: Added C# language version check (BF0010) to warn if below C# 8.0.
- Generator: Added support for `System.IO.TextReader`/`TextWriter` input/output patterns.
- Generator: Added BF0009 (Hidden) diagnostic for unused input parameters.
- Generator: Significantly expanded samples and test coverage (UseConsole sample, more comprehensive tests).
- CI: Added release workflow to GitHub Actions.

### Changed

- Generator: Diagnostic messages and ID structure unified with the Piet project.
- Generator: Clarified signature validation and combination rules.
- All READMEs: Rewritten in English, reorganized, and expanded with install, usage, and API details.
- Build/package baseline: unified repository `Version` to `1.0.0`, unified `LangVersion` to C# 14, and set `AssemblyVersion` / `FileVersion` to `1.0.0.102`.

### Fixed

- Generator: Improved accuracy of duplicate/invalid input/output parameter detection.
- Tests: Target frameworks now auto-switch for Windows/non-Windows environments.

## [0.1.1-preview-1] - 2026-04-16

### Added

- Added Interpreter test project with option binding and command registration tests.
- Added dotnet tool E2E checks in CI for pack/install/run/parse flow (PR workflow).
- Added XML documentation enforcement for packable projects.

### Changed

- Replaced file-based sample app with a csproj-based sample that supports net8.0, net9.0, and net10.0.
- Aggregated generated methods into a single generated source file.
- Updated README files for pre-release consistency and usage guidance.

### Fixed

- Fixed duplicate generated source headers in aggregated generator output.
- Removed unnecessary System.Memory package references.
- Fixed `--syntax-increment-current` option registration in Interpreter CLI.

### Package Notes

- Generator: aggregation output and header deduplication updates.
- Interpreter: new tests, CLI option registration fix, and tool E2E CI coverage.
- Parser: README output text typo corrections.
- Processor: README sample updated to use `BrainfuckProcessor`.

[Unreleased]: https://github.com/Esolang-NET/Brainfuck/compare/v4.2.0...HEAD
[4.2.0]: https://github.com/Esolang-NET/Brainfuck/compare/v4.1.2...v4.2.0
[4.1.2]: https://github.com/Esolang-NET/Brainfuck/compare/v4.1.1...v4.1.2
[4.1.1]: https://github.com/Esolang-NET/Brainfuck/compare/v4.1.0...v4.1.1
[4.1.0]: https://github.com/Esolang-NET/Brainfuck/compare/v4.0.1...v4.1.0
[4.0.1]: https://github.com/Esolang-NET/Brainfuck/compare/v4.0.0...v4.0.1
[4.0.0]: https://github.com/Esolang-NET/Brainfuck/compare/v3.2.2...v4.0.0
[4.0.0-alpha.2]: https://github.com/Esolang-NET/Brainfuck/compare/v3.2.2...v4.0.0-alpha.2
[3.2.2]: https://github.com/Esolang-NET/Brainfuck/compare/v3.2.1...v3.2.2
[3.2.1]: https://github.com/Esolang-NET/Brainfuck/compare/v3.2.0...v3.2.1
[3.2.0]: https://github.com/Esolang-NET/Brainfuck/compare/v3.0.0...v3.2.0
[3.0.0]: https://github.com/Esolang-NET/Brainfuck/compare/v2.0.5...v3.0.0
[2.0.5]: https://github.com/Esolang-NET/Brainfuck/compare/v2.0.4...v2.0.5
[2.0.4]: https://github.com/Esolang-NET/Brainfuck/compare/v2.0.1...v2.0.4
[2.0.1]: https://github.com/Esolang-NET/Brainfuck/compare/v2.0.0...v2.0.1
[2.0.0]: https://github.com/Esolang-NET/Brainfuck/tree/v2.0.0
[1.1.3]: https://github.com/Esolang-NET/Brainfuck/tree/v1.1.3
[1.1.2]: https://github.com/Esolang-NET/Brainfuck/tree/v1.1.2
[1.1.1]: https://github.com/Esolang-NET/Brainfuck/tree/v1.1.1
[1.1.0]: https://github.com/Esolang-NET/Brainfuck/tree/v1.1.0
[1.0.0]: https://github.com/Esolang-NET/Brainfuck/tree/v1.0.0
[0.1.1-preview-1]: https://github.com/Esolang-NET/Brainfuck/tree/v0.1.1-preview-1
