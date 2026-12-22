// The legacy BrainfuckOptions form is the generator's resolved
// syntax representation (it alone can disable or duplicate a
// command token); the attribute surface steers users to
// BrainfuckSyntax/BrainfuckAlphabet (BF0017).
#pragma warning disable CS0618
using Esolang.Brainfuck.Generator.Sequences;
using Esolang.Brainfuck.Parser;
using System.Collections.Immutable;
using Esolang.Generator;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using static Esolang.Brainfuck.BrainfuckSequence;
using static Esolang.Generator.BindingError;

namespace Esolang.Brainfuck.Generator;

public partial class MethodGenerator
{
    static EmittedMethod Emit(SourceProductionContext context, GeneratorAttributeSyntaxContext source, ImmutableArray<AdditionalSourceFile> files, LanguageVersion currentLanguageVersion, Compilation compilation, KnownTypes types)
    {
        Status status = new(context, source, files, currentLanguageVersion, compilation, types);
        if (status.HasError)
            return EmitErrorMethod(status);
        return EmitSuccessMethod(status);
    }

    /// <summary>
    /// Emits the source code for a method with the specified status.
    /// </summary>
    /// <param name="status">The status of the method generation.</param>
    /// <returns>The emitted method.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="status"/> carries a generation error.</exception>
    static EmittedMethod EmitSuccessMethod(in Status status)
    {
        if (status.HasError) throw new ArgumentException("invalid status.", nameof(status));
        var methodSymbol = status.MethodSymbol;
        var (openingDefinitionCode, codeForClosingDefinition) = Utils.GenerateOpeningClosingTypeDefinitionCode(methodSymbol);
        var methodModifier = DeclarationModifiers(status);
        // Generated locals must not collide with user names in
        // scope (parameters, type parameters, containing members):
        // a shared name is CS0136/CS0412, or shadows the member a
        // binder expression refers to (a logger field named like a
        // generated local). The prefix is empty unless a generated
        // name is taken.
        var localPrefix = Utils.LocalNamePrefix(methodSymbol, "__bf_", GeneratedLocalNames);
        InternalOptions writeOption = new(
            Space: SPACE,
            VariableStack: localPrefix + STACK_NAME,
            VariableStackIndex: localPrefix + STACK_INDEX,
            LocalPrefix: localPrefix,
            VariableCancellationToken: status.ParameterOptions.Value.VariableCancellation,
            VariablePipeWriter: status.ParameterOptions.Value.VariablePipeWriter,
            VariableTextWriter: status.ParameterOptions.Value.VariableTextWriter,
            VariablePipeReader: status.ParameterOptions.Value.VariablePipeReader,
            VariableTextReader: status.ParameterOptions.Value.VariableTextReader,
            VariableInputString: status.ParameterOptions.Value.VariableInputString,
            VariableLogger: status.ParameterOptions.Value.VariableLogger
        );
        var returnTypeSyntax = TypeDisplay(methodSymbol.ReturnType);
        var methodBodyCode = GenerateMethodBodyCode(2, status.Sequences, ref writeOption, methodSymbol, status);
        var withAsync = status.IsAsyncMethod && writeOption.UseAwait ? "async" : string.Empty;

        var generatedSourceCode = $$"""
            {{openingDefinitionCode}}
            {{SPACE}}{{GeneratedCodeAttributeSource}}
            {{SPACE}}{{methodModifier}} {{withAsync}} {{returnTypeSyntax}} {{Utils.EscapeIdentifier(methodSymbol.Name)}}{{TypeParameterList(methodSymbol)}}({{status.ParameterOptions.Value.ParameterSymbols}}){{ConstraintClauses(methodSymbol)}}
            {{SPACE}}{
            {{methodBodyCode}}
            {{SPACE}}}
            {{codeForClosingDefinition}}
            """;

        var features = RuntimeFacadeFeatures.None;
        if (writeOption.UseListAsMemory) features |= RuntimeFacadeFeatures.UseListAsMemory;
        if (writeOption.HasLoggerParameter) features |= RuntimeFacadeFeatures.UseLogger;
        return new EmittedMethod(generatedSourceCode, features);
    }

    /// <summary>
    /// Emits the source code for a method that reports an error when invoked.
    /// </summary>
    /// <param name="status">The status of the method generation.</param>
    /// <returns>The emitted method.</returns>
    static EmittedMethod EmitErrorMethod(in Status status)
    {
        if (!status.HasError) throw new ArgumentException("status must have error.", nameof(status));
        var (description, message) = status.Error;
        var errorId = description.Id;
        var methodSymbol = status.MethodSymbol;
        var sb = new StringBuilder();
        var (openingDefinitionCode, codeForClosingDefinition) =
            Utils.GenerateOpeningClosingTypeDefinitionCode(methodSymbol, includeUnsafeContainingTypes: true);
        sb.Append($$"""
        {{openingDefinitionCode}}
        """);

        sb.Append(SPACE).Append(GeneratedCodeAttributeSource).AppendLine();
        var returnType = TypeDisplay(methodSymbol.ReturnType);
        var parameters = string.Join(", ", methodSymbol.Parameters.Select(FormatParameter));

        sb.Append(SPACE).Append(DeclarationModifiers(status)).Append(' ').Append(returnType)
          .Append(' ').Append(Utils.EscapeIdentifier(methodSymbol.Name)).Append(TypeParameterList(methodSymbol))
          .Append('(').Append(parameters).Append(')').Append(ConstraintClauses(methodSymbol)).AppendLine();
        // The message can contain arbitrary user text (for example
        // alphabet tokens in BF0013 details), so it is emitted as an
        // escaped literal rather than interpolated raw.
        var messageLiteral = SymbolDisplay.FormatLiteral($"{errorId}: {message}", quote: true);
        sb.Append($$"""
        {{SPACE}}{
        {{SPACE}}{{SPACE}}throw new global::System.NotImplementedException({{messageLiteral}});
        {{SPACE}}}
        {{codeForClosingDefinition}}

        """);


        return new EmittedMethod(sb.ToString(), RuntimeFacadeFeatures.None);

        static string FormatParameter(IParameterSymbol parameter)
        {
            var modifier = parameter.RefKind switch
            {
                RefKind.In => "in ",
                RefKind.Out => "out ",
                RefKind.Ref => "ref ",
                _ => string.Empty,
            };

            var paramsPrefix = parameter.IsParams ? "params " : string.Empty;
            var typeName = TypeDisplay(parameter.Type);
            return $"{paramsPrefix}{modifier}{typeName} {Utils.EscapeIdentifier(parameter.Name)}";
        }
    }
    // Modifiers of the generated implementing declaration. They must
    // match the defining declaration: accessibility only when it was
    // written (a classic partial method omits it, and adding the
    // implicit private is CS8799), plus static, unsafe (CS0764), and
    // readonly (CS8663) when present.
    static string DeclarationModifiers(in Status status)
    {
        var modifiers = new List<string>();
        if (status.HasExplicitAccessibility)
            modifiers.Add(SyntaxFacts.GetText(status.MethodSymbol.DeclaredAccessibility));
        if (status.MethodSymbol.IsStatic)
            modifiers.Add("static");
        if (status.IsUnsafe)
            modifiers.Add("unsafe");
        if (status.IsReadOnly)
            modifiers.Add("readonly");
        modifiers.Add("partial");
        return string.Join(" ", modifiers);
    }

    // The implementing partial declaration must repeat the defining
    // declaration's type parameter list and constraints, or the
    // consumer's build fails: omitting the list leaves the
    // implementation unmatched (CS0759/CS8795), omitting a
    // constraint is CS0761, and a nullability-only difference
    // (class? versus class, notnull omitted) is CS8667. Names go
    // through ToDisplayString so a keyword type parameter (@event)
    // keeps its @ in the generated code.

    // A type parameter named like a contextual keyword (@scoped,
    // @async, @partial) is not escaped by EscapeKeywordIdentifiers,
    // and unqualified in a declaration it is misparsed as a
    // modifier, so top-level type parameters go through
    // EscapeIdentifier. Other types are fully qualified.
    static string TypeDisplay(ITypeSymbol type)
        => type is ITypeParameterSymbol typeParameter
            ? Utils.EscapeIdentifier(typeParameter.Name)
                + (type.NullableAnnotation == NullableAnnotation.Annotated ? "?" : string.Empty)
            : type.ToDisplayString(FullyQualifiedNullableFormat);

    static string TypeParameterList(IMethodSymbol methodSymbol)
        => methodSymbol.TypeParameters.Length == 0
            ? string.Empty
            : "<" + string.Join(", ", methodSymbol.TypeParameters.Select(static parameter =>
                Utils.EscapeIdentifier(parameter.Name))) + ">";

    static string ConstraintClauses(IMethodSymbol methodSymbol)
    {
        var builder = new StringBuilder();
        foreach (var parameter in methodSymbol.TypeParameters)
        {
            if (ConstraintText(parameter) is { } constraints)
            {
                builder.Append(" where ")
                    .Append(Utils.EscapeIdentifier(parameter.Name))
                    .Append(" : ")
                    .Append(constraints);
            }
        }
        return builder.ToString();
    }

    // Constraint list for one type parameter, in the only order the
    // language allows: the primary constraint (class/struct/
    // unmanaged/notnull) first, then base-type and interface
    // constraints, then new(), then the allows ref struct
    // anti-constraint last. Null when the parameter is unconstrained.
    static string? ConstraintText(ITypeParameterSymbol parameter)
    {
        var constraints = new List<string>();
        // unmanaged implies struct (both flags are set), and the two
        // cannot be written together, so unmanaged wins.
        if (parameter.HasUnmanagedTypeConstraint)
            constraints.Add("unmanaged");
        else if (parameter.HasValueTypeConstraint)
            constraints.Add("struct");
        else if (parameter.HasReferenceTypeConstraint)
            constraints.Add(
                parameter.ReferenceTypeConstraintNullableAnnotation == NullableAnnotation.Annotated
                    ? "class?"
                    : "class");
        else if (parameter.HasNotNullConstraint)
            constraints.Add("notnull");
        constraints.AddRange(parameter.ConstraintTypes.Select(static type =>
            TypeDisplay(type)));
        if (parameter.HasConstructorConstraint)
            constraints.Add("new()");
        if (parameter.AllowsRefLikeType)
            constraints.Add("allows ref struct");
        return constraints.Count == 0 ? null : string.Join(", ", constraints);
    }

    // FullyQualifiedFormat drops nullable reference type annotations,
    // which would make the generated partial declaration disagree with
    // the user's declaration (CS8611) for e.g. TextReader? parameters.
    static readonly SymbolDisplayFormat FullyQualifiedNullableFormat =
        SymbolDisplayFormat.FullyQualifiedFormat.WithMiscellaneousOptions(
            SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers |
            SymbolDisplayMiscellaneousOptions.UseSpecialTypes |
            SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);
    const string SPACE = "    ";
    const string STACK_NAME = "stack";
    const string STACK_INDEX = "stackIndex";

    // Every local (and the AsMemory local function) the success
    // path can declare in the generated method body. Keep in sync
    // with the templates in GenerateMethodBodyCode/WriteSequence:
    // each is emitted with InternalOptions.LocalPrefix in front.
    static readonly string[] GeneratedLocalNames =
    [
        STACK_NAME, STACK_INDEX,
        "__bfInputBuffer", "__bfInputExhausted",
        "__bfPipeReader", "__bfPipeWriter",
        "outputPipe", "pipeWriter", "pipeReader", "inputPipe",
        "bytes", "text", "stream", "reader", "returnString",
        "resultArray", "outputResult", "outputText",
        "value", "result",
        "__bfPipeReaderValue", "__bfPipeReaderAdvance", "__bfPipeWriterValue",
        "AsMemory", "self",
    ];

    static string GenerateAsyncReturnCode(string space, in Status status, IMethodSymbol methodSymbol)
    {
        var returnType_ = (INamedTypeSymbol)methodSymbol.ReturnType;
        var innerType = returnType_.TypeArguments.First();
        var annotation = returnType_.TypeArgumentNullableAnnotations.First();
        var builder = new StringBuilder();
        var isTask = status.ReturnKind is MethodReturnKind.TaskNullableString or MethodReturnKind.TaskString;
        var isNullable = status.ReturnKind is MethodReturnKind.TaskNullableString or MethodReturnKind.ValueTaskNullableString;

        if (isNullable)
        {
            var bang = annotation is NullableAnnotation.None ? "!" : string.Empty;
            var returnVal = $"default({innerType.ToDisplayString()}){bang}";
            if (isTask)
                builder.AppendLine($"{space}return global::System.Threading.Tasks.Task.FromResult<{innerType.ToDisplayString()}>({returnVal});");
            else
                builder.AppendLine($"{space}return new global::System.Threading.Tasks.ValueTask<{innerType.ToDisplayString()}>({returnVal});");
        }
        else
        {
            if (isTask)
                builder.AppendLine($"{space}return global::System.Threading.Tasks.Task.FromResult(string.Empty);");
            else
                builder.AppendLine($"{space}return new global::System.Threading.Tasks.ValueTask<string>(string.Empty);");
        }
        return builder.ToString();
    }

    static string GenerateStringReturnCode(string space, in Status status)
    {
        var builder = new StringBuilder();
        var returnVal = status.ReturnKind is MethodReturnKind.NullableString or MethodReturnKind.TaskNullableString or MethodReturnKind.ValueTaskNullableString ? "null!" : "string.Empty";
        builder.AppendLine($"{space}return {returnVal};");
        return builder.ToString();
    }

    /// <summary>
    /// Generates the method body code for the specified Brainfuck sequence.
    /// </summary>
    /// <param name="indent">Indent level (4 spaces per level).</param>
    /// <param name="sequences">The command sequence.</param>
    /// <param name="options">Internal generation options.</param>
    /// <param name="methodSymbol">The method symbol for which the code is being generated.</param>
    /// <param name="status">The generation status (return kind, input/output requirements, and diagnostics state).</param>
    /// <returns>The generated method body source code.</returns>
    static string GenerateMethodBodyCode(int indent, BrainfuckSequenceEnumerable sequences, ref InternalOptions options, IMethodSymbol methodSymbol, in Status status)
    {
        var builder = new StringBuilder();
        // Reader/writer parameters may be declared nullable; a null
        // argument is treated as TextReader.Null / TextWriter.Null
        // (input reads as EOF, output is discarded) instead of
        // dereferencing the maybe-null value, which would warn
        // CS8602/CS8604 in the generated code. PipeReader/PipeWriter
        // have no Null singleton, so the parameter is captured into a
        // local once below and each use is null-guarded.
        var SPACE = options.Space;
        var space = string.Join("", Enumerable.Range(0, indent).Select(v => SPACE));
        #region Variable declarations
        builder.AppendLine($$"""
            {{space}}var {{options.VariableStack}} = new global::System.Collections.Generic.List<byte>(){ 0 };
            {{space}}var {{options.VariableStackIndex}} = 0;
            """);
        if (status.IsInputRequired)
            builder.AppendLine($$"""
                {{space}}var {{options.LocalPrefix}}__bfInputBuffer = default(global::System.Buffers.ReadOnlySequence<byte>);
                {{space}}var {{options.LocalPrefix}}__bfInputExhausted = false;
                """);
        if (status.IsInputRequired && options.HasPipeReaderParameter)
        {
            builder.AppendLine($"{space}var {options.LocalPrefix}__bfPipeReader = {options.VariablePipeReader};");
            options = options with { VariablePipeReader = options.LocalPrefix + "__bfPipeReader" };
        }
        if (status.IsOutputRequired && options.HasPipeWriterParameter)
        {
            builder.AppendLine($"{space}var {options.LocalPrefix}__bfPipeWriter = {options.VariablePipeWriter};");
            options = options with { VariablePipeWriter = options.LocalPrefix + "__bfPipeWriter" };
        }

        switch (status, options)
        {
            case ({ IsOutputRequired: true }, { HasTextWriterParameter: true, HasPipeWriterParameter: false }):
                options = options with
                {
                    VariablePipeWriter = options.LocalPrefix + "pipeWriter",
                };

                builder.AppendLine($"""
                    {space}var {options.LocalPrefix}outputPipe = new global::System.IO.Pipelines.Pipe();
                    {space}var {options.VariablePipeWriter} = {options.LocalPrefix}outputPipe.Writer;
                    """);
                break;
            case ({ IsOutputRequired: true, ReturnKind: MethodReturnKind.String or MethodReturnKind.NullableString or MethodReturnKind.TaskString or MethodReturnKind.TaskNullableString or MethodReturnKind.ValueTaskString or MethodReturnKind.ValueTaskNullableString }, { HasPipeWriterParameter: false }):
                options = options with
                {
                    VariablePipeWriter = options.LocalPrefix + "pipeWriter",
                };

                builder.AppendLine($"""
                    {space}var {options.LocalPrefix}outputPipe = new global::System.IO.Pipelines.Pipe();
                    {space}var {options.VariablePipeWriter} = {options.LocalPrefix}outputPipe.Writer;
                    """);
                break;
        }

        switch (status, options)
        {
            case ({ IsInputRequired: true }, { HasInputStringParameter: true, HasPipeReaderParameter: false }):
                options = options with
                {
                    VariablePipeReader = options.LocalPrefix + "pipeReader",
                };
                builder.AppendLine($$"""
                    {{space}}global::System.IO.Pipelines.PipeReader {{options.VariablePipeReader}};
                    {{space}}{
                    {{space}}{{SPACE}}var {{options.LocalPrefix}}inputPipe = new global::System.IO.Pipelines.Pipe();
                    {{space}}{{SPACE}}var {{options.LocalPrefix}}bytes = string.IsNullOrEmpty({{options.VariableInputString}}) ? global::System.Array.Empty<byte>() : global::System.Text.Encoding.UTF8.GetBytes({{options.VariableInputString}});
                    {{space}}{{SPACE}}if ({{options.LocalPrefix}}bytes.Length > 0)
                    """);
                if (status is { IsAsyncMethod: true })
                {
                    var withCancel = string.IsNullOrEmpty(options.VariableCancellationToken) ? string.Empty : ", " + options.VariableCancellationToken;
                    builder.AppendLine($$"""
                        {{space}}{{SPACE}}{{SPACE}}await {{options.LocalPrefix}}inputPipe.Writer.WriteAsync({{options.LocalPrefix}}bytes{{withCancel}});
                        {{space}}{{SPACE}}await {{options.LocalPrefix}}inputPipe.Writer.CompleteAsync();
                        """);
                    options = options with
                    {
                        UseAwait = true,
                    };
                }
                else
                {
                    builder.AppendLine($$"""
                        {{space}}{{SPACE}}{{SPACE}}global::System.MemoryExtensions.AsSpan({{options.LocalPrefix}}bytes).CopyTo({{options.LocalPrefix}}inputPipe.Writer.GetSpan({{options.LocalPrefix}}bytes.Length));
                        {{space}}{{SPACE}}{{options.LocalPrefix}}inputPipe.Writer.Advance({{options.LocalPrefix}}bytes.Length);
                        {{space}}{{SPACE}}{{options.LocalPrefix}}inputPipe.Writer.Complete();
                        """);
                }
                builder.AppendLine($$"""
                    {{space}}{{SPACE}}{{options.VariablePipeReader}} = {{options.LocalPrefix}}inputPipe.Reader;
                    {{space}}}
                    """);
                break;
            case ({ IsInputRequired: true }, { HasTextReaderParameter: true, HasPipeReaderParameter: false }):
                options = options with
                {
                    VariablePipeReader = options.LocalPrefix + "pipeReader",
                };
                builder.AppendLine($$"""
                    {{space}}global::System.IO.Pipelines.PipeReader {{options.VariablePipeReader}};
                    {{space}}{
                    {{space}}{{SPACE}}var {{options.LocalPrefix}}inputPipe = new global::System.IO.Pipelines.Pipe();
                    """);
                if (status is { IsAsyncMethod: true })
                {
                    builder.AppendLine($$"""
                        {{space}}{{SPACE}}var {{options.LocalPrefix}}text = await ({{options.VariableTextReader}} ?? global::System.IO.TextReader.Null).ReadToEndAsync();
                        {{space}}{{SPACE}}var {{options.LocalPrefix}}bytes = string.IsNullOrEmpty({{options.LocalPrefix}}text) ? global::System.Array.Empty<byte>() : global::System.Text.Encoding.UTF8.GetBytes({{options.LocalPrefix}}text);
                        {{space}}{{SPACE}}if ({{options.LocalPrefix}}bytes.Length > 0)
                        {{space}}{{SPACE}}{{SPACE}}await {{options.LocalPrefix}}inputPipe.Writer.WriteAsync({{options.LocalPrefix}}bytes);
                        {{space}}{{SPACE}}await {{options.LocalPrefix}}inputPipe.Writer.CompleteAsync();
                        """);
                    options = options with
                    {
                        UseAwait = true,
                    };
                }
                else
                {
                    builder.AppendLine($$"""
                        {{space}}{{SPACE}}var {{options.LocalPrefix}}text = ({{options.VariableTextReader}} ?? global::System.IO.TextReader.Null).ReadToEnd();
                        {{space}}{{SPACE}}var {{options.LocalPrefix}}bytes = string.IsNullOrEmpty({{options.LocalPrefix}}text) ? global::System.Array.Empty<byte>() : global::System.Text.Encoding.UTF8.GetBytes({{options.LocalPrefix}}text);
                        {{space}}{{SPACE}}if ({{options.LocalPrefix}}bytes.Length > 0)
                        {{space}}{{SPACE}}{
                        {{space}}{{SPACE}}{{SPACE}}global::System.MemoryExtensions.AsSpan({{options.LocalPrefix}}bytes).CopyTo({{options.LocalPrefix}}inputPipe.Writer.GetSpan({{options.LocalPrefix}}bytes.Length));
                        {{space}}{{SPACE}}{{SPACE}}{{options.LocalPrefix}}inputPipe.Writer.Advance({{options.LocalPrefix}}bytes.Length);
                        {{space}}{{SPACE}}}
                        {{space}}{{SPACE}}{{options.LocalPrefix}}inputPipe.Writer.Complete();
                        """);
                }
                builder.AppendLine($$"""
                    {{space}}{{SPACE}}{{options.VariablePipeReader}} = {{options.LocalPrefix}}inputPipe.Reader;
                    {{space}}}
                    """);
                break;
        }
        #endregion

        var seq = sequences.Select((v, i) => new Sequence(i, v.Sequence, v.Syntax)).ToArray().AsMemory();
        var nest = seq.Nest();
        // Release a leftover unread input buffer on every exit path
        // (normal return, exception, early async-enumerable break):
        // without AdvanceTo the caller's PipeReader stays in
        // "Reading is already in progress".
        var wrapInputFinally = status.IsInputRequired && !string.IsNullOrEmpty(options.VariablePipeReader);
        if (wrapInputFinally)
        {
            builder.AppendLine($"{space}try");
            builder.AppendLine($"{space}{{");
            indent++;
            space += SPACE;
        }
        WriteNest(indent, nest, builder, ref options, status);
        var withCancellation = string.IsNullOrEmpty(options.VariableCancellationToken) ? string.Empty : ", " + options.VariableCancellationToken;

        #region Return statement generation
        switch (status, options)
        {
            case ({ ReturnKind: MethodReturnKind.ValueTaskString or MethodReturnKind.ValueTaskNullableString } and not { IsOutputRequired: true }, { UseAwait: false }):
            case ({ ReturnKind: MethodReturnKind.TaskString or MethodReturnKind.TaskNullableString } and not { IsOutputRequired: true }, { UseAwait: false }):
                {
                    builder.Append(GenerateAsyncReturnCode(space, status, methodSymbol));
                }
                break;

            case ({ ReturnKind: MethodReturnKind.NullableString } and not { IsOutputRequired: true }, _)
                or (
                {
                    ReturnKind: MethodReturnKind.TaskNullableString
                        or MethodReturnKind.ValueTaskNullableString
                } and not { IsOutputRequired: true }, { UseAwait: true }):
                {
                    builder.Append(GenerateStringReturnCode(space, status));
                }
                break;

            case ({ ReturnKind: MethodReturnKind.String } and not { IsOutputRequired: true }, _)
                or ({ ReturnKind: MethodReturnKind.TaskString or MethodReturnKind.ValueTaskString } and not { IsOutputRequired: true }, { UseAwait: true }):
                {
                    builder.Append(GenerateStringReturnCode(space, status));
                }
                break;

            case ({ ReturnKind: MethodReturnKind.TaskString or MethodReturnKind.ValueTaskString, IsOutputRequired: true }, _):
                {
                    builder.AppendLine($$"""
                        {{space}}{
                        {{space}}{{SPACE}}await {{options.VariablePipeWriter}}.CompleteAsync();
                        #if NETCOREAPP3_0_OR_GREATER || NETSTANDARD2_1_OR_GREATER
                        {{space}}{{SPACE}}await using var {{options.LocalPrefix}}stream = new global::System.IO.MemoryStream();
                        #else
                        {{space}}{{SPACE}}using var {{options.LocalPrefix}}stream = new global::System.IO.MemoryStream();
                        #endif
                        {{space}}{{SPACE}}using var {{options.LocalPrefix}}reader = new global::System.IO.StreamReader({{options.LocalPrefix}}stream, global::System.Text.Encoding.UTF8, false, 1024, true);
                        {{space}}{{SPACE}}await {{options.LocalPrefix}}outputPipe.Reader.CopyToAsync({{options.LocalPrefix}}stream{{withCancellation}});
                        {{space}}{{SPACE}}{{options.LocalPrefix}}stream.Seek(0, global::System.IO.SeekOrigin.Begin);
                        {{space}}{{SPACE}}var {{options.LocalPrefix}}returnString = (await {{options.LocalPrefix}}reader.ReadToEndAsync()).TrimEnd('\0');
                        {{space}}{{SPACE}}return {{options.LocalPrefix}}returnString.Length == 0 ? string.Empty : {{options.LocalPrefix}}returnString;
                        {{space}}}

                        """);
                    options = options with
                    {
                        UseAwait = true,
                    };
                }
                break;


            case ({ ReturnKind: MethodReturnKind.TaskNullableString or MethodReturnKind.ValueTaskNullableString, IsOutputRequired: true }, _):
                {
                    builder.AppendLine($$"""
                        {{space}}{
                        {{space}}{{SPACE}}await {{options.VariablePipeWriter}}.CompleteAsync();
                        #if NETCOREAPP3_0_OR_GREATER || NETSTANDARD2_1_OR_GREATER
                        {{space}}{{SPACE}}await using var {{options.LocalPrefix}}stream = new global::System.IO.MemoryStream();
                        #else
                        {{space}}{{SPACE}}using var {{options.LocalPrefix}}stream = new global::System.IO.MemoryStream();
                        #endif
                        {{space}}{{SPACE}}using var {{options.LocalPrefix}}reader = new global::System.IO.StreamReader({{options.LocalPrefix}}stream, global::System.Text.Encoding.UTF8, false, 1024, true);
                        {{space}}{{SPACE}}await {{options.LocalPrefix}}outputPipe.Reader.CopyToAsync({{options.LocalPrefix}}stream{{withCancellation}});
                        {{space}}{{SPACE}}{{options.LocalPrefix}}stream.Seek(0, global::System.IO.SeekOrigin.Begin);
                        {{space}}{{SPACE}}var {{options.LocalPrefix}}returnString = (await {{options.LocalPrefix}}reader.ReadToEndAsync()).TrimEnd('\0');
                        {{space}}{{SPACE}}return {{options.LocalPrefix}}returnString.Length == 0 ? null! : {{options.LocalPrefix}}returnString;
                        {{space}}}

                        """);
                    options = options with
                    {
                        UseAwait = true,
                    };
                }
                break;

            case ({ ReturnKind: MethodReturnKind.String, IsOutputRequired: true }, _):
                {
                    builder.AppendLine($$"""
                        {{space}}{
                        {{space}}{{SPACE}}{{options.VariablePipeWriter}}.Complete();
                        {{space}}{{SPACE}}var {{options.LocalPrefix}}resultArray = {{options.LocalPrefix}}outputPipe.Reader.TryRead(out var {{options.LocalPrefix}}outputResult) ? global::System.Buffers.BuffersExtensions.ToArray({{options.LocalPrefix}}outputResult.Buffer) : global::System.Array.Empty<byte>();
                        {{space}}{{SPACE}}{{options.LocalPrefix}}outputPipe.Reader.Complete();
                        {{space}}{{SPACE}}var {{options.LocalPrefix}}returnString = global::System.Text.Encoding.UTF8.GetString({{options.LocalPrefix}}resultArray).TrimEnd('\0');
                        {{space}}{{SPACE}}return {{options.LocalPrefix}}returnString.Length == 0 ? string.Empty : {{options.LocalPrefix}}returnString;
                        {{space}}}

                        """);
                }
                break;

            case ({ ReturnKind: MethodReturnKind.NullableString, IsOutputRequired: true }, _):
                {
                    builder.AppendLine($$"""
                        {{space}}{
                        {{space}}{{SPACE}}{{options.VariablePipeWriter}}.Complete();
                        {{space}}{{SPACE}}var {{options.LocalPrefix}}resultArray = {{options.LocalPrefix}}outputPipe.Reader.TryRead(out var {{options.LocalPrefix}}outputResult) ? global::System.Buffers.BuffersExtensions.ToArray({{options.LocalPrefix}}outputResult.Buffer) : global::System.Array.Empty<byte>();
                        {{space}}{{SPACE}}{{options.LocalPrefix}}outputPipe.Reader.Complete();
                        {{space}}{{SPACE}}var {{options.LocalPrefix}}returnString = global::System.Text.Encoding.UTF8.GetString({{options.LocalPrefix}}resultArray).TrimEnd('\0');
                        {{space}}{{SPACE}}return {{options.LocalPrefix}}returnString.Length == 0 ? null! : {{options.LocalPrefix}}returnString;
                        {{space}}}

                        """);
                }
                break;

            case ({ ReturnKind: MethodReturnKind.IAsyncEnumerableByte }, { UseAwait: false }):
                options = options with
                {
                    UseAwait = true,
                };
                builder.AppendLine($$"""
                    {{space}}await global::System.Threading.Tasks.Task.CompletedTask;

                    """);
                builder.AppendLine($$"""
                    {{space}}yield break;

                    """);
                break;

            case ({ ReturnKind: MethodReturnKind.IEnumerableByte or MethodReturnKind.IAsyncEnumerableByte }, _):
                builder.AppendLine($$"""
                    {{space}}yield break;

                    """);
                break;

            case ({ IsOutputRequired: true, IsAsyncMethod: true }, { HasTextWriterParameter: true }):
                builder.AppendLine($$"""
                    {{space}}{
                    {{space}}{{SPACE}}await {{options.VariablePipeWriter}}.CompleteAsync();
                    {{space}}{{SPACE}}var {{options.LocalPrefix}}outputResult = await {{options.LocalPrefix}}outputPipe.Reader.ReadAsync();
                    {{space}}{{SPACE}}var {{options.LocalPrefix}}outputText = global::System.Text.Encoding.UTF8.GetString(global::System.Buffers.BuffersExtensions.ToArray({{options.LocalPrefix}}outputResult.Buffer)).TrimEnd('\0');
                    {{space}}{{SPACE}}{{options.LocalPrefix}}outputPipe.Reader.Complete();
                    {{space}}{{SPACE}}if ({{options.LocalPrefix}}outputText.Length > 0)
                    {{space}}{{SPACE}}{{SPACE}}await ({{options.VariableTextWriter}} ?? global::System.IO.TextWriter.Null).WriteAsync({{options.LocalPrefix}}outputText);
                    {{space}}}

                    """);
                options = options with
                {
                    UseAwait = true,
                };
                if (status.ReturnKind is MethodReturnKind.TaskInt32 or MethodReturnKind.ValueTaskInt32)
                    builder.AppendLine($"{space}return 0;");
                break;

            case ({ IsOutputRequired: true }, { HasTextWriterParameter: true }):
                builder.AppendLine($$"""
                    {{space}}{
                    {{space}}{{SPACE}}{{options.VariablePipeWriter}}.Complete();
                    {{space}}{{SPACE}}var {{options.LocalPrefix}}outputText = {{options.LocalPrefix}}outputPipe.Reader.TryRead(out var {{options.LocalPrefix}}outputResult) ? global::System.Text.Encoding.UTF8.GetString(global::System.Buffers.BuffersExtensions.ToArray({{options.LocalPrefix}}outputResult.Buffer)).TrimEnd('\0') : string.Empty;
                    {{space}}{{SPACE}}{{options.LocalPrefix}}outputPipe.Reader.Complete();
                    {{space}}{{SPACE}}if ({{options.LocalPrefix}}outputText.Length > 0)
                    {{space}}{{SPACE}}{{SPACE}}({{options.VariableTextWriter}} ?? global::System.IO.TextWriter.Null).Write({{options.LocalPrefix}}outputText);
                    {{space}}}

                    """);
                if (status.ReturnKind is MethodReturnKind.Int32)
                    builder.AppendLine($"{space}return 0;");
                break;

            case ({ ReturnKind: MethodReturnKind.TaskInt32 }, { UseAwait: false }):
                builder.AppendLine($$"""
                    {{space}}return global::System.Threading.Tasks.Task.FromResult(0);

                    """);
                break;

            case ({ ReturnKind: MethodReturnKind.Task }, { UseAwait: false }):
                builder.AppendLine($$"""
                    {{space}}return global::System.Threading.Tasks.Task.CompletedTask;

                    """);
                break;

            case ({ ReturnKind: MethodReturnKind.ValueTaskInt32 }, { UseAwait: false }):
                builder.AppendLine($$"""
                    {{space}}return new global::System.Threading.Tasks.ValueTask<int>(0);

                    """);
                break;

            case ({ ReturnKind: MethodReturnKind.Int32 or MethodReturnKind.TaskInt32 or MethodReturnKind.ValueTaskInt32 }, { UseAwait: false }):
                builder.AppendLine($$"""
                    {{space}}return 0;

                    """);
                break;

            case ({ ReturnKind: MethodReturnKind.ValueTask }, { UseAwait: false }):
                builder.AppendLine($$"""
                    {{space}}return default;

                    """);
                break;

            case ({ ReturnKind: MethodReturnKind.TaskInt32 or MethodReturnKind.ValueTaskInt32 }, { UseAwait: true }):
                builder.AppendLine($$"""
                    {{space}}return 0;

                    """);
                break;
        }
        #endregion

        if (wrapInputFinally)
        {
            indent--;
            space = space[..^SPACE.Length];
            builder.AppendLine($"{space}}}");
            builder.AppendLine($"{space}finally {{ if (!{options.LocalPrefix}__bfInputBuffer.IsEmpty && {options.VariablePipeReader} is {{ }} {options.LocalPrefix}__bfPipeReaderValue) {options.LocalPrefix}__bfPipeReaderValue.AdvanceTo({options.LocalPrefix}__bfInputBuffer.Start, {options.LocalPrefix}__bfInputBuffer.Start); }}");
        }

        #region UseListAsMemory generation
        if (options is { UseListAsMemory: true })
        {
            builder.AppendLine($$"""
                {{space}}{{GeneratedCodeAttributeSource}}
                {{space}}static global::System.Memory<byte> {{options.LocalPrefix}}AsMemory(global::System.Collections.Generic.List<byte> {{options.LocalPrefix}}self)
                {{space}}{
                {{space}}{{SPACE}} return new global::System.Memory<byte>(global::System.Runtime.CompilerServices.Unsafe.As<global::Esolang.Brainfuck.__Generated.ListDummyHelper.ListDummy<byte>>({{options.LocalPrefix}}self).Items).Slice(0, {{options.LocalPrefix}}self.Count);
                {{space}}}
                """);
        }
        #endregion

        return builder.ToString();
    }
    static void WriteNest(int indent, IEnumerable<INestableSequence> sequences, StringBuilder builder, ref InternalOptions options, in Status status)
    {
        foreach (var sequence in sequences)
        {
            if (sequence is Sequence simple)
            {
                if (simple is { Value: Begin or End })
                {
                    WriteComment(indent, simple.Index, Comment, simple.Syntax, builder);
                }
                else
                {
                    WriteSequence(indent, simple.Index, simple.Value, simple.Syntax, builder, ref options, status);
                }
            }
            else if (sequence is NestableSequence nested)
            {
                var begin = nested.Begin;
                WriteSequence(indent, begin.Index, begin.Value, begin.Syntax, builder, ref options, status);
                WriteNest(indent + 1, nested.Nest, builder, ref options, status);
                var end = nested.End;
                WriteSequence(indent, end.Index, end.Value, end.Syntax, builder, ref options, status);
            }
        }
    }
    static void WriteSequence(int indent, int id, BrainfuckSequence sequence, ReadOnlyMemory<char> syntax, StringBuilder builder, ref InternalOptions options, in Status status)
    {
        WriteComment(indent, id, sequence, syntax, builder);
        var space = string.Join("", Enumerable.Range(0, indent).Select(v => SPACE));
        var withCancel = options.HasCancellationTokenParameter ? ", " + options.VariableCancellationToken : string.Empty;

        var variableLogger = options.HasLoggerParameter ? options.VariableLogger : null;
        var variableStackIndex = options.VariableStackIndex;
        var variableStack = options.VariableStack;
        Func<BrainfuckSequence, string, string> logCall = variableLogger is not null
            ? (seq, s) =>
                $"{s}global::Esolang.Brainfuck.__Generated.LoggerUtilities.LogInstruction({variableLogger}, {id}, '{seq switch { IncrementPointer => '>', DecrementPointer => '<', IncrementCurrent => '+', DecrementCurrent => '-', Output => '.', Input => ',', Begin => '[', End => ']', _ => '?' }}', {variableStackIndex}, {variableStack}[{variableStackIndex}]);\n"
            : (_1, _2) => string.Empty;

        if (sequence switch
        {
            IncrementPointer => $$"""
                {{space}}{{options.VariableStackIndex}}++;
                {{space}}if ({{options.VariableStack}}.Count <= {{options.VariableStackIndex}}) {{options.VariableStack}}.Add(0);
                {{logCall(IncrementPointer, space)}}
                """,
            DecrementPointer => $$"""
                {{space}}if ({{options.VariableStackIndex}} > 0){{options.VariableStackIndex}}--;
                {{logCall(DecrementPointer, space)}}
                """,
            IncrementCurrent => $$"""
                {{space}}{
                {{space}}{{SPACE}}var {{options.LocalPrefix}}value = {{options.VariableStack}}[{{options.VariableStackIndex}}];
                {{space}}{{SPACE}}{{options.VariableStack}}[{{options.VariableStackIndex}}] = unchecked((byte)({{options.LocalPrefix}}value + 1));
                {{logCall(IncrementCurrent, space + SPACE)}}
                {{space}}}
                """,
            DecrementCurrent => $$"""
                {{space}}{
                {{space}}{{SPACE}}var {{options.LocalPrefix}}value = {{options.VariableStack}}[{{options.VariableStackIndex}}];
                {{space}}{{SPACE}}{{options.VariableStack}}[{{options.VariableStackIndex}}] = unchecked((byte)({{options.LocalPrefix}}value - 1));
                {{logCall(DecrementCurrent, space + SPACE)}}
                {{space}}}
                """,
            Begin => $$"""
                {{logCall(Begin, space)}}
                {{space}}while({{options.VariableStack}}[{{options.VariableStackIndex}}] is not 0) {
                """,
            End => $$"""
                {{logCall(End, space + SPACE)}}
                {{space}}}
                """,
            Input => $$"""
                {{SimpleInput(ref options, status)}}
                {{logCall(Input, space)}}
                """,
            Output => status switch
            {
                { ReturnKind: MethodReturnKind.IEnumerableByte or MethodReturnKind.IAsyncEnumerableByte } => $$"""
                {{space}}yield return {{options.VariableStack}}[{{options.VariableStackIndex}}];
                {{logCall(Output, space)}}
                """,
                _ => $$"""
                {{SimpleOutput(ref options, status)}}
                {{logCall(Output, space)}}
                """,
            },
            _ => null,
        } is { } text1)
            builder.AppendLine(text1.TrimEnd('\r', '\n'));
        string SimpleInput(ref InternalOptions options, in Status status)
        {
            options = options with
            {
                UseListAsMemory = true,
            };
            // Keep the unread remainder of the last PipeReader buffer
            // across commands: AdvanceTo per byte makes the next
            // TryRead/ReadAtLeastAsync throw or wait for data beyond
            // the examined position even though bytes remain.
            if (status is { IsAsyncMethod: true })
            {
                options = options with
                {
                    UseAwait = true,
                };
                return $$"""
                    {{space}}{
                    {{space}}{{SPACE}}if ({{options.LocalPrefix}}__bfInputBuffer.IsEmpty && !{{options.LocalPrefix}}__bfInputExhausted && {{options.VariablePipeReader}} is { } {{options.LocalPrefix}}__bfPipeReaderValue)
                    {{space}}{{SPACE}}{
                    {{space}}{{SPACE}}{{SPACE}}var {{options.LocalPrefix}}result = await {{options.LocalPrefix}}__bfPipeReaderValue.ReadAtLeastAsync(1{{withCancel}});
                    {{space}}{{SPACE}}{{SPACE}}{{options.LocalPrefix}}__bfInputBuffer = {{options.LocalPrefix}}result.Buffer;
                    {{space}}{{SPACE}}{{SPACE}}{{options.LocalPrefix}}__bfInputExhausted = {{options.LocalPrefix}}result.IsCompleted;
                    {{space}}{{SPACE}}{{SPACE}}if ({{options.LocalPrefix}}__bfInputBuffer.IsEmpty)
                    {{space}}{{SPACE}}{{SPACE}}{{SPACE}}{{options.LocalPrefix}}__bfPipeReaderValue.AdvanceTo({{options.LocalPrefix}}result.Buffer.End);
                    {{space}}{{SPACE}}}
                    {{space}}{{SPACE}}if (!{{options.LocalPrefix}}__bfInputBuffer.IsEmpty && {{options.VariablePipeReader}} is { } {{options.LocalPrefix}}__bfPipeReaderAdvance)
                    {{space}}{{SPACE}}{
                    {{space}}{{SPACE}}{{SPACE}}global::System.Buffers.BuffersExtensions.CopyTo({{options.LocalPrefix}}__bfInputBuffer.Slice(0, 1), {{options.LocalPrefix}}AsMemory({{options.VariableStack}}).Slice({{options.VariableStackIndex}}, 1).Span);
                    {{space}}{{SPACE}}{{SPACE}}{{options.LocalPrefix}}__bfInputBuffer = {{options.LocalPrefix}}__bfInputBuffer.Slice(1);
                    {{space}}{{SPACE}}{{SPACE}}if ({{options.LocalPrefix}}__bfInputBuffer.IsEmpty)
                    {{space}}{{SPACE}}{{SPACE}}{{SPACE}}{{options.LocalPrefix}}__bfPipeReaderAdvance.AdvanceTo({{options.LocalPrefix}}__bfInputBuffer.Start);
                    {{space}}{{SPACE}}}
                    {{space}}}
                    """;
            }
            return $$"""
                {{space}}{
                {{space}}{{SPACE}}if ({{options.LocalPrefix}}__bfInputBuffer.IsEmpty && !{{options.LocalPrefix}}__bfInputExhausted && {{options.VariablePipeReader}} is { } {{options.LocalPrefix}}__bfPipeReaderValue && {{options.LocalPrefix}}__bfPipeReaderValue.TryRead(out var {{options.LocalPrefix}}result))
                {{space}}{{SPACE}}{
                {{space}}{{SPACE}}{{SPACE}}{{options.LocalPrefix}}__bfInputBuffer = {{options.LocalPrefix}}result.Buffer;
                {{space}}{{SPACE}}{{SPACE}}{{options.LocalPrefix}}__bfInputExhausted = {{options.LocalPrefix}}result.IsCompleted;
                {{space}}{{SPACE}}{{SPACE}}if ({{options.LocalPrefix}}__bfInputBuffer.IsEmpty)
                {{space}}{{SPACE}}{{SPACE}}{{SPACE}}{{options.LocalPrefix}}__bfPipeReaderValue.AdvanceTo({{options.LocalPrefix}}result.Buffer.End);
                {{space}}{{SPACE}}}
                {{space}}{{SPACE}}if (!{{options.LocalPrefix}}__bfInputBuffer.IsEmpty && {{options.VariablePipeReader}} is { } {{options.LocalPrefix}}__bfPipeReaderAdvance)
                {{space}}{{SPACE}}{
                {{space}}{{SPACE}}{{SPACE}}global::System.Buffers.BuffersExtensions.CopyTo({{options.LocalPrefix}}__bfInputBuffer.Slice(0, 1), {{options.LocalPrefix}}AsMemory({{options.VariableStack}}).Slice({{options.VariableStackIndex}}, 1).Span);
                {{space}}{{SPACE}}{{SPACE}}{{options.LocalPrefix}}__bfInputBuffer = {{options.LocalPrefix}}__bfInputBuffer.Slice(1);
                {{space}}{{SPACE}}{{SPACE}}if ({{options.LocalPrefix}}__bfInputBuffer.IsEmpty)
                {{space}}{{SPACE}}{{SPACE}}{{SPACE}}{{options.LocalPrefix}}__bfPipeReaderAdvance.AdvanceTo({{options.LocalPrefix}}__bfInputBuffer.Start);
                {{space}}{{SPACE}}}
                {{space}}}
                """;
        }
        string SimpleOutput(ref InternalOptions options, in Status status)
        {
            options = options with
            {
                UseListAsMemory = true,
            };
            if (status is { IsAsyncMethod: true })
            {
                options = options with
                {
                    UseAwait = true,
                };
                return $$"""
                    {{space}}{
                    {{space}}{{SPACE}}if ({{options.VariablePipeWriter}} is { } {{options.LocalPrefix}}__bfPipeWriterValue) await {{options.LocalPrefix}}__bfPipeWriterValue.WriteAsync({{options.LocalPrefix}}AsMemory({{options.VariableStack}}).Slice({{options.VariableStackIndex}},1){{withCancel}});
                    {{space}}}
                    """;
            }
            return $$"""
                {{space}}{
                {{space}}{{SPACE}}if ({{options.VariablePipeWriter}} is { } {{options.LocalPrefix}}__bfPipeWriterValue)
                {{space}}{{SPACE}}{
                {{space}}{{SPACE}}{{SPACE}}{{options.LocalPrefix}}AsMemory({{options.VariableStack}}).Slice({{options.VariableStackIndex}}, 1).Span.CopyTo({{options.LocalPrefix}}__bfPipeWriterValue.GetSpan(1));
                {{space}}{{SPACE}}{{SPACE}}{{options.LocalPrefix}}__bfPipeWriterValue.Advance(1);
                {{space}}{{SPACE}}}
                {{space}}}
                """;
        }
    }
    static void WriteComment(int indent, int index, BrainfuckSequence sequence, ReadOnlyMemory<char> syntax, StringBuilder builder)
    {
        var space = string.Join("", Enumerable.Range(0, indent).Select(v => SPACE));
        var comment = syntax.ToString().Replace("\r", "\\r").Replace("\n", "\\n");
        builder.AppendLine($"{space}// {index} {sequence}:{comment}");
    }

    readonly struct Status
    {
        public readonly LanguageVersion CurrentLanguageVersion;
        public readonly bool LanguageVersionTooLow;
        public readonly BrainfuckSequenceEnumerable Sequences = default!;

        [MemberNotNullWhen(false, nameof(Sequences))]
        [MemberNotNullWhen(true, nameof(Error))]
        public readonly bool InvalidValueParameter { get; }

        public readonly MethodReturnKind ReturnKind { get; } = default!;

        [MemberNotNullWhen(false, nameof(ReturnKind))]
        [MemberNotNullWhen(true, nameof(Error))]
        public readonly bool InvalidReturnKind { get; }

        public readonly ParameterOptions? ParameterOptions { get; }

        public readonly (DiagnosticDescriptor Descriptor, string Message) Error { get; } = default!;

        [MemberNotNullWhen(true, nameof(Error))]
        [MemberNotNullWhen(false, nameof(ParameterOptions))]
        public readonly bool InvalidParameterOptions { get; }

        [MemberNotNullWhen(true, nameof(Error))]
        [MemberNotNullWhen(false, nameof(Sequences))]
        [MemberNotNullWhen(false, nameof(ParameterOptions))]
        public readonly bool HasError => InvalidValueParameter || InvalidReturnKind || InvalidParameterOptions || RequiredOutputInterface || RequiredInputInterface;

        public readonly bool RequiredOutputInterface { get; }

        public readonly bool RequiredInputInterface { get; }

        public readonly bool IsOutputRequired => Sequences.RequiredOutput;

        public readonly bool IsInputRequired => Sequences.RequiredInput;

        public readonly bool IsAsyncMethod => ReturnKind
             is MethodReturnKind.Task or MethodReturnKind.ValueTask
             or MethodReturnKind.TaskInt32 or MethodReturnKind.TaskString
             or MethodReturnKind.TaskNullableString or MethodReturnKind.ValueTaskNullableString
             or MethodReturnKind.ValueTaskInt32 or MethodReturnKind.ValueTaskString
             or MethodReturnKind.IAsyncEnumerableByte;

        public readonly IMethodSymbol MethodSymbol { get; }
        public readonly bool HasExplicitAccessibility { get; }
        public readonly bool IsUnsafe { get; }
        public readonly bool IsReadOnly { get; }
        public readonly Compilation Compilation { get; }
        public readonly KnownTypes Types { get; }
        public Status(SourceProductionContext context, GeneratorAttributeSyntaxContext source, ImmutableArray<AdditionalSourceFile> files, LanguageVersion currentLanguageVersion, Compilation compilation, KnownTypes types)
        {
            Compilation = compilation;
            Types = types;
            CurrentLanguageVersion = currentLanguageVersion;
            var methodSymbol = (IMethodSymbol)source.TargetSymbol;
            MethodSymbol = methodSymbol;
            var methodDeclarationSyntax = (MethodDeclarationSyntax)source.TargetNode;
            HasExplicitAccessibility = methodDeclarationSyntax.Modifiers.Any(static modifier => modifier.Kind() is
                SyntaxKind.PublicKeyword or SyntaxKind.ProtectedKeyword
                or SyntaxKind.InternalKeyword or SyntaxKind.PrivateKeyword);
            IsUnsafe = methodDeclarationSyntax.Modifiers.Any(
                static modifier => modifier.IsKind(SyntaxKind.UnsafeKeyword));
            IsReadOnly = methodDeclarationSyntax.Modifiers.Any(
                static modifier => modifier.IsKind(SyntaxKind.ReadOnlyKeyword));
            if (!IsLanguageVersionAtLeastCSharp9(currentLanguageVersion))
            {
                LanguageVersionTooLow = true;
                var diagnostic = DiagnosticDescriptors.LanguageVersionTooLow;
                context.ReportDiagnostic(
                    Diagnostic.Create(
                        diagnostic,
                        methodDeclarationSyntax.Identifier.GetLocation(),
                        methodSymbol.Name,
                        currentLanguageVersion.ToString()));
            }
            if (!TryGetSources(methodSymbol, compilation, files, context, methodDeclarationSyntax.Identifier.GetLocation(), out var sequences, out var sourceError))
            {
                InvalidValueParameter = true;
                var error = sourceError!.Value;
                context.ReportDiagnostic(
                    Diagnostic.Create(
                        error.Descriptor,
                        methodDeclarationSyntax.Identifier.GetLocation(),
                        error.Args));
                Error = (error.Descriptor, string.Format(error.Descriptor.MessageFormat.ToString(), error.Args));
                return;
            }
            Sequences = sequences;
            if (!TryGetReturnKind(methodSymbol.ReturnType,
                types,
                out var returnKind))
            {
                InvalidReturnKind = true;
                var diagnostic = DiagnosticDescriptors.InvalidReturnType;
                var displayString = methodSymbol.ReturnType.ToDisplayString();
                context.ReportDiagnostic(
                    Diagnostic.Create(
                        diagnostic,
                        methodDeclarationSyntax.Identifier.GetLocation(),
                        displayString));
                Error = (diagnostic, string.Format(diagnostic.MessageFormat.ToString(), displayString));
                return;
            }
            ReturnKind = returnKind;
            if (!TryGetParameterOptions(methodSymbol, methodSymbol.ReturnType.ToString(), returnKind, sequences, context, methodDeclarationSyntax, types, out var parameterOptions, out var dest))
            {
                InvalidParameterOptions = true;
                Error = dest.Value;
                return;
            }
            ParameterOptions = parameterOptions;
            // A missing required interface is an error (BF0007/BF0008):
            // emitting the method body anyway would embed an empty
            // variable name for the absent reader/writer and surface as
            // syntax errors (CS1001/CS1525) in generated code instead of
            // pointing at the signature. HasError routes these to the
            // throwing error stub; both diagnostics are reported when
            // both interfaces are missing.
            var missingOutputInterface = sequences.RequiredOutput
                && (returnKind is not (MethodReturnKind.Void or MethodReturnKind.Task or MethodReturnKind.ValueTask
                         or MethodReturnKind.ValueTaskInt32 or MethodReturnKind.TaskInt32 or MethodReturnKind.Int32) ? 1 : 0)
                + (string.IsNullOrEmpty(parameterOptions.VariablePipeWriter) ? 0 : 1)
                + (string.IsNullOrEmpty(parameterOptions.VariableTextWriter) ? 0 : 1) != 1;
            var missingInputInterface = sequences.RequiredInput
                && string.IsNullOrEmpty(parameterOptions.VariablePipeReader)
                && string.IsNullOrEmpty(parameterOptions.VariableInputString)
                && string.IsNullOrEmpty(parameterOptions.VariableTextReader);
            if (missingOutputInterface)
            {
                RequiredOutputInterface = true;
                context.ReportDiagnostic(
                    Diagnostic.Create(
                        DiagnosticDescriptors.RequiredOutputInterface,
                        methodDeclarationSyntax.Identifier.GetLocation())
                );
            }
            if (missingInputInterface)
            {
                RequiredInputInterface = true;
                context.ReportDiagnostic(
                    Diagnostic.Create(
                        DiagnosticDescriptors.RequiredInputInterface,
                        methodDeclarationSyntax.Identifier.GetLocation())
                );
            }
            if (missingOutputInterface || missingInputInterface)
            {
                var descriptor = missingOutputInterface
                    ? DiagnosticDescriptors.RequiredOutputInterface
                    : DiagnosticDescriptors.RequiredInputInterface;
                Error = (descriptor, descriptor.MessageFormat.ToString());
            }
        }

        // Default means the latest supported version; Latest, Preview and
        // LatestMajor all sort above every numbered version. The threshold
        // is C# 9.0: the emitted implementation is an extended partial
        // method (accessibility modifier, non-void returns) and loops use
        // the `is not` pattern, both of which require C# 9.0.
        static bool IsLanguageVersionAtLeastCSharp9(LanguageVersion languageVersion)
            => languageVersion == LanguageVersion.Default || languageVersion >= LanguageVersion.CSharp9;

        static bool TryGetSources(
            IMethodSymbol methodSymbol,
            Compilation compilation,
            ImmutableArray<AdditionalSourceFile> files,
            SourceProductionContext context,
            Location location,
            out BrainfuckSequenceEnumerable sequences,
            out (DiagnosticDescriptor Descriptor, object[] Args)? sourceError
        )
        {
            sequences = default!;
            sourceError = null;
            var attributeData = methodSymbol.GetAttributes().Single(
                x => x.AttributeClass?.ToDisplayString() == NameSpaceName + "." + ClassNameBrainfuckAttribution
            );

            // Source selection: inline argument xor SourcePath, the
            // same shape as the Whitespace generator. An empty inline
            // source stays BF0001 here (the long-standing Brainfuck
            // behavior), unlike Whitespace where "" is a valid empty
            // program; an empty file is a valid empty program.
            string? inlineSource = null;
            var hasInlineSource = attributeData.ConstructorArguments.Length > 0;
            if (hasInlineSource)
                inlineSource = attributeData.ConstructorArguments[0].Value as string;

            string? sourcePath = null;
            var hasSourcePath = false;
            foreach (var namedArgument in attributeData.NamedArguments)
            {
                if (namedArgument.Key == "SourcePath")
                {
                    hasSourcePath = true;
                    sourcePath = namedArgument.Value.Value as string;
                }
            }

            if (hasInlineSource && string.IsNullOrEmpty(inlineSource))
            {
                sourceError = (DiagnosticDescriptors.InvalidValueParameter, new object[] { methodSymbol.Name });
                return false;
            }
            if (hasSourcePath && string.IsNullOrWhiteSpace(sourcePath))
            {
                sourceError = (DiagnosticDescriptors.InvalidValueParameter, new object[] { methodSymbol.Name });
                return false;
            }
            if (hasInlineSource && hasSourcePath)
            {
                sourceError = (DiagnosticDescriptors.ConflictingSpecification,
                    new object[] { methodSymbol.Name, "inline source and SourcePath cannot both be specified" });
                return false;
            }
            if (!hasInlineSource && !hasSourcePath)
            {
                sourceError = (DiagnosticDescriptors.InvalidValueParameter, new object[] { methodSymbol.Name });
                return false;
            }

            string sourceText;
            if (hasSourcePath)
            {
                var resolved = ResolveSourceFile(context, files, sourcePath!, location);
                if (resolved is null)
                {
                    sourceError = (DiagnosticDescriptors.SourceFileNotFound, new object[] { sourcePath! });
                    return false;
                }
                sourceText = resolved;
            }
            else
            {
                sourceText = inlineSource!;
            }

            if (!TryResolveOptions(methodSymbol, attributeData, compilation, out var options, out var alphabetError, out var isLegacyForm))
            {
                var error = alphabetError!.Value;
                sourceError = (error.Descriptor, new object[] { methodSymbol.Name, error.Detail });
                return false;
            }
            if (isLegacyForm)
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    DiagnosticDescriptors.LegacyTokenFields,
                    location,
                    methodSymbol.Name));
            }
            sequences = new BrainfuckSequenceEnumerable(sourceText.AsMemory(), options, context.CancellationToken);
            ReportUnbalancedBrackets(context, location, methodSymbol.Name, sequences, options);
            return true;
        }

        // Rank candidates by match specificity instead of taking the
        // first match of any kind: an exact path match beats a
        // path-suffix match, which beats a file-name-only match.
        // Several distinct candidates tied at the best rank are
        // ambiguous (BF0016); the first of them still wins so
        // generation continues. Same resolution as the Whitespace
        // and Funge generators.
        static string? ResolveSourceFile(
            SourceProductionContext context,
            ImmutableArray<AdditionalSourceFile> files,
            string sourcePath,
            Location location)
        {
            var normalizedSource = NormalizePath(sourcePath);
            if (normalizedSource.Length == 0)
                return null;
            var bestRank = int.MaxValue;
            var bestCandidates = new List<(string Path, string PhysicalPath, string Text)>();
            foreach (var file in files)
            {
                context.CancellationToken.ThrowIfCancellationRequested();
                if (file.Text is null)
                    continue;
                // The .targets file appends ".bf.txt" to the
                // intermediate copy; when no logical path was
                // recorded (for example a directly added
                // AdditionalFiles entry), rank both the physical
                // path and the suffix-stripped form, so a file
                // literally named "*.bf.txt" stays addressable by
                // its full name as well.
                const string intermediateSuffix = ".bf.txt";
                var normalizedFile = NormalizePath(file.Path);
                var compareForms = !string.IsNullOrWhiteSpace(file.LogicalPath)
                    ? new[] { NormalizePath(file.LogicalPath!) }
                    : normalizedFile.EndsWith(intermediateSuffix, StringComparison.OrdinalIgnoreCase)
                        ? new[]
                        {
                            normalizedFile,
                            normalizedFile.Substring(0, normalizedFile.Length - intermediateSuffix.Length),
                        }
                        : new[] { normalizedFile };
                var compareFile = compareForms[0];
                var rank = int.MaxValue;
                foreach (var form in compareForms)
                {
                    // A stripped ".bf.txt" form can be empty or end
                    // in "/" ("dir/.bf.txt" -> "dir/"); such a form
                    // names no file and must not match.
                    if (form.Length == 0 || form.EndsWith("/", StringComparison.Ordinal))
                        continue;
                    var formRank = string.Equals(form, normalizedSource, StringComparison.OrdinalIgnoreCase) ? 0
                        : form.EndsWith("/" + normalizedSource, StringComparison.OrdinalIgnoreCase) ? 1
                        : string.Equals(System.IO.Path.GetFileName(form),
                               System.IO.Path.GetFileName(normalizedSource), StringComparison.OrdinalIgnoreCase) ? 2
                        : int.MaxValue;
                    if (formRank < rank)
                    {
                        rank = formRank;
                        compareFile = form;
                    }
                }
                if (rank == int.MaxValue || rank > bestRank)
                    continue;
                if (rank < bestRank)
                {
                    bestRank = rank;
                    bestCandidates.Clear();
                }
                // The same file listed twice (same physical path,
                // logical path, and text) is one candidate, not an
                // ambiguity. Distinct physical files that share a
                // logical path stay distinct candidates.
                if (!bestCandidates.Any(candidate =>
                        string.Equals(candidate.Path, compareFile, StringComparison.OrdinalIgnoreCase)
                        && string.Equals(candidate.PhysicalPath, normalizedFile, StringComparison.OrdinalIgnoreCase)
                        && candidate.Text == file.Text))
                    bestCandidates.Add((compareFile, normalizedFile, file.Text));
            }

            if (bestCandidates.Count == 0)
                return null;

            // A file-name-only match (rank 2) means the directory part
            // of the specified path matched no candidate, so warn even
            // for a single candidate: it may be a same-named file from
            // another directory than the one specified.
            if (bestCandidates.Count > 1 || bestRank == 2)
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    DiagnosticDescriptors.AmbiguousSourceFile,
                    location,
                    sourcePath,
                    string.Join(", ", bestCandidates.Select(candidate =>
                        bestCandidates.Count(other => string.Equals(
                            other.Path, candidate.Path, StringComparison.OrdinalIgnoreCase)) > 1
                            ? $"{candidate.Path} [{candidate.PhysicalPath}]"
                            : candidate.Path))));
            }

            return bestCandidates[0].Text;
        }

        // Drop empty and "." segments (the Funge generator's
        // normalization), so "./samples/digits.bf" and
        // "/samples/digits.bf" match the logical path
        // "samples/digits.bf" exactly instead of falling back to a
        // file-name-only match.
        static string NormalizePath(string path)
            => string.Join("/", path.Replace('\\', '/').Trim().Split('/')
                .Where(static segment => segment.Length > 0 && segment != "."));

        // One scope's alphabet specification as written in an
        // attribute: a Syntax value, token fields, both, or neither.
        // Presence is tracked per named argument because an
        // unspecified scope must fall through to the next scope
        // instead of silently winning with a default value, and
        // because the legacy method form (token fields without
        // Syntax) is distinguished from the custom alphabet form
        // (Syntax = Custom with all eight token fields) by presence.
        sealed class AlphabetSpecification
        {
            // Token field names in BrainfuckOptions order.
            public static readonly string[] TokenNames =
            [
                nameof(BrainfuckOptions.IncrementPointer),
                nameof(BrainfuckOptions.DecrementPointer),
                nameof(BrainfuckOptions.IncrementCurrent),
                nameof(BrainfuckOptions.DecrementCurrent),
                nameof(BrainfuckOptions.Output),
                nameof(BrainfuckOptions.Input),
                nameof(BrainfuckOptions.Begin),
                nameof(BrainfuckOptions.End),
            ];

            public bool HasSyntax;
            public int SyntaxValue;
            public readonly bool[] HasToken = new bool[TokenNames.Length];
            public readonly string?[] Tokens = new string?[TokenNames.Length];

            public bool HasAnyToken => HasToken.Any(static has => has);

            public bool SpecifiesAlphabet => HasSyntax || HasAnyToken;

            public static AlphabetSpecification FromAttribute(AttributeData attribute)
            {
                var specification = new AlphabetSpecification();
                foreach (var namedArgument in attribute.NamedArguments)
                {
                    if (namedArgument.Key == "Syntax")
                    {
                        specification.HasSyntax = true;
                        specification.SyntaxValue = namedArgument.Value.Value is int value ? value : -1;
                        continue;
                    }
                    var index = Array.IndexOf(TokenNames, namedArgument.Key);
                    if (index >= 0)
                    {
                        specification.HasToken[index] = true;
                        specification.Tokens[index] = namedArgument.Value.Value as string;
                    }
                }
                return specification;
            }
        }

        // The nearest scope that carries any alphabet specification
        // wins as a whole; scopes are never composed. A
        // BrainfuckDefaults attribute that specifies nothing still
        // counts as the nearest scope and is reported as invalid
        // instead of falling through silently.
        static bool TryResolveOptions(
            IMethodSymbol methodSymbol,
            AttributeData methodAttribute,
            Compilation compilation,
            out BrainfuckOptions options,
            out (DiagnosticDescriptor Descriptor, string Detail)? error,
            out bool isLegacyForm)
        {
            var methodSpecification = AlphabetSpecification.FromAttribute(methodAttribute);
            if (methodSpecification.SpecifiesAlphabet)
                return TryResolveSpecification(methodSpecification, isMethodScope: true, out options, out error, out isLegacyForm);

            for (var type = methodSymbol.ContainingType; type is not null; type = type.ContainingType)
            {
                var defaults = FindDefaultsAttribute(type.GetAttributes());
                if (defaults is not null)
                    return TryResolveSpecification(
                        AlphabetSpecification.FromAttribute(defaults), isMethodScope: false, out options, out error, out isLegacyForm);
            }

            var assemblyDefaults = FindDefaultsAttribute(compilation.Assembly.GetAttributes());
            if (assemblyDefaults is not null)
                return TryResolveSpecification(
                    AlphabetSpecification.FromAttribute(assemblyDefaults), isMethodScope: false, out options, out error, out isLegacyForm);

            options = new BrainfuckOptions();
            error = null;
            isLegacyForm = false;
            return true;
        }

        static AttributeData? FindDefaultsAttribute(ImmutableArray<AttributeData> attributes)
        {
            foreach (var attribute in attributes)
            {
                if (attribute.AttributeClass?.ToDisplayString() == NameSpaceName + "." + DefaultsAttributeName)
                    return attribute;
            }
            return null;
        }

        static bool TryResolveSpecification(
            AlphabetSpecification specification,
            bool isMethodScope,
            out BrainfuckOptions options,
            out (DiagnosticDescriptor Descriptor, string Detail)? error,
            out bool isLegacyForm)
        {
            options = default;
            error = null;
            isLegacyForm = false;

            if (!specification.HasSyntax)
            {
                if (isMethodScope)
                {
                    // Legacy form: token fields without Syntax.
                    // Omitted fields take the standard token, an
                    // empty (or null) field disables that command,
                    // and duplicates keep the parser's deterministic
                    // resolution. The semantics are unchanged, but
                    // the form is deprecated in favour of the
                    // alphabet forms, so the caller reports BF0017.
                    // The token fields themselves cannot carry
                    // [Obsolete]: Syntax = Custom requires the same
                    // fields, and that regular use must not warn.
                    options = LegacyOptions(specification);
                    isLegacyForm = true;
                    return true;
                }
                error = (DiagnosticDescriptors.InvalidAlphabet, specification.HasAnyToken
                    ? "custom token fields in BrainfuckDefaults require Syntax = BrainfuckSyntax.Custom; token fields without Syntax are only the legacy method form"
                    : "BrainfuckDefaults specifies neither Syntax nor custom token fields");
                return false;
            }

            switch (specification.SyntaxValue)
            {
                case (int)BrainfuckSyntax.Standard:
                case (int)BrainfuckSyntax.Ook:
                    if (specification.HasAnyToken)
                    {
                        error = (DiagnosticDescriptors.ConflictingSpecification,
                            "Syntax and custom token fields cannot be specified together in the same scope unless Syntax is BrainfuckSyntax.Custom");
                        return false;
                    }
                    options = BrainfuckAlphabet
                        .FromSyntax((BrainfuckSyntax)specification.SyntaxValue)
                        .ToOptions();
                    return true;
                case (int)BrainfuckSyntax.Custom:
                    break;
                default:
                    error = (DiagnosticDescriptors.InvalidAlphabet,
                        $"Syntax value {specification.SyntaxValue} is not a defined BrainfuckSyntax value (Standard, Ook, or Custom)");
                    return false;
            }

            // Syntax = Custom: a validated alphabet. All eight token
            // fields are required in this scope, non-empty and
            // pairwise distinct; unlike the legacy form, an empty
            // field is an error here rather than disabling a command.
            var missing = AlphabetSpecification.TokenNames
                .Where((_, index) => !specification.HasToken[index])
                .ToArray();
            if (missing.Length > 0)
            {
                error = (DiagnosticDescriptors.InvalidAlphabet,
                    $"a custom alphabet requires all eight token fields (missing {string.Join(", ", missing)}); scopes are not composed, so the missing tokens are not inherited");
                return false;
            }
            try
            {
                options = BrainfuckAlphabet.Create(
                    specification.Tokens[0]!,
                    specification.Tokens[1]!,
                    specification.Tokens[2]!,
                    specification.Tokens[3]!,
                    specification.Tokens[4]!,
                    specification.Tokens[5]!,
                    specification.Tokens[6]!,
                    specification.Tokens[7]!).ToOptions();
                return true;
            }
            catch (ArgumentException ex)
            {
                error = (DiagnosticDescriptors.InvalidAlphabet, ex.Message);
                return false;
            }
        }

        static BrainfuckOptions LegacyOptions(AlphabetSpecification specification)
        {
            string Token(int index, string defaultValue)
                => specification.HasToken[index] ? specification.Tokens[index]! : defaultValue;
            return new BrainfuckOptions(
                IncrementPointer: Token(0, BrainfuckOptionsDefault.IncrementPointer),
                DecrementPointer: Token(1, BrainfuckOptionsDefault.DecrementPointer),
                IncrementCurrent: Token(2, BrainfuckOptionsDefault.IncrementCurrent),
                DecrementCurrent: Token(3, BrainfuckOptionsDefault.DecrementCurrent),
                Output: Token(4, BrainfuckOptionsDefault.Output),
                Input: Token(5, BrainfuckOptionsDefault.Input),
                Begin: Token(6, BrainfuckOptionsDefault.Begin),
                End: Token(7, BrainfuckOptionsDefault.End));
        }

        // BF0018: an unmatched Begin/End is generated as a no-op
        // (the same fall-through the Processor defines), which is
        // almost always a mistyped loop, so it warns instead of
        // staying silent. It is a warning, not an error, because
        // the fall-through semantics are defined and existing
        // programs may rely on them. The check is suppressed when
        // pairing is impossible by construction: a disabled
        // (empty/null) bracket token makes the other bracket a
        // deliberate no-op (brackets as comments), and a bracket
        // token duplicated by another command token is shadowed
        // or wins deterministically, so no pair can form either.
        // Counting the parsed sequences (rather than the source
        // text) keeps custom alphabets and longest-match
        // tokenization exact.
        static void ReportUnbalancedBrackets(
            SourceProductionContext context,
            Location location,
            string methodName,
            BrainfuckSequenceEnumerable sequences,
            BrainfuckOptions options)
        {
            if (string.IsNullOrEmpty(options.Begin) || string.IsNullOrEmpty(options.End))
                return;
            var tokens = new[]
            {
                options.IncrementPointer,
                options.DecrementPointer,
                options.IncrementCurrent,
                options.DecrementCurrent,
                options.Output,
                options.Input,
                options.Begin,
                options.End,
            };
            if (tokens.Count(token => token == options.Begin) > 1
                || tokens.Count(token => token == options.End) > 1)
                return;
            var depth = 0;
            var unmatchedEnd = 0;
            foreach (var (sequence, _) in sequences)
            {
                if (sequence is BrainfuckSequence.Begin)
                    depth++;
                else if (sequence is BrainfuckSequence.End)
                {
                    if (depth > 0)
                        depth--;
                    else
                        unmatchedEnd++;
                }
            }
            if (depth == 0 && unmatchedEnd == 0)
                return;
            context.ReportDiagnostic(Diagnostic.Create(
                DiagnosticDescriptors.UnbalancedBrackets,
                location,
                methodName,
                depth,
                unmatchedEnd));
        }

        static bool TryGetReturnKind(
            ITypeSymbol returnType,
            KnownTypes types,
            [NotNullWhen(true)] out MethodReturnKind returnKindResult)
        {
            returnKindResult = MethodSignatureBinder.BindReturnKind(returnType, types);
            return returnKindResult is not MethodReturnKind.Invalid;
        }
        static bool NeedsEnumeratorCancellation(MethodReturnKind returnKind, string? cancellationTokenName, IParameterSymbol parameter)
            => returnKind == MethodReturnKind.IAsyncEnumerableByte
                && Utils.MatchesBinderName(parameter.Name, cancellationTokenName)
                && !parameter.GetAttributes().Any(static a => a.AttributeClass is { Name: "EnumeratorCancellationAttribute", ContainingNamespace.Name: "CompilerServices" });

        static bool TryGetParameterOptions(
            IMethodSymbol methodSymbol,
            string returnTypeName,
            MethodReturnKind returnKind,
            BrainfuckSequenceEnumerable sequences,
            SourceProductionContext context,
            MethodDeclarationSyntax methodDeclarationSyntax,
            KnownTypes types,
            [NotNullWhen(true)] out ParameterOptions parameterOptions,
            [NotNullWhen(false)] out (DiagnosticDescriptor Descriptor, string Message)? dest)
        {
            dest = null;
            parameterOptions = default!;

            var binding = NormalizeNullableStringInputBinding(MethodSignatureBinder.Bind(
                methodSymbol,
                types
            ), types);
            if (binding is { IsValid: true, UnhandledParameters.Count: > 0 })
            {
                var parameter = binding.UnhandledParameters[0];
                var descriptor = DiagnosticDescriptors.InvalidParameter;
                var diagnostic = Diagnostic.Create(descriptor, parameter.Locations[0], parameter.Type.ToDisplayString());
                context.ReportDiagnostic(diagnostic);
                dest = (descriptor, string.Format(descriptor.MessageFormat.ToString(), parameter.Type.ToDisplayString()));
                return false;
            }
            if (!binding.IsValid)
            {
                // Default for a future BindingError subtype; every known
                // subtype overrides it below.
                var (descriptor, location, messageArgs) = UnknownBindingError(binding.Error);
                if (binding.Error is UnsupportedReturnType unsupported) (descriptor, location, messageArgs) = UnsupportedReturnTypeError(unsupported);
                else if (binding.Error is InvalidParameterModifier modifier) (descriptor, location, messageArgs) = (DiagnosticDescriptors.NotSupportParameterPattern, modifier.Location, Array.Empty<object>());
                else if (binding.Error is DuplicateInput duplicateInput) (descriptor, location, messageArgs) = (duplicateInput.Parameter.Type.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString() == InputKindName(duplicateInput.ExistingKind) ? DiagnosticDescriptors.DuplicateParameter : DiagnosticDescriptors.NotSupportParameterPattern, duplicateInput.Location, new object[] { duplicateInput.Parameter.Type.ToDisplayString() });
                else if (binding.Error is DuplicateOutput duplicateOutput) (descriptor, location, messageArgs) = (duplicateOutput.Parameter.Type.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString() == OutputKindName(duplicateOutput.ExistingKind) ? DiagnosticDescriptors.DuplicateParameter : DiagnosticDescriptors.NotSupportParameterPattern, duplicateOutput.Location, new object[] { duplicateOutput.Parameter.Type.ToDisplayString() });
                else if (binding.Error is DuplicateCancellationToken duplicateToken) (descriptor, location, messageArgs) = (DiagnosticDescriptors.DuplicateParameter, duplicateToken.Location, new object[] { duplicateToken.Parameter.Type.ToDisplayString() });
                else if (binding.Error is DuplicateLogger duplicateLogger) (descriptor, location, messageArgs) = (DiagnosticDescriptors.DuplicateParameter, duplicateLogger.Location, new object[] { duplicateLogger.Parameter.Type.ToDisplayString() });
                else if (binding.Error is ReturnOutputConflict conflict) (descriptor, location, messageArgs) = (DiagnosticDescriptors.NotSupportParameterAndReturnTypePattern, conflict.Location, new object[] { conflict.Parameter.Type.ToDisplayString(), returnTypeName });

                location ??= methodDeclarationSyntax.Identifier.GetLocation();

                var diagnostic = Diagnostic.Create(descriptor, location, messageArgs);
                context.ReportDiagnostic(diagnostic);
                dest = (descriptor, diagnostic.ToString());
                return false;
            }

            // Preservation of UnusedInputParameter diagnostic
            if (!sequences.RequiredInput && binding.HasExplicitInput)
            {
                var typeName = InputKindName(binding.InputKind) ?? UnknownInputKindName();
                context.ReportDiagnostic(Diagnostic.Create(DiagnosticDescriptors.UnusedInputParameter, methodDeclarationSyntax.GetLocation(), typeName));
            }

            // UnusedOutputParameter diagnostic, the output-side
            // counterpart of BF0009: only a writer parameter counts.
            // Output-related return types without an output command are
            // an intentional signature (null/empty result), so
            // HasExplicitOutput (which includes return kinds) must not
            // be used here.
            if (!sequences.RequiredOutput && binding.OutputKind is MethodOutputKind.TextWriter or MethodOutputKind.PipeWriter)
            {
                var typeName = OutputKindName(binding.OutputKind) ?? UnknownOutputKindName();
                context.ReportDiagnostic(Diagnostic.Create(DiagnosticDescriptors.UnusedOutputParameter, methodDeclarationSyntax.GetLocation(), typeName));
            }

            // Escape at emission too: idempotent for the escaped
            // form the binder will return, and fixes the raw form
            // it returns today for a keyword-named token.
            var variableCancellation = binding.CancellationTokenName is null
                ? string.Empty
                : Utils.EscapeIdentifier(binding.CancellationTokenName);
            var variablePipeWriter = binding.OutputKind == MethodOutputKind.PipeWriter ? binding.OutputExpression : string.Empty;
            var variableTextWriter = binding.OutputKind == MethodOutputKind.TextWriter ? binding.OutputExpression : string.Empty;
            var variablePipeReader = binding.InputKind == MethodInputKind.PipeReader ? binding.InputExpression : string.Empty;
            var variableTextReader = binding.InputKind == MethodInputKind.TextReader ? binding.InputExpression : string.Empty;
            var stringInputExpression = GetStringInputExpression(binding, methodSymbol, types);
            var variableInputString = binding.InputKind == MethodInputKind.String ? stringInputExpression : string.Empty;
            var variableLogger = binding.LoggerExpression ?? string.Empty;

            parameterOptions = new(
                ParameterSymbols: string.Join(", ", methodSymbol.Parameters.Select(p =>
                    // Async iterators must carry EnumeratorCancellation on
                    // the implementation declaration, or the token from
                    // GetAsyncEnumerator is silently unconsumed (CS8425).
                    $"{(NeedsEnumeratorCancellation(returnKind, binding.CancellationTokenName, p) ? "[global::System.Runtime.CompilerServices.EnumeratorCancellation] " : string.Empty)}{TypeDisplay(p.Type)} {Utils.EscapeIdentifier(p.Name)}")),
                VariableCancellation: variableCancellation,
                VariablePipeWriter: variablePipeWriter,
                VariableTextWriter: variableTextWriter,
                VariablePipeReader: variablePipeReader,
                VariableTextReader: variableTextReader,
                VariableInputString: variableInputString,
                VariableLogger: variableLogger,
                IsLoggerFromParameter: binding.IsLoggerFromParameter
            );

            return true;
        }

        // The shared binder rejects a nullable-annotated string
        // parameter, leaving it unhandled (an oblivious string
        // parameter is bound as-is); the Piet
        // generator normalizes that shape language-side, and this is
        // the same normalization until the binder accepts it. A null
        // argument is empty input (see GetStringInputExpression).
        // Duplicates keep the binder's DuplicateInput error, so
        // string + string? and string? + string? report like any
        // other duplicate input.
        static MethodSignatureBinding NormalizeNullableStringInputBinding(
            MethodSignatureBinding binding,
            KnownTypes types)
        {
            if (!binding.IsValid || binding.UnhandledParameters.Count == 0)
            {
                return binding;
            }

            var nullableStringParameters = binding.UnhandledParameters
                .Where(p => IsNullableOrObliviousStringParameter(p, types))
                .ToImmutableArray();

            if (nullableStringParameters.Length == 0)
            {
                return binding;
            }

            if (nullableStringParameters.Length != binding.UnhandledParameters.Count)
            {
                // Mixed with genuinely unsupported parameters: drop
                // the nullable strings from the unhandled list so
                // the BF0003 diagnostic points at the unsupported
                // parameter, not at the valid string? input.
                return new MethodSignatureBinding(
                    binding.ReturnKind,
                    binding.InputKind,
                    binding.OutputKind,
                    binding.InputExpression,
                    binding.OutputExpression,
                    binding.CancellationTokenName,
                    binding.LoggerExpression,
                    binding.IsLoggerFromParameter,
                    binding.UnhandledParameters
                        .Where(p => !IsNullableOrObliviousStringParameter(p, types))
                        .ToImmutableArray(),
                    null);
            }

            if (binding.HasExplicitInput)
            {
                var duplicate = nullableStringParameters[0];
                return new MethodSignatureBinding(
                    binding.ReturnKind,
                    binding.InputKind,
                    binding.OutputKind,
                    binding.InputExpression,
                    binding.OutputExpression,
                    binding.CancellationTokenName,
                    binding.LoggerExpression,
                    binding.IsLoggerFromParameter,
                    [],
                    new DuplicateInput(duplicate, binding.InputKind, duplicate.Locations.FirstOrDefault()));
            }

            if (nullableStringParameters.Length > 1)
            {
                var duplicate = nullableStringParameters[1];
                return new MethodSignatureBinding(
                    binding.ReturnKind,
                    MethodInputKind.String,
                    binding.OutputKind,
                    nullableStringParameters[0].Name,
                    binding.OutputExpression,
                    binding.CancellationTokenName,
                    binding.LoggerExpression,
                    binding.IsLoggerFromParameter,
                    [],
                    new DuplicateInput(duplicate, MethodInputKind.String, duplicate.Locations.FirstOrDefault()));
            }

            var inputParameter = nullableStringParameters[0];
            return new MethodSignatureBinding(
                binding.ReturnKind,
                MethodInputKind.String,
                binding.OutputKind,
                inputParameter.Name,
                binding.OutputExpression,
                binding.CancellationTokenName,
                binding.LoggerExpression,
                binding.IsLoggerFromParameter,
                [],
                null);
        }

        // The generated body uses the string input expression only
        // inside string.IsNullOrEmpty(...) and
        // Encoding.UTF8.GetBytes(...), but the fallback is still
        // parenthesized so the expression stays safe in any position:
        // a null string? argument reads as empty input instead of
        // warning CS8604 in the generated code. Escaping is
        // idempotent for the binder's escaped keyword-name form and
        // fixes the raw form the normalization above produces.
        static string GetStringInputExpression(
            MethodSignatureBinding binding,
            IMethodSymbol methodSymbol,
            KnownTypes types)
        {
            if (binding.InputKind != MethodInputKind.String || string.IsNullOrEmpty(binding.InputExpression))
            {
                return binding.InputExpression ?? string.Empty;
            }

            var escapedInputExpression = Utils.EscapeIdentifier(binding.InputExpression);
            var inputParameter = methodSymbol.Parameters.FirstOrDefault(
                p => Utils.MatchesBinderName(p.Name, binding.InputExpression));
            return inputParameter is not null && IsNullableOrObliviousStringParameter(inputParameter, types)
                ? "(" + escapedInputExpression + " ?? string.Empty)"
                : escapedInputExpression;
        }

        static bool IsNullableOrObliviousStringParameter(IParameterSymbol parameter, KnownTypes types)
            => parameter.RefKind == RefKind.None
                && types.IsString(parameter.Type, null)
                && parameter.NullableAnnotation != NullableAnnotation.NotAnnotated;

        static string? InputKindName(MethodInputKind kind)
        {
            string? name = UnknownKindName();
            if (kind == MethodInputKind.String) name = "string";
            else if (kind == MethodInputKind.TextReader) name = "System.IO.TextReader";
            else if (kind == MethodInputKind.PipeReader) name = "System.IO.Pipelines.PipeReader";
            return name;
        }

        static string? OutputKindName(MethodOutputKind kind)
        {
            string? name = UnknownKindName();
            if (kind == MethodOutputKind.TextWriter) name = "System.IO.TextWriter";
            else if (kind == MethodOutputKind.PipeWriter) name = "System.IO.Pipelines.PipeWriter";
            return name;
        }

        // UnsupportedReturnTypeError, UnknownInputKindName and
        // UnknownOutputKindName are defensive and unreachable through
        // the generator entry point: Status validates the return kind
        // before TryGetParameterOptions runs, and the unused
        // input/output diagnostics only fire when an input/output kind
        // was bound. They are excluded from coverage instead of being
        // deleted.
        [ExcludeFromCodeCoverage]
        static (DiagnosticDescriptor Descriptor, Location? Location, object[] MessageArgs) UnsupportedReturnTypeError(UnsupportedReturnType error)
            => (DiagnosticDescriptors.InvalidReturnType, error.Location, new object[] { error.ReturnType.ToDisplayString() });

        static string? UnknownKindName() => null;

        [ExcludeFromCodeCoverage]
        static string UnknownInputKindName() => string.Empty;

        [ExcludeFromCodeCoverage]
        static string UnknownOutputKindName() => string.Empty;

        static (DiagnosticDescriptor Descriptor, Location? Location, object[] MessageArgs) UnknownBindingError(BindingError error)
            => (DiagnosticDescriptors.NotSupportParameterPattern, error.Location, Array.Empty<object>());

    }

}
readonly record struct InternalOptions(
    string Space,
    string VariableStack,
    string VariableStackIndex,
    string? VariablePipeWriter,
    string? VariableTextWriter,
    string? VariablePipeReader,
    string? VariableTextReader,
    string? VariableCancellationToken,
    string? VariableInputString,
    string? VariableLogger,
    bool UseListAsMemory = false,
    bool UseAwait = false,
    string LocalPrefix = ""
)
{
    [MemberNotNullWhen(true, nameof(VariablePipeWriter))]
    public readonly bool HasPipeWriterParameter => !string.IsNullOrEmpty(VariablePipeWriter);
    [MemberNotNullWhen(true, nameof(VariableTextWriter))]
    public readonly bool HasTextWriterParameter => !string.IsNullOrEmpty(VariableTextWriter);
    [MemberNotNullWhen(true, nameof(VariablePipeReader))]
    public readonly bool HasPipeReaderParameter => !string.IsNullOrEmpty(VariablePipeReader);
    [MemberNotNullWhen(true, nameof(VariableTextReader))]
    public readonly bool HasTextReaderParameter => !string.IsNullOrEmpty(VariableTextReader);
    [MemberNotNullWhen(true, nameof(VariableInputString))]
    public readonly bool HasInputStringParameter => !string.IsNullOrEmpty(VariableInputString);
    [MemberNotNullWhen(true, nameof(VariableCancellationToken))]
    public readonly bool HasCancellationTokenParameter => !string.IsNullOrEmpty(VariableCancellationToken);
    [MemberNotNullWhen(true, nameof(VariableLogger))]
    public readonly bool HasLoggerParameter => !string.IsNullOrEmpty(VariableLogger);

}

readonly record struct ParameterOptions(
    string ParameterSymbols,
    string? VariableCancellation,
    string? VariablePipeWriter,
    string? VariableTextWriter,
    string? VariablePipeReader,
    string? VariableTextReader,
    string? VariableInputString,
    string? VariableLogger,
    bool IsLoggerFromParameter
)
{

    [MemberNotNullWhen(true, nameof(VariablePipeWriter))]
    public readonly bool HasPipeWriterParameter => !string.IsNullOrEmpty(VariablePipeWriter);
    [MemberNotNullWhen(true, nameof(VariableTextWriter))]
    public readonly bool HasTextWriterParameter => !string.IsNullOrEmpty(VariableTextWriter);
    [MemberNotNullWhen(true, nameof(VariablePipeReader))]
    public readonly bool HasPipeReaderParameter => !string.IsNullOrEmpty(VariablePipeReader);
    [MemberNotNullWhen(true, nameof(VariableTextReader))]
    public readonly bool HasTextReaderParameter => !string.IsNullOrEmpty(VariableTextReader);
    [MemberNotNullWhen(true, nameof(VariableInputString))]
    public readonly bool HasInputStringParameter => !string.IsNullOrEmpty(VariableInputString);
    [MemberNotNullWhen(true, nameof(VariableLogger))]
    public readonly bool HasLoggerParameter => !string.IsNullOrEmpty(VariableLogger);

}

enum ParameterType
{
    None = default,
    String,
    ByteArray,
    ReadOnlyMemoryChar,

}

