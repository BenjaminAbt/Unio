// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using System.Reflection;
using Xunit;

namespace Unio.Extensions.UnitTests;

public class WidePipelineTests
{
    private static Delegate Step<T>(object target) => new Func<int, T>(_ => (T)target);

    [Fact]
    public void EverySlotAndHandlerCombination()
    {
        Type owner = typeof(WidePipelineExtensions);
        Func<int, int> increment = static value => value + 1;
        Func<int> fallback = static () => -1;
        for (int n = 3; n <= 20; n++)
        {
            Type[] types = Enumerable.Repeat(typeof(int), n).ToArray();
            Type union = typeof(Unio<,>).Assembly.GetType($"Unio.Unio`{n}")!.MakeGenericType(types);
            var index = union.GetProperty("Index")!;
            object Make(int i, int payload) => union.GetMethods(BindingFlags.Static | BindingFlags.Public)
                .Where(static m => string.Equals(m.Name, "op_Implicit", StringComparison.Ordinal)).OrderBy(static m => m.MetadataToken).ElementAt(i).Invoke(null, [payload])!;
            MethodInfo Close(string name, int count) => owner.GetMethods().Single(m =>
                string.Equals(m.Name, name, StringComparison.Ordinal) && m.GetParameters().Length == count &&
                m.GetGenericArguments().Length == (string.Equals(name, "MapAll", StringComparison.Ordinal) ? n * 2 : n + 1))
                .MakeGenericMethod(Enumerable.Repeat(typeof(int), string.Equals(name, "MapAll", StringComparison.Ordinal) ? n * 2 : n + 1).ToArray());
            var match = Close("MatchOr", n + 2);
            var map = Close("MapAll", n + 1);
            for (int slot = 0; slot < n; slot++)
            {
                object source = Make(slot, 42);
                Assert.Equal(slot, index.GetValue(source));
                object?[] handlers = new object?[n];
                Assert.Equal(-1, match.Invoke(null, [source, fallback, .. handlers]));
                handlers[slot] = increment;
                Assert.Equal(43, match.Invoke(null, [source, fallback, .. handlers]));
                Assert.Equal(Make(slot, 43), map.Invoke(null, [source, .. handlers]));
                object target = Make((slot + 1) % n, 99);
                var step = typeof(WidePipelineTests).GetMethod(nameof(Step), BindingFlags.Static | BindingFlags.NonPublic)!
                    .MakeGenericMethod(union).Invoke(null, [target]);
                for (int j = 0; j < n; j++)
                {
                    Assert.Equal(j == slot ? target : source, Close($"FlatMapT{j}", 2).Invoke(null, [source, step]));
                }
            }
        }
    }

    [Fact]
    public void HeterogeneousCasesInferTypes()
    {
        Unio<int, string, bool> source = 3;
        var mapped = source.FlatMapT0(static n => new Unio<long, string, bool>((long)n));
        Assert.Equal(3L, mapped.AsT0);
        Assert.Equal(3, source.MatchOr(static () => -1, whenT0: static n => n));
        Assert.True(source.MapAll(static n => n > 0, static s => s.Length, static b => b.ToString()).AsT0);
    }
}
