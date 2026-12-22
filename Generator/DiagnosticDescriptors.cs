using Microsoft.CodeAnalysis;

namespace Esolang.Brainfuck.Generator;

/// <summary>
/// Provides diagnostic definitions reported during source generation.
/// </summary>
public static class DiagnosticDescriptors
{
    const string Category = "Brainfuck";

    /// <summary>
    /// BF0001: Invalid source parameter.
    /// </summary>
    public static readonly DiagnosticDescriptor InvalidValueParameter = new(
        id: "BF0001",
        title: "Invalid source parameter",
        messageFormat: "The method '{0}' must specify exactly one Brainfuck source: a non-empty inline source argument or a SourcePath; neither may be null, and SourcePath may not be blank",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>
    /// BF0002: Unsupported return type.
    /// </summary>
    public static readonly DiagnosticDescriptor InvalidReturnType = new(
        id: "BF0002",
        title: "Unsupported return type",
        messageFormat: "The method return type '{0}' is not supported for Brainfuck code generation",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>
    /// BF0003: Unsupported parameter type.
    /// </summary>
    public static readonly DiagnosticDescriptor InvalidParameter = new(
        id: "BF0003",
        title: "Unsupported parameter type",
        messageFormat: "The parameter '{0}' of the method has an unsupported type",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>
    /// BF0004: Duplicate parameter type.
    /// </summary>
    public static readonly DiagnosticDescriptor DuplicateParameter = new(
        id: "BF0004",
        title: "Duplicate parameter type",
        messageFormat: "The parameter type '{0}' is duplicated and not supported",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>
    /// BF0005: Unsupported parameter pattern.
    /// </summary>
    public static readonly DiagnosticDescriptor NotSupportParameterPattern = new(
        id: "BF0005",
        title: "Unsupported parameter pattern",
        messageFormat: "Input parameters use an unsupported combination (allowed: one of 'string', 'PipeReader', or 'TextReader')",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>
    /// BF0006: Return type and output parameter conflict.
    /// </summary>
    public static readonly DiagnosticDescriptor NotSupportParameterAndReturnTypePattern = new(
        id: "BF0006",
        title: "Return type and output parameter conflict",
        messageFormat: "The output parameter type '{0}' cannot be combined with return type '{1}'",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>
    /// BF0007: Required output interface not provided.
    /// </summary>
    public static readonly DiagnosticDescriptor RequiredOutputInterface = new(
        id: "BF0007",
        title: "Required output interface not provided",
        messageFormat: "The Brainfuck source requires output, but the method does not provide an output mechanism",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>
    /// BF0008: Required input interface not provided.
    /// </summary>
    public static readonly DiagnosticDescriptor RequiredInputInterface = new(
        id: "BF0008",
        title: "Required input interface not provided",
        messageFormat: "The Brainfuck source requires input, but the method does not provide an input mechanism",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>
    /// BF0009: Input interface provided but not required.
    /// </summary>
    public static readonly DiagnosticDescriptor UnusedInputParameter = new(
        id: "BF0009",
        title: "Input interface provided but not required",
        messageFormat: "The Brainfuck source does not require input, but the method provides input parameter '{0}'",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Hidden,
        isEnabledByDefault: true);

    /// <summary>
    /// BF0010: Language version may be too low for generated code.
    /// </summary>
    public static readonly DiagnosticDescriptor LanguageVersionTooLow = new(
        id: "BF0010",
        title: "Language version may be too low",
        messageFormat: "The method '{0}' may require C# 9.0 or later, but the current language version is '{1}'",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    /// <summary>
    /// BF0011: Method must be partial.
    /// </summary>
    public static readonly DiagnosticDescriptor MethodMustBePartial = new(
        id: "BF0011",
        title: "Method must be partial",
        messageFormat: "The method '{0}' must be declared as 'partial'",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>
    /// BF0012: Output interface provided but not required.
    /// </summary>
    public static readonly DiagnosticDescriptor UnusedOutputParameter = new(
        id: "BF0012",
        title: "Output interface provided but not required",
        messageFormat: "The Brainfuck source does not require output, but the method provides an output parameter of type '{0}'",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Hidden,
        isEnabledByDefault: true);

    /// <summary>
    /// BF0013: Invalid alphabet specification.
    /// </summary>
    public static readonly DiagnosticDescriptor InvalidAlphabet = new(
        id: "BF0013",
        title: "Invalid alphabet specification",
        messageFormat: "The alphabet specification for method '{0}' is invalid: {1}",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>
    /// BF0014: Conflicting specification.
    /// </summary>
    public static readonly DiagnosticDescriptor ConflictingSpecification = new(
        id: "BF0014",
        title: "Conflicting specification",
        messageFormat: "The specification for method '{0}' is conflicting: {1}",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>
    /// BF0015: Source file not found.
    /// </summary>
    public static readonly DiagnosticDescriptor SourceFileNotFound = new(
        id: "BF0015",
        title: "Source file not found",
        messageFormat: "The Brainfuck source file '{0}' could not be found in AdditionalFiles (add it as a BrainfuckProgram item)",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>
    /// BF0016: Ambiguous source file.
    /// </summary>
    public static readonly DiagnosticDescriptor AmbiguousSourceFile = new(
        id: "BF0016",
        title: "Ambiguous source file",
        messageFormat: "The Brainfuck source path '{0}' does not uniquely match an AdditionalFiles path (candidates: {1}); the first candidate is used, so specify a more specific path or set BrainfuckLogicalPath to disambiguate",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    /// <summary>
    /// BF0017: Legacy token-field form.
    /// </summary>
    public static readonly DiagnosticDescriptor LegacyTokenFields = new(
        id: "BF0017",
        title: "Legacy token-field form",
        messageFormat: "The method '{0}' specifies token fields without Syntax, the legacy alphabet form; specify Syntax = BrainfuckSyntax.Custom together with all eight token fields (or a predefined Syntax) instead. A legacy form that relies on omitted fields taking the standard token, an empty field disabling a command, or duplicate tokens has no alphabet equivalent.",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    /// <summary>
    /// BF0018: Unbalanced brackets.
    /// </summary>
    public static readonly DiagnosticDescriptor UnbalancedBrackets = new(
        id: "BF0018",
        title: "Unbalanced brackets",
        messageFormat: "The Brainfuck source for method '{0}' has unbalanced brackets ({1} unmatched Begin, {2} unmatched End); an unmatched bracket is generated as a no-op, so the loop it was meant to form does not exist",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);
}
