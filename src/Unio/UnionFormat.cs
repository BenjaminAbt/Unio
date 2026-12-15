// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

namespace Unio;

internal static class UnionFormat
{
    // Materialize the format only when the value can consume it.
    internal static string Fallback<T>(T value, ReadOnlySpan<char> format, IFormatProvider? provider)
        => value is IFormattable formattable
            ? formattable.ToString(format.IsEmpty ? null : new string(format), provider)
            : value?.ToString() ?? string.Empty;
}
