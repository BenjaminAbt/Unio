// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using Xunit;

namespace Unio.Analyzers.UnitTests;

public partial class AnalyzerTests
{
    private static Document Source(AdhocWorkspace workspace, string body, bool extensions = true)
    {
        string imports = extensions ? "using Unio.Extensions;" : "";
        string source = $$"""
            using Unio;
            {{imports}}
            class Example
            {
                private Unio<int, string> field;
                private static void Reset(ref Unio<int, string> value) => value = 0;
                private static bool Check() => true;
                private static Unio<int, string> Next(int i) => i;
                private static Unio<long, bool> Different(int i) => true;
                private static Unio<bool, long, int> Three(int i) => true;
                private int Test(Unio<int, string> u, Unio<int, string> v, bool condition)
                {
                    {{body}}
                }
            }
            """;
        return workspace.AddProject("Flow", LanguageNames.CSharp)
            .WithMetadataReferences(s_references)
            .WithCompilationOptions(new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary))
            .AddDocument("Source.cs", SourceText.From(source));
    }

    [Theory]
    [InlineData("if (!u.IsT0) return 1; return u.AsT0;", 0)]
    [InlineData("if (u.IsT1) throw new System.Exception(); return u.AsT0;", 0)]
    [InlineData("if (!u.TryGetT0(out _)) return 0; return u.AsT0;", 0)]
    [InlineData("if (u.TryGetT0(out var n) && n > 0) return u.AsT0; return 0;", 0)]
    [InlineData("if (u.Index == 0) return u.AsT0; return u.AsT1.Length;", 0)]
    [InlineData("if (u.Index != 0) return 0; return u.AsT0;", 0)]
    [InlineData("if (u.Index == 23) return 0; return u.AsT0;", 1)]
    [InlineData("if (u.Index == -1) return 0; return u.AsT0;", 1)]
    [InlineData("if (u.Index == v.Index) return u.AsT0; return 0;", 1)]
    [InlineData("if (v.Index == 0) return u.AsT0; return 0;", 1)]
    [InlineData("if (u.IsT0) return u.AsT1.Length; return 0;", 1)]
    [InlineData("if (u.IsT0) { (v, condition) = (u, false); return u.AsT0; } return 0;", 0)]
    [InlineData("if (u.Index > 0) return u.AsT0; return 0;", 1)]
    [InlineData("if (u.Index != 0 && v.IsT1) return u.AsT1.Length; return 0;", 0)]
    [InlineData("if (u.IsT0 || condition) return u.AsT0; return 0;", 1)]
    [InlineData("if (u.IsT0) { u = \"changed\"; return u.AsT0; } return 0;", 1)]
    [InlineData("if (u.IsT0) { Reset(ref v); return u.AsT0; } return 0;", 0)]
    [InlineData("if (u.IsT0) { Reset(ref u); return u.AsT0; } return 0;", 1)]
    [InlineData("if (u.IsT0) { if (condition) u = v; return u.AsT0; } return 0;", 1)]
    [InlineData("var local = u; while (local.IsT0) { _ = local.AsT0; local = v; } return 0;", 0)]
    [InlineData("if (!u.IsT0) return 0; while (Check()) { _ = u.AsT0; u = v; } return 0;", 1)]
    [InlineData("if (u.IsT0) { v = \"ok\"; return u.AsT0; } return 0;", 0)]
    [InlineData("if (v.TryGetT0(out _)) return u.AsT0; return 0;", 1)]
    [InlineData("if (u.Equals(v)) return u.AsT0; return 0;", 1)]
    [InlineData("if (u.IsT0) { _ = u.Value; dynamic x = u.Value; } return 0;", 0)]
    [InlineData("ref var r = ref u; if (r.IsT0) return r.AsT0; return 0;", 1)]
    [InlineData("if (u.AsT1.Length == 0) return u.AsT0; return 0;", 2)]
    [InlineData("if (u.IsT1) _ = u.Value; return 0;", 0)]
    [InlineData("if (u.IsT0) _ = (long)u.Value; return 0;", 0)]
    [InlineData("_ = nameof(u.AsT0); return field.AsT0;", 1)]
    [InlineData("int Read() => u.AsT0; return Read();", 1)]
    [InlineData("void Set() => u = v; if (u.IsT0) { Set(); return u.AsT0; } return 0;", 1)]
    [InlineData("System.Action set = () => u = v; if (u.IsT0) { set(); return u.AsT0; } return 0;", 1)]
    [InlineData("if (!u.IsT0) return 0; try { Check(); } finally { u = v; } return u.AsT0;", 1)]
    [InlineData("if (!u.IsT0) return 0; try { Check(); } catch { u = v; } return u.AsT0;", 1)]
    [InlineData("if (!u.IsT0) return 0; try { Check(); } finally { v = u; } return u.AsT0;", 0)]
    [InlineData("ref var r = ref u; if (!u.IsT0) return 0; r = v; return u.AsT0;", 1)]
    [InlineData("ref var r = ref v; if (!u.IsT0) return 0; r = v; return u.AsT0;", 0)]
    [InlineData("if (!u.IsT0) return 0; (u,v) = (v,u); return u.AsT0;", 1)]
    [InlineData("ref var r = ref v; r = ref u; if (!u.IsT0) return 0; r = v; return u.AsT0;", 1)]
    [InlineData("ref var r = ref v; r = ref v; if (!u.IsT0) return 0; r = v; return u.AsT0;", 0)]
    public async Task TracksReachableCases(string input, int count)
    {
        using AdhocWorkspace workspace = new();
        var document = Source(workspace, input);
        var diagnostics = await Analyze(document, TestContext.Current.CancellationToken);
        Assert.DoesNotContain(diagnostics, static d => d.Id is "AD0001");
        Assert.Equal(count, diagnostics.Count(static d => d.Id is "UNIO101"));
        if (input.Contains("u.IsT1) _ = u.Value", StringComparison.Ordinal)) Assert.Empty(diagnostics);
    }

    [Theory]
    [InlineData("return u.AsT0;", "UNIO101", "TryGetT0")]
    [InlineData("if (u.IsT0) return (int)u.Value; return 0;", "UNIO102", "u.AsT0")]
    [InlineData("var nested = u.MapT0(Next); return 42;", "UNIO103", "FlatMapT0")]
    [InlineData("var nested = u.MapT1(s => (Unio<int, string>)s); return 42;", "UNIO103", "FlatMapT1")]
    [InlineData("Unio<int, string> d = default; return d.Index;", "UNIO108", "default(int)")]
    [InlineData("var d = default(Unio<string, int>); return d.Index;", "UNIO108", "default(string)")]
    public async Task FixProducesCompilingCode(string input, string id, string expected)
    {
        using AdhocWorkspace workspace = new();
        Document document = Source(workspace, input);
        var token = TestContext.Current.CancellationToken;
        CodeAction action = Assert.Single(await Fixes(document, id, token));
        var operations = await action.GetOperationsAsync(token);
        Document updated = Assert.Single(operations.OfType<ApplyChangesOperation>()).ChangedSolution.GetDocument(document.Id)!;
        Assert.Contains(expected, (await updated.GetTextAsync(token)).ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(await Analyze(updated, token), d => string.Equals(id, d.Id, StringComparison.Ordinal));
        var model = (await updated.GetSemanticModelAsync(token))!;
        Assert.DoesNotContain(model.GetDiagnostics(cancellationToken: token), static d => d.Severity == DiagnosticSeverity.Error);
    }

    [Theory]
    [InlineData("int Read(ref Unio<int,string> a) => a.AsT0; return Read(ref u);", "UNIO101", true)]
    [InlineData("return field.AsT0;", "UNIO101", true)]
    [InlineData("return u.AsT0 + 1;", "UNIO101", true)]
    [InlineData("int unioValue = 1; return u.AsT0;", "UNIO101", true)]
    [InlineData("return (int)u.Value;", "UNIO102", true)]
    [InlineData("var nested = u.MapT0(Next); return 42;", "UNIO103", false)]
    [InlineData("var nested = u.MapT0(Next); return nested.AsT0.Index;", "UNIO103", true)]
    [InlineData("Unio<Unio<int,string>,string> result = u.MapT0(Next); return 0;", "UNIO103", true)]
    public async Task FixRejectsUnsafeRewrites(string input, string id, bool extensions)
    {
        using AdhocWorkspace workspace = new();
        Assert.Empty(await Fixes(Source(workspace, input, extensions), id, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task DuplicateDefaultUsesOnlyAnAvailableExplicitFactory()
    {
        using AdhocWorkspace workspace = new();
        var doc = Source(workspace, "Unio<int,int> duplicate = default; return duplicate.Index;");
        var actions = await Fixes(doc, "UNIO108", TestContext.Current.CancellationToken);
        Assert.Equal(typeof(Unio<int, int>).GetMethod("FromT0") is null ? 0 : 1, actions.Count);
    }

    [Fact]
    public async Task RefParametersAndPropertyInitializers()
    {
        const string input = """
            using Unio;
            class C
            {
                static Unio<int, string> A;
                static object Prop { get; } = A.MapT0(n => (Unio<int, string>)n);
                int Read(ref Unio<int,string> r) => r.AsT0;
            }
            """;
        using AdhocWorkspace workspace = new();
        var document = workspace.AddProject("Ref", LanguageNames.CSharp).WithMetadataReferences(s_references)
            .AddDocument("Source.cs", SourceText.From(input));
        var results = await Analyze(document, TestContext.Current.CancellationToken);
        Assert.Equal(new[] { "UNIO101", "UNIO111" }, results.Select(static d => d.Id).Order(StringComparer.Ordinal), StringComparer.Ordinal);
    }

    [Fact]
    public async Task OnlyCompatibleMapResultsOfferFlatMap()
    {
        using AdhocWorkspace workspace = new();
        const string input = """
            int MapT0() => 3;
            _ = MapT0();
            _ = u.MapT0(Next);
            var a = u.MapT0(Different);
            var b = u.MapT0(Three);
            var c = u.MapT0(i => i + 1);
            var d = new Unio<int, string, bool>(2).MapT0(Next);
            var e = u.MapT0<int>(i => i + 1);
            return 0;
            """;
        Assert.Empty(await Analyze(Source(workspace, input), TestContext.Current.CancellationToken));
    }

    private static async Task<List<CodeAction>> Fixes(Document document, string id, CancellationToken token)
    {
        var diagnostic = Assert.Single(await Analyze(document, token).ConfigureAwait(false),
            d => string.Equals(d.Id, id, StringComparison.Ordinal));
        List<CodeAction> actions = [];
        await new UnioCodeFix().RegisterCodeFixesAsync(new CodeFixContext(document, diagnostic,
            (action, _) => actions.Add(action), token)).ConfigureAwait(false);
        return actions;
    }
}
