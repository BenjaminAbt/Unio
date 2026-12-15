// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Unio.Analyzers;

/// <summary>Opt-in guidance for the generic Unio API.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed partial class UnioAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor s_access = new(
        "UNIO101", "Case access may throw", "Case access may throw. Check the slot or use TryGetTn.", "Unio", DiagnosticSeverity.Info, isEnabledByDefault: true);
    private static readonly DiagnosticDescriptor s_boxing = new(
        "UNIO102", "Value may box a value type", "Value may box a value type. Prefer typed access.", "Unio", DiagnosticSeverity.Info, isEnabledByDefault: true);
    private static readonly DiagnosticDescriptor s_nested = new(
        "UNIO103", "Nested union", "Nested union. Consider the corresponding FlatMap operator for fallible operations.", "Unio", DiagnosticSeverity.Info, isEnabledByDefault: true);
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

    private static readonly string[] s_accessors = Enumerable.Range(0, 20).Select(static i => $"AsT{i}").ToArray();

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        [s_access, s_boxing, s_nested, s_duplicate, s_overlap, s_capture, s_json, s_default, s_rule109, s_rule110, s_rule111, s_rule112, s_rule113, s_rule114];

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(InspectType, SyntaxKind.GenericName);
        context.RegisterOperationAction(InspectStatement, OperationKind.ExpressionStatement);
        context.RegisterOperationAction(InspectConversion, OperationKind.Conversion);
        context.RegisterOperationAction(InspectArgument, OperationKind.Invocation);
        context.RegisterOperationAction(InspectSwitch, OperationKind.Switch);
        context.RegisterOperationAction(InspectAccess, OperationKind.PropertyReference);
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

    private static void InspectAccess(OperationAnalysisContext context)
    {
        var access = (IPropertyReferenceOperation)context.Operation;
        var property = access.Property;
        if (!IsUnion(property.ContainingType) || access.Parent is INameOfOperation) return;
        if (property.Name.StartsWith("AsT", StringComparison.Ordinal))
        {
            int active = SlotFlow.KnownSlot(context, access);
            if (active < 0 || !string.Equals(property.Name, s_accessors[active], StringComparison.Ordinal))
                context.ReportDiagnostic(Diagnostic.Create(s_access, access.Syntax.GetLocation()));
        }
        else if (property.Name is "Value" && property.ContainingType.TypeArguments.Any(static t => t.IsValueType))
        {
            int active = SlotFlow.KnownSlot(context, access);
            if (active >= 0 && !property.ContainingType.TypeArguments[active].IsValueType) return;
            var properties = ImmutableDictionary<string, string?>.Empty;
            if (active >= 0 && access.Parent is IConversionOperation { IsImplicit: false } cast &&
                SymbolEqualityComparer.Default.Equals(cast.Type, property.ContainingType.TypeArguments[active]))
                properties = properties.Add("accessor", s_accessors[active]);
            context.ReportDiagnostic(Diagnostic.Create(s_boxing, access.Syntax.GetLocation(), properties));
        }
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
        if (method.Name.StartsWith("MapT", StringComparison.Ordinal) && IsUnion(method.ContainingType) &&
            IsUnion(method.TypeArguments[0]) &&
            node.Parent is EqualsValueClauseSyntax && node.FirstAncestorOrSelf<VariableDeclarationSyntax>()?.Type.IsVar == true)
        {
            var result = (INamedTypeSymbol)method.TypeArguments[0];
            if (result.Arity != method.ContainingType.Arity) return;
            for (int i = 0; i < result.Arity; i++)
            {
                if (!string.Equals(method.Name, $"MapT{i}", StringComparison.Ordinal) && !SymbolEqualityComparer.Default.Equals(
                    result.TypeArguments[i], method.ContainingType.TypeArguments[i])) return;
            }
            context.ReportDiagnostic(Diagnostic.Create(s_nested, node.GetLocation()));
        }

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
            int seen = 0;
            foreach (ITypeSymbol type in cases)
            {
                int token = TokenMask(type);
                if ((seen & token) != 0)
                {
                    context.ReportDiagnostic(Diagnostic.Create(s_json, node.GetLocation()));
                    return;
                }
                seen |= token;
            }
        }
    }

    private static int TokenMask(ITypeSymbol type) => type.SpecialType switch
    {
        SpecialType.System_String or SpecialType.System_Char or SpecialType.System_DateTime => 1,
        SpecialType.System_Boolean => 2,
        >= SpecialType.System_SByte and <= SpecialType.System_Double => 4,
        _ => 8
    };
}
