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
/// from attributed partial classes and readonly structs.
/// </summary>
[Generator]
public sealed partial class UnioGenerator : IIncrementalGenerator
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
        var declarations = context.SyntaxProvider.ForAttributeWithMetadataName(
            GenerateUnioAttributeFullName,
            static (node, _) => node is ClassDeclarationSyntax or StructDeclarationSyntax,
            static (ctx, ct) => Describe(ctx, ct))
            .Where(static item => item is not null)
            .WithTrackingName("UnioModel");

        context.RegisterSourceOutput(declarations, static (output, item) =>
        {
            if (item!.Error is { } error)
            {
                output.ReportDiagnostic(error);
                return;
            }

            Model model = item.Union!;
            output.AddSource(model.Hint + ".g.cs", SourceText.From(GenerateUnion(model), Encoding.UTF8));
        });
    }

    private sealed record Candidate(Model? Union, Diagnostic? Error);
    private sealed record Case(string Type, string ShortName, bool Convert, bool Dynamic, string? Discriminator);
    // Linked records provide structural equality for up to 20 ordered cases.
    private sealed record CaseNode(Case Value, CaseNode? Next);
    private sealed record Model(string Hint, string? Namespace, string Name, string Accessibility, bool Struct,
        bool Mark, bool Members, bool TypedAccess, bool Constructors, string Forwarders, string Aliases, bool DebuggerDisplay, CaseNode First)
    {
        public IEnumerable<Case> EnumerateCases()
        {
            for (CaseNode? node = First; node is not null; node = node.Next) yield return node.Value;
        }
    }

    private static readonly SymbolDisplayFormat s_global = SymbolDisplayFormat.FullyQualifiedFormat
        .AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    private static Candidate? Describe(GeneratorAttributeSyntaxContext context, CancellationToken cancellationToken)
    {
        TypeDeclarationSyntax declaration = (TypeDeclarationSyntax)context.TargetNode;
        INamedTypeSymbol symbol = (INamedTypeSymbol)context.TargetSymbol;
        Compilation compilation = context.SemanticModel.Compilation;
        AttributeData attribute = symbol.GetAttributes().First(static a =>
            string.Equals(a.AttributeClass?.ToDisplayString(), GenerateUnioAttributeFullName, StringComparison.Ordinal));
        if (attribute.ApplicationSyntaxReference!.GetSyntax(cancellationToken).FirstAncestorOrSelf<TypeDeclarationSyntax>() != declaration)
            return null;

        Candidate Invalid(DiagnosticDescriptor diagnostic, object? detail = null)
            => new(null, Diagnostic.Create(diagnostic, declaration.Identifier.GetLocation(), symbol.Name, detail));

        if (!declaration.Modifiers.Any(SyntaxKind.PartialKeyword)) return Invalid(Diagnostics.MustBePartial);
        bool isStruct = symbol.TypeKind == TypeKind.Struct;
        if (symbol.ContainingType is not null || symbol.Arity != 0 || symbol.IsStatic || symbol.IsAbstract || symbol.IsFileLocal
            || (isStruct && (!symbol.IsReadOnly || symbol.IsRefLikeType)))
            return Invalid(Diagnostics.UnsupportedDeclaration);

        ImmutableArray<ITypeSymbol> args;
        INamedTypeSymbol storage;
        bool typed;
        if (isStruct)
        {
            var supplied = attribute.ConstructorArguments.FirstOrDefault() is { Kind: TypedConstantKind.Array, IsNull: false } types
                ? types.Values : ImmutableArray<TypedConstant>.Empty;
            if (supplied.Length is < 2 or > 20) return Invalid(Diagnostics.InvalidArity, supplied.Length);
            var arguments = ImmutableArray.CreateBuilder<ITypeSymbol>(supplied.Length);
            foreach (TypedConstant argument in supplied)
            {
                if (argument.Value is not ITypeSymbol type || type.SpecialType == SpecialType.System_Void ||
                    type is INamedTypeSymbol { IsUnboundGenericType: true } || type.IsRefLikeType ||
                    SymbolEqualityComparer.Default.Equals(type, symbol))
                    return Invalid(Diagnostics.InvalidCase);
                arguments.Add(type);
            }

            args = arguments.MoveToImmutable();
            storage = compilation.GetTypeByMetadataName($"Unio.Unio`{args.Length}")!.Construct(args.ToArray());
            typed = !storage.GetMembers("HasValue").IsEmpty;
        }
        else
        {
            if (!attribute.ConstructorArguments.IsEmpty) return Invalid(Diagnostics.InvalidCase);
            INamedTypeSymbol? parent = symbol.BaseType;
            if (parent is { Name: "UnioBase", Arity: < 2 or > 20 }) return Invalid(Diagnostics.InvalidArity, parent.Arity);
            if (parent is null || !SymbolEqualityComparer.Default.Equals(parent.OriginalDefinition,
                compilation.GetTypeByMetadataName($"Unio.UnioBase`{parent.Arity}"))) return Invalid(Diagnostics.MissingUnioBase);

            args = parent.TypeArguments;
            storage = (INamedTypeSymbol)parent.GetMembers("_union").OfType<IFieldSymbol>().First().Type;
            typed = !parent.GetMembers("HasValue").IsEmpty;
        }

        ITypeSymbol LabelType(ITypeSymbol type) => type.TypeKind == TypeKind.Dynamic ? compilation.ObjectType : type;
        Dictionary<ITypeSymbol, string> labels = new(SymbolEqualityComparer.Default);
        HashSet<string> names = new(StringComparer.Ordinal);
        foreach (AttributeData attr in symbol.GetAttributes())
        {
            if (!string.Equals(attr.AttributeClass!.ToDisplayString(), "Unio.SystemTextJson.UnioCaseAttribute", StringComparison.Ordinal)) continue;
            if (attr.ConstructorArguments.FirstOrDefault().Value is not ITypeSymbol type || attr.ConstructorArguments.LastOrDefault().Value is not string name ||
                string.IsNullOrWhiteSpace(name) || !names.Add(name) || labels.ContainsKey(type))
                return Invalid(Diagnostics.InvalidDiscriminator);
            labels.Add(type, name);
        }

        if (labels.Count != 0 && (labels.Count != args.Length || !args.All(type => labels.ContainsKey(LabelType(type)))))
            return Invalid(Diagnostics.InvalidDiscriminator);

        HashSet<ITypeSymbol> seen = new(SymbolEqualityComparer.Default);
        CaseNode? cases = null;
        for (int i = args.Length - 1; i >= 0; i--)
        {
            ITypeSymbol type = args[i];
            if (!seen.Add(type)) return Invalid(Diagnostics.DuplicateTypeArguments, type.ToDisplayString());
            labels.TryGetValue(LabelType(type), out string? label);
            cases = new(new Case(type.ToDisplayString(s_global),
                SecurityElement.Escape(type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)),
                CanDeclareConversionFrom(type, symbol), type.TypeKind == TypeKind.Dynamic, label), cases);
        }

        INamedTypeSymbol? union = compilation.GetTypeByMetadataName(UnionAttributeMetadataName);
        bool native = union is not null && (int)((CSharpCompilation)compilation).LanguageVersion >= CSharp15LanguageVersion;
        string? aliases = Aliases(attribute, symbol, storage, args, cancellationToken);
        if (aliases is null) return Invalid(Diagnostics.InvalidAlias);
        bool show = attribute.NamedArguments.Any(static p => p.Key is "DebuggerDisplay" && p.Value.Value is true);
        string hint = symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat
            .WithGlobalNamespaceStyle(SymbolDisplayGlobalNamespaceStyle.Omitted)
            .WithMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.None));
        return new(new Model(hint, symbol.ContainingNamespace.IsGlobalNamespace ? null : symbol.ContainingNamespace.ToDisplayString(),
            "@" + symbol.Name, symbol.DeclaredAccessibility == Accessibility.Public ? "public" : "internal", isStruct,
            native && !HasAttribute(symbol, union!), native && symbol.GetTypeMembers("IUnionMembers").IsEmpty,
            typed, HasPublicSingleValueConstructors(storage), isStruct ? Forward(storage) : "", aliases, show, cases!), null);
    }

    // Mirror public instance operations using the constructed types, including all state and Task overloads.
    private static string Forward(INamedTypeSymbol storage)
    {
        StringBuilder code = new();
        foreach (ISymbol member in storage.GetMembers().Where(static candidate => candidate.DeclaredAccessibility == Accessibility.Public && !candidate.IsStatic))
        {
            if (member is IPropertySymbol property)
            {
                code.AppendLine($"    public {property.Type.ToDisplayString(s_global)} {property.Name} => _union.{property.Name};");
            }
            else if (member is IMethodSymbol { MethodKind: MethodKind.Ordinary } method &&
                method.Name is not ("Equals" or "GetHashCode"))
            {
                string generic = method.Arity == 0 ? "" : $"<{string.Join(", ", method.TypeParameters.Select(static p => p.Name))}>";
                string attributes = method.Name is "TryGetValue" ? "[global::System.Diagnostics.CodeAnalysis.MaybeNullWhen(false), global::System.Diagnostics.CodeAnalysis.NotNullWhen(true)] " : "";
                string parameters = attributes + string.Join(", ", method.Parameters.Select(static p =>
                    $"{(p.RefKind == RefKind.Out ? "out " : "")}{p.Type.ToDisplayString(s_global)} @{p.Name}"));
                string arguments = string.Join(", ", method.Parameters.Select(static p => (p.RefKind == RefKind.Out ? "out @" : "@") + p.Name));
                string modifier = method.IsOverride ? "override " : "";
                code.AppendLine($"    public {modifier}{method.ReturnType.ToDisplayString(s_global)} {method.Name}{generic}({parameters}) => _union.{method.Name}{generic}({arguments});");
            }
        }

        return code.ToString();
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

    private static string GenerateUnion(Model model)
    {
        StringBuilder sb = new();
        string className = model.Name;
        string? ns = model.Namespace;
        Case[] cases = model.EnumerateCases().ToArray();
        int arity = cases.Length;
        string[] typeNamesGlobal = cases.Select(static c => c.Type).ToArray();
        string[] typeNamesShort = cases.Select(static c => c.ShortName).ToArray();
        string[] valueArguments = cases.Select(static c => c.Dynamic ? "(object)value" : "value").ToArray();
        string access = model.Struct ? "_union" : "base";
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
        if (model.DebuggerDisplay) sb.AppendLine(" [global::System.Diagnostics.DebuggerDisplay(\"Case {Index}\")]");
        if (model.Mark)
        {
            sb.AppendLine("[global::System.Runtime.CompilerServices.Union]");
        }

        string declaration = model.Struct ? "readonly partial struct" : "sealed partial class";
        sb.Append($"{model.Accessibility} {declaration} {className} : global::System.IEquatable<{className}>");
        if (model.Struct)
        {
            sb.Append(", global::System.ISpanFormattable, global::System.IUtf8SpanFormattable");
        }
        if (model.Members)
        {
            sb.Append($", {className}.IUnionMembers");
        }

        sb.AppendLine();
        sb.AppendLine("{");
        sb.Append(model.Aliases);

        if (model.Members)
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
            if (model.TypedAccess)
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
            sb.AppendLine($"    object? IUnionMembers.Value => {access}.Value;");
            if (model.TypedAccess)
            {
                sb.AppendLine($"    bool IUnionMembers.HasValue => {access}.HasValue;");
                foreach (string typeName in typeNamesGlobal)
                {
                    sb.AppendLine($"    bool IUnionMembers.TryGetValue([global::System.Diagnostics.CodeAnalysis.MaybeNullWhen(false), global::System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out {typeName} value) => {access}.TryGetValue(out value);");
                }
            }

            sb.AppendLine();
        }

        if (model.Struct)
        {
            sb.AppendLine($"    private readonly {unioType} _union;");
            sb.AppendLine($"    public {unioType} AsUnion() => _union;");
            sb.Append(model.Forwarders);
        }

        // Private constructor (called by implicit operators)
        sb.AppendLine($"    [global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]");
        sb.AppendLine(model.Struct
            ? $"    private {className}({unioType} union) => _union = union;"
            : $"    private {className}({unioType} union) : base(union) {{ }}");
        sb.AppendLine();

        // Public typed constructors - one per type argument
        for (int i = 0; i < arity; i++)
        {
            string tn = typeNamesGlobal[i];
            string tnShort = typeNamesShort[i];
            sb.AppendLine($"    /// <summary>Initializes a new instance of <see cref=\"{className}\"/> holding a value of type <c>{tnShort}</c>.</summary>");
            sb.AppendLine($"    [global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]");
            string unioValue = model.Constructors ? $"new {unioType}({valueArguments[i]})" : $"({unioType})value";
            sb.AppendLine(model.Struct
                ? $"    public {className}({tn} value) => _union = {unioValue};"
                : $"    public {className}({tn} value) : base({unioValue}) {{ }}");
            sb.AppendLine();
        }

        // Implicit conversion operators - one per type argument C# allows a user-defined conversion from.
        // Interfaces and base types use the constructor instead (with C# 15 also the union conversion).
        for (int i = 0; i < arity; i++)
        {
            if (!cases[i].Convert)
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
        sb.AppendLine(model.Struct
            ? $"    public bool Equals({className} other) => _union.Equals(other._union);"
            : $"    public bool Equals({className}? other) => (object?)other is not null && _union.Equals(other._union);");
        sb.AppendLine();

        sb.AppendLine($"    /// <inheritdoc/>");
        sb.AppendLine($"    public override bool Equals(object? obj) => obj is {className} other && Equals(other);");
        sb.AppendLine();

        sb.AppendLine($"    /// <inheritdoc/>");
        sb.AppendLine($"    public override int GetHashCode() => _union.GetHashCode();");
        sb.AppendLine();

        sb.AppendLine($"    /// <summary>Equality operator.</summary>");
        sb.AppendLine(model.Struct
            ? $"    public static bool operator ==({className} left, {className} right) => left.Equals(right);"
            : $"    public static bool operator ==({className}? left, {className}? right) => (object?)left is null ? (object?)right is null : left.Equals(right);");
        sb.AppendLine();

        sb.AppendLine($"    /// <summary>Inequality operator.</summary>");
        string operand = model.Struct ? className : className + "?";
        sb.AppendLine($"    public static bool operator !=({operand} left, {operand} right) => !(left == right);");

        if (cases[0].Discriminator is not null) AppendConverter(sb, model, cases);
        sb.AppendLine("}");

        return sb.ToString();
    }

    private static void AppendConverter(StringBuilder sb, Model model, Case[] cases)
    {
        sb.AppendLine($$"""
                /// <summary>Serializes the union with explicit stable case names.</summary>
                public sealed class Converter : global::Unio.SystemTextJson.UnioJsonConverter<{{model.Name}}>
                {
                    public Converter(global::System.Text.Json.Serialization.JsonSerializerContext context) : base(context) { }

                    protected override {{model.Name}} ReadPayload(string name, ref global::System.Text.Json.Utf8JsonReader payload) => name switch
                    {
            """);
        foreach (Case item in cases)
        {
            string label = SymbolDisplay.FormatLiteral(item.Discriminator!, quote: true);
            string type = item.Dynamic ? "object" : item.Type;
            sb.AppendLine($"            {label} => new {model.Name}(global::System.Text.Json.JsonSerializer.Deserialize(ref payload, Metadata<{type}>())!),");
        }

        sb.AppendLine($$"""
                        _ => throw new global::System.Text.Json.JsonException("Unknown discriminator.")
                    };

                    public override void Write(global::System.Text.Json.Utf8JsonWriter writer, {{model.Name}} value, global::System.Text.Json.JsonSerializerOptions options)
                    {
                        switch (value.Index)
                        {
            """);
        for (int i = 0; i < cases.Length; i++)
        {
            Case item = cases[i];
            string label = SymbolDisplay.FormatLiteral(item.Discriminator!, quote: true);
            string cast = item.Dynamic ? "(object)" : "";
            sb.AppendLine($"                case {i}: WriteCase(writer, {label}, {cast}value.AsT{i}); break;");
        }

        sb.AppendLine("            }");
        sb.AppendLine("        }");
        sb.AppendLine("    }");
    }
}
