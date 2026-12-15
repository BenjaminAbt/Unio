// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Unio.SystemTextJson;

namespace Unio.SourceGenerator.UnitTests;

[GenerateUnio(typeof(int), typeof(string))]
[UnioCase(typeof(string), "text")]
[UnioCase(typeof(int), "number")]
public readonly partial struct NamedValue;

[GenerateUnio]
[UnioCase(typeof(long), "large")]
[UnioCase(typeof(int), "small")]
public partial class Numeric : UnioBase<int, long>;

[JsonSerializable(typeof(int))]
[JsonSerializable(typeof(long))]
[JsonSerializable(typeof(string))]
internal partial class Payloads : JsonSerializerContext;

public class StructAndJsonTests
{
    [Fact]
    public void NamedStructHasTypedValueSemantics()
    {
        NamedValue stored = 42;
        NamedValue text = "test";
        Assert.Equal(42, stored.AsT0);
        Assert.True(stored == new NamedValue(42));
        Assert.True(stored != text);
        Assert.Equal(4, text.Match(static n => n, static s => s.Length));
        Assert.True(text.TryPickT1(out string picked, out _));
        Assert.Equal("test", picked);
        Assert.Equal("test", text.AsUnion().AsT1);
        Assert.Equal(0, default(NamedValue).AsT0);
#if NET11_0_OR_GREATER
        Assert.True(text is string { Length: 4 });
#endif
        Assert.Empty(new GenerateUnioAttribute().Cases);
        Assert.Equal([typeof(int), typeof(string)], new GenerateUnioAttribute(typeof(int), typeof(string)).Cases);
    }

    [Fact]
    public void GeneratedConvertersRoundTripBySlot()
    {
        var info = new NamedValue.Converter(Payloads.Default).CreateTypeInfo();
        Assert.Equal("""{"type":"number","value":42}""", JsonSerializer.Serialize(new NamedValue(42), info));
        Assert.Equal("a", JsonSerializer.Deserialize("""{"value":"a","type":"text"}""", info).AsT1);
        var numeric = new Numeric.Converter(Payloads.Default).CreateTypeInfo();
        string json = JsonSerializer.Serialize(new Numeric(7L), numeric);
        Assert.Equal("""{"type":"large","value":7}""", json);
        Assert.True(JsonSerializer.Deserialize(json, numeric)!.IsT1);
        UnioCaseAttribute attribute = new(typeof(int), "key");
        Assert.Equal(typeof(int), attribute.Type);
        Assert.Equal("key", attribute.Name);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{\"type\":\"n\"}")]
    [InlineData("{\"type\":null,\"value\":1}")]
    [InlineData("{\"type\":\"n\",\"value\":1,\"value\":2}")]
    [InlineData("{\"type\":\"n\",\"type\":\"s\",\"value\":2}")]
    [InlineData("{\"type\":\"unknown\",\"value\":1}")]
    public void InvalidEnvelopesThrow(string json)
    {
        var info = new UnioJsonConverter<int, string>(Payloads.Default, "n", "s").CreateTypeInfo();
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize(json, info));
    }

    [Fact]
    public void GenericConverterPreservesNullAndRejectsMissingMetadata()
    {
        var info = new UnioJsonConverter<int, string?>(Payloads.Default, "n", "s").CreateTypeInfo();
        foreach (Unio<int, string?> item in new Unio<int, string?>[] { 1, (string?)null })
        {
            Assert.Equal(item, JsonSerializer.Deserialize(JsonSerializer.Serialize(item, info), info));
        }
        Assert.Throws<ArgumentException>(() => new UnioJsonConverter<int, string>(Payloads.Default, "x", "x"));
        var missing = new UnioJsonConverter<Guid, string>(Payloads.Default, "g", "s").CreateTypeInfo();
        Assert.Throws<NotSupportedException>(() => JsonSerializer.Serialize(new Unio<Guid, string>(Guid.Empty), missing));
    }

    [Theory]
    [InlineData("[GenerateUnio(typeof(int), null)] public readonly partial struct X;", "UNIO008")]
    [InlineData("[GenerateUnio(typeof(int), typeof(void))] public readonly partial struct X;", "UNIO008")]
    [InlineData("[GenerateUnio(typeof(int), typeof(System.Span<int>))] public readonly partial struct X;", "UNIO008")]
    [InlineData("[GenerateUnio(typeof(int), typeof(System.Collections.Generic.List<>))] public readonly partial struct X;", "UNIO008")]
    [InlineData("[GenerateUnio(typeof(int), typeof(X))] public readonly partial struct X;", "UNIO008")]
    [InlineData("[GenerateUnio(typeof(int), typeof(long))] public partial class X : UnioBase<int, string>;", "UNIO008")]
    [InlineData("[GenerateUnio(null)] public readonly partial struct X;", "UNIO002")]
    [InlineData("[GenerateUnio(typeof(int), typeof(int), typeof(int), typeof(int), typeof(int), typeof(int), typeof(int), typeof(int), typeof(int), typeof(int), typeof(int), typeof(int), typeof(int), typeof(int), typeof(int), typeof(int), typeof(int), typeof(int), typeof(int), typeof(int), typeof(int))] public readonly partial struct X;", "UNIO002")]
    [InlineData("[UnioCase(null, \"x\")]", "UNIO007")]
    [InlineData("[GenerateUnio] public readonly partial struct X;", "UNIO002")]
    [InlineData("[GenerateUnio(typeof(int))] public readonly partial struct X;", "UNIO002")]
    [InlineData("[GenerateUnio(typeof(int), typeof(long))] public partial struct X;", "UNIO005")]
    [InlineData("[GenerateUnio(typeof(int), typeof(long))] public readonly ref partial struct X;", "UNIO005")]
    [InlineData("[UnioCase(typeof(int), \"a\")]", "UNIO007")]
    [InlineData("[UnioCase(typeof(int), \"\")]", "UNIO007")]
    [InlineData("[UnioCase(typeof(int), null)]", "UNIO007")]
    [InlineData("[UnioCase(typeof(int), \"a\"), UnioCase(typeof(int), \"b\")]", "UNIO007")]
    [InlineData("[UnioCase(typeof(int), \"a\"), UnioCase(typeof(long), \"a\")]", "UNIO007")]
    [InlineData("[UnioCase(typeof(int), \"a\"), UnioCase(typeof(double), \"b\")]", "UNIO007")]
    public void InvalidCasesAreDiagnosed(string source, string id)
    {
        if (source.StartsWith("[UnioCase", StringComparison.Ordinal)) source += "[GenerateUnio] public partial class X : UnioBase<int, long>;";
        var result = TestCompilation.Run("using Unio; using Unio.SystemTextJson; " + source, out _);
        Assert.Equal(id, Assert.Single(result.Diagnostics).Id);
    }

    [Theory]
    [InlineData("[GenerateUnio(typeof(int), typeof(string))] [UnioCase(typeof(int), \"n\"), UnioCase(typeof(string), \"s\")] public readonly partial struct ValueUnion;")]
    [InlineData("[GenerateUnio] [UnioCase(typeof(int), \"n\"), UnioCase(typeof(object), \"s\")] public partial class ValueUnion : UnioBase<int, object>;")]
    [InlineData("[GenerateUnio] [UnioCase(typeof(int), \"n\"), UnioCase(typeof(object), \"s\")] public partial class ValueUnion : UnioBase<int, dynamic>;")]
    [InlineData("[GenerateUnio(typeof(int[]), typeof(string))] [UnioCase(typeof(int[]), \"numbers\"), UnioCase(typeof(string), \"text\")] public readonly partial struct ValueUnion;")]
    public void GeneratedConvertersCompile(string declaration)
    {
        var result = TestCompilation.Run("using Unio; using Unio.SystemTextJson; " + declaration, out var output);
        Assert.Empty(result.Diagnostics);
        Assert.Contains("class Converter", Assert.Single(result.GeneratedTrees).ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(output.GetDiagnostics(TestContext.Current.CancellationToken), static d => d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void UnrelatedEditKeepsExistingOutputCached()
    {
        const string source = "[Unio.GenerateUnio] public partial class Keep : Unio.UnioBase<int, string>;";
        var token = TestContext.Current.CancellationToken;
        TestCompilation.Run(source, out Compilation reference);
        CSharpParseOptions options = new(LanguageVersion.Preview);
        Compilation input = reference.RemoveAllSyntaxTrees().AddSyntaxTrees(CSharpSyntaxTree.ParseText(source, options, cancellationToken: token));
        GeneratorDriver driver = CSharpGeneratorDriver.Create([new UnioGenerator().AsSourceGenerator()], parseOptions: options,
            driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));
        driver = driver.RunGenerators(input, token);
        var next = input.AddSyntaxTrees(CSharpSyntaxTree.ParseText("public class Other;", options, cancellationToken: token));
        driver = driver.RunGenerators(next, token);
        var result = Assert.Single(driver.GetRunResult().Results);
        Assert.All(result.TrackedOutputSteps.Values.SelectMany(static steps => steps).SelectMany(static step => step.Outputs),
            static output => Assert.Equal(IncrementalStepRunReason.Cached, output.Reason));
    }
}
