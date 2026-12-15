// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Operations;

namespace Unio.Analyzers;

public sealed partial class UnioAnalyzer
{
    private static readonly DiagnosticDescriptor s_rule109 = new("UNIO109", "Use the returned union or explicitly discard it", "Use the returned union or explicitly discard it", "Unio", DiagnosticSeverity.Info, isEnabledByDefault: true);
    private static readonly DiagnosticDescriptor s_rule110 = new("UNIO110", "Await the returned operation or explicitly retain it", "Await the returned operation or explicitly retain it", "Unio", DiagnosticSeverity.Info, isEnabledByDefault: true);
    private static readonly DiagnosticDescriptor s_rule111 = new("UNIO111", "Passing this union as a reference type boxes it", "Passing this union as a reference type boxes it", "Unio", DiagnosticSeverity.Info, isEnabledByDefault: true);
    private static readonly DiagnosticDescriptor s_rule112 = new("UNIO112", "Consider passing this wide union by readonly reference", "Consider passing this wide union by readonly reference", "Unio", DiagnosticSeverity.Info, isEnabledByDefault: true);
    private static readonly DiagnosticDescriptor s_rule113 = new("UNIO113", "Handle all slots or add a default switch case", "Handle all slots or add a default switch case", "Unio", DiagnosticSeverity.Info, isEnabledByDefault: true);
    private static readonly DiagnosticDescriptor s_rule114 = new("UNIO114", "Forward the available cancellation token", "Forward the available cancellation token", "Unio", DiagnosticSeverity.Info, isEnabledByDefault: true);

    private static void InspectStatement(OperationAnalysisContext context)
    {
        var expression = ((IExpressionStatementOperation)context.Operation).Operation;
        if (expression is IInvocationOperation or IAwaitOperation && IsUnion(expression.Type))
            context.ReportDiagnostic(Diagnostic.Create(s_rule109, expression.Syntax.GetLocation()));
        else if (expression is IInvocationOperation call && call.TargetMethod.ContainingAssembly.Name is "Unio" or "Unio.Extensions" &&
            call.TargetMethod.ReturnType.Name is "Task" or "ValueTask")
            context.ReportDiagnostic(Diagnostic.Create(s_rule110, call.Syntax.GetLocation()));
    }

    private static void InspectConversion(OperationAnalysisContext context)
    {
        var conversion = (IConversionOperation)context.Operation;
        if (IsUnion(conversion.Operand.Type) && conversion.GetConversion().IsBoxing)
            context.ReportDiagnostic(Diagnostic.Create(s_rule111, conversion.Syntax.GetLocation()));
    }

    private static void InspectArgument(OperationAnalysisContext context)
    {
        var call = (IInvocationOperation)context.Operation;
        foreach (var parameter in call.TargetMethod.Parameters)
        {
            if (parameter.RefKind == RefKind.None && IsUnion(parameter.Type) && ((INamedTypeSymbol)parameter.Type).Arity >= 8)
            {
                foreach (var item in call.Arguments)
                {
                    if (SymbolEqualityComparer.Default.Equals(item.Parameter, parameter))
                        context.ReportDiagnostic(Diagnostic.Create(s_rule112, item.Syntax.GetLocation()));
                }
            }

            if (parameter.IsOptional && parameter.Type.ToDisplayString() is "System.Threading.CancellationToken" &&
                call.Arguments.Any(a => a.ArgumentKind == ArgumentKind.DefaultValue && SymbolEqualityComparer.Default.Equals(a.Parameter, parameter)) &&
                call.Type is INamedTypeSymbol returned && (IsUnion(returned) || returned.TypeArguments.Any(IsUnion)) &&
                context.ContainingSymbol is IMethodSymbol method && method.Parameters.Any(p => SymbolEqualityComparer.Default.Equals(p.Type, parameter.Type)))
                context.ReportDiagnostic(Diagnostic.Create(s_rule114, call.Syntax.GetLocation()));
        }
    }

    private static void InspectSwitch(OperationAnalysisContext context)
    {
        var statement = (ISwitchOperation)context.Operation;
        if (statement.Value is not IPropertyReferenceOperation property || property.Property.Name is not "Index" ||
            !IsUnion(property.Property.ContainingType)) return;

        int missing = (1 << property.Property.ContainingType.Arity) - 1;
        foreach (var clause in statement.Cases.SelectMany(static section => section.Clauses))
        {
            // Patterns and default clauses need a different exhaustiveness proof.
            if (clause is not ISingleValueCaseClauseOperation { Value.ConstantValue.Value: int index }) return;
            if (index is >= 0 and < 20) missing &= ~(1 << index);
        }
        if (missing != 0) context.ReportDiagnostic(Diagnostic.Create(s_rule113, property.Syntax.GetLocation()));
    }
}
