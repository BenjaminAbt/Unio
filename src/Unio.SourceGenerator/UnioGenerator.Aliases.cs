// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using System.Collections.Immutable;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Unio.SourceGenerator;

public sealed partial class UnioGenerator
{
    private sealed record AliasMembers(string From, string As, string Is, string TryGet);

    // Resolve conflicts in declaration order. Only the selected names enter the incremental model.
    private static string?[]? AliasNames(AttributeData attribute, INamedTypeSymbol symbol,
        INamedTypeSymbol storage, ImmutableArray<ITypeSymbol> args, DriverCache cache, CancellationToken token)
    {
        // Older runtime packages may only expose Value and implicit conversions.
        var aliases = new string?[args.Length];
        if (storage.GetMembers("IsT0").IsEmpty) return aliases;
        TypedConstant names = attribute.NamedArguments.FirstOrDefault(static pair => pair.Key is "CaseNames").Value;
        bool custom = names.Kind == TypedConstantKind.Array;
        if (custom && (names.IsNull || names.Values.Length != args.Length)) return null;

        bool Occupied(string name) => string.Equals(name, symbol.Name, StringComparison.Ordinal) ||
            (symbol.IsValueType && name is "AsUnion") ||
            !symbol.GetMembers(name).IsEmpty || !storage.GetMembers(name).IsEmpty;

        bool Conflicts(string suffix)
        {
            AliasMembers members = cache.Aliases.GetValue(suffix, static s => new("From" + s, "As" + s, "Is" + s, "TryGet" + s));
            return Occupied(members.From) || Occupied(members.As) || Occupied(members.Is) || Occupied(members.TryGet);
        }

        for (int i = 0; i < args.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            ITypeSymbol type = args[i];
            string suffix = custom ? names.Values[i].Value as string ?? "" : type.Name;
            if (string.IsNullOrWhiteSpace(suffix) || !SyntaxFacts.IsValidIdentifier(suffix) ||
                Array.IndexOf(aliases, suffix, 0, i) >= 0 || Conflicts(suffix))
            {
                if (custom) return null;
                continue;
            }

            aliases[i] = suffix;
        }
        return aliases;
    }

    private static bool IsMarker(ITypeSymbol type) =>
        type.TypeKind == TypeKind.Struct && type.SpecialType == SpecialType.None &&
        !type.GetMembers().OfType<IFieldSymbol>().Any(static f => !f.IsStatic);

    private static void AppendAliases(StringBuilder text, string className, Case[] cases)
    {
        for (int i = 0; i < cases.Length; i++)
        {
            if (cases[i].Alias is not { } suffix) continue;
            string payload = cases[i].Type;
            string optional = cases[i].Optional ? " = default" : "";
            text.Append("    /// <summary>Creates the ").Append(suffix).AppendLine(" case.</summary>");
            text.Append("    public static ").Append(className).Append(" From").Append(suffix).Append('(').Append(payload)
                .Append(" value").Append(optional).Append(") => new(").Append(cases[i].Argument).AppendLine(");");
            text.Append("    /// <summary>Checks whether slot ").Append(i).AppendLine(" is active.</summary>");
            text.Append("    public bool Is").Append(suffix).Append(" => IsT").Append(i).AppendLine(";");
            text.Append("    /// <summary>Returns the ").Append(suffix).AppendLine(" payload or throws for another slot.</summary>");
            text.Append("    public ").Append(payload).Append(" As").Append(suffix).Append(" => AsT").Append(i).AppendLine(";");
            text.Append("    /// <summary>Attempts to read the ").Append(suffix).AppendLine(" slot.</summary>");
            text.Append("    public bool TryGet").Append(suffix).Append("(out ").Append(payload).Append(" value) => TryGetT").Append(i)
                .AppendLine("(out value);");
        }
    }
}
