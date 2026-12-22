using Esolang.Brainfuck.Processor;
using System.CommandLine;
using System.Globalization;
using System.Text.Json;

namespace Esolang.Brainfuck.Interpreter.Tests;

// CLI --syntax-preset (preset base with individual overrides,
// exclusive with --syntax-no-use-default-value) and the read-only
// state subcommand printing the state JSON envelope.
public class PresetAndStateCommandTests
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

    static JsonElement ParseJson(string stdout)
    {
        using var document = JsonDocument.Parse(stdout);
        return document.RootElement.Clone();
    }

    static async Task<string> StepToken(params string[] args)
    {
        var result = await RunCli(args);
        await Assert.That(result.ExitCode).IsEqualTo(0);
        return ParseJson(result.Stdout).GetProperty("stateToken").GetString()
            ?? throw new InvalidOperationException("stateToken missing");
    }

    [Test]
    public async Task AddStateCommand_ShouldRegisterStateSubcommand()
    {
        var root = new RootCommand().AddBrainfuckCommands();

        await Assert.That(root.Subcommands).Contains(v => v.Name == "state");
    }

    [Test]
    public async Task Step_OokPreset_RunsOokProgram()
    {
        var result = await RunCli(
            "step", "Ook. Ook. Ook. Ook. Ook! Ook.",
            "--syntax-preset", "ook", "--steps", "10", "--json");

        await Assert.That(result.ExitCode).IsEqualTo(0);
        var json = ParseJson(result.Stdout);
        await Assert.That(json.GetProperty("status").GetString()).IsEqualTo("completed");
        await Assert.That(json.GetProperty("outputBase64").GetString()).IsEqualTo("Ag==");
        // Two increments, one output, and the two spaces between
        // commands count as comment steps.
        await Assert.That(json.GetProperty("steps").GetInt64()).IsEqualTo(5);
    }

    [Test]
    public async Task Root_OokPreset_BoundedRunAndInteractiveParse()
    {
        var bounded = await RunCli(
            "Ook. Ook. Ook! Ook.", "--syntax-preset", "Ook",
            "--max-steps", "10", "--json");
        await Assert.That(bounded.ExitCode).IsEqualTo(0);
        var json = ParseJson(bounded.Stdout);
        await Assert.That(json.GetProperty("status").GetString()).IsEqualTo("completed");
        await Assert.That(json.GetProperty("outputBase64").GetString()).IsEqualTo("AQ==");

        var parsed = await RunCli(
            "parse", "Ook. Ook. Ook! Ook.", "--syntax-preset", "ook");
        await Assert.That(parsed.ExitCode).IsEqualTo(0);
        await Assert.That(parsed.Stdout).Contains("IncrementCurrent");
        await Assert.That(parsed.Stdout).Contains("Output");
    }

    [Test]
    public async Task Step_PresetWithIndividualOverride_OverridesOneToken()
    {
        // Ook base, but the output token is replaced by 出: the Ook
        // output pair no longer counts, 出 does.
        var result = await RunCli(
            "step", "Ook. Ook. Ook. Ook.出",
            "--syntax-preset", "ook", "--syntax-output", "出",
            "--steps", "10", "--json");

        await Assert.That(result.ExitCode).IsEqualTo(0);
        var json = ParseJson(result.Stdout);
        await Assert.That(json.GetProperty("status").GetString()).IsEqualTo("completed");
        await Assert.That(json.GetProperty("outputBase64").GetString()).IsEqualTo("Ag==");
    }

    [Test]
    public async Task Step_StandardPresetWithOverride_AndEmptyOverrideKeepsBase()
    {
        var overridden = await RunCli(
            "step", "増増.", "--syntax-preset", "standard",
            "--syntax-increment-current", "増", "--steps", "10", "--json");
        await Assert.That(overridden.ExitCode).IsEqualTo(0);
        await Assert.That(ParseJson(overridden.Stdout)
            .GetProperty("outputBase64").GetString()).IsEqualTo("Ag==");

        // An empty individual value counts as unspecified and keeps
        // the preset token, as with the default syntax.
        var emptyOverride = await RunCli(
            "step", "Ook. Ook. Ook! Ook.", "--syntax-preset", "ook",
            "--syntax-output", "", "--steps", "10", "--json");
        await Assert.That(emptyOverride.ExitCode).IsEqualTo(0);
        await Assert.That(ParseJson(emptyOverride.Stdout)
            .GetProperty("outputBase64").GetString()).IsEqualTo("AQ==");
    }

    [Test]
    public async Task SyntaxPreset_InvalidValue_IsErrorOnEverySurface()
    {
        var step = await RunCli(
            "step", "+", "--syntax-preset", "brainfuck", "--json");
        await Assert.That(step.ExitCode).IsEqualTo(1);
        var stepJson = ParseJson(step.Stdout);
        await Assert.That(stepJson.GetProperty("status").GetString())
            .IsEqualTo("invalid_request");
        await Assert.That(stepJson.GetProperty("error").GetString() ?? string.Empty)
            .Contains("--syntax-preset must be standard or ook");

        var root = await RunCli("+", "--syntax-preset", "brainfuck", "--json");
        await Assert.That(root.ExitCode).IsEqualTo(1);
        await Assert.That(ParseJson(root.Stdout).GetProperty("status").GetString())
            .IsEqualTo("invalid_request");

        var interactive = await RunCli("+", "--syntax-preset", "brainfuck");
        await Assert.That(interactive.ExitCode).IsEqualTo(1);
        await Assert.That(interactive.Stderr)
            .Contains("--syntax-preset must be standard or ook");

        var parse = await RunCli("parse", "+", "--syntax-preset", "brainfuck");
        await Assert.That(parse.ExitCode).IsEqualTo(1);
        await Assert.That(parse.Stderr)
            .Contains("--syntax-preset must be standard or ook");
    }

    [Test]
    public async Task SyntaxPreset_WithNoUseDefaultValue_IsError()
    {
        var step = await RunCli(
            "step", "+", "--syntax-preset", "ook",
            "--syntax-no-use-default-value", "--json");
        await Assert.That(step.ExitCode).IsEqualTo(1);
        await Assert.That(ParseJson(step.Stdout).GetProperty("error").GetString()
            ?? string.Empty).Contains("cannot be combined");

        var root = await RunCli(
            "+", "--syntax-preset", "standard",
            "--syntax-no-use-default-value");
        await Assert.That(root.ExitCode).IsEqualTo(1);
        await Assert.That(root.Stderr).Contains("cannot be combined");

        var parse = await RunCli(
            "parse", "+", "--syntax-preset", "ook",
            "--syntax-no-use-default-value");
        await Assert.That(parse.ExitCode).IsEqualTo(1);
        await Assert.That(parse.Stderr).Contains("cannot be combined");
    }

    [Test]
    public async Task Step_OokToken_ResumeSyntaxMatching()
    {
        var token = await StepToken(
            "step", "Ook. Ook. Ook. Ook. Ook! Ook.",
            "--syntax-preset", "ook", "--steps", "1", "--json");

        // No syntax options: the token's stored syntax resumes.
        var resumed = await RunCli(
            "step", "--state", token, "--advance-steps", "10", "--json");
        await Assert.That(resumed.ExitCode).IsEqualTo(0);
        await Assert.That(ParseJson(resumed.Stdout)
            .GetProperty("outputBase64").GetString()).IsEqualTo("Ag==");

        // The same preset re-specified also resumes.
        var samePreset = await RunCli(
            "step", "--state", token, "--syntax-preset", "ook",
            "--advance-steps", "10", "--json");
        await Assert.That(samePreset.ExitCode).IsEqualTo(0);

        // A different preset is an error.
        var different = await RunCli(
            "step", "--state", token, "--syntax-preset", "standard",
            "--advance-steps", "10", "--json");
        await Assert.That(different.ExitCode).IsEqualTo(1);
        await Assert.That(ParseJson(different.Stdout)
            .GetProperty("status").GetString()).IsEqualTo("invalid_request");
    }

    [Test]
    public async Task State_StepToken_PrintsEnvelopeJson()
    {
        var token = await StepToken("step", "++>+.", "--steps", "3", "--json");

        var result = await RunCli("state", token);

        await Assert.That(result.ExitCode).IsEqualTo(0);
        await Assert.That(result.Stderr).IsEqualTo(string.Empty);
        var json = ParseJson(result.Stdout);
        await Assert.That(json.GetProperty("v").GetInt32()).IsEqualTo(1);
        await Assert.That(json.GetProperty("lg").GetInt32()).IsEqualTo(1);
        await Assert.That(json.GetProperty("sr").GetString()).IsEqualTo("++>+.");
        await Assert.That(json.TryGetProperty("sy", out _)).IsFalse();
        await Assert.That(json.TryGetProperty("cu", out _)).IsFalse();
        await Assert.That(json.GetProperty("st").GetInt64()).IsEqualTo(3);
        var state = json.GetProperty("x");
        await Assert.That(state.GetProperty("pc").GetInt64()).IsEqualTo(3);
        await Assert.That(state.GetProperty("tp").GetInt32()).IsEqualTo(1);
        await Assert.That(state.GetProperty("tl").GetInt32()).IsEqualTo(2);
    }

    [Test]
    public async Task State_OokAndCustomTokens_ReportSyntax()
    {
        var ookToken = await StepToken(
            "step", "Ook. Ook. Ook! Ook.",
            "--syntax-preset", "ook", "--steps", "1", "--json");
        var ook = await RunCli("state", ookToken);
        await Assert.That(ook.ExitCode).IsEqualTo(0);
        var ookJson = ParseJson(ook.Stdout);
        await Assert.That(ookJson.GetProperty("sy").GetString()).IsEqualTo("ook");
        await Assert.That(ookJson.TryGetProperty("cu", out _)).IsFalse();

        // A legacy syntax (disabled input) is reported as stored.
        var legacyToken = await StepToken(
            "step", "++.", "--syntax-no-use-default-value",
            "--syntax-increment-current", "+", "--syntax-output", ".",
            "--steps", "1", "--json");
        var legacy = await RunCli("state", legacyToken);
        await Assert.That(legacy.ExitCode).IsEqualTo(0);
        var legacyJson = ParseJson(legacy.Stdout);
        await Assert.That(legacyJson.TryGetProperty("sy", out _)).IsFalse();
        var custom = legacyJson.GetProperty("cu");
        await Assert.That(custom.GetProperty("+").GetString()).IsEqualTo("+");
        await Assert.That(custom.GetProperty(",").GetString()).IsEqualTo(string.Empty);
        await Assert.That(custom.GetProperty(">").GetString()).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task State_HashOnlyToken_ReportsHash()
    {
        var options = new BrainfuckOptions();
        var context = new BrainfuckContext(
            new BrainfuckSequenceEnumerable("++>+.", options)
                .Select(static v => v.Sequence).ToArray().AsMemory(),
            Stack: [2, 0], SequencesIndex: 3, StackIndex: 1);
        await Assert.That(BrainfuckStateToken.TryIssue(
            "++>+.", options, context, steps: 3, inputConsumed: 0,
            lastCommandCode: (int)BrainfuckSequence.IncrementPointer,
            inputClosed: false, includeSource: false,
            out var token, out _)).IsTrue();

        var result = await RunCli("state", token!);

        await Assert.That(result.ExitCode).IsEqualTo(0);
        var json = ParseJson(result.Stdout);
        await Assert.That(json.TryGetProperty("sr", out _)).IsFalse();
        await Assert.That(json.GetProperty("sh").GetString()?.Length).IsEqualTo(32);
    }

    [Test]
    public async Task State_InvalidToken_PrintsInvalidRequestAndExits1()
    {
        var result = await RunCli("state", "not-a-token");

        await Assert.That(result.ExitCode).IsEqualTo(1);
        var json = ParseJson(result.Stdout);
        await Assert.That(json.GetProperty("status").GetString())
            .IsEqualTo("invalid_request");
        await Assert.That(json.GetProperty("state").ValueKind)
            .IsEqualTo(JsonValueKind.Null);
        await Assert.That(json.GetProperty("error").GetString()).IsNotNull();
    }

    [Test]
    public async Task Root_OokToken_ResumeSyntaxMatching()
    {
        var token = await StepToken(
            "step", "Ook. Ook. Ook. Ook. Ook! Ook.",
            "--syntax-preset", "ook", "--steps", "1", "--json");

        var resumed = await RunCli(
            "--state", token, "--syntax-preset", "ook", "--json");
        await Assert.That(resumed.ExitCode).IsEqualTo(0);
        await Assert.That(ParseJson(resumed.Stdout)
            .GetProperty("outputBase64").GetString()).IsEqualTo("Ag==");

        var different = await RunCli(
            "--state", token, "--syntax-preset", "standard", "--json");
        await Assert.That(different.ExitCode).IsEqualTo(1);
        await Assert.That(ParseJson(different.Stdout)
            .GetProperty("status").GetString()).IsEqualTo("invalid_request");
    }

    [Test]
    public async Task SyntaxPreset_WithNoUseDefaultValue_RootBoundedJsonIsError()
    {
        var root = await RunCli(
            "+", "--syntax-preset", "ook",
            "--syntax-no-use-default-value", "--json");
        await Assert.That(root.ExitCode).IsEqualTo(1);
        var json = ParseJson(root.Stdout);
        await Assert.That(json.GetProperty("status").GetString())
            .IsEqualTo("invalid_request");
        await Assert.That(json.GetProperty("error").GetString() ?? string.Empty)
            .Contains("cannot be combined");
    }

    [Test]
    public async Task State_SourceOptionChecksAndSyntaxOptionsIgnored()
    {
        var token = await StepToken("step", "++>+.", "--steps", "3", "--json");

        var matching = await RunCli("state", token, "--source", "++>+.");
        await Assert.That(matching.ExitCode).IsEqualTo(0);

        var mismatched = await RunCli("state", token, "--source", "++>+");
        await Assert.That(mismatched.ExitCode).IsEqualTo(1);
        await Assert.That(ParseJson(mismatched.Stdout)
            .GetProperty("status").GetString()).IsEqualTo("invalid_request");

        // Syntax options do not apply to inspection, but an
        // unknown preset name is an error on every surface.
        var withSyntax = await RunCli(
            "state", token, "--syntax-preset", "ook");
        await Assert.That(withSyntax.ExitCode).IsEqualTo(0);
        await Assert.That(ParseJson(withSyntax.Stdout)
            .GetProperty("sr").GetString()).IsEqualTo("++>+.");

        var invalidPreset = await RunCli(
            "state", token, "--syntax-preset", "bogus");
        await Assert.That(invalidPreset.ExitCode).IsEqualTo(1);
        await Assert.That(ParseJson(invalidPreset.Stdout)
            .GetProperty("status").GetString()).IsEqualTo("invalid_request");

        var conflict = await RunCli(
            "state", token, "--syntax-preset", "ook",
            "--syntax-no-use-default-value");
        await Assert.That(conflict.ExitCode).IsEqualTo(1);
    }

    [Test]
    public async Task State_CompletedAndOtherLanguageTokens()
    {
        var options = new BrainfuckOptions();
        var context = new BrainfuckContext(
            new BrainfuckSequenceEnumerable("+.", options)
                .Select(static v => v.Sequence).ToArray().AsMemory(),
            Stack: [1], SequencesIndex: 2, StackIndex: 0);
        await Assert.That(BrainfuckStateToken.TryIssue(
            "+.", options, context, steps: 2, inputConsumed: 0,
            lastCommandCode: (int)BrainfuckSequence.Output,
            inputClosed: false, includeSource: true,
            out var token, out _)).IsTrue();

        var completed = await RunCli("state", token!);
        await Assert.That(completed.ExitCode).IsEqualTo(0);
        await Assert.That(ParseJson(completed.Stdout)
            .GetProperty("x").GetProperty("pc").GetInt64()).IsEqualTo(2);

        var otherLanguage = Esolang.Processor.StateTokenFormat.Encode(
            Esolang.Processor.StateTokenLanguage.Whitespace,
            sourceEmbedded: true, [1, 2, 3]);
        var rejected = await RunCli("state", otherLanguage);
        await Assert.That(rejected.ExitCode).IsEqualTo(1);
        await Assert.That(ParseJson(rejected.Stdout)
            .GetProperty("error").GetString() ?? string.Empty)
            .Contains("different language");
    }
}
