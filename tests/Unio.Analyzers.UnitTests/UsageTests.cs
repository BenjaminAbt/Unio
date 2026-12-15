// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using Xunit;

namespace Unio.Analyzers.UnitTests;

public partial class AnalyzerTests
{
    [Fact]
    public async Task ReportsUsageWithConservativeExclusions()
    {
        const string input = """
            using Unio;
            using Unio.Extensions;
            using System.Threading;
            using System.Threading.Tasks;
            using Wide = Unio.Unio<int, long, uint, byte, short, double, string, bool>;
            class C
            {
                static Unio<int,string> Run(CancellationToken token = default) => 1;
                public C(CancellationToken token = default) {}
                static void Take(Wide value, in Wide other, int n = 0) {}
                static Task<Unio<int,string>> Load(int n = 0, CancellationToken token = default) => null;
                static string[] Array(CancellationToken token = default) => null;
                static void Other(CancellationToken token = default) {}
                static void NoToken() => _ = Run();
                static Unio<int,string> field = Run();
                static void M(Unio<int,string> u, Wide wide, CancellationToken token)
                {
                    _ = new C();
                    Run();
                    _ = Run(token);
                    _ = Load();
                    u.Switch(i => Task.CompletedTask, s => Task.CompletedTask);
                    u.Switch(i => {}, s => {});
                    u.TapT0ValueAsync(i => default);
                    Other();
                    _ = Array();
                    object boxed = u;
                    Unio<int,string>? lifted = u;
                    Take(wide, in wide);
                    switch (u.Index) { case 0: break; case -1: break; case 23: break; }
                    switch (u.Index) { case 0: break; case 1: break; }
                    switch (u.Index) { default: break; }
                    switch (u.AsT1.IndexOf('a')) { case 0: break; }
                    switch ("Hello".Length) { case 1: break; }
                    switch (new { Index = 42 }.Index) { case 2: break; }
                }
            }
            """;
        using AdhocWorkspace workspace = new();
        var doc = workspace.AddProject("Usage", LanguageNames.CSharp).WithMetadataReferences(s_references)
            .AddDocument("Example.cs", SourceText.From(input));
        var diagnostics = await Analyze(doc, TestContext.Current.CancellationToken);
        Assert.DoesNotContain(diagnostics, static d => d.Id is "AD0001");
        Assert.Equal(2, diagnostics.Count(static d => d.Id is "UNIO110"));
        Assert.Equal(2, diagnostics.Count(static d => d.Id is "UNIO114"));
        foreach (int i in new[] { 109, 111, 112, 113 })
            Assert.Single(diagnostics, d => string.Equals(d.Id, $"UNIO{i}", StringComparison.Ordinal));
    }
}
