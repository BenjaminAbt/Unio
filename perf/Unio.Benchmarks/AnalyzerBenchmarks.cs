// Copyright © BEN ABT (https://benjamin-abt.com) - all rights reserved

using System.Collections.Immutable;
using BenchmarkDotNet.Attributes;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Unio.Benchmarks;

[ShortRunJob]
[MemoryDiagnoser]
public class AnalyzerBenchmarks
{
    private Compilation _input = null!;
    private readonly ImmutableArray<DiagnosticAnalyzer> _rules = [new Analyzers.UnioAnalyzer()];

    [Params(1, 100, 1000)]
    public int Reads { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        string body = string.Concat(Enumerable.Repeat("total += u.AsT0;\n", Reads));
        var tree = CSharpSyntaxTree.ParseText("class C { int Read(Unio.Unio<int,string> u) { int total = 0; if (u.IsT0) { " + body + " } return total; } }");
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(static path => MetadataReference.CreateFromFile(path));
        _input = CSharpCompilation.Create("Analysis", [tree], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        if (_input.GetDiagnostics().Any(static d => d.Severity == DiagnosticSeverity.Error))
            throw new InvalidOperationException("The generated workload must compile.");
    }

    [Benchmark]
    public Task<ImmutableArray<Diagnostic>> Analyze()
        => _input.WithAnalyzers(_rules).GetAnalyzerDiagnosticsAsync();
}
