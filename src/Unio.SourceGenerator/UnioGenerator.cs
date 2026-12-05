// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using System.Collections.Immutable;
using System.Security;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Unio.SourceGenerator;

/// <summary>
/// Incremental source generator that generates named discriminated union types
/// from partial classes marked with [GenerateUnio] inheriting from <c>UnioBase&lt;...&gt;</c>.
/// </summary>
[Generator]
public sealed class UnioGenerator : IIncrementalGenerator
{
    private const string GenerateUnioAttributeFullName = "Unio.GenerateUnioAttribute";

    /// <summary>Metadata name of the attribute that marks C# 15 union types (available from .NET 11).</summary>
    private const string UnionAttributeMetadataName = "System.Runtime.CompilerServices.UnionAttribute";

    /// <summary>
    /// Numeric value of <c>LanguageVersion.CSharp15</c>. The generator references an older Roslyn
    /// version without that enum member, so the effective language version is compared numerically.
    /// </summary>
    private const int CSharp15LanguageVersion = 1500;

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        // Filter for class declarations with [GenerateUnio] attribute
        IncrementalValuesProvider<ClassDeclarationSyntax> typeDeclarations = context.SyntaxProvider
            .CreateSyntaxProvider(
                predicate: static (node, _) => IsCandidate(node),
                transform: static (ctx, ct) => GetSemanticTarget(ctx, ct))
            .Where(static s => s is not null)!;

        // Combine with compilation
        IncrementalValueProvider<(Compilation, ImmutableArray<ClassDeclarationSyntax>)> compilationAndTypes =
            context.CompilationProvider.Combine(typeDeclarations.Collect());

        // Generate source
        context.RegisterSourceOutput(compilationAndTypes,
            static (spc, source) => Execute(source.Item1, source.Item2, spc));
    }

    /// <summary>Inspect attributed classes so invalid declarations also receive diagnostics.</summary>
    private static bool IsCandidate(SyntaxNode node) =>
        node is ClassDeclarationSyntax cds
        && cds.AttributeLists.Count > 0;

    /// <summary>Semantic filter: returns the class syntax node if it carries the <c>[GenerateUnio]</c> attribute; otherwise <c>null</c>.</summary>
    private static ClassDeclarationSyntax? GetSemanticTarget(GeneratorSyntaxContext context, CancellationToken cancellationToken)
    {
        ClassDeclarationSyntax classSyntax = (ClassDeclarationSyntax)context.Node;
        INamedTypeSymbol symbol = context.SemanticModel.GetDeclaredSymbol(classSyntax, cancellationToken)!;

        foreach (AttributeData attr in symbol.GetAttributes())
        {
            if (string.Equals(attr.AttributeClass!.ToDisplayString(), GenerateUnioAttributeFullName, StringComparison.Ordinal))
            {
                return classSyntax;
            }
        }

        return null;
    }

    /// <summary>Returns <see langword="true"/> if <paramref name="symbol"/> declares the given attribute on any of its partial declarations.</summary>
    private static bool HasAttribute(INamedTypeSymbol symbol, INamedTypeSymbol attribute)
    {
        foreach (AttributeData attr in symbol.GetAttributes())
        {
            if (SymbolEqualityComparer.Default.Equals(attr.AttributeClass, attribute))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Returns <see langword="true"/> if the referenced <c>Unio&lt;...&gt;</c> struct has public single-value constructors
    /// (Unio 3.0 and later). Older versions only offer implicit conversions.
    /// </summary>
    private static bool HasPublicSingleValueConstructors(INamedTypeSymbol unioStruct)
    {
        foreach (IMethodSymbol constructor in unioStruct.InstanceConstructors)
        {
            if (constructor.DeclaredAccessibility == Accessibility.Public && constructor.Parameters.Length == 1)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Returns <see langword="false"/> if C# forbids a user-defined conversion from <paramref name="caseType"/> to
    /// <paramref name="unionClass"/>: interfaces (CS0552), <c>dynamic</c> (CS1964) and the class itself or one of its
    /// base types such as <see cref="object"/> (CS0553, CS0555).
    /// </summary>
    private static bool CanDeclareConversionFrom(ITypeSymbol caseType, INamedTypeSymbol unionClass)
    {
        if (caseType.TypeKind is TypeKind.Interface or TypeKind.Dynamic)
        {
            return false;
        }

        for (INamedTypeSymbol? type = unionClass; type is not null; type = type.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(caseType, type))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Iterates over all candidate classes, resolves their <c>UnioBase&lt;...&gt;</c> base type,
    /// validates arity and emits the generated source for each valid union type.
    /// </summary>
    private static void Execute(Compilation compilation, ImmutableArray<ClassDeclarationSyntax> types, SourceProductionContext context)
    {
        if (types.IsDefaultOrEmpty)
        {
            return;
        }

        // Named unions become C# 15 union types when the runtime provides [Union] (.NET 11+) and the
        // project compiles with C# 15 or later. Older language versions reject union semantics on
        // existing `is null` / type patterns (CS9327), so the attribute is only emitted when usable.
        INamedTypeSymbol? unionAttribute = compilation.GetTypeByMetadataName(UnionAttributeMetadataName);
        bool supportsUnionTypes = unionAttribute is not null
            && (int)((CSharpCompilation)compilation).LanguageVersion >= CSharp15LanguageVersion;

        HashSet<ISymbol> processed = new(SymbolEqualityComparer.Default);
        foreach (ClassDeclarationSyntax classSyntax in types)
        {
            SemanticModel semanticModel = compilation.GetSemanticModel(classSyntax.SyntaxTree);
            INamedTypeSymbol structSymbol = semanticModel.GetDeclaredSymbol(classSyntax, context.CancellationToken)!;
            if (!processed.Add(structSymbol))
            {
                continue;
            }

            if (!classSyntax.Modifiers.Any(SyntaxKind.PartialKeyword))
            {
                context.ReportDiagnostic(Diagnostic.Create(Diagnostics.MustBePartial, classSyntax.Identifier.GetLocation(), structSymbol.Name));
                continue;
            }

            // Nested and generic declarations require a different generated type shape.
            if (structSymbol.ContainingType is not null || structSymbol.Arity != 0
                || structSymbol.IsStatic || structSymbol.IsAbstract || structSymbol.IsFileLocal)
            {
                context.ReportDiagnostic(Diagnostic.Create(Diagnostics.UnsupportedDeclaration, classSyntax.Identifier.GetLocation(), structSymbol.Name));
                continue;
            }

            INamedTypeSymbol? unioBase = structSymbol.BaseType;
            if (unioBase is not null
                && string.Equals(unioBase.Name, "UnioBase", StringComparison.Ordinal)
                && (unioBase.TypeArguments.Length < 2 || unioBase.TypeArguments.Length > 20))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    Diagnostics.InvalidArity,
                    classSyntax.Identifier.GetLocation(),
                    structSymbol.Name,
                    unioBase.TypeArguments.Length));
                continue;
            }

            // Match the actual base symbol, not a name prefix (e.g. UnioBaseImpostor).
            if (unioBase is null || !SymbolEqualityComparer.Default.Equals(
                unioBase.OriginalDefinition, compilation.GetTypeByMetadataName($"Unio.UnioBase`{unioBase.Arity}")))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    Diagnostics.MissingUnioBase,
                    classSyntax.Identifier.GetLocation(),
                    structSymbol.Name));
                continue;
            }

            ImmutableArray<ITypeSymbol> typeArgs = unioBase.TypeArguments;

            // Check for duplicate type arguments
            HashSet<ITypeSymbol> seenTypes = new(SymbolEqualityComparer.Default);
            bool hasDuplicates = false;
            foreach (ITypeSymbol typeArg in typeArgs)
            {
                string typeName = typeArg.ToDisplayString();
                if (!seenTypes.Add(typeArg))
                {
                    hasDuplicates = true;
                    context.ReportDiagnostic(Diagnostic.Create(
                        Diagnostics.DuplicateTypeArguments,
                        classSyntax.Identifier.GetLocation(),
                        structSymbol.Name,
                        typeName));
                }
            }

            if (hasDuplicates)
            {
                continue;
            }

            // Skip the attribute when the user already applied [Union] to avoid a duplicate attribute (CS0579).
            bool markAsUnion = supportsUnionTypes && !HasAttribute(structSymbol, unionAttribute!);

            bool generateUnionMembers = supportsUnionTypes && structSymbol.GetTypeMembers("IUnionMembers").IsEmpty;
            bool hasTypedAccess = !unioBase.GetMembers("HasValue").IsEmpty;
            // Use the struct from the actual base class, even if another assembly also defines Unio.
            IFieldSymbol storage = unioBase.GetMembers("_union").OfType<IFieldSymbol>().First();
            bool hasTypedConstructors = HasPublicSingleValueConstructors((INamedTypeSymbol)storage.Type);
            string source = GenerateUnionClass(structSymbol, typeArgs, markAsUnion, generateUnionMembers, hasTypedAccess, hasTypedConstructors);
            string hintName = structSymbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat
                .WithGlobalNamespaceStyle(SymbolDisplayGlobalNamespaceStyle.Omitted)
                .WithMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.None));
            context.AddSource($"{hintName}.g.cs", SourceText.From(source, Encoding.UTF8));
        }
    }

    /// <summary>
    /// Builds the complete C# source code for a named discriminated union class.
    /// All union operations are inherited from <c>UnioBase&lt;...&gt;</c> (declared by the user);
    /// the generated code only provides the constructor, implicit conversion operators and typed equality members.
    /// </summary>
    /// <param name="structSymbol">The symbol of the partial class to generate code for.</param>
    /// <param name="typeArgs">The resolved type arguments from the <c>UnioBase&lt;...&gt;</c> base type.</param>
    /// <param name="markAsUnion">
    /// <see langword="true"/> to mark the class as a C# 15 union type (<c>[Union]</c>), enabling exhaustive
    /// <c>switch</c> expressions and <c>is</c> patterns over its case types.
    /// </param>
    /// <param name="generateUnionMembers">Whether to define the union cases through an interface.</param>
    /// <param name="hasTypedAccess">Whether the base class exposes the non-boxing access pattern.</param>
    /// <param name="hasTypedConstructors">
    /// Whether the <c>Unio&lt;...&gt;</c> struct has public single-value constructors; otherwise the generated
    /// constructors convert implicitly, which does not work for interface case types.
    /// </param>
    /// <returns>The generated C# source code as a string.</returns>
    private static string GenerateUnionClass(INamedTypeSymbol structSymbol, ImmutableArray<ITypeSymbol> typeArgs,
        bool markAsUnion, bool generateUnionMembers, bool hasTypedAccess, bool hasTypedConstructors)
    {
        StringBuilder sb = new StringBuilder();
        string className = "@" + structSymbol.Name;
        string? ns = structSymbol.ContainingNamespace.IsGlobalNamespace
            ? null
            : structSymbol.ContainingNamespace.ToDisplayString();
        int arity = typeArgs.Length;
        string accessibility = structSymbol.DeclaredAccessibility == Accessibility.Public
            ? "public"
            : "internal";

        // Fully-qualified type names to avoid ambiguity
        string[] typeNamesGlobal = new string[arity];
        string[] typeNamesShort = new string[arity];
        string[] valueArguments = new string[arity];
        for (int i = 0; i < arity; i++)
        {
            typeNamesGlobal[i] = typeArgs[i].ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat
                .AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier));
            typeNamesShort[i] = SecurityElement.Escape(typeArgs[i].ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat));

            // A dynamic argument would bind the constructor call at runtime; object is the same case type statically.
            valueArguments[i] = typeArgs[i].TypeKind == TypeKind.Dynamic ? "(object)value" : "value";
        }

        string genericArgs = string.Join(", ", typeNamesGlobal);
        string unioType = $"global::Unio.Unio<{genericArgs}>";

        sb.AppendLine("// <auto-generated/>");
        sb.AppendLine("#nullable enable");
        sb.AppendLine();

        if (ns is not null)
        {
            sb.AppendLine($"namespace {ns};");
            sb.AppendLine();
        }

        // Class declaration - adds IEquatable<T>; UnioBase<...> is already declared in the user's partial.
        if (markAsUnion)
        {
            sb.AppendLine("[global::System.Runtime.CompilerServices.Union]");
        }

        sb.Append($"{accessibility} sealed partial class {className} : global::System.IEquatable<{className}>");
        if (generateUnionMembers)
        {
            sb.Append($", {className}.IUnionMembers");
        }

        sb.AppendLine();
        sb.AppendLine("{");

        if (generateUnionMembers)
        {
            // The provider defines the case types independently of constructors in user partials.
            sb.AppendLine("    /// <summary>Defines the C# union cases and their access members.</summary>");
            sb.AppendLine("    public interface IUnionMembers");
            sb.AppendLine("    {");
            for (int i = 0; i < arity; i++)
            {
                sb.AppendLine("        /// <summary>Creates a union holding the supplied case value.</summary>");
                sb.AppendLine($"        public static {className} Create({typeNamesGlobal[i]} value) => new({valueArguments[i]});");
                sb.AppendLine();
            }

            sb.AppendLine("        /// <summary>Gets the stored value.</summary>");
            sb.AppendLine("        object? Value { get; }");
            if (hasTypedAccess)
            {
                sb.AppendLine();
                sb.AppendLine("        /// <summary>Gets whether the union stores a non-null value.</summary>");
                sb.AppendLine("        bool HasValue { get; }");
                foreach (string typeName in typeNamesGlobal)
                {
                    sb.AppendLine();
                    sb.AppendLine("        /// <summary>Attempts to get the stored value as this case type.</summary>");
                    sb.AppendLine($"        bool TryGetValue([global::System.Diagnostics.CodeAnalysis.MaybeNullWhen(false), global::System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out {typeName} value);");
                }
            }

            sb.AppendLine("    }");
            sb.AppendLine();
            sb.AppendLine("    object? IUnionMembers.Value => base.Value;");
            if (hasTypedAccess)
            {
                sb.AppendLine("    bool IUnionMembers.HasValue => base.HasValue;");
                foreach (string typeName in typeNamesGlobal)
                {
                    sb.AppendLine($"    bool IUnionMembers.TryGetValue([global::System.Diagnostics.CodeAnalysis.MaybeNullWhen(false), global::System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out {typeName} value) => base.TryGetValue(out value);");
                }
            }

            sb.AppendLine();
        }

        // Private constructor (called by implicit operators)
        sb.AppendLine($"    [global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]");
        sb.AppendLine($"    private {className}({unioType} union) : base(union) {{ }}");
        sb.AppendLine();

        // Public typed constructors - one per type argument
        for (int i = 0; i < arity; i++)
        {
            string tn = typeNamesGlobal[i];
            string tnShort = typeNamesShort[i];
            sb.AppendLine($"    /// <summary>Initializes a new instance of <see cref=\"{className}\"/> holding a value of type <c>{tnShort}</c>.</summary>");
            sb.AppendLine($"    [global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]");
            string unioValue = hasTypedConstructors ? $"new {unioType}({valueArguments[i]})" : $"({unioType})value";
            sb.AppendLine($"    public {className}({tn} value) : base({unioValue}) {{ }}");
            sb.AppendLine();
        }

        // Implicit conversion operators - one per type argument C# allows a user-defined conversion from.
        // Interfaces and base types use the constructor instead (with C# 15 also the union conversion).
        for (int i = 0; i < arity; i++)
        {
            if (!CanDeclareConversionFrom(typeArgs[i], structSymbol))
            {
                continue;
            }

            string tn = typeNamesGlobal[i];
            string tnShort = typeNamesShort[i];
            sb.AppendLine($"    /// <summary>Implicitly converts a value of type <c>{tnShort}</c> to <see cref=\"{className}\"/>.</summary>");
            sb.AppendLine($"    [global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]");
            sb.AppendLine($"    public static implicit operator {className}({tn} value) => new(({unioType})value);");
            sb.AppendLine();
        }

        // Typed equality - IEquatable<ClassName>
        // Null checks cast to object: on a C# 15 union type `x is null` tests the stored value, not the reference.
        sb.AppendLine($"    /// <inheritdoc/>");
        sb.AppendLine($"    [global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]");
        sb.AppendLine($"    public bool Equals({className}? other) => (object?)other is not null && _union.Equals(other._union);");
        sb.AppendLine();

        sb.AppendLine($"    /// <inheritdoc/>");
        sb.AppendLine($"    public override bool Equals(object? obj) => obj is {className} other && Equals(other);");
        sb.AppendLine();

        sb.AppendLine($"    /// <inheritdoc/>");
        sb.AppendLine($"    public override int GetHashCode() => _union.GetHashCode();");
        sb.AppendLine();

        sb.AppendLine($"    /// <summary>Equality operator.</summary>");
        sb.AppendLine($"    public static bool operator ==({className}? left, {className}? right) => (object?)left is null ? (object?)right is null : left.Equals(right);");
        sb.AppendLine();

        sb.AppendLine($"    /// <summary>Inequality operator.</summary>");
        sb.AppendLine($"    public static bool operator !=({className}? left, {className}? right) => !(left == right);");

        sb.AppendLine("}");

        return sb.ToString();
    }
}
