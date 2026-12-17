using Esolang.Brainfuck.Interpreter.Step;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Esolang.Brainfuck.Interpreter;

// Rendering for the step subcommand and the bounded root execution.
// Program output goes to stdout and the status/state report to
// stderr, so piping stdout captures exactly the program output;
// --json instead prints the shared MCP-shaped result (including
// stateToken) as one JSON line on stdout and nothing on stderr.

/// <summary>
/// Renders shared run/step results for the CLI and maps their status
/// to process exit codes.
/// </summary>
public static class BrainfuckStepDisplay
{
    /// <summary>
    /// Exit code for a step result status: <c>completed</c>,
    /// <c>paused</c>, and <c>output_limit</c> are normal outcomes
    /// (<c>0</c>), <c>waiting_input</c> is <c>3</c> so scripts can
    /// append input and retry, <c>timeout</c> is <c>124</c> (the
    /// <c>timeout</c> command convention), and errors are <c>1</c>.
    /// </summary>
    /// <param name="status">Result status.</param>
    /// <returns>The process exit code.</returns>
    public static int ExitCodeForStepStatus(string status) => status switch
    {
        "completed" or "paused" or "output_limit" => 0,
        "waiting_input" => 3,
        "timeout" => 124,
        _ => 1,
    };

    /// <summary>
    /// Exit code for a run result status: <c>completed</c>,
    /// <c>step_limit</c>, and <c>output_limit</c> are normal outcomes
    /// (<c>0</c>), <c>timeout</c> is <c>124</c>, and errors are
    /// <c>1</c>.
    /// </summary>
    /// <param name="status">Result status.</param>
    /// <returns>The process exit code.</returns>
    public static int ExitCodeForRunStatus(string status) => status switch
    {
        "completed" or "step_limit" or "output_limit" => 0,
        "timeout" => 124,
        _ => 1,
    };

    /// <summary>
    /// Writes a step result: JSON on stdout when
    /// <paramref name="json"/> is set, otherwise program output on
    /// stdout and the status/state report on stderr.
    /// </summary>
    /// <param name="result">The step result.</param>
    /// <param name="json">Whether to emit JSON instead of text.</param>
    /// <param name="output">Stdout writer.</param>
    /// <param name="error">Stderr writer.</param>
    /// <returns>The process exit code for the result status.</returns>
    public static int WriteStepResult(
        BrainfuckStepResult result, bool json, TextWriter output, TextWriter error)
    {
        if (json)
        {
            output.WriteLine(JsonSerializer.Serialize(
                result, BrainfuckStepJsonContext.Default.BrainfuckStepResult));
            return ExitCodeForStepStatus(result.Status);
        }

        WriteProgramOutput(result.OutputBase64, result.OutputText, output);
        error.WriteLine(Format("StepStatusLine", result.Status, result.Steps, result.RequestedSteps));
        WriteOutputSummary(result.OutputBase64, result.Truncated, error);
        if (result.State is { } state)
        {
            error.WriteLine(Format(
                "TapeLine", state.TapeLength, state.Pointer, state.Cell,
                CellCharSuffix(state.Cell), TapeWindowText(state)));
            error.WriteLine(Format(
                "NextLastLine",
                state.NextCommand ?? SR.Get("NoneValue"),
                state.LastCommand ?? SR.Get("NoneValue")));
        }
        error.WriteLine(Format(
            "InputConsumedLine", result.InputConsumed,
            result.InputClosed ? "true" : "false"));
        if (result.WaitingForInput is { } waiting)
            error.WriteLine(Format("WaitingForInputLine", waiting.Kind));
        WriteStateToken(result.StateToken, result.StateTokenUnavailableReason, error);
        if (result.Error is { } resultError)
            error.WriteLine(Format("ErrorLine", resultError));
        return ExitCodeForStepStatus(result.Status);
    }

    /// <summary>
    /// Writes a run result: JSON on stdout when
    /// <paramref name="json"/> is set, otherwise program output on
    /// stdout and the status/token report on stderr.
    /// </summary>
    /// <param name="result">The run result.</param>
    /// <param name="json">Whether to emit JSON instead of text.</param>
    /// <param name="output">Stdout writer.</param>
    /// <param name="error">Stderr writer.</param>
    /// <returns>The process exit code for the result status.</returns>
    public static int WriteRunResult(
        BrainfuckRunResult result, bool json, TextWriter output, TextWriter error)
    {
        if (json)
        {
            output.WriteLine(JsonSerializer.Serialize(
                result, BrainfuckStepJsonContext.Default.BrainfuckRunResult));
            return ExitCodeForRunStatus(result.Status);
        }

        WriteProgramOutput(result.OutputBase64, result.OutputText, output);
        error.WriteLine(Format("RunStatusLine", result.Status, result.Steps));
        WriteOutputSummary(result.OutputBase64, result.Truncated, error);
        error.WriteLine(Format(
            "InputConsumedLine", result.InputConsumed,
            result.InputClosed ? "true" : "false"));
        WriteStateToken(result.StateToken, result.StateTokenUnavailableReason, error);
        if (result.Error is { } resultError)
            error.WriteLine(Format("ErrorLine", resultError));
        return ExitCodeForRunStatus(result.Status);
    }

    static void WriteOutputSummary(string outputBase64, bool truncated, TextWriter error)
    {
        // Base64 length determines the exact byte count without
        // decoding: 3 bytes per 4 characters, minus padding.
        var byteCount = outputBase64.Length / 4 * 3
            - (outputBase64.EndsWith("==", StringComparison.Ordinal) ? 2
                : outputBase64.EndsWith('=') ? 1 : 0);
        error.WriteLine(Format("OutputBytesLine", byteCount));
        if (truncated)
            error.WriteLine(SR.Get("OutputTruncatedLine"));
    }

    static void WriteStateToken(string? stateToken, string? unavailableReason, TextWriter error)
    {
        if (stateToken is not null)
            error.WriteLine(Format("StateTokenLine", stateToken));
        else if (unavailableReason is not null)
            error.WriteLine(Format("StateTokenUnavailableLine", unavailableReason));
        else
            error.WriteLine(Format("StateTokenLine", SR.Get("NoneValue")));
    }

    // Program output is bytes. When stdout is backed by a stream
    // (terminal or pipe) the exact bytes are written; for a text
    // writer (tests, embedding) the UTF-8 decoding is written, and
    // --json outputBase64 always carries the exact bytes.
    static void WriteProgramOutput(string outputBase64, string outputText, TextWriter output)
    {
        if (output is StreamWriter streamWriter)
        {
            streamWriter.Flush();
            var bytes = Convert.FromBase64String(outputBase64);
            streamWriter.BaseStream.Write(bytes, 0, bytes.Length);
            streamWriter.BaseStream.Flush();
        }
        else
        {
            output.Write(outputText);
            output.Flush();
        }
    }

    static string TapeWindowText(BrainfuckStepState state)
    {
        var builder = new StringBuilder();
        for (var i = 0; i < state.Tape.Length; i++)
        {
            if (i > 0)
                builder.Append(' ');
            var index = state.TapeStart + i;
            if (index == state.Pointer)
                builder.Append('*');
            builder.Append('[')
                .Append(index.ToString(CultureInfo.InvariantCulture))
                .Append("]=")
                .Append(state.Tape[i].ToString(CultureInfo.InvariantCulture));
        }
        return builder.ToString();
    }

    static string CellCharSuffix(int cell)
        => cell is >= 0x20 and < 0x7f
            ? $" ('{(char)cell}')"
            : string.Empty;

    static string Format(string key, params object[] args)
        => string.Format(CultureInfo.InvariantCulture, SR.Get(key), args);
}
