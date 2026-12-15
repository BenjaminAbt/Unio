// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace Unio.Analyzers;

/// <summary>Tracks the possible active slots of a local or parameter at a particular read.</summary>
internal static class SlotFlow
{
    internal static int KnownSlot(OperationAnalysisContext context, IPropertyReferenceOperation access)
    {
        ISymbol? receiver = Receiver(access.Instance);
        if (receiver is null) return -1;

        ControlFlowGraph graph = context.GetControlFlowGraph();
        // Captured writes, ref aliases and exception handlers may change the receiver
        // without an ordinary edge from the write to the read in this graph.
        foreach (IOperation operation in graph.OriginalOperation.DescendantsAndSelf())
        {
            if (operation is IVariableDeclaratorOperation declaration && declaration.Symbol.RefKind != RefKind.None &&
                References(declaration, receiver)) return -1;
            if (operation is ISimpleAssignmentOperation { IsRef: true } alias &&
                References(alias.Value, receiver)) return -1;
            if (operation is IAnonymousFunctionOperation or ILocalFunctionOperation or ITryOperation &&
                operation.Descendants().Any(n => Writes(n, receiver))) return -1;
        }

        int all = (1 << access.Property.ContainingType.Arity) - 1;
        int[] entry = new int[graph.Blocks.Length];
        Queue<BasicBlock> pending = new();
        Propagate(graph.Blocks[0], all);
        int possible = 0;
        while (pending.Count != 0)
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            BasicBlock block = pending.Dequeue();
            int slots = entry[block.Ordinal];
            foreach (IOperation operation in block.Operations) Inspect(operation);
            if (block.BranchValue is { } branch) Inspect(branch);

            if (block.ConditionKind == ControlFlowConditionKind.None)
            {
                Propagate(block.FallThroughSuccessor?.Destination, slots);
                continue;
            }

            int whenTrue = Mask(block.BranchValue!, receiver, all);
            int whenFalse = whenTrue == all ? all : all ^ whenTrue;
            bool conditionalTrue = block.ConditionKind == ControlFlowConditionKind.WhenTrue;
            Propagate(block.ConditionalSuccessor!.Destination, slots & (conditionalTrue ? whenTrue : whenFalse));
            Propagate(block.FallThroughSuccessor!.Destination, slots & (conditionalTrue ? whenFalse : whenTrue));

            void Inspect(IOperation root)
            {
                foreach (IOperation operation in root.DescendantsAndSelf())
                {
                    if (operation.Syntax == access.Syntax) possible |= slots;
                    if (Writes(operation, receiver)) slots = all;
                }
            }
        }

        for (int i = 0; i < access.Property.ContainingType.Arity; i++)
        {
            if (possible == (1 << i)) return i;
        }
        return -1;

        void Propagate(BasicBlock? target, int slots)
        {
            if (target is null || (entry[target.Ordinal] | slots) == entry[target.Ordinal]) return;
            entry[target.Ordinal] |= slots;
            pending.Enqueue(target);
        }
    }

    private static bool Writes(IOperation operation, ISymbol receiver) => operation switch
    {
        IAssignmentOperation assignment => References(assignment.Target, receiver),
        IArgumentOperation { Parameter.RefKind: RefKind.Ref or RefKind.Out } argument => References(argument.Value, receiver),
        _ => false
    };

    private static bool References(IOperation root, ISymbol receiver)
        => root.DescendantsAndSelf().Any(node => SymbolEqualityComparer.Default.Equals(Receiver(node), receiver));

    private static ISymbol? Receiver(IOperation? operation) => operation switch
    {
        ILocalReferenceOperation local when local.Local.RefKind == RefKind.None => local.Local,
        IParameterReferenceOperation parameter when parameter.Parameter.RefKind == RefKind.None => parameter.Parameter,
        _ => null
    };

    // An unrecognized condition allows all cases on both edges.
    private static int Mask(IOperation test, ISymbol receiver, int all)
    {
        if (test is IPropertyReferenceOperation property &&
            SymbolEqualityComparer.Default.Equals(Receiver(property.Instance), receiver) &&
            property.Property.Name.StartsWith("IsT", StringComparison.Ordinal))
            return 1 << int.Parse(property.Property.Name.Substring(3), CultureInfo.InvariantCulture);

        if (test is IInvocationOperation invocation &&
            SymbolEqualityComparer.Default.Equals(Receiver(invocation.Instance), receiver) &&
            invocation.TargetMethod.Name.StartsWith("TryGetT", StringComparison.Ordinal))
            return 1 << int.Parse(invocation.TargetMethod.Name.Substring(7), CultureInfo.InvariantCulture);

        if (test is IBinaryOperation { OperatorKind: BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals,
                LeftOperand: IPropertyReferenceOperation { Property.Name: "Index" } index, RightOperand.ConstantValue.Value: int slot } comparison &&
            SymbolEqualityComparer.Default.Equals(Receiver(index.Instance), receiver) && slot is >= 0 and < 20)
        {
            int bit = 1 << slot;
            return comparison.OperatorKind == BinaryOperatorKind.Equals ? bit : all ^ bit;
        }

        return all;
    }
}
