// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.CompilerServices;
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
    private const string TryGetAttributes = "[global::System.Diagnostics.CodeAnalysis.MaybeNullWhen(false), global::System.Diagnostics.CodeAnalysis.NotNullWhen(true)] ";
    private const string InlineAttribute = "    [global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]";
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
        DriverCache cache = new();
        var declarations = context.SyntaxProvider.ForAttributeWithMetadataName(
            GenerateUnioAttributeFullName,
            static (node, _) => node is ClassDeclarationSyntax or StructDeclarationSyntax,
            (ctx, ct) => Describe(ctx, cache, ct))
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

    // Identity keys preserve nullable annotations and tuple names. Weak keys release old compilations.
    private sealed class DriverCache
    {
        public readonly ConditionalWeakTable<INamedTypeSymbol, string> Forwarders = new();
        public readonly ConditionalWeakTable<ITypeSymbol, TypeNames> Types = new();
        public readonly ConditionalWeakTable<string, AliasMembers> Aliases = new();
    }

    private sealed record TypeNames(string Qualified, string Short);
    private sealed record Candidate(Model? Union, Diagnostic? Error);
    // Linked records provide structural equality for up to 20 ordered cases.
    private sealed record Case(string Type, string ShortName, bool Convert, bool Dynamic, string? Discriminator,
        string? Alias, bool Optional, Case? Next)
    {
        public string Argument => Dynamic ? "(object)value" : "value";
    }

    private sealed record Model(string Hint, string? Namespace, string Name, string Accessibility, bool Struct,
        bool Mark, bool Members, bool TypedAccess, bool Constructors, string Forwarders, bool DebuggerDisplay,
        bool TokenReader, int Arity, Case First);

    private static readonly SymbolDisplayFormat s_global = SymbolDisplayFormat.FullyQualifiedFormat
        .AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    private static readonly SymbolDisplayFormat s_hint = SymbolDisplayFormat.FullyQualifiedFormat
        .WithGlobalNamespaceStyle(SymbolDisplayGlobalNamespaceStyle.Omitted)
        .WithMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.None);

    private static Candidate? Describe(GeneratorAttributeSyntaxContext context,
        DriverCache cache, CancellationToken cancellationToken)
    {
        TypeDeclarationSyntax declaration = (TypeDeclarationSyntax)context.TargetNode;
        INamedTypeSymbol symbol = (INamedTypeSymbol)context.TargetSymbol;
        Compilation compilation = context.SemanticModel.Compilation;
        AttributeData attribute = context.Attributes[0];
        if (symbol.DeclaringSyntaxReferences.Length > 1)
        {
            // Multiple parts may carry the attribute. Only generate from the first one.
            INamedTypeSymbol? attributeType = attribute.AttributeClass;
            attribute = symbol.GetAttributes().First(candidate =>
                SymbolEqualityComparer.Default.Equals(candidate.AttributeClass, attributeType));
        }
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
            storage = compilation.GetTypeByMetadataName($"Unio.Unio`{args.Length}")!;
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
            var field = (IFieldSymbol)parent.OriginalDefinition.GetMembers("_union")[0];
            storage = ((INamedTypeSymbol)field.Type).OriginalDefinition;
            typed = !parent.OriginalDefinition.GetMembers("HasValue").IsEmpty;
        }

        ITypeSymbol LabelType(ITypeSymbol type) => type.TypeKind == TypeKind.Dynamic ? compilation.ObjectType : type;
        Dictionary<ITypeSymbol, string>? labels = null;
        foreach (AttributeData attr in symbol.GetAttributes())
        {
            if (attr.AttributeClass!.Name is not "UnioCaseAttribute" ||
                !string.Equals(attr.AttributeClass.ToDisplayString(), "Unio.SystemTextJson.UnioCaseAttribute", StringComparison.Ordinal)) continue;
            labels ??= new(SymbolEqualityComparer.Default);
            if (attr.ConstructorArguments.FirstOrDefault().Value is not ITypeSymbol type || attr.ConstructorArguments.LastOrDefault().Value is not string name ||
                string.IsNullOrWhiteSpace(name) || labels.ContainsValue(name) || labels.ContainsKey(type))
                return Invalid(Diagnostics.InvalidDiscriminator);
            labels.Add(type, name);
        }

        if (labels is not null)
        {
            if (labels.Count != args.Length) return Invalid(Diagnostics.InvalidDiscriminator);
            foreach (ITypeSymbol type in args)
                if (!labels.ContainsKey(LabelType(type))) return Invalid(Diagnostics.InvalidDiscriminator);
        }

        string?[]? aliases = AliasNames(attribute, symbol, storage, args, cache, cancellationToken);
        Case? cases = null;
        for (int i = args.Length - 1; i >= 0; i--)
        {
            ITypeSymbol type = args[i];
            for (int j = i + 1; j < args.Length; j++)
                if (SymbolEqualityComparer.Default.Equals(type, args[j]))
                    return Invalid(Diagnostics.DuplicateTypeArguments, type.ToDisplayString());
            string? label = labels?[LabelType(type)];
            string? alias = aliases?[i];
            TypeNames names = cache.Types.GetValue(type, static t => new(t.ToDisplayString(s_global),
                SecurityElement.Escape(t.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat))));
            cases = new Case(names.Qualified, names.Short,
                CanDeclareConversionFrom(type, symbol), type.TypeKind == TypeKind.Dynamic, label,
                alias, alias is not null && IsMarker(type), cases);
        }
        if (aliases is null) return Invalid(Diagnostics.InvalidAlias);

        INamedTypeSymbol? union = compilation.GetTypeByMetadataName(UnionAttributeMetadataName);
        bool native = union is not null && (int)((CSharpCompilation)compilation).LanguageVersion >= CSharp15LanguageVersion;
        bool show = attribute.NamedArguments.Any(static p => p.Key is "DebuggerDisplay" && p.Value.Value is true);
        string hint = symbol.ContainingNamespace.IsGlobalNamespace ? symbol.Name : symbol.ToDisplayString(s_hint);
        // Older JSON packages expose only the string-based converter hook.
        bool tokenReader = labels is not null && compilation.GetTypeByMetadataName("Unio.SystemTextJson.UnioJsonConverter`1")
            ?.GetMembers("ReadFromTokens").IsEmpty == false;
        return new(new Model(hint, symbol.ContainingNamespace.IsGlobalNamespace ? null : symbol.ContainingNamespace.ToDisplayString(),
            "@" + symbol.Name, symbol.DeclaredAccessibility == Accessibility.Public ? "public" : "internal", isStruct,
            native && !HasAttribute(symbol, union!), native && symbol.GetTypeMembers("IUnionMembers").IsEmpty,
            typed, HasPublicSingleValueConstructors(storage), isStruct ? cache.Forwarders.GetValue(storage, Forward) : "",
            show, tokenReader, args.Length, cases!), null);
    }

    // Only storage parameters become format items. Method parameters such as TResult stay generic.
    private static string ForwardType(ITypeSymbol type)
    {
        StringBuilder text = new();
        foreach (SymbolDisplayPart part in type.ToDisplayParts(s_global))
        {
            if (part.Symbol is ITypeParameterSymbol { TypeParameterKind: TypeParameterKind.Type } parameter)
                text.Append('{').Append(parameter.Ordinal).Append('}');
            else
                text.Append(part.ToString());
        }
        return text.ToString();
    }

    private static string Forward(INamedTypeSymbol storage)
    {
        StringBuilder code = new();
        foreach (ISymbol member in storage.GetMembers().Where(static candidate => candidate.DeclaredAccessibility == Accessibility.Public && !candidate.IsStatic))
        {
            if (member is IPropertySymbol property)
            {
                code.AppendLine($"    public {ForwardType(property.Type)} {property.Name} => _union.{property.Name};");
            }
            else if (member is IMethodSymbol { MethodKind: MethodKind.Ordinary } method &&
                method.Name is not ("Equals" or "GetHashCode"))
            {
                string generic = method.Arity == 0 ? "" : $"<{string.Join(", ", method.TypeParameters.Select(static p => p.Name))}>";
                string attributes = method.Name is "TryGetValue" ? TryGetAttributes : "";
                string parameters = attributes + string.Join(", ", method.Parameters.Select(static p =>
                    $"{(p.RefKind == RefKind.Out ? "out " : "")}{ForwardType(p.Type)} @{p.Name}"));
                string arguments = string.Join(", ", method.Parameters.Select(static p => (p.RefKind == RefKind.Out ? "out @" : "@") + p.Name));
                string modifier = method.IsOverride ? "override " : "";
                code.AppendLine($"    public {modifier}{ForwardType(method.ReturnType)} {method.Name}{generic}({parameters}) => _union.{method.Name}{generic}({arguments});");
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
        int arity = model.Arity;
        // Reserve space for the wrapper and per-case members to avoid repeated buffer growth.
        StringBuilder sb = new(2048 + 1792 * arity + model.Forwarders.Length);
        string className = model.Name;
        string? ns = model.Namespace;
        Case[] cases = new Case[arity];
        string[] typeNamesGlobal = new string[arity];
        Case? current = model.First;
        for (int i = 0; i < arity; i++)
        {
            cases[i] = current!;
            typeNamesGlobal[i] = cases[i].Type;
            current = cases[i].Next;
        }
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
        AppendAliases(sb, className, cases);

        if (model.Members)
        {
            // The provider defines the case types independently of constructors in user partials.
            sb.AppendLine("    /// <summary>Defines the C# union cases and their access members.</summary>");
            sb.AppendLine("    public interface IUnionMembers");
            sb.AppendLine("    {");
            for (int i = 0; i < arity; i++)
            {
                sb.AppendLine("        /// <summary>Creates a union holding the supplied case value.</summary>");
                sb.Append("        public static ").Append(className).Append(" Create(").Append(typeNamesGlobal[i])
                    .Append(" value) => new(").Append(cases[i].Argument).AppendLine(");");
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
                    sb.Append("        bool TryGetValue(").Append(TryGetAttributes).Append("out ")
                        .Append(typeName).AppendLine(" value);");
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
                    sb.Append("    bool IUnionMembers.TryGetValue(").Append(TryGetAttributes).Append("out ")
                        .Append(typeName).Append(" value) => ").Append(access).AppendLine(".TryGetValue(out value);");
                }
            }

            sb.AppendLine();
        }

        if (model.Struct)
        {
            sb.AppendLine($"    private readonly {unioType} _union;");
            sb.AppendLine($"    public {unioType} AsUnion() => _union;");
            sb.AppendFormat(CultureInfo.InvariantCulture, model.Forwarders, typeNamesGlobal);
        }

        // Private constructor (called by implicit operators)
        sb.AppendLine(InlineAttribute);
        sb.AppendLine(model.Struct
            ? $"    private {className}({unioType} union) => _union = union;"
            : $"    private {className}({unioType} union) : base(union) {{ }}");
        sb.AppendLine();

        // Public typed constructors - one per type argument
        for (int i = 0; i < arity; i++)
        {
            string tn = typeNamesGlobal[i];
            string tnShort = cases[i].ShortName;
            sb.Append("    /// <summary>Initializes a new instance of <see cref=\"").Append(className)
                .Append("\"/> holding a value of type <c>").Append(tnShort).AppendLine("</c>.</summary>");
            sb.AppendLine(InlineAttribute);
            string unioValue = model.Constructors ? $"new {unioType}({cases[i].Argument})" : $"({unioType})value";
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
            string tnShort = cases[i].ShortName;
            sb.Append("    /// <summary>Implicitly converts a value of type <c>").Append(tnShort).Append("</c> to <see cref=\"")
                .Append(className).AppendLine("\"/>.</summary>");
            sb.AppendLine(InlineAttribute);
            sb.Append("    public static implicit operator ").Append(className).Append('(').Append(tn).Append(" value) => new((")
                .Append(unioType).AppendLine(")value);");
            sb.AppendLine();
        }

        // Typed equality - IEquatable<ClassName>
        // Null checks cast to object: on a C# 15 union type `x is null` tests the stored value, not the reference.
        sb.AppendLine("    /// <inheritdoc/>");
        sb.AppendLine(InlineAttribute);
        sb.AppendLine(model.Struct
            ? $"    public bool Equals({className} other) => _union.Equals(other._union);"
            : $"    public bool Equals({className}? other) => (object?)other is not null && _union.Equals(other._union);");
        sb.AppendLine();

        sb.AppendLine("    /// <inheritdoc/>");
        sb.AppendLine($"    public override bool Equals(object? obj) => obj is {className} other && Equals(other);");
        sb.AppendLine();

        sb.AppendLine("    /// <inheritdoc/>");
        sb.AppendLine("    public override int GetHashCode() => _union.GetHashCode();");
        sb.AppendLine();

        sb.AppendLine("    /// <summary>Equality operator.</summary>");
        sb.AppendLine(model.Struct
            ? $"    public static bool operator ==({className} left, {className} right) => left.Equals(right);"
            : $"    public static bool operator ==({className}? left, {className}? right) => (object?)left is null ? (object?)right is null : left.Equals(right);");
        sb.AppendLine();

        sb.AppendLine("    /// <summary>Inequality operator.</summary>");
        string operand = model.Struct ? className : className + "?";
        sb.AppendLine($"    public static bool operator !=({operand} left, {operand} right) => !(left == right);");

        if (cases[0].Discriminator is not null) AppendConverter(sb, model, cases);
        sb.AppendLine("}");

        return sb.ToString();
    }

    private static void AppendConverter(StringBuilder sb, Model model, Case[] cases)
    {
        string reader = model.TokenReader
            ? "ReadFromTokens(ref global::System.Text.Json.Utf8JsonReader name"
            : "ReadPayload(string name";
        sb.AppendLine($$"""
                /// <summary>Serializes the union with explicit stable case names.</summary>
                public sealed class Converter : global::Unio.SystemTextJson.UnioJsonConverter<{{model.Name}}>
                {
                    public Converter(global::System.Text.Json.Serialization.JsonSerializerContext context) : base(context) { }

                    protected override {{model.Name}} {{reader}}, ref global::System.Text.Json.Utf8JsonReader payload)
                    {
            """);
        foreach (Case item in cases)
        {
            string label = SymbolDisplay.FormatLiteral(item.Discriminator!, quote: true);
            string type = item.Dynamic ? "object" : item.Type;
            string matches = model.TokenReader ? $"name.ValueTextEquals({label})" : $"name == {label}";
            sb.AppendLine($"            if ({matches}) return new {model.Name}(global::System.Text.Json.JsonSerializer.Deserialize(ref payload, Metadata<{type}>())!);");
        }

        sb.AppendLine($$"""
                        throw new global::System.Text.Json.JsonException("Unknown discriminator.");
                    }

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
