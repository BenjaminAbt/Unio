// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Unio.SystemTextJson;
using Unio;
using Unio.Extensions;
using Unio.Types;

namespace Unio.NativeAot;

internal static class Program
{
    private static async Task Main()
    {
        Check(!RuntimeFeature.IsDynamicCodeSupported, "Run the published native executable.");

        Check(Unio<int, int>.FromT1(42).AsT1 == 42, "Repeated slot factory");
        Unio<int, string> number = 42;
        Check(number.Match(static n => n + 1, static s => s.Length) == 43, "Match");
        Check(number.Match(8, static (state, n) => state + n, static (_, s) => s.Length) == 50, "Stateful Match");
        Check(number.TryGetT0(out int value) && value == 42, "TryGet");
        Check(number == (Unio<int, string>)42 && number != (Unio<int, string>)"42", "Equality");
        Check(number.GetHashCode() == ((Unio<int, string>)42).GetHashCode(), "Hashing");
        Check(default(Unio<string, int>).AsT0 is null, "Default reference branch");
        Check(number.MapT0(static n => n * 2).AsT0 == 84, "Map");
        Check(number.ToResult().AsT0.Value == 42, "Value carrier");
        Check(new Success<int>(42) == new Success<int>(42), "Carrier equality");
        Check(new NotFound() == default(NotFound), "Marker equality");
        Check((await number.Match(static n => Task.FromResult(n + 1), static s => Task.FromResult(s.Length)).ConfigureAwait(false)) == 43, "Async Match");
        Check((await number.BindT0Async(static n => Task.FromResult(n * 2)).ConfigureAwait(false)).AsT0 == 84, "Async extension");

        int[] switched = new int[1];
        number.Switch(switched, static (state, n) => state[0] = n, static (state, s) => state[0] = s.Length);
        Check(switched[0] == 42, "Stateful Switch");
        Unio<int, string, bool> three = true;
        Check(!three.TryPickT0(out _, out Unio<string, bool> remainder) && remainder.AsT1, "TryPick");

        NumberOrError named = 42;
        Check(named.AsT0 == 42 && named == (NumberOrError)42, "Source-generated union");
        Check(string.Equals(named.ToString("X", CultureInfo.InvariantCulture), "2A", StringComparison.Ordinal), "Named formatting");
        CheckFormatting();
        Check((await number.TapT0ValueAsync(static _ => ValueTask.CompletedTask).ConfigureAwait(false)).AsT0 == 42, "ValueTask");
        Check(number.FlatMapT0(static i => (Unio<long, string>)(long)i).AsT0 == 42L, "FlatMap");
        var metadata = new NativeNumber.Converter(PayloadContext.Default).CreateTypeInfo();
        string json = JsonSerializer.Serialize(new NativeNumber(42L), metadata);
        Check(JsonSerializer.Deserialize(json, metadata).IsT1, "Named struct JSON slot");
        var generic = new UnioJsonConverter<int, long, int>(PayloadContext.Default, "a", "b", "c").CreateTypeInfo();
        var last = JsonSerializer.Deserialize("""{"type":"c","value":42}""", generic);
        Check(last.IsT2 && last.AsT2 == 42 && JsonSerializer.Deserialize(JsonSerializer.Serialize(last, generic), generic).IsT2,
            "Repeated JSON slot");
#if NET11_0_OR_GREATER
        CheckUnionPatterns(number, named);
#endif
        ArityChecks.Run();

        Console.WriteLine("NativeAOT smoke tests passed: core, generated unions, types and extensions.");
    }

    private static void CheckFormatting()
    {
        Unio<FormatOnlyValue, string> union = new FormatOnlyValue();
        Span<char> chars = stackalloc char[16];
        Span<byte> bytes = stackalloc byte[16];
        Check(union.TryFormat(chars, out int written, "F2", CultureInfo.InvariantCulture) && chars[..written].SequenceEqual("12.50"), "UTF-16 fallback");
        Check(union.TryFormat(bytes, out written, "F2", CultureInfo.InvariantCulture) && string.Equals(Encoding.UTF8.GetString(bytes[..written]), "12.50", StringComparison.Ordinal), "UTF-8 fallback");
        Check(!union.TryFormat(chars[..2], out written, "F2", CultureInfo.InvariantCulture) && written == 0, "Small formatting buffer");
    }

#if NET11_0_OR_GREATER
    /// <summary>C# 15 union pattern matching on generic and source-generated unions (.NET 11+).</summary>
    private static void CheckUnionPatterns(Unio<int, string> number, NumberOrError named)
    {
        Check(number switch { int n => n == 42, string => false }, "Union switch");
        Check(number is int value && value == 42 && number is not string, "Union is pattern");
        Check(named switch { int n => n == 42, string => false }, "Named union switch");
        Unio<string, int> nullValue = (string)null!;
        Check(nullValue is null && new Unio<int, string>("x") is string { Length: 1 }, "Union null and nested patterns");

        // Cross-slot matching decides with Type.IsAssignableFrom at runtime; verify it under Native AOT.
        Unio<object, string> objectSlot = new((object)"text");
        Unio<IComparable, int> boxedSlot = new((IComparable)7);
        Unio<string, int> disjoint = "7";
        Check(objectSlot is string { Length: 4 } && boxedSlot is int seven && seven == 7 && !disjoint.TryGetValue(out int _), "Union cross-slot matching");
    }
#endif

    internal static void Check(bool condition, string operation)
    {
        if (!condition)
        {
            throw new InvalidOperationException(operation);
        }
    }

    private sealed class FormatOnlyValue : IFormattable
    {
        public string ToString(string? format, IFormatProvider? formatProvider)
            => 12.5m.ToString(format, formatProvider);
    }
}

[GenerateUnio]
internal partial class NumberOrError : UnioBase<int, string>;

[GenerateUnio(typeof(int), typeof(long))]
[UnioCase(typeof(int), "int")]
[UnioCase(typeof(long), "long")]
internal readonly partial struct NativeNumber;

[JsonSerializable(typeof(int))]
[JsonSerializable(typeof(long))]
internal partial class PayloadContext : JsonSerializerContext;
