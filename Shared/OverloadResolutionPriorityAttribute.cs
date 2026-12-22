namespace System.Runtime.CompilerServices;

#if !NET9_0_OR_GREATER
using System.Diagnostics.CodeAnalysis;
/// <summary>
/// Polyfill of the .NET 9 attribute the C# 13 compiler reads by
/// full name to prefer one overload over another when a call
/// would otherwise be ambiguous (for example a <c>null</c>
/// argument between <c>string</c> and
/// <c>ReadOnlyMemory&lt;char&gt;</c> forms). Compilers older than
/// C# 13 ignore it, so the ambiguity remains there.
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Constructor | AttributeTargets.Property, AllowMultiple = false, Inherited = false)]
[ExcludeFromCodeCoverage]
sealed class OverloadResolutionPriorityAttribute(int priority) : Attribute
{
    /// <summary>The overload resolution priority.</summary>
    public int Priority { get; } = priority;
}
#endif
