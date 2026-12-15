// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using System.Collections.Immutable;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Unio.SourceGenerator;

public sealed partial class UnioGenerator
{
    // Store only emitted text in the incremental model. Never retain symbols across compilations.
    private static string? Aliases(AttributeData attribute, INamedTypeSymbol symbol,
        INamedTypeSymbol storage, ImmutableArray<ITypeSymbol> args, CancellationToken token)
    {
        // Older runtime packages may only expose Value and implicit conversions.
        if (storage.GetMembers("IsT0").IsEmpty) return "";
        TypedConstant names = attribute.NamedArguments.FirstOrDefault(static pair => pair.Key is "CaseNames").Value;
        bool custom = names.Kind == TypedConstantKind.Array;
        if (custom && (names.IsNull || names.Values.Length != args.Length)) return null;

        var occupied = new HashSet<string>(symbol.MemberNames.Concat(storage.MemberNames), StringComparer.Ordinal) { symbol.Name };
        // The struct wrapper adds its own conversion before emitting the aliases.
        if (symbol.IsValueType) occupied.Add("AsUnion");
        StringBuilder text = new();
        for (int i = 0; i < args.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            ITypeSymbol type = args[i];
            string suffix = custom ? names.Values[i].Value as string ?? "" : type.Name;
            if (string.IsNullOrWhiteSpace(suffix) || !SyntaxFacts.IsValidIdentifier(suffix) ||
                new[] { "From", "As", "Is", "TryGet" }.Any(prefix => !occupied.Add(prefix + suffix)))
            {
                if (custom) return null;
                continue;
            }

            string payload = type.ToDisplayString(s_global);
            string argument = type.TypeKind == TypeKind.Dynamic ? "(object)value" : "value";
            string optional = type.TypeKind == TypeKind.Struct && type.SpecialType == SpecialType.None && !type.GetMembers().OfType<IFieldSymbol>().Any(static f => !f.IsStatic)
                ? " = default" : "";
            text.AppendLine($"    /// <summary>Creates the {suffix} case.</summary>");
            text.AppendLine($"    public static @{symbol.Name} From{suffix}({payload} value{optional}) => new({argument});");
            text.AppendLine($"    /// <summary>Checks whether slot {i} is active.</summary>");
            text.AppendLine($"    public bool Is{suffix} => IsT{i};");
            text.AppendLine($"    /// <summary>Returns the {suffix} payload or throws for another slot.</summary>");
            text.AppendLine($"    public {payload} As{suffix} => AsT{i};");
            text.AppendLine($"    /// <summary>Attempts to read the {suffix} slot.</summary>");
            text.AppendLine($"    public bool TryGet{suffix}(out {payload} value) => TryGetT{i}(out value);");
        }
        return text.ToString();
    }
}
