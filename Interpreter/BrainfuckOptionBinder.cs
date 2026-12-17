using System.CommandLine;
namespace Esolang.Brainfuck.Interpreter;

/// <summary>
/// brainfuck global options
/// </summary>
public class BrainfuckOptionBinder
{
    /// <summary>
    /// brainfuck global options
    /// </summary>
    /// <param name="noUseDefaultValue">The option that disables the default Brainfuck syntax assignment.</param>
    /// <param name="incrementPointer">The option configuring the pointer-increment token.</param>
    /// <param name="decrementPointer">The option configuring the pointer-decrement token.</param>
    /// <param name="incrementCurrent">The option configuring the current-cell increment token.</param>
    /// <param name="decrementCurrent">The option configuring the current-cell decrement token.</param>
    /// <param name="output">The option configuring the output token.</param>
    /// <param name="input">The option configuring the input token.</param>
    /// <param name="begin">The option configuring the loop-begin token.</param>
    /// <param name="end">The option configuring the loop-end token.</param>
    public BrainfuckOptionBinder(
        Option<bool> noUseDefaultValue,
        Option<string?> incrementPointer,
        Option<string?> decrementPointer,
        Option<string?> incrementCurrent,
        Option<string?> decrementCurrent,
        Option<string?> output,
        Option<string?> input,
        Option<string?> begin,
        Option<string?> end)
        => (NoUseDefaultValue, IncrementPointer, DecrementPointer, IncrementCurrent, DecrementCurrent, Output, Input, Begin, End) = (noUseDefaultValue, incrementPointer, decrementPointer, incrementCurrent, decrementCurrent, output, input, begin, end);
    /// <summary>
    /// Deconstructs the brainfuck global options.
    /// </summary>
    /// <param name="noUseDefaultValue">The option that disables the default Brainfuck syntax assignment.</param>
    /// <param name="incrementPointer">The option configuring the pointer-increment token.</param>
    /// <param name="decrementPointer">The option configuring the pointer-decrement token.</param>
    /// <param name="incrementCurrent">The option configuring the current-cell increment token.</param>
    /// <param name="decrementCurrent">The option configuring the current-cell decrement token.</param>
    /// <param name="output">The option configuring the output token.</param>
    /// <param name="input">The option configuring the input token.</param>
    /// <param name="begin">The option configuring the loop-begin token.</param>
    /// <param name="end">The option configuring the loop-end token.</param>
    public void Deconstruct(
        out Option<bool> noUseDefaultValue,
        out Option<string?> incrementPointer,
        out Option<string?> decrementPointer,
        out Option<string?> incrementCurrent,
        out Option<string?> decrementCurrent,
        out Option<string?> output,
        out Option<string?> input,
        out Option<string?> begin,
        out Option<string?> end)
        => (noUseDefaultValue, incrementPointer, decrementPointer, incrementCurrent, decrementCurrent, output, input, begin, end) = (NoUseDefaultValue, IncrementPointer, DecrementPointer, IncrementCurrent, DecrementCurrent, Output, Input, Begin, End);
    /// <summary>
    /// internal brainfuck options model
    /// </summary>
    /// <param name="IncrementPointer">Increment the data pointer by one (to point to the next cell to the right).</param>
    /// <param name="DecrementPointer">Decrement the data pointer by one (to point to the next cell to the left).</param>
    /// <param name="IncrementCurrent">Increment the byte at the data pointer by one.</param>
    /// <param name="DecrementCurrent">Decrement the byte at the data pointer by one.</param>
    /// <param name="Output">Output the byte at the data pointer.</param>
    /// <param name="Input">Accept one byte of input, storing its value in the byte at the data pointer.</param>
    /// <param name="Begin">If the byte at the data pointer is zero, then instead of moving the instruction pointer forward to the next command, jump it forward to the command after the matching ] command.</param>
    /// <param name="End">If the byte at the data pointer is nonzero, then instead of moving the instruction pointer forward to the next command, jump it back to the command after the matching [ command.</param>
    record BrainfuckOptions(string IncrementPointer, string DecrementPointer, string IncrementCurrent, string DecrementCurrent, string Output, string Input, string Begin, string End) : IBrainfuckOptions;
    /// <summary>
    /// no use default value.
    /// </summary>
    readonly Option<bool> NoUseDefaultValue;
    /// <summary>
    /// Increment the data pointer by one (to point to the next cell to the right).
    /// </summary>
    readonly Option<string?> IncrementPointer;
    /// <summary>
    /// Decrement the data pointer by one (to point to the next cell to the left).
    /// </summary>
    readonly Option<string?> DecrementPointer;
    /// <summary>
    /// Increment the byte at the data pointer by one.
    /// </summary>
    readonly Option<string?> IncrementCurrent;
    /// <summary>
    /// Decrement the byte at the data pointer by one.
    /// </summary>
    readonly Option<string?> DecrementCurrent;
    /// <summary>
    /// Output the byte at the data pointer.
    /// </summary>
    readonly Option<string?> Output;
    /// <summary>
    /// Accept one byte of input, storing its value in the byte at the data pointer.
    /// </summary>
    readonly Option<string?> Input;
    /// <summary>
    /// If the byte at the data pointer is zero, then instead of moving the instruction pointer forward to the next command, jump it forward to the command after the matching ] command.
    /// </summary>
    readonly Option<string?> Begin;
    /// <summary>
    /// If the byte at the data pointer is nonzero, then instead of moving the instruction pointer forward to the next command, jump it back to the command after the matching [ command.
    /// </summary>
    readonly Option<string?> End;

    /// <summary>
    /// Whether any syntax option was explicitly specified on the
    /// command line (as opposed to taking its default). Used when
    /// resuming from a state token: the token stores the effective
    /// syntax, so unspecified syntax options must not override it,
    /// while explicitly specified ones must match it.
    /// </summary>
    /// <param name="parseResult">The parsed result.</param>
    /// <returns><see langword="true"/> when a syntax option was given explicitly.</returns>
    public bool HasExplicitSyntaxOptions(ParseResult parseResult)
        => new Option[]
        {
            NoUseDefaultValue, IncrementPointer, DecrementPointer,
            IncrementCurrent, DecrementCurrent, Output, Input, Begin, End,
        }.Any(option => parseResult.GetResult(option) is { Implicit: false });

    /// <summary>
    /// Gets effective Brainfuck syntax options from the parse result.
    /// </summary>
    /// <param name="parseResult">The parsed result.</param>
    /// <returns>The resolved options.</returns>
    public IBrainfuckOptions GetValue(ParseResult parseResult)
    {
        var noUseDefaultValue = parseResult.GetValue(NoUseDefaultValue);
        var incrementPointer = parseResult.GetValue(IncrementPointer);
        if (!noUseDefaultValue && string.IsNullOrEmpty(incrementPointer))
            incrementPointer = BrainfuckOptionsDefault.IncrementPointer;
        var decrementPointer = parseResult.GetValue(DecrementPointer);
        if (!noUseDefaultValue && string.IsNullOrEmpty(decrementPointer))
            decrementPointer = BrainfuckOptionsDefault.DecrementPointer;
        var incrementCurrent = parseResult.GetValue(IncrementCurrent);
        if (!noUseDefaultValue && string.IsNullOrEmpty(incrementCurrent))
            incrementCurrent = BrainfuckOptionsDefault.IncrementCurrent;
        var decrementCurrent = parseResult.GetValue(DecrementCurrent);
        if (!noUseDefaultValue && string.IsNullOrEmpty(decrementCurrent))
            decrementCurrent = BrainfuckOptionsDefault.DecrementCurrent;
        var output = parseResult.GetValue(Output);
        if (!noUseDefaultValue && string.IsNullOrEmpty(output))
            output = BrainfuckOptionsDefault.Output;
        var input = parseResult.GetValue(Input);
        if (!noUseDefaultValue && string.IsNullOrEmpty(input))
            input = BrainfuckOptionsDefault.Input;
        var begin = parseResult.GetValue(Begin);
        if (!noUseDefaultValue && string.IsNullOrEmpty(begin))
            begin = BrainfuckOptionsDefault.Begin;
        var end = parseResult.GetValue(End);
        if (!noUseDefaultValue && string.IsNullOrEmpty(end))
            end = BrainfuckOptionsDefault.End;
        return new BrainfuckOptions(
            IncrementPointer: incrementPointer!,
            DecrementPointer: decrementPointer!,
            IncrementCurrent: incrementCurrent!,
            DecrementCurrent: decrementCurrent!,
            Output: output!,
            Input: input!,
            Begin: begin!,
            End: end!
        );
    }
}
