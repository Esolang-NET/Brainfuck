// The CLI --syntax-* options deliberately keep the legacy
// semantics (an empty token disables a command, duplicates
// resolve deterministically) that BrainfuckAlphabet cannot
// express, so the legacy form is the CLI's syntax type.
#pragma warning disable CS0618
using Esolang.Brainfuck.Parser;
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
        : this(noUseDefaultValue, incrementPointer, decrementPointer, incrementCurrent, decrementCurrent, output, input, begin, end, preset: null)
    {
    }
    /// <summary>
    /// brainfuck global options, including the syntax preset option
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
    /// <param name="preset">The option selecting a syntax preset (<c>standard</c> or <c>ook</c>) as the base the individual options override, or <see langword="null"/> when no preset option exists.</param>
    public BrainfuckOptionBinder(
        Option<bool> noUseDefaultValue,
        Option<string?> incrementPointer,
        Option<string?> decrementPointer,
        Option<string?> incrementCurrent,
        Option<string?> decrementCurrent,
        Option<string?> output,
        Option<string?> input,
        Option<string?> begin,
        Option<string?> end,
        Option<string?>? preset)
        => (NoUseDefaultValue, IncrementPointer, DecrementPointer, IncrementCurrent, DecrementCurrent, Output, Input, Begin, End, Preset) = (noUseDefaultValue, incrementPointer, decrementPointer, incrementCurrent, decrementCurrent, output, input, begin, end, preset);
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
    /// Deconstructs the brainfuck global options, including the
    /// syntax preset option.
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
    /// <param name="preset">The option selecting a syntax preset, or <see langword="null"/> when no preset option exists.</param>
    public void Deconstruct(
        out Option<bool> noUseDefaultValue,
        out Option<string?> incrementPointer,
        out Option<string?> decrementPointer,
        out Option<string?> incrementCurrent,
        out Option<string?> decrementCurrent,
        out Option<string?> output,
        out Option<string?> input,
        out Option<string?> begin,
        out Option<string?> end,
        out Option<string?>? preset)
        => (noUseDefaultValue, incrementPointer, decrementPointer, incrementCurrent, decrementCurrent, output, input, begin, end, preset) = (NoUseDefaultValue, IncrementPointer, DecrementPointer, IncrementCurrent, DecrementCurrent, Output, Input, Begin, End, Preset);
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
    /// Syntax preset (<c>standard</c> or <c>ook</c>) used as the
    /// base the individual options override, when the host
    /// registered a preset option.
    /// </summary>
    readonly Option<string?>? Preset;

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
        => new Option?[]
        {
            NoUseDefaultValue, IncrementPointer, DecrementPointer,
            IncrementCurrent, DecrementCurrent, Output, Input, Begin, End,
            Preset,
        }.Any(option => option is not null
            && parseResult.GetResult(option) is { Implicit: false });

    /// <summary>
    /// Validates the syntax preset selection: the preset must name
    /// a known preset (<c>standard</c> or <c>ook</c>, case-insensitive)
    /// and cannot be combined with
    /// <c>--syntax-no-use-default-value</c>, whose meaning (no base
    /// syntax at all) conflicts with a preset base. Individual
    /// <c>--syntax-*</c> options may override a preset.
    /// </summary>
    /// <param name="parseResult">The parsed result.</param>
    /// <returns>The validation error, or <see langword="null"/> when the selection is valid.</returns>
    public string? GetSyntaxValidationError(ParseResult parseResult)
    {
        if (Preset is null || parseResult.GetValue(Preset) is not { } preset)
            return null;
        if (NormalizePreset(preset) is null)
            return SR.Get("SyntaxPresetInvalidError");
        if (parseResult.GetValue(NoUseDefaultValue))
            return SR.Get("SyntaxPresetNoUseDefaultError");
        return null;
    }

    static string? NormalizePreset(string preset)
        => preset.Trim().ToLowerInvariant() switch
        {
            "standard" => "standard",
            "ook" => "ook",
            _ => null,
        };

    /// <summary>
    /// Gets effective Brainfuck syntax options from the parse result:
    /// the selected preset (or the default syntax, or no base under
    /// <c>--syntax-no-use-default-value</c>) with individual
    /// <c>--syntax-*</c> options overriding it. Call
    /// <see cref="GetSyntaxValidationError"/> first; an unknown
    /// preset name is treated as no preset here.
    /// </summary>
    /// <param name="parseResult">The parsed result.</param>
    /// <returns>The resolved options.</returns>
    public IBrainfuckOptions GetValue(ParseResult parseResult)
    {
        // The base syntax each individual option overrides: a
        // preset when one was selected (an unknown preset name,
        // which GetSyntaxValidationError reports, falls back to no
        // preset here), otherwise the default syntax, or no base
        // at all under --syntax-no-use-default-value (unspecified
        // commands then stay null, disabling them). An individual
        // option given an empty value counts as unspecified and
        // keeps the base token, as it always has with the default
        // syntax.
        var noUseDefaultValue = parseResult.GetValue(NoUseDefaultValue);
        var preset = Preset is null ? null : parseResult.GetValue(Preset);
        var alphabet = (preset is null ? null : NormalizePreset(preset)) switch
        {
            "standard" => BrainfuckAlphabet.Standard,
            "ook" => BrainfuckAlphabet.Ook,
            _ => null,
        };
        string? Resolve(string? value, string? presetToken, string defaultToken)
            => !string.IsNullOrEmpty(value)
                ? value
                : presetToken ?? (noUseDefaultValue ? null : defaultToken);
        return new BrainfuckOptions(
            IncrementPointer: Resolve(
                parseResult.GetValue(IncrementPointer),
                alphabet?.IncrementPointer,
                BrainfuckOptionsDefault.IncrementPointer)!,
            DecrementPointer: Resolve(
                parseResult.GetValue(DecrementPointer),
                alphabet?.DecrementPointer,
                BrainfuckOptionsDefault.DecrementPointer)!,
            IncrementCurrent: Resolve(
                parseResult.GetValue(IncrementCurrent),
                alphabet?.IncrementCurrent,
                BrainfuckOptionsDefault.IncrementCurrent)!,
            DecrementCurrent: Resolve(
                parseResult.GetValue(DecrementCurrent),
                alphabet?.DecrementCurrent,
                BrainfuckOptionsDefault.DecrementCurrent)!,
            Output: Resolve(
                parseResult.GetValue(Output),
                alphabet?.Output,
                BrainfuckOptionsDefault.Output)!,
            Input: Resolve(
                parseResult.GetValue(Input),
                alphabet?.Input,
                BrainfuckOptionsDefault.Input)!,
            Begin: Resolve(
                parseResult.GetValue(Begin),
                alphabet?.Begin,
                BrainfuckOptionsDefault.Begin)!,
            End: Resolve(
                parseResult.GetValue(End),
                alphabet?.End,
                BrainfuckOptionsDefault.End)!
        );
    }
}
