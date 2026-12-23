using System.CommandLine;
using System.Globalization;
using System.Text.Json;

namespace Esolang.Brainfuck.Interpreter.Tests;

// CLI state --from-json: the reverse direction of the state
// subcommand. The issued token goes to stdout, warnings to
// stderr; hash-only, legacy-cu, and completed envelopes are
// rejected, and there is no --force (Brainfuck has no lossy
// fingerprint state to restore).
public class StateFromJsonCommandTests
{
    sealed record CliResult(int ExitCode, string Stdout, string Stderr);

    static async Task<CliResult> RunCli(
        string? stdin = null,
        CancellationToken cancellationToken = default,
        params string[] args)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
        var root = new RootCommand().AddBrainfuckCommands();
        var output = new StringWriter();
        var error = new StringWriter();
        var originalIn = Console.In;
        if (stdin is not null)
            Console.SetIn(new StringReader(stdin));
        try
        {
            var exitCode = await root.Parse(args).InvokeAsync(
                new InvocationConfiguration { Output = output, Error = error },
                cancellationToken);
            return new CliResult(exitCode, output.ToString(), error.ToString());
        }
        finally
        {
            Console.SetIn(originalIn);
        }
    }

    const string Envelope =
        "{\"v\":1,\"lg\":1,\"sr\":\"++>+.\",\"st\":3," +
        "\"x\":{\"pc\":3,\"tp\":1,\"t\":[2],\"tl\":2,\"lc\":1}}";

    [Test]
    public async Task State_FromJson_IssuesTokenThatInspectsAndResumes()
    {
        var issued = await RunCli(null, default, "state", "--from-json", Envelope);

        await Assert.That(issued.ExitCode).IsEqualTo(0);
        await Assert.That(issued.Stderr).IsEqualTo(string.Empty);
        var token = issued.Stdout.Trim();
        await Assert.That(token).IsNotEmpty();

        var inspected = await RunCli(null, default, "state", token);
        await Assert.That(inspected.ExitCode).IsEqualTo(0);
        await Assert.That(inspected.Stdout.Trim()).IsEqualTo(Envelope);

        // The issued token resumes execution like any other.
        var resumed = await RunCli(
            null, default,
            "step", "--state", token, "--advance-steps", "10", "--json");
        await Assert.That(resumed.ExitCode).IsEqualTo(0);
        using var document = JsonDocument.Parse(resumed.Stdout);
        await Assert.That(document.RootElement
            .GetProperty("status").GetString()).IsEqualTo("completed");
        await Assert.That(document.RootElement
            .GetProperty("outputBase64").GetString()).IsEqualTo("AQ==");
    }

    [Test]
    public async Task State_FromJsonStdin_IssuesToken()
    {
        var issued = await RunCli(
            Envelope, default, "state", "--from-json", "-");

        await Assert.That(issued.ExitCode).IsEqualTo(0);
        await Assert.That(issued.Stdout.Trim()).IsNotEmpty();
        await Assert.That(issued.Stderr).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task State_FromJsonRejected_WarningsOnStderrExit1()
    {
        var hashOnly = await RunCli(
            null, default, "state", "--from-json",
            "{\"v\":1,\"lg\":1,\"sh\":\"00\",\"x\":{\"tl\":1}}");
        await Assert.That(hashOnly.ExitCode).IsEqualTo(1);
        await Assert.That(hashOnly.Stdout).IsEqualTo(string.Empty);
        await Assert.That(hashOnly.Stderr)
            .Contains("[HashOnlySourceNotSupported]");

        var legacy = await RunCli(
            null, default, "state", "--from-json",
            "{\"v\":1,\"lg\":1,\"sr\":\"++\",\"cu\":{\">\":\"a\",\"<\":\"a\"," +
            "\"+\":\"c\",\"-\":\"d\",\".\":\"e\",\",\":\"h\",\"[\":\"f\",\"]\":\"g\"}," +
            "\"x\":{\"tl\":1}}");
        await Assert.That(legacy.ExitCode).IsEqualTo(1);
        await Assert.That(legacy.Stderr).Contains("[LegacySyntaxNotSupported]");

        var completed = await RunCli(
            null, default, "state", "--from-json",
            "{\"v\":1,\"lg\":1,\"sr\":\"+.\",\"x\":{\"pc\":2,\"t\":[1]}}");
        await Assert.That(completed.ExitCode).IsEqualTo(1);
        await Assert.That(completed.Stderr)
            .Contains("[CompletedStateNotSupported]");

        var malformed = await RunCli(
            null, default, "state", "--from-json", "{");
        await Assert.That(malformed.ExitCode).IsEqualTo(1);
        await Assert.That(malformed.Stderr).Contains("[MalformedJson]");
    }

    [Test]
    public async Task State_UsageCombinations_AreErrors()
    {
        var both = await RunCli(
            null, default, "state", "sometoken", "--from-json", Envelope);
        await Assert.That(both.ExitCode).IsEqualTo(1);
        await Assert.That(both.Stderr).Contains("not both");

        var neither = await RunCli(null, default, "state");
        await Assert.That(neither.ExitCode).IsEqualTo(1);
        await Assert.That(neither.Stderr).Contains("is required");

        var sourceWithJson = await RunCli(
            null, default, "state", "--from-json", Envelope,
            "--source", "++>+.");
        await Assert.That(sourceWithJson.ExitCode).IsEqualTo(1);
        await Assert.That(sourceWithJson.Stderr)
            .Contains("cannot be combined with --from-json");

        // An unknown preset name is an error on this surface too,
        // reported in the inspection direction's result shape.
        var invalidPreset = await RunCli(
            null, default, "state", "--from-json", Envelope,
            "--syntax-preset", "bogus");
        await Assert.That(invalidPreset.ExitCode).IsEqualTo(1);
        await Assert.That(invalidPreset.Stdout).Contains("invalid_request");
    }

    [Test]
    public async Task State_FromJsonStdinCancelled_Exits130()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        var result = await RunCli(
            Envelope, cancellation.Token, "state", "--from-json", "-");

        await Assert.That(result.ExitCode).IsEqualTo(130);
    }
}
