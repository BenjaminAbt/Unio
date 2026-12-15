// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

namespace Unio.SourceGenerator.UnitTests;

public readonly struct EmptyMarker { }

[GenerateUnio(typeof(int), typeof(string), CaseNames = new[] { "Count", "Message" }, DebuggerDisplay = true)]
public readonly partial struct NamedEntry;

[GenerateUnio]
public partial class InferredEntry : UnioBase<EmptyMarker, string>;

public class AliasTests
{
    [Fact]
    public void ReadableAccessMembers()
    {
        var count = NamedEntry.FromCount(12);
        Assert.True(count.IsCount);
        Assert.Equal(12, count.AsCount);
        Assert.True(count.TryGetCount(out int n));
        Assert.Equal(12, n);
        Assert.True(NamedEntry.FromMessage("ok").IsMessage);
        Assert.True(InferredEntry.FromEmptyMarker().IsEmptyMarker);
        Assert.True(InferredEntry.FromString("ok").TryGetString(out _));
        var settings = new GenerateUnioAttribute { CaseNames = ["Id", "Name"], DebuggerDisplay = true };
        Assert.True(settings.DebuggerDisplay);
        Assert.Equal("Id", settings.CaseNames[0]);
    }

    [Fact]
    public void EmittedMarkerFactoryAndDebuggerDisplay()
    {
        const string input = """
            public struct Key { public int Id; }
            public struct Missing { public static int Total; }
            [Unio.GenerateUnio(typeof(Key), typeof(Missing), DebuggerDisplay = true)]
            public readonly partial struct Lookup;
            """;
        var result = TestCompilation.Run(input, out var output);
        var text = Assert.Single(result.GeneratedTrees).ToString();
        Assert.Contains("DebuggerDisplay", text, StringComparison.Ordinal);
        Assert.Contains("FromMissing(global::Missing value = default)", text, StringComparison.Ordinal);
        Assert.DoesNotContain(output.GetDiagnostics(TestContext.Current.CancellationToken), static d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error);
    }

    [Fact]
    public void WrapperConversionIsReserved()
    {
        const string input = """
            public sealed class Union {}
            [Unio.GenerateUnio(typeof(Union), typeof(int))]
            public readonly partial struct Choice;
            """;
        var result = TestCompilation.Run(input, out var output);
        var text = Assert.Single(result.GeneratedTrees).ToString();
        Assert.Contains("AsUnion()", text, StringComparison.Ordinal);
        Assert.DoesNotContain("FromUnion(", text, StringComparison.Ordinal);
        Assert.Contains("FromInt32(", text, StringComparison.Ordinal);
        Assert.DoesNotContain(output.GetDiagnostics(TestContext.Current.CancellationToken), static d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error);

        var explicitName = TestCompilation.Run("""
            [Unio.GenerateUnio(typeof(int), typeof(string), CaseNames = new[] { "Union", "Other" })]
            public readonly partial struct Choice;
            """, out _);
        Assert.Equal("UNIO009", Assert.Single(explicitName.Diagnostics).Id);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("new[] { \"Only\" }")]
    [InlineData("new[] { \"Value\", \"Value\" }")]
    [InlineData("new[] { \"Bad-Name\", \"Count\" }")]
    [InlineData("new[] { \"Title\", \"Title\" }")]
    [InlineData("new[] { \"Count\", (string)null }")]
    [InlineData("new[] { \"Count\", \"T0\" }")]
    public void InvalidNames(string names)
    {
        var result = TestCompilation.Run($"[Unio.GenerateUnio(CaseNames = {names})] public partial class X : Unio.UnioBase<int, string>;", out _);
        Assert.Equal("UNIO009", Assert.Single(result.Diagnostics).Id);
    }
}
