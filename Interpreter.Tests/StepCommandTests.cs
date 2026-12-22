extern alias Mcp;

using Esolang.Brainfuck.Interpreter.Step;
using System.CommandLine;
using System.Globalization;
using System.Text;
using System.Text.Json;
using BrainfuckMcpTools = Mcp::Esolang.Brainfuck.Interpreter.Mcp.BrainfuckMcpTools;

namespace Esolang.Brainfuck.Interpreter.Tests;

// CLI step subcommand and bounded root execution (--state /
// --max-steps), including state-token interchange with the MCP
// tools. Program output is asserted on stdout and the status/state
// report on stderr; --json results are asserted against the MCP
// *_step / *_run field shape.
public class StepCommandTests
{
    sealed record CliResult(int ExitCode, string Stdout, string Stderr);

    static async Task<CliResult> RunCli(params string[] args)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
        var root = new RootCommand().AddBrainfuckCommands();
        var output = new StringWriter();
        var error = new StringWriter();
        var exitCode = await root.Parse(args).InvokeAsync(
            new InvocationConfiguration { Output = output, Error = error });
        return new CliResult(exitCode, output.ToString(), error.ToString());
    }

    static async Task<CliResult> RunCliWithStdin(string stdin, params string[] args)
    {
        var original = Console.In;
        Console.SetIn(new StringReader(stdin));
        try
        {
            return await RunCli(args);
        }
        finally
        {
            Console.SetIn(original);
        }
    }

    static JsonElement ParseJson(string stdout)
    {
        using var document = JsonDocument.Parse(stdout);
        return document.RootElement.Clone();
    }

    static string StateTokenOf(CliResult result)
        => ParseJson(result.Stdout).GetProperty("stateToken").GetString()
            ?? throw new InvalidOperationException("stateToken missing");

    [Test]
    public async Task AddStepCommand_ShouldRegisterStepSubcommand()
    {
        var root = new RootCommand();
        var binder = root.AddDefaultGlobalOptions();

        root.AddStepCommand(binder);

        await Assert.That(root.Subcommands).Contains(v => v.Name == "step");
    }

    [Test]
    public async Task Step_Paused_ShowsStateOnStderrAndToken()
    {
        var result = await RunCli("step", "++[>++<-]>.", "--steps", "10");

        await Assert.That(result.ExitCode).IsEqualTo(0);
        await Assert.That(result.Stdout).IsEqualTo(string.Empty);
        await Assert.That(result.Stderr).Contains("status: paused (steps 10/10)");
        await Assert.That(result.Stderr).Contains("output: 0 bytes (stdout)");
        await Assert.That(result.Stderr).Contains("tape (length 2, pointer 1, cell 2): [0]=1 *[1]=2");
        await Assert.That(result.Stderr).Contains("next: +   last: >");
        await Assert.That(result.Stderr).Contains("input consumed: 0 bytes (input closed: false)");
        await Assert.That(result.Stderr).Contains("stateToken: ");
    }

    [Test]
    public async Task Step_ZeroSteps_ObservesInitialState()
    {
        var result = await RunCli("step", "++", "--steps", "0");

        await Assert.That(result.ExitCode).IsEqualTo(0);
        await Assert.That(result.Stderr).Contains("status: paused (steps 0/0)");
        await Assert.That(result.Stderr).Contains("*[0]=0");
        await Assert.That(result.Stderr).Contains("next: +   last: (none)");
    }

    [Test]
    public async Task Step_DefaultSteps_Is1000()
    {
        var result = await RunCli("step", "+[]");

        await Assert.That(result.ExitCode).IsEqualTo(0);
        await Assert.That(result.Stderr).Contains("status: paused (steps 1000/1000)");
    }

    [Test]
    public async Task Step_StepsBeyondMcpCap_AreNotClamped()
    {
        var result = await RunCli("step", "+.", "--steps", "200000000", "--json");

        await Assert.That(result.ExitCode).IsEqualTo(0);
        var json = ParseJson(result.Stdout);
        await Assert.That(json.GetProperty("status").GetString()).IsEqualTo("completed");
        await Assert.That(json.GetProperty("requestedSteps").GetInt64()).IsEqualTo(200_000_000);
    }

    [Test]
    public async Task Step_Completed_WritesOutputToStdoutOnly()
    {
        var result = await RunCli("step", ",.", "--input", "A", "--steps", "10");

        await Assert.That(result.ExitCode).IsEqualTo(0);
        await Assert.That(result.Stdout).IsEqualTo("A");
        await Assert.That(result.Stderr).Contains("status: completed (steps 2/10)");
        await Assert.That(result.Stderr).Contains("cell 65 ('A')");
        await Assert.That(result.Stderr).Contains("next: (none)   last: .");
        await Assert.That(result.Stderr).Contains("stateToken: (none)");
    }

    [Test]
    public async Task Step_WaitingInput_Exits3()
    {
        var result = await RunCli("step", ",[.,]", "--input", "Hi", "--steps", "100");

        await Assert.That(result.ExitCode).IsEqualTo(3);
        await Assert.That(result.Stdout).IsEqualTo("Hi");
        await Assert.That(result.Stderr).Contains("status: waiting_input (steps 6/100)");
        await Assert.That(result.Stderr).Contains("waiting for input: char");
        await Assert.That(result.Stderr).Contains("input consumed: 2 bytes (input closed: false)");
    }

    [Test]
    public async Task Step_InputClosed_ReadsEofAsNul()
    {
        var result = await RunCli("step", ",.", "--input-closed", "--steps", "10");

        await Assert.That(result.ExitCode).IsEqualTo(0);
        await Assert.That(result.Stdout).IsEqualTo("\0");
        await Assert.That(result.Stderr).Contains("status: completed");
        await Assert.That(result.Stderr).Contains("input closed: true");
    }

    // Console.SetIn is process-global; do not race other tests.
    [Test]
    [NotInParallel]
    public async Task Step_InputDash_ReadsStdinAndClosesInput()
    {
        var result = await RunCliWithStdin("Hi", "step", ",[.,]", "--input", "-", "--steps", "100");

        await Assert.That(result.ExitCode).IsEqualTo(0);
        await Assert.That(result.Stdout).IsEqualTo("Hi");
        await Assert.That(result.Stderr).Contains("status: completed (steps 8/100)");
        await Assert.That(result.Stderr).Contains("input closed: true");
    }

    [Test]
    public async Task Step_Json_HasMcpStepShape()
    {
        var result = await RunCli("step", "++>+.", "--steps", "2", "--json");

        await Assert.That(result.ExitCode).IsEqualTo(0);
        await Assert.That(result.Stderr).IsEqualTo(string.Empty);
        var json = ParseJson(result.Stdout);
        await Assert.That(json.EnumerateObject().Select(p => p.Name).ToArray())
            .IsEquivalentTo(
            [
                "status", "outputText", "outputBase64", "steps", "requestedSteps",
                "truncated", "inputConsumed", "inputClosed", "waitingForInput",
                "state", "stateToken", "stateTokenUnavailableReason", "error",
            ]);
        await Assert.That(json.GetProperty("state").EnumerateObject().Select(p => p.Name).ToArray())
            .IsEquivalentTo(
            [
                "tape", "tapeStart", "tapeLength", "pointer", "cell",
                "sequenceIndex", "nextCommand", "lastCommand",
            ]);
        await Assert.That(json.GetProperty("status").GetString()).IsEqualTo("paused");
        await Assert.That(json.GetProperty("stateToken").GetString()).IsNotNull();
    }

    [Test]
    public async Task Step_TokenResume_AdvancesIncrementally()
    {
        var paused = await RunCli("step", "++>+.", "--steps", "2", "--json");
        var token = StateTokenOf(paused);

        var observed = await RunCli("step", "--state", token, "--advance-steps", "0");
        await Assert.That(observed.ExitCode).IsEqualTo(0);
        await Assert.That(observed.Stderr).Contains("status: paused (steps 2/2)");

        var completed = await RunCli("step", "--state", token, "--advance-steps", "10");
        await Assert.That(completed.ExitCode).IsEqualTo(0);
        await Assert.That(completed.Stdout).IsEqualTo("\u0001");
        await Assert.That(completed.Stderr).Contains("status: completed (steps 5/12)");
    }

    [Test]
    public async Task Step_WaitingTokenResume_AppendsInput()
    {
        var waiting = await RunCli("step", ",[.,]", "--input", "Hi", "--steps", "100", "--json");
        await Assert.That(waiting.ExitCode).IsEqualTo(3);
        var token = StateTokenOf(waiting);

        var completed = await RunCli(
            "step", "--state", token, "--input", "!", "--input-closed", "--advance-steps", "100");

        await Assert.That(completed.ExitCode).IsEqualTo(0);
        await Assert.That(completed.Stdout).IsEqualTo("!");
        await Assert.That(completed.Stderr).Contains("status: completed");
        await Assert.That(completed.Stderr).Contains("input consumed: 3 bytes");
    }

    [Test]
    public async Task Step_ResumeInput_IsRemainderPlusAppended()
    {
        // Paused after consuming "A" of "AB": the resume input starts
        // at the inputConsumed offset, so it is just "B".
        var paused = await RunCli("step", ",,.", "--input", "AB", "--steps", "1", "--json");
        var token = StateTokenOf(paused);

        var completed = await RunCli("step", "--state", token, "--input", "B", "--advance-steps", "10");

        await Assert.That(completed.ExitCode).IsEqualTo(0);
        await Assert.That(completed.Stdout).IsEqualTo("B");
    }

    [Test]
    public async Task Step_ClosedToken_RejectsAppendedInput()
    {
        var paused = await RunCli(
            "step", ",,.", "--input", "A", "--input-closed", "--steps", "1", "--json");
        var token = StateTokenOf(paused);

        var rejected = await RunCli("step", "--state", token, "--input", "B", "--json");

        await Assert.That(rejected.ExitCode).IsEqualTo(1);
        var json = ParseJson(rejected.Stdout);
        await Assert.That(json.GetProperty("status").GetString()).IsEqualTo("invalid_request");
        await Assert.That(json.GetProperty("error").GetString() ?? string.Empty)
            .Contains("inputClosed");
    }

    [Test]
    public async Task Step_InvalidToken_JsonAndHuman()
    {
        var json = await RunCli("step", "--state", "not-a-token", "--json");
        await Assert.That(json.ExitCode).IsEqualTo(1);
        await Assert.That(json.Stderr).IsEqualTo(string.Empty);
        var parsed = ParseJson(json.Stdout);
        await Assert.That(parsed.GetProperty("status").GetString()).IsEqualTo("invalid_request");
        await Assert.That(parsed.GetProperty("state").ValueKind).IsEqualTo(JsonValueKind.Null);

        var human = await RunCli("step", "--state", "not-a-token");
        await Assert.That(human.ExitCode).IsEqualTo(1);
        await Assert.That(human.Stdout).IsEqualTo(string.Empty);
        await Assert.That(human.Stderr).Contains("status: invalid_request");
        await Assert.That(human.Stderr).Contains("error: The state token is malformed.");
    }

    [Test]
    public async Task Step_ValidationErrors_AreInvalidRequest()
    {
        var paused = await RunCli("step", "++", "--steps", "1", "--json");
        var token = StateTokenOf(paused);

        foreach (var args in new[]
        {
            new[] { "step", "--state", token, "--steps", "5" },
            ["step", "+", "--advance-steps", "5"],
            ["step"],
            ["step", "+", "--steps", "-1"],
            ["step", "--state", token, "--advance-steps", "-1"],
            ["step", "+", "--timeout-ms", "0"],
            ["step", "+", "--max-output-bytes", "0"],
        })
        {
            var result = await RunCli([.. args, "--json"]);
            await Assert.That(result.ExitCode).IsEqualTo(1)
                .Because(string.Join(" ", args));
            await Assert.That(ParseJson(result.Stdout).GetProperty("status").GetString())
                .IsEqualTo("invalid_request").Because(string.Join(" ", args));
        }
    }

    [Test]
    public async Task Step_SourceMismatchWithToken_IsInvalidRequest()
    {
        var paused = await RunCli("step", "++>+.", "--steps", "2", "--json");
        var token = StateTokenOf(paused);

        var mismatched = await RunCli("step", "+++", "--state", token, "--json");
        await Assert.That(mismatched.ExitCode).IsEqualTo(1);
        await Assert.That(ParseJson(mismatched.Stdout).GetProperty("status").GetString())
            .IsEqualTo("invalid_request");

        var matched = await RunCli("step", "++>+.", "--state", token, "--advance-steps", "10");
        await Assert.That(matched.ExitCode).IsEqualTo(0);
        await Assert.That(matched.Stderr).Contains("status: completed");
    }

    [Test]
    public async Task Step_Timeout_Exits124WithToken()
    {
        // A step budget no runner reaches within the timeout, so
        // the timeout (armed after parsing, bounding execution
        // only) is what stops the loop, deterministically.
        var result = await RunCli("step", "+[]", "--steps", "100000000000", "--timeout-ms", "1");

        await Assert.That(result.ExitCode).IsEqualTo(124);
        await Assert.That(result.Stderr).Contains("status: timeout");
        await Assert.That(result.Stderr).Contains("stateToken: ");
        await Assert.That(result.Stderr).DoesNotContain("stateToken: (none)");
    }

    [Test]
    public async Task Step_OutputLimit_Exits0Truncated()
    {
        var result = await RunCli("step", "+.+.", "--steps", "100", "--max-output-bytes", "1");

        await Assert.That(result.ExitCode).IsEqualTo(0);
        await Assert.That(result.Stdout).IsEqualTo("\u0001");
        await Assert.That(result.Stderr).Contains("status: output_limit");
        await Assert.That(result.Stderr).Contains("output truncated");
    }

    [Test]
    public async Task Step_CustomSyntax_TokenResumesWithoutSyntaxOptions()
    {
        var paused = await RunCli(
            "step", "AAB",
            "--syntax-increment-current", "A", "--syntax-output", "B",
            "--steps", "2", "--json");
        await Assert.That(paused.ExitCode).IsEqualTo(0);
        var token = StateTokenOf(paused);

        // The token stores the effective syntax.
        var completed = await RunCli("step", "--state", token, "--advance-steps", "10");
        await Assert.That(completed.ExitCode).IsEqualTo(0);
        await Assert.That(completed.Stdout).IsEqualTo("\u0002");
        await Assert.That(completed.Stderr).Contains("status: completed (steps 3/12)");

        // Repeating the same syntax is accepted; a different one is not.
        var matching = await RunCli(
            "step", "--state", token, "--advance-steps", "0",
            "--syntax-increment-current", "A", "--syntax-output", "B");
        await Assert.That(matching.ExitCode).IsEqualTo(0);

        var mismatching = await RunCli(
            "step", "--state", token, "--advance-steps", "0",
            "--syntax-increment-current", "X", "--json");
        await Assert.That(mismatching.ExitCode).IsEqualTo(1);
        await Assert.That(ParseJson(mismatching.Stdout).GetProperty("error").GetString()
                ?? string.Empty)
            .Contains("syntax");
    }

    [Test]
    public async Task Step_TapeWindow_ShowsPointerMarker()
    {
        var source = new string('>', 40) + "+";
        var result = await RunCli("step", source, "--steps", "41");

        await Assert.That(result.ExitCode).IsEqualTo(0);
        await Assert.That(result.Stderr).Contains("tape (length 41, pointer 40, cell 1)");
        await Assert.That(result.Stderr).Contains("*[40]=1");
        await Assert.That(result.Stderr).Contains("[8]=0");
    }

    [Test]
    public async Task Step_BinaryOutput_WritesExactBytesToStreamStdout()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
        var root = new RootCommand().AddBrainfuckCommands();
        using var stream = new MemoryStream();
        var output = new StreamWriter(stream, new UTF8Encoding(false));
        var error = new StringWriter();

        var exitCode = await root.Parse(["step", "-.", "--steps", "10"]).InvokeAsync(
            new InvocationConfiguration { Output = output, Error = error });

        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(stream.ToArray()).IsEquivalentTo(new byte[] { 255 });
        await Assert.That(error.ToString()).Contains("status: completed");
    }

    [Test]
    public async Task Root_StateResume_RunsWithoutSource()
    {
        var paused = await RunCli("step", "++>+.", "--steps", "2", "--json");
        var token = StateTokenOf(paused);

        var limited = await RunCli("--state", token, "--max-steps", "1");
        await Assert.That(limited.ExitCode).IsEqualTo(0);
        await Assert.That(limited.Stderr).Contains("status: step_limit (steps 3)");
        await Assert.That(limited.Stderr).Contains("stateToken: ");

        var completed = await RunCli("--state", token);
        await Assert.That(completed.ExitCode).IsEqualTo(0);
        await Assert.That(completed.Stdout).IsEqualTo("\u0001");
        await Assert.That(completed.Stderr).Contains("status: completed (steps 5)");
    }

    [Test]
    public async Task Root_MaxStepsFromSource_IssuesToken()
    {
        var limited = await RunCli("+[]", "--max-steps", "10", "--json");

        await Assert.That(limited.ExitCode).IsEqualTo(0);
        var json = ParseJson(limited.Stdout);
        await Assert.That(json.EnumerateObject().Select(p => p.Name).ToArray())
            .IsEquivalentTo(
            [
                "status", "outputText", "outputBase64", "steps", "truncated",
                "inputConsumed", "inputClosed", "stateToken",
                "stateTokenUnavailableReason", "error",
            ]);
        await Assert.That(json.GetProperty("status").GetString()).IsEqualTo("step_limit");
        await Assert.That(json.GetProperty("steps").GetInt64()).IsEqualTo(10);
        await Assert.That(json.GetProperty("stateToken").GetString()).IsNotNull();
    }

    [Test]
    public async Task Root_InputAndJson_Completes()
    {
        var result = await RunCli(",[.,]", "--input", "Hi", "--json");

        await Assert.That(result.ExitCode).IsEqualTo(0);
        var json = ParseJson(result.Stdout);
        await Assert.That(json.GetProperty("status").GetString()).IsEqualTo("completed");
        await Assert.That(json.GetProperty("outputText").GetString()).IsEqualTo("Hi");
        // EOF was delivered as NUL, so the input is closed.
        await Assert.That(json.GetProperty("inputClosed").GetBoolean()).IsTrue();
    }

    [Test]
    [NotInParallel]
    public async Task Root_InputDash_ReadsStdin()
    {
        var result = await RunCliWithStdin("Hi", ",[.,]", "--input", "-");

        await Assert.That(result.ExitCode).IsEqualTo(0);
        await Assert.That(result.Stdout).IsEqualTo("Hi");
        await Assert.That(result.Stderr).Contains("input closed: true");
    }

    [Test]
    public async Task Root_InputClosedToken_RejectsAppendedInput()
    {
        var paused = await RunCli(
            ",,.", "--input", "A", "--input-closed", "--max-steps", "1", "--json");
        var token = StateTokenOf(paused);

        var rejected = await RunCli("--state", token, "--input", "B", "--json");

        await Assert.That(rejected.ExitCode).IsEqualTo(1);
        await Assert.That(ParseJson(rejected.Stdout).GetProperty("status").GetString())
            .IsEqualTo("invalid_request");
    }

    [Test]
    public async Task Root_ValidationErrors_AreInvalidRequest()
    {
        foreach (var args in new[]
        {
            Array.Empty<string>(),
            ["+", "--max-steps", "-1"],
            ["+", "--timeout-ms", "0"],
            ["+", "--max-output-bytes", "-1"],
            ["--state", "not-a-token"],
        })
        {
            var result = await RunCli([.. args, "--json"]);
            await Assert.That(result.ExitCode).IsEqualTo(1)
                .Because(string.Join(" ", args));
            await Assert.That(ParseJson(result.Stdout).GetProperty("status").GetString())
                .IsEqualTo("invalid_request").Because(string.Join(" ", args));
        }
    }

    [Test]
    public async Task Root_NoArgs_Exits1WithError()
    {
        var result = await RunCli();

        await Assert.That(result.ExitCode).IsEqualTo(1);
        await Assert.That(result.Stderr).Contains("source is required");
    }

    [Test]
    public async Task Root_TimeoutAndOutputLimit_ExitCodes()
    {
        var timeout = await RunCli("+[]", "--timeout-ms", "1");
        await Assert.That(timeout.ExitCode).IsEqualTo(124);
        await Assert.That(timeout.Stderr).Contains("status: timeout");

        var outputLimit = await RunCli("+.+.", "--max-output-bytes", "1");
        await Assert.That(outputLimit.ExitCode).IsEqualTo(0);
        await Assert.That(outputLimit.Stderr).Contains("status: output_limit");
    }

    [Test]
    public async Task Root_CustomSyntaxToken_ResumesAndRejectsMismatch()
    {
        var paused = await RunCli(
            "step", "AAB",
            "--syntax-increment-current", "A", "--syntax-output", "B",
            "--steps", "2", "--json");
        var token = StateTokenOf(paused);

        var completed = await RunCli("--state", token);
        await Assert.That(completed.ExitCode).IsEqualTo(0);
        await Assert.That(completed.Stdout).IsEqualTo("\u0002");

        var mismatching = await RunCli(
            "--state", token, "--syntax-increment-current", "X", "--json");
        await Assert.That(mismatching.ExitCode).IsEqualTo(1);
        await Assert.That(ParseJson(mismatching.Stdout).GetProperty("status").GetString())
            .IsEqualTo("invalid_request");
    }

    [Test]
    public async Task McpToken_ResumesInCli_AndCliTokenResumesInMcp()
    {
        // MCP brainfuck_step token -> CLI step resume.
        var mcpPaused = await BrainfuckMcpTools.StepAsync("++>+.", steps: 2);
        await Assert.That(mcpPaused.StateToken).IsNotNull();
        var cliCompleted = await RunCli(
            "step", "--state", mcpPaused.StateToken!, "--advance-steps", "10");
        await Assert.That(cliCompleted.ExitCode).IsEqualTo(0);
        await Assert.That(cliCompleted.Stdout).IsEqualTo("\u0001");

        // CLI step token -> MCP brainfuck_step resume.
        var cliPaused = await RunCli("step", "++>+.", "--steps", "2", "--json");
        var cliToken = StateTokenOf(cliPaused);
        var mcpCompleted = await BrainfuckMcpTools.StepAsync(
            state: cliToken, advanceSteps: 10);
        await Assert.That(mcpCompleted.Status).IsEqualTo("completed");
        await Assert.That(mcpCompleted.OutputText).IsEqualTo("\u0001");
        await Assert.That(mcpCompleted.Steps).IsEqualTo(5);

        // CLI token -> MCP brainfuck_run, and MCP run token -> CLI root.
        var mcpRun = await BrainfuckMcpTools.RunAsync(state: cliToken);
        await Assert.That(mcpRun.Status).IsEqualTo("completed");

        var mcpLimited = await BrainfuckMcpTools.RunAsync("+[]", maxSteps: 10);
        await Assert.That(mcpLimited.StateToken).IsNotNull();
        var cliLimited = await RunCli("--state", mcpLimited.StateToken!, "--max-steps", "5");
        await Assert.That(cliLimited.ExitCode).IsEqualTo(0);
        await Assert.That(cliLimited.Stderr).Contains("status: step_limit (steps 15)");
    }

    [Test]
    public async Task McpHashOnlyToken_CliRequiresSource()
    {
        var hashOnly = await BrainfuckMcpTools.StepAsync(
            "++>+.", steps: 2, includeStateSource: false);
        await Assert.That(hashOnly.StateToken).IsNotNull();

        var withoutSource = await RunCli("step", "--state", hashOnly.StateToken!, "--json");
        await Assert.That(withoutSource.ExitCode).IsEqualTo(1);
        await Assert.That(ParseJson(withoutSource.Stdout).GetProperty("error").GetString()
                ?? string.Empty)
            .Contains("source is required");

        var withSource = await RunCli(
            "step", "++>+.", "--state", hashOnly.StateToken!, "--advance-steps", "10");
        await Assert.That(withSource.ExitCode).IsEqualTo(0);
        await Assert.That(withSource.Stdout).IsEqualTo("\u0001");
    }

    [Test]
    public async Task CliCustomSyntaxToken_McpResumesIt()
    {
        // A custom alphabet token issued by the CLI resumes in the
        // MCP tools: the token stores its syntax, so no syntax
        // argument is needed on resume.
        var paused = await RunCli(
            "step", "AAB",
            "--syntax-increment-current", "A", "--syntax-output", "B",
            "--steps", "2", "--json");
        var token = StateTokenOf(paused);

        var mcpStep = await BrainfuckMcpTools.StepAsync(state: token, advanceSteps: 10);
        await Assert.That(mcpStep.Status).IsEqualTo("completed");
        await Assert.That(mcpStep.OutputBase64).IsEqualTo("Ag==");

        var mcpRun = await BrainfuckMcpTools.RunAsync(state: token);
        await Assert.That(mcpRun.Status).IsEqualTo("completed");
        await Assert.That(mcpRun.OutputBase64).IsEqualTo("Ag==");
    }

    [Test]
    public async Task CliLegacySyntaxToken_McpRejectsResumeButInspects()
    {
        // A legacy syntax (here every command but + and . disabled)
        // is CLI-only: the MCP tools reject it on resume, while
        // brainfuck_state and the CLI state subcommand inspect it.
        var paused = await RunCli(
            "step", "++.",
            "--syntax-no-use-default-value",
            "--syntax-increment-current", "+", "--syntax-output", ".",
            "--steps", "1", "--json");
        var token = StateTokenOf(paused);

        var mcpStep = await BrainfuckMcpTools.StepAsync(state: token, advanceSteps: 10);
        await Assert.That(mcpStep.Status).IsEqualTo("invalid_request");
        await Assert.That(mcpStep.Error ?? string.Empty).Contains("legacy syntax");

        var inspected = await BrainfuckMcpTools.StateAsync(state: token);
        await Assert.That(inspected.Status).IsEqualTo("completed");
        await Assert.That(inspected.State?.CustomAlphabet?.Input)
            .IsEqualTo(string.Empty);
    }

    [Test]
    public async Task Parse_SyntaxOptionsAfterSubcommand_Work()
    {
        var result = await RunCli(
            "parse", "--syntax-increment-current", "A",
            "--syntax-decrement-current", "B", "AABB");

        await Assert.That(result.ExitCode).IsEqualTo(0);
        await Assert.That(result.Stdout).Contains("IncrementCurrent: A");
        await Assert.That(result.Stdout).Contains("DecrementCurrent: B");
    }

    [Test]
    public async Task HasExplicitSyntaxOptions_DetectsExplicitSyntax()
    {
        var root = new RootCommand();
        var binder = root.AddDefaultGlobalOptions();
        root.AddStepCommand(binder);

        await Assert.That(binder.HasExplicitSyntaxOptions(root.Parse(["step", "++"])))
            .IsFalse();
        await Assert.That(binder.HasExplicitSyntaxOptions(
                root.Parse(["step", "AA", "--syntax-increment-current", "A"])))
            .IsTrue();
        await Assert.That(binder.HasExplicitSyntaxOptions(
                root.Parse(["--syntax-increment-current", "A", "step", "AA"])))
            .IsTrue();
        await Assert.That(binder.HasExplicitSyntaxOptions(
                root.Parse(["step", "++", "--syntax-preset", "ook"])))
            .IsTrue();
    }

    [Test]
    public async Task Display_ExitCodesAndUnavailableToken()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
        await Assert.That(BrainfuckStepDisplay.ExitCodeForStepStatus("completed")).IsEqualTo(0);
        await Assert.That(BrainfuckStepDisplay.ExitCodeForStepStatus("paused")).IsEqualTo(0);
        await Assert.That(BrainfuckStepDisplay.ExitCodeForStepStatus("output_limit")).IsEqualTo(0);
        await Assert.That(BrainfuckStepDisplay.ExitCodeForStepStatus("waiting_input")).IsEqualTo(3);
        await Assert.That(BrainfuckStepDisplay.ExitCodeForStepStatus("timeout")).IsEqualTo(124);
        await Assert.That(BrainfuckStepDisplay.ExitCodeForStepStatus("runtime_error")).IsEqualTo(1);
        await Assert.That(BrainfuckStepDisplay.ExitCodeForRunStatus("step_limit")).IsEqualTo(0);
        await Assert.That(BrainfuckStepDisplay.ExitCodeForRunStatus("timeout")).IsEqualTo(124);
        await Assert.That(BrainfuckStepDisplay.ExitCodeForRunStatus("invalid_request")).IsEqualTo(1);

        var output = new StringWriter();
        var error = new StringWriter();
        var stepExit = BrainfuckStepDisplay.WriteStepResult(
            new BrainfuckStepResult(
                "runtime_error", string.Empty, string.Empty, 0, 10, false, 0,
                false, null, null, null,
                "No state token is issued after a runtime error.", "boom"),
            json: false, output, error);
        await Assert.That(stepExit).IsEqualTo(1);
        await Assert.That(error.ToString()).Contains("stateToken unavailable:");
        await Assert.That(error.ToString()).Contains("error: boom");

        var runError = new StringWriter();
        var runExit = BrainfuckStepDisplay.WriteRunResult(
            new BrainfuckRunResult(
                "runtime_error", string.Empty, string.Empty, 0, false, 0,
                false, null, "too large", "boom"),
            json: false, new StringWriter(), runError);
        await Assert.That(runExit).IsEqualTo(1);
        await Assert.That(runError.ToString()).Contains("stateToken unavailable: too large");
    }

    [Test]
    public async Task Root_Cancelled_Exits130()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
        var root = new RootCommand().AddBrainfuckCommands();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        var exitCode = await root.Parse(["+[]", "--max-steps", "1000000"]).InvokeAsync(
            new InvocationConfiguration
            {
                Output = new StringWriter(),
                Error = new StringWriter(),
            },
            cancellation.Token);

        await Assert.That(exitCode).IsEqualTo(130);
    }

    [Test]
    public async Task Step_Cancelled_Exits130()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
        var root = new RootCommand().AddBrainfuckCommands();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        var exitCode = await root.Parse(["step", "+[]", "--steps", "1000000"]).InvokeAsync(
            new InvocationConfiguration
            {
                Output = new StringWriter(),
                Error = new StringWriter(),
            },
            cancellation.Token);

        await Assert.That(exitCode).IsEqualTo(130);
    }

    [Test]
    public async Task Step_AdvanceStepsMaxValue_RequestedStepsSaturates()
    {
        var paused = await RunCli("step", "++>+.", "--steps", "2", "--json");
        var token = StateTokenOf(paused);

        var completed = await RunCli(
            "step", "--state", token,
            "--advance-steps", long.MaxValue.ToString(CultureInfo.InvariantCulture),
            "--json");

        await Assert.That(completed.ExitCode).IsEqualTo(0);
        var json = ParseJson(completed.Stdout);
        await Assert.That(json.GetProperty("status").GetString()).IsEqualTo("completed");
        await Assert.That(json.GetProperty("requestedSteps").GetInt64())
            .IsEqualTo(long.MaxValue);
    }

    [Test]
    public async Task Step_NoDefaultSyntaxToken_ResumesAndMatches()
    {
        // -snd with only two commands defined: the rest are disabled
        // (null in the binder, empty in the token).
        var paused = await RunCli(
            "step", "AAB", "-snd",
            "--syntax-increment-current", "A", "--syntax-output", "B",
            "--steps", "2", "--json");
        await Assert.That(paused.ExitCode).IsEqualTo(0);
        var token = StateTokenOf(paused);

        var completed = await RunCli("step", "--state", token, "--advance-steps", "10");
        await Assert.That(completed.ExitCode).IsEqualTo(0);
        await Assert.That(completed.Stdout).IsEqualTo("\u0002");

        var matching = await RunCli(
            "step", "--state", token, "--advance-steps", "0", "-snd",
            "--syntax-increment-current", "A", "--syntax-output", "B");
        await Assert.That(matching.ExitCode).IsEqualTo(0);
    }

    [Test]
    public async Task Root_MaxStepsZero_ReportsStepLimitWithToken()
    {
        var limited = await RunCli("++.", "--max-steps", "0", "--json");

        await Assert.That(limited.ExitCode).IsEqualTo(0);
        var json = ParseJson(limited.Stdout);
        await Assert.That(json.GetProperty("status").GetString()).IsEqualTo("step_limit");
        await Assert.That(json.GetProperty("steps").GetInt64()).IsEqualTo(0);
        await Assert.That(json.GetProperty("stateToken").GetString()).IsNotNull();

        var completed = await RunCli("--state", StateTokenOf(limited));
        await Assert.That(completed.ExitCode).IsEqualTo(0);
        await Assert.That(completed.Stdout).IsEqualTo("\u0002");
    }
}
