// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using Xunit;

namespace Unio.Analyzers.UnitTests;

public partial class AnalyzerTests
{
    private static readonly MetadataReference[] s_references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
        .Split(Path.PathSeparator).Select(static file => MetadataReference.CreateFromFile(file)).ToArray();

    [Fact]
    public async Task AllRulesAndStateFix()
    {
        const string input = """
            using Unio;
            using System.Text.Json;
            class C
            {
                Unio<int, int> duplicate;
                Unio<object, string> overlap;
                Unio<string, object> reverse;
                Unio<int, object> boxed;
                Unio<Unio<int, string>, string> nested;
                int M(Unio<int, string> u, int offset)
                {
                    var n = u.AsT0;
                    var dates = JsonSerializer.Deserialize<Unio<char, System.DateTime>>("null");
                    var obj = u.Value;
                    var x = JsonSerializer.Deserialize<Unio<int, long>>("42");
                    var y = JsonSerializer.Deserialize<Unio<bool, string>>("true");
                    var z = JsonSerializer.Deserialize<Unio<C, object>>("{}");
                    Unio<int, string> zero = default;
                    return u.Match(i => i + offset, s => s.Length + offset);
                }
            }
            """;
        using AdhocWorkspace workspace = new();
        Project project = workspace.AddProject("Analyzer", LanguageNames.CSharp)
            .WithMetadataReferences(s_references)
            .WithCompilationOptions(new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Document document = project.AddDocument("Source.cs", SourceText.From(input));
        var token = TestContext.Current.CancellationToken;
        var diagnostics = await Analyze(document, token);
        Assert.Equal(Enumerable.Range(101, 8).Select(static n => $"UNIO{n}"), diagnostics.Select(static d => d.Id).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal), StringComparer.Ordinal);
        var diagnostic = Assert.Single(diagnostics, static d => d.Id is "UNIO106");
        UnioCodeFix fix = new();
        Assert.Contains(diagnostic.Id, fix.FixableDiagnosticIds, StringComparer.Ordinal);
        Assert.NotNull(fix.GetFixAllProvider());
        List<CodeAction> actions = [];
        await fix.RegisterCodeFixesAsync(new CodeFixContext(document, diagnostic, (action, _) => actions.Add(action), token));
        var operations = await Assert.Single(actions).GetOperationsAsync(token);
        Document updated = Assert.Single(operations.OfType<ApplyChangesOperation>()).ChangedSolution.GetDocument(document.Id)!;
        Assert.Contains("static", (await updated.GetTextAsync(token)).ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(await Analyze(updated, token), static d => d.Id is "UNIO106");
        Compilation compilation = (await updated.Project.GetCompilationAsync(token))!;
        Assert.DoesNotContain(compilation.GetDiagnostics(token), static d => d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public async Task GuardsAndUnsupportedCallsStayQuiet()
    {
        const string input = """
            using Unio;
            using System.Text.Json;
            using System.Collections.Generic;
            class C
            {
                int field;
                int Match() => 0;
                void Deserialize() { }
                void M(Unio<int, string> u, Unio<string, C> other, int offset, int extra)
                {
                    if (u.IsT0) { _ = u.AsT0; }
                    _ = u.IsT0 ? u.AsT0 : 0;
                    _ = u.IsT0 && u.AsT0 > 0;
                    _ = other.Value;
                    _ = new List<int>().Count;
                    _ = default(int);
                    _ = JsonSerializer.Deserialize<int>("42");
                    _ = JsonSerializer.Deserialize<Unio<int, long>>("42", new JsonSerializerOptions());
                    _ = u.Match(i => i, s => s.Length);
                    _ = u.Match(i => i + field, s => s.Length);
                    _ = u.Match(i => i + offset, s => s.Length + extra);
                    _ = u.Match(i => ++offset, s => s.Length);
                    _ = u.Match(i => { return i + offset; }, s => s.Length);
                    _ = u.Match(offset, (o, i) => o + i, (o, s) => s.Length);
                    _ = new Foreign.Unio<int, int>();
                    int local = 1;
                    u.Switch(i => System.Console.WriteLine(i), s => System.Console.WriteLine(s));
                    _ = u.Match(i => ++local, s => s.Length);
                    _ = this.Match();
                    Deserialize();
                    Missing();
                }
            }
            namespace Foreign { class Unio<T, U> { } }
            """;
        using AdhocWorkspace workspace = new();
        var document = workspace.AddProject("Quiet", LanguageNames.CSharp).WithMetadataReferences(s_references)
            .AddDocument("Source.cs", SourceText.From(input));
        Assert.Empty(await Analyze(document, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("((Unio<int, string>?)u)?.Match(i => i + offset, s => s.Length) ?? 0")]
    [InlineData("u.Match<int>(i => i + offset, s => s.Length)")]
    [InlineData("u.Match(i => i + offset, offset => offset.Length)")]
    public async Task UnsafeEditsAreNotOffered(string call)
    {
        using AdhocWorkspace workspace = new();
        var document = workspace.AddProject("NoEdit", LanguageNames.CSharp).WithMetadataReferences(s_references)
            .AddDocument("Source.cs", SourceText.From($"using Unio; class C {{ int M(Unio<int, string> u, int offset) => {call}; }}"));
        var token = TestContext.Current.CancellationToken;
        Diagnostic diagnostic = Assert.Single(await Analyze(document, token));
        await new UnioCodeFix().RegisterCodeFixesAsync(new CodeFixContext(document, diagnostic, static (_, _) => Assert.Fail(), token));
    }

    private static async Task<ImmutableArray<Diagnostic>> Analyze(Document document, CancellationToken token)
    {
        Compilation compilation = (await document.Project.GetCompilationAsync(token).ConfigureAwait(false))!;
        return await compilation.WithAnalyzers([new UnioAnalyzer()]).GetAnalyzerDiagnosticsAsync(token).ConfigureAwait(false);
    }
}
