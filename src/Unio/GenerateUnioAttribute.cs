// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

namespace Unio;

/// <summary>
/// Marks a partial class or readonly partial struct for named union generation.
/// The class must inherit <c>UnioBase&lt;T0, T1, ...&gt;</c> to define the union's type parameters.
/// </summary>
/// <example>
/// <code>
/// [GenerateUnio]
/// public partial class StringOrInt : UnioBase&lt;string, int&gt;;
/// </code>
/// </example>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false, AllowMultiple = false)]
public sealed class GenerateUnioAttribute : Attribute
{
    /// <summary>Uses the case types of the named class's base type.</summary>
    public GenerateUnioAttribute() { }

    /// <summary>Specifies the ordered case types of a readonly partial struct.</summary>
    public GenerateUnioAttribute(params Type[] cases) => Cases = cases;

    /// <summary>Gets the explicitly supplied case types.</summary>
    public Type[] Cases { get; } = [];
    /// <summary>Overrides the inferred C# member suffixes in case order.</summary>
    public string[] CaseNames { get; set; } = [];

    /// <summary>Displays the active index in the debugger.</summary>
    public bool DebuggerDisplay { get; set; }
}
