// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Unio.Analyzers;

/// <summary>Opt-in guidance for the generic Unio API.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class UnioAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor s_access = new(
        "UNIO101", "Case access may throw", "Case access may throw. Check the slot or use TryGetTn.", "Unio", DiagnosticSeverity.Info, isEnabledByDefault: true);
    private static readonly DiagnosticDescriptor s_boxing = new(
        "UNIO102", "Value may box a value type", "Value may box a value type. Prefer typed access.", "Unio", DiagnosticSeverity.Info, isEnabledByDefault: true);
    private static readonly DiagnosticDescriptor s_nested = new(
        "UNIO103", "Nested union", "Nested union. Consider FlatMapT0 for fallible operations.", "Unio", DiagnosticSeverity.Info, isEnabledByDefault: true);
    private static readonly DiagnosticDescriptor s_duplicate = new(
        "UNIO104", "Duplicate union case types make construction ambiguous", "Duplicate union case types make construction ambiguous", "Unio", DiagnosticSeverity.Info, isEnabledByDefault: true);
    private static readonly DiagnosticDescriptor s_overlap = new(
        "UNIO105", "Overlapping case types can make type patterns differ from slot matching", "Overlapping case types can make type patterns differ from slot matching", "Unio", DiagnosticSeverity.Info, isEnabledByDefault: true);
    private static readonly DiagnosticDescriptor s_capture = new(
        "UNIO106", "Pass captured state to static callbacks", "Pass captured state to static callbacks", "Unio", DiagnosticSeverity.Info, isEnabledByDefault: true);
    private static readonly DiagnosticDescriptor s_json = new(
        "UNIO107", "Multiple cases can match the same JSON token", "Multiple cases can match the same JSON token. Supply a discriminator.", "Unio", DiagnosticSeverity.Info, isEnabledByDefault: true);
    private static readonly DiagnosticDescriptor s_default = new(
        "UNIO108", "A default union selects the first case", "A default union selects the first case", "Unio", DiagnosticSeverity.Info, isEnabledByDefault: true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        [s_access, s_boxing, s_nested, s_duplicate, s_overlap, s_capture, s_json, s_default];

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(InspectType, SyntaxKind.GenericName);
        context.RegisterSyntaxNodeAction(InspectAccess, SyntaxKind.SimpleMemberAccessExpression);
        context.RegisterSyntaxNodeAction(InspectCall, SyntaxKind.InvocationExpression);
        context.RegisterSyntaxNodeAction(InspectDefault, SyntaxKind.DefaultExpression, SyntaxKind.DefaultLiteralExpression);
    }

    private static bool IsUnion(ITypeSymbol? symbol)
        => symbol is INamedTypeSymbol { Name: "Unio", ContainingAssembly.Name: "Unio", ContainingNamespace.Name: "Unio" };

    private static void InspectType(SyntaxNodeAnalysisContext context)
    {
        GenericNameSyntax node = (GenericNameSyntax)context.Node;
        if (!string.Equals(node.Identifier.ValueText, "Unio", StringComparison.Ordinal)) return;
        var type = context.SemanticModel.GetSymbolInfo(node, context.CancellationToken).Symbol as INamedTypeSymbol;
        if (!IsUnion(type)) return;
        var cases = type!.TypeArguments;
        if (cases.Any(IsUnion)) context.ReportDiagnostic(Diagnostic.Create(s_nested, node.GetLocation()));
        for (int i = 0; i < cases.Length; i++)
        {
            for (int j = 0; j < i; j++)
            {
                if (SymbolEqualityComparer.Default.Equals(cases[i], cases[j]))
                    context.ReportDiagnostic(Diagnostic.Create(s_duplicate, node.TypeArgumentList.Arguments[i].GetLocation()));
                else if (Overlaps(context.Compilation, cases[i], cases[j]) || Overlaps(context.Compilation, cases[j], cases[i]))
                    context.ReportDiagnostic(Diagnostic.Create(s_overlap, node.TypeArgumentList.Arguments[i].GetLocation()));
            }
        }
    }

    private static bool Overlaps(Compilation compilation, ITypeSymbol source, ITypeSymbol target)
        => compilation.ClassifyConversion(source, target) is { IsImplicit: true, IsReference: true } or { IsBoxing: true };

    private static void InspectAccess(SyntaxNodeAnalysisContext context)
    {
        MemberAccessExpressionSyntax node = (MemberAccessExpressionSyntax)context.Node;
        if (context.SemanticModel.GetSymbolInfo(node, context.CancellationToken).Symbol is not IPropertySymbol property ||
            !IsUnion(property.ContainingType)) return;

        if (string.Equals(property.Name, "Value", StringComparison.Ordinal) && property.ContainingType.TypeArguments.Any(static t => t.IsValueType))
            context.ReportDiagnostic(Diagnostic.Create(s_boxing, node.GetLocation()));
        if (!property.Name.StartsWith("AsT", StringComparison.Ordinal)) return;

        string guard = "Is" + property.Name.Substring(2);
        foreach (SyntaxNode ancestor in node.Ancestors())
        {
            ExpressionSyntax? condition = ancestor switch
            {
                IfStatementSyntax test when test.Statement.Contains(node) => test.Condition,
                ConditionalExpressionSyntax ternary when ternary.WhenTrue.Contains(node) => ternary.Condition,
                BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.LogicalAndExpression) && binary.Right.Contains(node) => binary.Left,
                _ => null
            };
            if (condition is MemberAccessExpressionSyntax check && check.Expression.IsEquivalentTo(node.Expression) &&
                string.Equals(check.Name.Identifier.ValueText, guard, StringComparison.Ordinal)) return;
        }

        context.ReportDiagnostic(Diagnostic.Create(s_access, node.GetLocation()));
    }

    private static void InspectDefault(SyntaxNodeAnalysisContext context)
    {
        if (IsUnion(context.SemanticModel.GetTypeInfo(context.Node, context.CancellationToken).ConvertedType))
            context.ReportDiagnostic(Diagnostic.Create(s_default, context.Node.GetLocation()));
    }

    private static void InspectCall(SyntaxNodeAnalysisContext context)
    {
        InvocationExpressionSyntax node = (InvocationExpressionSyntax)context.Node;
        if (context.SemanticModel.GetSymbolInfo(node, context.CancellationToken).Symbol is not IMethodSymbol method) return;
        if (method.Name is "Match" or "Switch" && IsUnion(method.ContainingType) &&
            node.ArgumentList.Arguments.Count == method.ContainingType.Arity)
        {
            DataFlowAnalysis flow = context.SemanticModel.AnalyzeDataFlow(node)!;
            if (flow.CapturedInside.Length != 1) return;
            ISymbol state = flow.CapturedInside[0];
            if (state.IsImplicitlyDeclared ||
                flow.WrittenInside.Contains(state, SymbolEqualityComparer.Default)) return;
            if (!node.ArgumentList.Arguments.All(static a => a.Expression is SimpleLambdaExpressionSyntax
                { AsyncKeyword.RawKind: 0, Body: ExpressionSyntax })) return;
            context.ReportDiagnostic(Diagnostic.Create(s_capture, node.GetLocation(), ImmutableDictionary<string, string?>.Empty.Add("state", state.Name)));
        }

        if (method.Name is "Deserialize" && method.ContainingType.ToDisplayString() is "System.Text.Json.JsonSerializer" &&
            node.ArgumentList.Arguments.Count == 1 && IsUnion(method.ReturnType))
        {
            var cases = ((INamedTypeSymbol)method.ReturnType).TypeArguments;
            if (cases.GroupBy(TokenKind, StringComparer.Ordinal).Any(static group => group.Count() > 1))
                context.ReportDiagnostic(Diagnostic.Create(s_json, node.GetLocation()));
        }
    }

    private static string TokenKind(ITypeSymbol type) => type.SpecialType switch
    {
        SpecialType.System_String or SpecialType.System_Char or SpecialType.System_DateTime => "string",
        SpecialType.System_Boolean => "bool",
        >= SpecialType.System_SByte and <= SpecialType.System_Double => "number",
        _ => "object"
    };
}
