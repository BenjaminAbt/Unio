// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using System.Runtime.CompilerServices;

namespace Unio;

internal static class UnionErrors
{
    // Keep exception construction out of every inlined AsTn accessor.
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static InvalidOperationException InactiveSlot(int requested, int active)
        => new($"Cannot access T{requested} when the union holds T{active}.");
}
